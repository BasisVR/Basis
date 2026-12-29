using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BTween
{
    /// <summary>
    /// Springs for the menu. One that is sent somewhere else on its way keeps its speed, there is only ever one of a kind on an
    /// object, and it works from the size or place the object has of its own. When something else moves the object in the
    /// meantime, that counts. Nothing runs while everything is at rest.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class UiMotion
    {
        private enum Kind
        {
            Scale,
            Slide,
            Turn,
            Fade,
        }
        private sealed class Spring
        {
            public Transform Target;
            public CanvasGroup Group;
            public Kind Kind;
            public float Value, Velocity, Goal, Stiffness, Damping, Delay;
            public Vector3 Rest, Applied;
            public Vector2 Offset;
            public bool Moving;
        }

        private const float MaxStep = 1f / 90f, KickSpeed = 2.2f, UsualPunch = 0.08f, TurnStiffness = UiLook.DrawerStiffness, TurnDamping = UiLook.DrawerDamping;

        private static readonly List<Spring> Springs = new List<Spring>();
        private static readonly Stack<Spring> Spare = new Stack<Spring>();
        [NoAutoStaticsCleanup] private static readonly Action<double> Ticker = Tick;
        private static double _last;

        private static bool Usable(Transform target) => Application.isPlaying && target != null;

        /// <summary>Sizes an object as a share of its own size.</summary>
        public static void Scale(Transform target, float goal, float stiffness = UiLook.ButtonStiffness, float damping = UiLook.ButtonDamping)
        {
            if (!Usable(target))
            {
                return;
            }
            if (UiLook.ReducedMotion)
            {
                goal = 1f;
            }
            Spring spring = Find(target, Kind.Scale);
            if (spring == null)
            {
                if (goal == 1f)
                {
                    return;
                }
                spring = Add(target, Kind.Scale, 1f);
            }
            Send(spring, goal, stiffness, damping);
        }
        /// <summary>Lets an object grow to its own size from a little smaller.</summary>
        public static void Open(Transform target, float from = UiLook.ClosedScale, float delay = 0f)
        {
            if (!Usable(target) || UiLook.ReducedMotion)
            {
                return;
            }
            Spring spring = Find(target, Kind.Scale) ?? Add(target, Kind.Scale, 1f);
            spring.Value = from;
            spring.Velocity = 0f;
            Send(spring, 1f, UiLook.DrawerStiffness, UiLook.DrawerDamping, delay);
            Apply(spring);
        }
        /// <summary>
        /// Shows something that was just built. It stays out of sight until its layout has come to rest, then fades in where it is.
        /// </summary>
        public static void Reveal(CanvasGroup group)
        {
            if (group == null || !Usable(group.transform))
            {
                return;
            }
            Spring spring = Find(group.transform, Kind.Fade) ?? Add(group.transform, Kind.Fade, 0f);
            spring.Group = group;
            spring.Value = spring.Velocity = 0f;
            Send(spring, 1f, UiLook.RevealStiffness, UiLook.RevealDamping, UiLook.RevealDelay);
            Apply(spring);
        }
        /// <summary>A short dip, for something that was used without being pressed.</summary>
        public static void Kick(Transform target, float punch = UsualPunch)
        {
            if (!Usable(target) || UiLook.ReducedMotion)
            {
                return;
            }
            Spring spring = Find(target, Kind.Scale) ?? Add(target, Kind.Scale, 1f);
            Send(spring, spring.Goal, UiLook.ButtonStiffness, UiLook.ButtonDamping);
            spring.Velocity -= KickSpeed * punch / UsualPunch;
            spring.Moving = true;
        }
        /// <summary>Brings an object to where it belongs from <paramref name="offset"/> away. A layout may still place it.</summary>
        public static void SlideIn(RectTransform target, Vector2 offset, float stiffness = UiLook.DrawerStiffness, float damping = UiLook.DrawerDamping, float delay = 0f)
        {
            if (!Usable(target) || UiLook.ReducedMotion || offset == Vector2.zero)
            {
                return;
            }
            Spring spring = Find(target, Kind.Slide);
            Vector2 rest = spring != null && spring.Moving ? (Vector2)spring.Rest : target.anchoredPosition;
            spring ??= Add(target, Kind.Slide, 1f);
            Begin(spring, rest, offset, Vector2.zero);
            Send(spring, 0f, stiffness, damping, delay);
            Apply(spring);
        }
        /// <summary>Moves an object to another place from wherever it is now.</summary>
        public static void Glide(RectTransform target, Vector2 to, float stiffness = UiLook.MarkerStiffness, float damping = UiLook.MarkerDamping)
        {
            if (target == null)
            {
                return;
            }
            Spring spring = Find(target, Kind.Slide);
            Vector2 from = target.anchoredPosition, offset = from - to;
            if (!Usable(target) || UiLook.ReducedMotion || offset == Vector2.zero)
            {
                Remove(spring);
                target.anchoredPosition = to;
                return;
            }
            Vector2 speed = spring != null && spring.Moving ? spring.Offset * spring.Velocity : Vector2.zero;
            spring ??= Add(target, Kind.Slide, 1f);
            Begin(spring, to, offset, speed);
            Send(spring, 0f, stiffness, damping);
            Apply(spring);
        }
        /// <summary>Turns an object to an angle.</summary>
        public static void Turn(Transform target, float angle, bool animate = true)
        {
            if (target == null)
            {
                return;
            }
            Spring spring = Find(target, Kind.Turn);
            if (!animate || !Usable(target) || UiLook.ReducedMotion)
            {
                Remove(spring);
                target.localRotation = Quaternion.Euler(0f, 0f, angle);
                return;
            }
            float now = Mathf.DeltaAngle(0f, target.localEulerAngles.z);
            if (spring == null)
            {
                if (Mathf.Approximately(now, angle))
                {
                    return;
                }
                spring = Add(target, Kind.Turn, 1f);
            }
            else if (spring.Rest.z == angle)
            {
                return;
            }
            spring.Rest = new Vector3(0f, 0f, angle);
            spring.Offset = new Vector2(now - angle, 0f);
            spring.Value = 1f;
            Send(spring, 0f, TurnStiffness, TurnDamping);
        }
        /// <summary>Puts an object back at its own size and place at once, as when it is hidden.</summary>
        public static void Settle(Transform target)
        {
            for (int Index = Springs.Count - 1; Index >= 0; Index--)
            {
                Spring spring = Springs[Index];
                if (!ReferenceEquals(spring.Target, target))
                {
                    continue;
                }
                if (target != null)
                {
                    spring.Value = spring.Kind == Kind.Scale || spring.Kind == Kind.Fade ? 1f : 0f;
                    Follow(spring);
                    Apply(spring);
                }
                Drop(Index);
            }
        }

        private static void Begin(Spring spring, Vector2 rest, Vector2 offset, Vector2 speed)
        {
            spring.Rest = rest;
            spring.Offset = offset;
            spring.Value = 1f;
            spring.Velocity = Vector2.Dot(speed, offset) / offset.sqrMagnitude;
        }
        private static void Send(Spring spring, float goal, float stiffness, float damping, float delay = 0f)
        {
            spring.Goal = goal;
            spring.Stiffness = stiffness;
            spring.Damping = damping;
            spring.Delay = delay;
            spring.Moving = true;
        }
        private static Spring Find(Transform target, Kind kind)
        {
            for (int Index = 0; Index < Springs.Count; Index++)
            {
                if (Springs[Index].Kind == kind && ReferenceEquals(Springs[Index].Target, target))
                {
                    return Springs[Index];
                }
            }
            return null;
        }
        private static Spring Add(Transform target, Kind kind, float value)
        {
            if (Springs.Count == 0)
            {
                BasisTweenManager.RegisterGroup(Ticker);
                _last = BasisTweenManager.Now;
            }
            Spring spring = Spare.Count > 0 ? Spare.Pop() : new Spring();
            spring.Target = target;
            spring.Kind = kind;
            spring.Value = value;
            spring.Goal = kind == Kind.Scale ? 1f : 0f;
            spring.Velocity = 0f;
            spring.Rest = spring.Applied = Now(target, kind);
            Springs.Add(spring);
            return spring;
        }
        private static void Remove(Spring spring)
        {
            int index = spring != null ? Springs.IndexOf(spring) : -1;
            if (index >= 0)
            {
                Drop(index);
            }
        }
        private static void Drop(int index)
        {
            Spring spring = Springs[index];
            Springs.RemoveAt(index);
            spring.Target = null;
            spring.Group = null;
            Spare.Push(spring);
        }
        private static Vector3 Now(Transform target, Kind kind) => kind switch
        {
            Kind.Scale => target.localScale,
            Kind.Slide => ((RectTransform)target).anchoredPosition,
            Kind.Fade => Vector3.zero,
            _ => target.localEulerAngles,
        };
        /// <summary>Whatever else sized or placed the object since the last step has set where it belongs.</summary>
        private static void Follow(Spring spring)
        {
            if (spring.Kind == Kind.Turn || spring.Kind == Kind.Fade)
            {
                return;
            }
            Vector3 now = Now(spring.Target, spring.Kind);
            if (!now.Equals(spring.Applied))
            {
                spring.Rest = now;
                if (spring.Kind == Kind.Scale)
                {
                    spring.Value = 1f;
                    spring.Velocity = 0f;
                }
            }
        }
        private static void Apply(Spring spring)
        {
            switch (spring.Kind)
            {
                case Kind.Scale:
                    spring.Target.localScale = new Vector3(spring.Rest.x * spring.Value, spring.Rest.y * spring.Value, spring.Rest.z);
                    break;
                case Kind.Slide:
                    ((RectTransform)spring.Target).anchoredPosition = (Vector2)spring.Rest + spring.Offset * spring.Value;
                    break;
                case Kind.Fade:
                    if (spring.Group != null)
                    {
                        spring.Group.alpha = Mathf.Clamp01(spring.Value);
                    }
                    return;
                default:
                    spring.Target.localRotation = Quaternion.Euler(0f, 0f, spring.Rest.z + spring.Offset.x * spring.Value);
                    return;
            }
            // Read back, since a place comes back a hair different from what was set.
            spring.Applied = Now(spring.Target, spring.Kind);
        }
        private static void Tick(double now)
        {
            float elapsed = (float)(now - _last);
            _last = now;
            for (int Index = Springs.Count - 1; Index >= 0; Index--)
            {
                Spring spring = Springs[Index];
                if (spring.Target == null)
                {
                    Drop(Index);
                    continue;
                }
                if (!spring.Moving)
                {
                    continue;
                }
                Follow(spring);
                float left = elapsed;
                if (spring.Delay > 0f)
                {
                    spring.Delay -= left;
                    left = Mathf.Max(-spring.Delay, 0f);
                }
                while (left > 0f)
                {
                    float step = Mathf.Min(left, MaxStep);
                    spring.Velocity += ((spring.Goal - spring.Value) * spring.Stiffness - spring.Velocity * spring.Damping) * step;
                    spring.Value += spring.Velocity * step;
                    left -= step;
                }
                bool settled = spring.Delay <= 0f && Mathf.Abs(spring.Goal - spring.Value) < 0.0005f && Mathf.Abs(spring.Velocity) < 0.005f;
                if (settled)
                {
                    spring.Value = spring.Goal;
                    spring.Velocity = 0f;
                    spring.Moving = false;
                }
                Apply(spring);
                if (settled && (spring.Kind != Kind.Scale || spring.Goal == 1f))
                {
                    Drop(Index);
                }
            }
        }
    }
}
