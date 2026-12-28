using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Device_Management;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// Holds the ray of a hand on the point of the UI it was aimed at while the trigger is pulled (<see cref="BasisSteadyClick"/>).
    /// The rest point is kept in the canvas's own space, so a menu, a prop or a body that moves takes it along. Everything reads
    /// the one <see cref="ray"/>, so what is lit is what a press clicks.
    /// </summary>
    public partial class BasisPointRaycaster
    {
        private readonly BasisSteadyClick _steady = new BasisSteadyClick();
        private Transform _steadySurface;
        private Vector3 _steadyPoint;
        private Graphic _steadyGraphic;
        private Transform _steadyGraphicSurface;
        private bool _steadyExact;
        private bool _steadyFine;
        private bool _steadyFollowing = true;
        private bool _steadyWasDown;
        private int _steadyFrame = -1;
        private Ray _steadyHand;

        /// <summary>A press, or the pull before it, rests on the point it was aimed at.</summary>
        public bool SteadyHolding => _steadySurface != null && _steady.Holding;

        /// <summary>That press has moved far enough to be a drag.</summary>
        public bool SteadyDragging => _steady.Dragging;

        private Ray SteadyRay(Ray hand)
        {
            _steadyHand = hand;
            _steadyWasDown = _steady.Down;
            if (_steadySurface == null)
            {
                if (!ReferenceEquals(_steadySurface, null))
                {
                    ResetSteady();
                }
                return hand;
            }
            if (_steadyFrame < Time.frameCount - 1 || !UseWorldPosition || _mode == ControlMode.Placement
                || !BasisSettingsDefaults.SteadyClicking.RawValue || !_steadySurface.gameObject.activeInHierarchy
                || BasisPlayerInteract.IsDesktopCenterEye(BasisInput))
            {
                ResetSteady();
                return hand;
            }
            Vector3 toRest = _steadySurface.TransformPoint(_steadyPoint) - hand.origin;
            float distance = toRest.magnitude;
            Vector3 rest = toRest / Mathf.Max(distance, 1e-4f);
            Vector3 up = Vector3.ProjectOnPlane(_steadySurface.up, rest);
            float along = Vector3.Dot(hand.direction, rest);
            if (distance < 1e-3f || along < 0.5f || up.sqrMagnitude < 1e-12f)
            {
                ResetSteady();
                return hand;
            }
            up = up.normalized;
            Vector3 right = Vector3.Cross(up, rest);
            BasisSteadyClick.Step step = _steady.Next(BasisInput.CurrentInputState.Trigger, BasisTriggerPressure.UIClickPressThreshold,
                BasisTriggerPressure.UIClickReleaseThreshold, Vector3.Dot(hand.direction, right) / along * Mathf.Rad2Deg,
                Vector3.Dot(hand.direction, up) / along * Mathf.Rad2Deg, Time.unscaledDeltaTime, !_steadyExact, _steadyFine);
            _steadyFollowing = step == BasisSteadyClick.Step.Follow;
            if (_steadyFollowing)
            {
                return hand;
            }
            return new Ray(hand.origin, rest + right * (_steady.X * Mathf.Deg2Rad) + up * (_steady.Y * Mathf.Deg2Rad));
        }

        /// <summary>
        /// A press only goes where the hand itself points once what it was aimed at is no longer there: another canvas stands in
        /// the way of the held ray, or it has become a control that takes no holding. The ray is then the hand's again.
        /// </summary>
        public bool LetGoOfHeld(BasisUIRaycast ui)
        {
            if (_steadyFollowing || _steadyWasDown || _steadySurface == null)
            {
                return false;
            }
            Transform surface = null;
            if (ui.HadRaycastUITarget && ui.WasCorrectLayer && ui.SortedGraphics.Count != 0)
            {
                Graphic graphic = ui.SortedGraphics[0].graphic;
                surface = SurfaceOf(graphic);
                if (surface == _steadySurface && BasisExactClick.On(graphic))
                {
                    surface = null;
                }
            }
            else if (ui.HadToolkitPanelTarget && ui.WasCorrectLayer)
            {
                surface = ui.HitToolkitPanel.transform;
            }
            if (surface == _steadySurface)
            {
                return false;
            }
            ResetSteady();
            ray = _steadyHand;
            CastRay();
            return true;
        }

        /// <summary>Takes note of where this frame's ray met a canvas or a panel.</summary>
        public void RestOnUI(BasisUIRaycast ui)
        {
            _steadyFrame = Time.frameCount;
            if (_steadySurface != null && !_steadyFollowing)
            {
                return;
            }
            Transform surface;
            Vector3 point;
            if (ui.HadRaycastUITarget && ui.WasCorrectLayer && ui.SortedGraphics.Count != 0)
            {
                BasisRaycastUIHitData hit = ui.SortedGraphics[0];
                if (hit.graphic != _steadyGraphic)
                {
                    LookAt(hit.graphic);
                }
                else if (hit.graphic != null && !_steady.Down && BasisInput.CurrentInputState.Trigger > 0f)
                {
                    _steadyExact = BasisExactClick.On(hit.graphic);
                }
                surface = _steadyGraphicSurface;
                point = hit.worldHitPosition;
            }
            else if (ui.HadToolkitPanelTarget && ui.WasCorrectLayer)
            {
                surface = ui.HitToolkitPanel.transform;
                point = ui.ToolkitSurfacePoint;
                _steadyGraphic = null;
                _steadyExact = _steadyFine = false;
            }
            else
            {
                if (_steadySurface != null && !_steady.Holding)
                {
                    ResetSteady();
                }
                return;
            }
            if (surface == null)
            {
                ResetSteady();
                return;
            }
            _steadySurface = surface;
            _steadyPoint = surface.InverseTransformPoint(point);
        }

        private void LookAt(Graphic graphic)
        {
            _steadyGraphic = graphic;
            _steadyGraphicSurface = SurfaceOf(graphic);
            _steadyExact = graphic != null && BasisExactClick.On(graphic);
            GameObject drag = graphic != null ? ExecuteEvents.GetEventHandler<IDragHandler>(graphic.gameObject) : null;
            _steadyFine = drag != null && !drag.TryGetComponent(out ScrollRect _);
        }

        private static Transform SurfaceOf(Graphic graphic)
        {
            Canvas canvas = graphic != null ? graphic.canvas : null;
            return canvas != null ? canvas.rootCanvas.transform : null;
        }

        private void ResetSteady()
        {
            _steady.Reset();
            _steadySurface = null;
            _steadyGraphic = null;
            _steadyFollowing = true;
        }
    }
}
