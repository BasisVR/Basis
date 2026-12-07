// The registry of every menu built through the private API (Menus/FreehandMenuApi.cs): what each prop registered through its BasisFreehandMenuShim (the menus, their items, titles,
// layouts and thematic colours), in places 0-7 (the props' own menus, the roots) and 8-39 (their nested sub-menus), then the menu's own menus (Options and its pages,
// Menus/FreehandOwnMenus.cs) in places 40-71, plus one more entry of the theme arrays for the main menu's own colour (MainTheme).
// Item arrays are indexed reg * MaxItems + item. The menu reads these arrays directly; what needs the menu (translations, icons, layout) stays in Menus/FreehandMenuApi.cs,
// Props/FreehandPropHost.cs and Localization/FreehandPropText.cs.
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandMenuRegistry
    {
        internal const int MaxProps = 8;
        internal const int MaxSubs = 32;                    // nested sub-menus (all props together)
        internal const int Regs = MaxProps + MaxSubs;       // the places of the props (roots, then sub-menus)
        private const int MaxOwn = 48;                     // the menu's own menus, after the props' places
        internal const int OwnBase = Regs;
        internal const int Places = Regs + MaxOwn;
        internal const int MainTheme = Places;              // the entry of the theme arrays that holds the main menu's colour
        internal const int MaxItems = 16;

        // ---- Flag* bits of an item ----
        internal const int FlagCenter = 1;                  // FreehandItemFlags.Centered: centred in a settings layout
        internal const int FlagNoClick = 2;                 // Unclickable: cannot be activated
        internal const int FlagListMask = 12;               // FreehandItem.List in the "updown" and "sides" layouts: 0 up, 4 down, 8 left, 12 right
        internal const int FlagListShift = 2;
        internal const int FlagListDown = 4;
        internal const int FlagListLeft = 8;
        internal const int FlagListRight = 12;
        internal const int FlagLeftHand = 16;               // LeftHandOnly, RightHandOnly, NonHandOnly: shown only when the menu is used that way (none = everywhere)
        internal const int FlagRightHand = 32;
        internal const int FlagDesktop = 64;
        internal const int FlagModeMask = FlagLeftHand | FlagRightHand | FlagDesktop;
        internal const int FlagSub = 128;                   // Submenu: the item opens the nested sub-menu whose identifier is the item's id
        internal const int FlagCaption = 256;               // ValueIsCaption: the item's value is written smaller, in italic, on a line below the label (any layout)
        internal const int FlagDim = 512;                   // (internal) drawn grayed out; still clickable
        internal const int FlagHidden = 1024;               // Hidden: the item does not exist for now: not drawn, not clickable, and it takes NO place (the others close up)
        internal const int FlagInvisible = 2048;            // HiddenButTakesSpace: not drawn and not clickable, but it keeps its place
        internal const int FlagDesc = 4096;                 // (internal) a description: a wrapping text block of 70% of the size, not clickable
        internal const int FlagCloseOnRelease = 16384;      // CloseMenuOnRelease: after a click, the menu closes when the button that clicked goes up
        internal const int FlagIconLeft = 32768;            // IconLeftSide: the icon always on the left of the label
        internal const int FlagIconRight = 65536;           // IconRightSide: the icon always on the right of the label (wins over FlagIconLeft)
        internal const int FlagSlider = 131072;             // FreehandItem.Slider: the item opens the slider page
        internal const int FlagBig = 8192;                  // FreehandItem.CustomIcon: the item is a large icon and nothing else (UI/Widgets/FreehandBigIcons.cs)

        internal const float ThemeL = 0.7875f;             // the OKLab lightness of the default hover colour: every thematic colour has it

        // ---- per place ----
        internal readonly BasisFreehandMenuShim[] Prop = new BasisFreehandMenuShim[Places]; // the prop (its content handle), null = free place
        internal readonly int[] Owner = new int[Places];              // the root of the prop that owns this place (a root owns itself)
        internal readonly string[] SubmenuId = new string[Places];    // sub-menu places: the identifier the prop gave it ("" for a root)
        internal readonly int[] Seq = new int[Places];                // registration order (older = smaller)
        internal readonly Transform[] Anchor = new Transform[Places]; // the transform a prop gave to AddRoot: the menu reads its position when it draws the line (null = none)
        internal readonly string[] Title = new string[Places];        // the title shown: the prop's own title, plus " #2", " #3"... when another live prop has the same Identity
        internal readonly string[] TitleKey = new string[Places];     // the localization key of the title ("" = no title text)
        internal readonly int[] TitleLang = new int[Places];
        internal readonly string[] Identity = new string[Places];     // UUID + "|" + identifier of the prop's sub-menu (what makes two props "the same")
        internal readonly int[] CopyIndex = new int[Places];          // which live copy of that sub-menu this is: 0 = the first (no suffix), 1 = " #2"...
        internal readonly string[] BookmarkKey = new string[Places];       // the bookmark key of the prop's sub-menu, "prop|" + Identity + "|" + CopyIndex (made by Name)
        internal readonly int[] Named = new int[Places];              // 1 once Name gave the prop its index (kept for as long as the prop stays registered), 0 = it needs one
        internal readonly int[] Layout = new int[Places];
        internal readonly byte[] Above = new byte[Places];            // 1 = the Up position hint with Vertical or Settings: < Back at the bottom, the title (and the star) at the top
        internal readonly int[] Count = new int[Places];
        internal readonly int[] Version = new int[Places];            // raised when what a page shows changed in a way that needs the layout again (the open page notices it)
        internal readonly byte[] AvatarRoot = new byte[MaxProps];     // roots: 1 = made by a script of the avatar the local player wears; it is not in the Props page (not in Order), only in
                                                                      // the Avatar page through the avatar's HVR Freehand Menu Items (Auxiliary/HVRFreehandMenuItem.cs)

        // ---- theme (Places + 1 entries: the last one is MainTheme) ----
        internal readonly byte[] HasTheme = new byte[Places + 1];     // 1 = the prop gave a thematic colour
        internal readonly float[] ThemeR = new float[Places + 1];     // its hover colour (sRGB)
        internal readonly float[] ThemeG = new float[Places + 1];
        internal readonly float[] ThemeB = new float[Places + 1];

        // ---- per item: reg * MaxItems + item ----
        internal readonly string[] Label = new string[Places * MaxItems];       // the label in the player's language (picked from the text of LabelKey)
        internal readonly string[] ItemId = new string[Places * MaxItems];
        internal readonly string[] Value = new string[Places * MaxItems];
        internal readonly int[] LabelLang = new int[Places * MaxItems];         // the language (Lang*) of the picked text: picks the font
        internal readonly int[] ValueLang = new int[Places * MaxItems];         // the same for the value
        internal readonly string[] LabelKey = new string[Places * MaxItems];    // the localization key of the label ("" = no label text)
        internal readonly string[] ValueText = new string[Places * MaxItems];   // the value text as the prop gave it (a raw value)
        internal readonly string[] ValueKey = new string[Places * MaxItems];    // the localization key of the value ("" = the value is the raw ValueText)
        internal readonly string[] LabelRaw = new string[Places * MaxItems];    // a raw label text ("" = the label is the text of LabelKey)
        internal readonly string[] Icon = new string[Places * MaxItems];        // the icon before the label (FreehandItem.Icon), already wrapped, then a space; "" for none
        internal readonly string[] IconAfter = new string[Places * MaxItems];   // the same icon to put after the label: a space, then the icon; "" for none (FreehandLayoutEngine.IconOnRight)
        internal readonly string[] BigIcon = new string[Places * MaxItems];     // the name of the large icon of a FlagBig item, "" for none
        internal readonly int[] Flags = new int[Places * MaxItems];             // Flag* bits

        internal readonly float[] SliderMin = new float[Places * MaxItems];     // of the FlagSlider items
        internal readonly float[] SliderMax = new float[Places * MaxItems];
        internal readonly float[] SliderValue = new float[Places * MaxItems];

        // ---- what only the menu's own menus have (null for a prop's): Menus/FreehandOwnMenu.cs ----
        internal readonly FreehandOwnMenu[] OwnMenu = new FreehandOwnMenu[Places];
        internal readonly FreehandOwnItem[] OwnItem = new FreehandOwnItem[Places * MaxItems];

        // A place that holds a menu: a prop's, or one of the menu's own.
        internal bool InUse(int k)
        {
            return Prop[k] != null || OwnMenu[k] != null;
        }

        // Where the disc of the slider of item `at` is, 0 to 1.
        internal float SliderFraction(int at)
        {
            return Mathf.Clamp01((SliderValue[at] - SliderMin[at]) / (SliderMax[at] - SliderMin[at]));
        }

        // No value text from the prop: the menu writes the percentage.
        internal bool SliderIsPercent(int at)
        {
            return ValueText[at].Length == 0 && ValueKey[at].Length == 0;
        }

        // ---- the order of the props ----
        internal readonly int[] Order = new int[MaxProps];          // registry places of the props, oldest first (see Sort)
        internal int OrderCount;
        internal byte Dirty;                                        // 1 when Order must be made again
        private int _seq;

        internal FreehandMenuRegistry()
        {
            for (int i = 0; i < Places; i++)
            {
                BookmarkKey[i] = "prop||0";   // what the key of a prop that was never named reads
                SubmenuId[i] = "";
                Owner[i] = i;
            }
            for (int i = 0; i < Places * MaxItems; i++)
            {
                Icon[i] = "";
                IconAfter[i] = "";
                BigIcon[i] = "";
                LabelKey[i] = "";
                ValueText[i] = "";
                ValueKey[i] = "";
                LabelRaw[i] = "";
            }
        }

        // A text a prop sent, made safe for the menu: no rich text tags, no line breaks, at most `max` characters (a longer one ends with "~").
        private static readonly char[] Unsafe = { '<', '>', '\n', '\r' };

        internal static string Clean(string s, int max)
        {
            if (s == null) return "";
            if (s.Length <= max && s.IndexOfAny(Unsafe) < 0) return s;   // nothing to change: the same string, no new one (called every frame for some labels)
            string r = s.Replace('<', '(').Replace('>', ')').Replace('\n', ' ').Replace('\r', ' ');
            if (r.Length > max) r = r.Substring(0, max - 1) + "~";
            return r;
        }

        // The identifier of a sub-menu as the registry keeps it.
        internal static string SubIdOf(string id)
        {
            return Clean(id, 64).Replace('/', '_').Replace('|', '_');
        }

        // ---- finding ----

        internal int FindProp(BasisFreehandMenuShim t)
        {
            for (int i = 0; i < MaxProps; i++)
            {
                if (Prop[i] != null && Prop[i] == t) return i;
            }
            return -1;
        }

        // The place of the nested sub-menu with this identifier that prop `owner` registered, -1 when there is none.
        internal int FindSub(int owner, string id)
        {
            for (int k = MaxProps; k < Regs; k++)
            {
                if (Prop[k] != null && Owner[k] == owner && SubmenuId[k] == id) return k;
            }
            return -1;
        }

        // An avatar's menu (a root, or a sub-menu of one).
        internal bool IsAvatarMenu(int reg)
        {
            return reg >= 0 && reg < Regs && Prop[reg] != null && AvatarRoot[Owner[reg]] == 1;
        }

        // The menu or item an HVR Freehand Menu Item of the worn avatar shows, by its id, looked up among the avatar's menus in this order: the UUID of a root, the identifier of a
        // menu (a root's, or a sub-menu's), the identifier of an item. Returns the registry place of the menu, with item = -1, or the place of the menu that holds the item and the item;
        // -1 when nothing matches.
        internal int FindAvatarTarget(string id, out int item)
        {
            item = -1;
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < MaxProps; i++)
            {
                if (Prop[i] != null && AvatarRoot[i] == 1 && Identity[i].Length > id.Length && Identity[i][id.Length] == '|' && Identity[i].StartsWith(id, System.StringComparison.Ordinal)) return i;
            }
            string sub = SubIdOf(id);
            for (int i = 0; i < MaxProps; i++)
            {
                if (Prop[i] == null || AvatarRoot[i] != 1) continue;
                int bar = Identity[i].IndexOf('|');
                if (bar >= 0 && string.CompareOrdinal(Identity[i], bar + 1, id, 0, int.MaxValue) == 0 && Identity[i].Length - bar - 1 == id.Length) return i;
                int k = FindSub(i, sub);
                if (k >= 0) return k;
            }
            for (int reg = 0; reg < Regs; reg++)
            {
                if (!IsAvatarMenu(reg)) continue;
                int j = FindItem(reg, id);
                if (j >= 0) { item = j; return reg; }
            }
            return -1;
        }

        // The item of registry place reg with this identifier, -1 when there is none.
        internal int FindItem(int reg, string id)
        {
            for (int j = 0; j < Count[reg]; j++)
            {
                if (ItemId[reg * MaxItems + j] == id) return j;
            }
            return -1;
        }

        // ---- adding and removing ----

        // The first free place in [from, to) takes the prop and the next registration number; -1 when they are all used.
        internal int Take(BasisFreehandMenuShim prop, int from, int to)
        {
            for (int k = from; k < to; k++)
            {
                if (Prop[k] != null) continue;
                Prop[k] = prop;
                _seq++;
                Seq[k] = _seq;
                return k;
            }
            return -1;
        }

        internal void FreeSub(int k)
        {
            Prop[k] = null;
            Count[k] = 0;
            Dirty = 1;
        }

        internal void FreeSubsOf(int owner)
        {
            for (int k = MaxProps; k < Regs; k++)
            {
                if (Prop[k] != null && Owner[k] == owner) FreeSub(k);
            }
        }

        internal void FreeProp(int i)
        {
            Prop[i] = null;
            AvatarRoot[i] = 0;
            Named[i] = 0;
            Count[i] = 0;
            Dirty = 1;
        }

        // The registered props, oldest registration first (the Props page): an avatar's menus are not there. Basis gives no spawn time of a prop, so the order is the order in which they registered with us.
        internal void Sort()
        {
            Dirty = 0;
            int n = 0;
            for (int i = 0; i < MaxProps; i++)
            {
                if (Prop[i] == null || AvatarRoot[i] == 1) continue;
                int p = n;
                while (p > 0 && Seq[Order[p - 1]] > Seq[i])
                {
                    Order[p] = Order[p - 1];
                    p--;
                }
                Order[p] = i;
                n++;
            }
            OrderCount = n;
        }

        // The first live prop with an identity (UUID + menu identifier) has no suffix, the next one " #2", then " #3"...; a prop keeps its number as long as it stays alive, whoever
        // else leaves (a freed number is given to the next newcomer).
        internal void Name(int i, string baseTitle, string mid)
        {
            int n = 0;
            while (true)
            {
                bool taken = false;
                for (int k = 0; k < MaxProps; k++)
                {
                    if (k != i && Prop[k] != null && Identity[k] == mid && CopyIndex[k] == n) { taken = true; break; }
                }
                if (!taken) break;
                n++;
            }
            TitleKey[i] = baseTitle;
            Identity[i] = mid;
            CopyIndex[i] = n;
            BookmarkKey[i] = "prop|" + mid + "|" + n;
            Named[i] = 1;
            Title[i] = n == 0 ? baseTitle : baseTitle + " #" + (n + 1);
        }

        // ---- items ----

        // The Flag* bits of an item.
        internal static int ItemFlagBits(FreehandItemSpec item)
        {
            int bits = 0;
            FreehandItemFlags f = item.Flags;
            if ((f & FreehandItemFlags.Centered) != 0) bits |= FlagCenter;
            if ((f & FreehandItemFlags.Unclickable) != 0) bits |= FlagNoClick;
            if ((f & FreehandItemFlags.Submenu) != 0) bits |= FlagSub;
            if ((f & FreehandItemFlags.CloseMenuOnRelease) != 0) bits |= FlagCloseOnRelease;
            if ((f & FreehandItemFlags.IconLeftSide) != 0) bits |= FlagIconLeft;
            if ((f & FreehandItemFlags.IconRightSide) != 0) bits |= FlagIconRight;
            if ((f & FreehandItemFlags.ValueIsCaption) != 0) bits |= FlagCaption;
            if ((f & FreehandItemFlags.Hidden) != 0) bits |= FlagHidden;
            if ((f & FreehandItemFlags.HiddenButTakesSpace) != 0) bits |= FlagInvisible;
            if ((f & FreehandItemFlags.LeftHandOnly) != 0) bits |= FlagLeftHand;
            if ((f & FreehandItemFlags.RightHandOnly) != 0) bits |= FlagRightHand;
            if ((f & FreehandItemFlags.NonHandOnly) != 0) bits |= FlagDesktop;
            if (item.List == FreehandItemList.Down) bits |= FlagListDown;
            else if (item.List == FreehandItemList.Left) bits |= FlagListLeft;
            else if (item.List == FreehandItemList.Right) bits |= FlagListRight;
            if (item.HasSlider) bits |= FlagSlider;
            bits |= item.ExtraFlags;   // (the menu's own items only: flags props cannot ask for, such as FlagDesc)
            if (!string.IsNullOrEmpty(item.CustomIcon)) bits = (bits | FlagBig | FlagCenter) & ~FlagCaption;   // a large icon is centred on its place and has no text at all
            return bits;
        }

        // ---- thematic colours ----

        // The thematic colour of a prop: OKLch (L of the default hover colour; chroma 0-0.4 and hue in degrees) to sRGB; when it is outside the sRGB range the chroma is lowered
        // until it fits. A menu without a colour (HasTheme false) = the prop has no thematic colour.
        internal void SetTheme(int i, FreehandMenuSpec spec)
        {
            HasTheme[i] = 0;
            if (spec.HasTheme) SetThemeCH(i, spec.Chroma, spec.Hue);
        }

        internal void SetThemeCH(int i, float c, float hueDegrees)
        {
            c = Mathf.Clamp(c, 0f, 0.4f);
            float rad = hueDegrees * 0.017453292f;
            float a = c * Mathf.Cos(rad);
            float b = c * Mathf.Sin(rad);
            float lo = 0f;
            float hi = 1f;
            for (int it = 0; it < 14; it++)
            {
                float mid = (lo + hi) * 0.5f;
                if (OklabInGamut(ThemeL, a * mid, b * mid)) lo = mid; else hi = mid;
            }
            ThemeR[i] = LinearToSrgb(OklabToLinear(ThemeL, a * lo, b * lo, 0));
            ThemeG[i] = LinearToSrgb(OklabToLinear(ThemeL, a * lo, b * lo, 1));
            ThemeB[i] = LinearToSrgb(OklabToLinear(ThemeL, a * lo, b * lo, 2));
            HasTheme[i] = 1;
        }

        // The sub-menus of a prop take the prop's thematic colour.
        internal void CopyTheme(int owner)
        {
            for (int k = MaxProps; k < Regs; k++)
            {
                if (Prop[k] == null || Owner[k] != owner) continue;
                HasTheme[k] = HasTheme[owner];
                ThemeR[k] = ThemeR[owner];
                ThemeG[k] = ThemeG[owner];
                ThemeB[k] = ThemeB[owner];
            }
        }

        // One linear sRGB component (k: 0 red, 1 green, 2 blue) of an OKLab colour.
        internal static float OklabToLinear(float L, float a, float b, int k)
        {
            float l = L + 0.3963377774f * a + 0.2158037573f * b;
            float m = L - 0.1055613458f * a - 0.0638541728f * b;
            float s = L - 0.0894841775f * a - 1.2914855480f * b;
            l = l * l * l;
            m = m * m * m;
            s = s * s * s;
            if (k == 0) return 4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s;
            if (k == 1) return -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s;
            return -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s;
        }

        internal static bool OklabInGamut(float L, float a, float b)
        {
            for (int k = 0; k < 3; k++)
            {
                float c = OklabToLinear(L, a, b, k);
                if (c < -0.0001f || c > 1.0001f) return false;
            }
            return true;
        }

        // Linear to sRGB-encoded (the transfer function).
        internal static float LinearToSrgb(float c)
        {
            c = Mathf.Clamp01(c);
            return c <= 0.0031308f ? 12.92f * c : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
        }
    }
}
