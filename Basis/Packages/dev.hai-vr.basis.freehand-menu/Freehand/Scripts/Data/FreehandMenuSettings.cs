// The player's options (Options and Appearance pages) and the text they are saved as. Loading, saving (FreehandSave, with retries), the language and the bookmarks are the
// menu's (Data/FreehandSettingsFile.cs); this class only holds the values and turns them into the settings text and back.
//
// The settings text (one byte per character):
//   0 language (Lang* index, 0-8), 1 unused (was "Menu item order: Mirror left hand"; written 0, not read), 2 sound 0/1, 3 text size 0-3, 4 lock bookmarks 0-2, 5 snap mode 0-5, 6 visible to others 0/1, 7 avatar menu visible to others 0/1,
//   8 root title 0/1, 9 centre mode 0-3, 10-11 background (hex), 12 see others 0/1, 13-14 shadow (hex), 15-16 text size in % (hex, from when it was a slider), 17-18 brightness (hex),
//   19-21 text colour hue (hex), 22-23 its chroma (hex), 24 close button 0/1, 25 thumbstick select 0/1, 26 hold and release to click 0/1 (read as 0 while HoldClickOffered is false),
//   27 text size when the menu is not used in VR (0-3; older texts end before it: then it is the same as 3),
//   28-29 background opacity (hex; older texts end before it: then 50),
//   30 User-content language 0-3 (FreehandContentLanguage; older texts end before it: then 0),
//   then "|" + the hex of each bookmark's key (4 hex digits per character). Shorter texts from older builds (3, 4, 6... characters) are accepted.
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // "User-content language": which of a prop's translations the player reads, and in which order they are tried. A prop's default is its fallback language
    // (BasisFreehandMenuShim.SetFallbackLanguage); it is always the last one tried, and a key with no text there is shown as it is. The values are saved: never renumber them.
    internal static class FreehandContentLanguage
    {
        internal const int CurrentThenDefault = 0;             // the language of the menu, then the prop's default (the default of the setting)
        internal const int CurrentThenEnglishThenDefault = 1;
        internal const int EnglishThenDefault = 2;
        internal const int DefaultOnly = 3;
        internal const int Count = 4;

        internal static bool TriesCurrent(int order) => order == CurrentThenDefault || order == CurrentThenEnglishThenDefault;
        internal static bool TriesEnglish(int order) => order == CurrentThenEnglishThenDefault || order == EnglishThenDefault;
    }

    internal sealed class FreehandMenuSettings
    {
        private const string Hex = "0123456789abcdef";

        // The "Alyx-style weapon switch" option (hold-and-release) is disabled: it has no row, no Basis settings toggle and no bookmark, and HoldClick is always OFF, whatever was saved.
        // true offers it again (the default stays OFF).
        internal static readonly bool HoldClickOffered = false;

        internal byte ContentLanguage;        // User-content language: a FreehandContentLanguage value
        internal byte Sound;
        internal byte Share;                  // Show menu to other users: 0 Yes, 1 Yes, except Avatar menu (default), 2 No
        internal byte SeeOthers;              // Show other users' menus: 1 (default) = this player sees the menus of the others, 0 = not, and the others are told so (PacketSee)
        internal byte Visible;                // Show menu to other users is not No: 1 = other players see a read-only copy of this player's open menu (from Share)
        internal byte AvatarVisible;          // Avatar menu visible to others: 0 (default) = while this player is inside the Avatar sub-menu, the others see no menu at all (from Share)
        internal byte CenterVr;               // Keep menus centred (VR): 1 ON (default), 0 OFF. On desktop menus are always kept centred
        internal byte RootTitle;              // Show root menu title: 1 (default) = the main menu shows its name, "Freehand menu", as the title of a sub-menu
        internal byte StickSelect;            // Allow thumbstick select: 0 (default) = off; 1 = in VR the direction of the thumbstick picks the hovered item
        internal byte HoldClick;              // Alyx-style weapon switch: 0 (default) = never; 1 = on a circular layout, holding the thumbstick (R) that opened the menu and releasing it over an item clicks it (FreehandControls.ReleaseActivates). See HoldClickOffered
        internal byte CloseButton;            // Show close button: 1 (default) = the x right of the title is shown
        internal byte LockBookmarks;          // Bookmarks: 0 Editable, 1 Shown (the star and the triangles are hidden), 2 Hidden (as Shown, and the bookmarks bar is not shown)
        internal byte Snap;                   // Snap sliders: 0 off, 1 at 50%, 2 at 25 / 50 / 75%, 3 every 10%, 4 every 1%, 5 every 5%
        internal int Background;              // Text background opacity: 0-100 %, default 0 = no rectangle behind the texts
        internal int MenuBackground;          // Background opacity: the faint background of the menu, 0-100 % of its full strength, default 50; 0 = it is not drawn
        internal int Brightness;              // Text brightness: 0-100 %, default 80; 100 = white; 0 = a gray of OKLab lightness 0.2
        internal int TextChroma;              // Text colour: the chroma (in steps of 0.002, 0-200) and the hue (degrees, 0-359) of the menu's own hover colour; the default is the Basis accent, bluish
        internal int TextHue;
        internal int Shadow;                  // Text shadow: 0-100 %, default 50 (0 = the usual shadow)
        internal int TextSizeDesktop;         // Text size (Non-VR): the same four choices, for the desktop menu (default 1). TextSize below is Text size (VR)
        internal int TextSize;                // Text size (VR): 0 = 25%, 1 = 50% (default), 2 = 75%, 3 = 100%. Four choices and not a slider: a slider cannot be moved while the menu it is on changes size under the aim

        private float _brightMultiplier = 1f;
        private int _brightMultiplierFor = 100;           // (the factor of 100%, 1, is what _brightMultiplier holds at first)

        internal FreehandMenuSettings()
        {
            ResetToDefaults();
        }

        // Every option back to its default (the language and the bookmarks are not options).
        internal void ResetToDefaults()
        {
            ContentLanguage = FreehandContentLanguage.CurrentThenDefault;
            Sound = 1;
            Share = 1;
            ApplyShare();
            SeeOthers = 1;
            CenterVr = 1;
            RootTitle = 1;
            CloseButton = 1;
            StickSelect = 0;
            HoldClick = 0;
            LockBookmarks = 0;
            Snap = 1;
            Background = 0;
            MenuBackground = 50;
            Shadow = 50;
            Brightness = 80;
            TextChroma = 63;
            TextHue = 280;
            TextSize = 1;
            TextSizeDesktop = 1;
        }

        // The two saved flags follow the choice of Show menu to other users.
        internal void ApplyShare()
        {
            Visible = Share == 2 ? (byte)0 : (byte)1;
            AvatarVisible = Share == 0 ? (byte)1 : (byte)0;
        }

        // Text brightness: the factor the colour of every menu text is multiplied by. 100% = 1 (white, and the hover colours as they are); 0% = the gray of OKLab lightness 0.2, i.e. the sRGB
        // value of (0.2 cubed) in linear light; in between the lightness goes from 0.2 to 1 in a straight line.
        internal float BrightFactor()
        {
            if (_brightMultiplierFor != Brightness)
            {
                _brightMultiplierFor = Brightness;
                float lab = 0.2f + 0.8f * Brightness / 100f;
                float lin = lab * lab * lab;
                _brightMultiplier = lin <= 0.0031308f ? 12.92f * lin : 1.055f * Mathf.Pow(lin, 1f / 2.4f) - 0.055f;
            }
            return _brightMultiplier;
        }

        // ---- the settings text ----

        // The settings text without the bookmarks. The language is one digit: it is not read back (the framework has the language), and a longer number would shift all that follows.
        internal string Encode(int lang)
        {
            int sizePct = TextSize * 100 / 3;
            return "" + (lang >= 0 && lang <= 9 ? lang : 0) + "0" + (Sound == 1 ? "1" : "0") + TextSize + LockBookmarks + Snap + Visible + AvatarVisible + RootTitle + (CenterVr == 1 ? "3" : "0")
                + Hex[Background / 16] + "" + Hex[Background % 16] + "" + SeeOthers + Hex[Shadow / 16] + "" + Hex[Shadow % 16]
                + Hex[sizePct / 16] + "" + Hex[sizePct % 16] + "" + Hex[Brightness / 16] + "" + Hex[Brightness % 16]
                + "" + Hex[TextHue / 256] + "" + Hex[(TextHue / 16) % 16] + "" + Hex[TextHue % 16] + "" + Hex[TextChroma / 16] + "" + Hex[TextChroma % 16]
                + "" + CloseButton + StickSelect + HoldClick + TextSizeDesktop + Hex[MenuBackground / 16] + "" + Hex[MenuBackground % 16]
                + "" + ContentLanguage;
        }

        // Reads the options of a settings text (at least 3 characters). Returns the language digit (not checked), and bookmarkAt: where the "|" of the bookmarks is, -1 when there is none.
        internal int Decode(string text, out int bookmarkAt)
        {
            int lang = text[0] - '0';
            Sound = text[2] == '0' ? (byte)0 : (byte)1;
            if (text.Length >= 4 && text[3] >= '0' && text[3] <= '3') TextSize = text[3] - '0';   // Text size: one of four
            if (text.Length >= 6 && text[4] >= '0' && text[4] <= '2' && text[5] >= '0' && text[5] <= '5')
            {
                LockBookmarks = (byte)(text[4] - '0');
                Snap = (byte)(text[5] - '0');
            }
            if (text.Length >= 7 && text[4] >= '0' && text[4] <= '2' && (text[6] == '0' || text[6] == '1')) Visible = text[6] == '1' ? (byte)1 : (byte)0;
            if (text.Length >= 8 && (text[7] == '0' || text[7] == '1')) AvatarVisible = text[7] == '1' ? (byte)1 : (byte)0;
            if (text.Length >= 8)
            {
                Share = Visible == 0 ? (byte)2 : (AvatarVisible == 1 ? (byte)0 : (byte)1);   // the two saved flags make the three choices of Show menu to other users
                ApplyShare();
            }
            if (text.Length >= 13 && (text[12] == '0' || text[12] == '1')) SeeOthers = text[12] == '1' ? (byte)1 : (byte)0;
            if (text.Length >= 9 && (text[8] == '0' || text[8] == '1')) RootTitle = text[8] == '1' ? (byte)1 : (byte)0;
            if (text.Length >= 10 && text[9] >= '0' && text[9] <= '3') CenterVr = text[9] >= '2' ? (byte)1 : (byte)0;   // 0 OFF, 3 ON; of the four choices there were, 2 (VR only) is ON too and 1 (Desktop only) is OFF
            if (text.Length >= 12 && HexDigit(text[10]) >= 0 && HexDigit(text[11]) >= 0)
            {
                int bg = HexDigit(text[10]) * 16 + HexDigit(text[11]);
                if (bg <= 100) Background = bg;   // Text background opacity: two hex digits (00-64)
            }
            if (text.Length >= 15 && HexDigit(text[13]) >= 0 && HexDigit(text[14]) >= 0)
            {
                int sh = HexDigit(text[13]) * 16 + HexDigit(text[14]);
                if (sh <= 100) Shadow = sh;   // Text shadow: two hex digits
            }
            if (text.Length >= 17 && HexDigit(text[15]) >= 0 && HexDigit(text[16]) >= 0)
            {
                int sz = HexDigit(text[15]) * 16 + HexDigit(text[16]);
                if (sz <= 100) TextSize = (sz * 3 + 50) / 100;   // Text size was a slider for a while (two hex digits, 0-100): the nearest of the four sizes. Still written, as the size's own percentage, so the places of the later settings stay
            }
            if (text.Length >= 19 && HexDigit(text[17]) >= 0 && HexDigit(text[18]) >= 0)
            {
                int br = HexDigit(text[17]) * 16 + HexDigit(text[18]);
                if (br <= 100) Brightness = br;   // Text brightness: two hex digits
            }
            if (text.Length >= 24 && HexDigit(text[19]) >= 0 && HexDigit(text[20]) >= 0 && HexDigit(text[21]) >= 0 && HexDigit(text[22]) >= 0 && HexDigit(text[23]) >= 0)
            {
                int hh = HexDigit(text[19]) * 256 + HexDigit(text[20]) * 16 + HexDigit(text[21]);
                int cc = HexDigit(text[22]) * 16 + HexDigit(text[23]);
                if (hh < 360 && cc <= 200)
                {
                    TextHue = hh;   // Text colour: the hue (three hex digits) and the chroma (two)
                    TextChroma = cc;
                }
            }
            if (text.Length >= 25 && (text[24] == '0' || text[24] == '1')) CloseButton = text[24] == '1' ? (byte)1 : (byte)0;
            if (text.Length >= 26 && (text[25] == '0' || text[25] == '1')) StickSelect = text[25] == '1' ? (byte)1 : (byte)0;
            if (!HoldClickOffered) HoldClick = 0;   // forced OFF for players who had it ON (the next save writes the 0)
            else if (text.Length >= 27 && (text[26] == '0' || text[26] == '1')) HoldClick = text[26] == '1' ? (byte)1 : (byte)0;   // (older saves end before it, or have the bookmarks' "|" there: OFF)
            TextSizeDesktop = text.Length >= 28 && text[27] >= '0' && text[27] <= '3' ? text[27] - '0' : TextSize;   // (an older text has none: both sizes are the one it had)
            bookmarkAt = -1;
            for (int c = 4; c < text.Length; c++)
            {
                if (text[c] == '|') { bookmarkAt = c; break; }
            }
            MenuBackground = 50;   // (an older text has none)
            if (text.Length >= 30 && (bookmarkAt < 0 || bookmarkAt >= 30) && HexDigit(text[28]) >= 0 && HexDigit(text[29]) >= 0)   // (not the digits of an older text's bookmarks)
            {
                int mb = HexDigit(text[28]) * 16 + HexDigit(text[29]);
                if (mb <= 100) MenuBackground = mb;
            }
            ContentLanguage = FreehandContentLanguage.CurrentThenDefault;   // (an older text has none)
            if (text.Length >= 31 && (bookmarkAt < 0 || bookmarkAt >= 31) && text[30] >= '0' && text[30] < '0' + FreehandContentLanguage.Count) ContentLanguage = (byte)(text[30] - '0');
            return lang;
        }

        // ---- hex helpers (the bookmarks here, the avatar arrangement in Data/FreehandSettingsFile.cs) ----

        private static int HexDigit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            return -1;
        }

        // Four hex digits per character.
        internal static string HexEncode(string t)
        {
            char[] r = new char[t.Length * 4];
            for (int i = 0; i < t.Length; i++)
            {
                int c = t[i];
                r[i * 4] = Hex[(c >> 12) & 15];
                r[i * 4 + 1] = Hex[(c >> 8) & 15];
                r[i * 4 + 2] = Hex[(c >> 4) & 15];
                r[i * 4 + 3] = Hex[c & 15];
            }
            return new string(r, 0, r.Length);
        }

        // The characters encoded by HexEncode in t[from, to) (a last incomplete group is ignored).
        internal static string HexDecode(string t, int from, int to)
        {
            int n = to - from >= 4 ? (to - from) / 4 : 0;
            char[] r = new char[n];
            for (int j = 0; j < n; j++)
            {
                int i = from + j * 4;
                int c = 0;
                for (int d = 0; d < 4; d++)
                {
                    int x = t[i + d];
                    c = c * 16 + (x >= 'a' ? x - 'a' + 10 : x - '0');
                }
                r[j] = (char)c;
            }
            return new string(r, 0, n);
        }
    }
}
