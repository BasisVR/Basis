using Basis.BasisUI.Styling;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>A setting's name as a link to it: blue, lighter and underlined under the pointer, and a click goes there.</summary>
    public sealed class BasisSettingLink : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private const float HoverLight = 0.35f;
        private const float MinFontShare = 0.6f;

        private TextMeshProUGUI _label;
        private Action _go;
        private bool _hovered;

        public string Text => _label.text;
        public string Help { get; private set; }

        public static BasisSettingLink Create(RectTransform parent, TMP_Text reference, float fontScale, float height)
        {
            GameObject created = new GameObject("Link", typeof(RectTransform));
            created.layer = parent.gameObject.layer;
            created.transform.SetParent(parent, false);
            TextMeshProUGUI label = created.AddComponent<TextMeshProUGUI>();
            if (reference != null)
            {
                label.font = reference.font;
                label.fontSharedMaterial = reference.fontSharedMaterial;
                label.fontSize = reference.fontSize * fontScale;
            }
            label.richText = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = label.fontSize * MinFontShare;
            LayoutElement layout = created.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = height;

            BasisSettingLink link = created.AddComponent<BasisSettingLink>();
            link._label = label;
            link.Paint();
            return link;
        }

        /// <summary>The name shown, what hovering says, and where a click goes.</summary>
        public void Lead(string text, string help, Action go)
        {
            _go = go;
            Help = help;
            if (!string.Equals(_label.text, text, StringComparison.Ordinal))
            {
                _label.text = text;
            }
        }

        public void Press() => _go?.Invoke();

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            Paint();
            BasisMainMenu.ShowTooltip(Help, (RectTransform)transform);
        }

        public void OnPointerExit(PointerEventData eventData) => Leave();
        public void OnPointerClick(PointerEventData eventData) => Press();

        private void OnEnable()
        {
            UiStyleSettings.Updated += Paint;
            Paint();
        }

        private void OnDisable()
        {
            UiStyleSettings.Updated -= Paint;
            Leave();
        }

        private void Leave()
        {
            if (_hovered)
            {
                _hovered = false;
                Paint();
                BasisMainMenu.HideTooltip();
            }
        }

        private void Paint()
        {
            if (_label != null)
            {
                Color blue = BasisPanelTint.Hint;
                _label.color = _hovered ? Color.Lerp(blue, Color.white, HoverLight) : blue;
                _label.fontStyle = _hovered ? FontStyles.Underline : FontStyles.Normal;
            }
        }
    }
}
