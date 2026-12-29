using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>The beam and the dot of one pointer, whether it is on a menu or on something in the world.</summary>
    public sealed class BasisPointerVisual
    {
        /// <summary>Assets every pointer uses.</summary>
        public sealed class Shared
        {
            private const string MarkMaterialAddress = "Interactable/InteractMarkMat.mat";
            private const int MenuRenderQueue = 5000;

            public readonly Material LineMaterial;
            public readonly Material MarkMaterial;
            public readonly Material MenuLineMaterial;
            public readonly Material MenuMarkMaterial;
            public readonly Mesh Quad;
            public readonly int Layer = LayerMask.NameToLayer("UI");

            private static readonly int DepthTestId = Shader.PropertyToID("_ZTest");

            private AsyncOperationHandle<Material> _markHandle;
            private bool _overlay;

            public Shared()
            {
                _markHandle = Addressables.LoadAssetAsync<Material>(MarkMaterialAddress);
                Material mark = _markHandle.WaitForCompletion();
                LineMaterial = new Material(BasisPlayerInteract.LineMaterial);
                MarkMaterial = new Material(mark);
                MenuLineMaterial = OverMenus(BasisPlayerInteract.LineMaterial);
                MenuMarkMaterial = OverMenus(mark);
                Quad = new Mesh
                {
                    name = "InteractMark",
                    vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
                    uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                    triangles = new[] { 0, 2, 1, 2, 3, 1 },
                };
            }

            // Menus draw over the world, so what points at them has to draw after them.
            private static Material OverMenus(Material source)
            {
                Material material = new Material(source) { renderQueue = MenuRenderQueue };
                material.SetFloat(DepthTestId, (float)CompareFunction.Always);
                return material;
            }

            /// <summary>Draws world pointers over everything instead of only where nothing covers them.</summary>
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

            public void Release()
            {
                Object.Destroy(LineMaterial);
                Object.Destroy(MarkMaterial);
                Object.Destroy(MenuLineMaterial);
                Object.Destroy(MenuMarkMaterial);
                Object.Destroy(Quad);
                if (_markHandle.IsValid())
                {
                    _markHandle.Release();
                }
            }
        }

        public const int LinePoints = 24;
        private const float LineAlpha = 0.85f;
        private const float LineStartWidth = 0.014f;
        private const float LineEndWidth = 0.006f;
        private const float LineStartDegrees = 0.22f;
        private const float LineEndDegrees = 0.16f;

        private const float DotDegrees = 0.55f;
        private const float DotLift = 0.985f;
        private const float DotToBeamTip = 2.5f;

        private static readonly int LineColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LineHandColorId = Shader.PropertyToID("_HandColor");
        private static readonly int DotColorId = Shader.PropertyToID("_FillColor");

        private static readonly BasisLocks.LockContext DesktopLock = BasisLocks.GetContext(BasisLocks.DesktopPointer);

        /// <summary>Whether something has asked the desktop pointer to stay out of sight.</summary>
        public static bool DesktopHidden => DesktopLock;

        private readonly bool _onMenus;
        private readonly Vector3[] _linePositions = new Vector3[LinePoints];
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        private LineRenderer _line;
        private MeshRenderer _dot;
        private Color _lineColor;
        private Color _lineHandColor;
        private Color _dotColor;
        private bool _bending;
        private Vector3 _bend;

        /// <param name="onMenus">Draw over menus, for a pointer that points at them.</param>
        public BasisPointerVisual(bool onMenus)
        {
            _onMenus = onMenus;
        }

        /// <summary>Sets a line renderer up to be drawn by one of these.</summary>
        public static void SetUpLine(LineRenderer line)
        {
            line.enabled = false;
            line.gameObject.layer = LayerMask.NameToLayer("UI"); // cameras leave it out unless asked
            line.useWorldSpace = true;
            line.textureMode = LineTextureMode.Stretch;
            line.positionCount = LinePoints;
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.widthMultiplier = 1f;
        }

        /// <summary>Where the beam leaves from. On desktop the aim comes from the eye, where a beam would be seen end on, so it starts at the hand.</summary>
        public static Vector3 BeamOrigin(Vector3 aimOrigin, bool desktopEye)
        {
            if (!desktopEye)
            {
                return aimOrigin;
            }
            return (BasisDominantHand.IsLeftHanded ? BasisLocalBoneDriver.LeftHandControl : BasisLocalBoneDriver.RightHandControl).OutgoingWorldData.position;
        }

        /// <summary>Eases the beam into a new bend. The first one after the beam was hidden is taken as it is.</summary>
        public void BendTowards(Vector3 bend)
        {
            _bend = _bending ? BasisGrabCurve.Follow(_bend, bend, Time.deltaTime) : bend;
            _bending = true;
        }

        public void SetBend(Vector3 bend)
        {
            _bend = bend;
            _bending = true;
        }

        public void HideLine()
        {
            _bending = false;
            if (_line != null)
            {
                _line.enabled = false;
            }
        }

        public void HideDot()
        {
            if (_dot != null && _dot.gameObject.activeSelf)
            {
                _dot.gameObject.SetActive(false);
            }
        }

        public void Hide()
        {
            HideLine();
            HideDot();
        }

        public void Destroy()
        {
            Hide();
            if (_dot != null)
            {
                Object.Destroy(_dot.gameObject);
            }
        }

        /// <param name="handColor">Colour at <paramref name="start"/>, turning into <paramref name="color"/> along the way.</param>
        public void DrawLine(Shared shared, LineRenderer line, Vector3 start, Vector3 end, Vector3 eye, Color handColor, Color color)
        {
            if (line == null)
            {
                return;
            }

            Material material = _onMenus ? shared.MenuLineMaterial : shared.LineMaterial;
            if (!ReferenceEquals(line, _line) || line.sharedMaterial != material)
            {
                _line = line;
                _lineColor = default;
                line.sharedMaterial = material;
                line.sortingOrder = _onMenus ? short.MaxValue : 0;
            }

            color.a *= LineAlpha;
            if (color != _lineColor || handColor != _lineHandColor)
            {
                _lineColor = color;
                _lineHandColor = handColor;
                _block.Clear();
                _block.SetColor(LineColorId, color);
                _block.SetColor(LineHandColorId, handColor);
                line.SetPropertyBlock(_block);
            }

            // World space positions ignore the parents, but the width does not: worlds that scale the player would scale the line.
            Vector3 lossy = line.transform.lossyScale;
            if (Mathf.Abs(lossy.x - 1f) > 1e-3f || Mathf.Abs(lossy.y - 1f) > 1e-3f || Mathf.Abs(lossy.z - 1f) > 1e-3f)
            {
                Vector3 local = line.transform.localScale;
                line.transform.localScale = new Vector3(
                    lossy.x > 1e-6f ? local.x / lossy.x : 1f,
                    lossy.y > 1e-6f ? local.y / lossy.y : 1f,
                    lossy.z > 1e-6f ? local.z / lossy.z : 1f);
            }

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

        /// <param name="scale">Multiplier on the dot's usual size. Nothing is drawn at zero.</param>
        public void DrawDot(Shared shared, Vector3 point, float scale, Vector3 eye, Quaternion eyeRotation, Color color)
        {
            if (scale <= 0f)
            {
                HideDot();
                return;
            }
            if (_dot == null)
            {
                _dot = CreateDot(shared);
                _dotColor = default;
            }

            Material material = _onMenus ? shared.MenuMarkMaterial : shared.MarkMaterial;
            if (_dot.sharedMaterial != material)
            {
                _dot.sharedMaterial = material;
            }
            if (color != _dotColor)
            {
                _dotColor = color;
                _block.Clear();
                _block.SetColor(DotColorId, color);
                _dot.SetPropertyBlock(_block);
            }

            Vector3 offset = (point - eye) * DotLift;
            Transform dot = _dot.transform;
            dot.SetPositionAndRotation(eye + offset, Quaternion.LookRotation(offset, eyeRotation * Vector3.up));
            // Close up the beam is wider than the smallest size the eye can pick up. The dot stays wider still.
            float tip = _line != null && _line.enabled ? _line.endWidth * DotToBeamTip : 0f;
            float size = scale * Mathf.Max(SizeAt(offset.magnitude, DotDegrees), tip);
            float parent = dot.parent != null ? dot.parent.lossyScale.x : 1f;
            dot.localScale = Vector3.one * (parent > 1e-6f ? size / parent : size);
            if (!_dot.gameObject.activeSelf)
            {
                _dot.gameObject.SetActive(true);
            }
        }

        private MeshRenderer CreateDot(Shared shared)
        {
            GameObject dot = new GameObject("InteractDot") { layer = shared.Layer };
            dot.transform.SetParent(BasisLocalPlayer.Instance.transform, false);
            dot.AddComponent<MeshFilter>().sharedMesh = shared.Quad;
            MeshRenderer renderer = dot.AddComponent<MeshRenderer>();
            renderer.sortingOrder = _onMenus ? short.MaxValue : 10;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return renderer;
        }
    }
}
