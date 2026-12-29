using Basis.BTween;
using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public class PanelToggle : PanelDataComponent<bool>
    {
        public static class Styles
        {
            public static string Default => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Toggle.prefab";
            public static string Entry => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Toggle - Entry Variant.prefab";
        }

        public Toggle ToggleComponent;
        public RectTransform ToggleVisual;

        protected override Selectable InteractableTarget => ToggleComponent;

        protected override bool SupportsResetGesture => true;

        [Header("Visual Elements")]
        public Graphic Background;
        [Min(0)] public float ToggleVisualOffset = 20f;

        [Header("Tween Settings")]
        [Min(0)] public float TweenDuration = 0.2f;
        private TweenGraphicColor _backgroundTween;

        private bool _initialized;


        private PanelToggle() { }

        public static PanelToggle CreateNew(Component parent) =>
            CreateNew<PanelToggle>(Styles.Default, parent);

        public static PanelToggle CreateNewEntry(Component parent) =>
            CreateNew<PanelToggle>(Styles.Entry, parent);

        public static PanelToggle CreateNew(Component parent, string style) =>
            CreateNew<PanelToggle>(style, parent);

        private Color ShownColor(bool on)
        {
            UiColorSlot slot = on ? UiColorSlot.SwitchOn : UiColorSlot.SwitchOff;
            if (UiColors.IsChosen(slot))
            {
                return UiColors.Or(slot, default);
            }
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            if (palette == null)
            {
                return Color.white;
            }
            Color color = on ? palette.AccentColor : palette.BlackColor;
            color.a = on ? 1f : UiLook.TrackAlpha;
            return color;
        }
        private void Recolor()
        {
            ShapeKnob();
            SetVisualInstant(Value);
        }
        private void ShapeKnob() => UiShape.Attach(ToggleVisual ? ToggleVisual.GetComponent<Graphic>() : null, UiShape.Finish.Knob);
        protected override void OnDisable()
        {
            base.OnDisable();
            UiStyleSettings.Updated -= Recolor;
        }

        public override void OnCreateEvent()
        {
            base.OnCreateEvent();
            ShapeKnob();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            UiStyleSettings.Updated += Recolor;
            if (SettingsBinding != null)
            {
                Value = SettingsBinding.RawValue;
                ToggleComponent.SetIsOnWithoutNotify(SettingsBinding.RawValue);
                SetVisualInstant(SettingsBinding.RawValue);
            }
        }

        public override void AssignBinding(BasisSettingsBinding<bool> binding)
        {
            base.AssignBinding(binding);
            ToggleComponent.SetIsOnWithoutNotify(binding.RawValue);

            SetVisualInstant(binding.RawValue); // Instant slide + color
        }

        public override void OnComponentUsed()
        {
            base.OnComponentUsed();
            _initialized = true;
            SetValue(ToggleComponent.isOn);
        }

        protected override void ApplyValue()
        {
            base.ApplyValue();

            float targetX = Value ? ToggleVisualOffset : -ToggleVisualOffset;
            Color targetColor = ShownColor(Value);

            if (!Application.isPlaying || !_initialized || TweenDuration <= 0f)
            {
                SetVisualInstant(Value);
                return;
            }

            if (ToggleVisual)
            {
                UiMotion.Glide(ToggleVisual, new Vector2(targetX, 0f));
            }

            if (Background)
            {
                if (_backgroundTween && _backgroundTween.Active && _backgroundTween.Target == Background) _backgroundTween.Reset();
                _backgroundTween = Background.TweenColor(TweenDuration, Background.color, targetColor)
                    .SetEase(Easing.OutCubic);
            }
        }
        public override void SetValueWithoutNotify(bool value)
        {
            base.SetValueWithoutNotify(value);
            ToggleComponent.SetIsOnWithoutNotify(value);
        }

        private void SetVisualInstant(bool on)
        {
            if (ToggleVisual)
            {
                UiMotion.Settle(ToggleVisual);
                float x = on ? ToggleVisualOffset : -ToggleVisualOffset;
                Vector2 pos = ToggleVisual.anchoredPosition;
                ToggleVisual.anchoredPosition = new Vector2(x, pos.y);
                ToggleVisual.localScale = Vector3.one;
            }

            if (Background)
            {
                if (_backgroundTween && _backgroundTween.Active && _backgroundTween.Target == Background) _backgroundTween.Reset();
                Background.color = ShownColor(on);
            }
        }
    }
}
