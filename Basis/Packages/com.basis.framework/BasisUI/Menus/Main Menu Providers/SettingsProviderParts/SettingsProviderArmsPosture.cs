using System;
using System.Collections.Generic;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
using static SerializableBasis;

namespace Basis.BasisUI
{
    /// <summary>
    /// The rows of Arms &amp; Legs and of Posture on the Body Tracking page. One choice stands for the values that belong together.
    /// It is not saved: it is read off those values, so whatever was saved before it existed shows as what it is.
    /// </summary>
    public static class SettingsProviderArmsPosture
    {
        internal const string Natural = "natural", Slight = "slight", Off = "off", Early = "early", Normal = "normal", Late = "late", Custom = "custom";
        internal const float SlightShoulders = 0.5f, EarlyStart = 20f, EarlyLimit = 35f, LateStart = 50f, LateLimit = 65f;
        private const string Key = "settings.bodyTracking.", FineTune = "settings.smoothing.fine", CustomText = "trackerLinking.tuning.feel.custom";

        private static readonly Color CautionFallback = new Color(1f, 0.82f, 0.34f);

        // ---- The choices ---------------------------------------------------------------------------

        /// <summary>The choice the present values amount to, Custom when they match none.</summary>
        internal static string CurrentShoulders()
        {
            if (!BasisSettingsDefaults.FBIKShoulderSolveEnabled.RawValue)
            {
                return Off;
            }
            BasisSettingsBinding<float> lift = BasisSettingsDefaults.FBIKShoulderElevation, forward = BasisSettingsDefaults.FBIKShoulderProtraction;
            if (Holds(lift, Standard(lift)) && Holds(forward, Standard(forward)))
            {
                return Natural;
            }
            return Holds(lift, SlightShoulders) && Holds(forward, SlightShoulders) ? Slight : Custom;
        }

        /// <summary>Off leaves the two amounts as they are. Custom switches the shoulders on and changes nothing else.</summary>
        internal static void ApplyShoulders(string choice)
        {
            Write(BasisSettingsDefaults.FBIKShoulderSolveEnabled, choice != Off);
            if (choice == Natural || choice == Slight)
            {
                BasisSettingsBinding<float> lift = BasisSettingsDefaults.FBIKShoulderElevation, forward = BasisSettingsDefaults.FBIKShoulderProtraction;
                Write(lift, choice == Slight ? SlightShoulders : Standard(lift));
                Write(forward, choice == Slight ? SlightShoulders : Standard(forward));
            }
        }

        internal static string CurrentTurn()
        {
            // Normal first: it is what a player who never touched this has.
            return IsTurn(Normal) ? Normal : IsTurn(Early) ? Early : IsTurn(Late) ? Late : Custom;
        }

        internal static void ApplyTurn(string choice)
        {
            if (choice == Custom)
            {
                return;
            }
            TurnValues(choice, out float start, out float limit, out float speed);
            Write(BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg, start);
            Write(BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg, limit);
            Write(BasisSettingsDefaults.VSpineTorsoYawSoftFollowSpeed, speed);
        }

        private static bool IsTurn(string choice)
        {
            TurnValues(choice, out float start, out float limit, out float speed);
            return Holds(BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg, start) && Holds(BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg, limit) && Holds(BasisSettingsDefaults.VSpineTorsoYawSoftFollowSpeed, speed);
        }

        private static void TurnValues(string choice, out float start, out float limit, out float speed)
        {
            start = choice == Early ? EarlyStart : choice == Late ? LateStart : Standard(BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg);
            limit = choice == Early ? EarlyLimit : choice == Late ? LateLimit : Standard(BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg);
            speed = Standard(BasisSettingsDefaults.VSpineTorsoYawSoftFollowSpeed);
        }

        private static float Standard(BasisSettingsBinding<float> binding) => binding.DefaultValue.GetDefault();
        private static bool Holds(BasisSettingsBinding<float> binding, float wanted) => Mathf.Abs(binding.RawValue - wanted) <= 0.001f;

        private static void Write<T>(BasisSettingsBinding<T> binding, T value)
        {
            if (!EqualityComparer<T>.Default.Equals(binding.RawValue, value))
            {
                binding.SetValue(value);
            }
        }

        // ---- Arms & Legs ---------------------------------------------------------------------------

        internal static void BuildArms(RectTransform parent, RectTransform page)
        {
            BasisSettingsBinding<bool> solve = BasisSettingsDefaults.FBIKShoulderSolveEnabled, turnOnly = BasisSettingsDefaults.FBIKElbowHintRotationOnly;
            BasisSettingsBinding<float> lift = BasisSettingsDefaults.FBIKShoulderElevation, forward = BasisSettingsDefaults.FBIKShoulderProtraction;

            PanelDropdown shoulders = AddChoice(parent, "arms.shoulders", "shoulderSolve.title.tooltip", Natural,
                new List<string> { Natural, Slight, Off, Custom },
                new List<string> { Key + "arms.shoulders.natural", Key + "arms.shoulders.slight", "ui.option.off", CustomText });
            AddSwitchBehind(parent, solve, "shoulderSolve.title", shoulders);

            AddSlider(parent, "arms.softElbows", "elbowReachSoftness.title", 0f, 1f, 2, ValueDisplayMode.Raw, BasisSettingsDefaults.FBIKElbowReachSoftness);
            AddSlider(parent, "arms.softKnees", "kneeReachSoftness.title", 0f, 1f, 2, ValueDisplayMode.Raw, BasisSettingsDefaults.FBIKKneeReachSoftness);

            const string Both = "both", Turn = "turn";
            PanelDropdown elbows = AddChoice(parent, "arms.elbowUse", null, Both, new List<string> { Both, Turn }, new List<string> { Key + "arms.elbowUse.both", Key + "arms.elbowUse.turn" });
            PanelToggle elbowSwitch = AddSwitchBehind(parent, turnOnly, "elbowHintRotationOnly.title", elbows);

            PanelSlider up = null, ahead = null, fade = null;
            PanelSectionToggle fine = AddFineTune(parent, page, content =>
            {
                up = AddSlider(content, "arms.lift", "shoulderElevation.title", 0f, 1f, 2, ValueDisplayMode.Percentage, lift);
                ahead = AddSlider(content, "arms.forward", "shoulderProtraction.title", 0f, 1f, 2, ValueDisplayMode.Percentage, forward);
                AddSlider(content, "arms.speed", "armSwivelMaxRate.title", 0f, 3600f, 0, ValueDisplayMode.DegreesPerSecond, BasisSettingsDefaults.FBIKArmSwivelMaxRate);
                fade = AddSlider(content, "arms.fade", "shoulderTrackerBlend.title", 0f, 1f, 2, ValueDisplayMode.Seconds, BasisSettingsDefaults.FBIKShoulderTrackerBlend);
            });
            up.Descriptor.SearchStandIn = ahead.Descriptor.SearchStandIn = shoulders.Descriptor;
            AddReset(parent);

            void ShowAmounts()
            {
                // With the shoulders off there is nothing for them to act on.
                bool on = solve.RawValue;
                if (up.gameObject.activeSelf == on)
                {
                    return;
                }
                up.Descriptor.SetActive(on);
                ahead.Descriptor.SetActive(on);
                Relayout(up.rectTransform.parent, page);
            }
            void ShowElbows() => elbows.SetValueWithoutNotify(turnOnly.RawValue ? Turn : Both);

            BindChoice(shoulders, fine, CurrentShoulders, ApplyShoulders, ShowAmounts, new[] { up, ahead }, solve);
            elbows.OnValueChanged += value => Write(turnOnly, value == Turn);
            Listen(elbows, turnOnly, _ => ShowElbows());
            ShowElbows();

            ShowOnlyWith(elbows, page, new[] { BasisLocalBoneDriver.LeftLowerArmControl, BasisLocalBoneDriver.RightLowerArmControl }, elbowSwitch);
            ShowOnlyWith(fade, page, new[] { BasisLocalBoneDriver.LeftShoulderControl, BasisLocalBoneDriver.RightShoulderControl });
        }

        // ---- Posture -------------------------------------------------------------------------------

        internal static void BuildPosture(RectTransform parent, RectTransform page)
        {
            PanelDropdown turn = AddChoice(parent, "posture.turn", null, Normal,
                new List<string> { Early, Normal, Late, Custom },
                new List<string> { Key + "posture.turn.early", Key + "posture.turn.normal", Key + "posture.turn.late", CustomText });

            PanelSlider hips = AddSlider(parent, "posture.hips", "moveBodyBackWhenCrouching.title", 0f, 2f, 2, ValueDisplayMode.Raw, BasisSettingsDefaults.FBIKMoveBodyBackWhenCrouching);
            hips.Descriptor.SetTooltip(BasisLocalization.Get(Key + "posture.hips.tooltip"));
            BlockWhileTracked(hips, page);

            BuildLean(parent);

            PanelSlider start = null, limit = null, speed = null;
            PanelSectionToggle fine = AddFineTune(parent, page, content =>
            {
                start = AddSlider(content, "posture.starts", "vspineTorsoYawSoftZone.title", 0f, 90f, 1, ValueDisplayMode.Degrees, BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg);
                limit = AddSlider(content, "posture.always", "vspineTorsoYawDeadzone.title", 0f, 90f, 1, ValueDisplayMode.Degrees, BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg);
                speed = AddSlider(content, "posture.speed", "vspineTorsoYawSoftFollow.title", 0f, 20f, 1, ValueDisplayMode.Raw, BasisSettingsDefaults.VSpineTorsoYawSoftFollowSpeed);
                AddSlider(content, "posture.walking", null, 1f, 60f, 1, ValueDisplayMode.Raw, BasisSettingsDefaults.VSpineTorsoYawBlendSpeed).Descriptor.AddSearchWords(Key + "vspineTorsoYawBlend.title");
            });
            AddReset(parent);

            BindChoice(turn, fine, CurrentTurn, ApplyTurn, null, new[] { start, limit, speed }, null);
        }

        /// <summary>One slider for the switch and the strength there used to be. While the switch is off it stands at 0, which does the same.</summary>
        private static void BuildLean(RectTransform parent)
        {
            BasisSettingsBinding<bool> on = BasisSettingsDefaults.DesktopHeadSwingEnabled;
            BasisSettingsBinding<float> strength = BasisSettingsDefaults.DesktopHeadSwingStrength;
            PanelSlider lean = AddSlider(parent, "posture.lean", "headSwing.strength", 0f, 2f, 2, ValueDisplayMode.Raw, strength);
            AddSwitchBehind(parent, on, "headSwing.enabled.title", lean);

            void Show() => lean.SetValueWithoutNotify(on.RawValue ? strength.RawValue : 0f);

            // The slider's own setting still holds the strength from before it was switched off, so a share takes what is shown.
            lean.ShareHooks = new PanelShareHooks
            {
                GetValue = () => (ContentShareSetting.NumberType, ContentShareSetting.WriteNumber(lean.Value), PanelSlider.FormatValue(lean.Value, lean.Settings)),
                ReadValue = (string type, string value, out string shared, out string current, out bool unchanged) =>
                {
                    bool read = TryReadStrength(type, value, lean, out float wanted);
                    shared = read ? PanelSlider.FormatValue(wanted, lean.Settings) : null;
                    current = PanelSlider.FormatValue(lean.Value, lean.Settings);
                    unchanged = read && wanted == lean.Value;
                    return read;
                },
                ApplyValue = (type, value) =>
                {
                    bool read = TryReadStrength(type, value, lean, out float wanted);
                    if (read)
                    {
                        lean.ApplyDrivenValue(wanted);
                    }
                    return read;
                },
            };
            lean.OnValueChanged += _ => Write(on, true);
            Listen(lean, on, _ => Show());
            Show();
        }

        private static bool TryReadStrength(string type, string value, PanelSlider slider, out float strength)
        {
            strength = 0f;
            if (type != ContentShareSetting.NumberType || !ContentShareSetting.TryReadNumber(value, out double number))
            {
                return false;
            }
            strength = Mathf.Clamp((float)number, slider.Settings.SliderMin, slider.Settings.SliderMax);
            return true;
        }

        /// <summary>The solver leaves the hips where a tracker on the hips or the chest puts the body.</summary>
        private static void BlockWhileTracked(PanelSlider row, RectTransform page)
        {
            BasisLocalBoneControl hips = BasisLocalBoneDriver.HipsControl, chest = BasisLocalBoneDriver.ChestControl;
            string description = row.Descriptor.Description, reason = BasisLocalization.Get(Key + "posture.hips.tracked");
            bool? blocked = null;
            void Show()
            {
                bool now = BasisSettingsDefaults.EnableFBT.RawValue && (IsTracked(hips) || (IsTracked(chest) && !chest.TrackerFollowsBody));
                if (blocked == now)
                {
                    return;
                }
                blocked = now;
                row.SetInteractable(!now, reason);
                row.Descriptor.SetRichDescription(now ? SettingsProviderTrackerSettings.Tint(SettingsProviderTrackerSettings.PaletteColor(p => p.CautionColor, CautionFallback), reason) : description);
                Relayout(row.rectTransform.parent, page);
            }
            FollowTrackers(row, Show, hips, chest);
            Listen(row, BasisSettingsDefaults.EnableFBT, _ => Show());
            Show();
        }

        // ---- Trackers ------------------------------------------------------------------------------

        private static bool IsTracked(BasisLocalBoneControl bone) => bone != null && bone.HasTracked == BasisHasTracked.HasTracker;

        /// <summary>A row that only acts with a tracker on one of these bones is on the page, and found by search, only while there is one.</summary>
        internal static void ShowOnlyWith(PanelComponent row, RectTransform page, BasisLocalBoneControl[] bones, PanelComponent behind = null)
        {
            bool? shown = null;
            void Show()
            {
                bool now = Array.Exists(bones, IsTracked);
                if (shown == now)
                {
                    return;
                }
                shown = now;
                row.Descriptor.SetActive(now);
                row.Descriptor.LeftOutOfSearch = !now;
                if (behind != null)
                {
                    behind.Descriptor.LeftOutOfSearch = !now;
                }
                Relayout(row.rectTransform.parent, page);
            }
            FollowTrackers(row, Show, bones);
            Show();
        }

        private static void FollowTrackers(PanelComponent row, Action changed, params BasisLocalBoneControl[] bones)
        {
            Action<BasisHasTracked> heard = _ => changed();
            for (int Index = 0; Index < bones.Length; Index++)
            {
                if (bones[Index] != null)
                {
                    bones[Index].OnHasTrackerDriverChanged += heard;
                }
            }
            row.OnInstanceReleased += () =>
            {
                for (int Index = 0; Index < bones.Length; Index++)
                {
                    if (bones[Index] != null)
                    {
                        bones[Index].OnHasTrackerDriverChanged -= heard;
                    }
                }
            };
        }

        // ---- Rows ----------------------------------------------------------------------------------

        /// <summary>Ties a choice to the sliders it sets and to the switch behind it. A slider moved by hand makes the choice what the values amount to then.</summary>
        private static void BindChoice(PanelDropdown choice, PanelSectionToggle fine, Func<string> current, Action<string> apply, Action shown, PanelSlider[] sliders, BasisSettingsBinding<bool> behind)
        {
            bool applying = false;
            void Show()
            {
                if (!applying)
                {
                    choice.SetValueWithoutNotify(current());
                    shown?.Invoke();
                }
            }
            choice.OnValueChanged += value =>
            {
                applying = true;
                apply(value);
                for (int Index = 0; Index < sliders.Length; Index++)
                {
                    sliders[Index].SetValueWithoutNotify(sliders[Index].SettingsBinding.RawValue);
                }
                applying = false;
                if (value == Custom)
                {
                    shown?.Invoke();
                    fine.SetExpanded(true);
                    return;
                }
                Show();
            };
            for (int Index = 0; Index < sliders.Length; Index++)
            {
                Listen(choice, sliders[Index].SettingsBinding, _ => Show());
            }
            if (behind != null)
            {
                Listen(choice, behind, _ => Show());
            }
            Show();
        }

        private static void Listen<T>(PanelComponent row, BasisSettingsBinding<T> binding, Action<T> changed)
        {
            binding.OnChanged += changed;
            row.OnInstanceReleased += () => binding.OnChanged -= changed;
        }

        private static PanelDropdown AddChoice(RectTransform parent, string key, string tooltipKey, string standard, List<string> entries, List<string> textKeys)
        {
            PanelDropdown choice = PanelDropdown.CreateNewEntry(parent);
            // What it stands for is shared, never the choice itself.
            choice.ShareHooks = new PanelShareHooks { LocationOnly = true };
            choice.Descriptor.SetTitle(BasisLocalization.Get(Key + key));
            choice.Descriptor.SetDescription(BasisLocalization.Get(Key + key + ".description"));
            if (tooltipKey != null)
            {
                choice.Descriptor.SetTooltip(BasisLocalization.Get(Key + tooltipKey));
            }
            choice.AssignLocalizedEntries(entries, textKeys);
            choice.SetResetDefault(standard);
            return choice;
        }

        /// <summary>
        /// The switch a row has taken over, kept off the page. Shares from before still find it with their value, a reset lists it
        /// and its old name leads to the row.
        /// </summary>
        private static PanelToggle AddSwitchBehind(RectTransform parent, BasisSettingsBinding<bool> binding, string oldTitleKey, PanelComponent row)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.Descriptor.SetTitle(BasisLocalization.Get(Key + oldTitleKey));
            toggle.AssignBinding(binding);
            toggle.Descriptor.SearchStandIn = row.Descriptor;
            toggle.Descriptor.SetActive(false);
            Listen(toggle, binding, toggle.SetValueWithoutNotify);
            return toggle;
        }

        private static PanelSlider AddSlider(RectTransform parent, string key, string oldTitleKey, float min, float max, int decimals, ValueDisplayMode mode, BasisSettingsBinding<float> binding)
        {
            PanelSlider slider = PanelSlider.CreateEntryAndBind(parent, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(Key + key), min, max, false, decimals, mode), binding);
            SettingsProviderGraphicsRows.WidenTitle(slider);
            slider.Descriptor.SetDescription(BasisLocalization.Get(Key + key + ".description"));
            if (oldTitleKey != null)
            {
                slider.Descriptor.SetTooltip(BasisLocalization.Get(Key + oldTitleKey + ".tooltip"));
                slider.Descriptor.AddSearchWords(Key + oldTitleKey);
            }
            return slider;
        }

        private static PanelSectionToggle AddFineTune(RectTransform parent, RectTransform page, Action<RectTransform> build)
        {
            PanelSectionToggle fine = null;
            fine = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(parent, BasisLocalization.Get(FineTune), () => build(parent), false,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(fine, page));
            return fine;
        }

        /// <summary>The same question the section's header asks for its reset.</summary>
        private static void AddReset(RectTransform parent)
        {
            PanelSectionToggle section = PanelSectionToggle.GetOwningSection(parent);
            if (section == null)
            {
                return;
            }
            PanelButton reset = PanelButton.CreateNew(parent);
            Basis.Scripts.UI.BasisExactClick.Mark(reset);
            reset.Descriptor.SetTitle(BasisLocalization.Get("ui.resetPage.title", section.Descriptor.Title));
            reset.OnClicked += section.RequestReset;
        }

        private static void Relayout(Transform from, RectTransform page)
        {
            if (from is RectTransform content && content.gameObject.activeInHierarchy)
            {
                PanelElementDescriptor.RebuildLayoutChain(content, page);
            }
        }
    }
}
