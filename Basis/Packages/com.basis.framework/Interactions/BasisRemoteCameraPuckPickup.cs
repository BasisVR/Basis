using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>The pickup on another player's shared camera puck. It eases the hand by this person's own setting.</summary>
    public class BasisRemoteCameraPuckPickup : BasisTwoHandedPickupInteractable
    {
        private BasisGrabbedCameraSmoothing _smoothing;

        /// <summary>A new hold starts where the hand is.</summary>
        public void RestartSmoothing() => _smoothing.Restart();

        protected override void EaseHeldPose(ref Vector3 position, ref Quaternion rotation) =>
            _smoothing.Ease(ref position, ref rotation, BasisGrabbedCameraSmoothing.Seconds, Time.deltaTime);
    }
}
