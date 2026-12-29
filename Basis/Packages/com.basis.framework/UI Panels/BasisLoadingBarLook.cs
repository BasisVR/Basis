using Basis.BasisUI.Styling;
using Basis.Scripts.Drivers;
using System.Globalization;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Basis.Scripts.UI.UI_Panels
{
    /// <summary>
    /// Draws the loading bar beside the microphone icon in the menu's look. One mesh holds the plate, the track and the fill.
    /// It only asks for a frame tick while something moves.
    /// </summary>
    internal sealed class BasisLoadingBarLook
    {
        // Millimetres, from the middle of the microphone icon. The plate is lower than the icon and lets the world through.
        private const float PlateLeft = 25f, PlateWidth = 144f, PlateHeight = 31f, PlateRadius = 10f, Inset = 5.5f, PlateAlpha = 0.38f;
        private const float TrackHeight = 6f, TrackY = -9f, FillInset = 0.8f, TextY = 4f, TextHeight = 17f, PercentWidth = 31f, TextGap = 3f;
        private const float LabelSize = 108f, SmallestLabelSize = 58f, PercentSize = 102f;
        private const float GlideRate = 10f, LongestStep = 1f / 30f, FullHold = 0.15f, LongestFinish = 0.6f, UnknownWidth = 0.28f, UnknownSeconds = 2.4f;
        private const float Shadow = UiLook.PanelShadow * 0.6f, ShadowStrength = UiLook.PanelShadowStrength * 0.4f;
        // The plate is too clear to carry white letters over a bright world, so they get a dark edge of their own.
        private const float LetterEdge = 0.28f, LetterEdgeAlpha = 0.85f;
        private const int Shapes = 3, Corners = 4;

        [NoAutoStaticsCleanup] private static readonly string[] Percents = new string[101];
        [NoAutoStaticsCleanup] private static Material _material, _letters;
        [NoAutoStaticsCleanup] private static TMP_FontAsset _lettersFont;

        private readonly BasisUILoadingBar _owner;
        private readonly Transform _root;
        private readonly Vector3 _rest;
        private readonly float _millimetre;
        private readonly Mesh _mesh;
        private readonly TextMeshPro _label, _percent;
        private readonly Color _plate, _track;
        private readonly Vector3[] _positions = new Vector3[Shapes * Corners];
        private readonly Color[] _colors = new Color[Shapes * Corners];
        private readonly Vector4[] _places = new Vector4[Shapes * Corners], _outlines = new Vector4[Shapes * Corners], _finishes = new Vector4[Shapes * Corners];

        private string _key, _text;
        private float _target, _shown, _presence, _fillPresence, _time, _finishTime, _fullTime;
        private int _whole = -1;
        private bool _unknown, _leaving, _finishing, _ticking, _rightToLeft;

        public static BasisLoadingBarLook Create(BasisUILoadingBar owner)
        {
            return ShapeMaterial() != null ? new BasisLoadingBarLook(owner) : null;
        }

        /// <summary>What everything beside the microphone icon is drawn with, none when the shader is missing.</summary>
        internal static Material ShapeMaterial()
        {
            if (_material == null)
            {
                Shader shader = Resources.Load<Shader>("BasisMenuShape");
                if (shader == null)
                {
                    return null;
                }
                _material = new Material(shader) { name = "Loading Bar", hideFlags = HideFlags.HideAndDontSave };
            }
            return _material;
        }

        private BasisLoadingBarLook(BasisUILoadingBar owner)
        {
            _owner = owner;
            foreach (SpriteRenderer sprite in owner.GetComponentsInChildren<SpriteRenderer>(true))
            {
                sprite.enabled = false;
            }

            GameObject shape = new GameObject("Look", typeof(MeshFilter), typeof(MeshRenderer)) { layer = owner.gameObject.layer };
            Vector3 scale = owner.Scale;
            _millimetre = 0.1f / scale.x;
            _rest = new Vector3(-owner.Position.x / scale.x, -owner.Position.y / scale.y, 0f);
            _root = shape.transform;
            _root.SetParent(owner.transform, false);
            _root.localPosition = _rest;
            _root.localScale = new Vector3(_millimetre, 0.1f / scale.y, 0.1f / scale.z);

            _mesh = new Mesh { name = "Loading Bar", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            shape.GetComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = shape.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            _plate = palette != null ? UiLook.PanelColor(palette) : new Color(0.06f, 0.06f, 0.08f, UiLook.LeavingAlpha);
            _plate.a = PlateAlpha;
            _track = palette != null ? palette.BlackColor : Color.black;
            _track.a = UiLook.TrackAlpha;

            _label = owner.TextMeshPro;
            _percent = Object.Instantiate(_label.gameObject, _root, false).GetComponent<TextMeshPro>();
            _percent.name = "Loading Percentage";
            SetUp(_label);
            SetUp(_percent);
            PlaceTexts();
            _label.enableAutoSizing = true;
            _label.fontSizeMin = SmallestLabelSize;
            _label.fontSizeMax = LabelSize;
            _label.textWrappingMode = TextWrappingModes.Normal;
            _label.overflowMode = TextOverflowModes.Ellipsis;
            _percent.enableAutoSizing = false;
            _percent.fontSize = PercentSize;
            _percent.textWrappingMode = TextWrappingModes.NoWrap;

            WriteStill();
            Draw();
        }

        private void PlaceTexts()
        {
            PlaceText(_label, !_rightToLeft, PlateWidth - Inset * 2f - PercentWidth - TextGap);
            PlaceText(_percent, _rightToLeft, PercentWidth);
        }

        private static void PlaceText(TextMeshPro text, bool left, float width)
        {
            RectTransform rect = text.rectTransform;
            rect.pivot = new Vector2(left ? 0f : 1f, 0.5f);
            rect.sizeDelta = new Vector2(width, TextHeight);
            rect.localPosition = new Vector3(left ? PlateLeft + Inset : PlateLeft + PlateWidth - Inset, TextY, 0f);
            text.alignment = left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
        }

        internal static bool IsRightToLeft(string text)
        {
            for (int index = 0; text != null && index < text.Length; index++)
            {
                if (text[index] is (>= '\u0590' and <= '\u08FF') or (>= '\uFB1D' and <= '\uFDFF') or (>= '\uFE70' and <= '\uFEFC'))
                {
                    return true;
                }
            }
            return false;
        }

        private static Material Letters(TMP_FontAsset font)
        {
            if (_letters == null || _lettersFont != font)
            {
                if (_letters != null)
                {
                    Object.Destroy(_letters);
                }
                _lettersFont = font;
                _letters = new Material(font.material) { name = "Loading Bar Letters", hideFlags = HideFlags.HideAndDontSave };
                _letters.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, LetterEdgeAlpha));
                _letters.SetFloat(ShaderUtilities.ID_OutlineWidth, LetterEdge);
                // Pushes the edge outwards, the letters themselves keep their weight.
                _letters.SetFloat(ShaderUtilities.ID_FaceDilate, LetterEdge);
                ShaderUtilities.UpdateShaderRatios(_letters);
            }
            return _letters;
        }

        private void SetUp(TextMeshPro text)
        {
            RectTransform rect = text.rectTransform;
            rect.SetParent(_root, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            Dress(text);
            text.text = string.Empty;
            text.alpha = 0f;
        }

        /// <summary>The menu's font with a dark edge around the letters.</summary>
        internal static void Dress(TextMeshPro text)
        {
            UiStyleLibrary styles = UiStyleSettings.GetActiveStyles();
            if (styles != null && styles.LabelStyles.Styles != null && styles.LabelStyles.Styles.Count > 0 && styles.LabelStyles.Styles[0].Font != null)
            {
                text.font = styles.LabelStyles.Styles[0].Font;
            }
            text.fontSharedMaterial = Letters(text.font);
            text.margin = Vector4.zero;
            text.sortingOrder = 1;
        }

        public void Show(string key, string text, float percentage, bool unknown)
        {
            bool lower = percentage < _target;
            if (_finishing || _unknown != unknown || (lower && (_key != key || percentage < 1f)))
            {
                _shown = 0f;
                _fillPresence = 0f;
            }
            _key = key;
            _target = percentage;
            _unknown = unknown;
            _leaving = _finishing = false;
            Write(text, unknown ? -1 : Mathf.Clamp(Mathf.RoundToInt(percentage), 0, 100));
            StartTick();
        }

        /// <summary>Fades out and then closes the bar. A finished load fills the bar first.</summary>
        public void Leave(bool finished)
        {
            if (_leaving)
            {
                return;
            }
            _leaving = true;
            _finishing = finished && !_unknown;
            _finishTime = _fullTime = 0f;
            if (_finishing)
            {
                _target = BasisProgressReport.MaxValue;
                Write(_text, 100);
            }
            StartTick();
        }

        private void Write(string text, int whole)
        {
            if (!string.Equals(_text, text, System.StringComparison.Ordinal))
            {
                _text = text;
                bool rightToLeft = IsRightToLeft(text);
                if (_rightToLeft != rightToLeft)
                {
                    _rightToLeft = rightToLeft;
                    PlaceTexts();
                }
                _label.text = text;
            }
            if (_whole != whole)
            {
                _whole = whole;
                _percent.text = whole < 0 ? string.Empty : (Percents[whole] ??= whole.ToString(CultureInfo.InvariantCulture) + "%");
            }
        }

        private void StartTick()
        {
            if (_ticking)
            {
                return;
            }
            _ticking = true;
            BasisFrameClock.AddRequest();
            BasisFrameClock.OnTick += Tick;
        }

        private void StopTick()
        {
            if (!_ticking)
            {
                return;
            }
            _ticking = false;
            BasisFrameClock.OnTick -= Tick;
            BasisFrameClock.RemoveRequest();
        }

        public void Dispose()
        {
            StopTick();
            if (_mesh != null)
            {
                Object.Destroy(_mesh);
            }
        }

        private void Tick()
        {
            if (_owner == null || _root == null)
            {
                Dispose();
                return;
            }
            float step = Mathf.Min(Time.unscaledDeltaTime, LongestStep);
            bool still = UiLook.ReducedMotion;

            _shown = still || _target - _shown < 0.05f ? Mathf.Max(_shown, _target) : _shown + (_target - _shown) * (1f - Mathf.Exp(-GlideRate * step));
            bool fades = _leaving;
            if (_finishing)
            {
                _finishTime += step;
                _fullTime = _shown >= BasisProgressReport.MaxValue ? _fullTime + step : 0f;
                fades = _fullTime >= FullHold || _finishTime >= LongestFinish;
            }
            float before = _presence;
            _presence = Mathf.MoveTowards(_presence, fades ? 0f : 1f, step / (fades ? UiLook.FadeOut : UiLook.FadeIn));
            _fillPresence = Mathf.MoveTowards(_fillPresence, 1f, step / UiLook.FadeIn);
            if (fades && _presence <= 0f)
            {
                BasisUILoadingBar.CloseFaded(_owner);
                return;
            }

            bool swings = _unknown && !still;
            _time = swings ? Mathf.Repeat(_time + step, UnknownSeconds) : 0f;
            if (before != _presence)
            {
                _label.alpha = _percent.alpha = _presence;
                float away = 1f - Mathf.SmoothStep(0f, 1f, _presence);
                _root.localPosition = still ? _rest : new Vector3(_rest.x - away * UiLook.TooltipSlide * _millimetre, _rest.y, _rest.z);
            }
            Draw();
            if (!_leaving && !swings && _presence >= 1f && _fillPresence >= 1f && _shown >= _target)
            {
                StopTick();
            }
        }

        private void WriteStill()
        {
            const float margin = Shadow * 1.4f + 1f;
            Place(0, PlateLeft + PlateWidth * 0.5f, 0f, PlateWidth, PlateHeight, PlateRadius, margin);
            Place(1, PlateLeft + PlateWidth * 0.5f, TrackY, PlateWidth - Inset * 2f, TrackHeight, TrackHeight * 0.5f, 1f);
            Place(2, PlateLeft + PlateWidth * 0.5f, TrackY, TrackHeight, TrackHeight, TrackHeight * 0.5f, 1f);
            Finish(1, 0f, 0f, UiLook.ControlRim);
            Finish(2, 0f, 0f, UiLook.FillRim);
            _mesh.SetVertices(_positions);
            _mesh.SetIndices(new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10, 8, 10, 11 }, MeshTopology.Triangles, 0, false);
            _mesh.bounds = new Bounds(new Vector3(PlateLeft + PlateWidth * 0.5f, 0f, 0f), new Vector3(PlateWidth + margin * 2f, PlateHeight + margin * 2f, 1f));
        }

        private void Draw()
        {
            float height = TrackHeight - FillInset * 2f, room = PlateWidth - Inset * 2f - FillInset * 2f, start = PlateLeft + Inset + FillInset;
            float amount = Mathf.Clamp01(_shown / BasisProgressReport.MaxValue), strength = _presence * _fillPresence;
            float width = height + (room - height) * amount;
            if (_unknown)
            {
                bool still = UiLook.ReducedMotion;
                width = still ? room : room * UnknownWidth;
                amount = still ? 0.5f : 0.5f - 0.5f * Mathf.Cos(_time / UnknownSeconds * Mathf.PI * 2f);
                strength *= still ? 0.4f : 0.85f;
                start += (room - width) * amount;
            }
            Place(2, start + width * 0.5f, TrackY, width, height, height * 0.5f, 1f);
            Finish(0, Shadow, ShadowStrength * _presence, UiLook.PanelRim);
            Tint(0, _plate, _presence);
            Tint(1, _track, _presence);
            Tint(2, Color.Lerp(UiLook.FillStart, UiLook.FillEnd, amount), strength);
            _mesh.SetVertices(_positions, 0, _positions.Length, MeshUpdateFlags.DontRecalculateBounds);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _places);
            _mesh.SetUVs(1, _outlines);
            _mesh.SetUVs(2, _finishes);
        }

        private void Place(int shape, float x, float y, float width, float height, float radius, float margin)
        {
            float halfWidth = width * 0.5f, halfHeight = height * 0.5f;
            for (int corner = 0; corner < Corners; corner++)
            {
                float px = (corner is 1 or 2 ? 1f : -1f) * (halfWidth + margin), py = (corner >= 2 ? 1f : -1f) * (halfHeight + margin);
                int index = shape * Corners + corner;
                _positions[index] = new Vector3(x + px, y + py, 0f);
                _places[index] = new Vector4(px, py, halfWidth, halfHeight);
                _outlines[index] = new Vector4(radius, 0f, 0f, 0f);
            }
        }

        private void Finish(int shape, float soft, float shadow, float rim)
        {
            for (int corner = 0; corner < Corners; corner++)
            {
                _finishes[shape * Corners + corner] = new Vector4(soft, shadow, rim, 1f);
            }
        }

        private void Tint(int shape, Color color, float strength)
        {
            // Mesh colours reach the shader as they are, a canvas would convert them.
            Color drawn = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            drawn.a = color.a * strength;
            for (int corner = 0; corner < Corners; corner++)
            {
                _colors[shape * Corners + corner] = drawn;
            }
        }
    }
}
