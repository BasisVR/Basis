using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Highlight;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// What one input shows about its target: the line from the hand and the dot where it will take
    /// hold. Also ticks the controller when a target lights up and when it is taken.
    /// </summary>
    public sealed class BasisInteractPointer
    {
        /// <summary>Assets every pointer uses.</summary>
        public sealed class Shared
        {
            private const string MarkMaterialAddress = "Interactable/InteractMarkMat.mat";

            public readonly Material MarkMaterial;
            public readonly Material LineMaterial;
            public readonly Mesh Quad;
            public readonly int Layer = LayerMask.NameToLayer("UI");

            private const float LineAlpha = 0.85f;

            private static readonly int DepthTestId = Shader.PropertyToID("_ZTest");
            private static readonly int LineColorId = Shader.PropertyToID("_BaseColor");
            private static readonly int MarkColorId = Shader.PropertyToID("_FillColor");

            private AsyncOperationHandle<Material> _markHandle;
            private bool _overlay;
            private Color _color;

            public Shared()
            {
                _markHandle = Addressables.LoadAssetAsync<Material>(MarkMaterialAddress);
                MarkMaterial = new Material(_markHandle.WaitForCompletion());
                LineMaterial = new Material(BasisPlayerInteract.LineMaterial);
                Quad = new Mesh
                {
                    name = "InteractMark",
                    vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
                    uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                    triangles = new[] { 0, 2, 1, 2, 3, 1 },
                };
            }

            /// <summary>Draws the line and the dot over everything instead of only where nothing covers them.</summary>
            public void SetOverlay(bool overlay)
            {
                if (overlay == _overlay)
                {
                    return;
                }
                _overlay = overlay;
                float test = (float)(overlay ? CompareFunction.Always : CompareFunction.LessEqual);
                MarkMaterial.SetFloat(DepthTestId, test);
                LineMaterial.SetFloat(DepthTestId, test);
            }

            public void SetColor(Color color)
            {
                if (color == _color)
                {
                    return;
                }
                _color = color;
                MarkMaterial.SetColor(MarkColorId, color);
                color.a = LineAlpha;
                LineMaterial.SetColor(LineColorId, color);
            }

            public void Release()
            {
                Object.Destroy(MarkMaterial);
                Object.Destroy(LineMaterial);
                Object.Destroy(Quad);
                if (_markHandle.IsValid())
                {
                    _markHandle.Release();
                }
            }
        }

        public const int LinePoints = 24;
        private const float LineStartWidth = 0.014f;
        private const float LineEndWidth = 0.006f;
        private const float LineStartDegrees = 0.22f;
        private const float LineEndDegrees = 0.16f;

        private const float DotDegrees = 0.55f;
        private const float DesktopDotOffAim = 0.6f;
        private const float DotLift = 0.985f;

        private readonly BasisInput _input;
        private readonly Shared _shared;
        private readonly Vector3[] _linePositions = new Vector3[LinePoints];

        private MeshRenderer _dot;
        private LineRenderer _line;

        private bool _curving;
        private Vector3 _bend;
        public readonly BasisGrabCurve Curve = new BasisGrabCurve();

        private BasisInteractableObject _target;
        private bool _held;

        public BasisInteractPointer(BasisInput input, Shared shared)
        {
            _input = input;
            _shared = shared;
        }

        public void Destroy()
        {
            HideLine();
            if (_dot != null)
            {
                Object.Destroy(_dot.gameObject);
            }
        }

        public void Hide()
        {
            Track(null, false);
            HideLine();
            SetActive(_dot, false);
        }

        public void HideLine()
        {
            _curving = false;
            if (_input != null && _input.InteractionLineRenderer != null)
            {
                _input.InteractionLineRenderer.enabled = false;
            }
        }

        public void Show(in BasisInteractInput state, bool desktopEye, bool showLine)
        {
            BasisInteractableObject target = state.lastTarget;
            bool held = target != null && target.IsInteractingWith(_input);
            bool lit = target != null && !held && target.IsHoveredBy(_input);
            if (!held && !lit)
            {
                Hide();
                return;
            }

            Track(target, held);

            _shared.SetOverlay(BasisSettingsDefaults.GrabPointerOverlay.RawValue);
            _shared.SetColor(BasisHighlightAccent.Current);

            if (!BasisLocalCameraDriver.HasInstance || BasisLocalCameraDriver.CameraInstance == null)
            {
                HideLine();
                SetActive(_dot, false);
                return;
            }

            BasisLocalCameraDriver.CameraInstance.transform.GetPositionAndRotation(out Vector3 eye, out Quaternion eyeRotation);

            bool reaching = lit && state.targetReach != BasisInteractReach.InHand;
            Vector3 flight = default;
            Vector3 flightBend = default;
            bool flying = held && target is BasisPickupInteractable pickup && pickup.TryGetFlight(out flight, out flightBend);
            if ((reaching || flying) && showLine && (!desktopEye || BasisSettingsDefaults.GrabBeamDesktop.RawValue))
            {
                if (flying)
                {
                    _bend = flightBend;
                }
                else
                {
                    Vector3 bend = Curve.Bend(Curve.TrailAt(state.targetPoint), Vector3.Distance(BeamOrigin(desktopEye), state.targetPoint));
                    _bend = _curving ? BasisGrabCurve.Follow(_bend, bend, Time.deltaTime) : bend;
                }
                _curving = true;
                DrawLine(flying ? flight : state.targetPoint, eye, desktopEye);
            }
            else
            {
                HideLine();
            }

            float dotSize = BasisSettingsDefaults.GrabDotSize.RawValue;
            bool wantsDot = BasisSettingsDefaults.GrabDotAlways.RawValue
                ? lit
                : reaching && (!desktopEye || Vector3.Angle(_input.BasisPointRaycaster.ray.direction, state.targetPoint - _input.BasisPointRaycaster.ray.origin) > DesktopDotOffAim);
            if (wantsDot && dotSize > 0f)
            {
                DrawDot(state.targetPoint, dotSize, eye, eyeRotation);
            }
            else
            {
                SetActive(_dot, false);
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

        // On desktop the aim comes from the eye, where a beam would be seen end on, so it starts at the hand.
        private Vector3 BeamOrigin(bool desktopEye)
        {
            if (!desktopEye)
            {
                return _input.RaycastCoord.position;
            }
            return (BasisDominantHand.IsLeftHanded ? BasisLocalBoneDriver.LeftHandControl : BasisLocalBoneDriver.RightHandControl).OutgoingWorldData.position;
        }

        private void DrawLine(Vector3 end, Vector3 eye, bool desktopEye)
        {
            LineRenderer line = _input.InteractionLineRenderer;
            if (line == null)
            {
                return;
            }

            if (!ReferenceEquals(line, _line))
            {
                _line = line;
                line.sharedMaterial = _shared.LineMaterial;
            }

            // Same defensive normalization as the UI line: immune to any scaled ancestor.
            Vector3 lossy = line.transform.lossyScale;
            if (Mathf.Abs(lossy.x - 1f) > 1e-3f || Mathf.Abs(lossy.y - 1f) > 1e-3f || Mathf.Abs(lossy.z - 1f) > 1e-3f)
            {
                Vector3 local = line.transform.localScale;
                line.transform.localScale = new Vector3(
                    lossy.x > 1e-6f ? local.x / lossy.x : 1f,
                    lossy.y > 1e-6f ? local.y / lossy.y : 1f,
                    lossy.z > 1e-6f ? local.z / lossy.z : 1f);
            }

            Vector3 origin = BeamOrigin(desktopEye);
            Vector3 aim = _input.RaycastCoord.rotation * Vector3.forward;
            Vector3 start = BasisPlayerInteract.RayVisualStart(origin, origin + aim * Vector3.Distance(origin, end));
            for (int index = 0; index < LinePoints; index++)
            {
                float t = index / (LinePoints - 1f);
                _linePositions[index] = Vector3.Lerp(start, end, t) + BasisGrabCurve.Offset(_bend, t);
            }
            line.SetPositions(_linePositions);

            // Never thinner than the eye can pick up, however small the avatar or far the target.
            float size = BasisSettingsDefaults.GrabBeamSize.RawValue;
            float thickness = BasisPlayerInteract.AvatarScaledRange(BasisPlayerInteract.interactLineWidth);
            line.widthMultiplier = 1f;
            line.startWidth = size * Mathf.Max(LineStartWidth * thickness, SizeAt(Vector3.Distance(eye, start), LineStartDegrees));
            line.endWidth = size * Mathf.Max(LineEndWidth * thickness, SizeAt(Vector3.Distance(eye, end), LineEndDegrees));
            line.enabled = true;
        }

        private static float SizeAt(float distance, float degrees) => 2f * distance * Mathf.Tan(degrees * 0.5f * Mathf.Deg2Rad);

        private void DrawDot(Vector3 point, float scale, Vector3 eye, Quaternion eyeRotation)
        {
            if (_dot == null)
            {
                _dot = CreateDot();
            }

            Vector3 offset = (point - eye) * DotLift;
            float size = scale * SizeAt(offset.magnitude, DotDegrees);
            Transform dot = _dot.transform;
            dot.SetPositionAndRotation(eye + offset, Quaternion.LookRotation(offset, eyeRotation * Vector3.up));
            SetWorldScale(dot, size);
            SetActive(_dot, true);
        }

        private MeshRenderer CreateDot()
        {
            GameObject dot = new GameObject("InteractDot") { layer = _shared.Layer };
            dot.transform.SetParent(BasisLocalPlayer.Instance.transform, false);
            dot.AddComponent<MeshFilter>().sharedMesh = _shared.Quad;
            MeshRenderer renderer = dot.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _shared.MarkMaterial;
            renderer.sortingOrder = 10;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return renderer;
        }

        private static void SetWorldScale(Transform transform, float size)
        {
            float parent = transform.parent != null ? transform.parent.lossyScale.x : 1f;
            transform.localScale = Vector3.one * (parent > 1e-6f ? size / parent : size);
        }

        private static void SetActive(MeshRenderer renderer, bool active)
        {
            if (renderer != null && renderer.gameObject.activeSelf != active)
            {
                renderer.gameObject.SetActive(active);
            }
        }
    }
}
