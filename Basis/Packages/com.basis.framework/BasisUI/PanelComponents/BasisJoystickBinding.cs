using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>One of the two directions of a thumbstick that a slider can have.</summary>
    public enum BasisStickAxis
    {
        /// <summary>Up raises the value, down lowers it.</summary>
        Vertical,
        /// <summary>Right raises the value, left lowers it.</summary>
        Horizontal,
    }

    /// <summary>Something a thumbstick can move once it is handed to <see cref="BasisPanelJoystickBind"/>.</summary>
    public abstract class BasisJoystickTarget
    {
        /// <summary>What it is called in the list of what is on a stick.</summary>
        public abstract string Label { get; }
        /// <summary>False once there is nothing left to move, which gives the stick back.</summary>
        public abstract bool IsAlive { get; }
        /// <summary>False while it cannot be used. It keeps its stick, and rests.</summary>
        public virtual bool CanMove => true;
        public abstract float Current { get; }

        /// <summary>The same slider, which has one stick at a time.</summary>
        public abstract bool IsSameAs(BasisJoystickTarget other);
        /// <summary>Asked every frame, because a range can move.</summary>
        /// <returns>False without a range to move through.</returns>
        public abstract bool TryReadRange(out float min, out float max, out bool wholeNumbers);
        /// <summary>The stick has left its centre.</summary>
        public abstract void Begin();
        /// <summary>Puts a value in force without saving it.</summary>
        /// <param name="notify">True at a fixed rate rather than every frame, for listeners that rebuild real resources.</param>
        public abstract void Move(float value, bool notify);
        /// <summary>The stick is back at its centre: the value to keep.</summary>
        public abstract void End(float value);
    }

    /// <summary>One direction of one hand's thumbstick, and what it moves.</summary>
    public sealed class BasisJoystickBinding
    {
        private float _value, _nextNotify;
        private bool _invert;

        internal BasisJoystickBinding(BasisBoneTrackedRole role, BasisStickAxis axis)
        {
            Role = role;
            Axis = axis;
        }

        public BasisBoneTrackedRole Role { get; }
        public BasisStickAxis Axis { get; }
        /// <summary>What it moves, or null while it is free.</summary>
        public BasisJoystickTarget Target { get; private set; }
        /// <summary>The stick is over, and the value on its way.</summary>
        public bool Sweeping { get; private set; }
        /// <summary>Seconds across the whole range, or null for the setting.</summary>
        internal float? SweepSeconds { get; private set; }

        internal void Take(BasisJoystickTarget target, bool invert, float? sweepSeconds)
        {
            Target = target;
            SweepSeconds = sweepSeconds;
            _invert = invert;
        }

        internal void Drop()
        {
            BasisJoystickTarget target = Target;
            bool sweeping = Sweeping;
            Target = null;
            Sweeping = false;
            if (sweeping && target.IsAlive)
            {
                target.End(_value);
            }
        }

        /// <param name="push">From -1 to 1, past the dead zone.</param>
        internal void Advance(float push, float sweepSeconds, float deltaTime, float now, float notifyInterval)
        {
            if (push == 0f || !Target.TryReadRange(out float min, out float max, out bool wholeNumbers))
            {
                if (Sweeping)
                {
                    Sweeping = false;
                    Target.End(_value);
                }
                return;
            }
            if (!Sweeping)
            {
                Sweeping = true;
                _value = Mathf.Clamp(Target.Current, min, max);
                _nextNotify = 0f;
                Target.Begin();
            }

            // Squared response: the range is crossed in the sweep time at full deflection,
            // while a nudge off centre creeps, which is where tuning actually happens.
            float step = push * Mathf.Abs(push) * ((max - min) / sweepSeconds) * deltaTime;
            _value = Mathf.Clamp(_value + (_invert ? -step : step), min, max);
            bool notify = now >= _nextNotify;
            if (notify)
            {
                _nextNotify = now + notifyInterval;
            }
            Target.Move(wholeNumbers ? Mathf.Round(_value) : _value, notify);
        }
    }
}
