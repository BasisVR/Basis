using Basis;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.Devices.Desktop;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static BasisActionDriver;

public static class SettingsProviderControllerConfig
{
    // Layout, top to bottom: the everyday settings, open, then Pointer and Finger Touch in VR or
    // Keyboard Bindings on desktop, then bindings and placement, and last what few ever change.
    // Sections that only make sense on one input mode are not built on the other.
    public static PanelTabPage OpenControllerConfig(PanelTabGroup tabGroup)
    {
        PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
        PanelElementDescriptor descriptor = tab.Descriptor;
        RectTransform container = descriptor.ContentParent;

        bool isVR = BasisDeviceManagement.IsCurrentModeVR();
        bool isDesktop = BasisDeviceManagement.IsUserInDesktop();

        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            container, BasisLocalization.Get("settings.controls.general.title"), BasisLocalization.Get("settings.controls.general.description"), group =>
        {
            PanelDropdown dropdownDominantHand = PanelDropdown.CreateNewEntry(group);
            dropdownDominantHand.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.dominantHand"));
            dropdownDominantHand.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.dominantHand.tooltip"));
            dropdownDominantHand.AssignLocalizedEntries(
                new List<string> { BasisDominantHand.Right, BasisDominantHand.Left },
                new List<string> { "settings.controls.dominantHand.right", "settings.controls.dominantHand.left" });
            dropdownDominantHand.AssignBinding(BasisSettingsDefaults.DominantHand);

            if (isDesktop)
            {
                PanelSlider mousesensitivty = PanelSlider.CreateEntryAndBind(
                    group,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.mouseSensitivity"), 0, 2f, false, 2, ValueDisplayMode.Percentage),
                    BasisSettingsDefaults.mousesensitivty);
                mousesensitivty.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.mouseSensitivity.tooltip"));

                PanelToggle toggleInvertMouse = PanelToggle.CreateNewEntry(group);
                toggleInvertMouse.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.invertMouse"));
                toggleInvertMouse.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.invertMouse.tooltip"));
                toggleInvertMouse.AssignBinding(BasisSettingsDefaults.InvertMouse);
            }

            if (isVR)
            {
                AddTurningRows(group);

                PanelDropdown dropdownOneHanded = PanelDropdown.CreateNewEntry(group);
                dropdownOneHanded.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.oneHanded"));
                dropdownOneHanded.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.oneHanded.tooltip"));
                dropdownOneHanded.AssignLocalizedEntries(
                    new List<string> { BasisOneHanded.Auto, BasisOneHanded.Off, BasisOneHanded.Left, BasisOneHanded.Right },
                    new List<string> { "settings.controls.oneHanded.auto", "settings.controls.oneHanded.off", "settings.controls.oneHanded.left", "settings.controls.oneHanded.right" });
                dropdownOneHanded.AssignBinding(BasisSettingsDefaults.OneHandedMode);

                PanelDropdown dropdownDesktopInputInVR = PanelDropdown.CreateNewEntry(group);
                dropdownDesktopInputInVR.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.desktopInputInVR"));
                dropdownDesktopInputInVR.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.desktopInputInVR.tooltip"));
                dropdownDesktopInputInVR.AssignLocalizedEntries(
                    new List<string>
                    {
                        BasisSettingsDefaults.DesktopInputInVR_Adaptive,
                        BasisSettingsDefaults.DesktopInputInVR_AlwaysOn,
                        BasisSettingsDefaults.DesktopInputInVR_Off,
                    },
                    new List<string>
                    {
                        "settings.controls.desktopInputInVR.adaptive",
                        "settings.controls.desktopInputInVR.alwaysOn",
                        "settings.controls.desktopInputInVR.off",
                    });
                dropdownDesktopInputInVR.AssignBinding(BasisSettingsDefaults.DesktopInputInVR);

                PanelToggle toggleQuestControllerFix = PanelToggle.CreateNewEntry(group);
                toggleQuestControllerFix.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.questControllerFix"));
                toggleQuestControllerFix.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.questControllerFix.tooltip"));
                toggleQuestControllerFix.AssignBinding(BasisSettingsDefaults.QuestControllerFix);
            }

            AddMovementRows(group);
        }, true, "settings.controls.turning.title", "settings.controls.movement.title");

        if (isVR)
        {
            BuildPointerSection(container);
        }

        if (isDesktop)
        {
            SettingsProviderKeyboardBindings.BuildKeyboardBindingsUI(tab);
        }

        if (isVR)
        {
            BuildFingerTouchSection(container);
        }

        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            container, BasisLocalization.Get("settings.controls.actionBindings.title"),
            BasisLocalization.Get("settings.controls.actionBindings.description"), group =>
        {
            BuildBindingsUI(group);
        });

        // Grid Snap (placement snapping for held objects)
        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            container, BasisLocalization.Get("settings.developer.gridSnap.title"),
            BasisLocalization.Get("settings.developer.gridSnap.description"), group =>
        {
            PanelToggle toggleForceGridSnap = PanelToggle.CreateNewEntry(group);
            toggleForceGridSnap.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.gridSnap.force"));
            toggleForceGridSnap.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.gridSnap.force.tooltip"));
            toggleForceGridSnap.AssignBinding(BasisSettingsDefaults.ForceGridSnap);

            PanelSlider sliderGridSnapSize = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(
                    BasisLocalization.Get("settings.developer.gridSnap.size"),
                    0.05f, 5f, false, 2, ValueDisplayMode.Meters),
                BasisSettingsDefaults.GridSnapSize);
            sliderGridSnapSize.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.gridSnap.size.tooltip"));

            PanelToggle toggleForceRotationSnap = PanelToggle.CreateNewEntry(group);
            toggleForceRotationSnap.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.gridSnap.forceRotation"));
            toggleForceRotationSnap.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.gridSnap.forceRotation.tooltip"));
            toggleForceRotationSnap.AssignBinding(BasisSettingsDefaults.ForceRotationSnap);

            PanelSlider sliderRotationSnapDegrees = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(
                    BasisLocalization.Get("settings.developer.gridSnap.rotation"),
                    1f, 90f, false, 1, ValueDisplayMode.Degrees),
                BasisSettingsDefaults.RotationSnapDegrees);
            sliderRotationSnapDegrees.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.gridSnap.rotation.tooltip"));

            void ShowSnapSizes()
            {
                sliderGridSnapSize.Descriptor.SetActive(toggleForceGridSnap.Value);
                sliderRotationSnapDegrees.Descriptor.SetActive(toggleForceRotationSnap.Value);
            }
            void ShowSnapSizesAndLayout(bool _)
            {
                ShowSnapSizes();
                group.ForceRebuild();
            }
            ShowSnapSizes();
            toggleForceGridSnap.OnValueChanged += ShowSnapSizesAndLayout;
            toggleForceRotationSnap.OnValueChanged += ShowSnapSizesAndLayout;
        });

        // None of these have a desktop equivalent (no triggers, sticks or slider binds).
        if (isVR)
        {
            BuildAdvancedSection(container);
        }

        if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
        {
            SettingsProviderSpawnAnchors.Build(container, descriptor);
        }

        SettingsProvider.RegisterPageReset("settings.tab.controls", () =>
        {
            ResetControlsDefaults();
            BasisPanelJoystickBind.Clear();
            BasisActionDriver.ResetBindingsToDefaultsAsyncIgnored();
            if (BasisLocalInputActions.Asset != null)
            {
                SettingsProviderKeyboardBindings.ResetAllBindings(BasisLocalInputActions.Asset);
            }
        });

        descriptor.ForceRebuild();
        return tab;
    }
    private static void AddMovementRows(PanelElementDescriptor group)
    {
        PanelDropdown dropdownSettle = PanelDropdown.CreateNewEntry(group);
        dropdownSettle.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.movementSettle"));
        dropdownSettle.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.movementSettle.tooltip"));
        dropdownSettle.AssignLocalizedEntries(
            new List<string>
            {
                BasisSettingsDefaults.MovementSettle_DesktopOnly,
                BasisSettingsDefaults.MovementSettle_Always,
                BasisSettingsDefaults.MovementSettle_Off,
            },
            new List<string>
            {
                "settings.controls.movementSettle.desktopOnly",
                "settings.controls.movementSettle.always",
                "settings.controls.movementSettle.off",
            });
        dropdownSettle.Descriptor.AddSearchWords("settings.controls.movement.title");
        dropdownSettle.AssignBinding(BasisSettingsDefaults.MovementSettle);

        PanelSlider sliderSettleTime = PanelSlider.CreateEntryAndBind(
            group,
            PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.movementSettleTime"), 0.1f, 1f, false, 2, ValueDisplayMode.Raw),
            BasisSettingsDefaults.MovementSettleTime);
        sliderSettleTime.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.movementSettleTime.tooltip"));

        bool SettleCounts() => dropdownSettle.Value == BasisSettingsDefaults.MovementSettle_Always || (dropdownSettle.Value == BasisSettingsDefaults.MovementSettle_DesktopOnly && !BasisDeviceManagement.IsCurrentModeVR());
        sliderSettleTime.Descriptor.SetActive(SettleCounts());
        dropdownSettle.OnValueChanged += _ =>
        {
            sliderSettleTime.Descriptor.SetActive(SettleCounts());
            group.ForceRebuild();
        };
    }
    /// <summary>
    /// Snap turn on/off, then only the one slider that applies: the snap angle, or the smooth
    /// turn speed.
    /// </summary>
    private static void AddTurningRows(PanelElementDescriptor group)
    {
        PanelToggle snapturntoggle = PanelToggle.CreateNewEntry(group);
        snapturntoggle.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.snapTurn.short"));
        snapturntoggle.Descriptor.AddSearchWords("settings.controls.snapTurn", "settings.controls.turning.title");
        snapturntoggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.snapTurn.tooltip"));
        snapturntoggle.AssignBinding(BasisSettingsDefaults.usesnapturn);

        PanelSlider sliderSnapTurnAngle = PanelSlider.CreateEntryAndBind(
            group,
            PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.snapTurnAngle"), 0, 120, true, 0, ValueDisplayMode.Degrees),
            BasisSettingsDefaults.SnapTurnAngle);
        sliderSnapTurnAngle.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.snapTurnAngle.tooltip"));

        PanelSlider sliderSmoothTurnSpeed = PanelSlider.CreateEntryAndBind(
            group,
            PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.smoothTurnSpeed"), 50, 400, true, 0, ValueDisplayMode.Raw),
            BasisSettingsDefaults.SmoothTurnSpeed);
        sliderSmoothTurnSpeed.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.smoothTurnSpeed.tooltip"));

        void ApplyTurnMode(bool snapOn)
        {
            sliderSnapTurnAngle.Descriptor.SetActive(snapOn);
            sliderSmoothTurnSpeed.Descriptor.SetActive(!snapOn);
        }
        ApplyTurnMode(BasisSettingsDefaults.usesnapturn.RawValue);
        snapturntoggle.OnValueChanged += isOn =>
        {
            ApplyTurnMode(isOn);
            group.ForceRebuild();
        };
    }
    /// <summary>
    /// Hand pointer steadiness. The tuning rows only show while smoothing is on.
    /// </summary>
    private static void BuildPointerSection(RectTransform container)
    {
        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            container, BasisLocalization.Get("settings.controls.pointer.title"),
            BasisLocalization.Get("settings.controls.pointer.description"), group =>
        {
            PanelToggle toggleSmoothing = PanelToggle.CreateNewEntry(group);
            toggleSmoothing.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.pointer.smoothing"));
            toggleSmoothing.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.pointer.smoothing.tooltip"));
            toggleSmoothing.AssignBinding(BasisSettingsDefaults.PointerSmoothing);

            PanelSlider sliderStrength = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.pointer.strength"),
                    BasisSettingsDefaults.POINTER_SMOOTHING_STRENGTH_MIN, BasisSettingsDefaults.POINTER_SMOOTHING_STRENGTH_MAX,
                    false, 2, ValueDisplayMode.percentageFromZero),
                BasisSettingsDefaults.PointerSmoothingStrength);
            sliderStrength.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.pointer.strength.tooltip"));

            PanelSlider sliderRelease = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.pointer.release"),
                    BasisSettingsDefaults.POINTER_SMOOTHING_RELEASE_MIN, BasisSettingsDefaults.POINTER_SMOOTHING_RELEASE_MAX,
                    true, 0, ValueDisplayMode.Degrees),
                BasisSettingsDefaults.PointerSmoothingReleaseSpeed);
            sliderRelease.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.pointer.release.tooltip"));

            PanelSlider sliderMaxLag = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.pointer.maxLag"),
                    BasisSettingsDefaults.POINTER_SMOOTHING_MAX_LAG_MIN, BasisSettingsDefaults.POINTER_SMOOTHING_MAX_LAG_MAX,
                    false, 1, ValueDisplayMode.Degrees),
                BasisSettingsDefaults.PointerSmoothingMaxLag);
            sliderMaxLag.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.pointer.maxLag.tooltip"));

            PanelToggle toggleCurvedLine = PanelToggle.CreateNewEntry(group);
            toggleCurvedLine.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.pointer.curvedLine"));
            toggleCurvedLine.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.pointer.curvedLine.tooltip"));
            toggleCurvedLine.AssignBinding(BasisSettingsDefaults.PointerCurvedLine);

            PanelSlider scrollSpeedSlider = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.scrollSpeed"), 20, 300, true, 0, ValueDisplayMode.Raw),
                BasisSettingsDefaults.ScrollSpeed);
            scrollSpeedSlider.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.scrollSpeed.tooltip"));
            scrollSpeedSlider.Descriptor.AddSearchWords("settings.controls.thumbsticks.title");

            PanelToggle toggleSteady = PanelToggle.CreateNewEntry(group);
            toggleSteady.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.pointer.steadyClicking"));
            toggleSteady.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.pointer.steadyClicking.tooltip"));
            toggleSteady.AssignBinding(BasisSettingsDefaults.SteadyClicking);

            void ApplyTuningVisibility(bool smoothingOn)
            {
                sliderStrength.Descriptor.SetActive(smoothingOn);
                sliderRelease.Descriptor.SetActive(smoothingOn);
                sliderMaxLag.Descriptor.SetActive(smoothingOn);
                toggleCurvedLine.Descriptor.SetActive(smoothingOn);
            }
            ApplyTuningVisibility(BasisSettingsDefaults.PointerSmoothing.RawValue);
            toggleSmoothing.OnValueChanged += value =>
            {
                ApplyTuningVisibility(value);
                group.ForceRebuild();
            };
        });
    }
    private static void BuildAdvancedSection(RectTransform container)
    {
        PanelSectionToggle advanced = PanelSectionToggle.CreateNewEntry(container);
        advanced.Descriptor.SetTooltip(BasisLocalization.Get("ui.advanced.tooltip"));
        PanelElementDescriptor group = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(advanced, container, BasisLocalization.Get("ui.advanced"), false);
        group.SetBackgroundVisible(false);

        BuildTriggerSection(group.ContentParent, container);
        BuildThumbstickSection(group.ContentParent, container);
        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            group.ContentParent, BasisLocalization.Get("settings.controls.joystickBind.title"),
            BasisLocalization.Get("settings.controls.joystickBind.description"), BuildJoystickBindSection, container);

        PanelSectionToggleHelpers.FinalizeCollapsibleGroup(advanced, group, false,
            _ => PanelElementDescriptor.RebuildLayoutChain(group.ContentParent, container));
    }
    /// <summary>
    /// VR finger touch, direct fingertip presses on menus (BasisDirectTouch). The tuning rows only
    /// show while the feature is on.
    /// </summary>
    private static void BuildFingerTouchSection(RectTransform container)
    {
        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            container, BasisLocalization.Get("settings.general.fingerTouch.title"),
            BasisLocalization.Get("settings.general.disableVRFingerTouch.description"), group =>
        {
            List<PanelElementDescriptor> tuning = new List<PanelElementDescriptor>();

            PanelToggle toggleDisableVRFingerTouch = PanelToggle.CreateNewEntry(group);
            toggleDisableVRFingerTouch.AssignBinding(BasisSettingsDefaults.DisableVRFingerTouch);
            toggleDisableVRFingerTouch.Descriptor.SetTitle(BasisLocalization.Get("settings.general.disableVRFingerTouch"));
            toggleDisableVRFingerTouch.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.disableVRFingerTouch.tooltip"));

            PanelDropdown dropdownTouchHands = PanelDropdown.CreateNewEntry(group);
            dropdownTouchHands.Descriptor.SetTitle(BasisLocalization.Get("settings.general.fingerTouch.hands"));
            dropdownTouchHands.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.fingerTouch.hands.tooltip"));
            dropdownTouchHands.AssignLocalizedEntries(
                new List<string>
                {
                    BasisSettingsDefaults.FingerTouchHands_Both,
                    BasisSettingsDefaults.FingerTouchHands_Left,
                    BasisSettingsDefaults.FingerTouchHands_Right,
                },
                new List<string>
                {
                    "settings.general.fingerTouch.hands.both",
                    "settings.general.fingerTouch.hands.left",
                    "settings.general.fingerTouch.hands.right",
                });
            dropdownTouchHands.AssignBinding(BasisSettingsDefaults.FingerTouchHands);
            tuning.Add(dropdownTouchHands.Descriptor);

            PanelDropdown dropdownTouchFinger = PanelDropdown.CreateNewEntry(group);
            dropdownTouchFinger.Descriptor.SetTitle(BasisLocalization.Get("settings.general.fingerTouch.finger"));
            dropdownTouchFinger.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.fingerTouch.finger.tooltip"));
            dropdownTouchFinger.AssignLocalizedEntries(
                new List<string>
                {
                    BasisSettingsDefaults.FingerTouchFinger_Index,
                    BasisSettingsDefaults.FingerTouchFinger_Thumb,
                    BasisSettingsDefaults.FingerTouchFinger_Middle,
                    BasisSettingsDefaults.FingerTouchFinger_Ring,
                    BasisSettingsDefaults.FingerTouchFinger_Little,
                },
                new List<string>
                {
                    "settings.general.fingerTouch.finger.index",
                    "settings.general.fingerTouch.finger.thumb",
                    "settings.general.fingerTouch.finger.middle",
                    "settings.general.fingerTouch.finger.ring",
                    "settings.general.fingerTouch.finger.little",
                });
            dropdownTouchFinger.AssignBinding(BasisSettingsDefaults.FingerTouchFinger);
            tuning.Add(dropdownTouchFinger.Descriptor);

            PanelToggle toggleFingerTouchHaptics = PanelToggle.CreateNewEntry(group);
            toggleFingerTouchHaptics.AssignBinding(BasisSettingsDefaults.FingerTouchHaptics);
            toggleFingerTouchHaptics.Descriptor.SetTitle(BasisLocalization.Get("settings.general.fingerTouch.haptics"));
            toggleFingerTouchHaptics.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.fingerTouch.haptics.tooltip"));
            tuning.Add(toggleFingerTouchHaptics.Descriptor);

            tuning.Add(AddMetersSlider(group, "settings.general.fingerTouch.hoverDistance", 0.01f, 0.15f, BasisSettingsDefaults.FingerTouchHoverDistance));
            tuning.Add(AddMetersSlider(group, "settings.general.fingerTouch.pressDepth", 0.002f, 0.05f, BasisSettingsDefaults.FingerTouchPressDepth));
            tuning.Add(AddMetersSlider(group, "settings.general.fingerTouch.releaseDistance", 0.005f, 0.08f, BasisSettingsDefaults.FingerTouchReleaseDistance));
            tuning.Add(AddMetersSlider(group, "settings.general.fingerTouch.radius", 0.001f, 0.05f, BasisSettingsDefaults.FingerTouchRadius));
            tuning.Add(AddMetersSlider(group, "settings.general.fingerTouch.tipOffset", 0f, 0.05f, BasisSettingsDefaults.FingerTouchTipOffset));
            tuning.Add(AddMetersSlider(group, "settings.general.fingerTouch.fingerLength", 0.02f, 0.3f, BasisSettingsDefaults.FingerTouchFingerLength));

            PanelSlider sliderScrollSensitivity = PanelSlider.CreateEntryAndBind(
                group,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.fingerTouch.scrollSensitivity"), 100f, 2000f, true, 0, ValueDisplayMode.Raw),
                BasisSettingsDefaults.FingerTouchScrollSensitivity);
            sliderScrollSensitivity.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.fingerTouch.scrollSensitivity.tooltip"));
            tuning.Add(sliderScrollSensitivity.Descriptor);

            PanelToggle toggleFingerTouchGizmo = SettingsProvider.AddDeveloperGizmoToggle(group, "settings.developer.fingerTouch", BasisSettingsDefaults.GizmoFingerTouch);
            if (toggleFingerTouchGizmo != null)
            {
                tuning.Add(toggleFingerTouchGizmo.Descriptor);
            }

            void ApplyTuningVisibility()
            {
                bool visible = !BasisSettingsDefaults.DisableVRFingerTouch.RawValue;
                for (int i = 0; i < tuning.Count; i++)
                {
                    tuning[i].SetActive(visible);
                }
            }
            ApplyTuningVisibility();
            toggleDisableVRFingerTouch.OnValueChanged += _ =>
            {
                ApplyTuningVisibility();
                group.ForceRebuild();
            };
        });
    }
    /// <summary>
    /// Every trigger threshold in one place: menu clicking first, then the in-world interactions
    /// ordered from the most to the least used.
    /// </summary>
    private static void BuildTriggerSection(RectTransform container, RectTransform page)
    {
        SettingsProviderKeyboardBindings.CreateCollapsibleSection(container, BasisLocalization.Get("settings.controls.triggerPressure.title"), BasisLocalization.Get("settings.controls.triggerPressure.description"), group =>
        {
            PanelElementDescriptor uiClick = SettingsProviderKeyboardBindings.CreateSubGroup(group, BasisLocalization.Get("settings.controls.uiClick.title"));

            PanelSlider clickPressSlider = PanelSlider.CreateEntryAndBind(
                uiClick,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.uiClickPress"), 0.05f, 1f, false, 2, ValueDisplayMode.percentageFromZero),
                BasisSettingsDefaults.UIClickPressThreshold);
            clickPressSlider.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.uiClickPress.tooltip"));

            PanelSlider clickReleaseSlider = PanelSlider.CreateEntryAndBind(
                uiClick,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.uiClickRelease"), 0.05f, 1f, false, 2, ValueDisplayMode.percentageFromZero),
                BasisSettingsDefaults.UIClickReleaseThreshold);
            clickReleaseSlider.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.uiClickRelease.tooltip"));

            void ClampReleaseToPress()
            {
                float press = BasisSettingsDefaults.UIClickPressThreshold.RawValue;
                if (BasisSettingsDefaults.UIClickReleaseThreshold.RawValue <= press)
                {
                    return;
                }
                BasisSettingsDefaults.UIClickReleaseThreshold.SetValue(press);
                clickReleaseSlider.SetValueWithoutNotify(press);
            }

            clickPressSlider.OnValueChanged += _ => ClampReleaseToPress();
            clickReleaseSlider.OnValueChanged += _ => ClampReleaseToPress();

            AddTriggerPressureSlider(group, "grab", BasisSettingsDefaults.TriggerDownThreshold);
            AddTriggerPressureSlider(group, "release", BasisSettingsDefaults.triggerUpThreshold);
            AddTriggerPressureSlider(group, "primaryActivation", BasisSettingsDefaults.InteractableObjectIsTriggered);
            AddTriggerPressureSlider(group, "secondaryActivation", BasisSettingsDefaults.InteractableObjectIsSecondaryTriggered);
            AddTriggerPressureSlider(group, "heldInteraction", BasisSettingsDefaults.InteractableObject);
            AddTriggerPressureSlider(group, "autoHoldDrop", BasisSettingsDefaults.IsHoldDropTriggeredThreshold);
            AddTriggerPressureSlider(group, "jiggleGrab", BasisSettingsDefaults.TriggerDownJiggleThreshold);
            AddTriggerPressureSlider(group, "snapInteractable", BasisSettingsDefaults.SnapInteractableThreshold);
            AddTriggerPressureSlider(group, "playspaceMover", BasisSettingsDefaults.PlaySpaceTriggerThreshold);
            AddTriggerPressureSlider(group, "flyPitch", BasisSettingsDefaults.FlyPitchTriggerThreshold);
            AddTriggerPressureSlider(group, "lookAtPointer", BasisSettingsDefaults.LookAtPointerTriggerThreshold);
            AddTriggerPressureSlider(group, "depthOfField", BasisSettingsDefaults.DepthOfFieldThreshold);
            AddTriggerPressureSlider(group, "calibration", BasisSettingsDefaults.Calibrationtrigger);
        }, page);
    }
    /// <summary>
    /// Every stick deadzone.
    /// </summary>
    private static void BuildThumbstickSection(RectTransform container, RectTransform page)
    {
        SettingsProviderKeyboardBindings.CreateCollapsibleSection(
            container, BasisLocalization.Get("settings.controls.thumbsticks.title"), BasisLocalization.Get("settings.controls.thumbsticks.description"), group =>
        {
            AddPercentSlider(group, "settings.controls.radialDeadZone", 0f, 1f, BasisSettingsDefaults.ControllerDeadZone, "settings.controls.generalDeadzone.description", "settings.controls.generalDeadzone.title");
            AddPercentSlider(group, "settings.controls.xDeadZoneMin", 0f, 1f, BasisSettingsDefaults.Basexdeadzone, "settings.controls.yawComfort.description", "settings.controls.yawComfort.title");
            AddPercentSlider(group, "settings.controls.xGateFullY", 0f, 1f, BasisSettingsDefaults.Extraxdeadzoneatfully, "settings.controls.yawComfort.description", "settings.controls.yawComfort.title");
            AddPercentSlider(group, "settings.controls.gateCurve", 0f, 3f, BasisSettingsDefaults.Wingexponent, "settings.controls.yawComfort.description", "settings.controls.yawComfort.title");
            AddPercentSlider(group, "settings.controls.lookYDeadZone", 0f, 1f, BasisSettingsDefaults.Ydeadzone, "settings.controls.pitchComfort.description", "settings.controls.pitchComfort.title");
        }, page);
    }
    private static PanelElementDescriptor AddMetersSlider(PanelElementDescriptor group, string key, float min, float max, BasisSettingsBinding<float> binding)
    {
        PanelSlider slider = PanelSlider.CreateEntryAndBind(
            group,
            PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(key), min, max, false, 3, ValueDisplayMode.Meters),
            binding);
        slider.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip"));
        return slider.Descriptor;
    }
    private static void AddPercentSlider(PanelElementDescriptor group, string key, float min, float max, BasisSettingsBinding<float> binding, string whyKey, string oldGroupKey)
    {
        PanelSlider slider = PanelSlider.CreateEntryAndBind(
            group,
            PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(key), min, max, false, 3, ValueDisplayMode.Percentage),
            binding);
        slider.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip") + "\n" + BasisLocalization.Get(whyKey));
        slider.Descriptor.AddSearchWords(oldGroupKey);
    }
    /// <summary>
    /// Shows the joystick slider bind (<see cref="BasisPanelJoystickBind"/>). Taking the bind
    /// happens out on the pages themselves — a slider's own options window offers it — so all this
    /// section holds is what is bound right now, a way to give it back, and how fast the stick
    /// moves it.
    /// </summary>
    private static void BuildJoystickBindSection(PanelElementDescriptor group)
    {
        RectTransform parent = group.ContentParent;

        PanelElementDescriptor status = PanelElementDescriptor.CreateNew(
            PanelElementDescriptor.ElementStyles.Group, parent);
        status.SetTitle(BasisLocalization.Get("settings.controls.joystickBind.status"));

        PanelButton unbindButton = PanelButton.CreateNew(parent);
        Basis.Scripts.UI.BasisExactClick.Mark(unbindButton);
        unbindButton.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.joystickBind.unbind"));
        unbindButton.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.joystickBind.unbind.tooltip"));
        unbindButton.OnClicked += BasisPanelJoystickBind.Clear;

        PanelSlider sweepSlider = PanelSlider.CreateEntryAndBind(
            parent,
            PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.controls.joystickBind.sweep"), 0.5f, 20f, false, 1, ValueDisplayMode.Raw),
            BasisSettingsDefaults.JoystickBindSweepSeconds);
        sweepSlider.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.joystickBind.sweep.tooltip"));

        void Refresh()
        {
            // The page is rebuilt each time the tab opens; a build that has since been torn down
            // drops itself here rather than needing a teardown hook of its own.
            if (unbindButton == null)
            {
                BasisPanelJoystickBind.StateChanged -= Refresh;
                return;
            }

            status.SetDescription(BasisPanelJoystickBind.StatusText);

            // Greyed rather than hidden: expanding the section re-activates everything under it,
            // which would put a hidden row back whether or not anything is bound.
            bool bound = BasisPanelJoystickBind.HasBinding;
            unbindButton.SetInteractable(bound, bound ? null : BasisLocalization.Get("settings.controls.joystickBind.status.none"));
            group.ForceRebuild();
        }

        BasisPanelJoystickBind.StateChanged += Refresh;
        Refresh();
    }
    private static void ResetControlsDefaults()
    {
        BasisSettingsDefaults.MovementSettle.ResetToDefault();
        BasisSettingsDefaults.MovementSettleTime.ResetToDefault();
        BasisSettingsDefaults.ForceGridSnap.ResetToDefault();
        BasisSettingsDefaults.GridSnapSize.ResetToDefault();
        BasisSettingsDefaults.ForceRotationSnap.ResetToDefault();
        BasisSettingsDefaults.RotationSnapDegrees.ResetToDefault();
        BasisSettingsDefaults.DominantHand.ResetToDefault();
        BasisSettingsDefaults.OneHandedMode.ResetToDefault();
        BasisSettingsDefaults.DesktopInputInVR.ResetToDefault();
        BasisSettingsDefaults.QuestControllerFix.ResetToDefault();
        BasisSettingsDefaults.DevGenericInputNames.ResetToDefault();
        BasisSettingsDefaults.InvertMouse.ResetToDefault();
        BasisSettingsDefaults.mousesensitivty.ResetToDefault();
        BasisSettingsDefaults.usesnapturn.ResetToDefault();
        BasisSettingsDefaults.SnapTurnAngle.ResetToDefault();
        BasisSettingsDefaults.SmoothTurnSpeed.ResetToDefault();
        BasisSettingsDefaults.PointerSmoothing.ResetToDefault();
        BasisSettingsDefaults.PointerSmoothingStrength.ResetToDefault();
        BasisSettingsDefaults.PointerSmoothingReleaseSpeed.ResetToDefault();
        BasisSettingsDefaults.PointerSmoothingMaxLag.ResetToDefault();
        BasisSettingsDefaults.PointerCurvedLine.ResetToDefault();
        BasisSettingsDefaults.SteadyClicking.ResetToDefault();
        BasisSettingsDefaults.ScrollSpeed.ResetToDefault();
        BasisSettingsDefaults.ControllerDeadZone.ResetToDefault();
        BasisSettingsDefaults.Basexdeadzone.ResetToDefault();
        BasisSettingsDefaults.Extraxdeadzoneatfully.ResetToDefault();
        BasisSettingsDefaults.Wingexponent.ResetToDefault();
        BasisSettingsDefaults.Ydeadzone.ResetToDefault();
        BasisSettingsDefaults.DisableVRFingerTouch.ResetToDefault();
        BasisSettingsDefaults.FingerTouchFinger.ResetToDefault();
        BasisSettingsDefaults.FingerTouchHands.ResetToDefault();
        BasisSettingsDefaults.FingerTouchTipOffset.ResetToDefault();
        BasisSettingsDefaults.FingerTouchFingerLength.ResetToDefault();
        BasisSettingsDefaults.FingerTouchRadius.ResetToDefault();
        BasisSettingsDefaults.FingerTouchHoverDistance.ResetToDefault();
        BasisSettingsDefaults.FingerTouchPressDepth.ResetToDefault();
        BasisSettingsDefaults.FingerTouchReleaseDistance.ResetToDefault();
        BasisSettingsDefaults.FingerTouchScrollSensitivity.ResetToDefault();
        BasisSettingsDefaults.FingerTouchHaptics.ResetToDefault();
        BasisSettingsDefaults.GizmoFingerTouch.ResetToDefault();
        BasisSettingsDefaults.SpawnAnchorHandles.ResetToDefault();
        BasisSettingsDefaults.SpawnAnchorSeatOnSurface.ResetToDefault();
        BasisSettingsDefaults.SpawnAnchorPositionSnap.ResetToDefault();
        BasisSettingsDefaults.SpawnAnchorPositionSnapSize.ResetToDefault();
        BasisSettingsDefaults.SpawnAnchorRotationSnap.ResetToDefault();
        BasisSettingsDefaults.SpawnAnchorRotationSnapDegrees.ResetToDefault();
        BasisSettingsDefaults.UIClickPressThreshold.ResetToDefault();
        BasisSettingsDefaults.UIClickReleaseThreshold.ResetToDefault();
        BasisSettingsDefaults.DepthOfFieldThreshold.ResetToDefault();
        BasisSettingsDefaults.LookAtPointerTriggerThreshold.ResetToDefault();
        BasisSettingsDefaults.FlyPitchTriggerThreshold.ResetToDefault();
        BasisSettingsDefaults.SnapInteractableThreshold.ResetToDefault();
        BasisSettingsDefaults.TriggerDownThreshold.ResetToDefault();
        BasisSettingsDefaults.TriggerDownJiggleThreshold.ResetToDefault();
        BasisSettingsDefaults.InteractableObject.ResetToDefault();
        BasisSettingsDefaults.InteractableObjectIsTriggered.ResetToDefault();
        BasisSettingsDefaults.InteractableObjectIsSecondaryTriggered.ResetToDefault();
        BasisSettingsDefaults.IsHoldDropTriggeredThreshold.ResetToDefault();
        BasisSettingsDefaults.PlaySpaceTriggerThreshold.ResetToDefault();
        BasisSettingsDefaults.Calibrationtrigger.ResetToDefault();
        BasisSettingsDefaults.triggerUpThreshold.ResetToDefault();
        BasisSettingsDefaults.JoystickBindSweepSeconds.ResetToDefault();
    }
    private static void AddTriggerPressureSlider(PanelElementDescriptor group,string key, BasisSettingsBinding<float> binding)
    {
        string localizationKey = "settings.controls.triggerPressure." + key;
        PanelSlider slider = PanelSlider.CreateEntryAndBind(
            group,
            PanelSlider.SliderSettings.Advanced(
                BasisLocalization.Get(localizationKey),
                0.05f,
                1f,
                false,
                2,
                ValueDisplayMode.percentageFromZero),
            binding);
        slider.Descriptor.SetTooltip(BasisLocalization.Get(localizationKey + ".tooltip"));
    }
    private static void BuildBindingsUI(PanelElementDescriptor section)
    {
        RectTransform container = section.ContentParent;
        const int handRoles = 2;
        var roles = ((BasisBoneTrackedRole[])Enum.GetValues(typeof(BasisBoneTrackedRole)))
            .OrderBy(r => r == BasisBoneTrackedRole.LeftHand || r == BasisBoneTrackedRole.RightHand ? 0 : 1).ToArray();
        var roleNames = roles.Select(BodyRoleLabel).ToArray();

        var actions = ((ActionId[])Enum.GetValues(typeof(ActionId)))
            .Where(a => a != ActionId.Count)
            .ToArray();

        var actionNames = actions.Select(a => PrettyEnumName(a.ToString())).ToList();
        var actionKeys = actions.Select(a => "settings.controls.actionId." + LowerFirst(a.ToString())).ToList();

        // Bindings are saved per device mode. The current mode is edited live; any other mode is
        // read from and written to its own file, and takes effect the next time that mode starts.
        var modes = new List<string> { BasisConstants.Desktop, BasisConstants.OpenVRLoader, BasisConstants.OpenXRLoader, BasisConstants.WebXRLoader };
        var modeLabels = new List<string>
        {
            BasisLocalization.Get("settings.platform.mode.desktop"),
            BasisLocalization.Get("settings.platform.mode.openvr"),
            BasisLocalization.Get("settings.platform.mode.openxr"),
            BasisLocalization.Get("settings.platform.mode.webxr"),
        };
        string currentMode = BasisDeviceManagement.StaticCurrentMode;
        if (!modes.Contains(currentMode))
        {
            modes.Insert(0, currentMode);
            modeLabels.Insert(0, currentMode);
        }

        var selectorGroup = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);

        PanelDropdown modeDropdown = PanelDropdown.CreateNewEntry(selectorGroup.ContentParent);
        modeDropdown.Descriptor.SetTitle(BasisLocalization.Get("settings.platform.deviceMode"));
        modeDropdown.AssignEntries(modes, modeLabels);
        modeDropdown.SetValueWithoutNotify(currentMode);

        PanelDropdown actionDropdown = PanelDropdown.CreateNewEntry(selectorGroup.ContentParent);
        actionDropdown.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.action"));
        actionDropdown.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.action.tooltip"));
        if (actionNames.Count > 0)
        {
            actionDropdown.AssignEntries(actionNames, ActionLabels(actions, actionKeys, roles, BasisSettingsDefaults.DevGenericInputNames.RawValue || currentMode != BasisActionDriver.BindingsMode), ActionTooltips(actionKeys));
            actionDropdown.SetValueWithoutNotify(actionNames[0]);
        }

        var rolesGroup = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
        rolesGroup.SetTitle(BasisLocalization.Get("settings.controls.roles"));

        var roleToggles = new PanelToggle[roles.Length];

        bool updatingUI = false;
        ActionId currentAction = actions.Length > 0 ? actions[0] : ActionId.Count;
        string editMode = null;
        string wantedMode = currentMode;
        int modeReads = 0;
        // Bindings of the selected mode while it is not the live one; null means edit the driver.
        Dictionary<ActionId, HashSet<BasisBoneTrackedRole>> detached = null;

        bool IsLive(string mode) => mode != null && string.Equals(mode, BasisActionDriver.BindingsMode, StringComparison.Ordinal);

        bool IsGone() => rolesGroup == null || rolesGroup.IsReleased;

        // Runtime names only describe the controllers in hand, so another mode's bindings keep the generic labels.
        void RefreshActionLabels(bool generic)
        {
            actionDropdown.AssignEntries(actionNames, ActionLabels(actions, actionKeys, roles, generic || detached != null || !IsLive(editMode)), ActionTooltips(actionKeys));
        }

        if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
        {
            PanelToggle genericNamesToggle = PanelToggle.CreateNewEntry(selectorGroup.ContentParent);
            genericNamesToggle.Descriptor.SetTitle(BasisLocalization.Get("settings.controls.genericInputNames"));
            genericNamesToggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.controls.genericInputNames.tooltip"));
            genericNamesToggle.AssignBinding(BasisSettingsDefaults.DevGenericInputNames);
            genericNamesToggle.OnValueChanged += RefreshActionLabels;
        }

        async void ShowMode(string mode)
        {
            int read = ++modeReads;
            wantedMode = mode;
            Dictionary<ActionId, HashSet<BasisBoneTrackedRole>> loaded = null;
            if (!IsLive(mode))
            {
                loaded = await BasisActionDriver.ReadBindingsForMode(mode);
                if (read != modeReads || IsGone())
                {
                    return;
                }
                if (IsLive(mode))
                {
                    loaded = null;
                }
            }
            editMode = mode;
            detached = loaded;
            int modeIndex = modes.IndexOf(mode);
            string modeLabel = modeIndex >= 0 ? modeLabels[modeIndex] : mode;
            selectorGroup.SetDescription(detached != null ? BasisLocalization.Get("settings.controls.actionBindings.otherMode", modeLabel) : null);
            RefreshActionLabels(BasisSettingsDefaults.DevGenericInputNames.RawValue);
            RefreshRoleToggles();
        }

        // What the selected action is bound to, readable without scrolling the whole role list.
        void RefreshSummary()
        {
            var bound = new List<string>();
            for (int i = 0; i < roles.Length; i++)
            {
                if (roleToggles[i] != null && roleToggles[i].Value)
                {
                    bound.Add(roleNames[i]);
                }
            }
            rolesGroup.SetDescription(bound.Count > 0
                ? BasisLocalization.Get("settings.controls.roles.boundTo", string.Join(", ", bound))
                : BasisLocalization.Get("settings.controls.roles.none"));
            section.ForceRebuild();
        }

        void RefreshRoleToggles()
        {
            updatingUI = true;
            for (int i = 0; i < roles.Length; i++)
            {
                bool bound = detached != null
                    ? detached.TryGetValue(currentAction, out var set) && set.Contains(roles[i])
                    : BasisActionDriver.GetBindings(currentAction).Contains(roles[i]);
                roleToggles[i].SetValueWithoutNotify(bound);
            }
            updatingUI = false;
            RefreshSummary();
        }

        PanelSectionToggle otherParts = null;
        int otherPartsStart = 0;
        for (int i = 0; i < roles.Length; i++)
        {
            var role = roles[i];
            if (i == handRoles)
            {
                otherParts = PanelSectionToggle.CreateNewEntry(rolesGroup.ContentParent);
                otherParts.SetTitle(BasisLocalization.Get("settings.controls.roles.other"));
                otherPartsStart = rolesGroup.ContentParent.childCount;
            }

            PanelToggle t = PanelToggle.CreateNewEntry(rolesGroup.ContentParent);
            t.Descriptor.SetTitle(roleNames[i]);
            string roleName = roleNames[i];
            t.ShareHooks = new PanelShareHooks
            {
                Key = () => wantedMode != null && currentAction != ActionId.Count ? BindingShareKey(wantedMode, currentAction, role) : null,
                Title = () =>
                {
                    int index = Array.IndexOf(actions, currentAction);
                    return index >= 0 ? $"{BasisLocalization.Get(actionKeys[index])} \u203a {roleName}" : roleName;
                },
                Match = key =>
                {
                    if (!TryReadBindingShareKey(key, out string mode, out ActionId action, out BasisBoneTrackedRole sharedRole) || sharedRole != role || !modes.Contains(mode))
                    {
                        return false;
                    }
                    int index = Array.IndexOf(actions, action);
                    if (index < 0)
                    {
                        return false;
                    }
                    if (modeDropdown.Value != mode)
                    {
                        modeDropdown.ApplyDrivenValue(mode);
                    }
                    if (currentAction != action)
                    {
                        actionDropdown.ApplyDrivenValue(actionNames[index]);
                    }
                    return true;
                },
            };

            t.OnValueChanged += async isOn =>
            {
                if (updatingUI)
                {
                    return;
                }

                RefreshSummary();
                string mode = editMode;
                var map = detached;
                if (map == null)
                {
                    if (!IsLive(mode))
                    {
                        ShowMode(wantedMode);
                        return;
                    }

                    if (isOn)
                    {
                        BasisActionDriver.Bind(currentAction, role);
                    }
                    else
                    {
                        BasisActionDriver.Unbind(currentAction, role);
                    }

                    await BasisActionDriver.SaveFromDriver();
                    return;
                }

                if (!map.TryGetValue(currentAction, out var set))
                {
                    set = new HashSet<BasisBoneTrackedRole>();
                    map[currentAction] = set;
                }
                if (isOn)
                {
                    set.Add(role);
                }
                else
                {
                    set.Remove(role);
                }

                await BasisActionDriver.WriteBindingsForMode(mode, map);
            };

            roleToggles[i] = t;
        }
        PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(otherParts, rolesGroup.ContentParent, otherPartsStart, false,
            _ => PanelElementDescriptor.RebuildLayoutChain(rolesGroup.ContentParent, section.rectTransform));

        actionDropdown.OnValueChanged += value =>
        {
            int index = actionNames.IndexOf(value);
            if (index < 0)
            {
                return;
            }
            currentAction = actions[index];
            RefreshRoleToggles();
        };

        modeDropdown.OnValueChanged += ShowMode;

        Action<string> rederive = null;
        void Unsubscribe()
        {
            BasisDeviceManagement.OnBootModeChanged -= rederive;
            BasisActionDriver.OnBindingsLoaded -= rederive;
        }
        rederive = _ =>
        {
            if (IsGone())
            {
                Unsubscribe();
                return;
            }
            ShowMode(wantedMode);
        };
        BasisDeviceManagement.OnBootModeChanged += rederive;
        BasisActionDriver.OnBindingsLoaded += rederive;
        rolesGroup.OnInstanceReleased += Unsubscribe;

        ShowMode(currentMode);
    }
    private const string BindingSharePrefix = "controls.binding";

    private static string BindingShareKey(string mode, ActionId action, BasisBoneTrackedRole role) => $"{BindingSharePrefix}>{mode}>{action}>{role}";

    private static bool TryReadBindingShareKey(string key, out string mode, out ActionId action, out BasisBoneTrackedRole role)
    {
        mode = null;
        action = ActionId.Count;
        role = default;
        string[] parts = key != null ? key.Split('>') : null;
        if (parts == null || parts.Length != 4 || parts[0] != BindingSharePrefix || string.IsNullOrEmpty(parts[1]))
        {
            return false;
        }
        mode = parts[1];
        return Enum.TryParse(parts[2], false, out action) && action != ActionId.Count && Enum.IsDefined(typeof(ActionId), action)
            && Enum.TryParse(parts[3], false, out role) && Enum.IsDefined(typeof(BasisBoneTrackedRole), role);
    }

    private static List<string> ActionTooltips(List<string> actionKeys)
    {
        var tooltips = new List<string>(actionKeys.Count);
        bool any = false;
        for (int i = 0; i < actionKeys.Count; i++)
        {
            bool found = BasisLocalization.TryGet(actionKeys[i] + ".tooltip", out string tooltip);
            tooltips.Add(found ? tooltip : null);
            any |= found;
        }
        return any ? tooltips : null;
    }
    private static List<string> ActionLabels(ActionId[] actions, List<string> actionKeys, BasisBoneTrackedRole[] roles, bool generic)
    {
        var labels = new List<string>(actions.Length);
        for (int i = 0; i < actions.Length; i++)
        {
            string inputName = generic ? null : RuntimeInputName(actions[i], roles);
            labels.Add(inputName != null
                ? BasisLocalization.Get("settings.controls.actionIdNamed." + LowerFirst(actions[i].ToString()), inputName)
                : BasisLocalization.Get(actionKeys[i]));
        }
        return labels;
    }
    // The name each runtime gives the input behind an action, read from the devices on the roles the action is
    // bound to (both hands when it is unbound). Left and right differ on some controllers (X / A), so both show.
    private static string RuntimeInputName(ActionId action, BasisBoneTrackedRole[] roles)
    {
        if (!TryGetActionInputKey(action, out BasisInteractableObject.BasisInputKey key))
        {
            return null;
        }
        IReadOnlyList<BasisBoneTrackedRole> bound = BasisActionDriver.GetBindings(action);
        var names = new List<string>(2);
        for (int i = 0; i < roles.Length; i++)
        {
            BasisBoneTrackedRole role = roles[i];
            bool wanted = bound.Count > 0 ? bound.Contains(role) : role == BasisBoneTrackedRole.LeftHand || role == BasisBoneTrackedRole.RightHand;
            if (wanted && BasisInputDisplayNames.TryGet(role, key, out string name) && !names.Contains(name))
            {
                names.Add(name);
            }
        }
        return names.Count > 0 ? string.Join(" / ", names) : null;
    }
    public static bool TryGetActionInputKey(ActionId action, out BasisInteractableObject.BasisInputKey key)
    {
        switch (action)
        {
            case ActionId.JumpOnPrimaryButton:
            case ActionId.ToggleMicOnPrimaryReleaseIfNoHover: key = BasisInteractableObject.BasisInputKey.PrimaryButtonGetState; return true;
            case ActionId.ToggleHamburgerOnSecondaryRelease: key = BasisInteractableObject.BasisInputKey.SecondaryButtonGetState; return true;
            case ActionId.DescendOnGripButton: key = BasisInteractableObject.BasisInputKey.GripButton; return true;
            case ActionId.RotateFromPrimary2DAxis:
            case ActionId.SetMovementVectorFromPrimary2DAxis:
            case ActionId.SetMovementSpeedMultiplierFromPrimary2DAxis: key = BasisInteractableObject.BasisInputKey.Primary2DAxis; return true;
            default: key = default; return false;
        }
    }
    public static string BodyRoleLabel(BasisBoneTrackedRole role) => BasisLocalization.Get("ui.bodyRole." + LowerFirst(role.ToString()));
    private static string LowerFirst(string value) => string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value.Substring(1);
    private static string PrettyEnumName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) { return raw; }
        var chars = new List<char>(raw.Length + 8);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(raw[i - 1]) || (i + 1 < raw.Length && char.IsLower(raw[i + 1]))))
            {
                chars.Add(' ');
            }
            chars.Add(c);
        }
        return new string(chars.ToArray());
    }
}
