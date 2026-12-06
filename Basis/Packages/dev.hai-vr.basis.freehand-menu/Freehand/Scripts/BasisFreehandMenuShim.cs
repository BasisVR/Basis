// BasisFreehandMenuShim.cs: the API of the Freehand menu for props, worlds and avatar scripts (documented in SHIM.md at the root of the package): the public types and the
// public members of BasisFreehandMenuShim. Everything else (what the menu calls, the internal types, how the shim works) is in BasisFreehandMenuShim_Internal.cs.
using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Cilbox;
using HVR.Freehand.Internal;
using UnityEngine;

namespace HVR.Freehand
{
    /// <summary>Behaviour and visibility of a <see cref="FreehandItem"/>. Combine with <c>|</c>.</summary>
    /// <remarks>Events are not asked for with flags: add a listener to the item (<see cref="FreehandItem.OnPress"/> and the others).</remarks>
    [Flags]
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandItemFlags
    {
        /// <summary>No flag.</summary>
        None = 0,
        /// <summary>The item opens the nested sub-menu whose id is the item's id. Implied by <see cref="FreehandItem.Submenu"/>.</summary>
        Submenu = 1,
        /// <summary>The item cannot be clicked: no sound, no Press or Release events, it does not grow on hover. It still changes colour on hover and can raise hover events. Use it to display information.</summary>
        Unclickable = 2,
        /// <summary>In the <see cref="FreehandLayout.Settings"/> layout, the label is centred on the item's place (no label / value split).</summary>
        Centered = 4,
        /// <summary>The <see cref="FreehandItem.ValueRaw"/> is written smaller, in italic, below the label.</summary>
        ValueIsCaption = 8,
        /// <summary>The item does not exist for now: it is not drawn and takes no place.</summary>
        Hidden = 16,
        /// <summary>The item is not drawn and not clickable, but keeps its place.</summary>
        HiddenButTakesSpace = 32,
        /// <summary>Shown only when the menu is used with the left hand in VR.</summary>
        LeftHandOnly = 64,
        /// <summary>Shown only when the menu is used with the right hand in VR.</summary>
        RightHandOnly = 128,
        /// <summary>Shown only when no hand is used for the menu (desktop mode).</summary>
        /// <remarks><see cref="LeftHandOnly"/>, <see cref="RightHandOnly"/> and <see cref="NonHandOnly"/> may be combined. With none of them, the item is shown everywhere.</remarks>
        NonHandOnly = 256,
        /// <summary>Clicking the item closes the menu of that hand when the button that clicked it is released (the trigger / left mouse button; the menu reopens on the same page). Use it for an item that leaves the menu to something else, such as a keyboard. Has no effect on an <see cref="Unclickable"/> item or on an item that opens a sub-menu. (With the hold-and-release of the thumbstick, the menu closes after any click anyway.)</summary>
        CloseMenuOnRelease = 8192,
        /// <summary>The icon (<see cref="FreehandItem.Icon"/>) is always on the left of the label, wherever the item is.</summary>
        /// <remarks>Without <see cref="IconLeftSide"/> or <see cref="IconRightSide"/>, the icon is on the right of the label for the items on the left of &lt; Back in the <see cref="FreehandLayout.Cardinal"/> and radial layouts, and for the Left column of <see cref="FreehandLayout.CenterAndSides"/>; on the left everywhere else. With both, <see cref="IconRightSide"/> wins.</remarks>
        IconLeftSide = 16384,
        /// <summary>The icon (<see cref="FreehandItem.Icon"/>) is always on the right of the label, wherever the item is.</summary>
        IconRightSide = 32768,
        // (512 was EmitPress, 1024 EmitRelease, 2048 EmitHoverStart, 4096 EmitHoverEnd: removed, events are asked for by adding a listener to the FreehandItem. Not reused.)
    }

    /// <summary>Flags of a root menu or a sub-menu. Combine with <c>|</c>.</summary>
    [Flags]
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandMenuFlags
    {
        /// <summary>No flag.</summary>
        None = 0,
        /// <summary>Reserved: has no effect. (It was Flip, when a menu could be mirrored for the left hand; menus are never mirrored now.)</summary>
        Reserved0 = 1,
        /// <summary>The old name of <see cref="Reserved0"/>: has no effect. Kept so that props written before the rename still compile.</summary>
        [Obsolete("Has no effect: menus are never mirrored for the left hand. Remove it (it is now Reserved0).")]
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        Flip = Reserved0
    }

    /// <summary>Where a menu's items go relative to &lt; Back.</summary>
    /// <remarks><see cref="FreehandPositionHint.Up"/> only affects the <see cref="FreehandLayout.Vertical"/> and <see cref="FreehandLayout.Settings"/> layouts; the other layouts ignore it.</remarks>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandPositionHint
    {
        /// <summary>The usual place.</summary>
        Default = 0,
        /// <summary>With <see cref="FreehandLayout.Vertical"/> or <see cref="FreehandLayout.Settings"/>, the column goes up from &lt; Back instead of down.</summary>
        Up
    }

    /// <summary>How the items of a <see cref="FreehandMenu"/> are arranged.</summary>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandLayout
    {
        /// <summary>A column under &lt; Back. This is the default.</summary>
        Vertical = 0,
        /// <summary>Rows: the label is right-aligned left of the middle, the <see cref="FreehandItem.ValueRaw"/> is left-aligned right of it.</summary>
        Settings,
        /// <summary>A row.</summary>
        Horizontal,
        /// <summary>The first item is north, then clockwise. &lt; Back is in the middle.</summary>
        RadialClockwise,
        /// <summary>North, east, south, west. With more than 4 items, the layout is radial.</summary>
        Cardinal,
        /// <summary>A ring with four lists chosen by <see cref="FreehandItem.List"/>: Up (top) and Down (bottom) read left to right, Left and Right fill the sides top to bottom.</summary>
        RadialUpDown,
        /// <summary>&lt; Back is in the middle; the Up row is above, the Down row below, the Left column (right-aligned texts) and the Right column (left-aligned) are on the sides. Lists are chosen by <see cref="FreehandItem.List"/>.</summary>
        CenterAndSides
    }

    // The list an item belongs to in the "updown" and "sides" layouts (exclusive, so not a flag).
    /// <summary>A hand of the player.</summary>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandHand
    {
        /// <summary>The left hand (VR).</summary>
        LeftHand,
        /// <summary>The right hand (VR).</summary>
        RightHand,
        /// <summary>The desktop menu, which has no hand. In VR it stands for the right hand.</summary>
        NonHand
    }

    /// <summary>What happened to an item of the menu.</summary>
    /// <remarks>Only the events that the item has a listener for are raised: <see cref="FreehandItem.OnPress"/>, <see cref="FreehandItem.OnRelease"/>, <see cref="FreehandItem.OnHoverStart"/>, <see cref="FreehandItem.OnHoverEnd"/>.</remarks>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandInteractionEventType
    {
        /// <summary>The item was clicked: trigger / left mouse button, or the hold-and-release of the thumbstick (R on desktop). Items that open a sub-menu too. Never for <see cref="FreehandItemFlags.Unclickable"/> items.</summary>
        Press,
        /// <summary>The button that pressed the item went up, or the menu of that hand closed first while it was held (VR). Never for <see cref="FreehandItemFlags.Unclickable"/> items.</summary>
        Release,
        /// <summary>The item started being hovered, however (aim, pointer, thumbstick). Hidden items are never hovered; unclickable items can be.</summary>
        HoverStart,
        /// <summary>The item stopped being hovered: the aim left it, the menu closed, or the menu went back or opened another page or sub-menu.</summary>
        HoverEnd,
        /// <summary>The value of the slider of an item with a <see cref="FreehandItem.Slider"/> was applied: the player let go of it (and also during the drag with <see cref="FreehandSliderApplyMode.WhileDragging"/>). The value is <see cref="FreehandInteractionEvent.Value"/>. Never for <see cref="BasisFreehandMenuShim.SetSliderValue"/>.</summary>
        ValueChanged,
        /// <summary>The player moved the slider during a drag, whatever its <see cref="FreehandSlider.ApplyMode"/> is. The value is <see cref="FreehandInteractionEvent.Value"/>.</summary>
        ValueDragged,
        /// <summary>The player took the slider.</summary>
        DragBegan,
        /// <summary>The player let go of the slider, after the <see cref="ValueChanged"/> of the release.</summary>
        DragEnded
    }

    /// <summary>When <see cref="FreehandSlider.OnValueChanged"/> is raised (like <c>PanelSlider.ApplyModes</c> of the Basis UI).</summary>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandSliderApplyMode
    {
        /// <summary>When the player lets go of the slider.</summary>
        OnRelease,
        /// <summary>Also while the player drags it, and again when they let go.</summary>
        WhileDragging
    }

    /// <summary>An interaction with an item of the prop's menu, given to the item's listeners by <see cref="BasisFreehandMenuShim.PumpEvents"/>.</summary>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar, AllFields = true)]
    public struct FreehandInteractionEvent
    {
        /// <summary>The <see cref="FreehandItem.Id"/> of the item.</summary>
        public string Id;
        /// <summary>The hand that interacted (<see cref="FreehandHand.NonHand"/> on desktop).</summary>
        public FreehandHand Hand;
        /// <summary>What happened.</summary>
        public FreehandInteractionEventType EventType;
        /// <summary>With <see cref="FreehandInteractionEventType.ValueChanged"/> and <see cref="FreehandInteractionEventType.ValueDragged"/>: the value of the slider, between its <see cref="FreehandSlider.Min"/> and <see cref="FreehandSlider.Max"/>. Otherwise 0.</summary>
        public float Value;
    }

    /// <summary>Makes an item open a slider (see <see cref="FreehandItem.Slider"/>).</summary>
    /// <remarks>While the item has no <see cref="FreehandItem.ValueRaw"/> and no <see cref="FreehandItem.ValueKey"/>, the menu shows the position of the slider as a percentage, and the player's "Snap sliders" setting applies. Give a value text to show something else (metres, degrees...) and update it when the value changes.</remarks>
    /// <example><code>item.Slider = new FreehandSlider(0f, 2f, 1f);</code></example>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar, AllFields = true)]
    public partial class FreehandSlider
    {
        /// <summary>The value at the left end of the slider. Default 0.</summary>
        public float Min;
        /// <summary>The value at the right end of the slider. Must be greater than <see cref="Min"/>. Default 1.</summary>
        public float Max = 1f;
        /// <summary>The current value, kept between <see cref="Min"/> and <see cref="Max"/>.</summary>
        public float Value;
        /// <summary>When <see cref="FreehandSlider.OnValueChanged"/> is raised. Default <see cref="FreehandSliderApplyMode.OnRelease"/>.</summary>
        public FreehandSliderApplyMode ApplyMode;

        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> with the value of the slider when the player lets go of it, and also during the drag with <see cref="FreehandSliderApplyMode.WhileDragging"/>.</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnValueChanged;
        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the player moves the slider during a drag, in either <see cref="FreehandSliderApplyMode"/>. Several moves between two calls of PumpEvents give one event.</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnValueDragged;
        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the player takes the slider.</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnDragBegan;
        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the player lets go of the slider (or its page is left), after <see cref="OnValueChanged"/>.</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnDragEnded;

        /// <summary>A slider from 0 to 1, at 0.</summary>
        public FreehandSlider() { }

        /// <summary>A slider with its range and value.</summary>
        /// <param name="min">The <see cref="Min"/>.</param>
        /// <param name="max">The <see cref="Max"/>.</param>
        /// <param name="value">The <see cref="Value"/>.</param>
        public FreehandSlider(float min, float max, float value) { Min = min; Max = max; Value = value; }
    }

    /// <summary>The list an item belongs to in the <see cref="FreehandLayout.RadialUpDown"/> and <see cref="FreehandLayout.CenterAndSides"/> layouts (exclusive, so not a flag).</summary>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public enum FreehandItemList
    {
        /// <summary>No list chosen.</summary>
        Default = 0,
        /// <summary>The row above (read left to right).</summary>
        Up,
        /// <summary>The row below (read left to right).</summary>
        Down,
        /// <summary>The column on the left (top to bottom).</summary>
        Left,
        /// <summary>The column on the right (top to bottom).</summary>
        Right
    }

    /// <summary>An icon of an item: a Google Fonts Material Icons identifier, or a Material Icons code point.</summary>
    /// <remarks>The default value means no icon. An unknown name shows no icon (and is logged once). Icons do not count in the 256 characters limit.</remarks>
    /// <example><code>item.Icon = FreehandIconRef.FromName("settings");</code></example>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public partial struct FreehandIconRef
    {
        /// <summary>Whether this icon refers to something (false for the default value).</summary>
        public bool IsSet { get { return !string.IsNullOrEmpty(Name) || CodePoint > 0; } }
        /// <summary>An icon from its Material Icons identifier: lowercase with underscores, as on fonts.google.com/icons, such as <c>"arrow_back"</c> or <c>"play_arrow"</c>.</summary>
        /// <param name="materialIconName">The identifier of the icon.</param>
        public static FreehandIconRef FromName(string materialIconName) { FreehandIconRef r = default(FreehandIconRef); r.Name = materialIconName; return r; }
        /// <summary>An icon from its Material Icons code point, such as <c>0xe8b8</c>.</summary>
        /// <param name="codePoint">The code point of the icon in the Material Icons font.</param>
        public static FreehandIconRef FromCodePoint(int codePoint) { FreehandIconRef r = default(FreehandIconRef); r.CodePoint = codePoint; return r; }
    }

    /// <summary>One item of a menu.</summary>
    /// <remarks>Only <see cref="Id"/> is required (it is the constructor argument); everything else is optional. The label text itself comes from <see cref="BasisFreehandMenuShim.AddLocalization(string, Dictionary{string, string})"/>.</remarks>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar, AllFields = true)]
    public partial class FreehandItem
    {
        /// <summary>Identifies the item within the prop's menus: it is what events carry and what the <c>Set*</c> functions address. For an item with a <see cref="Submenu"/>, it is also the id of that sub-menu. Unique within the prop's menus, never empty.</summary>
        public string Id;
        /// <summary>Optional. The lookup name of the label, up to 256 characters. <c>null</c> means <see cref="Id"/> is the key. Never an empty string.</summary>
        public string LocalizationKey;
        /// <summary>Optional. A raw label: shown as it is, in every language, instead of the text of <see cref="LocalizationKey"/> (for text that is not a translation, such as a time or a name). The empty string means the label is the text of the key. Change it later with <see cref="BasisFreehandMenuShim.SetLabelRaw"/> (and <see cref="BasisFreehandMenuShim.SetLabelKey"/> goes back to a key).</summary>
        public string LabelRaw = "";
        /// <summary>Optional. The value as a raw text: shown as it is, in every language (a number, a name, what the player typed). Shown by the <see cref="FreehandLayout.Settings"/> layout, or as a caption with <see cref="FreehandItemFlags.ValueIsCaption"/>. Change it later with <see cref="BasisFreehandMenuShim.SetValueRaw"/>.</summary>
        public string ValueRaw = "";
        /// <summary>Optional. The value as a localization key (its texts come from <see cref="BasisFreehandMenuShim.AddLocalization(string, Dictionary{string, string})"/>), so that each player reads it in their language. When it is not empty it is used instead of <see cref="ValueRaw"/>. Change it later with <see cref="BasisFreehandMenuShim.SetValueKey"/>.</summary>
        public string ValueKey = "";
        /// <summary>Optional. Behaviour and visibility of the item.</summary>
        public FreehandItemFlags Flags;
        /// <summary>Optional. The list this item belongs to in the <see cref="FreehandLayout.RadialUpDown"/> and <see cref="FreehandLayout.CenterAndSides"/> layouts.</summary>
        public FreehandItemList List;
        /// <summary>Optional. An icon shown before the label.</summary>
        public FreehandIconRef Icon;
        /// <summary>Optional. A name of your choice: the item becomes a large square picture with no text, and the menu asks for the picture with that name (see <see cref="BasisFreehandMenuShim.OnIconRequested"/>).</summary>
        public string CustomIcon = "";
        /// <summary>Optional. The nested sub-menu this item opens (up to 5 levels). The item's <see cref="Id"/> identifies the sub-menu, and the item's label titles it. Implies <see cref="FreehandItemFlags.Submenu"/>.</summary>
        public FreehandMenu Submenu;
        /// <summary>Optional. The item opens a slider, titled by the item's label; its listeners are those of the <see cref="FreehandSlider"/>. Ignored on an item with a <see cref="Submenu"/>.</summary>
        public FreehandSlider Slider;

        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the item is clicked (never for <see cref="FreehandItemFlags.Unclickable"/> items).</summary>
        /// <remarks>An event is only raised when its listener exists: without <c>OnPress</c>, clicking the item tells the prop nothing. Listeners are copied by <see cref="BasisFreehandMenuShim.AddRoot"/> like the rest of the item: add them before <c>AddRoot</c>.</remarks>
        public event Action<FreehandInteractionEvent> OnPress;
        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the button that pressed the item goes up (never for <see cref="FreehandItemFlags.Unclickable"/> items).</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnRelease;
        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the item starts being hovered. Unclickable items can be hovered; hidden items cannot.</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnHoverStart;
        /// <summary>Optional. Called by <see cref="BasisFreehandMenuShim.PumpEvents"/> when the item stops being hovered.</summary>
        /// <remarks>Add the listener before <see cref="BasisFreehandMenuShim.AddRoot"/>.</remarks>
        public event Action<FreehandInteractionEvent> OnHoverEnd;

        /// <summary>Creates an item.</summary>
        /// <param name="id">The unique, non-empty <see cref="Id"/> of the item.</param>
        /// <param name="localizationKey">The <see cref="LocalizationKey"/>, or <c>null</c> to use the id.</param>
        /// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="localizationKey"/> is an empty string.</exception>
        public FreehandItem(string id, string localizationKey = null)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("The id of a FreehandItem must not be empty", "id");
            if (localizationKey != null && localizationKey.Length == 0) throw new ArgumentException("The localizationKey of a FreehandItem is null or not empty", "localizationKey");
            Id = id;
            LocalizationKey = localizationKey;
        }

        /// <summary>Creates an item with its <see cref="OnPress"/> listener.</summary>
        /// <param name="id">The unique, non-empty <see cref="Id"/> of the item.</param>
        /// <param name="onPress">The first <see cref="OnPress"/> listener.</param>
        /// <exception cref="ArgumentException"><paramref name="id"/> is empty.</exception>
        public FreehandItem(string id, Action<FreehandInteractionEvent> onPress) : this(id)
        {
            OnPress += onPress;
        }

        /// <summary>Creates an item with a <see cref="LocalizationKey"/> and its <see cref="OnPress"/> listener.</summary>
        /// <param name="id">The unique, non-empty <see cref="Id"/> of the item.</param>
        /// <param name="localizationKey">The <see cref="LocalizationKey"/>, or <c>null</c> to use the id.</param>
        /// <param name="onPress">The first <see cref="OnPress"/> listener.</param>
        /// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="localizationKey"/> is an empty string.</exception>
        public FreehandItem(string id, string localizationKey, Action<FreehandInteractionEvent> onPress) : this(id, localizationKey)
        {
            OnPress += onPress;
        }
    }

    /// <summary>A menu: the root menu of a prop (held by a <see cref="FreehandRootMenu"/>) or a sub-menu (held by <see cref="FreehandItem.Submenu"/>).</summary>
    /// <remarks>A sub-menu is identified, and titled, by the item that opens it: the item's <see cref="FreehandItem.Id"/> and label.</remarks>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar, AllFields = true)]
    public class FreehandMenu
    {
        /// <summary>Optional. How the items are arranged. Default <see cref="FreehandLayout.Vertical"/>.</summary>
        public FreehandLayout Layout;
        /// <summary>Optional. With <see cref="FreehandLayout.Vertical"/> or <see cref="FreehandLayout.Settings"/>, <see cref="FreehandPositionHint.Up"/> makes the column go up from &lt; Back.</summary>
        public FreehandPositionHint PositionHint = FreehandPositionHint.Default;
        /// <summary>Optional. Flags of this menu.</summary>
        public FreehandMenuFlags Flags;
        /// <summary>Optional. The items of this menu, up to 16.</summary>
        public List<FreehandItem> Items = new List<FreehandItem>();
    }

    /// <summary>The root of a prop, given to <see cref="BasisFreehandMenuShim.AddRoot"/>: its <see cref="FreehandMenu"/>, with what only a root has.</summary>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar, AllFields = true)]
    public class FreehandRootMenu
    {
        /// <summary>A fixed UUID of the prop, never changed between versions, not empty and not the Nil UUID. With <see cref="Id"/>, it identifies the bookmarks.</summary>
        public string PropUuid;
        /// <summary>The menuId: the stable identity of this menu in its prop, used to remember bookmarks. Mandatory and not empty (<see cref="BasisFreehandMenuShim.AddRoot"/> refuses otherwise); never change it between versions.</summary>
        public string Id;
        /// <summary>Mandatory. The lookup name of the menu's title: not null, not empty.</summary>
        public string LocalizationKey;
        /// <summary>The prop's root menu. Its sub-menus are held by its items.</summary>
        public FreehandMenu Menu;
        /// <summary>Optional. <c>false</c> (default): the menu uses its own hover colour. <c>true</c>: it uses <see cref="ThemeColor"/>.</summary>
        public bool HasThemeColor;
        /// <summary>Optional. The hover colour (sRGB), used when <see cref="HasThemeColor"/> is true. Only its chroma and hue are used: the menu picks the lightness. A grey gives a neutral hover.</summary>
        public Color ThemeColor;
        /// <summary>Optional. While the player aims at this menu, the menu draws a line to the world position of this <see cref="Transform"/>. The menu reads the position itself, only when it draws that line, so a moving object needs no update calls. <c>null</c>: no line. If the Transform is destroyed, the line disappears.</summary>
        public Transform Anchor;

        /// <summary>Creates the root of a prop.</summary>
        /// <param name="propUuid">The <see cref="PropUuid"/>.</param>
        /// <param name="id">The <see cref="Id"/> (menuId).</param>
        /// <param name="localizationKey">The <see cref="LocalizationKey"/> of the title.</param>
        /// <param name="menu">The root <see cref="Menu"/>.</param>
        /// <exception cref="ArgumentException"><paramref name="localizationKey"/> is null or empty.</exception>
        public FreehandRootMenu(string propUuid, string id, string localizationKey, FreehandMenu menu)
        {
            if (string.IsNullOrEmpty(localizationKey)) throw new ArgumentException("The localizationKey of a FreehandRootMenu is mandatory: not null and not empty", "localizationKey");
            PropUuid = propUuid;
            Id = id;
            LocalizationKey = localizationKey;
            Menu = menu;
        }
    }

    /// <summary>How a prop gives its menus to the Freehand menu, and receives what the player does with them.</summary>
    /// <remarks>Create one, give the menus with <see cref="AddRoot"/>, add the texts with <see cref="AddLocalization(string, Dictionary{string, string})"/>, call <see cref="PumpEvents"/> every frame and <see cref="Stop"/> when the prop goes away. Main thread only. See SHIM.md at the root of the package.</remarks>
    [BasisCilboxAllow(BasisCilboxBoxes.World | BasisCilboxBoxes.Prop | BasisCilboxBoxes.Avatar)]
    public partial class BasisFreehandMenuShim
    {
        /// <summary>Creates the shim of a prop.</summary>
        /// <param name="owner">The prop's <see cref="MonoBehaviour"/>. The menu forgets the prop when this object is destroyed.</param>
        public BasisFreehandMenuShim(MonoBehaviour owner) { _owner = owner; }

        /// <summary>The menu forgets the prop, and so does the shim: its menus, the events not pumped yet and the picture requests are dropped, so a menu that appears later gets nothing from it. Translations are kept. <see cref="AddRoot"/> brings the prop back.</summary>
        public void Stop()
        {
            if (IsRegistered()) s_host.Unregister(this);
            s_live.Remove(this);
            _registeredWith = null;
            _root = null;
            _subs = new List<FreehandMenuSpec>();
            _actHead = _actTail = 0;
            _iconHead = _iconTail = 0;
        }

        /// <summary>The prop's default language: the texts fall back to it when a key has no text in the languages the player asked for (the player's "User-content language" setting). Default <c>"en"</c>.</summary>
        /// <param name="lang">A language tag, as for <see cref="AddLocalization(string, Dictionary{string, string})"/>.</param>
        public void SetFallbackLanguage(string lang)
        {
            if (string.IsNullOrEmpty(lang) || lang == _fallbackLang) return;
            _fallbackLang = lang;
            if (IsRegistered()) s_host.LocalizationChanged(this);
        }

        /// <summary>Adds the translations of one language: localization key to text.</summary>
        /// <remarks>Can be called at any time, and several times for a language: keys already known are replaced, the others are kept. Which language a player reads is their "User-content language" setting (their menu's language, then English or not, then the fallback language); a key with no text in any of them is shown as the key itself.</remarks>
        /// <param name="lang">One of <c>en ja ko zh-TW zh-CN es es-MX de fr it pt nl ru ar ur hi bn</c> (the languages of the Basis Framework; <c>zh-HK</c> is also accepted). <c>zh-Hant</c> also counts for zh-TW and zh-HK, <c>zh-Hans</c> for zh-CN, <c>es</c> for es-MX.</param>
        /// <param name="texts">Localization key to text, up to 256 characters each.</param>
        /// <example><code>shim.AddLocalization("ja", new Dictionary&lt;string, string&gt; { { "hand.force", "手の力" } });</code></example>
        public void AddLocalization(string lang, Dictionary<string, string> texts)
        {
            if (lang == null || texts == null) return;
            Dictionary<string, string> known;
            if (!_loc.TryGetValue(lang, out known)) { known = new Dictionary<string, string>(); _loc[lang] = known; }
            foreach (KeyValuePair<string, string> kv in texts) known[kv.Key] = kv.Value;
            if (IsRegistered()) s_host.LocalizationChanged(this);   // the menu asks again for the texts it shows
        }

        /// <summary>The same, from JSON text: one flat object of localization key to text, such as <c>{ "hand.force": "手の力", "hand.reach": "Reach" }</c>.</summary>
        /// <param name="lang">The language, as for the dictionary overload.</param>
        /// <param name="json">The JSON text. Only string values are accepted.</param>
        /// <returns><c>false</c>, changing nothing, when the text is null or is not such an object (a warning says why); otherwise <c>true</c>.</returns>
        public bool AddLocalization(string lang, string json)
        {
            if (lang == null) return false;
            Dictionary<string, string> texts;
            string error;
            if (!TryParseFlatJson(json, out texts, out error)) { BasisDebug.LogWarning("[Freehand] AddLocalization(" + lang + "): " + error, BasisDebug.LogTag.Props); return false; }
            AddLocalization(lang, texts);
            return true;
        }

        /// <summary>The same, from a <see cref="TextAsset"/> holding that JSON (a .json file of the project).</summary>
        /// <param name="lang">The language, as for the dictionary overload.</param>
        /// <param name="jsonAsset">The JSON file.</param>
        /// <returns><c>false</c>, changing nothing, when the asset is null or invalid; otherwise <c>true</c>.</returns>
        public bool AddLocalization(string lang, TextAsset jsonAsset)
        {
            if (jsonAsset == null) return false;
            return AddLocalization(lang, jsonAsset.text);
        }

        /// <summary>Adds several languages at once from one JSON object whose keys are the languages: <c>{ "en": { "key": "text" }, "ja": { ... } }</c>. Each value is a flat object, as for <see cref="AddLocalization(string, string)"/>.</summary>
        /// <param name="jsonKeyedByLang">The JSON text.</param>
        /// <returns><c>false</c>, adding nothing and logging a warning, when the JSON is not valid; otherwise <c>true</c>.</returns>
        public bool AddLocalizations(string jsonKeyedByLang)
        {
            Dictionary<string, Dictionary<string, string>> all;
            string error;
            if (!TryParseLocalizationsJson(jsonKeyedByLang, out all, out error)) { BasisDebug.LogWarning("[Freehand] AddLocalizations: " + error, BasisDebug.LogTag.Props); return false; }
            foreach (KeyValuePair<string, Dictionary<string, string>> one in all) AddLocalization(one.Key, one.Value);
            return true;
        }

        /// <summary>The same, from a <see cref="TextAsset"/> (a .json file of the project).</summary>
        /// <param name="jsonAssetKeyedByLang">The JSON file.</param>
        /// <returns><c>false</c>, adding nothing, when the asset is null or invalid; otherwise <c>true</c>.</returns>
        public bool AddLocalizations(TextAsset jsonAssetKeyedByLang)
        {
            if (jsonAssetKeyedByLang == null) return false;
            return AddLocalizations(jsonAssetKeyedByLang.text);
        }

        // ---- giving the menus ----

        /// <summary>Gives the prop's menu, with all its sub-menus (held by the items). It <b>replaces</b> the previous root menu and all previous sub-menus of this prop: call it again with a new <see cref="FreehandRootMenu"/> to change the menus (also to change the theme colour or the anchor). For single items, use the <c>Set*</c> functions.</summary>
        /// <remarks>The root is copied, listeners included: changing it afterwards changes nothing. If the Freehand menu appears later or is replaced, the shim gives it the menus by itself.</remarks>
        /// <param name="rootMenu">The prop's root. <see cref="FreehandRootMenu.PropUuid"/> and <see cref="FreehandRootMenu.Id"/> are the stable identity of the menu (bookmarks are remembered by them): never change them between versions.</param>
        /// <returns><c>false</c>, changing nothing, when the tree is not valid: a null menu, more than 16 items in a menu, more than 32 sub-menus, more than 5 levels, an empty PropUuid, an empty root Id, a null or empty root localization key, an item with an empty Id, an empty (not null) item localization key, or a repeated sub-menu Id, a slider whose Max is not greater than its Min (or is not a finite number). Otherwise <c>true</c>.</returns>
        /// <exception cref="ArgumentException"><see cref="FreehandRootMenu.PropUuid"/> is the Nil UUID (00000000-0000-0000-0000-000000000000): generate a UUID of your own.</exception>
        public bool AddRoot(FreehandRootMenu rootMenu)
        {
            if (rootMenu == null) return false;
            FreehandMenu menu = rootMenu.Menu;
            string propUuid = rootMenu.PropUuid;
            bool hasTheme = rootMenu.HasThemeColor;
            float chroma = 0f, hue = 0f;   // irrelevant without a theme colour
            if (hasTheme) ChromaHue(rootMenu.ThemeColor, out chroma, out hue);
            Transform anchor = rootMenu.Anchor;
            Guid parsed;
            if (!string.IsNullOrEmpty(propUuid) && Guid.TryParse(propUuid, out parsed) && parsed == Guid.Empty)
                throw new ArgumentException("The Nil UUID (00000000-0000-0000-0000-000000000000) is not allowed: generate a UUID for your prop.", "PropUuid");
            if (menu == null || string.IsNullOrEmpty(propUuid) || string.IsNullOrEmpty(rootMenu.Id) || string.IsNullOrEmpty(rootMenu.LocalizationKey)) return false;
            List<FreehandMenuSpec> subs = new List<FreehandMenuSpec>();
            FreehandMenuSpec root = MakeSpec(menu, null, rootMenu.LocalizationKey);
            root.Uuid = propUuid;
            root.MenuId = rootMenu.Id;
            root.HasTheme = hasTheme;
            root.Chroma = chroma;
            root.Hue = hue;
            root.Anchor = anchor;
            if (!FillItems(menu, root, subs, 1)) return false;
            if (subs.Count > MaxSubmenus) return false;

            // The sub-menus the previous tree had and this one has not go away at the menu (registering the root does not touch sub-menus).
            if (IsRegistered())
            {
                for (int i = 0; i < _subs.Count; i++)
                {
                    bool kept = false;
                    for (int j = 0; j < subs.Count; j++) { if (subs[j].SubmenuId == _subs[i].SubmenuId) { kept = true; break; } }
                    if (!kept) s_host.RemoveSubmenu(this, _subs[i].SubmenuId);
                }
            }
            _root = root;
            _subs = subs;
            if (!s_live.Contains(this)) { ForgetDeadShims(); s_live.Add(this); }   // (a menu that attaches later, or replaces this one, gets the menus without the prop doing anything)
            if (IsRegistered())
            {
                s_host.RegisterRoot(this, _root);
                for (int i = 0; i < _subs.Count; i++) s_host.RegisterSubmenu(this, _subs[i]);
            }
            else TryRegister();   // the Freehand menu exists before props do: the menus are given at once
            return true;
        }

        /// <summary>Changes the value of an item to a raw text: it is shown as it is, in every language, without rebuilding the page.</summary>
        /// <remarks>Use it for text that is not a translation (a number, a name, what the player typed); other players' copies of your menu show the same text. For a value that has translations, use <see cref="SetValueKey"/>. Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="text">The new value; <c>null</c> counts as empty.</param>
        public void SetValueRaw(string menuId, string itemId, string text)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.Value = text ?? "";
            item.ValueKey = "";
            if (IsRegistered()) s_host.SetItemValueRaw(this, menuId, itemId, item.Value);
        }

        /// <summary>Changes the value of an item to a localization key: the text of the key comes from <see cref="AddLocalization(string, Dictionary{string, string})"/>, so each player reads it in their language (also on other players' copies of your menu).</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="localizationKey">The key of the value, up to 64 characters; <c>null</c> or empty clears the value.</param>
        public void SetValueKey(string menuId, string itemId, string localizationKey)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.ValueKey = localizationKey ?? "";
            if (item.ValueKey.Length == 0) item.Value = "";   // (no key and no text: the value is empty)
            if (IsRegistered())
            {
                if (item.ValueKey.Length == 0) s_host.SetItemValueRaw(this, menuId, itemId, "");
                else s_host.SetItemValueKey(this, menuId, itemId, item.ValueKey);
            }
        }

        /// <summary>Moves the slider of an item (see <see cref="FreehandItem.Slider"/>), without raising <see cref="FreehandSlider.OnValueChanged"/>.</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item, or one without a slider, is skipped. While the player drags that slider, the player's value wins.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="value">The new value, kept between the slider's <see cref="FreehandSlider.Min"/> and <see cref="FreehandSlider.Max"/>.</param>
        public void SetSliderValue(string menuId, string itemId, float value)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null || !item.HasSlider) return;
            item.SliderValue = ClampSlider(item, value);
            if (IsRegistered()) s_host.SetItemSliderValue(this, menuId, itemId, item.SliderValue);
        }

        /// <summary>Gives the item another label: the texts of the new key come from <see cref="AddLocalization(string, Dictionary{string, string})"/>.</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="localizationKey">The new key; <c>null</c> or empty goes back to the item's id.</param>
        public void SetLabelKey(string menuId, string itemId, string localizationKey)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.LabelKey = string.IsNullOrEmpty(localizationKey) ? item.Id : localizationKey;
            item.LabelRaw = "";
            if (IsRegistered()) s_host.SetItemLabel(this, menuId, itemId, item.LabelKey);
        }

        /// <summary>Gives the item a raw label: it is shown as it is, in every language, instead of the text of a key.</summary>
        /// <remarks>Use it for text that is not a translation, such as the time. Other players' copies of your menu show the same text. <see cref="SetLabelKey"/> goes back to a key. Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="text">The new label; <c>null</c> or empty goes back to the label's key.</param>
        public void SetLabelRaw(string menuId, string itemId, string text)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.LabelRaw = text ?? "";
            if (IsRegistered()) s_host.SetItemLabelRaw(this, menuId, itemId, item.LabelRaw);
        }

        /// <summary>Replaces the flags of the item. Its icons are kept, and an item that opens a sub-menu keeps doing so.</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="flags">The new <see cref="FreehandItemFlags"/>.</param>
        /// <param name="list">The new <see cref="FreehandItem.List"/>.</param>
        public void SetFlags(string menuId, string itemId, FreehandItemFlags flags, FreehandItemList list = FreehandItemList.Default)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.Flags = flags | (item.Flags & FreehandItemFlags.Submenu);   // an item that opens a sub-menu keeps doing so
            item.List = list;
            SendFlags(menuId, item);
        }

        /// <summary>Changes the icon of an item. The default <see cref="FreehandIconRef"/> removes it. The other flags of the item are kept.</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="icon">The new icon.</param>
        public void SetIcon(string menuId, string itemId, FreehandIconRef icon)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.Icon = icon;
            SendFlags(menuId, item);
        }

        /// <summary>Changes the custom icon name of an item (see <see cref="FreehandItem.CustomIcon"/>). The empty string removes it.</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        /// <param name="name">The name the menu will ask the picture for.</param>
        public void SetCustomIcon(string menuId, string itemId, string name)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.CustomIcon = name ?? "";
            SendFlags(menuId, item);
        }

        /// <summary>Removes both the icon and the custom icon of an item.</summary>
        /// <remarks>Like all the setters, it also changes the stored menu, so it works before registration and survives a reload of the Freehand menu. An unknown item is skipped.</remarks>
        /// <param name="menuId">The empty string for the root menu, otherwise the <see cref="FreehandItem.Id"/> of the item that opens the sub-menu.</param>
        /// <param name="itemId">The <see cref="FreehandItem.Id"/> of the item.</param>
        public void ClearIcons(string menuId, string itemId)
        {
            FreehandItemSpec item = FindStored(menuId, itemId);
            if (item == null) return;
            item.Icon = default(FreehandIconRef);
            item.CustomIcon = "";
            SendFlags(menuId, item);
        }

        /// <summary>Calls the listeners (<see cref="FreehandItem.OnPress"/>, <see cref="FreehandItem.OnRelease"/>, <see cref="FreehandItem.OnHoverStart"/>, <see cref="FreehandItem.OnHoverEnd"/>) for the interactions that happened since the last call, in order. Call it every frame, from <c>Update</c>.</summary>
        /// <remarks>Events of items with no listener for them were never queued. A listener may call any function of the shim (<c>Set*</c>, <see cref="AddRoot"/>, <see cref="Stop"/>...); an event of an item that is gone by then is dropped. The queue holds 64 entries: when full, new events are dropped. An exception thrown by a listener goes to the caller of <c>PumpEvents</c>; the events after it stay queued for the next call.</remarks>
        public void PumpEvents()
        {
            if (InertHere())   // an avatar the local player does not wear: nothing is raised, nothing waits
            {
                _actHead = _actTail = 0;
                _iconHead = _iconTail = 0;
                return;
            }
            while (_actTail != _actHead)
            {
                FreehandInteractionEvent e = new FreehandInteractionEvent { Id = _actId[_actTail], Hand = _actHow[_actTail], EventType = _actType[_actTail], Value = _actValue[_actTail] };
                _actTail = (_actTail + 1) % QueueSize;
                Action<FreehandInteractionEvent> listener = ListenerOf(e.Id, e.EventType);
                if (listener != null) listener(e);
            }
            // icon requests: raised once per name, only while there is a listener (they stay queued until there is one)
            while (_iconTail != _iconHead && OnIconRequested != null)
            {
                string name = _iconQ[_iconTail];
                _iconTail = (_iconTail + 1) % QueueSize;
                OnIconRequested(name);
            }
        }

        /// <summary>Raised by <see cref="PumpEvents"/> when the menu wants the picture of an item with a <see cref="FreehandItem.CustomIcon"/>, with the name of that icon. Answer with <see cref="SendIconTexture"/> or <see cref="SkipIcon"/>, in the listener or later.</summary>
        /// <remarks>Raised once per name for as long as the root stays registered. Requests wait (up to 64) until there is a listener, so it can be added at any time. Listeners are methods of your MonoBehaviour in Cilbox.</remarks>
        /// <example><code>shim.OnIconRequested += OnIconRequested;   // void OnIconRequested(string name) { shim.SendIconTexture(name, MyPicture(name)); }</code></example>
        public event Action<string> OnIconRequested;

        /// <summary>Answers an icon request with a picture. A null texture counts as <see cref="SkipIcon"/>.</summary>
        /// <remarks>The texture stays yours: keep it alive while the icon is shown. If you send a texture for a skipped name later, it shows.</remarks>
        /// <param name="name">The requested name.</param>
        /// <param name="texture">The picture.</param>
        public void SendIconTexture(string name, Texture texture)
        {
            if (name == null || !IsRegistered()) return;
            if (texture != null) s_host.SetIconTexture(this, name, texture);
            else s_host.SkipIconTexture(this, name);   // no picture: the same as SkipIcon
        }

        /// <summary>Answers an icon request: there is no picture of that name. The item keeps its stand-in glyph and the menu stops asking.</summary>
        /// <param name="name">The requested name.</param>
        public void SkipIcon(string name)
        {
            if (name == null || !IsRegistered()) return;
            s_host.SkipIconTexture(this, name);   // the menu stops asking for this name
        }
    }
}
