using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using System;
using System.Collections.Generic;
using UnityEngine;

public static class SettingsProviderPlatform
{
    /// <summary>
    /// All user-facing device modes to probe against registered BaseTypes.
    /// </summary>
    private static readonly string[] AllModes = new string[]
    {
        BasisConstants.Desktop,
        BasisConstants.OpenVRLoader,
        BasisConstants.OpenXRLoader,
        BasisConstants.WebXRLoader,
    };

    public static void BuildDeviceModeUI(RectTransform container, Action<bool> onExpandedChanged = null)
    {
        string currentMode = BasisDeviceManagement.StaticCurrentMode ?? BasisConstants.None;

        // Current mode info
        PanelSectionToggle deviceModeToggle = PanelSectionToggle.CreateNewEntry(container);
        PanelElementDescriptor infoGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
            deviceModeToggle,
            container,
            BasisLocalization.Get("settings.platform.activeMode"),
            showGroupTitle: false);

        BasisDeviceManagement dm = BasisDeviceManagement.Instance;

#if BASIS_HAS_OPENVR || BASIS_HAS_OPENXR
        // Soft-swap status (only relevant when VR SDKs are compiled in)
        if (dm != null && dm.IsSoftSwapped)
        {
            var softSwapField = PanelTextField.CreateNew(infoGroup.ContentParent);
            softSwapField.Descriptor.SetTitle(BasisLocalization.Get("settings.platform.vrRuntime"));
            softSwapField.SetValue($"{dm.AutoSwapPreviousVRMode} (kept alive)");
        }

        if (!BasisDeviceManagement.IsStandaloneDevice)
        {
            PanelDropdown dropdownSwapMode = PanelDropdown.CreateNewEntry(infoGroup.ContentParent);
            dropdownSwapMode.Descriptor.SetTitle(BasisLocalization.Get("settings.platform.swapMode.title"));
            dropdownSwapMode.Descriptor.SetTooltip(BasisLocalization.Get("settings.platform.swapMode.title.tooltip"));
            dropdownSwapMode.AssignLocalizedEntries(new List<string>
            {
                BasisSettingsDefaults.SwapMode_Shutdown,
                BasisSettingsDefaults.SwapMode_AutoSwap
            }, new List<string>
            {
                "settings.platform.swapMode.shutdown",
                "settings.platform.swapMode.autoSwap"
            });
            dropdownSwapMode.AssignBinding(BasisSettingsDefaults.SwapMode);
        }

        // Offered next to the manual switch buttons because turning it off is what leaves those
        // buttons as the only way to change mode. Hidden where no SDK reports presence at all,
        // since the toggle would govern a signal that never arrives.
        if (BasisHMDPresence.HasPresenceProvider && !BasisDeviceManagement.IsStandaloneDevice)
        {
            PanelToggle togglePresenceSensor = PanelToggle.CreateNewEntry(infoGroup.ContentParent);
            togglePresenceSensor.Descriptor.SetTitle(BasisLocalization.Get("settings.platform.usePresenceSensor"));
            togglePresenceSensor.Descriptor.SetTooltip(BasisLocalization.Get("settings.platform.usePresenceSensor.tooltip"));
            togglePresenceSensor.AssignBinding(BasisSettingsDefaults.UsePresenceSensor);
        }
#endif

        // Discover available modes from registered BaseTypes
        List<string> availableModes = new List<string>();
        if (dm != null)
        {
            foreach (string mode in AllModes)
            {
                if (dm.TryFindBasisBaseTypeManagement(mode, out _, OnlyFinding: true))
                {
                    availableModes.Add(mode);
                }
            }
        }

        Action refreshModeButtons = null;
        if (availableModes.Count > 0)
        {
            foreach (string mode in availableModes)
            {
                string capturedMode = mode;
                string displayName = GetModeDisplayName(capturedMode);
                bool IsActive() => string.Equals(currentMode, capturedMode, StringComparison.Ordinal);

                PanelButton modeButton = PanelButton.CreateNew(infoGroup.ContentParent);
                modeButton.Descriptor.SetTooltip(BasisLocalization.Get("settings.platform.switchTo.tooltip"));
                modeButton.Descriptor.SetDescription(GetModeDescription(capturedMode));

                // The running mode is greyed out, as there is nothing to switch to. A VR runtime that is
                // already up cannot be handed over to the other one inside the session, so that entry is
                // greyed out too rather than left to fail on click.
                void Refresh()
                {
                    bool active = IsActive();
                    string suffix = active ? $" <color=green>[{BasisLocalization.Get("settings.platform.activeTag")}]</color>" : "";
                    modeButton.Descriptor.SetTitle(BasisLocalization.Get("settings.platform.switchTo", displayName) + suffix);
                    if (active)
                    {
                        modeButton.SetInteractable(false, BasisLocalization.Get("settings.platform.deviceMode.description"));
                    }
                    else
                    {
                        bool canEnter = BasisDeviceManagement.CanEnterMode(capturedMode, out string blockedReason);
                        modeButton.SetInteractable(canEnter, blockedReason);
                    }
                }
                Refresh();
                refreshModeButtons += Refresh;

                modeButton.OnClicked += () =>
                {
                    if (IsActive())
                    {
                        return;
                    }
                    BasisMainMenu.Instance.OpenDialogue(BasisLocalization.Get("settings.platform.switchTo", displayName),
                        BasisLocalization.Get("settings.platform.switchTo.confirm", displayName),
                        BasisLocalization.Get("settings.platform.switchTo", displayName),
                        BasisLocalization.Get("ui.cancel"),
                        async value =>
                        {
                            if (!value) return;
                            await BasisDeviceManagement.Instance.SwitchSetMode(capturedMode);
                        });
                };
            }
        }

        // The section's saved open state is keyed by its title, so the mode joins the title afterwards.
        PanelSectionToggleHelpers.FinalizeCollapsibleGroup(deviceModeToggle, infoGroup, true, onExpandedChanged);
        void ShowMode(string mode)
        {
            currentMode = mode;
            deviceModeToggle.SetTitle($"{BasisLocalization.Get("settings.platform.activeMode")} - {GetModeDisplayName(mode)}");
        }
        void OnModeChanged(string mode)
        {
            ShowMode(mode);
            refreshModeButtons?.Invoke();
        }
        ShowMode(currentMode);
        BasisDeviceManagement.OnBootModeChanged += OnModeChanged;
        deviceModeToggle.OnInstanceReleased += () => BasisDeviceManagement.OnBootModeChanged -= OnModeChanged;
    }

    private static string GetModeDisplayName(string mode) => BasisXRRuntimeNotice.ModeDisplayName(mode);

    private static string GetModeDescription(string mode)
    {
        if (mode == BasisConstants.Desktop) return BasisLocalization.Get("settings.platform.mode.desktop.description");
        if (mode == BasisConstants.OpenVRLoader) return BasisLocalization.Get("settings.platform.mode.openvr.description");
        if (mode == BasisConstants.OpenXRLoader) return BasisLocalization.Get("settings.platform.mode.openxr.description");
        if (mode == BasisConstants.WebXRLoader) return BasisLocalization.Get("settings.platform.mode.webxr.description");
        return mode;
    }
}
