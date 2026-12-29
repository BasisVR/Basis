using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI.Styling
{
    /// <summary>Colours of the menu that are not in the palette.</summary>
    public enum UiColorSlot
    {
        SwitchOn,
        SwitchOff,
        SliderStart,
        SliderEnd,
        ChangedMark,
        Muted,
        Speaking,
        Private,
        Direct,
        ThisPerson,
        Announce,
        Shout,
        NoOne,
    }

    /// <summary>
    /// What the player chose, for parts that colour themselves. Each of them brings the colour it has always had, and keeps it
    /// until the one it goes by is changed.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class UiColors
    {
        public const int SlotCount = (int)UiColorSlot.NoOne + 1;

        private static Color[] _slots = new Color[SlotCount];
        private static int _chosenSlots, _chosenStyles;

        /// <summary>Whether parts made from now on have to be given their colours, because the ones they come with are not the palette's.</summary>
        public static bool PaletteChanged => _chosenStyles != 0;

        public static bool IsChosen(UiColorSlot slot) => (_chosenSlots & (1 << (int)slot)) != 0;
        public static bool IsChosen(UiPaletteStyle style) => (_chosenStyles & (1 << (int)style)) != 0;

        public static Color Or(UiColorSlot slot, Color standard) => IsChosen(slot) ? _slots[(int)slot] : standard;

        /// <summary>The standard's opacity is kept.</summary>
        public static Color Or(UiPaletteStyle style, Color standard)
        {
            if (!IsChosen(style))
            {
                return standard;
            }
            Color color = UiStyleSettings.GetActivePalette().GetColor(style);
            color.a = standard.a;
            return color;
        }

        public static void Choose(UiColorSlot slot, Color color)
        {
            _slots[(int)slot] = color;
            _chosenSlots |= 1 << (int)slot;
        }

        public static void Choose(UiPaletteStyle style, Color color)
        {
            Put(style, color);
            _chosenStyles |= 1 << (int)style;
        }

        public static void Clear(UiColorSlot slot) => _chosenSlots &= ~(1 << (int)slot);

        public static void Clear(UiPaletteStyle style, Color standard)
        {
            Put(style, standard);
            _chosenStyles &= ~(1 << (int)style);
        }

        private static void Put(UiPaletteStyle style, Color color)
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            if (palette != null)
            {
                palette.SetColor(style, color);
            }
        }
    }
}
