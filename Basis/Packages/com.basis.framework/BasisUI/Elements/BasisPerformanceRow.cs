using Basis.BasisUI.Styling;
using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public sealed class BasisPerformanceRow : MonoBehaviour
    {
        private const float NameShare = 0.5f;
        private const float Indent = 24f;
        private const float ArrowWidth = 32f;
        private const float MsWidth = 116f;
        private const float Gap = 12f;
        private const float ParentHeight = 44f;
        private const float ChildHeight = 34f;
        private const float BarHeight = 14f;
        private const float MarkWidth = 4f;
        private const float ZeroAlpha = 0.55f;
        private const float CollapsedArrowAngle = 90f;
        private const float MinFontShare = 0.6f;
        private const float LinkRoom = 150f;
        private const float LinkFontShare = 0.85f;
        private const string ArrowGlyph = "\u25bc";
        private const int Unknown = -1;

        private static readonly Color Plain = new Color(0.62f, 0.71f, 0.8f, 1f);
        private static Color OverBudget => UiColors.Or(UiPaletteStyle.DangerColor, new Color(1f, 0.2f, 0.2f, 1f));
        private static readonly Color BarBackground = new Color(0f, 0f, 0f, 0.25f);

        private TextMeshProUGUI _name;
        private TextMeshProUGUI _value;
        private TextMeshProUGUI _arrow;
        private TMP_Text _reference;
        private RectTransform _line;
        private RectTransform _fillRect;
        private Image _fill;
        private Image _markEdge;
        private RectTransform _rows;
        private BasisSettingLink _link;
        private Color _textColor;
        private Color _mark;
        private int _depth;
        private int _hundredths = int.MinValue;
        private float _scaleMs = -1f;
        private bool _over;

        public string Text => _name.text;
        public string ValueText => _value.text;
        public float Ms { get; private set; }
        public float Fill => _scaleMs > 0f ? Mathf.Clamp01(Ms / _scaleMs) : 0f;
        public bool Marked { get; private set; }
        /// <summary>The setting that lowers this row, null while none is named.</summary>
        public BasisSettingLink Link => _link != null && _link.gameObject.activeSelf ? _link : null;
        public bool Expanded => _rows != null && _rows.gameObject.activeSelf;

        public static float ScaleMs(double targetMs, double frameMs) => (float)(targetMs > 0.0 ? targetMs : Math.Max(0.0, frameMs));

        public static int Hundredths(float ms) => !float.IsNaN(ms) && ms > 0f ? Mathf.RoundToInt(Mathf.Min(ms, 99999f) * 100f) : 0;

        public static string MsText(float ms) => (Hundredths(ms) / 100f).ToString("F2", CultureInfo.InvariantCulture) + " ms";

        public static RectTransform CreateTable(RectTransform parent)
        {
            RectTransform table = CreateColumn("Rows", parent);
            table.anchorMin = new Vector2(0f, 1f);
            table.anchorMax = new Vector2(1f, 1f);
            table.pivot = new Vector2(0.5f, 1f);
            ContentSizeFitter fitter = table.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            table.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            return table;
        }

        public static BasisPerformanceRow Create(RectTransform parent, TMP_Text reference, string text, int depth)
        {
            RectTransform root = CreateColumn("Performance Row", parent);
            BasisPerformanceRow row = root.gameObject.AddComponent<BasisPerformanceRow>();
            row.Build(root, reference, text, depth);
            return row;
        }

        public void SetText(string text)
        {
            if (!string.Equals(_name.text, text, StringComparison.Ordinal))
            {
                _name.text = text;
                PlaceLink();
            }
        }

        /// <summary>Names the setting that lowers this row behind the row's own name, as a link to it.</summary>
        public void ShowLink(string text, string help, Action go)
        {
            if (_link == null)
            {
                _link = BasisSettingLink.Create(_line, _reference, LinkFontShare, ChildHeight);
            }

            _link.Lead(text, help, go);
            _link.gameObject.SetActive(true);
            PlaceLink();
        }

        public void HideLink()
        {
            if (Link != null)
            {
                _link.gameObject.SetActive(false);
                PlaceLink();
            }
        }

        private void OnRectTransformDimensionsChange() => PlaceLink();

        // The name goes first and the link has what is left before the bar, but never less than LinkRoom.
        private void PlaceLink()
        {
            if (_link == null)
            {
                return;
            }

            float left = _depth * Indent + ArrowWidth, right = ((RectTransform)transform).rect.width * NameShare - Gap, room = right - left, name = room;
            if (Link != null)
            {
                float whole = Mathf.Ceil(_name.GetPreferredValues(_name.text, float.PositiveInfinity, float.PositiveInfinity).x);
                name = Mathf.Max(0f, Mathf.Min(whole, room - Gap - LinkRoom));
                RectTransform link = (RectTransform)_link.transform;
                link.anchorMin = Vector2.zero;
                link.anchorMax = new Vector2(0f, 1f);
                link.offsetMin = new Vector2(left + name + Gap, 0f);
                link.offsetMax = new Vector2(Mathf.Max(left + name + Gap, right), 0f);
            }
            _name.rectTransform.offsetMax = new Vector2(name - room - Gap, 0f);
        }

        public RectTransform Foldable(bool open, Action<bool> toggled)
        {
            if (_rows != null)
            {
                return _rows;
            }

            _rows = CreateColumn("Parts", (RectTransform)transform);
            _rows.gameObject.SetActive(open);

            _arrow = CreateLabel("Arrow", TextAlignmentOptions.Center);
            _arrow.enableAutoSizing = false;
            _arrow.fontSize = _name.fontSizeMax * 0.8f;
            _arrow.text = ArrowGlyph;
            Color arrowColor = _textColor;
            arrowColor.a *= 0.7f;
            _arrow.color = arrowColor;
            RectTransform arrowRect = _arrow.rectTransform;
            arrowRect.anchorMin = arrowRect.anchorMax = new Vector2(0f, 0.5f);
            arrowRect.sizeDelta = new Vector2(ArrowWidth, ArrowWidth);
            arrowRect.anchoredPosition = new Vector2(_depth * Indent + ArrowWidth * 0.5f, 0f);
            TurnArrow(open);

            Image hover = _line.gameObject.AddComponent<Image>();
            hover.material = BasisWaveformGraphic.ResolveOverlayMaterial();
            hover.color = Color.white;
            Button button = _line.gameObject.AddComponent<Button>();
            button.targetGraphic = hover;
            ColorBlock colors = button.colors;
            colors.normalColor = colors.selectedColor = colors.disabledColor = new Color(1f, 1f, 1f, 0f);
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.06f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.12f);
            button.colors = colors;
            button.onClick.AddListener(() =>
            {
                bool opened = !_rows.gameObject.activeSelf;
                _rows.gameObject.SetActive(opened);
                TurnArrow(opened);
                toggled(opened);
            });
            return _rows;
        }

        public void Show(float ms, float scaleMs)
        {
            int hundredths = Hundredths(ms);
            bool rescaled = Mathf.Abs(scaleMs - _scaleMs) > scaleMs * 0.01f;
            Ms = ms;
            if (rescaled)
            {
                _scaleMs = scaleMs;
            }

            if (hundredths != _hundredths)
            {
                _hundredths = hundredths;
                _value.text = MsText(ms);
                rescaled = true;
            }

            if (!rescaled)
            {
                return;
            }

            _fillRect.anchorMax = new Vector2(Fill, 1f);
            _over = scaleMs > 0f && ms > scaleMs;
            Tint();
        }

        public void ShowUnknown()
        {
            if (_hundredths == Unknown)
            {
                return;
            }

            _hundredths = Unknown;
            _over = false;
            Ms = 0f;
            _value.text = "-";
            _fillRect.anchorMax = new Vector2(0f, 1f);
            Tint();
        }

        public void Mark(BasisPanelSeverity severity)
        {
            Marked = severity != BasisPanelSeverity.None;
            _mark = Marked ? BasisPanelTint.AccentFor(severity) : Plain;
            _markEdge.color = _mark;
            _markEdge.enabled = Marked;
            Tint();
        }

        private void Build(RectTransform root, TMP_Text reference, string text, int depth)
        {
            _reference = reference;
            _depth = depth;
            _textColor = reference != null ? reference.color : Color.white;
            _mark = Plain;

            float height = depth == 0 ? ParentHeight : ChildHeight;
            _line = CreateRect("Line", root);
            LayoutElement layout = _line.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = height;
            layout.preferredHeight = height;
            layout.flexibleWidth = 1f;

            _markEdge = CreateImage("Mark", _line, Plain);
            RectTransform edge = _markEdge.rectTransform;
            edge.anchorMin = Vector2.zero;
            edge.anchorMax = new Vector2(0f, 1f);
            edge.offsetMin = new Vector2(0f, 4f);
            edge.offsetMax = new Vector2(MarkWidth, -4f);
            _markEdge.enabled = false;

            _name = CreateLabel("Name", TextAlignmentOptions.MidlineLeft);
            RectTransform nameRect = _name.rectTransform;
            nameRect.anchorMin = Vector2.zero;
            nameRect.anchorMax = new Vector2(NameShare, 1f);
            nameRect.offsetMin = new Vector2(depth * Indent + ArrowWidth, 0f);
            nameRect.offsetMax = new Vector2(-Gap, 0f);
            _name.text = text;

            RectTransform bar = CreateImage("Bar", _line, BarBackground).rectTransform;
            bar.anchorMin = new Vector2(NameShare, 0.5f);
            bar.anchorMax = new Vector2(1f, 0.5f);
            bar.offsetMin = new Vector2(0f, -BarHeight * 0.5f);
            bar.offsetMax = new Vector2(-MsWidth - Gap, BarHeight * 0.5f);

            _fill = CreateImage("Fill", bar, Plain);
            _fillRect = _fill.rectTransform;
            _fillRect.anchorMin = Vector2.zero;
            _fillRect.anchorMax = new Vector2(0f, 1f);
            _fillRect.offsetMin = Vector2.zero;
            _fillRect.offsetMax = Vector2.zero;

            _value = CreateLabel("Milliseconds", TextAlignmentOptions.MidlineRight);
            RectTransform valueRect = _value.rectTransform;
            valueRect.anchorMin = new Vector2(1f, 0f);
            valueRect.anchorMax = Vector2.one;
            valueRect.offsetMin = new Vector2(-MsWidth, 0f);
            valueRect.offsetMax = new Vector2(-Gap, 0f);
        }

        private void Tint()
        {
            float alpha = _hundredths == 0 ? ZeroAlpha : 1f;
            _fill.color = _over ? OverBudget : _mark;
            _name.color = Faded(Marked ? _mark : _textColor, alpha);
            _value.color = Faded(_over ? OverBudget : Marked ? _mark : _textColor, alpha);
        }

        private void TurnArrow(bool open) => _arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, open ? 0f : CollapsedArrowAngle);

        private TextMeshProUGUI CreateLabel(string name, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI label = CreateRect(name, _line).gameObject.AddComponent<TextMeshProUGUI>();
            if (_reference != null)
            {
                label.font = _reference.font;
                label.fontSharedMaterial = _reference.fontSharedMaterial;
                label.fontSize = _reference.fontSize;
            }

            label.color = _textColor;
            label.richText = false;
            label.raycastTarget = false;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = label.fontSize * MinFontShare;
            label.enableAutoSizing = true;
            return label;
        }

        private static Color Faded(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }

        private static Image CreateImage(string name, RectTransform parent, Color color)
        {
            Image image = CreateRect(name, parent).gameObject.AddComponent<Image>();
            image.material = BasisWaveformGraphic.ResolveOverlayMaterial();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateColumn(string name, RectTransform parent)
        {
            RectTransform rect = CreateRect(name, parent);
            VerticalLayoutGroup column = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            column.childControlWidth = true;
            column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            return rect;
        }

        private static RectTransform CreateRect(string name, RectTransform parent)
        {
            GameObject created = new GameObject(name, typeof(RectTransform));
            created.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)created.transform;
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
