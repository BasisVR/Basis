using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>The palette colours that decide whether the menu can be read.</summary>
    public struct BasisMenuInk
    {
        public Color Text, SecondText, Icons, Tint, Dark, Cards, Accent, Buttons, Fields;
    }

    /// <summary>What may be done with the player's colours, apart from the menu itself.</summary>
    public static class BasisUiColorRules
    {
        /// <summary>
        /// Below this a word cannot be told from what is behind it. The colours the menu comes with are all far above, so
        /// nothing is touched until somebody makes text and background nearly the same.
        /// </summary>
        public const float Floor = 1.6f;
        public const int RecentCount = 8;

        /// <summary>
        /// Moves colours apart that would leave the menu unreadable: text against the ground first, then everything text stands
        /// on against the text. Whatever was chosen, the way back can be read.
        /// </summary>
        public static BasisMenuInk KeepReadable(BasisMenuInk ink, Color standardGround)
        {
            Color ground = Ground(ink, standardGround);
            ink.Text = UiColorMath.Readable(ink.Text, ground, Floor);
            ink.SecondText = UiColorMath.Readable(ink.SecondText, ground, Floor);
            ink.Icons = UiColorMath.Readable(ink.Icons, ground, Floor);
            ink.Dark = UiColorMath.Readable(ink.Dark, ink.Text, Floor);
            ink.Fields = UiColorMath.Readable(ink.Fields, ink.Text, Floor);
            ink.Buttons = UiColorMath.Readable(ink.Buttons, ink.Text, Floor);
            ink.Accent = UiColorMath.Readable(ink.Accent, ink.Text, Floor);
            if (UiColorMath.Contrast(UiColorMath.Over(ink.Cards, ground), ink.Text) < Floor)
            {
                float alpha = ink.Cards.a;
                ink.Cards = ground;
                ink.Cards.a = alpha;
            }
            return ink;
        }

        /// <summary>The tint can only darken the moving background. Its glows are faint enough to be left out.</summary>
        public static Color Ground(BasisMenuInk ink, Color standardGround)
        {
            Color ground = standardGround * ink.Tint;
            ground.a = 1f;
            return ground;
        }

        /// <summary>Whether a colour is hard to see where it is used, and harder than the one it came with.</summary>
        public static bool IsPoor(Color color, Color standard, Color against)
        {
            float contrast = UiColorMath.Contrast(color, against);
            return contrast < UiColorMath.PoorContrast && contrast < UiColorMath.Contrast(standard, against) - 0.01f;
        }

        /// <summary>The colours used last, newest first, as one line of text.</summary>
        public static string AddRecent(string recent, Color color)
        {
            List<Color> colors = ReadRecent(recent);
            colors.RemoveAll(known => UiColorMath.Same(known, color));
            colors.Insert(0, color);
            if (colors.Count > RecentCount)
            {
                colors.RemoveRange(RecentCount, colors.Count - RecentCount);
            }
            return string.Join(",", colors.ConvertAll(UiColorMath.Write));
        }

        public static List<Color> ReadRecent(string recent)
        {
            List<Color> colors = new List<Color>();
            if (string.IsNullOrEmpty(recent))
            {
                return colors;
            }
            foreach (string part in recent.Split(','))
            {
                if (colors.Count < RecentCount && UiColorMath.TryParse(part, out Color color))
                {
                    colors.Add(color);
                }
            }
            return colors;
        }

        /// <summary>A typed or shared colour in the form it is saved in. Empty stands for the menu's own colour.</summary>
        public static bool TryConform(string text, bool keepsOpacity, out string saved)
        {
            saved = string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                return true;
            }
            if (!UiColorMath.TryParse(text, out Color color))
            {
                return false;
            }
            if (!keepsOpacity)
            {
                color.a = 1f;
            }
            saved = UiColorMath.Write(color);
            return true;
        }

        public static bool SameSaved(string a, string b)
        {
            bool hasOne = UiColorMath.TryParse(a, out Color one), hasOther = UiColorMath.TryParse(b, out Color other);
            return hasOne == hasOther && (!hasOne || UiColorMath.Same(one, other));
        }
    }

    /// <summary>Colours that belong together. What a set does not name keeps the colour the menu comes with.</summary>
    public sealed class BasisUiColorSet
    {
        public readonly string Id, TextKey;
        private readonly Dictionary<string, string> _colors;

        private BasisUiColorSet(string id, string textKey, params (string Key, string Color)[] colors)
        {
            Id = id;
            TextKey = textKey;
            _colors = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string key, string color) in colors)
            {
                _colors.Add(key, color.Length == 6 ? color + "FF" : color);
            }
        }

        public string ColorFor(string bindingKey) => _colors.TryGetValue(bindingKey, out string color) ? color : string.Empty;
        public IEnumerable<string> Keys => _colors.Keys;

        public const string Default = "default";

        public static BasisUiColorSet[] All() => new[]
        {
            new BasisUiColorSet(Default, "settings.uiColors.default"),
            new BasisUiColorSet("contrast", "settings.uiColors.set.contrast",
                ("ui_palette_bg1", "707070"), ("ui_palette_bg3", "000000A0"), ("ui_palette_black", "000000"), ("ui_palette_edge", "FFFFFF99"),
                ("ui_palette_accent", "1F5FBF"), ("ui_palette_button", "2A2A3A"), ("ui_palette_inputfield", "0A0A12"), ("ui_palette_scrollbar", "B8B8C8"),
                ("ui_palette_font1", "FFFFFF"), ("ui_palette_font2", "ECECEC"), ("ui_palette_white", "FFFFFF"),
                ("ui_palette_success", "3DF08A"), ("ui_palette_caution", "FFD84D"), ("ui_palette_danger", "FF8080")),
            new BasisUiColorSet("midnight", "settings.uiColors.set.midnight",
                ("ui_palette_bg1", "7FA8F0"), ("ui_palette_bg3", "3A5A8C33"), ("ui_palette_black", "05080F"),
                ("ui_palette_accent", "2E6FC0"), ("ui_palette_button", "2F4A70"), ("ui_palette_inputfield", "16243A"), ("ui_palette_scrollbar", "3F6396"),
                ("ui_palette_font1", "F2F6FF"), ("ui_palette_font2", "C9D6EA")),
            new BasisUiColorSet("forest", "settings.uiColors.set.forest",
                ("ui_palette_bg1", "90D8A0"), ("ui_palette_bg3", "3F6B4D33"), ("ui_palette_black", "050A06"),
                ("ui_palette_accent", "2A7544"), ("ui_palette_button", "355C41"), ("ui_palette_inputfield", "17301F"), ("ui_palette_scrollbar", "4C7D5A"),
                ("ui_palette_font1", "F3FBF4"), ("ui_palette_font2", "CBE0CF")),
            new BasisUiColorSet("ember", "settings.uiColors.set.ember",
                ("ui_palette_bg1", "F0B090"), ("ui_palette_bg3", "7A4A3633"), ("ui_palette_black", "0D0605"),
                ("ui_palette_accent", "A8482A"), ("ui_palette_button", "6B3F30"), ("ui_palette_inputfield", "3A1F18"), ("ui_palette_scrollbar", "8A5643"),
                ("ui_palette_font1", "FFF6F0"), ("ui_palette_font2", "E8D2C6")),
        };
    }
}
