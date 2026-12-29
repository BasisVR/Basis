using Basis.Scripts.Avatar;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI
{
    public class CalibrationProvider : BasisMenuActionProvider<BasisMainMenu>
    {
        [RuntimeInitializeOnLoadMethod]
        public static void AddToMenu()
        {
            BasisMenuBase<BasisMainMenu>.AddProvider(new CalibrationProvider());
        }

        public override string Title => BasisLocalization.Get("menu.provider.calibration");
        public override string IconAddress => AddressableAssets.Sprites.Calibrate;
        public override int Order => 70;

        public override bool Hidden => false;

        private readonly Dictionary<BasisInput, Action> _triggerDelegates = new();

        private BasisInput _leftHand;
        private BasisInput _rightHand;

        private bool _leftPressed;
        private bool _rightPressed;
        private bool _calibrated;

        public PanelButton Button;
        private PanelElementDescriptor _reportGroup;
        public override void RunAction()
        {
            if (BasisMainMenu.ActiveMenuTitle == Title)
            {
                BasisMainMenu.CloseActivePanel();
                return;
            }

            BasisMenuPanel panel = BasisMainMenu.CreateActiveMenu(
                new BasisMenuPanel.PanelData
                {
                    Title = this.Title,
                    PanelSize = new Vector2(587, 1025),
                    PanelPosition = new Vector3(456, 25, 0),
                },
                BasisMenuPanel.PanelStyles.Page);
            BoundButton?.BindActiveStateToAddressablesInstance(panel);
            panel.OnInstanceReleased += OnPanelReleased;

            RectTransform container = panel.Descriptor.ContentParent;

            PanelElementDescriptor layout = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewVertical, container);
            container = layout.ContentParent;

            Button = PanelButton.CreateNew(PanelButton.ButtonStyles.Default, container);
            Button.OnClicked += OnCalibrateButtonClicked;
            Button.Descriptor.SetTitle(BasisLocalization.Get("calibration.calibrate"));
            Button.Descriptor.SetTooltip(BasisLocalization.Get("calibration.calibrate.tooltip"));
            Button.Descriptor.Layout.minHeight = CalibrateButtonHeight;
            Button.ButtonStyling.SetStyle("Button Standard");

            // Sizing no longer needs the T-pose ritual — that is for assigning full-body trackers and
            // capturing their offsets. Measuring the player only needs them to stand tall and reach out
            // once, which the sampler picks up on its own, so it gets its own low-friction button. For a
            // desktop or 3-point player this is the only calibration they ever needed.
            PanelButton measureButton = PanelButton.CreateNew(PanelButton.ButtonStyles.Default, container);
            measureButton.OnClicked += OnMeasureMeClicked;
            measureButton.Descriptor.SetTitle(BasisLocalization.Get("calibration.measureMe"));
            measureButton.Descriptor.SetTooltip(BasisLocalization.Get("calibration.measureMe.tooltip"));

            RectTransform page = container;
            container = AddCard(page);

            // The single most reliable measurement available, and the only one a permanently-seated
            // player has: their own answer.
            var heightField = PanelTextField.CreateNewEntry(container);
            heightField.Descriptor.SetTitle(BasisLocalization.Get("settings.calibration.yourHeight"));
            heightField.Descriptor.SetTooltip(BasisLocalization.Get("settings.calibration.yourHeight.tooltip"));
            heightField.SetPlaceholder(BasisLocalization.Get("settings.calibration.yourHeight.placeholder"));
            heightField.SetValueWithoutNotify(BasisStatedHeight.FormatCompact(BasisStatedHeight.Meters));
            heightField.OnValueChanged += text => OnStatedHeightEntered(heightField, text);

            // See-through calibration mirror (implementation registers from the examples assembly):
            // shows only your avatar + calibration visuals, and unlike the pinned Personal Mirror it
            // spawns without closing the menu. Off by default.
            if (BasisCalibrationMirrorService.Available)
            {
                IBasisCalibrationMirror mirror = BasisCalibrationMirrorService.Provider;

                if (BasisSettingsDefaults.CalibrationMirror.RawValue && !mirror.IsUp)
                {
                    mirror.Summon();
                }

                var mirrorToggle = PanelToggle.CreateNewEntry(container);
                mirrorToggle.Descriptor.SetTitle(BasisLocalization.Get("calibration.mirror"));
                mirrorToggle.Descriptor.SetTooltip(BasisLocalization.Get("calibration.mirror.tooltip"));
                mirrorToggle.SetValueWithoutNotify(mirror.IsUp);

                mirrorToggle.OnValueChanged += value =>
                {
                    if (value)
                    {
                        mirror.Summon();
                    }
                    else
                    {
                        mirror.Hide();
                    }
                    BasisSettingsDefaults.CalibrationMirror.SetValue(mirror.IsUp);
                    mirrorToggle.SetValueWithoutNotify(mirror.IsUp);
                };
            }

            container = AddCard(page);

            // Seated/standing stays out front: it is the one mode that changes what every other
            // control below is even doing.
            var seatedModeDropdown = PanelDropdown.CreateNewEntry(container);
            seatedModeDropdown.Descriptor.SetTitle(BasisLocalization.Get("settings.bodyTracking.seatedMode"));
            seatedModeDropdown.Descriptor.SetTooltip(BasisLocalization.Get("settings.bodyTracking.seatedMode.tooltip"));
            seatedModeDropdown.AssignLocalizedEntries(
                new List<string> { SettingsProviderIK.SeatedMode_Standing, SettingsProviderIK.SeatedMode_Seated },
                new List<string> { "settings.bodyTracking.seatedMode.standing", "settings.bodyTracking.seatedMode.seated" });
            seatedModeDropdown.AssignBinding(BasisSettingsDefaults.SitStand);
            NarrowDropdownForPanel(seatedModeDropdown);

            var spineLockDropdown = PanelDropdown.CreateNewEntry(container);
            spineLockDropdown.Descriptor.SetTitle(BasisLocalization.Get("settings.bodyTracking.spineLockMode"));
            spineLockDropdown.Descriptor.SetTooltip(BasisLocalization.Get("settings.bodyTracking.spineLockMode.tooltip"));
            spineLockDropdown.AssignLocalizedEntries(
                new List<string> { SpineLock_Hips, SpineLock_Head, SpineLock_Both },
                new List<string> { "settings.bodyTracking.spineLock.hips", "settings.bodyTracking.spineLock.head", "settings.bodyTracking.spineLock.both" },
                new List<string> { "settings.bodyTracking.spineLock.hips.tooltip", "settings.bodyTracking.spineLock.head.tooltip", "settings.bodyTracking.spineLock.both.tooltip" });
            spineLockDropdown.SetValueWithoutNotify(BasisSettingsDefaults.FBIKLockBoth.RawValue ? SpineLock_Both : BasisSettingsDefaults.FBIKLockHips.RawValue ? SpineLock_Hips : SpineLock_Head);
            spineLockDropdown.OnValueChanged += value =>
            {
                BasisSettingsDefaults.FBIKLockBoth.SetValue(value == SpineLock_Both);
                BasisSettingsDefaults.FBIKLockHips.SetValue(value != SpineLock_Head);
            };
            NarrowDropdownForPanel(spineLockDropdown);

            // How the avatar is sized against the player, by eye height or by arms, with
            // the arm ratio right under it. Auto picks arms in 3-point and eye height in full body.
            var scalingModeDropdown = PanelDropdown.CreateNewEntry(container);
            scalingModeDropdown.Descriptor.SetTitle(BasisLocalization.Get("settings.bodyTracking.ikMode"));
            scalingModeDropdown.Descriptor.SetTooltip(BasisLocalization.Get("settings.bodyTracking.ikMode.tooltip"));
            scalingModeDropdown.AssignLocalizedEntries(
                new List<string> { "Auto", "Eye Height", "Arm Distance", "Best Fit" },
                new List<string> { "settings.bodyTracking.ikMode.auto", "settings.bodyTracking.ikMode.eyeHeight", "settings.bodyTracking.ikMode.armDistance", "settings.bodyTracking.ikMode.bestFit" },
                new List<string> { "settings.bodyTracking.ikMode.auto.tooltip", "settings.bodyTracking.ikMode.eyeHeight.tooltip", "settings.bodyTracking.ikMode.armDistance.tooltip", "settings.bodyTracking.ikMode.bestFit.tooltip" });
            scalingModeDropdown.AssignBinding(BasisSettingsDefaults.IKMode);
            NarrowDropdownForPanel(scalingModeDropdown);

            PanelSlider armRatioSlider = SettingsProviderIK.CreateArmRatioSlider(container, true);

            // The mode is moot in seated mode (a fixed height is used). The arm ratio only matters
            // when arms take part in the sizing, so it hides when Eye Height alone is chosen.
            void UpdateScalingControls()
            {
                bool isSeated = seatedModeDropdown.Value == SettingsProviderIK.SeatedMode_Seated;
                scalingModeDropdown.SetInteractable(!isSeated,
                    isSeated ? BasisLocalization.Get("settings.bodyTracking.ikMode.disabledSeated") : null);
                if (armRatioSlider != null)
                {
                    bool eyeHeightOnly = string.Equals(scalingModeDropdown.Value, "eye height", StringComparison.OrdinalIgnoreCase);
                    armRatioSlider.gameObject.SetActive(!eyeHeightOnly);
                }
            }
            void UpdateScalingControlsAndLayout()
            {
                UpdateScalingControls();
                PanelElementDescriptor.RebuildLayoutChain(container, page);
            }
            seatedModeDropdown.OnValueChanged += _ => UpdateScalingControlsAndLayout();
            scalingModeDropdown.OnValueChanged += _ => UpdateScalingControlsAndLayout();
            UpdateScalingControls();

            // Everything a player only touches when the automatic fit is not doing what they want.
            // Collapsed by default so the panel is a Calibrate button, a Measure Me button and a mode.
            // The report lives in there, so drop the previous panel's reference whether or not the
            // section rebuilds it.
            _reportGroup = null;
            PanelSectionToggle advanced = SettingsProviderGraphicsRows.AddGroup(page, page, "ui.advanced", BuildAdvancedSection);
            void ShowSaved() => advanced.SetState(BasisAvatarIKStageCalibration.Persistence.HasSaved ? null : BasisLocalization.Get("settings.bodyTracking.rememberCalibration.forget.none"));
            BasisAvatarIKStageCalibration.Persistence.OnChanged += ShowSaved;
            advanced.OnInstanceReleased += () => BasisAvatarIKStageCalibration.Persistence.OnChanged -= ShowSaved;
            ShowSaved();
        }

        private const float CalibrateButtonHeight = 88f;
        private const int CardPadding = 8;

        /// <summary>A card without a heading. Its edge is thin because the window is narrow.</summary>
        private static RectTransform AddCard(RectTransform page)
        {
            PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, page);
            if (card.Header != null)
            {
                card.Header.gameObject.SetActive(false);
            }
            if (card.rectTransform.TryGetComponent(out UnityEngine.UI.HorizontalOrVerticalLayoutGroup rows))
            {
                rows.padding = new RectOffset(CardPadding, CardPadding, CardPadding, CardPadding);
            }
            return card.ContentParent;
        }

        private const string SpineLock_Hips = "hips";
        private const string SpineLock_Head = "head";
        private const string SpineLock_Both = "both";

        private void BuildAdvancedSection(RectTransform container)
        {
            // Calibration quality report — filled in after a calibration completes.
            _reportGroup = null;
            if (BasisSettingsDefaults.DevShowCalibrationDebug.RawValue)
            {
                _reportGroup = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
                _reportGroup.SetTitle(BasisLocalization.Get("calibration.report.title"));
                _reportGroup.SetDescription(BasisCalibrationQualityReport.HasReport ? BasisCalibrationQualityReport.BuildSummary() : BasisLocalization.Get("calibration.report.empty"));
            }

            SettingsProviderIK.CreateRememberCalibrationControls(container);
            SettingsProviderIK.CreateCalibrationToleranceSlider(container, true);

            // Lock-in guides toggle (shrinking spheres + foot-forward guide while calibrating).
            if (BasisSettingsDefaults.DevShowCalibrationDebug.RawValue)
            {
                var lockInGuidesToggle = PanelToggle.CreateNewEntry(container);
                lockInGuidesToggle.Descriptor.SetTitle(BasisLocalization.Get("calibration.lockInGuides"));
                lockInGuidesToggle.Descriptor.SetTooltip(BasisLocalization.Get("calibration.lockInGuides.tooltip"));
                lockInGuidesToggle.SetValueWithoutNotify(BasisCalibrationLockInVisualizer.Enabled);
                lockInGuidesToggle.OnValueChanged += value => BasisCalibrationLockInVisualizer.Enabled = value;
            }
        }

        private static string FormatScaleMeters(float meters) => meters.ToString("0.##") + " m";

        private const float CalibrationDropdownMinWidth = 260f;

        // The dropdown control prefab is sized for the wide settings page; in the slim calibration panel its
        // label gets squished. Inset the control's left edge (the RectTransform "Left" field) so the title has room.
        private const float CalibrationDropdownLeftInset = 200f;
        private static void NarrowDropdownForPanel(PanelDropdown dropdown)
        {
            if (dropdown == null || dropdown.DropdownComponent == null)
            {
                return;
            }
            for (Transform t = dropdown.DropdownComponent.transform; t != null; t = t.parent)
            {
                foreach (UnityEngine.UI.LayoutElement element in t.GetComponents<UnityEngine.UI.LayoutElement>())
                {
                    if (element.minWidth > CalibrationDropdownMinWidth)
                    {
                        element.minWidth = CalibrationDropdownMinWidth;
                    }
                }
                if (t == dropdown.transform)
                {
                    break;
                }
            }
        }

        private void OnCalibrateButtonClicked()
        {
            if (BasisDeviceManagement.IsUserInDesktop() && _triggerDelegates.Count > 0 && !_calibrated)
            {
                OnTriggersConfirmed();
                return;
            }

            Calibrate();
        }

        private void OnMeasureMeClicked()
        {
            BasisBodyEvidenceSampler.ResetEvidence();
            BasisHeightDriver.BeginMeasureWindow();
            BasisHeightDriver.HasGenuinePlayerEyeHeight = false;
            BasisHeightDriver.CapturePlayerHeight();
            BasisHeightDriver.PersistCalibratedBodySize();
            BasisHeightDriver.ApplyScaleAndHeight();

            BasisNotificationCenter.LogResolved(
                BasisLocalization.Get("calibration.measureMe"),
                BasisLocalization.Get("calibration.measureMe.prompt"),
                AddressableAssets.Sprites.Information,
                BasisNotificationStatus.Accepted,
                BasisNotificationCategory.Avatar);
        }

        private void OnStatedHeightEntered(PanelTextField field, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                BasisSettingsDefaults.StatedBodyHeight.SetValue(0f);
                ReapplyAfterSizeChange();
                return;
            }

            if (!BasisStatedHeight.TryParse(text, out float meters))
            {
                field.Descriptor.SetTooltip(BasisLocalization.Get("settings.calibration.yourHeight.rejected"));
                field.SetValueWithoutNotify(BasisStatedHeight.FormatCompact(BasisStatedHeight.Meters));
                return;
            }

            BasisSettingsDefaults.StatedBodyHeight.SetValue(meters);
            // Echo it back in a canonical form so the player can see we understood them.
            field.SetValueWithoutNotify(BasisStatedHeight.FormatCompact(meters));
            field.Descriptor.SetTooltip(BasisLocalization.Get("settings.calibration.yourHeight.tooltip"));
            ReapplyAfterSizeChange();
        }

        private void ReapplyAfterSizeChange()
        {
            BasisHeightDriver.HasGenuinePlayerEyeHeight = false;
            BasisHeightDriver.CapturePlayerHeight(recaptureEyeHeight: false);
            SMModuleSitStand.RefreshSeatedLift();
            BasisHeightDriver.ApplyScaleAndHeight();
        }

        public void Calibrate()
        {
            var localplayer = BasisLocalPlayer.Instance;
            if (localplayer == null)
            {
                return;
            }
            BasisUINeedsVisibleTrackers.Add(localplayer);
            // kept because you had it (even if unused)
            var localBoneDriver = localplayer.LocalBoneDriver;

            _calibrated = false;
            _leftPressed = false;
            _rightPressed = false;

            Button.Descriptor.SetTitle(GetAwaitConfirmTitle());
            BasisHeightDriver.HoldAutoResolutionAndApply(BasisAvatarIKStageCalibration.HasFbTrackerCandidates());
            localplayer.LocalAvatarDriver.PutAvatarIntoTPose();
            BasisCalibrationLockInVisualizer.Begin();
            SubscribeToTriggers();

            // Get the whole menu out of the way while the player T-poses. It comes back once the
            // calibration is applied, or when the menu button is pressed, which cancels it.
            BasisMainMenu.HideTemporarily(CancelActiveCalibration);
        }

        // The wait-for-confirmation label must say HOW to confirm: VR completes by pulling both
        // triggers, desktop by clicking the button again.
        private static string GetAwaitConfirmTitle()
        {
            return BasisLocalization.Get(BasisDeviceManagement.IsUserInDesktop()
                ? "calibration.clickToConfirm"
                : "calibration.pullTriggers");
        }

        private void SubscribeToTriggers()
        {
            UnsubscribeAll();

            bool hasLeft = BasisDeviceManagement.Instance.FindDevice(out BasisInput leftHand, BasisBoneTrackedRole.LeftHand);
            bool hasRight = BasisDeviceManagement.Instance.FindDevice(out BasisInput rightHand, BasisBoneTrackedRole.RightHand);

            if (hasLeft && hasRight)
            {
                _leftHand = leftHand;
                _rightHand = rightHand;
                Subscribe(_leftHand, () => OnTriggerChanged(_leftHand));
                Subscribe(_rightHand, () => OnTriggerChanged(_rightHand));
            }
            else
            {
                foreach (BasisInput device in BasisDeviceManagement.Instance.AllInputDevices)
                {
                    Subscribe(device, () => OnTriggerChanged(device));
                }
            }
        }

        private void Subscribe(BasisInput device, Action handler)
        {
            _triggerDelegates[device] = handler;
            device.CurrentInputState.OnTriggerChanged += handler;
        }

        private void UnsubscribeAll()
        {
            foreach (KeyValuePair<BasisInput, Action> entry in _triggerDelegates)
            {
                entry.Key.CurrentInputState.OnTriggerChanged -= entry.Value;
            }

            _triggerDelegates.Clear();

            _leftHand = null;
            _rightHand = null;
        }

        private void OnPanelReleased()
        {
            CancelActiveCalibration();

            // The cutout mirror is owned by this panel: closing the panel takes it down.
            if (BasisCalibrationMirrorService.Available)
            {
                BasisCalibrationMirrorService.Provider.Hide();
            }
        }

        private void CancelActiveCalibration()
        {
            UnsubscribeAll();
            BasisCalibrationLockInVisualizer.End();
            BasisMainMenu.RestoreFromHide();
            _leftPressed = false;
            _rightPressed = false;

            if (BasisLocalPlayer.Instance == null)
            {
                return;
            }

            if (!_calibrated && BasisLocalAvatarDriver.CurrentlyTposing)
            {
                BasisLocalPlayer.Instance.LocalAvatarDriver.ResetAvatarAnimator();
                BasisLocalPlayer.Instance.LocalRigDriver.RigLayerActive = true;
            }

            if (!_calibrated && BasisHeightDriver.ReleaseAutoResolution())
            {
                BasisHeightDriver.ApplyScaleAndHeight();
            }

            BasisUINeedsVisibleTrackers.Remove(BasisLocalPlayer.Instance);

            if (Button != null && !Button.IsReleased)
            {
                Button.Descriptor.SetTitle(BasisLocalization.Get("calibration.calibrate"));
            }
        }

        private void OnTriggerChanged(BasisInput device)
        {
            // The calibration panel (and its Button) can be released while trigger
            // subscriptions are still active — e.g. a scene load fires input events
            // after the menu has been torn down. Stop listening and bail so we never
            // dereference a destroyed Button.
            if (Button == null || Button.IsReleased)
            {
                CancelActiveCalibration();
                return;
            }

            if (_calibrated)
                return;

            float trigger = device.CurrentInputState.Trigger;

            // If we have both hands, require BOTH triggers pressed
            if (_leftHand != null && _rightHand != null)
            {
                if (device == _leftHand)
                    _leftPressed = (trigger >= BasisTriggerPressure.Calibrationtrigger);

                if (device == _rightHand)
                    _rightPressed = (trigger >= BasisTriggerPressure.Calibrationtrigger);

                if (_leftPressed && _rightPressed)
                    OnTriggersConfirmed();

                return;
            }

            // Fallback: any device trigger pressed
            if (trigger >= BasisTriggerPressure.Calibrationtrigger)
            {
                OnTriggersConfirmed();
            }
        }

        private void OnTriggersConfirmed()
        {
            if (_calibrated)
                return;

            CalibrateOnce();
        }

        private void CalibrateOnce()
        {
            if (_calibrated)
                return;

            _calibrated = true;

            UnsubscribeAll();
            BasisCalibrationLockInVisualizer.End();
            BasisMainMenu.RestoreFromHide();
            BasisAvatarIKStageCalibration.FullBodyCalibration();
            BasisUINeedsVisibleTrackers.Remove(BasisLocalPlayer.Instance);
            Button.Descriptor.SetTitle(BasisLocalization.Get("calibration.calibrate"));

            BasisCalibrationQualityReport.Capture();
            if (_reportGroup != null)
            {
                _reportGroup.SetTitle(BasisCalibrationQualityReport.HasReport ? $"{BasisLocalization.Get("calibration.report.title")}  —  {BasisCalibrationQualityReport.Grade}" : BasisLocalization.Get("calibration.report.title"));
                _reportGroup.SetDescription(BasisCalibrationQualityReport.HasReport ? BasisCalibrationQualityReport.BuildSummary() : BasisLocalization.Get("calibration.report.unavailable"));
            }
        }

        public override void OnButtonCreated(PanelButton button)
        {
            base.OnButtonCreated(button);
            BasisDeviceManagement.OnBootModeChanged += BootModeChanged;
            BasisSettingsDefaults.EnableFBT.OnChanged += FBTToggleChanged;
            BasisSettingsDefaults.DevAlwaysShowCalibration.OnChanged += AlwaysShowCalibrationChanged;
            SetDeviceListSubscription(true);
            BoundButton.OnInstanceReleased += () =>
            {
                BasisDeviceManagement.OnBootModeChanged -= BootModeChanged;
                BasisSettingsDefaults.EnableFBT.OnChanged -= FBTToggleChanged;
                BasisSettingsDefaults.DevAlwaysShowCalibration.OnChanged -= AlwaysShowCalibrationChanged;
                SetDeviceListSubscription(false);
            };
            EvaluateButtonVisibility();
        }

        private void BootModeChanged(string _) => EvaluateButtonVisibility();
        private void FBTToggleChanged(bool _) => EvaluateButtonVisibility();
        private void AlwaysShowCalibrationChanged(bool _) => EvaluateButtonVisibility();

        private void SetDeviceListSubscription(bool subscribe)
        {
            BasisDeviceManagement manager = BasisDeviceManagement.Instance;
            if (manager == null)
            {
                return;
            }
            if (subscribe)
            {
                manager.AllInputDevices.OnListChanged += EvaluateButtonVisibility;
            }
            else
            {
                manager.AllInputDevices.OnListChanged -= EvaluateButtonVisibility;
            }
        }

        private void EvaluateButtonVisibility()
        {
            if (BoundButton == null || BoundButton.IsReleased)
            {
                return;
            }

            bool show = BasisSettingsDefaults.DevAlwaysShowCalibration.RawValue
                || !BasisDeviceManagement.IsUserInDesktop()
                || (BasisSettingsDefaults.EnableFBT.RawValue && HasNonCameraBodyTrackers());
            if (BoundButton.gameObject.activeSelf == show)
            {
                return;
            }
            BoundButton.gameObject.SetActive(show);
            if (BoundMenu is BasisMainMenu menu)
            {
                menu.FitBar();
            }
        }

        private static bool HasNonCameraBodyTrackers()
        {
            BasisDeviceManagement manager = BasisDeviceManagement.Instance;
            if (manager == null)
            {
                return false;
            }

            BasisObservableList<BasisInput> devices = manager.AllInputDevices;
            for (int i = 0; i < devices.Count; i++)
            {
                BasisInput device = devices[i];
                if (device == null || device.IsCameraTracked)
                {
                    continue;
                }
                if (device.TryGetRole(out BasisBoneTrackedRole role)
                    && BasisBoneTrackedRoleCommonCheck.CheckItsFBTracker(role))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
