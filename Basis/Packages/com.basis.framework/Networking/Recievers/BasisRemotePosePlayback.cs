using Basis.Network.Core.Compression;
using Basis.Scripts.Networking.NetworkedAvatar;
using System;
using Unity.Mathematics;

namespace Basis.Scripts.Networking.Receivers
{
    /// <summary>
    /// Playback timing of one remote avatar: frames are staged on the sender's clock and crossed one window at a time. A link that
    /// delivers evenly keeps a count of staged frames near the jitter depth. A link with missing or scattered frames
    /// (<see cref="Rough"/>) is played at a measured delay instead, see <see cref="BasisRemotePoseLink"/>.
    /// Not thread safe: one receiver's compute pass at a time. Owns every buffer handed to <see cref="Enqueue"/>.
    /// </summary>
    public sealed class BasisRemotePosePlayback
    {
        private const int MaxStage = 64;
        private const float CatchupGain = 0.12f;
        private const float MinPlaybackRate = 0.85f;
        private const float MaxPlaybackRate = 1.35f;
        // EMA time constant (s) for the applied playback rate, smooths rate steps.
        private const float RateSmoothingTau = 0.20f;
        private const float DepthDecayPerSecond = 0.5f;
        // Hysteretic catch-up band: stay at rate 1.0 until backlog exceeds Enter, then drain down to Exit before disengaging, so
        // routine +/-1-packet jitter does not chatter at the boundary.
        private const float CatchupEnterDeadband = 2.0f;
        private const float CatchupExitDeadband = 1.0f;

        /// <summary>The longest a gap in the numbers is played over, and the fastest the hips cross one before it counts as a teleport.</summary>
        private const double MaxGapSeconds = 0.5;
        private const float MaxGapSpeed = 12f;
        private const int GapsForgotten = 64;
        private const int FillingStage = 3;
        private const float TrimRate = 1.04f;
        /// <summary>
        /// The share of a frame's wait at the server put into its play time. A server that thins the stream sends in even turns what
        /// the sender made at uneven steps: at 0 the walk keeps its true pace and the buffer has to span the longest step, at 1 every
        /// turn plays as long as the others and the long steps rush.
        /// </summary>
        private const double TurnShare = 0.5;
        /// <summary>A stream needing more intervals than this is late for the link's sake, not the server's.</summary>
        private const double TurnIntervals = 2.5;
        private const double MaxDelaySeconds = 0.25;
        /// <summary>On top of the measured need, in intervals.</summary>
        private const double DelayMargin = 0.3;
        private const float MaxSlowDown = 0.12f, MaxSpeedUp = 0.10f, MaxDrain = 0.25f;
        /// <summary>A client frame this long says nothing about the stream: its packets came in one lump, and the time they cover is played at the rate before.</summary>
        private const double HitchSeconds = 0.1;

        private readonly BasisRingBuffer<BasisAvatarBuffer> _staged = new BasisRingBuffer<BasisAvatarBuffer>(MaxStage);
        private readonly BasisRemotePoseLink _link = new BasisRemotePoseLink();
        private BasisJitterFloor _jitterFloor;
        private double _interpolationTime, _serverClock, _now;
        private int _seenPackets;
        private byte _highestSequence;
        private float _dynamicJitterDepth = BasisNetworkReceiver.MinJitterDepth;
        private float _playbackRate = 1f;
        private bool _catchingUp, _starving, _directLink;

        private bool _rough, _trimming, _uneven;
        // Frames since numbers were last missing.
        private int _sinceGap = GapsForgotten;
        private int _newestStep;
        private double _newestTime, _newestArrival;
        private BasisAvatarBuffer _newestFrame;
        // How far the newest frame is played after its own time, for its wait at the server.
        private double _shift;

        // Catmull-Rom control points: Previous(p0) -> Current(p1) -> Next(p2) -> oldest staged(p3).
        public BasisAvatarBuffer Previous { get; private set; }
        public BasisAvatarBuffer Current { get; private set; }
        public BasisAvatarBuffer Next { get; private set; }
        /// <summary>The frames being crossed changed since the caller last cleared this.</summary>
        public bool WindowChanged;

        public int StagedCount => _staged.Count;
        public double InterpolationTime => _interpolationTime;
        public float PlaybackRate => _playbackRate;
        public float JitterDepth => _dynamicJitterDepth;
        public float Floor => _jitterFloor.Floor(_directLink, _now);
        public byte HighestSequence => _highestSequence;
        /// <summary>0 = none, 1 = the join pose only, whose number is not the stream's, 2 = streaming.</summary>
        public int SeenPackets => _seenPackets;
        /// <summary>Playback follows a measured delay: the stream has gaps, or the link delays frames beyond what the steady buffer covers.</summary>
        public bool Rough => _rough;

        /// <summary>Stages a decoded frame, which belongs to the playback from here on.</summary>
        public void Enqueue(BasisAvatarBuffer frame, double now)
        {
            _now = now;
            double interval = frame.SecondsInterval > 0 ? frame.SecondsInterval : 0.05;
            int steps = 1;

            if (_seenPackets == 0)
            {
                // The join pose becomes the anchor whatever its number and interval say.
                _seenPackets = 1;
                _serverClock = 0;
                frame.ServerTimeSeconds = 0;
                frame.Step = 0;
                frame.Missing = 0;
                _staged.EnqueueOverwriteOldest(frame);
                return;
            }
            if (_seenPackets == 1)
            {
                _highestSequence = frame.Sequence;
                _seenPackets = 2;
                steps = 0;
            }
            else
            {
                byte fwd = unchecked((byte)(frame.Sequence - _highestSequence));
                if (fwd == 0 || fwd >= 128)
                {
                    // A repeat, or a frame behind the newest: it still goes where it belongs while playback has not come that far.
                    if (fwd == 0 || !TryInsertLate(frame, _newestStep - unchecked((byte)(_highestSequence - frame.Sequence))))
                    {
                        Release(frame);
                    }
                    return;
                }
                steps = fwd;
                _highestSequence = frame.Sequence;
            }

            double arrival = ArrivalOf(frame);
            if (_link.Relabelled(interval))
            {
                _rough = false;
                _sinceGap = GapsForgotten;
            }
            double paced = steps == 0 ? interval : _link.Elapsed(steps, interval, _sinceGap < GapsForgotten);
            if (_staged.Count > FillingStage && paced > steps * interval)
            {
                // A sender slower than its label cannot fill the buffer: the measured pace is wrong.
                paced = steps * interval;
                _link.Bound(interval);
            }
            // While no number is missing the label stands, though the sender may be slower than it says: its frames are then shown as they
            // come, each held a moment, rather than later. Among gaps it does not: a server that skips numbers to keep to its label
            // sends the ones between at the sender's own pace.
            _sinceGap = steps > 1 ? 0 : Math.Min(_sinceGap + 1, GapsForgotten);
            double elapsed = _sinceGap == GapsForgotten && !_rough ? interval : paced;
            if (elapsed > MaxGapSeconds || (elapsed > interval && _newestFrame != null && math.distance(_newestFrame.Position, frame.Position) > MaxGapSpeed * elapsed))
            {
                // A long silence is not played back at the pace it was missed at, and a teleport is not slowed.
                elapsed = Math.Min(elapsed, elapsed > MaxGapSeconds ? MaxGapSeconds : interval);
            }
            _uneven |= elapsed != interval;
            bool still = _newestFrame != null && Still(_newestFrame, frame);
            bool resumed = steps == 1 && still && arrival - _newestArrival > interval * 1.5;
            if (resumed)
            {
                _link.Restart();
            }
            _newestStep += Math.Max(steps, 1);
            _link.Arrived(_newestStep, arrival, (resumed ? interval : Math.Min(paced, MaxGapSeconds)) - _shift);
            // A number skipped by the server comes one turn after the frame before; a lost one leaves its turn empty.
            bool turn = _sinceGap < GapsForgotten && (steps == 1 || arrival - _newestArrival < 1.4 * interval) && _link.Need(arrival) < TurnIntervals * interval;
            _shift = turn ? TurnShare * Math.Clamp(_link.Late, 0.0, interval) : 0.0;
            _newestArrival = arrival;
            _serverClock += elapsed;
            _newestTime = _serverClock;
            _newestFrame = frame;
            frame.ServerTimeSeconds = _serverClock + _shift;
            frame.Step = _newestStep;
            frame.Missing = elapsed == interval ? 0f : math.max(0f, (float)(elapsed / interval) - 1f);
            if (resumed && _rough && _starving && Current != null && Next != null)
            {
                // Nothing moved while the player was still: the wait the link needs is taken here, before they set off.
                _interpolationTime = 1.0 - Math.Max(0.0, Math.Min(_link.Need(arrival) + DelayMargin * interval, MaxDelaySeconds) - interval) / Window(Current, Next);
            }
            _staged.EnqueueOverwriteOldest(frame);

            while (_staged.Count > StageLimit)
            {
                Release(Pop());
            }
            if (_staged.Count == StageLimit && StageLimit > 1 && Next != null && _staged[0].ServerTimeSeconds - Next.ServerTimeSeconds > MaxGapSeconds)
            {
                SkipToStaged();
            }
        }

        /// <summary>
        /// Advances playback by <paramref name="dt"/> seconds. <paramref name="now"/> is on <see cref="BasisAvatarBuffer.Clock"/>.
        /// False until there are two frames to cross.
        /// </summary>
        public bool Advance(double dt, bool directLink, double now)
        {
            _now = now;
            _directLink = directLink;
            if (Current == null && _staged.Count > 0)
            {
                Current = Pop();
                _interpolationTime = 0;
                WindowChanged = true;
            }
            if (Current == null)
            {
                return false;
            }
            if (Next == null && _staged.Count > 0)
            {
                Next = Pop();
                WindowChanged = true;
            }
            if (Next == null)
            {
                return false;
            }

            float floor = Floor;
            _dynamicJitterDepth = math.max(floor, _dynamicJitterDepth - DepthDecayPerSecond * (float)dt);

            double window = Window(Current, Next);
            if (!TryRoughRate(floor, out float rate))
            {
                float diff = _staged.Count + MissingStaged() - _dynamicJitterDepth;
                if (diff < 0f)
                {
                    rate = 1f + CatchupGain * diff;
                    _catchingUp = false;
                }
                else
                {
                    if (_catchingUp)
                    {
                        if (diff <= CatchupExitDeadband)
                        {
                            _catchingUp = false;
                        }
                    }
                    else if (diff > CatchupEnterDeadband)
                    {
                        _catchingUp = true;
                    }
                    rate = _catchingUp ? 1f + CatchupGain * (diff - CatchupExitDeadband) : 1f;
                }
                rate = math.clamp(rate, MinPlaybackRate, MaxPlaybackRate);
                if (_trimming && rate == 1f)
                {
                    rate = TrimRate;
                }
            }
            if (dt < HitchSeconds)
            {
                _playbackRate += (rate - _playbackRate) * (1f - math.exp(-(float)dt / RateSmoothingTau));
            }

            _interpolationTime += dt / window * _playbackRate;
            if (!math.isfinite(_interpolationTime))
            {
                _interpolationTime = 1;
            }

            // The window only slides onto a staged frame.
            while (_interpolationTime >= 1.0 && _staged.Count > 0)
            {
                if (Previous != null)
                {
                    Release(Previous);
                }
                Previous = Current;
                Current = Next;
                Next = Pop();
                WindowChanged = true;
                _interpolationTime -= 1.0;
                _starving = false;
                double crossed = window;
                window = Window(Current, Next);
                if (Math.Abs(crossed - window) > 1e-6)
                {
                    _interpolationTime *= crossed / window;
                }
            }
            if (_interpolationTime >= 1.0)
            {
                _interpolationTime = 1.0;
                _starving = true;
            }
            return true;
        }

        /// <summary>
        /// The spline's four frames, the outer ones doubled where there is none, and how far those count in its tangents: 1 with even
        /// windows, less beside a longer one (frames were lost there), so the motion keeps one speed across the seam.
        /// </summary>
        public void GetControlPoints(out BasisAvatarBuffer p0, out BasisAvatarBuffer p3, out float2 outerWeights)
        {
            p0 = Previous ?? Current;
            p3 = _staged.TryPeekOldest(out BasisAvatarBuffer peek) ? peek : Next;
            double window = Window(Current, Next);
            outerWeights = new float2(Outer(p0, Current, window), Outer(Next, p3, window));
        }

        /// <summary>Releases every frame and forgets the stream.</summary>
        public void Reset()
        {
            while (_staged.Count > 0)
            {
                Release(Pop());
            }
            if (Previous != null)
            {
                Release(Previous);
                Previous = null;
            }
            if (Current != null)
            {
                Release(Current);
                Current = null;
            }
            if (Next != null)
            {
                Release(Next);
                Next = null;
            }
            _link.Reset();
            _jitterFloor.Reset();
            _interpolationTime = _serverClock = _now = 0;
            _seenPackets = 0;
            _highestSequence = 0;
            _dynamicJitterDepth = BasisNetworkReceiver.MinJitterDepth;
            _playbackRate = 1f;
            _catchingUp = _starving = _directLink = false;
            _rough = _trimming = _uneven = false;
            _sinceGap = GapsForgotten;
            _newestStep = 0;
            _newestTime = _newestArrival = _shift = 0;
            _newestFrame = null;
            WindowChanged = false;
        }

        /// <summary>
        /// Playback goes on from the oldest staged frame: the time of the frames dropped before it would otherwise be crossed in one
        /// step, which grows with every frame dropped meanwhile.
        /// </summary>
        private void SkipToStaged()
        {
            if (Previous != null)
            {
                Release(Previous);
                Previous = null;
            }
            Release(Current);
            Release(Next);
            Current = Pop();
            Next = Pop();
            _interpolationTime = 0;
            _starving = false;
            WindowChanged = true;
        }

        private static int StageLimit => math.clamp(BasisNetworkReceiver.BufferCapacityBeforeCleanup, 1, MaxStage - 1);

        private double ArrivalOf(BasisAvatarBuffer frame) => frame.ReceivedAt > 0 ? frame.ReceivedAt : _now;

        private static bool Still(BasisAvatarBuffer a, BasisAvatarBuffer b)
        {
            if (math.distancesq(a.Position, b.Position) > 0.015f * 0.015f || math.abs(math.dot(a.Rotation, b.Rotation)) < 0.9999f)
            {
                return false;
            }
            // The slots after these are the finger joints, filled later from their channels.
            for (int i = 0; i < BasisBoneRotationCompression.WireBoneSlotCount; i++)
            {
                if (math.abs(math.dot(a.BoneRotations[i], b.BoneRotations[i])) < 0.9998f)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>A frame overtaken on the way, staged between its neighbours at its own time; false when playback has reached its place.</summary>
        private bool TryInsertLate(BasisAvatarBuffer late, int step)
        {
            int count = _staged.Count, at = count;
            while (at > 0 && _staged[at - 1].Step > step)
            {
                at--;
            }
            BasisAvatarBuffer before = at > 0 ? _staged[at - 1] : Next;
            if (before == null || before.Step == step)
            {
                return false;
            }
            _link.Arrived(step, ArrivalOf(late), _link.StepSeconds);
            if (at == count || before.Step > step || count >= StageLimit)
            {
                return false;
            }
            BasisAvatarBuffer after = _staged[at];
            late.ServerTimeSeconds = before.ServerTimeSeconds + (after.ServerTimeSeconds - before.ServerTimeSeconds) * (step - before.Step) / (after.Step - before.Step);
            late.Step = step;
            late.Missing = 0f;
            after.Missing = math.max(0f, after.Missing - 1f);
            _staged.Insert(at, late);
            return true;
        }

        /// <summary>
        /// A rough link's playback rate: toward the delay the link needs (<see cref="BasisRemotePoseLink.Need"/>), measured in time, so
        /// frames arriving in clumps do not move it. A stream with numbers missing plays this way too, as the server's thinning leaves
        /// uneven steps a frame count cannot measure. False on a link the steady buffer covers, which keeps the frame count's rate.
        /// </summary>
        private bool TryRoughRate(float floor, out float rate)
        {
            rate = 1f;
            double interval = Next.SecondsInterval > 0 ? Next.SecondsInterval : 0.05;
            double need = _link.Need(_now);
            double delay = _now - _link.OnTime(_newestStep) + _newestTime - (Current.ServerTimeSeconds + _interpolationTime * Window(Current, Next));
            bool gaps = _sinceGap < GapsForgotten && need > 0;

            if (!_rough)
            {
                _rough = gaps || need > (floor + 0.3) * interval;
            }
            else if (!gaps && need < (floor + 0.1) * interval && delay < (floor + 1.5) * interval)
            {
                _rough = false;
            }
            if (!_rough)
            {
                // What a gap or a rough spell left over, within the frame count's deadband, goes at a pace nobody sees.
                if (delay > (floor + 1.0) * interval)
                {
                    _trimming = _uneven;
                }
                else if (delay < (floor + 0.8) * interval)
                {
                    _trimming = _uneven = false;
                }
                return false;
            }
            _uneven = true;
            _trimming = false;
            // A player further off has more than the limit in the steady buffer already. Among gaps the measured need alone counts.
            double steady = gaps ? 0 : (floor + 1.2) * interval;
            double target = Math.Max(steady, Math.Min(need + DelayMargin * interval, MaxDelaySeconds));
            double over = delay - target;
            rate = 1f + (float)Math.Clamp(over, -MaxSlowDown, over > 0.2 ? MaxDrain : MaxSpeedUp);
            _dynamicJitterDepth = (float)(target / interval);
            _catchingUp = false;
            return true;
        }

        private float MissingStaged()
        {
            float missing = 0f;
            int count = _staged.Count;
            for (int i = 0; i < count; i++)
            {
                missing += _staged[i].Missing;
            }
            return missing;
        }

        private static double Window(BasisAvatarBuffer a, BasisAvatarBuffer b)
        {
            double window = b.ServerTimeSeconds - a.ServerTimeSeconds;
            return window > 1e-6 && window < 1e6 ? window : Math.Max(b.SecondsInterval, 1e-3);
        }

        private static float Outer(BasisAvatarBuffer a, BasisAvatarBuffer b, double window)
        {
            if (ReferenceEquals(a, b))
            {
                return 1f;
            }
            double outer = Window(a, b);
            return Math.Abs(outer - window) <= 0.01 * window ? 1f : (float)Math.Min(1.0, 2.0 * window / (window + outer));
        }

        private BasisAvatarBuffer Pop()
        {
            _staged.TryDequeueOldest(out BasisAvatarBuffer frame);
            return frame;
        }

        // A released buffer is another player's next, so the newest frame must not be compared against after that.
        private void Release(BasisAvatarBuffer frame)
        {
            if (ReferenceEquals(frame, _newestFrame))
            {
                _newestFrame = null;
            }
            BasisAvatarBufferPool.Release(frame);
        }
    }
}
