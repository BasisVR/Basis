using Basis.BasisUI;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// How something held at a distance trails the hand: like the end of the bent beam, on the spring a held
    /// menu has. Works in the player's frame, so walking and turning are not swings.
    /// </summary>
    public struct BasisHeldSwing
    {
        /// <summary>What is held nearer than this is at the hand: no line and no swing.</summary>
        public const float NearMetres = 0.3f;
        private const float AwayMargin = 1.1f;
        private const float SlackShare = 0.35f;
        private const float LongestStep = 1f / 240f;
        private const float LongestFrame = 0.1f;
        private const float JumpDegrees = 30f;
        private const float StickStepsPerSecond = 3.75f;
        private const float LeastMetres = 0.01f;

        private BasisMenuSwing _swing;
        private bool _tracking;
        private Vector3 _hand;
        private Vector3 _aim;

        /// <summary>How much the line gives now. Zero holds things rigidly.</summary>
        public static float Give => BasisSettingsDefaults.InteractionMotion.RawValue ? BasisSettingsDefaults.ActiveGrabCurve.RawValue : 0f;

        /// <param name="was">Whether it was away until now. It must get a little further out to become so.</param>
        public static bool IsAway(float distance, float metre, bool was) => distance > NearMetres * metre * (was ? 1f : AwayMargin);

        /// <summary>Forgets the swing. The next one starts from rest.</summary>
        public void Stop() => _tracking = false;

        /// <summary>How far the held point is off <paramref name="aim"/>, where the hand alone would put it.</summary>
        /// <param name="beam">The length of the beam, where it does not start at <paramref name="hand"/>.</param>
        public Vector3 Follow(Vector3 hand, Vector3 aim, float give, float metre, float time, float beam = float.MaxValue)
        {
            float slack = (Mathf.Min(Vector3.Distance(hand, aim), beam) - NearMetres * metre) * SlackShare;
            // A snap turn or a teleport is not a swing.
            bool jumped = _tracking && (Vector3.Angle(_aim - _hand, aim - hand) > JumpDegrees || (hand - _hand).sqrMagnitude > metre * metre);
            if (!_tracking || jumped || give <= 0f || slack <= 0f)
            {
                _tracking = true;
                _swing.Take(aim);
            }
            else if (time > 0f)
            {
                // The aim moves on within the frame too, or a slow frame would trail less than a quick one.
                time = Mathf.Min(time, LongestFrame);
                int steps = Mathf.CeilToInt(time / LongestStep);
                for (int index = 1; index <= steps; index++)
                {
                    _swing.Pull(Vector3.Lerp(_aim, aim, index / (float)steps), give, slack, time / steps);
                }
            }
            _hand = hand;
            _aim = aim;
            return _swing.Point - aim;
        }

        /// <summary>The distance after the stick has pushed for <paramref name="time"/>. The limits are the pickup's own, for an avatar of the usual size.</summary>
        /// <param name="step">Metres of one step of the mouse wheel.</param>
        public static float Push(float distance, float push, float step, float min, float max, float metre, float time)
        {
            float next = distance + push * StickStepsPerSecond * step * metre * time;
            return BasisPickupInteractable.StepZoopDistance(distance, next, Mathf.Max(min, LeastMetres) * metre, max * metre);
        }
    }
}
