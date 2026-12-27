using System;

namespace Basis.Scripts.Networking.Receivers
{
    /// <summary>
    /// What a remote player's pose stream needs of the playback buffer, measured from the arrivals. The sequence numbers count the
    /// sender's own frames, so arrival time against sequence is a line whose slope is the sender's true frame time; how far an arrival
    /// lies above the line's lower edge is its lateness. A frame is needed when playback reaches the frame before it, so the delay it
    /// takes to play it on time is its lateness plus the time since the frame before (longer when frames between were lost).
    /// </summary>
    public sealed class BasisRemotePoseLink
    {
        private const int Window = 64, HalfWindow = Window / 2, EdgeWindow = 24;
        private const int Buckets = 5;
        /// <summary>A sender frame time this much off the packet's own interval is taken for the interval's rounding.</summary>
        private const double IntervalTolerance = 0.06;

        private readonly double[] _arrival = new double[Window];
        private readonly int[] _step = new int[Window];
        private int _count, _head, _sinceSlope;
        private double _base;
        private double _stepSeconds;
        // Measurements of the pace so far; the second one confirms the first, and only then is lateness told against it.
        private int _measured;
        // The first labels over their numbers: the middle one is the pace to start measuring from, as most frames lose no neighbour.
        private readonly double[] _perStep = new double[HalfWindow / 2];
        private int _labels;
        // The label the measured pace belongs to, and the newest one.
        private double _paceLabel, _label;

        // The largest need in each second of the last five, and the second it belongs to.
        private readonly double[] _need = new double[Buckets];
        private readonly long[] _needSecond = new long[Buckets];

        // A run of late arrivals, its extremes, and the need held back until it is clear what the run was.
        private const int MovedAfter = 4;
        private int _lateRun;
        private double _late, _lateLeast, _lateMost, _heldNeed, _runBase;
        private bool _silence;
        /// <summary>No packet of a running stream is this late.</summary>
        private const double MaxLate = 1.0;

        /// <summary>How late the newest frame came, 0 until the pace is known.</summary>
        public double Late => _measured < 2 ? 0.0 : _late;

        /// <summary>The sender's time between two of its frames.</summary>
        public double StepSeconds => _stepSeconds;

        /// <summary>
        /// The sender's time between two frames <paramref name="steps"/> numbers apart, the later one labelled
        /// <paramref name="interval"/>: the label, unless the sender's measured pace says otherwise. Among <paramref name="gaps"/> the
        /// measured pace as it is, as the labels of frames sent early and late do not add up to it.
        /// </summary>
        public double Elapsed(int steps, double interval, bool gaps)
        {
            if (_measured < 2)
            {
                _perStep[_labels++ % _perStep.Length] = interval / steps;
                return interval;
            }
            double elapsed = steps * _stepSeconds;
            return !gaps && Math.Abs(elapsed - interval) <= interval * IntervalTolerance ? interval : elapsed;
        }

        /// <summary>The sender's time between two frames is at most <paramref name="interval"/>.</summary>
        public void Bound(double interval)
        {
            _stepSeconds = Math.Min(_stepSeconds, interval);
        }

        /// <summary>
        /// A frame labelled <paramref name="interval"/> is next. True when that is 1.5 times the label the pace was measured under, or as
        /// far below it (the player went off or came near): the old pace says nothing about these frames, so the labels count until a
        /// new one is measured.
        /// </summary>
        public bool Relabelled(double interval)
        {
            if (_paceLabel > 0 && interval * 1.5 > _paceLabel && interval < _paceLabel * 1.5)
            {
                _label = interval;
                return false;
            }
            bool had = _paceLabel > 0;
            if (had)
            {
                Reset();
            }
            _paceLabel = _label = interval;
            return had;
        }

        /// <summary>The frame numbered <paramref name="step"/> (unwrapped) arrived, <paramref name="gap"/> seconds of the sender's time after the frame before it.</summary>
        public void Arrived(int step, double arrival, double gap)
        {
            double previous = _count > 0 ? _arrival[(_head + Window - 1) % Window] : arrival, previousLate = _late;
            _arrival[_head] = arrival;
            _step[_head] = step;
            _head = (_head + 1) % Window;
            _count = Math.Min(_count + 1, Window);
            if (++_sinceSlope >= HalfWindow / 2 && _count >= (_measured > 0 ? HalfWindow : HalfWindow / 2))
            {
                _sinceSlope = 0;
                MeasurePace();
            }
            if (_measured < 2)
            {
                return;
            }
            double edge = double.PositiveInfinity;
            for (int n = 1, i = _head; n <= Math.Min(_count, EdgeWindow); n++)
            {
                i = (i + Window - 1) % Window;
                edge = Math.Min(edge, _arrival[i] - _step[i] * _stepSeconds);
            }
            _base = edge;
            double late = arrival - step * _stepSeconds - edge;
            double need = late + gap;
            double much = Math.Max(2.0 * _stepSeconds, 0.08);
            _late = late;
            if (late > much)
            {
                bool again = _lateRun > 0 && late - previousLate > much && arrival - previous > 0.8 * (late - previousLate);
                if (again)
                {
                    // Paused again before the first pause was told apart.
                    _lateRun = 0;
                    _heldNeed = 0;
                }
                if (++_lateRun == 1)
                {
                    // Only a silence as long as the lateness can have moved the line; a packet that overtook nothing is just late.
                    _silence = again || arrival - previous > 0.8 * late;
                }
                _lateLeast = _lateRun == 1 ? late : Math.Min(_lateLeast, late);
                _lateMost = _lateRun == 1 ? late : Math.Max(_lateMost, late);
                _heldNeed = Math.Max(_heldNeed, need);
                _runBase = edge + _lateLeast;
                if (_silence && (late > MaxLate || (_lateRun == MovedAfter && _lateMost - late < 0.5 * (MovedAfter - 1) * _stepSeconds)))
                {
                    // A silence and then late by the same amount one after another: the sender paused or the path changed. That is the
                    // new line, not lateness.
                    Restart();
                    Arrived(step, arrival, gap);
                    return;
                }
                if (_lateRun < MovedAfter)
                {
                    return;
                }
            }
            else
            {
                _lateRun = 0;
            }
            need = Math.Max(need, _heldNeed);
            _heldNeed = 0;
            long second = (long)Math.Floor(arrival);
            int bucket = (int)(second % Buckets);
            if (_needSecond[bucket] != second)
            {
                _needSecond[bucket] = second;
                _need[bucket] = 0;
            }
            _need[bucket] = Math.Max(_need[bucket], need);
        }

        /// <summary>When a frame would have arrived with no lateness at all.</summary>
        public double OnTime(int step) => (_lateRun > 0 && _silence ? _runBase : _base) + step * _stepSeconds;

        /// <summary>
        /// The delay that plays the last five seconds' frames on time, all but one second of them: a single stall is waited out, not
        /// carried as delay from then on.
        /// </summary>
        public double Need(double now)
        {
            long second = (long)Math.Floor(now);
            double first = 0, next = 0;
            for (int i = 0; i < Buckets; i++)
            {
                if (second - _needSecond[i] >= Buckets)
                {
                    continue;
                }
                if (_need[i] > first)
                {
                    next = first;
                    first = _need[i];
                }
                else if (_need[i] > next)
                {
                    next = _need[i];
                }
            }
            return next;
        }

        /// <summary>The sender paused (a still player sends nothing): the line starts over at the next arrival, the pace and the needs stay.</summary>
        public void Restart()
        {
            _count = 0;
            _head = 0;
            _sinceSlope = 0;
            _lateRun = 0;
            _late = 0;
            _heldNeed = 0;
        }

        /// <summary>Another stream: nothing measured so far counts.</summary>
        public void Reset()
        {
            Restart();
            _measured = 0;
            _labels = 0;
            _stepSeconds = 0;
            _base = 0;
            _runBase = 0;
            _silence = false;
            _paceLabel = _label = 0;
            Array.Clear(_need, 0, Buckets);
            Array.Clear(_needSecond, 0, Buckets);
        }

        /// <summary>
        /// The slope from the lower edges of the window's two halves, which late frames do not move, held to the middle slope between
        /// frames well apart, which one pause does not move.
        /// </summary>
        private void MeasurePace()
        {
            if (_measured == 0)
            {
                int labelled = Math.Min(_labels, _perStep.Length);
                Sort(new Span<double>(_perStep, 0, labelled));
                _stepSeconds = _perStep[labelled / 2];
            }
            int oldest = (_head - _count + Window) % Window, half = _count / 2;
            double early = double.PositiveInfinity, late = double.PositiveInfinity;
            int earlyStep = 0, lateStep = 0;
            for (int i = 0; i < _count; i++)
            {
                int at = (oldest + i) % Window;
                double offset = _arrival[at] - _step[at] * _stepSeconds;
                if (i < half)
                {
                    if (offset < early)
                    {
                        early = offset;
                        earlyStep = _step[at];
                    }
                }
                else if (offset < late)
                {
                    late = offset;
                    lateStep = _step[at];
                }
            }
            if (lateStep - earlyStep < half / 2)
            {
                return;
            }
            int apart = _count * 3 / 8, pairs = _count - apart;
            Span<double> slopes = stackalloc double[pairs];
            for (int i = 0; i < pairs; i++)
            {
                int from = (oldest + i) % Window, to = (oldest + i + apart) % Window;
                slopes[i] = (_arrival[to] - _arrival[from]) / Math.Max(1, _step[to] - _step[from]) - _stepSeconds;
            }
            Sort(slopes);
            double byEdge = (late - early) / (lateStep - earlyStep), byMiddle = slopes[pairs / 2];

            double change = byEdge * byMiddle <= 0 ? 0 : (_measured < 2 ? 1.0 : 0.5) * (Math.Abs(byEdge) < Math.Abs(byMiddle) ? byEdge : byMiddle);
            _stepSeconds = Math.Clamp(_stepSeconds + change, 0.005, 1.0);
            _measured++;
            _paceLabel = _label;
        }

        private static void Sort(Span<double> values)
        {
            for (int i = 1; i < values.Length; i++)
            {
                double value = values[i];
                int at = i;
                while (at > 0 && values[at - 1] > value)
                {
                    values[at] = values[at - 1];
                    at--;
                }
                values[at] = value;
            }
        }
    }
}
