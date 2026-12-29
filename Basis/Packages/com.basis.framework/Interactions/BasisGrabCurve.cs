using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// The curve a moving hand puts in its beam. The line bows the way the hand moves and is straight
    /// again as soon as the hand is still. A pickup taken mid-swing flies along it.
    /// </summary>
    public sealed class BasisGrabCurve
    {
        private const float Gain = 3f;
        private const float MaxShare = 0.9f;
        private const float SettleTime = 0.08f;
        private const float FollowTime = 0.03f;
        private const float JumpDegrees = 30f;

        private bool _tracking;
        private Ray _aim;
        private Ray _trail;
        private Vector3 _player;

        /// <summary>Takes this frame's aim. Call once a frame, whether or not anything is pointed at.</summary>
        public void Track(Ray aim, float time)
        {
            // Walking carries the hand along too, which is not a swing.
            Vector3 player = BasisLocalPlayer.localToWorldMatrix.GetPosition();
            Vector3 walked = player - _player;
            _player = player;
            _aim.origin += walked;
            _trail.origin += walked;

            // A snap turn or a teleport is not a swing.
            float reach = BasisPlayerInteract.AvatarScaledRange(1f);
            if (!_tracking || Vector3.Angle(_aim.direction, aim.direction) > JumpDegrees || (_aim.origin - aim.origin).sqrMagnitude > reach * reach)
            {
                _tracking = true;
                _trail = aim;
            }
            _aim = aim;

            float share = 1f - Mathf.Exp(-time / SettleTime);
            _trail = new Ray(Vector3.Lerp(_trail.origin, aim.origin, share), Vector3.Slerp(_trail.direction, aim.direction, share));
        }

        /// <summary>Where the trailing aim is, as far out as <paramref name="point"/>.</summary>
        public Vector3 TrailAt(Vector3 point) => _trail.GetPoint(Depth(_trail, point));

        /// <summary>
        /// How far the middle control point of the curve sits off the straight line, for a hand that has
        /// moved its aim here from <paramref name="from"/>.
        /// </summary>
        public Vector3 Bend(Vector3 from, float length)
        {
            if (!_tracking || length < 1e-3f || !BasisSettingsDefaults.InteractionMotion.RawValue)
            {
                return Vector3.zero;
            }

            Vector3 moved = _aim.GetPoint(Depth(_aim, from)) - from;
            Vector3 bend = moved * (Gain * BasisSettingsDefaults.ActiveGrabCurve.RawValue);

            // Eases into its limit, so a wide sweep keeps answering instead of hitting a stop.
            return bend / (1f + bend.magnitude / (length * MaxShare));
        }

        /// <summary>Takes the shake out of the hand without overshooting.</summary>
        public static Vector3 Follow(Vector3 bend, Vector3 wanted, float time)
        {
            return Vector3.Lerp(bend, wanted, 1f - Mathf.Exp(-time / FollowTime));
        }

        /// <summary>How far the curve is off the straight line, <paramref name="t"/> of the way along.</summary>
        public static Vector3 Offset(Vector3 bend, float t) => bend * (2f * t * (1f - t));

        private static float Depth(Ray ray, Vector3 point) => Mathf.Max(0f, Vector3.Dot(point - ray.origin, ray.direction));
    }
}
