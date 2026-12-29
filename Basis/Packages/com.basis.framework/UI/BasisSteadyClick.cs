using System;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// Keeps a hand pointer on what it was aimed at while its trigger moves. Pulling a trigger turns the hand by up to a couple of
    /// degrees, so the pointer rests on the point it had when the pull began until the ray is clearly somewhere else; a held press
    /// becomes a drag only once the ray has left that rest, and a dragged slider keeps its value while the trigger is let go.
    /// Offsets are degrees seen from the hand, on the surface that was aimed at.
    /// </summary>
    public sealed class BasisSteadyClick
    {
        /// <summary>Trigger travel above its rest that starts a pull, and below its peak that starts letting go. The rest is wherever the finger rests.</summary>
        public const float TriggerTravel = 0.04f;
        /// <summary>Seconds the rest takes to rise to a trigger held above it, so a resting or creeping finger is no pull.</summary>
        public const float RestSeconds = 0.25f;
        /// <summary>Seconds a pull has to reach the press.</summary>
        public const float PullSeconds = 0.35f;
        /// <summary>Seconds a pull may stand still before the pointer follows the ray again.</summary>
        public const float StallSeconds = 0.08f;
        private const float StallTravel = 0.01f;
        /// <summary>Seconds the let-go of a dragged control has to reach the release.</summary>
        public const float LetGoSeconds = 0.25f;
        /// <summary>Degrees the ray may leave the rest point during a pull.</summary>
        public const float PullSlack = 3f;
        /// <summary>Degrees it may leave where it was at the press before the press is a drag.</summary>
        public const float PressSlack = 2.5f;
        /// <summary>The same for a slider or another control that follows the pointer.</summary>
        public const float FineSlack = 0.75f;
        /// <summary>Degrees a second past which the hand is on its way somewhere: a pull then holds nothing.</summary>
        public const float SweepSpeed = 10f;
        /// <summary>Seconds that speed is averaged over, for a tremor to cancel out.</summary>
        public const float SpeedSeconds = 0.1f;
        /// <summary>How much of what a slider's rest held back is made up for by each degree moved on.</summary>
        public const float CatchUp = 0.5f;

        public enum Step
        {
            /// <summary>The pointer is where the ray is.</summary>
            Follow,
            /// <summary>The pointer is <see cref="X"/> and <see cref="Y"/> degrees from the rest point.</summary>
            Hold,
        }

        private enum Phase
        {
            Free,
            Pull,
            Press,
            Drag,
            LetGo,
        }

        private Phase _phase;
        private float _rest = 1f;
        private float _peak;
        private float _time;
        private float _stalled;
        private bool _spent;
        private bool _fresh = true;
        private bool _jumped;
        private float _speedX, _speedY;
        private float _lagX, _lagY;
        private float _rayX, _rayY;

        public float X { get; private set; }
        public float Y { get; private set; }
        public bool Down { get; private set; }
        /// <summary>The held press has moved far enough to drag.</summary>
        public bool Dragging => _phase == Phase.Drag || _phase == Phase.LetGo;
        /// <summary>The pointer stands on a rest point, which has to be kept.</summary>
        public bool Holding => _phase != Phase.Free;

        public void Reset()
        {
            _phase = Phase.Free;
            _rest = 1f;
            _spent = false;
            _fresh = true;
            _jumped = true;
            Down = false;
            X = Y = _speedX = _speedY = _lagX = _lagY = 0f;
        }

        /// <param name="rayX">Where the ray is, in degrees from the rest point (from last frame's point while nothing is held).</param>
        /// <param name="steady">What the ray was on last frame may be held.</param>
        /// <param name="fine">It follows the pointer while pressed.</param>
        public Step Next(float trigger, float press, float release, float rayX, float rayY, float seconds, bool steady, bool fine)
        {
            // A trigger already down as the pointer arrives presses nothing here.
            bool wasDown = _fresh ? trigger >= press : Down;
            if (_fresh)
            {
                _fresh = false;
                _rest = trigger;
            }
            Down = wasDown ? trigger >= Math.Min(release, press) : trigger >= press;
            if (wasDown && !Down)
            {
                bool still = _phase == Phase.Press || _phase == Phase.LetGo;
                _phase = Phase.Free;
                _rest = trigger;
                _spent = false;
                _jumped = still;
                _speedX = _speedY = 0f;
                return still ? Step.Hold : Step.Follow;
            }
            if (_phase == Phase.Free)
            {
                return FromFree(trigger, rayX, rayY, seconds, steady, wasDown);
            }
            if (_phase == Phase.Pull)
            {
                return Pull(trigger, rayX, rayY, seconds, steady);
            }
            if (_phase == Phase.Press)
            {
                if (Far(rayX - _rayX, rayY - _rayY, fine ? FineSlack : PressSlack))
                {
                    _phase = Phase.Drag;
                    _peak = trigger;
                    _lagX = fine ? rayX : 0f;
                    _lagY = fine ? rayY : 0f;
                    X = rayX - _lagX;
                    Y = rayY - _lagY;
                    _rayX = rayX;
                    _rayY = rayY;
                }
                return Step.Hold;
            }
            return Drag(trigger, rayX, rayY, seconds, fine);
        }

        private Step FromFree(float trigger, float rayX, float rayY, float seconds, bool steady, bool wasDown)
        {
            if (_jumped)
            {
                _jumped = false;
                rayX = rayY = 0f;
            }
            float blend = seconds > 0f ? seconds / (seconds + SpeedSeconds) : 0f;
            _speedX += ((seconds > 0f ? rayX / seconds : 0f) - _speedX) * blend;
            _speedY += ((seconds > 0f ? rayY / seconds : 0f) - _speedY) * blend;
            _rest = Math.Min(trigger, _rest + (trigger - _rest) * Math.Min(1f, seconds / RestSeconds));
            if (trigger - _rest < TriggerTravel)
            {
                _spent = false;
            }
            else if (!_spent && !wasDown)
            {
                _spent = true;
                if (steady && !Far(_speedX, _speedY, SweepSpeed) && !Far(rayX, rayY, PullSlack))
                {
                    _phase = Phase.Pull;
                    _time = _stalled = 0f;
                    _peak = trigger;
                    X = Y = 0f;
                    return Pull(trigger, rayX, rayY, seconds, true);
                }
            }
            if (Down && !wasDown && steady)
            {
                // Pressed where the ray is: that is the rest point from here on.
                _phase = Phase.Press;
                X = Y = _rayX = _rayY = 0f;
            }
            return Step.Follow;
        }

        private Step Pull(float trigger, float rayX, float rayY, float seconds, bool steady)
        {
            _time += seconds;
            _stalled += seconds;
            if (trigger >= _peak + StallTravel)
            {
                _peak = trigger;
                _stalled = 0f;
            }
            if (!steady || Far(rayX, rayY, PullSlack))
            {
                _phase = Down && steady ? Phase.Press : Phase.Free;
                X = Y = _rayX = _rayY = _speedX = _speedY = 0f;
                return Step.Follow;
            }
            if (Down)
            {
                _phase = Phase.Press;
                _rayX = rayX;
                _rayY = rayY;
            }
            else if (_time > PullSeconds || _stalled > StallSeconds || trigger - _rest < TriggerTravel)
            {
                _phase = Phase.Free;
                _speedX = _speedY = 0f;
                return Step.Follow;
            }
            return Step.Hold;
        }

        private Step Drag(float trigger, float rayX, float rayY, float seconds, bool fine)
        {
            _peak = Math.Max(_peak, trigger);
            if (_phase == Phase.LetGo)
            {
                _time += seconds;
                if (_time <= LetGoSeconds && _peak - trigger >= TriggerTravel && !Far(rayX - _rayX, rayY - _rayY, PressSlack))
                {
                    return Step.Hold;
                }
                _phase = Phase.Drag;
                _peak = trigger;
                _lagX = rayX - X;
                _lagY = rayY - Y;
                _rayX = rayX;
                _rayY = rayY;
            }
            else if (fine && _peak - trigger >= TriggerTravel)
            {
                _phase = Phase.LetGo;
                _time = 0f;
                return Step.Hold;
            }
            float moved = Length(rayX - _rayX, rayY - _rayY) * CatchUp;
            float lag = Length(_lagX, _lagY);
            float keep = lag > moved ? 1f - moved / lag : 0f;
            _lagX *= keep;
            _lagY *= keep;
            _rayX = rayX;
            _rayY = rayY;
            X = rayX - _lagX;
            Y = rayY - _lagY;
            return Step.Hold;
        }

        private static bool Far(float x, float y, float limit) => x * x + y * y > limit * limit;
        private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }
}
