using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Highlight;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.UI;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// What one input shows about its target: the line from the hand and the dot where it will take
    /// hold. Also ticks the controller when a target lights up and when it is taken.
    /// </summary>
    public sealed class BasisInteractPointer
    {
        private const float DesktopDotOffAim = 0.6f;
        private const float CarryMargin = 1.1f;

        private readonly BasisInput _input;
        private readonly BasisPointerVisual.Shared _shared;
        private readonly BasisPointerVisual _visual = new BasisPointerVisual(false);
        public readonly BasisGrabCurve Curve = new BasisGrabCurve();

        private BasisInteractableObject _target;
        private bool _held;
        private BasisInteractableObject _grabbed;
        private Vector3 _grabbedAt;
        private bool _carrying;

        public BasisInteractPointer(BasisInput input, BasisPointerVisual.Shared shared)
        {
            _input = input;
            _shared = shared;
        }

        public void Destroy()
        {
            _visual.Destroy();
        }

        public void Hide()
        {
            Track(null, false);
            _carrying = false;
            _visual.Hide();
        }

        /// <summary>Keeps the spot a target was grabbed at. Call once a frame, whether or not anything is shown.</summary>
        public void TrackGrab(in BasisInteractInput state)
        {
            BasisInteractableObject grabbed = state.lastTarget != null && state.lastTarget.IsInteractingWith(_input) ? state.lastTarget : null;
            if (ReferenceEquals(grabbed, _grabbed))
            {
                return;
            }
            _grabbed = grabbed;
            if (grabbed != null)
            {
                _grabbedAt = grabbed.transform.InverseTransformPoint(state.targetPoint);
            }
        }

        public void Show(in BasisInteractInput state, bool desktopEye, bool showLine)
        {
            BasisInteractableObject target = state.lastTarget;
            bool held = target != null && target.IsInteractingWith(_input);
            bool lit = target != null && !held && target.IsHoveredBy(_input);
            if ((!held && !lit) || (desktopEye && (BasisPointerVisual.DesktopHidden || target.IsUnmarked)))
            {
                Hide();
                return;
            }

            Track(target, held);

            if (!BasisLocalCameraDriver.HasInstance || BasisLocalCameraDriver.CameraInstance == null)
            {
                _visual.Hide();
                return;
            }

            _shared.SetOverlay(BasisSettingsDefaults.GrabPointerOverlay.RawValue);
            Color color = BasisRaycastLineCustomization.InteractionLineColor ?? BasisHighlightAccent.For(target.Kind);
            BasisLocalCameraDriver.CameraInstance.transform.GetPositionAndRotation(out Vector3 eye, out Quaternion eyeRotation);

            bool reaching = lit && state.targetReach != BasisInteractReach.InHand;
            Vector3 flight = default;
            Vector3 flightBend = default;
            BasisPickupInteractable pickup = held ? target as BasisPickupInteractable : null;
            bool inPlace = pickup != null && pickup.HoldsInPlace;
            bool flying = pickup != null && !inPlace && pickup.TryGetFlight(out flight, out flightBend);
            Vector3 origin = BasisPointerVisual.BeamOrigin(_input.RaycastCoord.position, desktopEye);
            Vector3 grabbedAt = inPlace ? target.transform.TransformPoint(_grabbedAt) : default;
            float atHand = BasisPlayerInteract.AvatarScaledRange(BasisPickupInteractable.FlightNearDistance);
            _carrying = inPlace && Vector3.Distance(origin, grabbedAt) > (_carrying ? atHand : atHand * CarryMargin);
            if ((reaching || flying || _carrying) && showLine && (!desktopEye || BasisSettingsDefaults.GrabBeamDesktop.RawValue))
            {
                Vector3 end = flying ? flight : _carrying ? grabbedAt : state.targetPoint;
                if (flying)
                {
                    _visual.SetBend(flightBend);
                }
                else
                {
                    _visual.BendTowards(Curve.Bend(Curve.TrailAt(end), Vector3.Distance(origin, end)));
                }
                Vector3 aim = _input.RaycastCoord.rotation * Vector3.forward;
                Vector3 start = BasisPlayerInteract.RayVisualStart(origin, origin + aim * Vector3.Distance(origin, end));
                _visual.DrawLine(_shared, _input.InteractionLineRenderer, start, end, eye, BasisRaycastLineCustomization.InteractionLineColor ?? BasisHighlightAccent.AtHand(target.Kind), color);
            }
            else
            {
                _visual.HideLine();
            }

            bool wantsDot = BasisSettingsDefaults.GrabDotAlways.RawValue
                ? lit
                : reaching && (!desktopEye || Vector3.Angle(_input.BasisPointRaycaster.ray.direction, state.targetPoint - _input.BasisPointRaycaster.ray.origin) > DesktopDotOffAim);
            if (wantsDot)
            {
                _visual.DrawDot(_shared, state.targetPoint, BasisSettingsDefaults.GrabDotSize.RawValue, eye, eyeRotation, color);
            }
            else
            {
                _visual.HideDot();
            }
        }

        private void Track(BasisInteractableObject target, bool held)
        {
            if (ReferenceEquals(target, _target) && held == _held)
            {
                return;
            }

            bool taken = held && !_held;
            bool dropped = _held && !held;
            if (BasisSettingsDefaults.InteractionHaptics.RawValue)
            {
                if (taken)
                {
                    _input.PlayHaptic(0.05f, 0.4f, 0.5f);
                }
                else if (target != null && !dropped)
                {
                    _input.PlayHaptic(0.02f, 0.15f, 0.5f);
                }
            }

            _target = target;
            _held = held;
        }
    }
}
