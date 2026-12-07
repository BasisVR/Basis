// The menu's own menus that are built through the private API (Menus/FreehandMenuApi.cs), the same way a prop's menus are: Options, Appearance, the pages of choices under them,
// Debug and Language. Each is a FreehandMenuSpec with FreehandItemSpec items, registered once with RegisterOwn when the menu starts; what props cannot ask for rides on
// FreehandOwnMenu / FreehandOwnItem (Menus/FreehandOwnMenu.cs). What the settings mean and what a click on them does stays in UI/Pages/FreehandSettings.cs.
// The sliders of Appearance and the colour pages are menus of ours too: their widget is bound with FreehandOwnMenu.Slider / .Color.
// The main menu (the root of the page stack, KindMain), Favourites > Edit mode and Remove favourites, and Debug > Bookmark paths are menus of ours too.
// Pages that are still made by hand (FreehandPage subclasses): Props, Avatar and its groups, folders and choices, Favourites, Change order, the sliders of avatars, favourites and props.
// The menu holds it as _own.

using System;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandDebugRows;
using static HVR.Freehand.Internal.FreehandMainItems;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSettings;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed partial class FreehandOwnMenus
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandOwnMenus(FreehandMenuCore menu)
        {
            _menu = menu;
        }

        // ---- the menus ----
        internal readonly FreehandOwnMenu Options = new FreehandOwnMenu { Key = KeyOptions, TitleText = T_Options };
        internal readonly FreehandOwnMenu Appearance = new FreehandOwnMenu { Key = KeyAppearance, TitleText = T_Appearance };
        internal readonly FreehandOwnMenu TextSize = new FreehandOwnMenu { Key = KeyTextSize, TitleText = T_TextSize };
        internal readonly FreehandOwnMenu TextSizeDesktop = new FreehandOwnMenu { Key = KeyTextSizeDesktop, TitleText = T_TextSizeDesktop };
        internal readonly FreehandOwnMenu Snap = new FreehandOwnMenu { Key = KeySnap, TitleText = T_Snap };
        internal readonly FreehandOwnMenu Bookmarks = new FreehandOwnMenu { Key = KeyBookmarks, TitleText = T_Lock };
        internal readonly FreehandOwnMenu Share = new FreehandOwnMenu { Key = KeyShare, TitleText = T_ShareMenu };
        internal readonly FreehandOwnMenu Alyx = new FreehandOwnMenu { Key = KeyAlyx, TitleText = T_HoldClick };
        internal readonly FreehandOwnMenu ContentLanguage = new FreehandOwnMenu { Key = KeyContentLanguage, TitleText = T_ContentLang };
        internal readonly FreehandOwnMenu Debug = new FreehandOwnMenu { Key = KeyDebug, TitleText = T_Debug };
        internal readonly FreehandOwnMenu Language = new FreehandOwnMenu { Key = KeyLanguage, TitleText = T_Language };
        internal readonly FreehandOwnMenu Background = new FreehandOwnMenu { Key = KeyBackground, TitleText = T_Background };
        internal readonly FreehandOwnMenu MenuBackground = new FreehandOwnMenu { Key = KeyMenuBackground, TitleText = T_MenuBackground };
        internal readonly FreehandOwnMenu Shadow = new FreehandOwnMenu { Key = KeyShadow, TitleText = T_Shadow };
        internal readonly FreehandOwnMenu Bright = new FreehandOwnMenu { Key = KeyBright, TitleText = T_Brightness };
        internal readonly FreehandOwnMenu TextColor = new FreehandOwnMenu { Key = KeyTextColor, TitleText = T_TextColor };
        private readonly FreehandOwnMenu ColorTest = new FreehandOwnMenu { Key = KeyColorTest, TitleText = T_ColorPicker };
        internal readonly FreehandOwnMenu Main = new FreehandOwnMenu { Key = KeyMain, TitleText = T_Freehand };
        internal readonly FreehandOwnMenu FavEdit = new FreehandOwnMenu { Key = KeyFavEdit, TitleText = T_EditMode, ParentKind = KindFavourites };
        internal readonly FreehandOwnMenu FavRemove = new FreehandOwnMenu { Key = KeyFavRemove, TitleText = T_FavRemove, Repeats = true };
        private readonly FreehandOwnMenu BookmarkPaths = new FreehandOwnMenu { Key = KeyBookmarkPaths, TitleText = T_BookmarkPaths, Repeats = true };

        private FreehandOwnMenu[] _all;

        private FreehandSettings S => _menu._settings;
        private FreehandMenuSettings O => _menu._settings._options;
        private string T(int key) { return _menu._translations.T(key); }

        // Called from Start, once the translations are there: every menu is registered through the API.
        internal void Build()
        {
            _all = new[] { Options, Appearance, TextSize, TextSizeDesktop, Snap, Bookmarks, Share, Alyx, ContentLanguage, Debug, Language, Background, MenuBackground, Shadow, Bright, TextColor, ColorTest, Main, FavEdit, FavRemove, BookmarkPaths };
            Appearance.Parent = Options;
            TextSize.Parent = Appearance;
            TextSizeDesktop.Parent = Appearance;
            Snap.Parent = Options;
            Bookmarks.Parent = Options;
            Share.Parent = Options;
            Alyx.Parent = Options;
            ContentLanguage.Parent = Options;
            Debug.Parent = Options;
            Language.Parent = Debug;
            Background.Parent = Appearance;
            MenuBackground.Parent = Appearance;
            Shadow.Parent = Appearance;
            Bright.Parent = Appearance;
            TextColor.Parent = Appearance;
            ColorTest.Parent = Debug;
            FavRemove.Parent = FavEdit;
            BookmarkPaths.Parent = Debug;

            Register(Options, FreehandLayout.Settings, SettingRows(OptionList, true));
            Register(Appearance, FreehandLayout.Settings, SettingRows(AppearanceList, false));
            Register(TextSize, FreehandLayout.Horizontal, TextSizeItems(false));   // its four choices on one line
            Register(TextSizeDesktop, FreehandLayout.Horizontal, TextSizeItems(true));
            Register(Snap, FreehandLayout.Vertical, SnapItems());   // (a column under < Back)
            Register(Bookmarks, FreehandLayout.Vertical, Choices(3, (h, i) => i == O.LockBookmarks, i => S.BookmarksKey(i), (h, i) => S.ActivateBookmarks(i)));
            Register(Share, FreehandLayout.Vertical, Described(T_ShareDesc, Choices(3, (h, i) => i == O.Share, i => S.ShareKey(i), (h, i) => S.ActivateShare(i + 1))));
            Register(Alyx, FreehandLayout.Vertical, Described(T_AlyxDesc, Choices(2, (h, i) => i == O.HoldClick, i => i == 0 ? T_Off : T_On, (h, i) => S.ActivateAlyx(i + 1))));
            Register(ContentLanguage, FreehandLayout.Vertical, Described(T_ContentLangDesc, Choices(FreehandContentLanguage.Count, (h, i) => i == O.ContentLanguage, i => S.ContentLanguageKey(i), (h, i) => S.ActivateContentLanguage(i + 1))));
            Register(Debug, FreehandLayout.Settings, DebugItems());
            Language.Count = LanguageRows;
            Register(Language, FreehandLayout.Vertical, LanguageItems(), FreehandPositionHint.Up);   // (goes up from < Back, its title on top)
            RegisterSlider(Background, OptBackground);
            RegisterSlider(MenuBackground, OptMenuBackground);
            RegisterSlider(Shadow, OptShadow);
            RegisterSlider(Bright, OptBright);
            TextColor.Color = new FreehandOwnColor
            {
                Mode = 0,
                L = () => -1,   // the lightness the menu uses for its own colours
                C = () => O.TextChroma,
                H = () => O.TextHue,
                Set = (l, c, hue) =>
                {
                    O.TextChroma = c;
                    O.TextHue = hue;
                    S.ApplyTextColor();
                },
                Commit = () => _menu._settingsFile.SettingsChanged(),
            };
            Register(TextColor, FreehandLayout.Vertical, ColorItems(TextColor, true));
            ColorTest.Color = new FreehandOwnColor
            {
                Mode = 1,
                L = () => _menu._colorPicker._debugL,   // (not saved, used by nothing: it is there to try the picker)
                C = () => _menu._colorPicker._debugC,
                H = () => _menu._colorPicker._debugH,
                Set = (l, c, hue) =>
                {
                    _menu._colorPicker._debugL = l;
                    _menu._colorPicker._debugC = c;
                    _menu._colorPicker._debugH = hue;
                },
            };
            Register(ColorTest, FreehandLayout.Vertical, ColorItems(ColorTest, false));
            BuildTracking();
            Register(Main, FreehandLayout.CenterAndSides, MainItems());
            Register(FavEdit, FreehandLayout.Vertical, FavEditItems());
            FavRemove.Count = h => _menu._favs.FavRemoveCount();
            Register(FavRemove, FreehandLayout.Settings, new[] { FavRemoveItem() });   // (each setting favourite, with its Remove button)
            BookmarkPaths.Count = h => _menu._bookmarkBar.BookmarkPathsCount();
            Register(BookmarkPaths, FreehandLayout.Settings, new[] { BookmarkPathsItem() });   // (the path, and its Delete button)
        }

        private void Register(FreehandOwnMenu own, FreehandLayout layout, FreehandItemSpec[] items, FreehandPositionHint hint = FreehandPositionHint.Default)
        {
            FreehandMenuSpec spec = new FreehandMenuSpec { Layout = layout, PositionHint = hint, Items = items, Own = own };
            if (_menu._menus.RegisterOwn(spec) < 0) BasisDebug.LogError("[Freehand] No room in the registry for the menu " + own.Key, BasisDebug.LogTag.Props);
        }

        private static FreehandItemSpec Item(string id, FreehandOwnItem own, int extraFlags = 0)
        {
            return new FreehandItemSpec { Id = id, LabelKey = "", Value = "", ValueKey = "", LabelRaw = "", Own = own, ExtraFlags = extraFlags };
        }

        // A slider page of ours (an Appearance option, 0-100): its one item is the percentage, which is only a label; the line and its disc are the slider widget's.
        private void RegisterSlider(FreehandOwnMenu own, int opt)
        {
            own.Slider = new FreehandOwnSlider { Get = () => S.OptSliderGet(opt), Set = v => S.OptSliderSet(opt, v) };
            FreehandItemSpec value = Item("value", new FreehandOwnItem
            {
                Label = (h, i) => _menu._strings.Percent(_menu._slider.SliderPercent(h)),
                TextKey = (h, i) => -1,
            }, FlagNoClick);
            Register(own, FreehandLayout.Horizontal, new[] { value });
        }

        // The four items of a colour page: the hue ring, a text, the chroma line, a text (Reset to defaults when it resets; the sRGB colour in the "lch" form).
        private FreehandItemSpec[] ColorItems(FreehandOwnMenu own, bool reset)
        {
            FreehandItemSpec[] items = new FreehandItemSpec[4];
            for (int r = 0; r < 4; r++)
            {
                FreehandOwnItem item = new FreehandOwnItem
                {
                    Label = (h, i) => _menu._colorPicker.ColorLabel(own.Color, i),
                    TextKey = (h, i) => -1,
                };
                if (reset && r == 3)
                {
                    item = new FreehandOwnItem
                    {
                        Text = T_Reset,
                        Activate = (h, i) => S.ActivateTextColor(i),
                    };
                }
                items[r] = Item("color-" + r, item, reset && r == 3 ? 0 : FlagNoClick);   // only Reset to defaults is clicked; the ring, the square and the line are dragged
            }
            return items;
        }

        // ---- finding and opening ----

        // The menu of ours with this bookmark key, null when there is none.
        internal FreehandOwnMenu FindByKey(string key)
        {
            if (_all == null || string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < _all.Length; i++) if (_all[i].Key == key) return _all[i];
            return null;
        }

        // The menu of ours shown on the page of the hand, null when the page is not one.
        internal FreehandOwnMenu PageMenu(int hand)
        {
            return IsOwnKind(_menu._nav.PageKind(hand)) ? _menu._registry.OwnMenu[_menu._menus.PagePlace(hand)] : null;
        }

        // The slider of the page of the hand when it is a slider page of ours, null otherwise.
        internal FreehandOwnSlider SliderOf(int hand)
        {
            return IsOwnKind(_menu._nav.PageKind(hand)) ? _menu._registry.OwnMenu[_menu._menus.PagePlace(hand)]?.Slider : null;
        }

        // The colour of the page of the hand when it is a colour picker page of ours, null otherwise.
        internal FreehandOwnColor ColorOf(int hand)
        {
            return IsOwnKind(_menu._nav.PageKind(hand)) ? _menu._registry.OwnMenu[_menu._menus.PagePlace(hand)]?.Color : null;
        }

        // Opens the menu from the item in `slot` of the current page (its < Back goes where that item is).
        internal void Open(int hand, FreehandOwnMenu own, int slot)
        {
            _menu._nav.OpenPage(hand, KindOwn, own.Place, slot);
        }

        internal void OpenAt(int hand, FreehandOwnMenu own, float anchorX, float anchorY)
        {
            _menu._nav.OpenPageAt(hand, KindOwn, own.Place, anchorX, anchorY);
        }

        // The pages above it, outermost first (a bookmark opens them under it, so that < Back leads to its parent).
        internal void PushParents(int hand, FreehandOwnMenu own, float anchorX, float anchorY)
        {
            if (own == null) return;
            if (own.Parent == null)
            {
                if (own.ParentKind >= 0) _menu._nav.PushPage(hand, own.ParentKind, -1, "", anchorX, anchorY);   // a page made by hand (Edit mode: the Favourites page)
                return;
            }
            PushParents(hand, own.Parent, anchorX, anchorY);
            _menu._nav.PushPage(hand, KindOwn, own.Parent.Place, "", anchorX, anchorY);
        }

        // ---- kinds of items ----

        // The rows of the Options page or of the Appearance page: each setting with its value (the ">" when it opens a page). "Debug" and "Appearance" are centred on their place.
        private FreehandItemSpec[] SettingRows(int[] list, bool options)
        {
            FreehandItemSpec[] items = new FreehandItemSpec[list.Length];
            for (int r = 0; r < list.Length; r++)
            {
                int opt = list[r];
                int labelKey = S.OptionLabelKey(opt);
                FreehandOwnItem own = new FreehandOwnItem
                {
                    Text = labelKey,
                    Value = (h, i) => S.OptionValue(opt),
                    ValueKey = (h, i) => S.OptionValueKey(opt),
                    Activate = (h, i) => S.ActivateOption(h, opt, i),
                    OwnClick = opt == OptSound,   // OFF is silent, ON clicks
                };
                bool centred = options && (opt == OptDebug || opt == OptAppearance);   // they open a page: no label / value split
                items[r] = Item("option-" + opt, own, centred ? FlagCenter : 0);
            }
            return items;
        }

        // The four sizes of a Text size option, the current one with a filled radio button.
        private FreehandItemSpec[] TextSizeItems(bool desktop)
        {
            FreehandItemSpec[] items = new FreehandItemSpec[4];
            for (int r = 0; r < 4; r++)
            {
                FreehandOwnItem own = new FreehandOwnItem
                {
                    Label = (h, i) => _menu._strings.Join(Radio(i == (desktop ? O.TextSizeDesktop : O.TextSize)), S.SizeText(i)),
                    TextKey = (h, i) => -1,
                    Activate = (h, i) => S.ActivateTextSize(i, desktop),
                };
                items[r] = Item("size-" + r, own);
            }
            return items;
        }

        // The snap modes, in the order of the page (OFF, 50%, 25/50/75%, 10%, 5%, 1%).
        private FreehandItemSpec[] SnapItems()
        {
            FreehandItemSpec[] items = new FreehandItemSpec[6];
            for (int r = 0; r < 6; r++)
            {
                FreehandOwnItem own = new FreehandOwnItem
                {
                    Label = (h, i) => _menu._strings.Join(Radio(S.SnapModeAt(i) == O.Snap), S.SnapText(S.SnapModeAt(i))),
                    TextKey = (h, i) => S.SnapKey(S.SnapModeAt(i)),
                    Activate = (h, i) => S.ActivateSnap(i),
                };
                items[r] = Item("snap-" + r, own);
            }
            return items;
        }

        // n choices with a radio button: isOn(hand, choice), the translation key of each choice, what choosing one does (hand, choice).
        private FreehandItemSpec[] Choices(int n, Func<int, int, bool> isOn, Func<int, int> key, Func<int, int, bool> choose)
        {
            FreehandItemSpec[] items = new FreehandItemSpec[n];
            for (int r = 0; r < n; r++)
            {
                int choice = r;
                FreehandOwnItem own = new FreehandOwnItem
                {
                    Label = (h, i) => _menu._strings.Join(Radio(isOn(h, choice)), T(key(choice))),
                    TextKey = (h, i) => key(choice),
                    Activate = (h, i) => choose(h, choice),
                };
                items[r] = Item("choice-" + r, own);
            }
            return items;
        }

        // The same items under a description: a wrapped text block (smaller, not clickable) that the other players read in their own language.
        private FreehandItemSpec[] Described(int descKey, FreehandItemSpec[] choices)
        {
            FreehandItemSpec[] items = new FreehandItemSpec[choices.Length + 1];
            FreehandOwnItem desc = new FreehandOwnItem
            {
                Text = descKey,
                Label = (h, i) => S.DescriptionText(descKey),
            };
            items[0] = Item("description", desc, FlagNoClick | FlagDesc);
            for (int r = 0; r < choices.Length; r++) items[r + 1] = choices[r];
            return items;
        }

        // Debug: Bookmark paths, Colour picker, Language (its value: the language's own name) and Reset to defaults (a second click resets; "Are you sure?" until the page is left).
        private FreehandItemSpec[] DebugItems()
        {
            FreehandItemSpec[] items = new FreehandItemSpec[4];
            items[RowBookmarkPaths] = Item("favourite-paths", new FreehandOwnItem
            {
                Text = T_BookmarkPathsSub,
                Opens = BookmarkPaths,
            }, FlagCenter);   // opens a page: centred, no label / value split
            items[RowColorPicker] = Item("color-picker", new FreehandOwnItem
            {
                Text = T_ColorPickerSub,
                Opens = ColorTest,
            }, FlagCenter);
            items[RowLanguage] = Item("language", new FreehandOwnItem
            {
                Text = T_Language,
                Value = (h, i) => _menu._strings.Join(NativeNameOfCode(CurrentCode), SubIcon),   // the language's own name
                Opens = Language,
            });
            items[RowReset] = Item("reset", new FreehandOwnItem
            {
                Text = T_Reset,
                Value = (h, i) => S._resetHand == h ? T(T_AreYouSure) : "",
                ValueKey = (h, i) => S._resetHand == h ? T_AreYouSure : -1,
                Activate = (h, i) =>
                {
                    if (S._resetHand != h) S._resetHand = h;   // first click: "Are you sure?" (until the page is left)
                    else S.ResetSettings();
                    return true;
                },
            });
            return items;
        }

        // ---- the main menu: a "Center and sides" menu: Options on top, Avatar and Favourites on the left, Props on the right, nothing at the bottom ----
        private FreehandItemSpec[] MainItems()
        {
            FreehandItemSpec[] items = new FreehandItemSpec[5];
            items[SlotAvatar] = Item("avatar", new FreehandOwnItem
            {
                Text = T_AvatarSub,
                Activate = (h, i) =>
                {
                    _menu._avatarRows.LoadItems();
                    _menu._nav.OpenPage(h, KindAvatar, -1, i);
                    return true;
                },
            }, ListLeft);
            items[SlotOptions] = Item("options", new FreehandOwnItem { Text = T_OptionsSub, Opens = Options }, ListUp);
            items[SlotProps] = Item("props", new FreehandOwnItem
            {
                Text = T_PropsSub,
                Label = (h, i) => _menu._registry.OrderCount > 0 ? T(T_PropsSub) : "",   // Props takes its room even when it is not shown
                Activate = (h, i) =>
                {
                    if (_menu._registry.OrderCount > 0) _menu._nav.OpenPage(h, KindProps, -1, i);
                    return true;
                },
            }, ListRight);
            items[SlotFavourites] = Item("favourites", new FreehandOwnItem
            {
                Text = T_FavouritesSub,
                Activate = (h, i) => { _menu._nav.OpenPage(h, KindFavourites, -1, i); return true; },
            }, ListLeft);
            items[SlotTracking] = Item("tracking", new FreehandOwnItem { Text = T_TrackingSub, Opens = Tracking }, ListUp);
            return items;
        }

        // ---- Favourites > Edit mode: a description, Change order and groups, Remove favourites ----
        private FreehandItemSpec[] FavEditItems()
        {
            FreehandItemSpec[] items = new FreehandItemSpec[3];
            items[0] = Item("description", new FreehandOwnItem
            {
                Label = (h, i) => S.DescriptionText(S.FavEditDescKey()),   // (the VR or the desktop text: the other players read the sender's in their own language)
                TextKey = (h, i) => S.FavEditDescKey(),
            }, FlagNoClick | FlagDesc);
            items[1] = Item("order", new FreehandOwnItem
            {
                Text = T_FavOrderSub,
                Activate = (h, i) => { _menu._org.OpenFavOrder(h, _menu._layout._offsetX[h * Slots + i], _menu._layout._offsetY[h * Slots + i]); return true; },
            });
            items[2] = Item("remove", new FreehandOwnItem { Text = T_FavRemoveSub, Opens = FavRemove });
            return items;
        }

        // Favourites > Edit mode > Remove favourites: each setting favourite (its row), with a Remove button; "None" when there is none.
        private FreehandItemSpec FavRemoveItem()
        {
            return Item("favourite", new FreehandOwnItem
            {
                Label = (h, i) => _menu._favs.FavRemoveLabel(i),
                Value = (h, i) => _menu._favs.FavRemoveValue(),
                Flags = (h, i) => _menu._favs.FavRemoveFlags(),
                TextKey = (h, i) => _menu._favs._favCount == 0 ? T_None : -1,   // the favourites' titles are sent as they are
                ValueKey = (h, i) => _menu._favs._favCount > 0 ? T_Remove : -1,
                Activate = (h, i) => _menu._favs.ActivateFavRemove(h, i),
            });
        }

        // Debug > Bookmark paths: the technical path saved for each bookmark, with a Delete button; "None" when there is none.
        private FreehandItemSpec BookmarkPathsItem()
        {
            return Item("path", new FreehandOwnItem
            {
                Label = (h, i) => _menu._bookmarkBar.BookmarkPathsLabel(i),
                Value = (h, i) => _menu._bookmarkBar.BookmarkPathsValue(),
                Lang = (h, i) => _menu._bookmarkBar._bookmarks.Count > 0 ? _menu._bookmarkBar.BookmarkPathsLang() : _menu._translations.Lang,
                ValueLang = (h, i) => _menu._translations.Lang,   // "Delete"
                Flags = (h, i) => _menu._bookmarkBar.BookmarkPathsFlags(),
                TextKey = (h, i) => _menu._bookmarkBar._bookmarks.Count == 0 ? T_None : -1,
                ValueKey = (h, i) => _menu._bookmarkBar._bookmarks.Count > 0 ? T_Delete : -1,
                Activate = (h, i) => _menu._bookmarkBar.ActivateBookmarkPaths(h, i),
            });
        }

        // ---- Language: the languages of the Basis Framework (its list, English at the top), each name in its own font ----
        // A page has at most MaxItems (16) rows: when the framework has more languages than that, the list is in pages of 15 languages, and the last row is "»" (the next page) or
        // "«" (back to the first).
        private const string NextPage = "»";
        private const string PreviousPage = "«";
        private int _languagePage;   // the page of the list shown

        private static int PerPage => MaxItems - 1;   // the languages of a page when the list has several (the last row moves between the pages)
        private static bool Paged => LanguageCount > MaxItems;
        private static int Pages => (LanguageCount + PerPage - 1) / PerPage;
        private bool IsNav(int i) { return Paged && i == LanguageRows(0) - 1; }
        private int PlaceAt(int i) { return Paged ? _languagePage * PerPage + i : i; }

        private int LanguageRows(int hand)
        {
            if (!Paged) return LanguageCount < MaxItems ? LanguageCount : MaxItems;
            if (_languagePage >= Pages) _languagePage = 0;
            int onPage = LanguageCount - _languagePage * PerPage;
            if (onPage > PerPage) onPage = PerPage;
            return onPage + 1;   // + the row that moves between the pages
        }

        private FreehandItemSpec[] LanguageItems()
        {
            FreehandItemSpec[] items = new FreehandItemSpec[MaxItems];
            for (int r = 0; r < MaxItems; r++)
            {
                FreehandOwnItem own = new FreehandOwnItem
                {
                    Label = (h, i) => IsNav(i) ? (_languagePage + 1 < Pages ? NextPage : PreviousPage) : _menu._strings.Join(Radio(PlaceAt(i) == CurrentPlace()), NameAt(PlaceAt(i))),   // the language's own name, with a bullet on the current one
                    Lang = (h, i) => IsNav(i) ? LangEn : LangAt(PlaceAt(i)),   // (its font)
                    TextKey = (h, i) => -1,
                    Activate = (h, i) =>
                    {
                        if (IsNav(i))
                        {
                            _languagePage = _languagePage + 1 < Pages ? _languagePage + 1 : 0;
                            for (int hh = 0; hh < 2; hh++) if (_menu._hands[hh].Open == 1) _menu._layout.Layout(hh);
                            return true;
                        }
                        SelectLanguage(PlaceAt(i));   // the framework switches to it (and remembers the choice); the menu follows when the framework announces it
                        return true;
                    },
                };
                items[r] = Item("language-" + r, own);
            }
            return items;
        }
    }

    // The items of the main menu (other code opens them by their place: tests, the bookmarks bar).
    internal static class FreehandMainItems
    {
        internal const int SlotAvatar = 0, SlotOptions = 1, SlotProps = 2, SlotFavourites = 3, SlotTracking = 4;
        internal const int ListUp = 0, ListLeft = 8, ListRight = 12;   // the list of each item (FlagListMask)
    }

    // The rows of the Debug page.
    internal static class FreehandDebugRows
    {
        internal const int RowBookmarkPaths = 0;
        internal const int RowColorPicker = 1;
        internal const int RowLanguage = 2;
        internal const int RowReset = 3;
    }
}
