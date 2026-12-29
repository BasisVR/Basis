using Basis.Scripts.UI.NamePlate;
using UnityEngine;
using Basis.Scripts.Settings;

namespace Basis.BasisUI
{
    /// <summary>
    /// Settings section for remote nameplate appearance.
    /// Exposes an enable toggle plus size and transparency controls.
    /// </summary>
    public static class SettingsProviderNamePlate
    {
        [RuntimeInitializeOnLoadMethod]
        static void Init()
        {
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyNamePlateSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplyNamePlateSettings;
        }

        public static PanelTabPage NamePlateTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;

            descriptor.SetTitle(BasisLocalization.Get("settings.nameplates.title"));

            RectTransform container = descriptor.ContentParent;
            BuildNamePlateContent(container, descriptor);

            // ─────────────── RESET BUTTON ───────────────
            SettingsProvider.RegisterPageReset("settings.tab.nameplates", ResetNamePlateDefaults);

            descriptor.ForceRebuild();
            return tab;
        }

        /// <summary>
        /// Builds the nameplate group + controls into <paramref name="container"/>
        /// without adding a reset button. Used by the standalone tab and by the
        /// Chat &amp; UI tab so both share one source of truth.
        /// </summary>
        public static void BuildNamePlateContent(RectTransform container, PanelElementDescriptor tabDescriptor = null)
        {
            PanelToggle toggleShowOwn = null;
            PanelToggle toggleMenuOnly = null;
            PanelToggle toggleHoverMenuOnly = null;
            PanelSlider sliderSelectDistance = null;
            PanelSlider sliderSize = null;
            PanelSlider sliderTransparency = null;

            void ApplyAppearanceVisibility(bool enabled)
            {
                toggleShowOwn.Descriptor.SetActive(enabled);
                toggleMenuOnly.Descriptor.SetActive(enabled);
                toggleHoverMenuOnly.Descriptor.SetActive(enabled);
                sliderSelectDistance.Descriptor.SetActive(enabled);
                sliderSize.Descriptor.SetActive(enabled);
                sliderTransparency.Descriptor.SetActive(enabled);
            }

            // These rows sit inside the section's own card, so rebuilding the tab root measures that
            // card before it has resized and the page keeps its old shape. Rebuild from the card
            // outwards instead.
            void RebuildAroundRows()
            {
                PanelElementDescriptor.RebuildLayoutChain(
                    toggleMenuOnly != null ? toggleMenuOnly.transform.parent as RectTransform : null,
                    tabDescriptor != null ? tabDescriptor.ContentParent : null);
            }

            PanelSectionToggleHelpers.CreateDeferredBoxedSection(container,
                BasisLocalization.Get("settings.nameplates.title"), container =>
            {
                PanelToggle toggleEnabled = PanelToggle.CreateNewEntry(container);
                toggleEnabled.Descriptor.SetTitle(BasisLocalization.Get("settings.nameplates.show"));
                toggleEnabled.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.show.tooltip"));
                toggleEnabled.AssignBinding(BasisSettingsDefaults.NPEnabled);

                toggleShowOwn = PanelToggle.CreateNewEntry(container);
                toggleShowOwn.Descriptor.SetTitle(BasisLocalization.Get("settings.nameplates.showOwn"));
                toggleShowOwn.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.showOwn.tooltip"));
                toggleShowOwn.AssignBinding(BasisSettingsDefaults.NPShowOwn);

                toggleMenuOnly = PanelToggle.CreateNewEntry(container);
                toggleMenuOnly.Descriptor.SetTitle(BasisLocalization.Get("settings.nameplates.menuOnly"));
                toggleMenuOnly.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.menuOnly.tooltip"));
                toggleMenuOnly.AssignBinding(BasisSettingsDefaults.NPMenuOnly);

                toggleHoverMenuOnly = PanelToggle.CreateNewEntry(container);
                toggleHoverMenuOnly.Descriptor.SetTitle(BasisLocalization.Get("settings.nameplates.hoverMenuOnly"));
                toggleHoverMenuOnly.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.hoverMenuOnly.tooltip"));
                toggleHoverMenuOnly.AssignBinding(BasisSettingsDefaults.NPHoverMenuOnly);

                sliderSelectDistance = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.nameplates.selectDistance"), 1f, 100f, true, 0, ValueDisplayMode.Meters),
                    BasisSettingsDefaults.NPSelectDistance);
                sliderSelectDistance.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.selectDistance.tooltip"));

                sliderSize = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.nameplates.size"), 0.5f, 2f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.NPSize);
                sliderSize.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.size.tooltip"));

                sliderTransparency = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.nameplates.transparency"), 0f, 1f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.NPTransparency);
                sliderTransparency.Descriptor.SetTooltip(BasisLocalization.Get("settings.nameplates.transparency.tooltip"));

                // Hide appearance settings when nameplates are disabled
                ApplyAppearanceVisibility(BasisSettingsDefaults.NPEnabled.RawValue);
                toggleEnabled.OnValueChanged += (val) =>
                {
                    ApplyAppearanceVisibility(val);
                    RebuildAroundRows();
                };
            }, visible =>
            {
                // Section expand re-shows every row; re-apply the enabled gate.
                if (visible)
                {
                    ApplyAppearanceVisibility(BasisSettingsDefaults.NPEnabled.RawValue);
                    RebuildAroundRows();
                }
                tabDescriptor?.ForceRebuild();
            }, BasisFrameCostSide.Both);
        }

        public static void ResetNamePlateDefaults()
        {
            BasisSettingsDefaults.NPEnabled.ResetToDefault();
            BasisSettingsDefaults.NPShowOwn.ResetToDefault();
            BasisSettingsDefaults.NPMenuOnly.ResetToDefault();
            BasisSettingsDefaults.NPHoverMenuOnly.ResetToDefault();
            BasisSettingsDefaults.NPSelectDistance.ResetToDefault();
            BasisSettingsDefaults.NPSize.ResetToDefault();
            BasisSettingsDefaults.NPTransparency.ResetToDefault();
            ApplyNamePlateSettings();
        }

        public static void ApplyNamePlateSettings()
        {
            BasisRemoteNamePlateDriver.ApplyNamePlateSettingsFromUI();
#if !UNITY_SERVER
            BasisNetworkPIPCameraDriver.ApplyPipNamePlateSettingsFromUI();
#endif        
        }
    }
}
