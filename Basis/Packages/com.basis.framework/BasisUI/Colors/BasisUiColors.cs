using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.Scripts.BasisSdk.Highlight;
using Basis.Scripts.Settings;
using Basis.Scripts.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI
{
    public enum BasisUiColorGroup
    {
        Backgrounds,
        Buttons,
        Text,
        Switches,
        Status,
        Voice,
        Pointer,
        /// <summary>Has no row any more. A colour saved for it is still used.</summary>
        None,
    }

    /// <summary>Where a colour has to be told from what.</summary>
    public enum BasisUiColorSight
    {
        Free,
        /// <summary>Writing or a sign on the menu.</summary>
        OnGround,
        /// <summary>Carries writing itself.</summary>
        UnderText,
    }

    /// <summary>One colour the player can choose.</summary>
    public sealed class BasisUiColor
    {
        public BasisUiColorGroup Group { get; }
        public string TitleKey { get; }
        public string OldTitleKey { get; private set; }
        public BasisSettingsBinding<string> Binding { get; }
        public bool HasOpacity { get; private set; }
        public BasisUiColorSight Sight { get; private set; }

        /// <summary>The colour the menu draws here while none is chosen, in the look that is on.</summary>
        public Func<Color> Standard { get; private set; }

        internal UiPaletteStyle? Style { get; private set; }
        internal UiColorSlot? Slot { get; private set; }

        /// <summary>For colours outside the menu, which read their own setting when it is saved. Null puts the standard back.</summary>
        internal Action<Color?> Preview { get; private set; }

        private BasisUiColor(BasisUiColorGroup group, string titleKey, BasisSettingsBinding<string> binding)
        {
            Group = group;
            TitleKey = titleKey;
            Binding = binding;
        }

        internal static BasisUiColor Of(BasisUiColorGroup group, string titleKey, BasisSettingsBinding<string> binding, UiPaletteStyle style,
            BasisUiColorSight sight = BasisUiColorSight.Free, bool opacity = false, string oldTitle = null, Func<Color> standard = null) =>
            new BasisUiColor(group, titleKey, binding)
            {
                Style = style, Sight = sight, HasOpacity = opacity, OldTitleKey = oldTitle, Standard = standard ?? (() => BasisUiColors.PaletteStandard(style)),
            };

        internal static BasisUiColor Of(BasisUiColorGroup group, string titleKey, BasisSettingsBinding<string> binding, UiColorSlot slot,
            Func<Color> standard, BasisUiColorSight sight = BasisUiColorSight.Free, bool opacity = false) =>
            new BasisUiColor(group, titleKey, binding) { Slot = slot, Sight = sight, HasOpacity = opacity, Standard = standard };

        internal static BasisUiColor Of(BasisUiColorGroup group, string titleKey, BasisSettingsBinding<string> binding, Func<Color> standard,
            Action<Color?> preview, BasisUiColorSight sight = BasisUiColorSight.Free) =>
            new BasisUiColor(group, titleKey, binding) { Standard = standard, Preview = preview, Sight = sight };

        /// <summary>Shown by its preview alone, and nothing else in the menu goes by it.</summary>
        internal bool StandsAlone => Preview != null && Sight == BasisUiColorSight.Free;
    }

    /// <summary>
    /// The player's own menu colours: which there are, and bringing the menu in line with what is saved. The settings are the only
    /// truth, so a row, a shared value, a page reset and a settings backup all arrive here the same way.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisUiColors
    {
        public static readonly Color EdgeColorBlack = new Color(0f, 0f, 0f, 0.14901961f);
        public static readonly Color EdgeColorWhite = new Color(1f, 1f, 1f, 0.14901961f);

        /// <summary>The switch as its prefab colours it, which the Classic look shows.</summary>
        internal static readonly Color ClassicSwitchOn = new Color(0.55f, 0.45f, 1f, 1f), ClassicSwitchOff = new Color(0.27f, 0.27f, 0.32f, 1f);

        [NoAutoStaticsCleanup] public static readonly BasisUiColor[] All = Build();
        [NoAutoStaticsCleanup] public static readonly BasisUiColorSet[] Sets = BasisUiColorSet.All();

        /// <summary>A colour outside the menu is being tried. For the menu's own there is <see cref="UiStyleSettings.Updated"/>.</summary>
        public static event Action Previewed;

        private static string[] _applied = new string[All.Length];
        private static string[] _passedOver;
        private static bool _appliedEdge, _appliedOnce;
        private static BasisUiColor _live;
        private static Color _liveColor;

        private static BasisUiColor[] Build()
        {
            const BasisUiColorSight onGround = BasisUiColorSight.OnGround, underText = BasisUiColorSight.UnderText;
            return new[]
            {
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.background", BasisSettingsDefaults.MenuBGColor, () => BasisUIBackgroundCustomization.StandardGround, BasisUIBackgroundCustomization.PreviewGroundColor, underText),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.glow1", BasisSettingsDefaults.MenuBGGlowColors[0], () => BasisUIBackgroundCustomization.StandardGlow(0), color => BasisUIBackgroundCustomization.PreviewGlowColor(0, color)),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.glow2", BasisSettingsDefaults.MenuBGGlowColors[1], () => BasisUIBackgroundCustomization.StandardGlow(1), color => BasisUIBackgroundCustomization.PreviewGlowColor(1, color)),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.glow3", BasisSettingsDefaults.MenuBGGlowColors[2], () => BasisUIBackgroundCustomization.StandardGlow(2), color => BasisUIBackgroundCustomization.PreviewGlowColor(2, color)),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.glow4", BasisSettingsDefaults.MenuBGGlowColors[3], () => BasisUIBackgroundCustomization.StandardGlow(3), color => BasisUIBackgroundCustomization.PreviewGlowColor(3, color)),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.tint", BasisSettingsDefaults.UIPaletteBG1, UiPaletteStyle.BackgroundColor1, oldTitle: "settings.uiStyle.background1"),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.cards", BasisSettingsDefaults.UIPaletteBG3, UiPaletteStyle.BackgroundColor3, underText, true, "settings.uiStyle.background3"),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.dark", BasisSettingsDefaults.UIPaletteBlack, UiPaletteStyle.BlackColor, underText, false, "settings.uiStyle.black"),
                BasisUiColor.Of(BasisUiColorGroup.Backgrounds, "settings.uiColors.edge", BasisSettingsDefaults.UIPaletteEdge, UiPaletteStyle.EdgeColor, BasisUiColorSight.Free, true, "settings.chat.menuEdge.title",
                    () => BasisSettingsDefaults.MenuEdgeWhite.RawValue ? EdgeColorWhite : EdgeColorBlack),

                BasisUiColor.Of(BasisUiColorGroup.Buttons, "settings.uiStyle.accent", BasisSettingsDefaults.UIPaletteAccent, UiPaletteStyle.AccentColor, underText),
                BasisUiColor.Of(BasisUiColorGroup.Buttons, "settings.uiColors.buttons", BasisSettingsDefaults.UIPaletteButton, UiPaletteStyle.ButtonColor, underText, false, "settings.uiStyle.button"),
                BasisUiColor.Of(BasisUiColorGroup.Buttons, "settings.uiColors.fields", BasisSettingsDefaults.UIPaletteInputField, UiPaletteStyle.InputFieldColor, underText, false, "settings.uiStyle.inputField"),
                BasisUiColor.Of(BasisUiColorGroup.Buttons, "settings.uiStyle.scrollbar", BasisSettingsDefaults.UIPaletteScrollbar, UiPaletteStyle.Scrollbar),

                BasisUiColor.Of(BasisUiColorGroup.Text, "settings.uiColors.text", BasisSettingsDefaults.UIPaletteFont1, UiPaletteStyle.FontColor1, onGround, false, "settings.uiStyle.fontPrimary"),
                BasisUiColor.Of(BasisUiColorGroup.Text, "settings.uiColors.text2", BasisSettingsDefaults.UIPaletteFont2, UiPaletteStyle.FontColor2, onGround, false, "settings.uiStyle.fontSecondary"),
                BasisUiColor.Of(BasisUiColorGroup.Text, "settings.uiColors.icons", BasisSettingsDefaults.UIPaletteWhite, UiPaletteStyle.WhiteColor, onGround, false, "settings.uiStyle.white"),

                BasisUiColor.Of(BasisUiColorGroup.Switches, "settings.uiColors.switchOn", BasisSettingsDefaults.UIColorSwitchOn, UiColorSlot.SwitchOn, () => StandardSwitch(true)),
                BasisUiColor.Of(BasisUiColorGroup.Switches, "settings.uiColors.switchOff", BasisSettingsDefaults.UIColorSwitchOff, UiColorSlot.SwitchOff, () => StandardSwitch(false), BasisUiColorSight.Free, true),
                BasisUiColor.Of(BasisUiColorGroup.Switches, "settings.uiColors.sliderStart", BasisSettingsDefaults.UIColorSliderStart, UiColorSlot.SliderStart, () => UiLook.StandardFillStart),
                BasisUiColor.Of(BasisUiColorGroup.Switches, "settings.uiColors.sliderEnd", BasisSettingsDefaults.UIColorSliderEnd, UiColorSlot.SliderEnd, () => UiLook.StandardFillEnd),
                BasisUiColor.Of(BasisUiColorGroup.Switches, "settings.uiColors.changed", BasisSettingsDefaults.UIColorChanged, UiColorSlot.ChangedMark, () => PanelChangedMarker.StandardColor, onGround),

                BasisUiColor.Of(BasisUiColorGroup.Status, "settings.uiColors.good", BasisSettingsDefaults.UIPaletteSuccess, UiPaletteStyle.SuccessColor, onGround, false, "settings.uiStyle.success"),
                BasisUiColor.Of(BasisUiColorGroup.Status, "settings.uiStyle.caution", BasisSettingsDefaults.UIPaletteCaution, UiPaletteStyle.CautionColor, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Status, "settings.uiStyle.danger", BasisSettingsDefaults.UIPaletteDanger, UiPaletteStyle.DangerColor, onGround),

                BasisUiColor.Of(BasisUiColorGroup.Voice, "settings.uiColors.muted", BasisSettingsDefaults.UIColorMuted, UiColorSlot.Muted, () => BasisVoiceColors.Muted, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "settings.uiColors.speaking", BasisSettingsDefaults.UIColorSpeaking, UiColorSlot.Speaking, () => BasisVoiceColors.Speaking, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "menu.provider.micmode.private", BasisSettingsDefaults.UIColorPrivate, UiColorSlot.Private, () => BasisVoiceColors.Private, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "menu.provider.micmode.direct", BasisSettingsDefaults.UIColorDirect, UiColorSlot.Direct, () => BasisVoiceColors.Direct, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "menu.provider.micmode.thisperson", BasisSettingsDefaults.UIColorThisPerson, UiColorSlot.ThisPerson, () => BasisVoiceColors.ThisPerson, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "menu.provider.micmode.announce", BasisSettingsDefaults.UIColorAnnounce, UiColorSlot.Announce, () => BasisVoiceColors.Announce, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "menu.provider.micmode.shout", BasisSettingsDefaults.UIColorShout, UiColorSlot.Shout, () => BasisVoiceColors.Shout, onGround),
                BasisUiColor.Of(BasisUiColorGroup.Voice, "menu.provider.micmode.noone", BasisSettingsDefaults.UIColorNoOne, UiColorSlot.NoOne, () => BasisVoiceColors.NoOne, onGround),

                BasisUiColor.Of(BasisUiColorGroup.Pointer, "settings.chat.raycast.color", BasisSettingsDefaults.RaycastLineColor, () => BasisHighlightAccent.For(BasisTargetKind.Press), BasisRaycastLineCustomization.PreviewUiLineColor),
                BasisUiColor.Of(BasisUiColorGroup.Pointer, "settings.chat.pickup.highlightColor", BasisSettingsDefaults.HighlightColor, () => BasisHighlightAccent.Current, BasisHighlightConfigOverride.PreviewColor),
                BasisUiColor.Of(BasisUiColorGroup.Pointer, "settings.chat.pickup.lineColor", BasisSettingsDefaults.PickupLineColor, () => BasisHighlightAccent.Current, BasisRaycastLineCustomization.PreviewInteractionLineColor),
                BasisUiColor.Of(BasisUiColorGroup.Pointer, "settings.chat.menuBackground.cursorGlowColor", BasisSettingsDefaults.MenuBGCursorGlowColor, () => BasisUIBackgroundCustomization.DefaultCursorGlowSwatch, BasisUIBackgroundCustomization.PreviewCursorGlowColor),

                BasisUiColor.Of(BasisUiColorGroup.None, "settings.uiStyle.background2", BasisSettingsDefaults.UIPaletteBG2, UiPaletteStyle.BackgroundColor2, BasisUiColorSight.Free, true),
                BasisUiColor.Of(BasisUiColorGroup.None, "settings.uiStyle.layer", BasisSettingsDefaults.UIPaletteLayer, UiPaletteStyle.LayerColor, BasisUiColorSight.Free, true),
                BasisUiColor.Of(BasisUiColorGroup.None, "settings.uiStyle.fontTertiary", BasisSettingsDefaults.UIPaletteFont3, UiPaletteStyle.FontColor3, BasisUiColorSight.Free, true),
                BasisUiColor.Of(BasisUiColorGroup.None, "settings.uiStyle.clear", BasisSettingsDefaults.UIPaletteClear, UiPaletteStyle.ClearColor, BasisUiColorSight.Free, true),
            };
        }

        [RuntimeInitializeOnLoadMethod]
        private static async void Init()
        {
            await Basis.Scripts.Platform.BasisWebAddressables.WhenReady();
            // The file is read after this, and once more behind it every setting takes its value: the last of these calls has it.
            BasisSettingsSystem.OnSettingsFinishedChanges -= Sync;
            BasisSettingsSystem.OnSettingsFinishedChanges += Sync;
            Sync();
        }

        /// <summary>After a launch that did not come up, the menu starts in its own colours. What is saved stays, and a colour chosen now is used.</summary>
        internal static void PassOverSaved()
        {
            _passedOver = Array.ConvertAll(All, color => color.Binding.RawValue ?? string.Empty);
            _appliedOnce = false;
            Sync();
        }

        /// <summary>Brings the menu in line with the settings. Does nothing when it already is.</summary>
        public static void Sync()
        {
            bool isNew = BasisSettingsDefaults.MenuStyle.RawValue != BasisSettingsDefaults.MenuStyleClassic;
            bool restyle = UiLook.IsNew != isNew;
            UiLook.ReducedMotion = BasisSettingsDefaults.MenuReducedMotion.RawValue;
            if (!restyle && _appliedOnce && !IsStale())
            {
                return;
            }
            UiLook.IsNew = isNew;
            Remember();
            ApplyColors();
            if (restyle)
            {
                UiStyleSettings.UpdateAllStyleComponents();
                Dress();
            }
            else
            {
                UiStyleSettings.Recolor(FindParts());
            }
        }

        private static bool IsStale()
        {
            if (_appliedEdge != BasisSettingsDefaults.MenuEdgeWhite.RawValue)
            {
                return true;
            }
            for (int Index = 0; Index < All.Length; Index++)
            {
                if (_applied[Index] != All[Index].Binding.RawValue)
                {
                    return true;
                }
            }
            return false;
        }

        private static void Remember()
        {
            _appliedOnce = true;
            _appliedEdge = BasisSettingsDefaults.MenuEdgeWhite.RawValue;
            for (int Index = 0; Index < All.Length; Index++)
            {
                _applied[Index] = All[Index].Binding.RawValue;
            }
        }

        private static void Dress()
        {
            if (!UiLook.IsNew)
            {
                return;
            }
            foreach (UiStyleImage image in UnityEngine.Object.FindObjectsByType<UiStyleImage>(FindObjectsInactive.Include))
            {
                UiShape.Dress(image.gameObject);
            }
        }

        internal static BaseUiStyleComponent[] FindParts() => UnityEngine.Object.FindObjectsByType<BaseUiStyleComponent>(FindObjectsInactive.Include);

        private static bool TryGetChosen(int index, out Color chosen)
        {
            BasisUiColor color = All[index];
            if (color == _live)
            {
                chosen = _liveColor;
                return true;
            }
            string saved = color.Binding.RawValue;
            if ((_passedOver != null && _passedOver[index] == (saved ?? string.Empty)) || !UiColorMath.TryParse(saved, out chosen))
            {
                chosen = default;
                return false;
            }
            if (!color.HasOpacity)
            {
                chosen.a = 1f;
            }
            return true;
        }

        /// <summary>The colour as it is now, chosen or not.</summary>
        public static Color Shown(BasisUiColor color) => TryGetChosen(Array.IndexOf(All, color), out Color chosen) ? chosen : color.Standard();

        internal static Color PaletteStandard(UiPaletteStyle style)
        {
            // The active palette is a copy, the one behind it is never written to.
            UiStyleSettings.GetActivePalette();
            return UiStyleSettings.Palette != null ? UiStyleSettings.Palette.GetColor(style) : Color.white;
        }

        private static Color StandardSwitch(bool on)
        {
            if (!UiLook.IsNew)
            {
                return on ? ClassicSwitchOn : ClassicSwitchOff;
            }
            Color color = UiStylePalette.GetCurrentColor(on ? UiPaletteStyle.AccentColor : UiPaletteStyle.BlackColor);
            color.a = on ? 1f : UiLook.TrackAlpha;
            return color;
        }

        private static void ApplyColors()
        {
            if (UiStyleSettings.GetActivePalette() == null)
            {
                return;
            }
            for (int Index = 0; Index < All.Length; Index++)
            {
                BasisUiColor color = All[Index];
                bool chosen = TryGetChosen(Index, out Color value);
                if (color.Slot.HasValue)
                {
                    if (chosen)
                    {
                        UiColors.Choose(color.Slot.Value, value);
                    }
                    else
                    {
                        UiColors.Clear(color.Slot.Value);
                    }
                }
                else if (color.Style.HasValue)
                {
                    UiPaletteStyle style = color.Style.Value;
                    // The white edge is an old switch of its own and counts as a choice.
                    if (chosen || (style == UiPaletteStyle.EdgeColor && BasisSettingsDefaults.MenuEdgeWhite.RawValue))
                    {
                        UiColors.Choose(style, chosen ? value : EdgeColorWhite);
                    }
                    else
                    {
                        UiColors.Clear(style, color.Standard());
                    }
                }
            }
            if (UiColors.PaletteChanged || TryGetGround(out _))
            {
                KeepReadable();
            }
        }

        private static void KeepReadable()
        {
            BasisMenuInk ink = Ink(), kept = BasisUiColorRules.KeepReadable(ink, StandardGround());
            Move(UiPaletteStyle.FontColor1, ink.Text, kept.Text);
            Move(UiPaletteStyle.FontColor2, ink.SecondText, kept.SecondText);
            Move(UiPaletteStyle.WhiteColor, ink.Icons, kept.Icons);
            Move(UiPaletteStyle.BlackColor, ink.Dark, kept.Dark);
            Move(UiPaletteStyle.BackgroundColor3, ink.Cards, kept.Cards);
            Move(UiPaletteStyle.AccentColor, ink.Accent, kept.Accent);
            Move(UiPaletteStyle.ButtonColor, ink.Buttons, kept.Buttons);
            Move(UiPaletteStyle.InputFieldColor, ink.Fields, kept.Fields);
        }

        private static void Move(UiPaletteStyle style, Color from, Color to)
        {
            if (from != to)
            {
                UiColors.Choose(style, to);
            }
        }

        private static BasisMenuInk Ink()
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            return new BasisMenuInk
            {
                Text = palette.FontColor1, SecondText = palette.FontColor2, Icons = palette.WhiteColor, Tint = palette.BackgroundColor1, Dark = palette.BlackColor,
                Cards = palette.BackgroundColor3, Accent = palette.AccentColor, Buttons = palette.ButtonColor, Fields = palette.InputFieldColor,
            };
        }

        private static bool TryGetGround(out Color ground) =>
            TryGetChosen(Array.FindIndex(All, color => color.Binding == BasisSettingsDefaults.MenuBGColor), out ground);

        /// <summary>What the menu's writing stands on before the tint: the player's own background, or the one it comes with.</summary>
        private static Color StandardGround()
        {
            if (TryGetGround(out Color own))
            {
                return own;
            }
            Color ground = Color.Lerp(PaletteStandard(UiPaletteStyle.BlackColor), PaletteStandard(UiPaletteStyle.InputFieldColor), UiLook.PanelShade);
            ground.a = 1f;
            return ground;
        }

        /// <summary>Whether a colour would be hard to see, and one close to it that is not.</summary>
        public static bool IsPoor(BasisUiColor color, Color value, out Color better)
        {
            better = value;
            if (color.Sight == BasisUiColorSight.Free)
            {
                return false;
            }
            BasisMenuInk ink = Ink();
            Color ground = BasisUiColorRules.Ground(ink, StandardGround());
            bool onGround = color.Sight == BasisUiColorSight.OnGround;
            Color against = onGround ? ground : ink.Text;
            Color seen = onGround ? value : UiColorMath.Over(value, ground), standard = onGround ? color.Standard() : UiColorMath.Over(color.Standard(), ground);
            if (!BasisUiColorRules.IsPoor(seen, standard, against))
            {
                return false;
            }
            better = UiColorMath.Readable(seen, against, color.Style.HasValue ? UiColorMath.EasyContrast : UiColorMath.PoorContrast);
            // What covers only half has to go twice as far, so it becomes solid instead.
            better.a = 1f;
            return true;
        }

        // ---- A colour being tried ----

        /// <summary>Shows a colour without saving it.</summary>
        internal static void Try(BasisUiColor color, Color value, BaseUiStyleComponent[] parts)
        {
            _live = color;
            _liveColor = value;
            if (color.Preview != null)
            {
                color.Preview(value);
                Previewed?.Invoke();
            }
            if (color.StandsAlone)
            {
                return;
            }
            ApplyColors();
            UiStyleSettings.Recolor(parts);
        }

        /// <summary>Saves a colour, empty for the menu's own.</summary>
        internal static void Keep(BasisUiColor color, string saved)
        {
            bool shown = color == _live && UiColorMath.TryParse(saved, out Color value) && UiColorMath.Same(value, _liveColor);
            bool tried = _live != null;
            _live = null;
            if (shown && !color.StandsAlone)
            {
                // Everything has this colour from the dragging already.
                _applied[Array.IndexOf(All, color)] = saved;
            }
            else if (tried && !color.StandsAlone)
            {
                _appliedOnce = false;
            }
            Put(color.Binding, saved);
            if (color.Preview != null)
            {
                color.Preview(TryGetChosen(Array.IndexOf(All, color), out Color chosen) ? chosen : (Color?)null);
                Previewed?.Invoke();
            }
            Sync();
        }

        // ---- Sets ----

        private static bool InSets(BasisUiColor color) => color.Group != BasisUiColorGroup.Pointer;

        /// <summary>The set that is on, null for colours of the player's own.</summary>
        public static BasisUiColorSet CurrentSet()
        {
            foreach (BasisUiColorSet set in Sets)
            {
                if (Array.TrueForAll(All, color => !InSets(color) || BasisUiColorRules.SameSaved(color.Binding.RawValue, set.ColorFor(color.Binding.BindingKey))))
                {
                    return set;
                }
            }
            return null;
        }

        public static void ApplySet(BasisUiColorSet set)
        {
            using (BasisSettingsSystem.Batch())
            {
                foreach (BasisUiColor color in All)
                {
                    if (InSets(color))
                    {
                        Put(color.Binding, set.ColorFor(color.Binding.BindingKey));
                    }
                }
            }
            Sync();
        }

        /// <summary>Every colour the menu page offers, back to what the menu comes with.</summary>
        public static void ResetAll()
        {
            foreach (BasisUiColor color in All)
            {
                Put(color.Binding, string.Empty);
            }
            Put(BasisSettingsDefaults.UIColorRecent, string.Empty);
        }

        private static void Put(BasisSettingsBinding<string> binding, string value)
        {
            if ((binding.RawValue ?? string.Empty) != value)
            {
                binding.SetValue(value);
            }
        }
    }
}
