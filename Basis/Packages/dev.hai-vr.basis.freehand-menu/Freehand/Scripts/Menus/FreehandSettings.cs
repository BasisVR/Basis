// Settings: the values of the Options page (bookmarks, appearance, snap mode, thumbstick select, hold and release to click, sharing the menu with others, seeing the others' menus, sound, debug, user-content language) and what clicking them does. Loading and saving them is in
// Data/FreehandSettingsFile.cs, the language is in Localization/FreehandTranslations.cs.
// The menu holds it as _settings.

using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandSettings
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandSettings(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- The rows of the Options page ----
        private const int OptLock = 0;
        private const int OptSnap = 1;
        internal const int OptSound = 3;
        private const int OptTextSize = 4;
        private const int OptShare = 5;         // Show menu to other users (a sub-menu: Yes / Yes, except Avatar menu / No)
        private const int OptSeeOthers = 6;     // Show other users' menus: ON / OFF
        private const int OptRootTitle = 7;
        private const int OptCenter = 8;
        internal const int OptDebug = 9;
        private const int OptContentLanguage = 10;   // User-content language: a sub-menu (Menus/FreehandOwnMenus.cs). The language itself is on the Debug page
        internal const int OptAppearance = 11;
        internal const int OptBackground = 12;
        internal const int OptShadow = 13;
        internal const int OptBright = 14;
        private const int OptTextColor = 15;
        private const int OptCloseBtn = 16;     // Show close button: ON / OFF
        private const int OptStick = 17;        // Allow thumbstick select: ON / OFF (VR)
        private const int OptTextSizeDesktop = 19;   // Text size (Non-VR): the size of the desktop menu (OptTextSize is the VR one)
        internal const int OptMenuBackground = 20;   // Background opacity (OptBackground is Text background opacity)
        private const int OptHoldClick = 18;    // Alyx-style weapon switch (hold-and-release; the thumbstick, R on desktop): a sub-menu (Menus/FreehandOwnMenus.cs), OFF / ON
        private const int AppearanceRows = 10;   // the rows of the Appearance page (AppearanceList)
        internal static readonly int[] OptionList = System.Array.FindAll(
            new[] { OptAppearance, OptLock, OptSnap, OptStick, OptHoldClick, OptShare, OptSeeOthers, OptSound, OptContentLanguage, OptDebug },
            row => row != OptHoldClick || FreehandMenuSettings.HoldClickOffered);
        private static readonly int OptionRows = OptionList.Length;   // the rows of the Options page, see also AppearanceRows
        internal static readonly int[] AppearanceList = { OptTextSize, OptTextSizeDesktop, OptTextColor, OptBright, OptShadow, OptBackground, OptMenuBackground, OptCenter, OptRootTitle, OptCloseBtn };

        // ---- Settings (Options) ----
        internal readonly FreehandOpenSettings _open = new FreehandOpenSettings();       // how the menu is opened (only in Basis' Settings, Data/FreehandOpenSettings.cs)
        internal readonly FreehandMenuSettings _options = new FreehandMenuSettings();   // the options (and the settings text they are saved as)

        // ---- settings ----

        // Text brightness: the factor the colour of every menu text is multiplied by. 100% = 1 (white, and the hover colours as they are); 0% = the gray of OKLab lightness 0.2, i.e. the sRGB
        // value of (0.2 cubed) in linear light; in between the lightness goes from 0.2 to 1 in a straight line.
        internal float BrightFactor()
        {
            return _options.BrightFactor();
        }

        // The menu's own colour (hovering items outside a prop's menu) is the player's Text colour: OKLch with the lightness the menu always uses. A prop's own colour is not touched.
        internal void ApplyTextColor()
        {
            if (_menu._registry == null) return;
            _menu._registry.SetThemeCH(MainTheme, _options.TextChroma * 0.002f, _options.TextHue);
        }

        // A little square of that colour, for the Text colour row: a highlighted run of spaces.
        private string Swatch()
        {
            float bf = BrightFactor();   // (the hovered texts are drawn multiplied by the Text brightness: the square shows the colour as they look)
            int rgb = (Byte255(_menu._registry.ThemeR[MainTheme] * bf) << 16) | (Byte255(_menu._registry.ThemeG[MainTheme] * bf) << 8) | Byte255(_menu._registry.ThemeB[MainTheme] * bf);
            if (rgb != _swatchRgb || _swatch == null)
            {
                _swatchRgb = rgb;
                _swatch = "<mark=#" + rgb.ToString("x6") + ">   </mark>";   // (made again only when the colour changes)
            }
            return _swatch;
        }

        private string _swatch;
        private int _swatchRgb;

        private static int Byte255(float v) { return UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Clamp01(v) * 255f); }   // as FreehandMenuView.Hex2 rounds

        // A click on the Text colour page: the disc and the line are dragged (see UI/Widgets/FreehandSliderWidget.cs), "Reset to defaults" (item 3) brings the shipped colour back.
        internal bool ActivateTextColor(int slot)
        {
            if (slot != 3) return true;
            _options.TextChroma = 63;
            _options.TextHue = 280;
            ApplyTextColor();
            _menu._settingsFile.SettingsChanged();
            return true;
        }

        // The value of the slider options of Appearance (OptBackground, OptMenuBackground, OptShadow, OptBright: their pages are sliders of ours, Menus/FreehandOwnMenus.cs), 0-100,
        // and setting it.
        internal int OptSliderGet(int opt)
        {
            if (opt == OptMenuBackground) return _options.MenuBackground;
            return opt == OptShadow ? _options.Shadow : (opt == OptBright ? _options.Brightness : _options.Background);
        }

        internal void OptSliderSet(int opt, int v)
        {
            v = v < 0 ? 0 : (v > 100 ? 100 : v);
            if (OptSliderGet(opt) == v) return;
            if (opt == OptShadow) _options.Shadow = v;
            else if (opt == OptBright) _options.Brightness = v;
            else if (opt == OptMenuBackground) _options.MenuBackground = v;
            else _options.Background = v;
            _menu._settingsFile.SettingsChanged();
        }

        internal int _resetHand = -1;               // the hand whose Debug page shows "Are you sure?" on Reset to defaults (-1 none)

        // Reset to defaults (second click): every setting goes back to its default, except the language and the bookmarks, which stay as they are (and are saved).
        internal void ResetSettings()
        {
            _resetHand = -1;
            bool sawNone = _options.SeeOthers == 0;
            _options.ResetToDefaults();
            if (sawNone) _menu._mirror.SeeChanged();   // the others are told this player sees their menus again
            ApplyTextColor();
            ApplySize();
            _menu._settingsFile.SettingsChanged();
        }

        internal float SizeFactor()
        {
            int size = FreehandPlatform.IsDesktop ? _options.TextSizeDesktop : _options.TextSize;   // Text size (Non-VR) on the desktop, Text size (VR) otherwise
            return 0.5f + 0.5f * size / 3f;   // 25% = half the menu scale, 100% = the whole scale
        }

        internal string SizeText(int idx)
        {
            return idx == 0 ? "25%" : (idx == 1 ? "50%" : (idx == 2 ? "75%" : "100%"));
        }

        // A size was chosen on the Text size (VR) page, or on the Text size (Non-VR) page (desktop).
        internal bool ActivateTextSize(int slot, bool desktop = false)
        {
            int size = slot < 0 ? 0 : (slot > 3 ? 3 : slot);
            if (desktop) _options.TextSizeDesktop = size;
            else _options.TextSize = size;
            ApplySize();
            _menu._settingsFile.SettingsChanged();
            return true;
        }

        // The snap modes (saved as 0-5): 0 off, 1 at 50%, 2 at 25/50/75%, 3 every 10%, 4 every 1%, 5 every 5%. The page lists them OFF, 50%, 25/50/75%, 10%, 5%, 1%.
        internal int SnapModeAt(int place)
        {
            return place == 4 ? 5 : (place == 5 ? 4 : place);
        }

        // The translation key of a snap mode.
        internal int SnapKey(int mode)
        {
            return mode == 0 ? T_Off : (mode == 1 ? T_SnapAt1 : (mode == 2 ? T_SnapAt3 : (mode == 3 ? T_SnapEvery10 : (mode == 5 ? T_SnapEvery5 : T_SnapEvery1))));
        }

        internal string SnapText(int mode)
        {
            return _menu._translations.T(SnapKey(mode));
        }

        // The translation key of the label of an Options row (Bookmarks ... User-content language; Debug and Appearance open a page without a value: their text has the ">" icon).
        internal int OptionLabelKey(int row)
        {
            if (row == OptLock) return T_Lock;
            if (row == OptSnap) return T_Snap;
            if (row == OptSound) return T_Sound;
            if (row == OptTextSize) return T_TextSize;
            if (row == OptTextSizeDesktop) return T_TextSizeDesktop;
            if (row == OptShare) return T_ShareMenu;
            if (row == OptSeeOthers) return T_SeeOthers;
            if (row == OptRootTitle) return T_RootTitle;
            if (row == OptCloseBtn) return T_CloseBtn;
            if (row == OptStick) return T_StickSel;
            if (row == OptHoldClick) return T_HoldClick;
            if (row == OptCenter) return T_Center;
            if (row == OptDebug) return T_DebugSub;
            if (row == OptAppearance) return T_AppearanceSub;   // centred, with the ">" in its label like Debug
            if (row == OptBackground) return T_Background;
            if (row == OptMenuBackground) return T_MenuBackground;
            if (row == OptShadow) return T_Shadow;
            if (row == OptBright) return T_Brightness;
            if (row == OptTextColor) return T_TextColor;
            return T_ContentLang;
        }

        // The translation key of the value of an Options row, -1 when it is not a translated text (Text size: a percentage, Debug: none).
        internal int OptionValueKey(int row)
        {
            if (row == OptLock) return BookmarksKey(_options.LockBookmarks);
            if (row == OptSnap) return SnapKey(_options.Snap);
            if (row == OptSound) return _options.Sound == 1 ? T_On : T_Off;
            if (row == OptShare) return ShareKey(_options.Share);
            if (row == OptSeeOthers) return _options.SeeOthers == 1 ? T_On : T_Off;
            if (row == OptRootTitle) return _options.RootTitle == 1 ? T_On : T_Off;
            if (row == OptCloseBtn) return _options.CloseButton == 1 ? T_On : T_Off;
            if (row == OptStick) return _options.StickSelect == 1 ? T_On : T_Off;
            if (row == OptHoldClick) return _options.HoldClick == 1 ? T_On : T_Off;
            if (row == OptCenter) return _options.CenterVr == 1 ? T_On : T_Off;
            if (row == OptContentLanguage) return ContentLanguageKey(_options.ContentLanguage);
            return -1;
        }

        // The rule: every row of the Options page that opens a sub-menu has the ">" icon to the right of its value. (Debug has no value: it is a centred row and its label has the icon.)
        private bool OptionOpensPage(int row)
        {
            return row == OptLock || row == OptSnap || row == OptTextSize || row == OptTextSizeDesktop || row == OptContentLanguage || row == OptAppearance || row == OptBackground || row == OptMenuBackground || row == OptShare || row == OptHoldClick || row == OptShadow || row == OptBright || row == OptTextColor;
        }

        internal string OptionValue(int row)
        {
            if (row == OptDebug || row == OptAppearance) return "";
            if (row == OptMenuBackground) return _menu._strings.Join(_menu._strings.Percent(_options.MenuBackground), SubIcon);
            int key = OptionValueKey(row);
            string v = key >= 0 ? _menu._translations.T(key) : (row == OptTextSize ? SizeText(_options.TextSize) : (row == OptTextSizeDesktop ? SizeText(_options.TextSizeDesktop) : (row == OptBackground ? _menu._strings.Percent(_options.Background) : (row == OptShadow ? _menu._strings.Percent(_options.Shadow) : (row == OptBright ? _menu._strings.Percent(_options.Brightness) : Swatch())))));
            return _menu._strings.Join(v, OptionOpensPage(row) ? SubIcon : "");
        }

        // A new Text size: open menus are laid out again around the same start, everything scales with it.
        internal void ApplySize()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                if (_menu._hands[hand].Drawn == 0) continue;
                _menu._hands[hand].MScale = _menu._hands[hand].SphereScale * SizeFactor();
                _menu._layout.Layout(hand);
            }
        }

        // ---- clicks on the Options page and its value pages ----

        // The row of the setting `slot` (see Opt*) was clicked, in place `row` of the Options or Appearance page (Menus/FreehandOwnMenus.cs). Returns true (the menu stays open).
        internal bool ActivateOption(int hand, int slot, int row)
        {
            int pslot = row;   // the place of the clicked row on the page (the page it opens remembers it for < Back)
            FreehandOwnMenus own = _menu._own;
            if (slot == OptAppearance) { own.Open(hand, own.Appearance, pslot); return true; }
            if (slot == OptBackground) { own.Open(hand, own.Background, pslot); return true; }
            if (slot == OptMenuBackground) { own.Open(hand, own.MenuBackground, pslot); return true; }
            if (slot == OptShadow) { own.Open(hand, own.Shadow, pslot); return true; }
            if (slot == OptBright) { own.Open(hand, own.Bright, pslot); return true; }
            if (slot == OptTextColor) { own.Open(hand, own.TextColor, pslot); return true; }
            if (slot == OptLock) own.Open(hand, own.Bookmarks, pslot);
            else if (slot == OptSnap) own.Open(hand, own.Snap, pslot);
            else if (slot == OptSound)
            {
                _options.Sound = _options.Sound == 1 ? (byte)0 : (byte)1;
                _menu._router.Click(hand, pslot);   // only plays when the sound is now ON
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptTextSize) own.Open(hand, own.TextSize, pslot);
            else if (slot == OptTextSizeDesktop) own.Open(hand, own.TextSizeDesktop, pslot);
            else if (slot == OptShare) own.Open(hand, own.Share, pslot);
            else if (slot == OptHoldClick) own.Open(hand, own.Alyx, pslot);
            else if (slot == OptSeeOthers)
            {
                _options.SeeOthers = _options.SeeOthers == 1 ? (byte)0 : (byte)1;
                if (_options.SeeOthers == 0) _menu._ghostView.FreeAllGhosts();
                _menu._mirror.SeeChanged();
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptRootTitle)
            {
                _options.RootTitle = _options.RootTitle == 1 ? (byte)0 : (byte)1;
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptStick)
            {
                _options.StickSelect = _options.StickSelect == 1 ? (byte)0 : (byte)1;
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptHoldClick)
            {
                _options.HoldClick = _options.HoldClick == 1 ? (byte)0 : (byte)1;
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptCloseBtn)
            {
                _options.CloseButton = _options.CloseButton == 1 ? (byte)0 : (byte)1;
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptCenter)
            {
                _options.CenterVr = _options.CenterVr == 1 ? (byte)0 : (byte)1;
                _menu._settingsFile.SettingsChanged();
            }
            else if (slot == OptDebug) own.Open(hand, own.Debug, pslot);
            else own.Open(hand, own.ContentLanguage, pslot);
            return true;
        }

        // The translation key of a User-content language choice (a FreehandContentLanguage value).
        internal int ContentLanguageKey(int order)
        {
            if (order == FreehandContentLanguage.CurrentThenEnglishThenDefault) return T_ContentCurrentEnglishDefault;
            if (order == FreehandContentLanguage.EnglishThenDefault) return T_ContentEnglishDefault;
            return order == FreehandContentLanguage.DefaultOnly ? T_ContentDefault : T_ContentCurrentDefault;
        }

        // A choice was made on the User-content language page (item 0 is the description). The props' texts are picked again at the next frame (FreehandPropText.PumpPropText).
        internal bool ActivateContentLanguage(int slot)
        {
            if (slot < 1 || slot > FreehandContentLanguage.Count) return true;
            _options.ContentLanguage = (byte)(slot - 1);
            _menu._settingsFile.SettingsChanged();
            return true;
        }

        // The translation key of a Bookmarks choice (0 Editable, 1 Shown, 2 Hidden).
        internal int BookmarksKey(int mode)
        {
            return mode == 1 ? T_BmShown : (mode == 2 ? T_BmHidden : T_BmEditable);
        }

        // The translation key of a Show menu to other users choice (0 Yes, 1 Yes, except Avatar menu, 2 No).
        internal int ShareKey(int mode)
        {
            return mode == 0 ? T_ShareYes : (mode == 1 ? T_ShareNoAv : T_ShareNo);
        }

        // The choice sets the two flags the sending code reads: the menu is shared at all, and the Avatar sub-menu is shared too.
        // A choice was made on the Show menu to other users page (item 0 is the description).
        // A choice was made on the Alyx-style weapon switch page: slot 1 OFF, slot 2 ON (slot 0 is the description).
        internal bool ActivateAlyx(int slot)
        {
            if (slot < 1 || slot > 2) return true;
            _options.HoldClick = (byte)(slot - 1);
            _menu._settingsFile.SettingsChanged();
            return true;
        }

        internal bool ActivateShare(int slot)
        {
            if (slot < 1 || slot > 3) return true;
            _options.Share = (byte)(slot - 1);
            _options.ApplyShare();
            _menu._settingsFile.SettingsChanged();
            return true;
        }

        // The description item: a text block of about 70% of the regular size that wraps by itself. The wrapping is done here (lines of at most DescWidth metres at menu scale 1, by the estimated
        // widths of the characters), so that the other players' copy draws the same lines.
        internal const float DescScale = 0.7f;
        private const float DescWidth = 0.5f;
        internal const float DescLine = 0.036f;         // the height of one line of a description (metres at menu scale 1)
        private string _descText = "";
        private int _descLang = -1;
        private int _descKey = -1;                     // the description _descText is the wrapped text of

        // The text without its spaces at both ends.
        private string TrimSpaces(string s)
        {
            int a = 0;
            int e = s.Length;
            while (a < e && s[a] == ' ') a++;
            while (e > a && s[e - 1] == ' ') e--;
            return s.Substring(a, e - a);
        }

        private string WrapDescription(string text)
        {
            string result = "";
            string line = "";
            float lineWidth = 0f;
            int lastBreak = -1;       // index in line after which it can be broken (after a space or a CJK character)
            for (int i = 0; i < text.Length; i++)
            {
                string ch = text.Substring(i, 1);
                int code = text[i];
                float charWidth = _menu._layout.TextWidth(ch) * DescScale;
                if (lineWidth + charWidth > DescWidth && code != 32)
                {
                    if (lastBreak > 0)
                    {
                        result = result + (result.Length > 0 ? "\n" : "") + TrimSpaces(line.Substring(0, lastBreak));
                        line = TrimSpaces(line.Substring(lastBreak));
                    }
                    else
                    {
                        result = result + (result.Length > 0 ? "\n" : "") + line;
                        line = "";
                    }
                    lineWidth = line.Length > 0 ? _menu._layout.TextWidth(line) * DescScale : 0f;
                    lastBreak = -1;
                }
                line = line + ch;
                lineWidth += charWidth;
                if (code == 32 || code >= 0x2E80) lastBreak = line.Length;
            }
            return result + (result.Length > 0 ? "\n" : "") + line;
        }

        // The text key of the description (item 0) of the page of the hand, -1 when it has none.
        internal int PageDescKey(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            if (IsOwnKind(kind))
            {
                // one of our own menus whose first item is a description (FlagDesc)
                FreehandOwnItem first = _menu._menus.OwnItemAt(hand, 0);
                return first != null && (_menu._router.ItemFlags(hand, 0) & FlagDesc) != 0 ? first.TextKeyAt(hand, 0) : -1;
            }
            return -1;
        }

        // Favourites > Edit mode: how favourites are added depends on VR (the thumbstick) or desktop (right-click).
        internal int FavEditDescKey()
        {
            return FreehandPlatform.IsDesktop ? T_FavEditDescDesk : T_FavEditDescVr;
        }

        internal bool IsDescKey(int key)
        {
            return key == T_ShareDesc || key == T_ContentLangDesc || key == T_AlyxDesc || key == T_FavEditDescVr || key == T_FavEditDescDesk;
        }

        // The lines a description has in the language `lang` (the sender's, for another player's menu). The framework resolves a key in its current language only, so this is the line count in this player's language:
        // in the ghost of a menu from a language that wraps the description differently, the rows below it can sit a line off (cosmetic).
        internal int DescriptionLinesIn(int key, int lang)
        {
            return DescriptionLines(key);
        }

        internal string DescriptionText(int key)
        {
            if (_descLang != _menu._translations.Lang || _descKey != key)
            {
                _descLang = _menu._translations.Lang;
                _descKey = key;
                _descText = WrapDescription(_menu._translations.T(key));
            }
            return _descText;
        }

        internal int DescriptionLines(int key)
        {
            string d = DescriptionText(key);
            int n = 1;
            for (int i = 0; i < d.Length; i++) if (d[i] == '\n') n++;
            return n;
        }

        // A choice was made on the Bookmarks page.
        internal bool ActivateBookmarks(int slot)
        {
            _options.LockBookmarks = (byte)(slot < 0 ? 0 : (slot > 2 ? 2 : slot));
            _menu._settingsFile.SettingsChanged();
            return true;
        }

        // A snap mode was chosen on the Snap sliders page.
        internal bool ActivateSnap(int slot)
        {
            _options.Snap = (byte)SnapModeAt(slot);
            _menu._settingsFile.SettingsChanged();
            return true;
        }
    }
}
