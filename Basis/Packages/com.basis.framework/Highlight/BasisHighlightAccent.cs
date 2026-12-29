using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.Highlight
{
    /// <summary>What happens when a pointed at thing is used. Decides the colour of its beam, dot and outline.</summary>
    public enum BasisTargetKind
    {
        /// <summary>Picked up and held.</summary>
        Take,
        /// <summary>Pressed: menus, buttons, links.</summary>
        Press,
        /// <summary>Takes the player somewhere: seats, portals.</summary>
        Go,
    }

    /// <summary>
    /// The menu's accent colour at full brightness, for marking things out in the world. Follows the
    /// palette the player has picked. Each kind of target has its own hue, a fixed turn away from it:
    /// with the default palette, things to press get the blue to purple of the menu background.
    /// </summary>
    public static class BasisHighlightAccent
    {
        private const float PressHueTurn = 35f / 360f;
        private const float GoHueTurn = -85f / 360f;
        private const float PressMinSaturation = 0.7f;
        private const float GoMinSaturation = 0.35f;

        private static readonly Color Fallback = new Color(0.4741f, 0.4917f, 0.8239f, 1f);

        public static Color Current => For(BasisTargetKind.Take);

        private static Color Accent
        {
            get
            {
                UiStylePalette palette = UiStyleSettings.GetActivePalette();
                return palette != null ? palette.AccentColor : Fallback;
            }
        }

        public static Color For(BasisTargetKind kind) => For(kind, Accent);

        /// <summary>The colour a beam leaves the hand in, on its way to <see cref="For(BasisTargetKind)"/>.</summary>
        public static Color AtHand(BasisTargetKind kind)
        {
            if (kind != BasisTargetKind.Press)
            {
                return For(kind);
            }
            Color.RGBToHSV(Accent, out float hue, out float saturation, out _);
            return Color.HSVToRGB(hue, Mathf.Max(saturation, PressMinSaturation), 1f);
        }

        public static Color For(BasisTargetKind kind, Color accent)
        {
            Color.RGBToHSV(accent, out float hue, out float saturation, out _);
            switch (kind)
            {
                case BasisTargetKind.Press:
                    hue = Mathf.Repeat(hue + PressHueTurn, 1f);
                    saturation = Mathf.Max(saturation, PressMinSaturation);
                    break;
                case BasisTargetKind.Go:
                    hue = Mathf.Repeat(hue + GoHueTurn, 1f);
                    saturation = Mathf.Max(saturation, GoMinSaturation);
                    break;
            }
            return Color.HSVToRGB(hue, saturation, 1f);
        }
    }
}
