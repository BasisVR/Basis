using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Basis.BasisUI.Styling
{
    /// <summary>
    /// Draws an Image that shows one of the round menu pictures as a shape worked out per pixel, so its corners stay sharp at
    /// any distance and it can carry a light top edge and a soft shadow. The Image itself is left as it was: its colour,
    /// sprite, size and hit area all keep working. Everything about a shape travels in its vertices, so shapes share a material.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public partial class UiShape : MonoBehaviour, IMeshModifier, IMaterialModifier
    {
        public const AdditionalCanvasShaderChannels Channels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
        private const string ShaderAddress = "BasisMenuShape";
        private const float EdgeRoom = 3f, OutlineShare = 72f / 256f, OutlineFill = 55f / 255f;

        public enum Finish
        {
            Plain,
            /// <summary>The rim behind a whole panel, which carries its shadow.</summary>
            Panel,
            Card,
            Control,
            Fill,
            Knob,
        }
        private enum Outline
        {
            None,
            Round,
            Line,
            Bottom,
            Top,
            Right,
        }
        private readonly struct MaterialKey : System.IEquatable<MaterialKey>
        {
            private readonly long _stencil;
            private readonly int _state, _queue;

            public MaterialKey(Material source)
            {
                _stencil = Read(source, StencilId, 0) | (long)Read(source, StencilReadId, 255) << 8 | (long)Read(source, StencilWriteId, 255) << 16 | (long)Read(source, StencilCompId, 8) << 24 | (long)Read(source, StencilOpId, 0) << 28;
                _state = Read(source, ColorMaskId, 15) | Read(source, CullModeId, 0) << 4 | (source.HasProperty(CullModeId) ? (int)CompareFunction.Always : (int)CompareFunction.LessEqual) << 8;
                _queue = source.renderQueue;
            }
            public void Write(Material target)
            {
                target.SetFloat(StencilId, _stencil & 255);
                target.SetFloat(StencilReadId, _stencil >> 8 & 255);
                target.SetFloat(StencilWriteId, _stencil >> 16 & 255);
                target.SetFloat(StencilCompId, _stencil >> 24 & 15);
                target.SetFloat(StencilOpId, _stencil >> 28 & 15);
                target.SetFloat(ColorMaskId, _state & 15);
                target.SetFloat(CullModeId, _state >> 4 & 15);
                target.SetFloat(DepthTestId, _state >> 8 & 15);
                target.renderQueue = _queue;
            }
            private static int Read(Material source, int property, int missing) => source.HasProperty(property) ? (int)source.GetFloat(property) : missing;
            public bool Equals(MaterialKey other) => _stencil == other._stencil && _state == other._state && _queue == other._queue;
            public override bool Equals(object other) => other is MaterialKey key && Equals(key);
            public override int GetHashCode() => System.HashCode.Combine(_stencil, _state, _queue);
        }

        private static readonly int StencilId = Shader.PropertyToID("_Stencil"), StencilReadId = Shader.PropertyToID("_StencilReadMask"), StencilWriteId = Shader.PropertyToID("_StencilWriteMask"), StencilCompId = Shader.PropertyToID("_StencilComp"), StencilOpId = Shader.PropertyToID("_StencilOp"), ColorMaskId = Shader.PropertyToID("_ColorMask"), CullModeId = Shader.PropertyToID("_CullMode"), DepthTestId = Shader.PropertyToID("_DepthTest");

        [NoAutoStaticsCleanup] private static readonly Dictionary<MaterialKey, Material> Materials = new Dictionary<MaterialKey, Material>();
        [NoAutoStaticsCleanup] private static readonly Dictionary<Sprite, Outline> Outlines = new Dictionary<Sprite, Outline>();
        [NoAutoStaticsCleanup] private static readonly Dictionary<Shader, bool> KnownShaders = new Dictionary<Shader, bool>();
        [NoAutoStaticsCleanup] private static readonly List<Image> Found = new List<Image>();
        [NoAutoStaticsCleanup] private static Shader _shader;
        private static bool _sought;

        [SerializeField, HideInInspector] private Finish _finish;
        [SerializeField, HideInInspector] private float _radius;
        private Image _found;

        private Image _image => _found != null ? _found : _found = GetComponent<Image>();

        /// <summary>Gives every round picture under <paramref name="root"/> its shape. Does nothing in the present look.</summary>
        public static void Dress(GameObject root)
        {
            if (!UiLook.IsNew || !Application.isPlaying || root == null || !Ready())
            {
                return;
            }
            root.GetComponentsInChildren(true, Found);
            for (int Index = 0; Index < Found.Count; Index++)
            {
                Dress(Found[Index]);
            }
            Found.Clear();
        }
        /// <summary>The same for one Image, as when it is made or styled in code.</summary>
        public static void Dress(Image image)
        {
            if (!UiLook.IsNew || !Application.isPlaying || image == null || OutlineOf(image.sprite) == Outline.None || image.TryGetComponent(out UiShape _) || image.TryGetComponent(out UiRoundMask _) || !Ready() || KeepsPicture(image))
            {
                return;
            }
            if (image.TryGetComponent(out Mask _))
            {
                image.gameObject.AddComponent<UiRoundMask>();
                return;
            }
            Attach(image, FinishOf(image));
        }
        /// <summary>Buttons and dropdowns are drawn with their pictures in both looks.</summary>
        private static bool KeepsPicture(Image image)
        {
            return image.GetComponentInParent<Button>(true) != null || image.GetComponentInParent<UiStyleDropdown>(true) != null;
        }
        /// <summary>Gives one Image a shape, or changes the finish of the one it has.</summary>
        public static void Attach(Graphic graphic, Finish finish)
        {
            if (!UiLook.IsNew || !Application.isPlaying || graphic is not Image image || !Ready())
            {
                return;
            }
            if (!image.TryGetComponent(out UiShape shape))
            {
                shape = image.gameObject.AddComponent<UiShape>();
            }
            shape._finish = finish;
            if (shape.isActiveAndEnabled)
            {
                shape.Refresh();
            }
        }
        /// <summary>Rounds an Image that shows a plain colour, such as a chip. A chip lower than the radius gets round ends.</summary>
        public static void Round(Image image, float radius = UiLook.ChipRadius)
        {
            Attach(image, Finish.Plain);
            if (image != null && image.TryGetComponent(out UiShape shape))
            {
                shape._radius = radius;
            }
        }
        private static bool Ready()
        {
            Shader shader = MenuShader;
            return shader != null && shader.isSupported;
        }
        /// <summary>What the shapes are drawn with, none when it could not be loaded.</summary>
        public static Shader MenuShader
        {
            get
            {
                if (_shader == null && !_sought)
                {
                    _sought = true;
                    _shader = Addressables.LoadAssetAsync<Shader>(ShaderAddress).WaitForCompletion();
                }
                return _shader;
            }
        }
        private static Finish FinishOf(Image image)
        {
            if (image.TryGetComponent(out UiStyleImage style))
            {
                switch (style.ColorStyle)
                {
                    case "Edge":
                        return Finish.Panel;
                    case "Menu Element":
                    case "Modal Window":
                        return Finish.Card;
                    case "Button Small Foldout":
                        return Finish.Control;
                }
            }
            return image.TryGetComponent(out Selectable _) ? Finish.Control : Finish.Plain;
        }
        private static Outline OutlineOf(Sprite sprite)
        {
            if (sprite == null)
            {
                return Outline.None;
            }
            if (!Outlines.TryGetValue(sprite, out Outline outline))
            {
                outline = sprite.name switch
                {
                    "Circle 512" => Outline.Round,
                    "Circle ClearFill 512" => Outline.Line,
                    "HalfCircle 512 Bottom" => Outline.Bottom,
                    "HalfCircle 512 Top" => Outline.Top,
                    "HalfCircle 512 Right" => Outline.Right,
                    _ => Outline.None,
                };
                Outlines.Add(sprite, outline);
            }
            return outline;
        }
        private static bool IsKnown(Shader shader)
        {
            if (!KnownShaders.TryGetValue(shader, out bool known))
            {
                known = shader.name is "Basis/UI/Main" or "UI/Default";
                KnownShaders.Add(shader, known);
            }
            return known;
        }

        // One listener for all of them: a look changes once in a while, shapes come and go by the hundred.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Listen()
        {
            UiLook.Changed -= RefreshAll;
            UiLook.Changed += RefreshAll;
        }
        private static void RefreshAll()
        {
            foreach (UiShape shape in FindObjectsByType<UiShape>(FindObjectsInactive.Exclude))
            {
                if (shape.enabled)
                {
                    shape.Refresh();
                }
            }
            foreach (UiRoundMask mask in FindObjectsByType<UiRoundMask>(FindObjectsInactive.Exclude))
            {
                if (mask.enabled)
                {
                    mask.Apply();
                }
            }
        }
        private void OnEnable()
        {
            Refresh();
        }
        private void OnDisable()
        {
            if (_image != null)
            {
                _image.SetAllDirty();
            }
        }
        private void OnCanvasHierarchyChanged() => OpenChannels();
        public void Refresh()
        {
            OpenChannels();
            _image.SetVerticesDirty();
            _image.SetMaterialDirty();
        }
        private void OpenChannels()
        {
            Canvas canvas = _image != null ? _image.canvas : null;
            if (canvas != null && (canvas.additionalShaderChannels & Channels) != Channels)
            {
                canvas.additionalShaderChannels |= Channels;
            }
        }
        private bool Draws => isActiveAndEnabled && UiLook.IsNew && _shader != null && IsRound && _image.material != null && IsKnown(_image.material.shader);
        private bool IsRound => _radius > 0f ? _image.overrideSprite == null : _image.type == Image.Type.Sliced && OutlineOf(_image.overrideSprite) != Outline.None;

        public Material GetModifiedMaterial(Material baseMaterial)
        {
            if (!Draws || baseMaterial == null)
            {
                return baseMaterial;
            }
            MaterialKey key = new MaterialKey(baseMaterial);
            if (!Materials.TryGetValue(key, out Material material) || material == null)
            {
                material = new Material(_shader) { name = "Menu Shape", hideFlags = HideFlags.HideAndDontSave };
                key.Write(material);
                Materials[key] = material;
            }
            return material;
        }
        public void ModifyMesh(Mesh mesh)
        {
        }
        public void ModifyMesh(VertexHelper vh)
        {
            if (!Draws)
            {
                return;
            }
            Rect rect = _image.GetPixelAdjustedRect();
            Vector2 half = rect.size * 0.5f, centre = rect.center;
            vh.Clear();
            if (half.x <= 0f || half.y <= 0f)
            {
                return;
            }
            Sprite sprite = _image.overrideSprite;
            Outline outline = OutlineOf(sprite);
            float radius = Mathf.Min(_radius > 0f ? _radius : sprite.border.x / Mathf.Max(_image.pixelsPerUnit * _image.pixelsPerUnitMultiplier, 0.001f) * UiLook.RadiusScale, half.x, half.y);
            float corners = outline switch
            {
                Outline.Bottom => 1f,
                Outline.Top => 2f,
                Outline.Right => 3f,
                _ => 0f,
            };
            float ring = outline == Outline.Line ? radius * OutlineShare / UiLook.RadiusScale : 0f;
            float soft = _finish == Finish.Panel ? UiLook.PanelShadow : _finish == Finish.Knob ? UiLook.KnobShadow : 0f;
            float rim = _finish switch
            {
                Finish.Panel => UiLook.PanelRim,
                Finish.Card => UiLook.CardRim,
                Finish.Control => UiLook.ControlRim,
                Finish.Knob => UiLook.ControlRim,
                Finish.Fill => UiLook.FillRim,
                _ => 0f,
            };
            float room = EdgeRoom + soft * 1.3f;
            UIVertex vertex = UIVertex.simpleVert;
            vertex.color = _image.color;
            vertex.uv1 = new Vector4(radius, ring, OutlineFill, corners);
            vertex.uv2 = new Vector4(soft, _finish == Finish.Knob ? UiLook.KnobShadowStrength : UiLook.PanelShadowStrength, rim, 1f);
            for (int Index = 0; Index < 4; Index++)
            {
                float x = Index is 0 or 1 ? -half.x - room : half.x + room, y = Index is 0 or 3 ? -half.y - room : half.y + room;
                vertex.position = new Vector3(centre.x + x, centre.y + y, 0f);
                vertex.uv0 = new Vector4(x, y, half.x, half.y);
                vh.AddVert(vertex);
            }
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }
    }

    /// <summary>Rounds a mask to the same corners as the shapes around it. The mask itself stays a picture.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public class UiRoundMask : MonoBehaviour
    {
        [SerializeField, HideInInspector] private float _own, _set;
        private Image _image;

        /// <summary>The size a picture was given, before its mask was rounded. Copies of a panel start from this.</summary>
        public static float SizeOf(Image image) => image.TryGetComponent(out UiRoundMask mask) && mask._own > 0f ? mask._own : image.pixelsPerUnitMultiplier;

        private void OnEnable() => Apply();
        /// <summary>A style that is applied again brings the picture's own size back with it.</summary>
        internal void Apply()
        {
            if (_image == null)
            {
                _image = GetComponent<Image>();
            }
            if (_image.pixelsPerUnitMultiplier != _set)
            {
                _own = _image.pixelsPerUnitMultiplier;
            }
            _set = UiLook.IsNew ? _own / UiLook.RadiusScale : _own;
            _image.pixelsPerUnitMultiplier = _set;
        }
    }
}
