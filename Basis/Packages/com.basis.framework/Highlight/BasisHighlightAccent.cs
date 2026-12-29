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
    /// palette the player has picked. Each kind of target has its own hue, a fixed turn away from it.
    /// </summary>
    public static class BasisHighlightAccent
    {
        private const float PressHueTurn = 60f / 360f;
        private const float GoHueTurn = -85f / 360f;
        private const float MinTurnedSaturation = 0.35f;

        private static readonly Color Fallback = new Color(0.4741f, 0.4917f, 0.8239f, 1f);

        public static Color Current => For(BasisTargetKind.Take);

        public static Color For(BasisTargetKind kind)
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            return For(kind, palette != null ? palette.AccentColor : Fallback);
        }

        public static Color For(BasisTargetKind kind, Color accent)
        {
            Color.RGBToHSV(accent, out float hue, out float saturation, out _);
            if (kind != BasisTargetKind.Take)
            {
                hue = Mathf.Repeat(hue + (kind == BasisTargetKind.Press ? PressHueTurn : GoHueTurn), 1f);
                saturation = Mathf.Max(saturation, MinTurnedSaturation);
            }
            return Color.HSVToRGB(hue, saturation, 1f);
        }
    }
}
