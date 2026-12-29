using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>One line for one of the player's colours: its name and what it is now. A press opens the picker.</summary>
    [DisallowMultipleComponent]
    public sealed class PanelColorRow : PanelDataComponent<string>
    {
        private const float SwatchWidth = 150f, SwatchHeight = 44f, SwatchInset = 16f;

        private BasisUiColor _color;
        private BasisColorSwatch _swatch;
        private Button _button;

        protected override Selectable InteractableTarget => _button;
        protected override bool SupportsResetGesture => true;

        public static PanelColorRow CreateNew(Component parent, BasisUiColor color)
        {
            PanelElementDescriptor descriptor = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Entry, parent);
            descriptor.SetTitle(BasisLocalization.Get(color.TitleKey));
            descriptor.SetTooltip(BasisLocalization.Get("settings.uiColors.row.tooltip"));
            descriptor.AddSearchWords("settings.chat.uicolors.title");
            if (color.OldTitleKey != null)
            {
                descriptor.AddSearchWords(color.OldTitleKey);
            }
            PanelColorRow row = descriptor.gameObject.AddComponent<PanelColorRow>();
            row.Build(color);
            return row;
        }

        private void Build(BasisUiColor color)
        {
            _color = color;
            GameObject area = new GameObject("Open Picker", typeof(RectTransform)) { layer = gameObject.layer };
            RectTransform rect = (RectTransform)area.transform;
            rect.SetParent(transform, false);
            area.AddComponent<LayoutElement>().ignoreLayout = true;
            BasisColorSwatch.Stretch(rect, 0f);
            BasisColorSwatch.Add<Image>(area).color = Color.clear;

            _swatch = BasisColorSwatch.Create(rect, "Swatch");
            _swatch.Frame.raycastTarget = false;
            RectTransform swatch = _swatch.Rect;
            swatch.anchorMin = swatch.anchorMax = swatch.pivot = new Vector2(1f, 0.5f);
            swatch.sizeDelta = new Vector2(SwatchWidth, SwatchHeight);
            swatch.anchoredPosition = new Vector2(-SwatchInset, 0f);
            _button = _swatch.MakeButton(area, () => BasisColorPickerWindow.Open(_color));

            if (Descriptor.TitleLabel != null)
            {
                Vector4 margin = Descriptor.TitleLabel.margin;
                margin.z = Mathf.Max(margin.z, SwatchWidth + SwatchInset * 2f);
                Descriptor.TitleLabel.margin = margin;
            }
            AssignBinding(color.Binding);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            UiStyleSettings.Updated += Follow;
            BasisUiColors.Previewed += Follow;
            Follow();
        }

        protected override void OnDisable()
        {
            UiStyleSettings.Updated -= Follow;
            BasisUiColors.Previewed -= Follow;
            base.OnDisable();
        }

        /// <summary>The colour may be another one because of the picker, a set, or the colour this one goes by.</summary>
        private void Follow()
        {
            if (SettingsBinding == null)
            {
                return;
            }
            if (Value != SettingsBinding.RawValue)
            {
                SetValueWithoutNotify(SettingsBinding.RawValue);
                return;
            }
            Paint();
        }

        protected override void ApplyValue()
        {
            base.ApplyValue();
            Paint();
        }

        private void Paint()
        {
            if (_swatch != null)
            {
                _swatch.Color = BasisUiColors.Shown(_color);
            }
        }

        protected override string FormatSettingValue(string value) =>
            UiColorMath.TryParse(value, out Color color) ? "#" + UiColorMath.Show(color) : BasisLocalization.Get("settings.uiColors.default");

        protected override bool TryConformShareValue(ref string value)
        {
            if (!BasisUiColorRules.TryConform(value, _color.HasOpacity, out string saved))
            {
                return false;
            }
            value = saved;
            return true;
        }
    }
}
