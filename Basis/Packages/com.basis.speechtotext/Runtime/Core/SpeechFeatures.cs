#nullable disable
using System;

namespace Basis.SpeechToText
{
    /// <summary>
    /// The speech model's input: an 80-band log mel spectrogram of up to 30 seconds of 16 kHz mono audio. Frames past the end of the
    /// audio hold the value of silence, so a short sentence costs only its own length here.
    /// </summary>
    public sealed class SpeechFeatures
    {
        public const int SampleRate = 16000;
        public const int Bands = 80;
        public const int Frames = 3000;
        public const int MaxSamples = SampleRate * 30;

        private const int Window = 400;
        private const int Hop = 160;
        private const int Bins = Window / 2 + 1;
        private const int Leaf = 25;
        private const int Leaves = Window / Leaf;
        private const float Floor = 1e-10f;

        private readonly float[] _hann = new float[Window];
        private readonly float[] _cos = new float[Window];
        private readonly float[] _sin = new float[Window];
        private readonly int[] _leafOrder = new int[Leaves];
        private readonly float[] _filters = new float[Bands * Bins];
        private readonly int[] _filterStart = new int[Bands];
        private readonly int[] _filterEnd = new int[Bands];
        private readonly float[] _frame = new float[Window];
        private readonly float[] _re = new float[Window];
        private readonly float[] _im = new float[Window];
        private readonly float[] _power = new float[Bins];

        public SpeechFeatures()
        {
            for (int i = 0; i < Window; i++)
            {
                double angle = 2.0 * Math.PI * i / Window;
                _hann[i] = (float)(0.5 - 0.5 * Math.Cos(angle));
                _cos[i] = (float)Math.Cos(angle);
                _sin[i] = (float)-Math.Sin(angle);
            }
            for (int i = 0; i < Leaves; i++)
            {
                int reversed = 0;
                for (int bit = 1, value = i; bit < Leaves; bit <<= 1, value >>= 1)
                {
                    reversed = (reversed << 1) | (value & 1);
                }
                _leafOrder[i] = reversed;
            }
            BuildFilters();
        }

        /// <summary>Fills <paramref name="output"/> (<see cref="Bands"/> rows of <see cref="Frames"/>) from the audio.</summary>
        public void Compute(float[] audio, int count, float[] output)
        {
            if (output == null || output.Length != Bands * Frames)
            {
                throw new ArgumentException("The output must hold Bands * Frames values.", nameof(output));
            }
            count = Math.Min(Math.Min(count, audio.Length), MaxSamples);
            int used = Math.Min(Frames, (count + Window / 2) / Hop + 1);
            float silence = (float)Math.Log10(Floor);
            float peak = silence;
            for (int frame = 0; frame < used; frame++)
            {
                int start = frame * Hop - Window / 2;
                for (int i = 0; i < Window; i++)
                {
                    int at = Math.Abs(start + i);
                    _frame[i] = at < count ? audio[at] * _hann[i] : 0f;
                }
                Transform();
                for (int band = 0; band < Bands; band++)
                {
                    float sum = 0f;
                    int row = band * Bins;
                    for (int bin = _filterStart[band]; bin < _filterEnd[band]; bin++)
                    {
                        sum += _filters[row + bin] * _power[bin];
                    }
                    float value = (float)Math.Log10(Math.Max(sum, Floor));
                    peak = Math.Max(peak, value);
                    output[band * Frames + frame] = value;
                }
            }
            float lowest = peak - 8f;
            float rest = (Math.Max(silence, lowest) + 4f) / 4f;
            for (int band = 0; band < Bands; band++)
            {
                int row = band * Frames;
                for (int frame = 0; frame < used; frame++)
                {
                    output[row + frame] = (Math.Max(output[row + frame], lowest) + 4f) / 4f;
                }
                for (int frame = used; frame < Frames; frame++)
                {
                    output[row + frame] = rest;
                }
            }
        }

        /// <summary>The power spectrum of the windowed frame: sixteen 25-point transforms joined by four radix-2 stages.</summary>
        private void Transform()
        {
            for (int leaf = 0; leaf < Leaves; leaf++)
            {
                int offset = _leafOrder[leaf];
                for (int k = 0; k < Leaf; k++)
                {
                    float re = 0f;
                    float im = 0f;
                    for (int n = 0; n < Leaf; n++)
                    {
                        int turn = k * n % Leaf * Leaves;
                        float value = _frame[offset + n * Leaves];
                        re += value * _cos[turn];
                        im += value * _sin[turn];
                    }
                    _re[leaf * Leaf + k] = re;
                    _im[leaf * Leaf + k] = im;
                }
            }
            for (int half = Leaf; half < Window; half *= 2)
            {
                int step = Window / (half * 2);
                for (int block = 0; block < Window; block += half * 2)
                {
                    for (int k = 0; k < half; k++)
                    {
                        int even = block + k;
                        int odd = even + half;
                        float c = _cos[k * step];
                        float s = _sin[k * step];
                        float re = _re[odd] * c - _im[odd] * s;
                        float im = _re[odd] * s + _im[odd] * c;
                        _re[odd] = _re[even] - re;
                        _im[odd] = _im[even] - im;
                        _re[even] += re;
                        _im[even] += im;
                    }
                }
            }
            for (int bin = 0; bin < Bins; bin++)
            {
                _power[bin] = _re[bin] * _re[bin] + _im[bin] * _im[bin];
            }
        }

        private void BuildFilters()
        {
            double top = ToMel(SampleRate / 2.0);
            double[] edges = new double[Bands + 2];
            for (int i = 0; i < edges.Length; i++)
            {
                edges[i] = ToHertz(top * i / (Bands + 1));
            }
            for (int band = 0; band < Bands; band++)
            {
                double low = edges[band];
                double middle = edges[band + 1];
                double high = edges[band + 2];
                _filterStart[band] = Bins;
                for (int bin = 0; bin < Bins; bin++)
                {
                    double hertz = (double)bin * SampleRate / Window;
                    double weight = Math.Min((hertz - low) / (middle - low), (high - hertz) / (high - middle));
                    if (weight <= 0.0)
                    {
                        continue;
                    }
                    _filters[band * Bins + bin] = (float)(weight * 2.0 / (high - low));
                    _filterStart[band] = Math.Min(_filterStart[band], bin);
                    _filterEnd[band] = bin + 1;
                }
            }
        }

        private static double ToMel(double hertz)
        {
            return hertz < 1000.0 ? hertz * 3.0 / 200.0 : 15.0 + Math.Log(hertz / 1000.0) * 27.0 / Math.Log(6.4);
        }

        private static double ToHertz(double mel)
        {
            return mel < 15.0 ? mel * 200.0 / 3.0 : 1000.0 * Math.Exp((mel - 15.0) * Math.Log(6.4) / 27.0);
        }
    }
}
