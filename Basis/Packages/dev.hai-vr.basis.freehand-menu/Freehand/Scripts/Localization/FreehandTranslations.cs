// Localization: the display languages (their indices, the tags props use to say which language a text is in, and the font set each one uses), and the menu's own texts.
// The menu's own texts live in the Basis Framework's localization system: the JSON files in Freehand/Localization/Languages/ (the folder the framework registers on its own, see
// BasisLocalizationAddressableSetup) are merged by key into the framework's tables, and BasisLocalization.Get resolves them in the language the framework has selected. The menu follows the
// framework's language (the Language page and the settings tab call BasisLocalization.LoadLanguage; Sync reads the new language), it keeps no language of its own.
// A plain class owned by FreehandMenu (_translations); the constants are available by simple name in the menu files through "using static".
using System;
using Basis.BasisUI;
namespace HVR.Freehand.Internal
{
    internal sealed class FreehandTranslations
    {
        internal int Lang;                           // the display language: a Lang* index (sent to other players, and the font set of the texts), kept equal to the framework's language by Sync
        private readonly string[] _label;          // the menu's own texts in the framework's current language, by key: the text alone (Label)
        private readonly string[] _tr;             // the same as the menu draws them: with the icon before it and the arrow after it of the keys that have one (T)
        private bool _ready;                       // true once the framework had the texts (it has not before its content is loaded)

        // ---- Language indices ----
        // The languages the menu knows by index (the index travels in packets and in the saved settings: never renumber, only append). Each is a language code of the framework (see LangCodes).
        internal const int LangEn = 0;
        internal const int LangJa = 1;
        internal const int LangKo = 2;                      // not in the framework's own files: Freehand/Localization/Languages/ko.json adds it
        internal const int LangZhTw = 3;                    // Traditional Chinese (framework code zh-Hant, drawn with the Taiwan or the Hong Kong font)
        internal const int LangZhCn = 4;                    // Simplified Chinese (zh-Hans)
        internal const int LangEs = 5;
        internal const int LangDe = 6;
        internal const int LangFr = 7;
        internal const int LangZhHk = 8;                    // Traditional Chinese (Hong Kong): unused as a language (the framework has one Traditional Chinese, zh-Hant, and its CJK glyph style chooses the font, see FreehandFontSets); the index stays for saved settings and packets
        internal const int LangIt = 9;
        internal const int LangPt = 10;
        internal const int LangEsMx = 11;
        internal const int LangNl = 12;
        internal const int LangRu = 13;
        internal const int LangAr = 14;
        internal const int LangUr = 15;
        internal const int LangHi = 16;
        internal const int LangBn = 17;
        internal const int Langs = 18;

        // The framework's language code of each language index (compared without regard to case).
        internal static readonly string[] LangCodes = { "en", "ja", "ko", "zh-Hant", "zh-Hans", "es", "de", "fr", "zh-HK", "it", "pt", "es-MX", "nl", "ru", "ar", "ur", "hi", "bn" };

        // ---- Font sets ----
        // The font sets (menuTextRoot is organised by set, see TextIndex; the builder makes them in this order). The first five are our own fonts; each of the last four is the font the Basis Framework
        // uses for that script (its TMP fallback font, see FreehandFrameworkFonts), in a material derived from the English one. The Latin set also draws es, de, fr, it, pt, es-MX and nl.
        internal const int Sets = FreehandMenuView.Sets;
        internal const int SetLatin = 0;
        internal const int SetJa = 1;
        internal const int SetKo = 2;
        internal const int SetZhTw = 3;
        internal const int SetZhCn = 4;
        internal const int SetCyrillic = 5;                 // ru
        internal const int SetArabic = 6;                   // ar, ur
        internal const int SetDevanagari = 7;               // hi
        internal const int SetBengali = 8;                  // bn
        internal const int OwnFontSets = 5;                 // sets below this one have their own fonts in the prefab

        // ---- Language tags a prop may send ----
        // The language tags a prop may send (BCP 47, compared without regard to case), see LangIndex. Any other tag ("" or "en" included) is Latin (English).
        internal const string TagJa = "ja";
        private const string TagJaJp = "ja-JP";
        private const string TagJp = "jp";
        internal const string TagKo = "ko";
        private const string TagKoKr = "ko-KR";
        internal const string TagZhTw = "zh-TW";
        internal const string TagZhHant = "zh-Hant";
        internal const string TagZhHk = "zh-HK";
        internal const string TagZhHantHk = "zh-Hant-HK";
        private const string TagZhMo = "zh-MO";
        private const string TagZh = "zh";
        internal const string TagZhCn = "zh-CN";
        internal const string TagZhHans = "zh-Hans";
        private const string TagZhSg = "zh-SG";
        internal const string TagEn = "en";
        internal const string TagEs = "es";
        internal const string TagDe = "de";
        internal const string TagFr = "fr";
        internal const string TagIt = "it";
        internal const string TagPt = "pt";
        internal const string TagEsMx = "es-MX";
        internal const string TagNl = "nl";
        internal const string TagRu = "ru";
        internal const string TagAr = "ar";
        internal const string TagUr = "ur";
        internal const string TagHi = "hi";
        internal const string TagBn = "bn";


        // ---- Translation keys ----
        // The keys travel in the packets of "Show menu to other users" (one byte): never renumber them. Key 10 held the text of the removed "Last:" test line; it stays unused.
        internal const int T_Back = 0;
        internal const int T_Props = 1;
        internal const int T_Options = 2;
        internal const int T_Language = 3;
        internal const int T_Sound = 7;
        internal const int T_On = 8;
        internal const int T_Off = 9;
        internal const int T_Avatar = 11;
        internal const int T_None = 12;
        internal const int T_TextSize = 13;
        internal const int T_Lock = 14;
        internal const int T_Snap = 15;
        internal const int T_SnapAt1 = 16;
        internal const int T_SnapAt3 = 17;
        internal const int T_SnapEvery10 = 18;
        internal const int T_SnapEvery1 = 19;
        internal const int T_SnapEvery5 = 20;
        internal const int T_Debug = 22;
        internal const int T_BookmarkPaths = 23;
        internal const int T_Delete = 24;
        internal const int T_Freehand = 25;   // "Home": the main menu, in the bookmarks bar and the breadcrumb
        // Menu items that open a sub-menu: the same text plus a ">" icon (Material Icons chevron_right) on the right. The page title uses the plain key.
        internal const int T_PropsSub = 26;
        internal const int T_OptionsSub = 27;
        private const int T_LanguageSub = 28;
        internal const int T_AvatarSub = 29;
        internal const int T_DebugSub = 30;
        internal const int T_BookmarkPathsSub = 31;
        internal const int T_EditMode = 32;
        internal const int T_Group = 33;
        internal const int T_Favourites = 34;
        internal const int T_FavouritesSub = 35;
        internal const int T_BmEditable = 37;
        internal const int T_BmShown = 38;
        internal const int T_BmHidden = 39;
        internal const int T_RootTitle = 40;
        internal const int T_FreehandMenu = 41;
        internal const int T_Center = 42;
        internal const int T_Appearance = 46;
        internal const int T_Background = 47;
        internal const int T_Reset = 48;
        internal const int T_AreYouSure = 49;
        internal const int T_AppearanceSub = 50;
        internal const int T_ShareMenu = 51;
        internal const int T_SeeOthers = 52;
        internal const int T_ShareYes = 53;
        internal const int T_ShareNoAv = 54;
        internal const int T_ShareNo = 55;
        internal const int T_ShareDesc = 56;
        internal const int T_Shadow = 57;
        internal const int T_Brightness = 58;
        internal const int T_TextColor = 59;
        internal const int T_ColorPicker = 60;
        internal const int T_ColorPickerSub = 61;
        internal const int T_CloseBtn = 62;
        internal const int T_RenamePrompt = 63;
        internal const int T_ResetValues = 64;
        internal const int T_StickSel = 65;
        internal const int T_FavEditDescVr = 66;           // Favourites > Edit mode: the description (VR: the thumbstick)
        internal const int T_FavEditDescDesk = 67;         // (desktop: right-click)
        internal const int T_FavOrder = 68;                // "Change order and groups": the old edit mode of the Favourites page
        internal const int T_FavOrderSub = 69;
        internal const int T_FavRemove = 70;               // "Remove favourites": each favourite with a Remove button
        internal const int T_FavRemoveSub = 71;
        internal const int T_Remove = 72;
        internal const int T_EditModeSub = 73;             // the "Edit mode" row of the Favourites page, which opens a page
        internal const int T_HoldClick = 74;               // Options: Alyx-style weapon switch (a sub-menu)
        internal const int T_TextSizeDesktop = 75;         // Text size (Non-VR) (T_TextSize is Text size (VR))
        internal const int T_AlyxDesc = 76;                // Alyx-style weapon switch: the description
        internal const int T_MenuBackground = 77;           // Background opacity (T_Background is Text background opacity)
        internal const int T_ContentLang = 78;                      // Options: User-content language (a sub-menu)
        internal const int T_ContentLangDesc = 79;                  // its description
        internal const int T_ContentCurrentDefault = 80;            // its choices, in the order of the FreehandContentLanguage values
        internal const int T_ContentCurrentEnglishDefault = 81;
        internal const int T_ContentEnglishDefault = 82;
        internal const int T_ContentDefault = 83;
        internal const int T_Tracking = 84;
        internal const int T_TrackingSub = 85;
        internal const int T_FaceTracking = 86;
        internal const int T_FaceTrackingSub = 87;
        internal const int T_EyeTracking = 88;
        internal const int T_EyeTrackingSub = 89;
        internal const int T_EyePosition = 90;
        internal const int T_EyePositionSub = 91;
        internal const int T_AutoFace = 92;
        internal const int T_IdleExpr = 93;
        internal const int T_AutoEye = 94;
        internal const int T_LookRangeOverride = 95;
        internal const int T_LookRange = 96;
        internal const int T_EyeHeight = 97;
        internal const int T_EyeForward = 98;
        internal const int T_EyeReset = 99;
        internal const int T_EyeGizmo = 100;
        internal const int T_OverrideLimits = 101;
        internal const int T_OverrideLimitsSub = 102;
        internal const int T_ResetEye = 103;
        internal const int T_LimitX = 104;
        internal const int T_LimitY = 105;
        internal const int T_GainX = 106;
        internal const int T_GainY = 107;
        internal const int T_Convergence = 108;
        internal const int T_OffsetX = 109;
        internal const int T_OffsetY = 110;
        internal const int T_ResetAsk = 111;
        internal const int TKeys = 112;
        // The icons of the keys that have one: Material Icons, in the voffset the menu's icons use. They are not part of the label (neither in the translation files nor in Label): only what the menu
        // draws has them (T), as only the menu's own fonts have these characters.
        private const string IconBack = "<voffset=-0.14em>\ue5c4</voffset> ";       // arrow_back
        internal const string IconOptions = "<voffset=-0.14em>\ue8b8</voffset> ";    // settings
        private const string IconLanguage = "<voffset=-0.14em>\ue894</voffset> ";   // language
        internal const string SubIcon = " <voffset=-0.14em>\ue5cc</voffset>";


        // The keys that are in the localization files (Localization/Languages/<code>.json, one entry per key: its name, below, and the text), by name. The "...Sub" keys are not in the files: each is the text of
        // its plain key followed by SubIcon (the arrow of an item that opens a page), made when the files are read.
        internal static readonly (int Key, string Name)[] Keys =
        {
            (T_Back, "freehand.nav.back"),
            (T_Props, "freehand.main.props"),
            (T_Options, "freehand.main.options"),
            (T_Language, "freehand.options.language"),
            (T_Sound, "freehand.options.menu_sound"),
            (T_On, "freehand.common.on"),
            (T_Off, "freehand.common.off"),
            (T_Avatar, "freehand.main.avatar"),
            (T_None, "freehand.common.none"),
            (T_TextSize, "freehand.options.text_size_vr"),
            (T_TextSizeDesktop, "freehand.options.text_size_non_vr"),
            (T_Lock, "freehand.options.bookmarks"),
            (T_RootTitle, "freehand.options.show_root_title"),
            (T_CloseBtn, "freehand.options.show_close_button"),
            (T_RenamePrompt, "freehand.avatar.rename_folder"),
            (T_FreehandMenu, "freehand.menu_title"),
            (T_Center, "freehand.options.keep_centered"),
            (T_Appearance, "freehand.options.appearance"),
            (T_Background, "freehand.options.background_transparency"),
            (T_MenuBackground, "freehand.options.background_opacity"),
            (T_Reset, "freehand.options.reset_to_defaults"),
            (T_ResetValues, "freehand.options.reset_values_to_defaults"),
            (T_StickSel, "freehand.options.thumbstick_select"),
            (T_AreYouSure, "freehand.common.are_you_sure"),
            (T_ShareMenu, "freehand.share.show_menu_to_others"),
            (T_SeeOthers, "freehand.share.see_others_menus"),
            (T_ShareYes, "freehand.share.yes"),
            (T_ShareNoAv, "freehand.share.yes_except_avatar"),
            (T_ShareNo, "freehand.share.no"),
            (T_ShareDesc, "freehand.share.description"),
            (T_Shadow, "freehand.options.text_shadow"),
            (T_Brightness, "freehand.options.text_brightness"),
            (T_TextColor, "freehand.options.text_color"),
            (T_BmEditable, "freehand.bookmarks.editable"),
            (T_BmShown, "freehand.bookmarks.shown"),
            (T_BmHidden, "freehand.bookmarks.hidden"),
            (T_Snap, "freehand.options.snap_sliders"),
            (T_SnapAt1, "freehand.snap.at_50"),
            (T_SnapAt3, "freehand.snap.at_25_50_75"),
            (T_SnapEvery10, "freehand.snap.every_10"),
            (T_SnapEvery1, "freehand.snap.every_1"),
            (T_Debug, "freehand.options.debug"),
            (T_BookmarkPaths, "freehand.options.bookmark_paths"),
            (T_Freehand, "freehand.home"),
            (T_Delete, "freehand.common.delete"),
            (T_SnapEvery5, "freehand.snap.every_5"),
            (T_EditMode, "freehand.favourites.edit_mode"),
            (T_Group, "freehand.avatar.group"),
            (T_Favourites, "freehand.favourites.title"),
            (T_FavEditDescVr, "freehand.favourites.edit_description_vr"),
            (T_FavEditDescDesk, "freehand.favourites.edit_description_desktop"),
            (T_FavOrder, "freehand.favourites.change_order"),
            (T_FavRemove, "freehand.favourites.remove_favourites"),
            (T_Remove, "freehand.common.remove"),
            (T_HoldClick, "freehand.options.hold_and_release_to_click"),
            (T_AlyxDesc, "freehand.options.alyx_weapon_switch.description"),
            (T_ColorPicker, "freehand.options.color_picker"),
            (T_ContentLang, "freehand.options.user_content_language"),
            (T_ContentLangDesc, "freehand.options.user_content_language.description"),
            (T_ContentCurrentDefault, "freehand.content_language.current_default"),
            (T_ContentCurrentEnglishDefault, "freehand.content_language.current_english_default"),
            (T_ContentEnglishDefault, "freehand.content_language.english_default"),
            (T_ContentDefault, "freehand.content_language.default"),
            (T_Tracking, "freehand.main.tracking"),
            (T_ResetAsk, "freehand.common.reset_value_ask"),
            (T_FaceTracking, "settings.myAvatar.face"),
            (T_EyeTracking, "settings.faceTracking.eyeTracking"),
            (T_EyePosition, "settings.myAvatar.eyePosition"),
            (T_AutoFace, "settings.myAvatar.autoDetectFaceTracking"),
            (T_IdleExpr, "settings.myAvatar.idleExpressions"),
            (T_AutoEye, "settings.myAvatar.autoDetectEyeTracking"),
            (T_LookRangeOverride, "settings.myAvatar.eyeLookRangeOverride"),
            (T_LookRange, "settings.myAvatar.eyeLookRange"),
            (T_EyeHeight, "settings.myAvatar.eyePosition.height"),
            (T_EyeForward, "settings.myAvatar.eyePosition.forward"),
            (T_EyeReset, "settings.myAvatar.eyePosition.reset"),
            (T_EyeGizmo, "settings.myAvatar.eyePosition.gizmo"),
            (T_OverrideLimits, "settings.faceTracking.overrideRotationLimits"),
            (T_ResetEye, "settings.faceTracking.resetEyeTracking"),
            (T_LimitX, "freehand.tracking.horizontal_limit"),
            (T_LimitY, "freehand.tracking.vertical_limit"),
            (T_GainX, "freehand.tracking.horizontal_gain"),
            (T_GainY, "freehand.tracking.vertical_gain"),
            (T_Convergence, "freehand.tracking.convergence"),
            (T_OffsetX, "freehand.tracking.horizontal_offset"),
            (T_OffsetY, "freehand.tracking.vertical_offset"),
        };

        internal FreehandTranslations()
        {
            _label = new string[TKeys];
            _tr = new string[TKeys];
            Reload();
            Lang = LangOfCode(BasisLocalization.CurrentLanguage);
        }

        // Reads the menu's texts from the framework, in its current language (a key it does not have in that language it gives in English, and in the name of the key when English does not have it either).
        // The "...Sub" keys are not in the files: each has the label of its plain key, and the menu draws it followed by SubIcon (the arrow of an item that opens a page).
        private void Reload()
        {
            _ready = BasisLocalization.TryGet(Keys[0].Name, out _);   // (before the framework has loaded its content nothing is found: the texts are read again when the language is announced)
            for (int k = 0; k < Keys.Length; k++)
            {
                string text;
                if (!BasisLocalization.TryGet(Keys[k].Name, out text))
                {
                    if (_ready) BasisDebug.LogWarningOnce("[Freehand] The text \"" + Keys[k].Name + "\" is not in the localization files.", BasisDebug.LogTag.Language);
                    text = Keys[k].Name;
                }
                _label[Keys[k].Key] = text;
            }
            int[] plain = { T_Appearance, T_Props, T_Options, T_Language, T_Avatar, T_Debug, T_BookmarkPaths, T_Favourites, T_ColorPicker, T_FavOrder, T_FavRemove, T_EditMode, T_Tracking, T_FaceTracking, T_EyeTracking, T_EyePosition, T_OverrideLimits };
            int[] sub = { T_AppearanceSub, T_PropsSub, T_OptionsSub, T_LanguageSub, T_AvatarSub, T_DebugSub, T_BookmarkPathsSub, T_FavouritesSub, T_ColorPickerSub, T_FavOrderSub, T_FavRemoveSub, T_EditModeSub, T_TrackingSub, T_FaceTrackingSub, T_EyeTrackingSub, T_EyePositionSub, T_OverrideLimitsSub };
            for (int q = 0; q < plain.Length; q++) _label[sub[q]] = _label[plain[q]];
            _label[10] = _label[43] = _label[44] = _label[45] = "";   // the unused keys: empty texts rather than null, should an older client ever send them
            // What the menu draws: the labels, then the icons.
            Array.Copy(_label, _tr, TKeys);
            _tr[T_Back] = IconBack + _tr[T_Back];
            _tr[T_Options] = IconOptions + _tr[T_Options];
            _tr[T_Language] = IconLanguage + _tr[T_Language];
            for (int q = 0; q < plain.Length; q++) _tr[sub[q]] = _tr[plain[q]] + SubIcon;
        }

        // Follows the framework's language: reads its texts again and sets Lang. Returns true when the language (or its texts) changed since the last call.
        internal bool Sync()
        {
            bool wasReady = _ready;
            int lang = LangOfCode(BasisLocalization.CurrentLanguage);
            Reload();
            bool changed = lang != Lang || wasReady != _ready;
            Lang = lang;
            return changed;
        }

        // The language index of a framework language code; a code the menu has no index for (a language another package added) is drawn in English's font, so LangEn.
        internal static int LangOfCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return LangEn;
            for (int i = 0; i < Langs; i++) if (i != LangZhHk && string.Equals(LangCodes[i], code, StringComparison.OrdinalIgnoreCase)) return i;
            return LangEn;
        }

        // The language the framework has now (its code), and the name of a language code in that language (the framework's list, see Available).
        internal static string CurrentCode => BasisLocalization.CurrentLanguage;

        internal static string NativeNameOfCode(string code)
        {
            var list = BasisLocalization.Available;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i].Code, code, StringComparison.OrdinalIgnoreCase)) return list[i].NativeName;
            return code;
        }

        // The languages of the Language page: the framework's list (English first), by place.
        internal static int LanguageCount => BasisLocalization.Available.Count;
        private static string CodeAt(int place) { return BasisLocalization.Available[place].Code; }
        internal static string NameAt(int place) { return BasisLocalization.Available[place].NativeName; }
        internal static int LangAt(int place) { return LangOfCode(CodeAt(place)); }   // the language index (so the font) of a place of the list

        // The place of the current framework language in the list.
        internal static int CurrentPlace()
        {
            var list = BasisLocalization.Available;
            string cur = BasisLocalization.CurrentLanguage;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i].Code, cur, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        // Chooses a language of the list: the framework switches to it (and remembers the choice), then calls OnLanguageChanged, where the menu follows (see FreehandMenuCore).
        internal static void SelectLanguage(int place)
        {
            string code = CodeAt(place);
            global::Basis.BasisUI.BasisSettingsDefaults.Language.SetValue(code);
            BasisLocalization.LoadLanguage(code);
        }

        // The font set of a language (see Set*): the same Han characters are drawn differently in ja, zh-TW, zh-CN and ko, so each has its own font; the scripts the English font has no glyphs for
        // (Cyrillic, Arabic, Devanagari, Bengali) use the framework's font of that script; every other language is drawn with the English font.
        internal static int LangSet(int lang)
        {
            if (lang == LangJa) return SetJa;
            if (lang == LangKo) return SetKo;
            if (lang == LangZhTw || lang == LangZhHk) return SetZhTw;   // (one set: its font is Taiwan's or Hong Kong's)
            if (lang == LangZhCn) return SetZhCn;
            if (lang == LangRu) return SetCyrillic;
            if (lang == LangAr || lang == LangUr) return SetArabic;
            if (lang == LangHi) return SetDevanagari;
            if (lang == LangBn) return SetBengali;
            return SetLatin;
        }

        // The language index (Lang*) of a language tag a prop sent. An unknown or empty tag is Latin (English).
        internal static int LangIndex(string s)
        {
            if (s == null || s.Length == 0) return LangEn;
            if (SameTag(s, TagJa) || SameTag(s, TagJaJp) || SameTag(s, TagJp)) return LangJa;
            if (SameTag(s, TagKo) || SameTag(s, TagKoKr)) return LangKo;
            if (SameTag(s, TagZhTw) || SameTag(s, TagZhHant)) return LangZhTw;
            if (SameTag(s, TagZhHk) || SameTag(s, TagZhHantHk) || SameTag(s, TagZhMo)) return LangZhHk;
            if (SameTag(s, TagZh) || SameTag(s, TagZhCn) || SameTag(s, TagZhHans) || SameTag(s, TagZhSg)) return LangZhCn;
            if (SameTag(s, TagEsMx)) return LangEsMx;
            if (SameTag(s, TagEs)) return LangEs;
            if (SameTag(s, TagDe)) return LangDe;
            if (SameTag(s, TagFr)) return LangFr;
            if (SameTag(s, TagIt)) return LangIt;
            if (SameTag(s, TagPt)) return LangPt;
            if (SameTag(s, TagNl)) return LangNl;
            if (SameTag(s, TagRu)) return LangRu;
            if (SameTag(s, TagAr)) return LangAr;
            if (SameTag(s, TagUr)) return LangUr;
            if (SameTag(s, TagHi)) return LangHi;
            if (SameTag(s, TagBn)) return LangBn;
            return LangEn;
        }

        // Language tags are case-insensitive (ASCII letters only, done by hand: no culture-dependent string API).
        private static bool SameTag(string s, string tag)
        {
            if (s.Length != tag.Length) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char a = s[i];
                char b = tag[i];
                if (a >= 'A' && a <= 'Z') a = (char)(a + 32);
                if (b >= 'A' && b <= 'Z') b = (char)(b + 32);
                if (a != b) return false;
            }
            return true;
        }

        // A text of the localization files by its name, in the framework's current language: for what Basis' own interface shows (the Settings tab, the keyboard), which has no T_ key.
        internal static string Text(string name)
        {
            string text;
            return BasisLocalization.TryGet(name, out text) ? text : name;
        }

        // The label of a key in the display language, without icons: for text that something else than the menu draws.
        internal string Label(int key)
        {
            return _label[key];
        }

        // The text of a key as the menu draws it: the label, with its icons.
        internal string T(int key)
        {
            return _tr[key];
        }

        // The name of a language in that language (the name the framework's list gives it).
        private static string NativeName(int lang)
        {
            return NativeNameOfCode(LangCodes[lang]);
        }
    }
}
