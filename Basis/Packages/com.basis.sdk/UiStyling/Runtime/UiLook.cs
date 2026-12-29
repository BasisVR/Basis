using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI.Styling
{
    /// <summary>
    /// The numbers behind the menu's look and movement, the same ones the camera's screen uses. Colours are not here: they
    /// always come from the palette, so the player's own colours win.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class UiLook
    {
        /// <summary>Menu pictures are drawn at 25, 16.7 and 12.5. This brings panels to 34 and the rest along with them.</summary>
        public const float RadiusScale = 1.36f;
        public const float PanelShadow = 16f, PanelShadowStrength = 0.2f, KnobShadow = 12f, KnobShadowStrength = 0.4f;
        public const float PanelRim = 0.8f, ControlRim = 0.35f, CardRim = 0.3f, FillRim = 0.6f;
        public const float TrackAlpha = 0.6f, ChipRadius = 27f, PanelShade = 0.6f, LeavingAlpha = 0.9f;

        public const float HoverScale = 1.0125f, PressDepth = 10.56f, LargestPress = 0.08f, IconHoverScale = 1.1f, GrabScale = 1.12f, ClosedScale = 0.94f;
        public const float DrawerSlide = 70f, MarkerSlide = 18f, SectionSlide = 24f, TooltipSlide = 12f;
        public const float ButtonStiffness = 420f, ButtonDamping = 26f, DrawerStiffness = 340f, DrawerDamping = 30f, MarkerStiffness = 360f, MarkerDamping = 28f;
        /// <summary>With the drawers' stiffness this comes to rest without going past.</summary>
        public const float CalmDamping = 37f;
        public const float FadeIn = 0.15f, FadeOut = 0.12f, Stagger = 0.02f;

        /// <summary>A new page waits about two frames for its layout and is there after another eighth of a second.</summary>
        public const float RevealStiffness = 900f, RevealDamping = 60f, RevealDelay = 0.035f;

        /// <summary>A value's own colours, from empty to full.</summary>
        public static Color FillStart => UiColors.Or(UiColorSlot.SliderStart, StandardFillStart);
        public static Color FillEnd => UiColors.Or(UiColorSlot.SliderEnd, StandardFillEnd);
        public static Color StandardFillStart => new Color(0.35f, 0.55f, 0.85f, 1f);
        public static Color StandardFillEnd => new Color(0.25f, 0.8f, 0.5f, 1f);

        /// <summary>A panel's plain colour, for where the moving background is not drawn.</summary>
        public static Color PanelColor(UiStylePalette palette)
        {
            Color color = Color.Lerp(palette.BlackColor, palette.InputFieldColor, PanelShade);
            color.a = LeavingAlpha;
            return color;
        }

        private static bool _present, _reducedMotion;

        /// <summary>Off draws and moves the menu the way it was before this look.</summary>
        public static bool IsNew
        {
            get => !_present;
            set
            {
                if (_present == !value)
                {
                    return;
                }
                _present = !value;
                Changed?.Invoke();
            }
        }
        /// <summary>Things go straight to where they belong. Short fades stay.</summary>
        public static bool ReducedMotion
        {
            get => _reducedMotion;
            set
            {
                if (_reducedMotion == value)
                {
                    return;
                }
                _reducedMotion = value;
                MotionChanged?.Invoke();
            }
        }
        public static event Action Changed;
        public static event Action MotionChanged;
    }
}
