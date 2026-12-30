using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// A pickup both hands can hold in VR: the other hand joins the hold instead of taking it over, and what is held
    /// then sits between both. Whoever listens hears one grab and one release.
    /// </summary>
    public class BasisTwoHandedPickupInteractable : BasisPickupInteractable
    {
        private const float MinimumSpan = 0.012f;

        private bool _twoHanded, _welded;
        private Quaternion _leftOffset, _rightOffset, _aim;

        protected override bool SwingsOnLine => false;
        protected override bool CanBeHeldAway => !_twoHanded;

        public override void OnInteractStart(BasisInput input)
        {
            if (!_twoHanded && Join(input)) return;
            base.OnInteractStart(input);
        }

        private bool Join(BasisInput input)
        {
            if (BasisDeviceManagement.IsUserInDesktop() || BasisNetworkModeration.PropGrabbingBlockedLocally) return false;
            bool isLeft = input == Inputs.leftHand.Source;
            if (!isLeft && input != Inputs.rightHand.Source) return false;

            BasisInputWrapper joining = isLeft ? Inputs.leftHand : Inputs.rightHand;
            BasisInputWrapper holding = isLeft ? Inputs.rightHand : Inputs.leftHand;
            if (joining.GetState() != BasisInteractInputState.Hovering || holding.GetState() != BasisInteractInputState.Interacting) return false;

            _welded = TryGetWeldHandPose(Inputs.leftHand, out _, out _) && TryGetWeldHandPose(Inputs.rightHand, out _, out _);
            if (!TryGetHand(Inputs.leftHand, out Pose left) || !TryGetHand(Inputs.rightHand, out Pose right)) return false;

            Inputs.ChangeStateByRole(joining.Role, BasisInteractInputState.Interacting);
            _twoHanded = true;
            _aim = transform.rotation;
            Measure(left, right);
            input.PlaySoundEffect("grab", SMModuleAudio.ActiveMenusVolume);
            return true;
        }

        private void Measure(Pose left, Pose right)
        {
            _leftOffset = Quaternion.Inverse(left.rotation) * _aim;
            _rightOffset = Quaternion.Inverse(right.rotation) * _aim;
        }

        public override void OnInteractEnd(BasisInput input)
        {
            if (!_twoHanded)
            {
                base.OnInteractEnd(input);
                return;
            }
            if (input == Inputs.leftHand.Source) Leave(Inputs.leftHand, Inputs.rightHand);
            else if (input == Inputs.rightHand.Source) Leave(Inputs.rightHand, Inputs.leftHand);
        }

        private void Leave(BasisInputWrapper leaving, BasisInputWrapper staying)
        {
            _twoHanded = false;
            if (IsHolding(leaving)) Inputs.ChangeStateByRole(leaving.Role, BasisInteractInputState.Ignored);
            if (IsHolding(staying)) RebaseHoldOntoSource(staying.BoneControl.InteractionWorldData.position, staying.BoneControl.InteractionWorldData.rotation);
        }

        public override void InputUpdate()
        {
            if (_twoHanded)
            {
                if (!IsHolding(Inputs.leftHand)) Leave(Inputs.leftHand, Inputs.rightHand);
                else if (!IsHolding(Inputs.rightHand)) Leave(Inputs.rightHand, Inputs.leftHand);
            }
            base.InputUpdate();
        }

        protected override void ApplyHeldPose(ref Vector3 position, ref Quaternion rotation)
        {
            if (_twoHanded)
            {
                // A T-pose has no palms to go by, and the wrist bones are turned differently.
                bool measureAnew = _welded && BasisLocalAvatarDriver.CurrentlyTposing;
                _welded &= !measureAnew;
                if (TryGetHand(Inputs.leftHand, out Pose left) && TryGetHand(Inputs.rightHand, out Pose right))
                {
                    if (measureAnew)
                    {
                        Measure(left, right);
                    }
                    _aim = Aim(left, right, _leftOffset, _rightOffset, _aim);
                    position = (left.position + right.position) * 0.5f;
                    rotation = _aim;
                }
                else
                {
                    transform.GetPositionAndRotation(out position, out rotation);
                }
            }
            EaseHeldPose(ref position, ref rotation);
            base.ApplyHeldPose(ref position, ref rotation);
        }

        /// <summary>The last say on where the hands put it.</summary>
        protected virtual void EaseHeldPose(ref Vector3 position, ref Quaternion rotation)
        {
        }

        private static bool IsHolding(BasisInputWrapper hand) =>
            hand.Source != null && hand.BoneControl != null && hand.GetState() == BasisInteractInputState.Interacting;

        private bool TryGetHand(BasisInputWrapper hand, out Pose pose)
        {
            pose = default;
            if (hand.Source == null || hand.BoneControl == null) return false;
            if (_welded)
            {
                if (!TryGetWeldHandPose(hand, out Vector3 position, out Quaternion rotation)) return false;
                pose = new Pose(position, rotation);
                return true;
            }
            pose = new Pose(hand.BoneControl.InteractionWorldData.position, hand.BoneControl.InteractionWorldData.rotation);
            return true;
        }

        /// <summary>The wrists turn it and the line between the hands levels it. Hands that meet or cross keep the last aim.</summary>
        internal static Quaternion Aim(Pose left, Pose right, Quaternion leftOffset, Quaternion rightOffset, Quaternion last)
        {
            Vector3 span = right.position - left.position;
            Quaternion a = left.rotation * leftOffset, b = right.rotation * rightOffset;
            // At a half turn the two possible averages disagree by 180 degrees.
            if (span.sqrMagnitude < MinimumSpan * MinimumSpan || Mathf.Abs(Quaternion.Dot(a, b)) <= 0.01f) return last;

            Quaternion average = Quaternion.Slerp(a, b, 0.5f);
            Vector3 side = span.normalized, wristRight = average * Vector3.right;
            if (Vector3.Dot(side, last * Vector3.right) < 0f) side = -side;
            return Vector3.Dot(wristRight, side) > -0.999f ? Quaternion.FromToRotation(wristRight, side) * average : last;
        }
    }
}
