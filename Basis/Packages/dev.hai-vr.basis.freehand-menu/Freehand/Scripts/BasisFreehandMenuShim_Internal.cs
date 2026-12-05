// BasisFreehandMenuShim_Internal.cs: the inside of the Freehand menu's API (the public part is in BasisFreehandMenuShim.cs): the internal members of its types, the specs the menu gets,
// the interface of the menu, and the shim's own state and functions.
//
// The calls go directly to the menu through the IFreehandMenuHost interface, which FreehandPropHost implements (Props/FreehandPropHost.cs) and attaches with AttachHost in Start (DetachHost in OnDestroy).
//   - Menus are described as objects (FreehandMenu holding FreehandItem, an item may hold its sub-menu) and given with AddRoot.
//   - Flags and layouts are enums (FreehandItemFlags, FreehandLayout); icons are Material Icons identifiers (FreehandIconRef.FromName).
//   - Interaction events are delivered to the listeners of the items (FreehandItem.OnPress...) when the prop calls PumpEvents; icon requests are delivered to OnIconRequested by the same PumpEvents call.
//   - The menu gets typed specs (FreehandMenuSpec / FreehandItemSpec) and typed setter calls, and pushes events into the shim that owns the root: PushInteraction, PushIconRequest, PushTextRequest.
//   - Pictures: the shim passes the Texture (SetIconTexture) straight to the menu.
using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Cilbox;
using HVR.Freehand.Internal;
using UnityEngine;

namespace HVR.Freehand
{
    public partial class FreehandSlider
    {
        internal Action<FreehandInteractionEvent> ValueChangedListener { get { return OnValueChanged; } }
        internal Action<FreehandInteractionEvent> ValueDraggedListener { get { return OnValueDragged; } }
        internal Action<FreehandInteractionEvent> DragBeganListener { get { return OnDragBegan; } }
        internal Action<FreehandInteractionEvent> DragEndedListener { get { return OnDragEnded; } }
    }

    public partial class FreehandItem
    {
        internal Action<FreehandInteractionEvent> PressListener { get { return OnPress; } }
        internal Action<FreehandInteractionEvent> ReleaseListener { get { return OnRelease; } }
        internal Action<FreehandInteractionEvent> HoverStartListener { get { return OnHoverStart; } }
        internal Action<FreehandInteractionEvent> HoverEndListener { get { return OnHoverEnd; } }
    }

    public partial struct FreehandIconRef
    {
        internal string Name;
        internal int CodePoint;
    }

    // A copy of one item, as the shim keeps it and gives it to the menu (later changes by the prop to its FreehandItem do not reach it).
    internal sealed class FreehandItemSpec
    {
        public string Id;
        public string LabelKey;                 // never empty: the item's id when the prop gave no key
        public string Value;                    // the raw value; never null
        public string ValueKey;                 // the localization key of the value; "" = the value is the raw one
        public string LabelRaw;                 // a raw label; "" = the label is the text of LabelKey
        public FreehandItemFlags Flags;         // Submenu is set when the item holds a sub-menu
        public FreehandItemList List;
        public FreehandIconRef Icon;
        public string CustomIcon;               // "" = none
        public Action<FreehandInteractionEvent> OnPress, OnRelease, OnHoverStart, OnHoverEnd;   // null = the prop did not ask for that event
        public Action<FreehandInteractionEvent> OnValueChanged, OnValueDragged, OnDragBegan, OnDragEnded;
        public FreehandSliderApplyMode SliderApplyMode;
        public bool HasSlider;
        public float SliderMin, SliderMax, SliderValue;
        // Only the menu's own items (Menus/FreehandOwnMenus.cs) set these; the shim never does, so a prop cannot ask for them.
        public FreehandOwnItem Own;             // what the item says and does, read live (null = the texts above, and the prop is told)
        public int ExtraFlags;                  // registry Flag* bits a prop cannot ask for (FlagDesc...)
    }

    // A copy of one menu: the prop's root (SubmenuId null) or one nested sub-menu (SubmenuId = the id of the item that opens it).
    internal sealed class FreehandMenuSpec
    {
        public string SubmenuId;
        public string Uuid;                     // root only
        public string MenuId;                   // root only
        public string TitleKey;                 // null = no title text
        public FreehandLayout Layout;
        public FreehandPositionHint PositionHint;
        public FreehandMenuFlags Flags;
        public bool HasTheme;                   // root only: the hover colour, as OKLch chroma and hue (degrees)
        public float Chroma;
        public float Hue;
        public Transform Anchor;                // root only: the menu reads its world position when it draws the line (null = no line)
        public FreehandItemSpec[] Items;
        public FreehandOwnMenu Own;             // only the menu's own menus (the shim never sets it): bookmark key, title, parent page
    }

    // What the menu offers to props.
    internal interface IFreehandMenuHost
    {
        // Adds or replaces the prop's root menu, or one nested sub-menu. Returns false when the menu refuses (full).
        bool RegisterRoot(BasisFreehandMenuShim prop, FreehandMenuSpec spec);
        bool RegisterSubmenu(BasisFreehandMenuShim prop, FreehandMenuSpec spec);
        void RemoveSubmenu(BasisFreehandMenuShim prop, string submenuId);
        // Changes one item of the prop's own menu (menuId "") or of the sub-menu menuId, without rebuilding the page. An unknown item is skipped.
        void SetItemLabel(BasisFreehandMenuShim prop, string menuId, string itemId, string labelKey);
        void SetItemLabelRaw(BasisFreehandMenuShim prop, string menuId, string itemId, string text);
        void SetItemValueRaw(BasisFreehandMenuShim prop, string menuId, string itemId, string value);
        void SetItemValueKey(BasisFreehandMenuShim prop, string menuId, string itemId, string valueKey);
        void SetItemSliderValue(BasisFreehandMenuShim prop, string menuId, string itemId, float value);
        // Flags, list and icons of the item, all taken from the spec.
        void SetItemFlags(BasisFreehandMenuShim prop, string menuId, string itemId, FreehandItemSpec item);
        // The prop is gone. Also what the menu does itself when the owner object is destroyed.
        void Unregister(BasisFreehandMenuShim prop);
        // Custom icons (pictures given by the prop).
        void SetIconTexture(BasisFreehandMenuShim prop, string name, Texture texture);
        // The prop has no picture of that name: the menu stops asking for it (it asks again only if a texture comes later).
        void SkipIconTexture(BasisFreehandMenuShim prop, string name);
        // The shim's texts changed (AddLocalization while registered): ask again, with PushTextRequest, for the keys shown.
        void LocalizationChanged(BasisFreehandMenuShim prop);
        // The answer to PushTextRequest: [key1, text1, language1, key2, text2, language2, ...] for the requested language. An empty text = no translation; each
        // language is that of its text, which is not the requested one when another was picked.
        void SetTexts(BasisFreehandMenuShim prop, string lang, string[] keyTextLanguages);
    }

    public partial class BasisFreehandMenuShim
    {
        private const int QueueSize = 64;
        private const int MaxItems = 16;
        private const int MaxSubmenus = 32;
        private const int MaxDepth = 5;             // levels of nested sub-menus

        // ---- the one menu of this client, set by the menu itself ----
        private static IFreehandMenuHost s_host;
        private static readonly List<BasisFreehandMenuShim> s_live = new List<BasisFreehandMenuShim>();   // the shims that hold menus (AddRoot to Stop), given again to a menu that attaches

        // A menu attaches (it starts, or replaces another): every shim that holds menus gives them to it, so props never have to poll.
        internal static void AttachHost(IFreehandMenuHost host)
        {
            s_host = host;
            ForgetDeadShims();
            for (int i = 0, iEnd = s_live.Count; i < iEnd; i++) s_live[i].TryRegister();
        }

        internal static void DetachHost(IFreehandMenuHost host) { if (s_host == host) s_host = null; }

        // The menu asks again for the menus it refused (an avatar's menus are refused until the menu knows the local player wears that avatar), and takes back the menus of an avatar the
        // local player no longer wears.
        internal static void RetryRegistrations()
        {
            if (s_host == null) return;
            ForgetDeadShims();
            for (int i = 0, iEnd = s_live.Count; i < iEnd; i++)
            {
                BasisFreehandMenuShim s = s_live[i];
                if (s.InertHere()) s.Withdraw();
                else s.TryRegister();
            }
        }

        // The avatar the owner is part of, found once (a script does not move from one avatar to another); null for a prop or a world.
        private Component _avatar;
        private bool _avatarKnown;

        internal Component OwnerAvatar()
        {
            if (!_avatarKnown && _owner != null)
            {
                _avatar = FreehandPlayers.AvatarOf(_owner);
                _avatarKnown = true;
            }
            return _avatar;
        }

        // True when the owner is part of an avatar that the local player does not wear: for this player the shim does nothing (it is not registered, raises no event, asks for nothing).
        // Only the player who wears an avatar has its menus (see HVRFreehandMenuItem).
        internal bool InertHere()
        {
            Component avatar = OwnerAvatar();
            if (ReferenceEquals(avatar, null)) return false;   // a prop or a world
            return avatar == null || !FreehandPlayers.WornLocally(avatar);   // (Unity's null: the avatar was destroyed)
        }

        // The menu forgets the menus and the shim drops what it had queued, but keeps the menus: they are given again if the local player wears the avatar again.
        private void Withdraw()
        {
            if (IsRegistered()) s_host.Unregister(this);
            _registeredWith = null;
            _actHead = _actTail = 0;
            _iconHead = _iconTail = 0;
        }

        // Shims whose owner was destroyed without Stop() leave the list (the menu forgets them too).
        private static void ForgetDeadShims()
        {
            int k = 0;
            for (int i = 0, iEnd = s_live.Count; i < iEnd; i++)
            {
                BasisFreehandMenuShim s = s_live[i];
                if (s._owner == null) continue;   // (Unity's null: the owner was destroyed)
                s_live[k++] = s;
            }
            if (k < s_live.Count) s_live.RemoveRange(k, s_live.Count - k);
        }

        private readonly MonoBehaviour _owner;
        private IFreehandMenuHost _registeredWith;     // the host the stored menus were last given to (null = not yet; a different host after a menu reload = give them again)
        private FreehandMenuSpec _root;                // the stored copies of the menus (given again to a menu that was reloaded)
        private List<FreehandMenuSpec> _subs = new List<FreehandMenuSpec>();
        private string[] _actId = new string[QueueSize];
        private FreehandHand[] _actHow = new FreehandHand[QueueSize];
        private FreehandInteractionEventType[] _actType = new FreehandInteractionEventType[QueueSize];
        private float[] _actValue = new float[QueueSize];
        private int _actHead;
        private int _actTail;
        private string[] _iconQ = new string[QueueSize];
        private int _iconHead;
        private int _iconTail;
        private string _fallbackLang = "en";
        private Dictionary<string, Dictionary<string, string>> _loc = new Dictionary<string, Dictionary<string, string>>(); // lang -> (localization key -> text)

        internal MonoBehaviour Owner { get { return _owner; } }

        internal bool IsRegistered() { return _registeredWith != null && _registeredWith == s_host; }

        // A parser for exactly what AddLocalization needs: a flat JSON object whose values are all strings.
        internal static bool TryParseFlatJson(string json, out Dictionary<string, string> result, out string error)
        {
            result = null; error = null;
            if (json == null) { error = "the JSON is null"; return false; }
            int i = 0, n = json.Length;
            if (n > 0 && json[0] == '\uFEFF') i = 1;
            SkipWhite(json, ref i);
            Dictionary<string, string> d;
            if (!ReadFlatObject(json, ref i, out d, out error)) return false;
            SkipWhite(json, ref i);
            if (i != n) { error = "unexpected text after the object at position " + i; return false; }
            result = d;
            return true;
        }

        // The JSON of AddLocalizations: an object whose keys are languages and whose values are flat objects of key -> text. All or nothing.
        internal static bool TryParseLocalizationsJson(string json, out Dictionary<string, Dictionary<string, string>> result, out string error)
        {
            result = null; error = null;
            if (json == null) { error = "the JSON is null"; return false; }
            int i = 0, n = json.Length;
            if (n > 0 && json[0] == '\uFEFF') i = 1;
            SkipWhite(json, ref i);
            if (i >= n || json[i] != '{') { error = "the JSON must be an object whose keys are languages"; return false; }
            i++;
            Dictionary<string, Dictionary<string, string>> all = new Dictionary<string, Dictionary<string, string>>();
            SkipWhite(json, ref i);
            if (i < n && json[i] == '}') i++;
            else
            {
                while (true)
                {
                    SkipWhite(json, ref i);
                    string lang;
                    if (!ReadJsonString(json, ref i, out lang, out error)) return false;
                    if (lang.Length == 0) { error = "a language is an empty string"; return false; }
                    SkipWhite(json, ref i);
                    if (i >= n || json[i] != ':') { error = "expected ':' at position " + i; return false; }
                    i++;
                    SkipWhite(json, ref i);
                    Dictionary<string, string> texts;
                    if (i >= n || json[i] != '{') { error = "the value of language \"" + lang + "\" is not an object"; return false; }
                    if (!ReadFlatObject(json, ref i, out texts, out error)) { error = "language \"" + lang + "\": " + error; return false; }
                    Dictionary<string, string> known;
                    if (all.TryGetValue(lang, out known)) { foreach (KeyValuePair<string, string> kv in texts) known[kv.Key] = kv.Value; }
                    else all[lang] = texts;
                    SkipWhite(json, ref i);
                    if (i < n && json[i] == ',') { i++; continue; }
                    if (i < n && json[i] == '}') { i++; break; }
                    error = "expected ',' or '}' at position " + i; return false;
                }
            }
            SkipWhite(json, ref i);
            if (i != n) { error = "unexpected text after the object at position " + i; return false; }
            result = all;
            return true;
        }

        // A flat JSON object of key -> string at json[i] (which must be '{'); i ends after its '}'.
        private static bool ReadFlatObject(string json, ref int i, out Dictionary<string, string> result, out string error)
        {
            result = null; error = null;
            int n = json.Length;
            if (i >= n || json[i] != '{') { error = "the JSON must be an object"; return false; }
            i++;
            Dictionary<string, string> d = new Dictionary<string, string>();
            SkipWhite(json, ref i);
            if (i < n && json[i] == '}') i++;
            else
            {
                while (true)
                {
                    SkipWhite(json, ref i);
                    string key, value;
                    if (!ReadJsonString(json, ref i, out key, out error)) return false;
                    SkipWhite(json, ref i);
                    if (i >= n || json[i] != ':') { error = "expected ':' at position " + i; return false; }
                    i++;
                    SkipWhite(json, ref i);
                    if (i >= n || json[i] != '"') { error = "the value of \"" + key + "\" is not a string"; return false; }
                    if (!ReadJsonString(json, ref i, out value, out error)) return false;
                    d[key] = value;
                    SkipWhite(json, ref i);
                    if (i < n && json[i] == ',') { i++; continue; }
                    if (i < n && json[i] == '}') { i++; break; }
                    error = "expected ',' or '}' at position " + i; return false;
                }
            }
            result = d;
            return true;
        }

        private static void SkipWhite(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++; }

        private static bool ReadJsonString(string s, ref int i, out string value, out string error)
        {
            value = null; error = null;
            if (i >= s.Length || s[i] != '"') { error = "expected a string at position " + i; return false; }
            i++;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') { value = sb.ToString(); return true; }
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        int code;
                        if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out code)) { error = "bad \\u escape at position " + i; return false; }
                        sb.Append((char)code); i += 4; break;
                    default: error = "bad escape \\" + e + " at position " + (i - 1); return false;
                }
            }
            error = "unterminated string";
            return false;
        }

        private static FreehandMenuSpec MakeSpec(FreehandMenu menu, string submenuId, string titleKey)
        {
            FreehandMenuSpec spec = new FreehandMenuSpec();
            spec.SubmenuId = submenuId;
            spec.TitleKey = titleKey;
            spec.Layout = menu.Layout;
            spec.PositionHint = menu.PositionHint;
            spec.Flags = menu.Flags;
            spec.Uuid = ""; spec.MenuId = "";
            return spec;
        }

        // Copies the items of `menu` into spec.Items and collects its sub-menus (and theirs) into subs.
        private bool FillItems(FreehandMenu menu, FreehandMenuSpec spec, List<FreehandMenuSpec> subs, int depth)
        {
            int n = menu.Items == null ? 0 : menu.Items.Count;
            if (n > MaxItems) return false;
            spec.Items = new FreehandItemSpec[n];
            for (int i = 0; i < n; i++)
            {
                FreehandItem source = menu.Items[i];
                if (source == null || string.IsNullOrEmpty(source.Id) || (source.LocalizationKey != null && source.LocalizationKey.Length == 0)) return false;
                FreehandItemSpec item = new FreehandItemSpec();
                item.Id = source.Id;
                item.LabelKey = source.LocalizationKey ?? source.Id;   // no key given: the id is the key
                item.Value = source.ValueRaw ?? "";
                item.ValueKey = source.ValueKey ?? "";
                item.LabelRaw = source.LabelRaw ?? "";
                item.Flags = source.Submenu != null ? source.Flags | FreehandItemFlags.Submenu : source.Flags;
                item.List = source.List;
                item.Icon = source.Icon;
                item.CustomIcon = source.CustomIcon ?? "";
                item.OnPress = source.PressListener;
                item.OnRelease = source.ReleaseListener;
                item.OnHoverStart = source.HoverStartListener;
                item.OnHoverEnd = source.HoverEndListener;
                spec.Items[i] = item;

                FreehandSlider slider = source.Slider;
                if (slider != null && source.Submenu == null)
                {
                    float min = slider.Min, max = slider.Max;
                    if (!(max > min) || float.IsInfinity(max - min)) return false;
                    item.HasSlider = true;
                    item.SliderMin = min;
                    item.SliderMax = max;
                    item.SliderValue = ClampSlider(item, slider.Value);
                    item.SliderApplyMode = slider.ApplyMode;
                    item.OnValueChanged = slider.ValueChangedListener;
                    item.OnValueDragged = slider.ValueDraggedListener;
                    item.OnDragBegan = slider.DragBeganListener;
                    item.OnDragEnded = slider.DragEndedListener;
                }

                FreehandMenu sub = source.Submenu;
                if (sub != null)
                {
                    if (depth >= MaxDepth) return false;
                    for (int j = 0; j < subs.Count; j++) { if (subs[j].SubmenuId == source.Id) return false; }
                    FreehandMenuSpec ss = MakeSpec(sub, source.Id, item.LabelKey);   // the sub-menu is titled by the label of the item that opens it
                    subs.Add(ss);
                    if (!FillItems(sub, ss, subs, depth + 1)) return false;
                }
            }
            return true;
        }

        // sRGB colour (Unity's Color as the Inspector shows it) -> OKLab (Bjorn Ottosson) -> chroma (0 to about 0.4) and hue (degrees, 0 to 360).
        private static void ChromaHue(Color c, out float chroma, out float hueDegrees)
        {
            float r = SrgbToLinear(Mathf.Clamp01(c.r));
            float g = SrgbToLinear(Mathf.Clamp01(c.g));
            float b = SrgbToLinear(Mathf.Clamp01(c.b));
            float l = Mathf.Pow(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b, 1f / 3f);
            float m = Mathf.Pow(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b, 1f / 3f);
            float s = Mathf.Pow(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b, 1f / 3f);
            float a = 1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s;
            float bb = 0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s;
            chroma = Mathf.Clamp(Mathf.Sqrt(a * a + bb * bb), 0f, 0.4f);
            hueDegrees = chroma < 0.0001f ? 0f : Mathf.Atan2(bb, a) * Mathf.Rad2Deg;
            if (hueDegrees < 0f) hueDegrees += 360f;
        }

        private static float SrgbToLinear(float v)
        {
            return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }

        private static float ClampSlider(FreehandItemSpec item, float value)
        {
            return value > item.SliderMin ? Mathf.Min(value, item.SliderMax) : item.SliderMin;   // (NaN: the minimum)
        }

        private void SendFlags(string menuId, FreehandItemSpec item)
        {
            if (IsRegistered()) s_host.SetItemFlags(this, menuId, item.Id, item);
        }

        // The listener of this type of event on the item with this id (unique within the prop's menus): null when there is none, so no event is raised.
        // Press and Release: never for Unclickable items. HoverStart: not for hidden items. HoverEnd: not checked for hidden (an item hidden while hovered still gets its end).
        private Action<FreehandInteractionEvent> ListenerOf(string id, FreehandInteractionEventType type)
        {
            FreehandItemSpec item = FindById(_root, id);
            for (int i = 0; item == null && i < _subs.Count; i++) item = FindById(_subs[i], id);
            if (item == null) return null;
            FreehandItemFlags f = item.Flags;
            switch (type)
            {
                case FreehandInteractionEventType.Press: return (f & FreehandItemFlags.Unclickable) == 0 ? item.OnPress : null;
                case FreehandInteractionEventType.Release: return (f & FreehandItemFlags.Unclickable) == 0 ? item.OnRelease : null;
                case FreehandInteractionEventType.HoverStart: return (f & (FreehandItemFlags.Hidden | FreehandItemFlags.HiddenButTakesSpace)) == 0 ? item.OnHoverStart : null;
                case FreehandInteractionEventType.ValueChanged: return (f & FreehandItemFlags.Unclickable) == 0 ? item.OnValueChanged : null;
                case FreehandInteractionEventType.ValueDragged: return (f & FreehandItemFlags.Unclickable) == 0 ? item.OnValueDragged : null;
                case FreehandInteractionEventType.DragBegan: return (f & FreehandItemFlags.Unclickable) == 0 ? item.OnDragBegan : null;
                case FreehandInteractionEventType.DragEnded: return item.OnDragEnded;
                default: return item.OnHoverEnd;
            }
        }

        private static FreehandItemSpec FindById(FreehandMenuSpec spec, string id)
        {
            if (spec == null) return null;
            for (int i = 0; i < spec.Items.Length; i++) { if (spec.Items[i].Id == id) return spec.Items[i]; }
            return null;
        }

        // The stored copy of the item (in the root, or in the sub-menu menuId). null when there is no such item.
        private FreehandItemSpec FindStored(string menuId, string itemId)
        {
            FreehandMenuSpec spec = null;
            if (string.IsNullOrEmpty(menuId)) spec = _root;
            else
            {
                for (int i = 0; i < _subs.Count; i++) { if (_subs[i].SubmenuId == menuId) { spec = _subs[i]; break; } }
            }
            if (spec == null) return null;
            for (int i = 0; i < spec.Items.Length; i++)
            {
                if (spec.Items[i].Id == itemId) return spec.Items[i];
            }
            return null;
        }

        // Gives the stored menus to the attached menu, once per menu (AddRoot, and AttachHost when a menu starts or is replaced).
        private void TryRegister()
        {
            if (s_host == null || _registeredWith == s_host || _root == null || InertHere()) return;
            if (!s_host.RegisterRoot(this, _root)) return;
            _registeredWith = s_host;
            for (int i = 0; i < _subs.Count; i++) s_host.RegisterSubmenu(this, _subs[i]);
        }

        // ---- internal: called by the menu (props never call these) ----
        internal void PushInteraction(string id, FreehandHand hand, FreehandInteractionEventType type)
        {
            if (id == null || InertHere() || ListenerOf(id, type) == null) return;
            int next = (_actHead + 1) % QueueSize;
            if (next == _actTail) return;
            _actId[_actHead] = id;
            _actHow[_actHead] = hand;
            _actType[_actHead] = type;
            _actValue[_actHead] = 0f;
            _actHead = next;
        }

        // The player moved a slider during a drag. With WhileDragging the value is applied too.
        internal void PushSliderDrag(string id, FreehandHand hand, float value)
        {
            if (InertHere()) return;
            FreehandItemSpec item = FindSlider(id);
            if (item == null) return;
            PushValue(id, hand, FreehandInteractionEventType.ValueDragged, value);
            if (item.SliderApplyMode != FreehandSliderApplyMode.WhileDragging) return;
            item.SliderValue = value;
            PushValue(id, hand, FreehandInteractionEventType.ValueChanged, value);
        }

        // The player let go of a slider they had moved: the stored menu follows (so that a menu that is reloaded gets the value), and the prop is told.
        internal void PushSliderRelease(string id, FreehandHand hand, float value)
        {
            if (InertHere()) return;
            FreehandItemSpec item = FindSlider(id);
            if (item == null) return;
            item.SliderValue = value;
            PushValue(id, hand, FreehandInteractionEventType.ValueChanged, value);
        }

        private FreehandItemSpec FindSlider(string id)
        {
            FreehandItemSpec item = FindById(_root, id);
            for (int i = 0; item == null && i < _subs.Count; i++) item = FindById(_subs[i], id);
            return item != null && item.HasSlider ? item : null;
        }

        // A value that follows one of the same type and slider in the same drag, not pumped yet, replaces it.
        private void PushValue(string id, FreehandHand hand, FreehandInteractionEventType type, float value)
        {
            if (ListenerOf(id, type) == null) return;
            for (int at = _actHead; at != _actTail;)
            {
                at = (at + QueueSize - 1) % QueueSize;
                if (_actId[at] != id || (_actType[at] != FreehandInteractionEventType.ValueChanged && _actType[at] != FreehandInteractionEventType.ValueDragged)) break;
                if (_actType[at] != type) continue;
                _actHow[at] = hand;
                _actValue[at] = value;
                return;
            }
            int next = (_actHead + 1) % QueueSize;
            if (next == _actTail) return;
            _actId[_actHead] = id;
            _actHow[_actHead] = hand;
            _actType[_actHead] = type;
            _actValue[_actHead] = value;
            _actHead = next;
        }

        internal void PushIconRequest(string name)
        {
            if (name == null || InertHere()) return;
            for (int i = _iconTail; i != _iconHead; i = (i + 1) % QueueSize) { if (_iconQ[i] == name) return; }
            int next = (_iconHead + 1) % QueueSize;
            if (next == _iconTail) return;
            _iconQ[_iconHead] = name;
            _iconHead = next;
        }

        // The menu asks for the texts of keys (labels have no text of their own) for a player whose menu is in the language `lang` and whose "User-content language"
        // is `order` (a FreehandContentLanguage value); answered at once from AddLocalization (see TextFor).
        internal void PushTextRequest(string lang, int order, string[] keys)
        {
            if (s_host == null || keys == null || lang == null || InertHere()) return;
            string[] answer = new string[keys.Length * 3];
            for (int i = 0; i < keys.Length; i++)
            {
                answer[i * 3] = keys[i];
                answer[i * 3 + 1] = TextFor(keys[i], lang, order, out answer[i * 3 + 2]);
            }
            s_host.SetTexts(this, lang, answer);
        }

        // TextFor with the default order: the language, then the fallback language.
        internal string TextIn(string key, string lang)
        {
            return lang == null ? "" : TextFor(key, lang, FreehandContentLanguage.CurrentThenDefault, out _);
        }

        // The text of a key for such a player: the first of the languages of `order` that has one, the fallback language last. `from` is the language of the text.
        // "" when there is no text at all: the menu then shows the key itself.
        internal string TextFor(string key, string lang, int order, out string from)
        {
            string text;
            from = lang;
            if (FreehandContentLanguage.TriesCurrent(order) && (text = OwnText(key, lang)) != null) return text;
            from = "en";
            if (FreehandContentLanguage.TriesEnglish(order) && (text = OwnText(key, from)) != null) return text;
            from = _fallbackLang;
            return OwnText(key, from) ?? "";
        }

        // The text of a key in that language (zh-TW also zh-Hant, zh-HK also zh-Hant-HK and zh-Hant, zh-CN also zh-Hans, es-MX also es), null when the prop has none.
        internal string OwnText(string key, string lang)
        {
            if (key == null || lang == null) return null;
            string t2 = null, t3 = null;
            if (lang == "zh-TW") t2 = "zh-Hant";
            else if (lang == "zh-HK") { t2 = "zh-Hant-HK"; t3 = "zh-Hant"; }
            else if (lang == "zh-CN") t2 = "zh-Hans";
            else if (lang == "es-MX") t2 = "es";
            for (int pass = 0; pass < 3; pass++)
            {
                string want = pass == 0 ? lang : (pass == 1 ? t2 : t3);
                if (want == null) continue;
                Dictionary<string, string> known;
                string text;
                if (_loc.TryGetValue(want, out known) && known.TryGetValue(key, out text)) return text;
            }
            return null;
        }

        // The language set with SetFallbackLanguage: the prop's default.
        internal string FallbackTag() => _fallbackLang;
    }
}
