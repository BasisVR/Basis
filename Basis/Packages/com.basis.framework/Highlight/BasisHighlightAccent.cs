using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.Highlight
{
    /// <summary>
    /// The menu's accent colour at full brightness, for marking things out in the world. Follows the
    /// palette the player has picked.
    /// </summary>
    public static class BasisHighlightAccent
    {
        private static readonly Color Fallback = new Color(0.4741f, 0.4917f, 0.8239f, 1f);

        public static Color Current
        {
            get
            {
                UiStylePalette palette = UiStyleSettings.GetActivePalette();
                Color accent = palette != null ? palette.AccentColor : Fallback;
                float brightest = accent.maxColorComponent;
                accent = brightest > 1e-3f ? accent / brightest : UnityEngine.Color.white;
                accent.a = 1f;
                return accent;
            }
        }
    }
}
