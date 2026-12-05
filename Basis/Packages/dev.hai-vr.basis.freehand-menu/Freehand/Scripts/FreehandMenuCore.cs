using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandSlots;

namespace HVR.Freehand.Internal
{
    // The "Freehand menu": a radial hand menu for Basis (package dev.hai-vr.basis.freehand-menu). It started as the radial menu of prop-ai-grabik, with none of the grab functions.
    // FreehandMenu (the MonoBehaviour on the prefab) holds the prefab references; this class wires the areas together (Awake makes them, Start sets them up, Tick and the render event run them); each area is a class of its own, in a folder by subject (UI/ with Input, Layout, Pages, View, Widgets; Avatar, Bookmarks, Props, Net, Data, State, Basis; see README.md):
    // FreehandMenuView (the Unity objects it is drawn with), FreehandHandState (per hand), FreehandMenuRegistry (what the props registered), FreehandMenuSettings (the options).
    //
    // UX (same as the GrabIK menu):
    //  - The menu of a hand opens and closes with that hand's THUMBSTICK CLICK (VR) or the R key (desktop, right hand).
    //  - It opens where the estimated index fingertip is (without a controller: the avatar's palm; desktop: in front of the camera) with the items laid out around that point on the inside of a virtual sphere. The item the fingertip
    //    (desktop: the pointer, or the mouse cursor while TAB is held) points at, seen from the eyes, is hovered: it changes colour and grows. It opens centred (as with Keep menus centred),
    //    also when it reopens on a sub-menu.
    //  - Hold the thumbstick down and release it over an item: the item is activated, flashes and the menu closes a moment later (page openers and < Back keep it open). Only on the circular layouts
    //    ("radial", "updown" (the main menu), "cardinal" and "sides"), and never on < Back.
    //  - Desktop: while the menu is open the camera rotation is frozen (FreehandLocks, LookRotation; walking stays possible). The mouse then moves a pointer (the cursor of the VR hand)
    //    that does the aiming (TAB still switches to the real cursor).
    //  - The items are activated with the TRIGGER (VR) or the LEFT MOUSE BUTTON (desktop). The thumbstick (R) press only opens and closes.
    // The main menu is a "Non-balanced Up-to-Down Radial" (layout "updown"): its Up list is Avatar, Options, Props (Props keeps its room while it is not shown), its Down list is three empty items that cannot be clicked, its Left list is "Favourites" (the ON / OFF setting favourites of Basis, Auxiliary/FreehandFavouritesRows.cs; they can be reordered and grouped like the Avatar items).
    //
    // THE API: other code talks to the menu through BasisFreehandMenuShim (namespace HVR.Freehand; the documentation is SHIM.md). The shim hands the menu typed specs (FreehandMenuSpec,
    //  FreehandItemSpec) through IFreehandMenuHost, which FreehandPropHost implements (Props/FreehandPropHost.cs); everything is local to the client. FreehandPropHost passes them to the
    //  private API that builds every menu (Menus/FreehandMenuApi.cs, _menus), which also builds the menu's own Options pages from the same specs (Menus/FreehandOwnMenus.cs, _own). The menu is an "updown" menu whose "Props" item lists the
    //  registered roots (oldest first); a root opens its items. Activating an item is reported to the shim, which gives the owner a FreehandHand (LeftHand, RightHand or NonHand).
    //  Roots, items, layouts, item flags, icons, colours, limits (16 items, 256 characters per text, 8 roots, 32 nested sub-menus, 5 levels) and the world anchor are described in SHIM.md.
    //  Roots whose owner object was destroyed are dropped by the menu twice a second (FreehandPropHost.ExpireProps).
    // ICONS: in a title, label or value text, every run of Material Icons characters (U+E000 to U+F8FF, e.g. radio_button_checked U+E837, radio_button_unchecked U+E836, check_box U+E834,
    //  check_box_outline_blank U+E835) is wrapped by the menu in the voffset its own icons use (so it sits on the line); an icon counts as one of the 256 characters. Send plain text, e.g. "\ue837 Regular".
    // TRANSLATIONS: a title or label is a localization key; the prop (BasisFreehandMenuShim.AddLocalization) gives the text of each key in each language (Localization/FreehandPropText.cs). The menu shows the text
    //  in the player's language (Options > Language) and the key itself when the prop has no text for it; changing the language picks again at once.
    //  Other players who see the menu ("Show menu to other users") get what the sender picked, with its font.
    // The API is local to the client of the player who uses it. Only "Options > Show menu to other users" sends something over the network (Networking/FreehandMirroring.cs).
    //
    // THE MENU: the main menu is an "updown" menu (see layout above): a row of Avatar, (cog) Options, Props at the top. A sub-menu opens with its < Back button where its opener
    // was and its items relative to that. Options: Bookmarks (Editable, Shown, Hidden), Appearance (Text size, Text colour, Text brightness, Text shadow, Text background opacity, Background opacity, Keep menus centred, Menu item order, Show root menu title, Show close button), Snap sliders, Allow thumbstick select, Hold and release to click, Show menu to other users (Yes / Yes, except Avatar menu / No), Show other users' menus, Menu sound,
    // Debug, Language (9 languages, each in its own font). Opening the menu again shows the last sub-menu that was open. The settings are saved on this client (FreehandSave: persistentDataPath/HVR.Freehand).
    internal sealed class FreehandMenuCore
    {
        // The MonoBehaviour on the prefab (FreehandMenu: the shell). It owns what Unity serializes (the references below) and calls into this class; this class holds everything else.
        private readonly FreehandMenu _shell;
        internal FreehandMenuCore(FreehandMenu shell) { _shell = shell; }
        private FreehandMenu Shell { get { return _shell; } }
        internal Transform transform { get { return _shell.transform; } }
        internal GameObject gameObject { get { return _shell.gameObject; } }

        // ---- References assigned by the builder (stored on the shell, read here) ----
        internal Transform menuTextRoot { get { return _shell.menuTextRoot; } }           // 2304 TextMeshPro children, see TextIndex: ((set * 2 + hand) * 3 + kind) * 64 + slot; 2304 = the desktop pointer
        internal Transform menuLinesRoot { get { return _shell.menuLinesRoot; } }          // 20 two-bone capsules (see Cap*); each has the children bone A, bone B
        internal AudioSource menuClickSource { get { return _shell.menuClickSource; } }
        internal AudioClip menuClickClip { get { return _shell.menuClickClip; } }
        internal Transform menuGhostRoot { get { return _shell.menuGhostRoot; } }          // 512 TextMeshPro children: the read-only copies of other players menus, (ghost * 64 + slot) * 2 + (0 label, 1 value); then one template per font set
        internal Transform menuBackRoot { get { return _shell.menuBackRoot; } }           // 6 owners (hand 0, hand 1, ghost 0-3) x 64 slots
        internal Transform menuIconRoot { get { return _shell.menuIconRoot; } }           // 2 * IconQuads squares (hand * IconQuads + n): a quad with FreehandMenuIcon.shader, each gets its own material at run time
        internal Transform menuHueRoot { get { return _shell.menuHueRoot; } }            // 2 objects: the colour picker of each hand (FreehandMenuHue.shader)
        internal Transform menuDotsRoot { get { return _shell.menuDotsRoot; } }           // 2 children: the dot of each hand, a quad with FreehandMenuDot.shader (also the desktop pointer)
        internal Transform menuPlateRoot { get { return _shell.menuPlateRoot; } }          // 24 TextMeshPro children: 0-1 the plates of the hands, 2-5 the plates of the ghosts, 6-14 the knock materials of the font sets, 15-23 the same depth-tested
        internal Transform menuDiscRoot { get { return _shell.menuDiscRoot; } }           // 6 children: the disc of a slider (0-1 per local hand, 2-5 per ghost), a flat white disc with a soft shadow in the XY plane
        internal Shader menuGlowShader { get { return _shell.menuGlowShader; } }           // the faint background

        // ---- The line capsules (children of menuLinesRoot); "+ hand" = per local hand, "+ g" = per ghost ----
        private const int CapLine = 0;                     // (not drawn: the prefab keeps the capsules of the former line from the menu to the hand)
        private const int CapLineShadow = 2;               // its soft shadow
        internal const int CapSlider = 4;                   // the white line of a slider page
        internal const int CapSliderShadow = 6;
        internal const int CapGhostSlider = 8;              // 8-11: the slider line of the other players' menus
        internal const int CapGhostSliderShadow = 12;       // 12-15
        internal const int CapAnchor = 16;                  // the line to a prop's anchor
        internal const int CapAnchorShadow = 18;

        // ---- Hover area and where a menu opens ----
        internal const float MenuHalfWidth = 0.12f;         // hover area of an item (metres at menu scale 1)
        internal const float MenuHalfHeight = 0.06f;
        internal const float DesktopMenuDistance = 0.6f;    // desktop: the menu opens this far in front of the camera

        // ---- Texts and lines ----
        internal const string RadioOn = "<voffset=-0.14em>\ue837</voffset> ";    // radio_button_checked: the current choice of a page where exactly one choice is active
        internal const string RadioOff = "<voffset=-0.14em>\ue836</voffset> ";   // radio_button_unchecked: the other choices
        internal static string Radio(bool on) { return on ? RadioOn : RadioOff; }
        internal string[] _label;                    // hand * Slots + slot: what the slot shows this frame (Label, computed once per frame by DrawMenu)
        internal FreehandHandState[] _hands;         // the state of the menu of each hand (0 left, 1 right)
        internal FreehandHandInput[] _input;         // the input of each hand (buttons, thumbstick picking, slider drag)
        internal readonly FreehandStringCache _strings = new FreehandStringCache(); // the texts of the items without new strings every frame (joins, numbers)
        internal FreehandTranslations _translations; // the display language and the translations of the menu's own texts
        internal FreehandMenuView _view;             // the Unity objects the menu is drawn with (texts, lines, dots, rectangles, plates)

        // ---- Areas (each one a class of its own) ----
        internal FreehandSliderWidget _slider;   // the slider page
        internal FreehandColorPickerWidget _colorPicker;
        internal FreehandBigIcons _bigIcons;
        internal FreehandDots _dots;
        internal FreehandPlates _plates;
        internal FreehandBreadcrumb _crumbs;
        internal FreehandLayoutEngine _layout;
        internal FreehandNavigation _nav;
        internal FreehandCentering _centering;
        internal FreehandBookmarkBar _bookmarkBar;
        internal FreehandAim _aim;
        internal FreehandStickInput _stick;
        internal FreehandControls _controls;
        internal FreehandMainMenuHold _mainMenuHold;
        internal FreehandSettingsFile _settingsFile;
        internal FreehandSettings _settings;
        internal FreehandFavouritesRows _favs;
        internal FreehandAvatarOrganisation _org;
        internal FreehandAvatarRows _avatarRows;
        internal FreehandGroupNaming _naming;
        internal FreehandMenuApi _menus;         // the private API every menu is built with: the props' and our own
        internal FreehandOwnMenus _own;          // our own menus built with it (Options and its pages)
        internal FreehandMenuRegistry _registry; // what every menu built with it holds (Menus/FreehandMenuRegistry.cs)
        internal FreehandPropHost _propHost;
        internal FreehandPropHost Host { get { return _propHost; } }   // (the tests reach the API of the props through it)
        internal FreehandPropText _propText;
        internal FreehandPropEvents _propEvents;
        internal FreehandMirroring _mirror;
        internal FreehandGhostView _ghostView;
        internal FreehandMenuDrawer _drawer;
        internal FreehandPageRouter _router;

        internal void Awake()
        {
            _slider = new FreehandSliderWidget(this);
            _colorPicker = new FreehandColorPickerWidget(this);
            _bigIcons = new FreehandBigIcons(this);
            _dots = new FreehandDots(this);
            _plates = new FreehandPlates(this);
            _crumbs = new FreehandBreadcrumb(this);
            _layout = new FreehandLayoutEngine(this);
            _nav = new FreehandNavigation(this);
            _centering = new FreehandCentering(this);
            _bookmarkBar = new FreehandBookmarkBar(this);
            _aim = new FreehandAim(this);
            _stick = new FreehandStickInput(this);
            _controls = new FreehandControls(this);
            _mainMenuHold = new FreehandMainMenuHold(this);
            _settingsFile = new FreehandSettingsFile(this);
            _settings = new FreehandSettings(this);
            _favs = new FreehandFavouritesRows(this);
            _org = new FreehandAvatarOrganisation(this);
            _avatarRows = new FreehandAvatarRows(this);
            _naming = new FreehandGroupNaming(this);
            _menus = new FreehandMenuApi(this);
            _own = new FreehandOwnMenus(this);
            _propHost = new FreehandPropHost(this);
            _propText = new FreehandPropText(this);
            _propEvents = new FreehandPropEvents(this);
            _mirror = new FreehandMirroring(this);
            _ghostView = new FreehandGhostView(this);
            _drawer = new FreehandMenuDrawer(this);
            _router = new FreehandPageRouter(this);
        }

        internal bool _started;   // Start has finished: Tick and OnBeforeRender (events of Basis) may arrive before it

        internal void Start()
        {
            _hands = new[] { new FreehandHandState(), new FreehandHandState() };
            _input = new[] { new FreehandHandInput(), new FreehandHandInput() };
            _controls.InitInput();
            _avatarRows.InitAvatar();
            _router.InitPages();
            _view = new FreehandMenuView(menuTextRoot, menuLinesRoot, menuDotsRoot, menuBackRoot, menuPlateRoot, menuGlowShader, _settings.BrightFactor, label => _layout.TextWidth(label) / SubScale);
            _mirror.InitNetwork();
            _label = new string[2 * Slots];
            _bookmarkBar.InitBar();
            _slider.InitUISlider();
            _bigIcons.InitBigIcons();
            _favs.InitFavourites();
            _aim.InitAim();
            _propHost.InitRegistry();
            _nav.InitNavigation();
            _layout.InitLayout();
            for (int hand = 0; hand < 2; hand++)
            {
                _hands[hand].Flash = -1;
                _hands[hand].Hover = -1;
            }
            _translations = new FreehandTranslations();   // (the texts come from the framework's localization)
            _own.Build();                                  // our own menus, through the same API as the props' (needs the registry and the translations)
            _view.EnsureFrameworkFonts();
            _view.FontSetArrived = OnFontSetArrived;
            _view.UseHongKongForms(HongKongStyle);                                 // (nothing is loaded or drawn yet)
            _view.NeedFontSet(FreehandTranslations.LangSet(_translations.Lang));   // (ahead of the first opening)
            _settingsFile.InitSaveFile();
            global::Basis.BasisUI.BasisLocalization.OnLanguageChanged -= OnFrameworkLanguageChanged;
            global::Basis.BasisUI.BasisLocalization.OnLanguageChanged += OnFrameworkLanguageChanged;

            _propHost.AttachToShim();
            _started = true;
        }

        // Tick runs once per frame from Basis' event driver (OnUpdate, after the input was read; no MonoBehaviour Update). OnBeforeRender runs after the local avatar
        // was animated and before the camera renders (the event of Basis' local camera driver).
        internal void OnEnable()
        {
            FreehandTick.Add(_controls.Tick);
            FreehandRender.Add(_drawer.OnBeforeRender);
            FreehandThumbsticks.AddBeforeMovement(_stick.QuietSticks);
        }

        internal void OnDisable()
        {
            FreehandTick.Remove(_controls.Tick);
            FreehandRender.Remove(_drawer.OnBeforeRender);
            FreehandThumbsticks.RemoveBeforeMovement(_stick.QuietSticks);
            ReleasePlayer();
        }

        // The framework's language changed (the Language page, the framework's own settings, or its content finished loading): the menu reads its texts again, picks the props' texts again and lays out the open pages.
        private void OnFrameworkLanguageChanged()
        {
            if (_translations == null || !_translations.Sync()) return;
            _menus.OnLanguageChanged();
            _view?.EnsureFrameworkFonts();
            FollowGlyphStyle();   // (what the framework resolves "Auto" to follows its language)
            _view?.NeedFontSet(FreehandTranslations.LangSet(_translations.Lang));
            _settingsFile.SettingsChanged();
            for (int hand = 0; hand < 2; hand++) if (_hands[hand].Open == 1) _layout.Layout(hand);
        }

        // Whether the Basis Framework's CJK glyph style (its setting, or what it resolves "Auto" to) is Hong Kong.
        private static bool HongKongStyle => global::Basis.BasisUI.BasisTMPFontFallbacks.PreferredStyle == global::Basis.BasisUI.BasisTMPFontFallbacks.StyleHongKongChinese;

        // With the Hong Kong glyph style the menu draws Traditional Chinese with the Hong Kong font. Called every frame (FreehandControls.Tick): does nothing until
        // the style changes to or from Hong Kong.
        internal void FollowGlyphStyle()
        {
            if (_view == null || !_view.UseHongKongForms(HongKongStyle)) return;
            _view.RedrawEnglishTexts();
            _ghostView.RedrawEnglishTexts();
            for (int hand = 0; hand < 2; hand++) if (_hands[hand].Open == 1) _layout.Layout(hand);
        }

        // A font set loaded from Addressables arrived (FreehandFontSets): the other players' texts take it too, and the open menus are laid out again.
        private void OnFontSetArrived(int set)
        {
            _ghostView.UseFontSet(set);
            for (int hand = 0; hand < 2; hand++) if (_hands[hand].Open == 1) _layout.Layout(hand);
        }

        internal void OnDestroy()
        {
            global::Basis.BasisUI.BasisLocalization.OnLanguageChanged -= OnFrameworkLanguageChanged;
            _mainMenuHold?.Dispose();
            _propHost.DetachFromShim();
            _mirror.StopNetwork();
            _view?.ReleaseShadow(menuTextRoot, menuGhostRoot, menuPlateRoot);
            _view?.ReleaseFonts(menuTextRoot, menuGhostRoot, menuPlateRoot);
            _view?.ReleaseGlow();
            ReleasePlayer();
        }

        // The menu never keeps the player's controls: look rotation, the thumbsticks and the hands' raycast / pickup are given back.
        internal void ReleasePlayer()
        {
            FreehandLocks.ReleaseAll();
            FreehandHandBlocks.ReleaseAll();
            _stick?.ClearQuiet(0);
            _stick?.ClearQuiet(1);
        }
    }
}
