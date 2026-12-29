using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Concurrent;

namespace OpenLipSync.Inference.Audio
{
    [AutoStaticsCleanup]
    public sealed partial class AudioResampler : IDisposable
    {
        private readonly int _inputSampleRate;
        private readonly int _outputSampleRate;
        private readonly double _inputPerOutput;
        private readonly double _ratio;

        private readonly int _filterTaps;
        private readonly int _halfTaps;
        private readonly int _numPhases;
        private readonly float[] _coeffTable;

        // Manually-managed delay-line. Replaces a List<float>: the convolution inner loop
        // indexed List.this[] 48× per output sample, which Mono's JIT does not inline well.
        // Layout: valid samples occupy _buf[_bufHead .. _bufHead + _bufCount - 1].
        // Drop-front is O(1) (advance head); we compact when head wanders past mid-array.
        private float[] _buf = new float[256];
        private int _bufHead;
        private int _bufCount;

        private double _time;
        private bool _primed;
        private bool _disposed;

        // Output buffer. Grow-only: we expose results as a ReadOnlySpan with the
        // exact emitted-sample count so the backing array can be larger than the
        // span without copying or trimming. Result: zero allocations per call once
        // the array reaches its steady-state size.
        private float[] _outputArray = Array.Empty<float>();

        // ── Coefficient table cache ──
        // The table depends only on (inputRate, outputRate, taps, phases, cutoffScale).
        // For OpenLipSync all contexts use the same rates, so this avoids rebuilding
        // the 49,152-float table (~196 KB) for every new context.
        private static readonly ConcurrentDictionary<long, float[]> _coeffCache = new ConcurrentDictionary<long, float[]>();

        private static long MakeCacheKey(int inputRate, int outputRate, int taps, int phases)
        {
            // Pack 4 ints into a single long key
            return ((long)inputRate << 48) | ((long)(outputRate & 0xFFFF) << 32) | ((long)(taps & 0xFFFF) << 16) | (long)(phases & 0xFFFF);
        }

        public AudioResampler(int inputSampleRate, int outputSampleRate, int filterTaps = 48, int numPhases = 1024, double cutoffScale = 0.9)
        {
            if (inputSampleRate <= 0) throw new ArgumentException("Input sample rate must be positive", nameof(inputSampleRate));
            if (outputSampleRate <= 0) throw new ArgumentException("Output sample rate must be positive", nameof(outputSampleRate));
            if (filterTaps < 8 || filterTaps % 2 != 0) throw new ArgumentException("Filter taps must be even and >= 8", nameof(filterTaps));
            if (numPhases < 8) throw new ArgumentException("Number of phases must be >= 8", nameof(numPhases));
            if (cutoffScale <= 0 || cutoffScale >= 1) throw new ArgumentException("cutoffScale must be in (0,1)", nameof(cutoffScale));

            _inputSampleRate = inputSampleRate;
            _outputSampleRate = outputSampleRate;
            _inputPerOutput = (double)inputSampleRate / outputSampleRate;
            _ratio = _inputPerOutput;

            _filterTaps = filterTaps;
            _halfTaps = filterTaps / 2;
            _numPhases = numPhases;

            // Check cache before computing the expensive coefficient table
            long key = MakeCacheKey(inputSampleRate, outputSampleRate, filterTaps, numPhases);
            if (_coeffCache.TryGetValue(key, out float[] cached))
            {
                _coeffTable = cached;
            }
            else
            {
                _coeffTable = new float[(_numPhases + 1) * _filterTaps];
                double fc = 0.5 * Math.Min(1.0, (double)_outputSampleRate / _inputSampleRate) * cutoffScale;
                BuildCoefficientTable(fc);
                _coeffCache.TryAdd(key, _coeffTable);
            }

            _time = 0.0;
            _primed = false;
            _disposed = false;
        }

        /// <summary>
        /// Native-speed replacement for the per-output convolution loop in <see cref="Resample"/>,
        /// installed by a host that can compile one (this assembly has no Burst/unsafe access).
        /// Must reproduce the managed loop exactly: same phase pick, same float products summed
        /// sequentially into a double. Receives the delay line, the coefficient table and the
        /// starting time; writes <paramref name="outCount"/> samples and returns the advanced time.
        /// The caller has already proven every tap read is inside <paramref name="buf"/>.
        /// </summary>
        public delegate double ConvolveRun(float[] buf, int bufHead, int halfMinus1, float[] coeffs, int taps, int phases,
                                           double time, double inputPerOutput, float[] output, int outCount);

        [NoAutoStaticsCleanup] public static ConvolveRun AcceleratedRun;

        public int InputSampleRate => _inputSampleRate;
        public int OutputSampleRate => _outputSampleRate;
        public double ResampleRatio => _ratio;

        public ReadOnlySpan<float> Resample(ReadOnlySpan<float> input)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AudioResampler));

            int taps = _filterTaps;
            int halfMinus1 = _halfTaps - 1;

            if (input.Length > 0)
            {
                if (!_primed)
                {
                    EnsureBufCapacity(_halfTaps);
                    Array.Clear(_buf, 0, _halfTaps);
                    _bufHead = 0;
                    _bufCount = _halfTaps;
                    _time = halfMinus1;
                    _primed = true;
                }

                int writePos = _bufHead + _bufCount;
                EnsureBufCapacity(writePos + input.Length);
                input.CopyTo(_buf.AsSpan(writePos));
                _bufCount += input.Length;
            }

            if (_bufCount < taps) return ReadOnlySpan<float>.Empty;

            // Pre-count outputs so we allocate _outputArray exactly once when its size
            // changes. The original loop produced N satisfying floor(_time + n·step) ≤ maxCenter,
            // i.e. _time + n·step < maxCenter + 1. Walking the integer math here is O(N)
            // and avoids a per-call doubling/trimming dance on _outputArray.
            int maxCenter = _bufCount - _halfTaps - 1;
            double inputPerOutput = _inputPerOutput;
            double tEnd = _time;
            int outCount = 0;
            double maxBound = maxCenter + 1;
            while (tEnd < maxBound)
            {
                outCount++;
                tEnd += inputPerOutput;
            }

            if (outCount == 0) return ReadOnlySpan<float>.Empty;

            // Grow only — never shrink. The returned span carries the exact
            // sample count, so the backing array is allowed to be larger.
            // Rounded up, because the count changes by one from call to call.
            if (_outputArray.Length < outCount)
            {
                _outputArray = new float[Math.Max(256, (outCount + 255) & ~255)];
            }

            float[] coeffs = _coeffTable;
            float[] buf = _buf;
            int bufHead = _bufHead;
            int phases = _numPhases;

            // Reads span buf[bufHead + floor(_time) - halfMinus1 .. bufHead + maxCenter + _halfTaps];
            // the right edge is bufHead + _bufCount - 1, always in range, so only the left needs proving.
            ConvolveRun accelerated = AcceleratedRun;
            if (accelerated != null && _time >= 0.0 && (int)Math.Floor(_time) - halfMinus1 >= 0)
            {
                _time = accelerated(buf, bufHead, halfMinus1, coeffs, taps, phases, _time, inputPerOutput, _outputArray, outCount);
            }
            else
            {
                for (int o = 0; o < outCount; o++)
                {
                    int center = (int)Math.Floor(_time);
                    int leftIndex = center - halfMinus1;

                    double frac = _time - center;
                    int phaseIndex = (int)Math.Round(frac * phases);
                    int coeffBase = phaseIndex * taps;
                    int bufBase = bufHead + leftIndex;

                    _outputArray[o] = ConvolveTaps(buf, bufBase, coeffs, coeffBase, taps);

                    _time += inputPerOutput;
                }
            }

            int safeToRemove = (int)Math.Floor(_time) - halfMinus1;
            if (safeToRemove > 0)
            {
                if (safeToRemove >= _bufCount)
                {
                    _bufHead = 0;
                    _bufCount = 0;
                }
                else
                {
                    _bufHead += safeToRemove;
                    _bufCount -= safeToRemove;
                }
                _time -= safeToRemove;
                if (_time < 0) _time = 0;

                // Compact when the head has wandered past the midpoint, otherwise
                // appends keep growing the backing array unboundedly.
                if (_bufHead > (_buf.Length >> 1) && _bufCount > 0)
                {
                    Array.Copy(_buf, _bufHead, _buf, 0, _bufCount);
                    _bufHead = 0;
                }
            }

            return new ReadOnlySpan<float>(_outputArray, 0, outCount);
        }

        // Scalar convolution with double accumulator. An earlier rewrite used
        // System.Numerics.Vector<float> here; in IL2CPP the per-vector load
        // overhead (`new Vector<float>(buf, offset)`) was high enough that the
        // SIMD path measured 20ms/call vs ~1ms scalar in built players. The
        // double accumulator matches the original implementation's precision.
        private static float ConvolveTaps(float[] buf, int bufBase, float[] coeffs, int coeffBase, int taps)
        {
            double sum = 0.0;
            for (int t = 0; t < taps; t++)
            {
                // Widened before the multiply: a float*float product is exact in double, so
                // Mono, IL2CPP and the Burst kernel all produce the same bits.
                sum += (double)buf[bufBase + t] * coeffs[coeffBase + t];
            }
            return (float)sum;
        }

        private void EnsureBufCapacity(int needed)
        {
            if (_buf.Length >= needed) return;

            int newCap = _buf.Length;
            while (newCap < needed) newCap <<= 1;
            Array.Resize(ref _buf, newCap);
        }

        private void BuildCoefficientTable(double fc)
        {
            // The last row is a whole sample on, for a time that rounds up to the next one.
            for (int p = 0; p <= _numPhases; p++)
            {
                double frac = (double)p / _numPhases;
                double sum = 0.0;

                for (int n = 0; n < _filterTaps; n++)
                {
                    double t = n - (_halfTaps - 1) - frac;
                    double sincArg = 2.0 * fc * t;
                    double sinc = Sinc(sincArg);

                    double w = 0.42
                             - 0.5 * Math.Cos((2.0 * Math.PI * n) / (_filterTaps - 1))
                             + 0.08 * Math.Cos((4.0 * Math.PI * n) / (_filterTaps - 1));

                    double h = 2.0 * fc * sinc * w;
                    _coeffTable[p * _filterTaps + n] = (float)h;
                    sum += h;
                }

                if (sum != 0)
                {
                    float norm = (float)(1.0 / sum);
                    for (int n = 0; n < _filterTaps; n++)
                    {
                        _coeffTable[p * _filterTaps + n] *= norm;
                    }
                }
            }
        }

        private static double Sinc(double x)
        {
            if (x == 0.0) return 1.0;
            double pix = Math.PI * x;
            return Math.Sin(pix) / pix;
        }

        /// <summary>
        /// Restart internal state (delay line, phase, priming) without rebuilding the
        /// coefficient table. The next <see cref="Resample"/> re-primes from silence,
        /// as a freshly constructed instance would. For callers that reuse one resampler
        /// across discontinuous streams (e.g. per-utterance voice playback).
        /// </summary>
        public void Reset()
        {
            _bufHead = 0;
            _bufCount = 0;
            _time = 0.0;
            _primed = false;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
            }
        }
    }
}
