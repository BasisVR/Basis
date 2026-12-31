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

        private readonly BasisInput _input;
        private readonly BasisPointerVisual.Shared _shared;
        private readonly BasisPointerVisual _visual = new BasisPointerVisual(false);
        public readonly BasisGrabCurve Curve = new BasisGrabCurve();

        private BasisInteractableObject _target;
        private bool _held;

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
            _visual.Hide();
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
            Vector3 heldAim = default;
            BasisPickupInteractable pickup = held ? target as BasisPickupInteractable : null;
            bool away = pickup != null && pickup.TryGetHeldLine(out flight, out heldAim);
            bool flying = !away && pickup != null && pickup.TryGetFlight(out flight, out flightBend);
            if ((reaching || flying || away) && showLine && (!desktopEye || BasisSettingsDefaults.GrabBeamDesktop.RawValue))
            {
                Vector3 origin = BasisPointerVisual.BeamOrigin(_input.RaycastCoord.position, desktopEye);
                Vector3 end = flying || away ? flight : state.targetPoint;
                Vector3 aim = _input.RaycastCoord.rotation * Vector3.forward;
                Vector3 start = BasisPlayerInteract.RayVisualStart(origin, origin + aim * Vector3.Distance(origin, end));
                if (away)
                {
                    // It leaves the hand towards where the hand wants it and ends where it is.
                    _visual.BendTowards(BasisHeldSwing.Give > 0f ? BasisMenuSwing.Bend(start, (heldAim - start).normalized, end) : Vector3.zero);
                }
                else if (flying)
                {
                    _visual.SetBend(flightBend);
                }
                else
                {
                    _visual.BendTowards(Curve.Bend(Curve.TrailAt(end), Vector3.Distance(origin, end)));
                }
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
