using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Rendering;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static Basis.BasisUI.SettingsProviderGraphicsRows;

namespace Basis.BasisUI
{
    public partial class SettingsProvider
    {
        private const string Gfx = "settings.graphics.";

        // ------------------
        // GRAPHICS TAB
        // ------------------
        public static PanelTabPage GraphicsTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;
            descriptor.SetTitle(BasisLocalization.Get("settings.graphics.title"));
            BuildGraphicsPage(descriptor.ContentParent);

            if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
            {
                BuildDeveloperRenderingSection(descriptor.ContentParent, descriptor);
            }

            // Every control this page carries now exists, so the bottleneck readout can find the
            // ones that move CPU or GPU cost and light them up while it is blaming that side.
            SettingsProviderBottleneckHints.Bind(descriptor);
            descriptor.OnInstanceReleased += () => SettingsProviderBottleneckHints.Release(descriptor);

            // One reset button for this whole page
            RegisterPageReset("settings.tab.graphics", ResetGraphicsDefaults);

            descriptor.ForceRebuild();
            return tab;
        }

        /// <summary>The page by what somebody wants to do: the levels that set much at once, then one closed group each for the rest.</summary>
        internal static void BuildGraphicsPage(RectTransform page)
        {
            BuildLevelRows(page);
            SettingsProviderFrameBottleneck.BuildFrameBottleneckGroup(page, null);

            if (BasisDeviceManagement.IsCurrentModeVR())
            {
                BuildHeadsetGroup(page);
            }
            BuildDisplayGroup(page);
            BuildSharpnessGroup(page);
            BuildLightGroup(page);
            BuildAvatarsGroup(page);
            SettingsProviderPerformanceLimits.BuildPerformanceLimitsContent(page, true);
            BuildAdvancedGroup(page);
        }

        // ---- The levels that set much at once ------------------------------------------------------

        /// <summary>
        /// Quality Level, Performance Mode and what happens in a busy instance. The card is tinted by the active
        /// Performance Mode level, so the page shows at a glance how hard the mode is cutting. Changing that level
        /// rewrites the settings the rest of this page shows, so the page is reopened afterwards the same way the
        /// reset button does it.
        /// </summary>
        private static void BuildLevelRows(RectTransform page)
        {
            BasisPerformanceMode.EnsureInitialized();

            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, page);
            if (group.Header != null)
            {
                group.Header.gameObject.SetActive(false);
            }

            AddDropdown(group.ContentParent, BasisSettingsDefaults.QualityLevel, Gfx + "qualityLevel", Name, QualityEntries(), new List<string>(TierKeys));

            PanelDropdown dropdownLevel = PanelDropdown.CreateNewEntry(group.ContentParent);
            dropdownLevel.Descriptor.SetTitle(BasisLocalization.Get("settings.performanceMode.title"));
            dropdownLevel.Descriptor.SetDescription(BasisLocalization.Get("settings.performanceMode.title.line"));
            dropdownLevel.Descriptor.SetTooltip(BasisLocalization.Get("settings.performanceMode.level.tooltip"));
            dropdownLevel.Descriptor.AddSearchWords("settings.performanceMode.level", "settings.performanceMode.description");

            // Each entry carries the occupant count that arms it, so the list reads as
            // "Light (250+)": the tier the crowd prompt offers it at and the count
            // Follow Player Count switches to it on.
            List<string> levelIds = new List<string>
            {
                BasisPerformanceMode.LevelOff,
                BasisPerformanceMode.LevelLight,
                BasisPerformanceMode.LevelBalanced,
                BasisPerformanceMode.LevelAggressive
            };
            List<string> levelLabels = new List<string>(levelIds.Count);
            for (int Index = 0; Index < levelIds.Count; Index++)
            {
                levelLabels.Add(BasisPerformanceMode.DisplayNameWithThreshold(
                    BasisPerformanceMode.IdToLevel(levelIds[Index])));
            }
            dropdownLevel.AssignEntries(levelIds, levelLabels, new List<string>
            {
                BasisLocalization.Get("settings.performanceMode.level.off.tooltip"),
                BasisLocalization.Get("settings.performanceMode.level.light.tooltip"),
                BasisLocalization.Get("settings.performanceMode.level.balanced.tooltip"),
                BasisLocalization.Get("settings.performanceMode.level.aggressive.tooltip")
            });
            dropdownLevel.AssignBinding(BasisSettingsDefaults.PerformanceModeLevel);

            // Single dropdown combining what used to be two independent toggles (Follow Player Count /
            // Suggest Performance Mode) into one control covering all 4 real combinations, to save
            // vertical space. Nothing new is persisted, it just reads/writes the same two existing
            // bool bindings other code (BasisPerformanceMode.Simulate, the busy-instance prompt)
            // already keys off directly.
            PanelDropdown dropdownAssist = PanelDropdown.CreateNewEntry(group.ContentParent);
            dropdownAssist.Descriptor.SetTitle(BasisLocalization.Get(Gfx + "busy"));
            dropdownAssist.Descriptor.SetDescription(BasisLocalization.Get(Gfx + "busy.line"));
            dropdownAssist.Descriptor.SetTooltip(BasisLocalization.Get("settings.performanceMode.assist.tooltip"));
            dropdownAssist.Descriptor.AddOldTitles("settings.performanceMode.assist");
            dropdownAssist.Descriptor.AddSearchWords("settings.graphics.highPlayerCapSuggestions");
            dropdownAssist.AssignLocalizedEntries(
                new List<string> { "Off", "Suggest", "Follow", "Both" },
                new List<string>
                {
                    "ui.option.off", "settings.graphics.busy.offer",
                    "settings.performanceMode.auto", "settings.performanceMode.assist.both"
                },
                new List<string>
                {
                    "settings.performanceMode.assist.off.tooltip", "settings.graphics.highPlayerCapSuggestions.tooltip",
                    "settings.performanceMode.auto.tooltip", "settings.performanceMode.assist.both.tooltip"
                });

            bool ComboIncludesAuto(string id) => id == "Follow" || id == "Both";
            bool ComboIncludesSuggest(string id) => id == "Suggest" || id == "Both";
            string ComboId(bool auto, bool suggest) => auto ? (suggest ? "Both" : "Follow") : (suggest ? "Suggest" : "Off");

            dropdownAssist.SetValueWithoutNotify(ComboId(
                BasisSettingsDefaults.PerformanceModeAuto.RawValue,
                BasisSettingsDefaults.HighPlayerCapSuggestions.RawValue));

            // Combines two real bindings rather than being bound to one itself, so the reset
            // gesture needs an explicit default built from each binding's own default value.
            dropdownAssist.SetResetDefault(ComboId(
                BasisSettingsDefaults.PerformanceModeAuto.DefaultValue.GetDefault(),
                BasisSettingsDefaults.HighPlayerCapSuggestions.DefaultValue.GetDefault()));

            string autoLocked = BasisLocalization.Get("settings.performanceMode.level.autoLocked");
            dropdownLevel.SetInteractable(!BasisSettingsDefaults.PerformanceModeAuto.RawValue, autoLocked);

            BasisPanelTint.Handle levelTint = BasisPanelTint.Capture(group);

            void ApplyLevelTint(BasisPerformanceLevel level, bool animate)
            {
                if (level != BasisPerformanceLevel.Off)
                {
                    BasisPanelTint.Apply(levelTint, BasisPerformanceMode.AccentColor(level), animate);
                }
                else
                {
                    BasisPanelTint.Clear(levelTint, animate);
                }
            }

            void OnLevelTintChanged(BasisPerformanceLevel level) => ApplyLevelTint(level, true);

            ApplyLevelTint(BasisPerformanceMode.ActiveLevel, false);
            BasisPerformanceMode.OnLevelChanged += OnLevelTintChanged;
            group.OnInstanceReleased += () => BasisPerformanceMode.OnLevelChanged -= OnLevelTintChanged;

            dropdownLevel.OnValueChanged += _ =>
            {
                BasisMainMenu.Close();
                OpenToTab("settings.tab.graphics");
            };

            dropdownAssist.OnValueChanged += id =>
            {
                bool wasAuto = BasisSettingsDefaults.PerformanceModeAuto.RawValue;
                bool auto = ComboIncludesAuto(id);
                bool suggest = ComboIncludesSuggest(id);

                if (BasisSettingsDefaults.PerformanceModeAuto.RawValue != auto)
                {
                    BasisSettingsDefaults.PerformanceModeAuto.SetValue(auto);
                }
                if (BasisSettingsDefaults.HighPlayerCapSuggestions.RawValue != suggest)
                {
                    BasisSettingsDefaults.HighPlayerCapSuggestions.SetValue(suggest);
                }

                dropdownLevel.SetInteractable(!auto, autoLocked);

                if (!auto || wasAuto)
                {
                    return;
                }

                BasisPerformanceMode.ApplyAutoNow();
                BasisMainMenu.Close();
                OpenToTab("settings.tab.graphics");
            };
        }

        private static List<string> QualityEntries() => new List<string> { "Very Low", "Low", "Medium", "High", "Ultra" };

        // ---- Headset -------------------------------------------------------------------------------

        private static readonly List<string> RefreshRates = new List<string> { "Auto", "72", "90", "120", "144" };
        private static readonly List<string> RefreshRateKeys = new List<string> { Gfx + "refreshRate.auto", Gfx + "refreshRate.72", Gfx + "refreshRate.90", Gfx + "refreshRate.120", Gfx + "refreshRate.144" };

        private static void BuildHeadsetGroup(RectTransform page)
        {
            PanelSectionToggle fine = null;
            PanelSectionToggle section = AddGroup(page, page, Gfx + "group.headset", rows =>
            {
                AddDropdown(rows, BasisSettingsDefaults.HeadsetRefreshRate, Gfx + "refreshRate", Name, RefreshRates, RefreshRateKeys,
                    new List<string> { Gfx + "refreshRate.auto.tooltip" });
                AddSlider(rows, BasisSettingsDefaults.FoveatedRendering, Gfx + "foveated", Name,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "foveated"), "", 0, 1, false, 1, ValueDisplayMode.Percentage));

                // Gaze-foveated variable rate shading: Direct3D12, or Direct3D11 on NVIDIA; the rows are not built elsewhere.
                if (BasisVariableRateShadingFeature.IsSupported)
                {
                    PanelToggle gaze = AddToggle(rows, BasisSettingsDefaults.DevVariableRateShading, Gfx + "vrs", Name);
                    gaze.Descriptor.SetTitle(BasisLocalization.Get(Gfx + "vrs.short"));
                }
            }, BasisFrameCostSide.Gpu, BasisVariableRateShadingFeature.IsSupported ? nested =>
            {
                fine = AddGroup(nested, page, FineTune, rows => AddGazeRows(rows), BasisFrameCostSide.Gpu);
            } : null);
            section.Descriptor.AddOldTitles(Gfx + "group.foveated");
            ShowState(section, () => Label(RefreshRates, RefreshRateKeys, BasisSettingsDefaults.HeadsetRefreshRate), BasisSettingsDefaults.HeadsetRefreshRate);

            if (fine != null)
            {
                void ShowFine()
                {
                    SetGroupVisible(fine, BasisSettingsDefaults.DevVariableRateShading.RawValue);
                    Relayout(fine.transform.parent, page);
                }
                Follow(fine, BasisSettingsDefaults.DevVariableRateShading, ShowFine);
                ShowFine();
            }
        }

        /// <summary>What gaze foveated shading acts on. Desktop variable rate shading uses the same rows.</summary>
        private static PanelComponent[] AddGazeRows(RectTransform rows)
        {
            PanelSlider.SliderSettings Radius(string key) => new PanelSlider.SliderSettings(BasisLocalization.Get(key), "",
                BasisSettingsDefaults.VRS_RADIUS_MIN, BasisSettingsDefaults.VRS_RADIUS_MAX, false, 0, ValueDisplayMode.Percentage);

            return new PanelComponent[]
            {
                AddSlider(rows, BasisSettingsDefaults.VrsFovealInnerRadius, Gfx + "vrs.inner", NameOnly, Radius(Gfx + "vrs.inner")),
                AddSlider(rows, BasisSettingsDefaults.VrsFovealOuterRadius, Gfx + "vrs.outer", NameOnly, Radius(Gfx + "vrs.outer")),
                AddToggle(rows, BasisSettingsDefaults.VrsContentAdaptive, Gfx + "vrs.adaptive", NameOnly),
                AddToggle(rows, BasisSettingsDefaults.GazeFoveateReflections, Gfx + "vrs.gazeReflections", NameOnly),
#if BASIS_HAS_VOLUMETRIC_FOG
                AddToggle(rows, BasisSettingsDefaults.GazeFoveateFog, Gfx + "vrs.gazeFog", NameOnly),
#endif
#if BASIS_HAS_GI
                AddToggle(rows, BasisSettingsDefaults.GazeFoveateGI, Gfx + "vrs.gazeGI", NameOnly),
                AddToggle(rows, BasisSettingsDefaults.GazeFoveateRayTracedGI, Gfx + "vrs.gazeRtGI", NameOnly),
#endif
            };
        }

        // ---- Display: what reaches the screen, and how often ---------------------------------------

        // Screen mode entries stay as stable identifiers; GetScreenModeFromIndex depends on fixed ordering.
        private static readonly List<string> ScreenModes = new List<string> { "Fullscreen", "Borderless Window", "Windowed" };
        private static readonly List<string> ScreenModeKeys = new List<string> { Gfx + "screenMode.fullscreen", Gfx + "screenMode.borderless", Gfx + "screenMode.windowed" };

        private static void BuildDisplayGroup(RectTransform page)
        {
            PanelSectionToggle section = null;
            section = AddGroup(page, page, Gfx + "group.display", rows =>
            {
                AddScreenRows(rows, section);

                if (BasisDeviceManagement.IsUserInDesktop())
                {
                    PanelDropdown dropdownVSync = AddDropdown(rows, BasisSettingsDefaults.VSync, Gfx + "verticalSync", Name,
                        new List<string> { "On", "Capped", "Off", "Half" },
                        new List<string> { "ui.option.on", Gfx + "vsync.capped", Off, Gfx + "vsync.half" },
                        new List<string> { Gfx + "vsync.on.tooltip", null, Gfx + "vsync.off.tooltip" });

                    PanelTextField fpsCapField = PanelTextField.CreateNewEntry(rows);
                    Name(fpsCapField, Gfx + "frameRateCap");
                    fpsCapField.AssignBinding(BasisSettingsDefaults.VSyncCapFps);
                    fpsCapField.Descriptor.SearchStandIn = dropdownVSync.Descriptor;
                    fpsCapField.Descriptor.SetControlWidth(PanelDropdown.EntryWidth);

                    TMP_InputField fpsInput = fpsCapField._inputField;
                    if (fpsInput != null)
                    {
                        fpsInput.contentType = TMP_InputField.ContentType.IntegerNumber;
                        fpsInput.lineType = TMP_InputField.LineType.SingleLine;
                    }

                    fpsCapField.Descriptor.SetActive(dropdownVSync.Value == "Capped");
                    dropdownVSync.OnValueChanged += val =>
                    {
                        fpsCapField.Descriptor.SetActive(val == "Capped");
                        Relayout(rows, page);
                    };
                }

                // PanelToggle toggleDynamicResolution = PanelToggle.CreateNewEntry(rows);
                // toggleDynamicResolution.AssignBinding(BasisSettingsDefaults.DynamicResolutionEnabled);
                // toggleDynamicResolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.dynamicResolution"));
                // toggleDynamicResolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.tooltip"));

                // PanelSlider sliderDynamicMinimum = PanelSlider.CreateEntryAndBind(
                //     rows,
                //     new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.dynamicResolution.minimum"),
                //         "",
                //         0.25f, 1f, false, 3, ValueDisplayMode.Percentage),
                //     BasisSettingsDefaults.DynamicResolutionMinimumScale);
                // sliderDynamicMinimum.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.minimum.tooltip"));

                // PanelSlider sliderDynamicMaximum = PanelSlider.CreateEntryAndBind(
                //     rows,
                //     new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.dynamicResolution.maximum"),
                //         "",
                //         0.5f, 1.5f, false, 3, ValueDisplayMode.Percentage),
                //     BasisSettingsDefaults.DynamicResolutionMaximumScale);
                // sliderDynamicMaximum.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.maximum.tooltip"));

                // PanelToggle toggleDynamicTargetOverride = PanelToggle.CreateNewEntry(rows);
                // toggleDynamicTargetOverride.AssignBinding(BasisSettingsDefaults.DynamicResolutionTargetOverride);
                // toggleDynamicTargetOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.dynamicResolution.targetOverride"));
                // toggleDynamicTargetOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.targetOverride.tooltip"));

                // PanelSlider sliderDynamicTarget = PanelSlider.CreateEntryAndBind(
                //     rows,
                //     new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.dynamicResolution.target"),
                //         "",
                //         30, 240, true, 0, ValueDisplayMode.Hz),
                //     BasisSettingsDefaults.DynamicResolutionTargetFrameRate);
                // sliderDynamicTarget.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.target.tooltip"));

                // void ApplyDynamicResolutionVisibility()
                // {
                //     bool dynamicEnabled = toggleDynamicResolution.Value;
                //     sliderDynamicMinimum.Descriptor.SetActive(dynamicEnabled);
                //     sliderDynamicMaximum.Descriptor.SetActive(dynamicEnabled);
                //     toggleDynamicTargetOverride.Descriptor.SetActive(dynamicEnabled);
                //     sliderDynamicTarget.Descriptor.SetActive(dynamicEnabled && toggleDynamicTargetOverride.Value);
                // }
                // toggleDynamicResolution.OnValueChanged += (val) =>
                // {
                //     ApplyDynamicResolutionVisibility();
                //     Relayout(rows, page);
                // };
                // toggleDynamicTargetOverride.OnValueChanged += (val) =>
                // {
                //     ApplyDynamicResolutionVisibility();
                //     Relayout(rows, page);
                // };

#if !UNITY_ANDROID && !UNITY_IOS
                PanelDropdown dropdownHDR = AddDropdown(rows, BasisSettingsDefaults.HDRSupport, Gfx + "hdrSupport", Name,
                    new List<string> { "Off", "32bit", "64bit" },
                    new List<string> { Off, Gfx + "hdr.32bit", Gfx + "hdr.64bit" },
                    new List<string> { Gfx + "hdr.off.tooltip" });
                HoldBack(dropdownHDR, page, () =>
                {
                    string wanted = BasisSettingsDefaults.HDRSupport.RawValue;
                    if (Tier == BasisQualityTier.VeryLow && wanted != "Off")
                    {
                        return OffAtTier();
                    }
                    return Tier == BasisQualityTier.Low && wanted == "64bit" ? HeldAt(BasisLocalization.Get(Gfx + "hdr.32bit")) : null;
                }, BasisSettingsDefaults.HDRSupport);
#endif

                // The headset has its own field of view.
                if (BasisDeviceManagement.IsUserInDesktop())
                {
                    AddSlider(rows, BasisSettingsDefaults.FieldOfView, Gfx + "fov", Name,
                        new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "fov"), "", BasisSettingsDefaults.FOV_MIN, BasisSettingsDefaults.FOV_MAX, true, 0, ValueDisplayMode.Degrees));
                }
            }, BasisFrameCostSide.Both);

            section.SetState(ScreenState(new Vector2Int(Screen.width, Screen.height), GetIndexFromScreenMode(Screen.fullScreenMode)));
        }

        private static void AddScreenRows(RectTransform rows, PanelSectionToggle section)
        {
            dropdownResolution = PanelDropdown.CreateNewEntry(rows);
            Name(dropdownResolution, Gfx + "resolution");
            uniqueResolutions = new List<Vector2Int>();
            resolutionOptions = new List<string>();

            foreach (Resolution res in Screen.resolutions)
            {
                Vector2Int size = new Vector2Int(res.width, res.height);
                if (!uniqueResolutions.Contains(size))
                {
                    uniqueResolutions.Add(size);
                    resolutionOptions.Add(size.x + " x " + size.y);
                }
            }

            dropdownResolution.AssignEntries(resolutionOptions);
            dropdownResolution.DropdownComponent.onValueChanged.AddListener(ResolutionChanged);
            SettingsProviderBottleneckHints.Mark(dropdownResolution, BasisFrameCostSide.Gpu);

            int currentIndex = Mathf.Max(0, uniqueResolutions.FindIndex(r => r.x == Screen.width && r.y == Screen.height));
            dropdownResolution.DropdownComponent.SetValueWithoutNotify(currentIndex);

            dropdownScreenMode = PanelDropdown.CreateNewEntry(rows);
            Name(dropdownScreenMode, Gfx + "screenMode");
            dropdownScreenMode.AssignLocalizedEntries(ScreenModes, ScreenModeKeys);
            dropdownScreenMode.DropdownComponent.onValueChanged.AddListener(ScreenMode);
            dropdownScreenMode.DropdownComponent.SetValueWithoutNotify(GetIndexFromScreenMode(Screen.fullScreenMode));

            // The screen itself only follows at the end of the frame.
            void ShowPicked(int _)
            {
                int picked = dropdownResolution.DropdownComponent.value;
                if (picked >= 0 && picked < uniqueResolutions.Count)
                {
                    section.SetState(ScreenState(uniqueResolutions[picked], dropdownScreenMode.DropdownComponent.value));
                }
            }
            dropdownResolution.DropdownComponent.onValueChanged.AddListener(ShowPicked);
            dropdownScreenMode.DropdownComponent.onValueChanged.AddListener(ShowPicked);
        }

        private static string ScreenState(Vector2Int size, int mode)
        {
            return size.x + " x " + size.y + ", " + BasisLocalization.Get(ScreenModeKeys[mode]);
        }

        // ---- Sharpness & Detail --------------------------------------------------------------------

        private static PanelSlider.SliderSettings RenderScaleSettings() =>
            new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "renderScale"), "", 0.5f, 1.5f, false, 3, ValueDisplayMode.percentageFromZero);

        private static void AntialiasingEntries(out List<string> entries, out List<string> keys)
        {
            entries = new List<string> { "Off","MSAA 2X","MSAA 4X","MSAA 8X","Linear","Point","FSR"/*,"STP"*/ };
            keys = new List<string> { Off, Gfx + "aa.msaa2x", Gfx + "aa.msaa4x", Gfx + "aa.msaa8x", Gfx + "aa.linear", Gfx + "aa.point", Gfx + "aa.fsr" };
            for (int upscalerIndex = 0; upscalerIndex < SMModuleAntialiasingURP.TemporalUpscalerOptions.Length; upscalerIndex++)
            {
                if (SMModuleAntialiasingURP.IsUpscalerSupported(SMModuleAntialiasingURP.TemporalUpscalerOptions[upscalerIndex]))
                {
                    entries.Add(SMModuleAntialiasingURP.TemporalUpscalerOptions[upscalerIndex]);
                    keys.Add(SMModuleAntialiasingURP.TemporalUpscalerLabelKeys[upscalerIndex]);
                }
            }
        }

        private static void BuildSharpnessGroup(RectTransform page)
        {
            PanelSectionToggle section = AddGroup(page, page, Gfx + "group.sharpness", rows =>
            {
                AddSlider(rows, BasisSettingsDefaults.RenderResolution, Gfx + "renderScale", Name, RenderScaleSettings());

                AntialiasingEntries(out List<string> antialiasingEntries, out List<string> antialiasingKeys);
                PanelDropdown dropdownAntialiasing = AddDropdown(rows, BasisSettingsDefaults.Antialiasing, Gfx + "antialiasing", Name,
                    antialiasingEntries, antialiasingKeys, new List<string> { Gfx + "aa.off.tooltip" });
                if (dropdownAntialiasing.Index < 0)
                {
                    dropdownAntialiasing.SetValueWithoutNotify(BasisSettingsDefaults.Antialiasing.DefaultValue.GetDefault());
                }

                PanelDropdown dropdownUpscalerQuality = AddDropdown(rows, BasisSettingsDefaults.UpscalerQuality, Gfx + "upscalerQuality", Name,
                    new List<string>(SMModuleAntialiasingURP.UpscalerQualityOptions), new List<string>(SMModuleAntialiasingURP.UpscalerQualityLabelKeys));

                PanelSlider sliderUpscalerSharpness = AddSlider(rows, BasisSettingsDefaults.UpscalerSharpness, Gfx + "upscalerSharpness", Name,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "upscalerSharpness"), "",
                        BasisSettingsDefaults.UPSCALER_SHARPNESS_MIN, BasisSettingsDefaults.UPSCALER_SHARPNESS_MAX, false, 0, ValueDisplayMode.Percentage));

                PanelDropdown dropdownDlssModel = AddDropdown(rows, BasisSettingsDefaults.DlssModel, Gfx + "dlssModel", Name,
                    new List<string>(SMModuleAntialiasingURP.DlssModelOptions), new List<string>(SMModuleAntialiasingURP.DlssModelLabelKeys));

                void ShowUpscalerRows(string val)
                {
                    dropdownUpscalerQuality.Descriptor.SetActive(SMModuleAntialiasingURP.IsTemporalUpscalerOption(val) && !BasisDeviceManagement.IsCurrentModeVR());
                    sliderUpscalerSharpness.Descriptor.SetActive(SMModuleAntialiasingURP.IsTemporalUpscalerOption(val));
                    dropdownDlssModel.Descriptor.SetActive(SMModuleAntialiasingURP.IsDlssOption(val));
                }

                ShowUpscalerRows(dropdownAntialiasing.Value);
                dropdownAntialiasing.OnValueChanged += val =>
                {
                    ShowUpscalerRows(val);
                    Relayout(rows, page);
                };

                AddSlider(rows, BasisSettingsDefaults.Sharpening, Gfx + "sharpening", Name,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "sharpening"), "",
                        BasisSettingsDefaults.SHARPENING_MIN, BasisSettingsDefaults.SHARPENING_MAX, false, 0, ValueDisplayMode.Percentage));

                AddDropdown(rows, BasisSettingsDefaults.TextureDetail, Gfx + "textureDetail", Name,
                    new List<string> { "Full", "Half", "Quarter" },
                    new List<string> { Gfx + "builtin.option.full", Gfx + "builtin.option.half", Gfx + "builtin.option.quarter" });

                PanelDropdown dropdownAnisotropicFiltering = PanelDropdown.CreateNewEntry(rows);
                Name(dropdownAnisotropicFiltering, Gfx + "anisotropicFiltering");
                dropdownAnisotropicFiltering.AssignEntries(
                    new List<string> { "Auto", "Off", "2", "4", "8", "16" },
                    new List<string> { BasisLocalization.Get(Gfx + "builtin.option.auto"), BasisLocalization.Get(Off), "2x", "4x", "8x", "16x" });
                dropdownAnisotropicFiltering.AssignBinding(BasisSettingsDefaults.AnisotropicFiltering);

                AddSlider(rows, BasisSettingsDefaults.GlobalMeshLOD, Gfx + "worldLod", Name,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "worldLod"), "", 0, 100, true, 0, ValueDisplayMode.Percentage));
            }, BasisFrameCostSide.Gpu);
            section.Descriptor.AddOldTitles(Gfx + "quality.title");

            ShowState(section, () =>
            {
                AntialiasingEntries(out List<string> entries, out List<string> keys);
                return PanelSlider.FormatValue(BasisSettingsDefaults.RenderResolution.RawValue, RenderScaleSettings()) + ", " + Label(entries, keys, BasisSettingsDefaults.Antialiasing);
            }, BasisSettingsDefaults.RenderResolution, BasisSettingsDefaults.Antialiasing);
        }

        /// <summary>The name of the saved entry, or of the shipped one where this device does not offer the saved one.</summary>
        private static string Label(List<string> entries, List<string> keys, BasisSettingsBinding<string> binding)
        {
            int index = entries.IndexOf(binding.RawValue);
            if (index < 0)
            {
                index = Mathf.Max(0, entries.IndexOf(binding.DefaultValue.GetDefault()));
            }
            return BasisLocalization.Get(keys[index]);
        }

        // ---- Light & Effects: every effect once, with its state ------------------------------------

        private static void BuildLightGroup(RectTransform page)
        {
            PanelSectionToggle section = AddGroup(page, page, Gfx + "group.light", rows =>
            {
                PanelDropdown dropdownShadowQuality = AddDropdown(rows, BasisSettingsDefaults.ShadowQuality, Gfx + "shadowQuality", Name, QualityEntries(), new List<string>(TierKeys));
                HoldBack(dropdownShadowQuality, page, () =>
                {
                    if (Tier == BasisQualityTier.VeryLow)
                    {
                        return OffAtTier();
                    }
                    return BasisQualityTier.FromOption(BasisSettingsDefaults.ShadowQuality.RawValue) > Tier ? HeldAt(TierName(Tier)) : null;
                }, BasisSettingsDefaults.ShadowQuality);
            }, BasisFrameCostSide.Both, nested =>
            {
                BuildPackageSections(SettingsPackageSlot.GraphicsLighting, nested, page);
                BuildPackageSections(SettingsPackageSlot.GraphicsOverrides, nested, page);
                DressPackageSections(nested, page);
                BuildMirrorGroup(nested, page);
                BuildBloomGroup(nested, page);
                BuildMotionBlurGroup(nested, page);
            });
            section.Descriptor.AddOldTitles(Gfx + "overrides.title");

            ShowState(section, () =>
            {
                int on = On(new[] { BasisSettingsDefaults.UseGlobalIllumination, BasisSettingsDefaults.GlobalIlluminationSpecular, BasisSettingsDefaults.UseRayTracedAmbientOcclusion });
                on += Overrides(BasisSettingsDefaults.UseVolumetricFogOverride, BasisSettingsDefaults.VolumetricFogDensity) ? 1 : 0;
                on += Tier > BasisQualityTier.VeryLow && Overrides(BasisSettingsDefaults.UseBloomOverride, BasisSettingsDefaults.BloomIntensity) ? 1 : 0;
                on += Tier > BasisQualityTier.VeryLow && Overrides(BasisSettingsDefaults.UseMotionBlurOverride, BasisSettingsDefaults.MotionBlurIntensity) ? 1 : 0;
                return on > 0 ? BasisLocalization.Get(Gfx + "state.on", on) : BasisLocalization.Get(AsInWorld);
            }, BasisSettingsDefaults.QualityLevel, BasisSettingsDefaults.UseGlobalIllumination, BasisSettingsDefaults.GlobalIlluminationSpecular, BasisSettingsDefaults.UseRayTracedAmbientOcclusion,
                BasisSettingsDefaults.UseVolumetricFogOverride, BasisSettingsDefaults.VolumetricFogDensity, BasisSettingsDefaults.UseBloomOverride, BasisSettingsDefaults.BloomIntensity,
                BasisSettingsDefaults.UseMotionBlurOverride, BasisSettingsDefaults.MotionBlurIntensity);
        }

        private static bool Overrides(BasisSettingsBinding<bool> use, BasisSettingsBinding<float> amount) => use.RawValue && amount.RawValue > 0f;

        private static string OverrideState(BasisSettingsBinding<bool> use, BasisSettingsBinding<float> amount)
        {
            return !use.RawValue ? BasisLocalization.Get(AsInWorld) : amount.RawValue > 0f ? amount.RawValue.ToString("0.00") : BasisLocalization.Get(Off);
        }

        /// <summary>The packages bring the rows. What their headings say is read off settings this page knows, so every version of a package has it.</summary>
        private static void DressPackageSections(RectTransform parent, RectTransform page)
        {
            PanelComponent[] rows = parent.GetComponentsInChildren<PanelComponent>(true);
            void Dress(IBasisSettingsBinding binding, Action<PanelElementDescriptor> dress)
            {
                PanelComponent row = Array.Find(rows, candidate => candidate.BoundSettingKey == binding.BindingKey);
                if (row != null)
                {
                    dress(row.Descriptor);
                }
            }
            Dress(BasisSettingsDefaults.UseGlobalIllumination, row => row.AddSearchWords(Gfx + "gi.enable"));
            Dress(BasisSettingsDefaults.GlobalIlluminationSpecular, row => row.AddSearchWords(Gfx + "reflections.enable"));
            Dress(BasisSettingsDefaults.UseRayTracedAmbientOcclusion, row => row.AddSearchWords(Gfx + "rtao.enable"));
            // A choice of one is not shown.
            Dress(BasisSettingsDefaults.GlobalIlluminationSolution, row => row.LeftOutOfSearch = true);
            Dress(BasisSettingsDefaults.ReflectionsSolution, row => row.LeftOutOfSearch = !BasisLightingSolutions.HasUnityReflections);
            Dress(BasisSettingsDefaults.AmbientOcclusionSolution, row => row.LeftOutOfSearch = !BasisLightingSolutions.HasUnityAmbientOcclusion);

            PanelSectionToggle[] sections = parent.GetComponentsInChildren<PanelSectionToggle>(true);
            for (int Index = 0; Index < sections.Length; Index++)
            {
                PanelSectionToggle section = sections[Index];
                if (section.transform.parent != parent)
                {
                    PanelSectionToggle owner = PanelSectionToggle.GetOwningSection(section.transform);
                    if (owner != null && owner.transform.parent == parent)
                    {
                        section.Descriptor.AddOldTitles(Gfx + "gi.advanced", Gfx + "rtao.advanced");
                    }
                    continue;
                }

                PanelSlider[] sliders = GetContentSliders(section);
                for (int Slider = 0; Slider < sliders.Length; Slider++)
                {
                    if (!string.IsNullOrEmpty(sliders[Slider].Descriptor.Description))
                    {
                        WidenTitle(sliders[Slider]);
                    }
                }

                section.OnExpandedChanged += _ => Relayout(parent, page);
                string title = section.Descriptor.Title;
                if (title == BasisLocalization.Get(Gfx + "gi.title"))
                {
                    ShowState(section, GlobalIlluminationState, BasisSettingsDefaults.UseGlobalIllumination, BasisSettingsDefaults.GlobalIlluminationMode);
                }
                else if (title == BasisLocalization.Get(Gfx + "reflections.title"))
                {
                    ShowState(section, ReflectionsState, BasisSettingsDefaults.GlobalIlluminationSpecular, BasisSettingsDefaults.ReflectionsSolution, BasisSettingsDefaults.ReflectionsMode,
                        BasisSettingsDefaults.GlobalIlluminationWorldReflections, BasisSettingsDefaults.UseGlobalIllumination, BasisSettingsDefaults.GlobalIlluminationWorldSpace);
                }
                else if (title == BasisLocalization.Get(Gfx + "rtao.title"))
                {
                    ShowState(section, OcclusionState, BasisSettingsDefaults.UseRayTracedAmbientOcclusion, BasisSettingsDefaults.AmbientOcclusionSolution, BasisSettingsDefaults.RayTracedAmbientOcclusionMode);
                }
                else if (title == BasisLocalization.Get(Gfx + "fog.title"))
                {
                    ShowState(section, () => OverrideState(BasisSettingsDefaults.UseVolumetricFogOverride, BasisSettingsDefaults.VolumetricFogDensity),
                        BasisSettingsDefaults.UseVolumetricFogOverride, BasisSettingsDefaults.VolumetricFogDensity);
                }
            }
        }

        private static PanelSlider[] GetContentSliders(PanelSectionToggle section)
        {
            List<Transform> boxes = new List<Transform>(1);
            section.GetContentContainers(boxes);
            return boxes.Count > 0 ? boxes[0].GetComponentsInChildren<PanelSlider>(true) : Array.Empty<PanelSlider>();
        }

        private static string GlobalIlluminationState()
        {
            if (!BasisSettingsDefaults.UseGlobalIllumination.RawValue)
            {
                return BasisLocalization.Get(Off);
            }
            switch (BasisSettingsDefaults.GlobalIlluminationMode.RawValue)
            {
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
                case "Ray Traced" when SMModuleGlobalIlluminationURP.RayTracedModeOffered:
                    return BasisLocalization.Get(Gfx + "gi.mode.rayTraced");
#endif
                case "Path Traced (Baked)":
                    return BasisLocalization.Get(Gfx + "gi.mode.pathTracedBaked");
                default:
                    return BasisLocalization.Get(Gfx + "gi.mode.radianceCascades");
            }
        }

        private static string ReflectionsState()
        {
            if (BasisSettingsDefaults.GlobalIlluminationSpecular.RawValue)
            {
                return BasisLightingSolutions.PicksUnityReflections(BasisSettingsDefaults.ReflectionsSolution.RawValue)
                    ? BasisLocalization.Get(BasisLightingSolutions.SolutionLabelKeys[1])
                    : TraceMode(BasisSettingsDefaults.ReflectionsMode);
            }
            bool world = BasisSettingsDefaults.GlobalIlluminationWorldReflections.RawValue && BasisSettingsDefaults.UseGlobalIllumination.RawValue && BasisSettingsDefaults.GlobalIlluminationWorldSpace.RawValue;
            return BasisLocalization.Get(world ? Gfx + "reflections.world" : Off);
        }

        private static string OcclusionState()
        {
            if (!BasisSettingsDefaults.UseRayTracedAmbientOcclusion.RawValue)
            {
                return BasisLocalization.Get(Off);
            }
            return BasisLightingSolutions.PicksUnityAmbientOcclusion(BasisSettingsDefaults.AmbientOcclusionSolution.RawValue)
                ? BasisLocalization.Get(BasisLightingSolutions.SolutionLabelKeys[1])
                : TraceMode(BasisSettingsDefaults.RayTracedAmbientOcclusionMode);
        }

        private static string TraceMode(BasisSettingsBinding<string> mode) => BasisLocalization.Get(mode.RawValue == "Ray Traced" ? Gfx + "gi.mode.rayTraced" : Gfx + "gi.mode.screenSpace");

        private static void BuildMirrorGroup(RectTransform parent, RectTransform page)
        {
            PanelSectionToggle section = AddGroup(parent, page, Gfx + "mirrorQuality.title", rows =>
            {
                PanelToggle toggleMirrorOverride = AddToggle(rows, BasisSettingsDefaults.UseMirrorQualityOverride, Gfx + "mirrorQuality.override", Name);

                PanelDropdown dropdownMirrorQuality = PanelDropdown.CreateNewEntry(rows);
                NameOnly(dropdownMirrorQuality, Gfx + "mirrorResolution");
                List<string> sizes = new List<string> { "256", "512", "1024", "2048", "4096", "8192" };
                dropdownMirrorQuality.AssignEntries(sizes, null, sizes.ConvertAll(size => BasisLocalization.Get(Gfx + "mirrorResolution." + size + ".tooltip")));
                dropdownMirrorQuality.AssignBinding(BasisSettingsDefaults.MirrorQuality);

                PanelDropdown dropdownMirrorCap = PanelDropdown.CreateNewEntry(rows);
                Name(dropdownMirrorCap, Gfx + "mirrorCap");
                dropdownMirrorCap.AssignEntries(new List<string> { BasisSettingsDefaults.MirrorAuto, "512", "768", "1024", "2048" });
                dropdownMirrorCap.AssignBinding(BasisSettingsDefaults.MirrorResolutionCap);

                // The player's own resolution wins over the cap, so there is only ever one of the two to set.
                dropdownMirrorQuality.Descriptor.SearchStandIn = dropdownMirrorCap.Descriptor.SearchStandIn = toggleMirrorOverride.Descriptor;
                void ShowSize(bool own)
                {
                    dropdownMirrorQuality.Descriptor.SetActive(own);
                    dropdownMirrorCap.Descriptor.SetActive(!own);
                }
                ShowSize(toggleMirrorOverride.Value);
                toggleMirrorOverride.OnValueChanged += val =>
                {
                    ShowSize(val);
                    Relayout(rows, page);
                };
            }, BasisFrameCostSide.Both, nested => AddGroup(nested, page, FineTune, rows =>
            {
                AddSlider(rows, BasisSettingsDefaults.MirrorLodBias, Gfx + "mirrorLodBias", NameOnly,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "mirrorLodBias"), "", 0.25f, 1f, false, 2, ValueDisplayMode.Raw));

                PanelDropdown dropdownMirrorDepth = PanelDropdown.CreateNewEntry(rows);
                NameOnly(dropdownMirrorDepth, Gfx + "mirrorDepth");
                dropdownMirrorDepth.AssignEntries(new List<string> { BasisSettingsDefaults.MirrorAuto, "16", "24", "32" });
                dropdownMirrorDepth.AssignBinding(BasisSettingsDefaults.MirrorDepthBits);

                PanelDropdown dropdownMirrorMsaa = PanelDropdown.CreateNewEntry(rows);
                NameOnly(dropdownMirrorMsaa, Gfx + "mirrorMsaa");
                dropdownMirrorMsaa.AssignEntries(new List<string> { BasisSettingsDefaults.MirrorAuto, "2", "4", "8" });
                dropdownMirrorMsaa.AssignBinding(BasisSettingsDefaults.MirrorMsaaFloor);

                AddToggle(rows, BasisSettingsDefaults.MirrorDistanceRateTiers, Gfx + "mirrorRateTiers", NameOnly);
                AddToggle(rows, BasisSettingsDefaults.MirrorDepthPrecisionGuard, Gfx + "mirrorDepthGuard", NameOnly);
            }, BasisFrameCostSide.Both));

            ShowState(section, () =>
            {
                if (BasisSettingsDefaults.UseMirrorQualityOverride.RawValue)
                {
                    return BasisSettingsDefaults.MirrorQuality.RawValue;
                }
                string cap = BasisSettingsDefaults.MirrorResolutionCap.RawValue;
                return cap == BasisSettingsDefaults.MirrorAuto ? BasisLocalization.Get(AsInWorld) : BasisLocalization.Get(Gfx + "state.atMost", cap);
            }, BasisSettingsDefaults.UseMirrorQualityOverride, BasisSettingsDefaults.MirrorQuality, BasisSettingsDefaults.MirrorResolutionCap);
        }

        private static void BuildBloomGroup(RectTransform parent, RectTransform page)
        {
            BasisSettingsBinding<bool> use = BasisSettingsDefaults.UseBloomOverride;
            PanelSectionToggle section = AddGroup(parent, page, Gfx + "bloom.title", rows =>
            {
                PanelToggle toggle = AddToggle(rows, use, Gfx + "bloom.override", Name);
                PanelSlider intensity = AddSlider(rows, BasisSettingsDefaults.BloomIntensity, Gfx + "bloom.intensity", NameShort,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "bloom.intensity"), "",
                        BasisSettingsDefaults.BLOOM_INTENSITY_MIN, BasisSettingsDefaults.BLOOM_INTENSITY_MAX, false, 2, ValueDisplayMode.Raw));
                HideBehind(toggle, rows, page, intensity);
                HoldBack(toggle, page, () => Tier == BasisQualityTier.VeryLow ? OffAtTier() : null);
            }, BasisFrameCostSide.Gpu);
            ShowState(section, () => PostEffectState(use, BasisSettingsDefaults.BloomIntensity), use, BasisSettingsDefaults.BloomIntensity, BasisSettingsDefaults.QualityLevel);
        }

        private static void BuildMotionBlurGroup(RectTransform parent, RectTransform page)
        {
            BasisSettingsBinding<bool> use = BasisSettingsDefaults.UseMotionBlurOverride;
            PanelSectionToggle section = AddGroup(parent, page, Gfx + "motionBlur.title", rows =>
            {
                PanelToggle toggle = AddToggle(rows, use, Gfx + "motionBlur.override", Name);
                PanelSlider intensity = AddSlider(rows, BasisSettingsDefaults.MotionBlurIntensity, Gfx + "motionBlur.intensity", Name,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "motionBlur.intensity"), "",
                        BasisSettingsDefaults.MOTION_BLUR_INTENSITY_MIN, BasisSettingsDefaults.MOTION_BLUR_INTENSITY_MAX, false, 2, ValueDisplayMode.Raw));
                PanelSlider clamp = AddSlider(rows, BasisSettingsDefaults.MotionBlurClamp, Gfx + "motionBlur.clamp", NameOnly,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "motionBlur.clamp"), "",
                        BasisSettingsDefaults.MOTION_BLUR_CLAMP_MIN, BasisSettingsDefaults.MOTION_BLUR_CLAMP_MAX, false, 3, ValueDisplayMode.Raw));
                PanelDropdown quality = AddDropdown(rows, BasisSettingsDefaults.MotionBlurQuality, Gfx + "motionBlur.quality", NameOnly,
                    new List<string> { "Low", "Medium", "High" },
                    new List<string> { Gfx + "quality.low", Gfx + "quality.medium", Gfx + "quality.high" });
                PanelDropdown mode = AddDropdown(rows, BasisSettingsDefaults.MotionBlurMode, Gfx + "motionBlur.mode", NameOnly,
                    new List<string> { "Camera Only", "Camera And Objects" },
                    new List<string> { Gfx + "motionBlur.mode.cameraOnly", Gfx + "motionBlur.mode.cameraAndObjects" });
                HideBehind(toggle, rows, page, intensity, clamp, quality, mode);
                HoldBack(toggle, page, () => Tier == BasisQualityTier.VeryLow ? OffAtTier() : null);
            }, BasisFrameCostSide.Gpu);
            ShowState(section, () => PostEffectState(use, BasisSettingsDefaults.MotionBlurIntensity), use, BasisSettingsDefaults.MotionBlurIntensity, BasisSettingsDefaults.QualityLevel);
        }

        private static string PostEffectState(BasisSettingsBinding<bool> use, BasisSettingsBinding<float> amount)
        {
            return Tier == BasisQualityTier.VeryLow ? BasisLocalization.Get(Gfx + "state.offAt", TierName(Tier)) : OverrideState(use, amount);
        }

        /// <summary>Shows the rows only while their switch is on. A search for one of them leads to the switch.</summary>
        private static void HideBehind(PanelToggle toggle, RectTransform rows, RectTransform page, params PanelComponent[] details)
        {
            void Show(bool on)
            {
                for (int Index = 0; Index < details.Length; Index++)
                {
                    details[Index].Descriptor.SetActive(on);
                }
            }
            for (int Index = 0; Index < details.Length; Index++)
            {
                details[Index].Descriptor.SearchStandIn = toggle.Descriptor;
            }
            Show(toggle.Value);
            toggle.OnValueChanged += val =>
            {
                Show(val);
                Relayout(rows, page);
            };
        }

        // ---- Avatars: how far, how many and how detailed other players are -------------------------

        private static void BuildAvatarsGroup(RectTransform page)
        {
            PanelSlider.SliderSettings Range() => PanelSlider.SliderSettings.Distance(BasisLocalization.Get("settings.general.avatarRange"), 250);

            PanelSectionToggle section = AddGroup(page, page, Gfx + "group.avatars", rows =>
            {
                AddSlider(rows, BasisSettingsDefaults.AvatarRange, "settings.general.avatarRange", Name, Range());
                AddToggle(rows, BasisSettingsDefaults.AvatarRangeIndicator, Gfx + "avatarRangeIndicator", Name);

                PanelToggle toggleLimitAvatars = AddToggle(rows, BasisSettingsDefaults.UseMaxVisibleAvatars, "settings.general.limitAvatars", Name);
                PanelSlider sliderMaxVisibleAvatars = AddSlider(rows, BasisSettingsDefaults.MaxVisibleAvatars, "settings.general.maxAvatars", Name,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.maxAvatars"), 0, 250, true, 0, ValueDisplayMode.Raw));
                HideBehind(toggleLimitAvatars, rows, page, sliderMaxVisibleAvatars);

                AddSlider(rows, BasisSettingsDefaults.AvatarMeshLOD, Gfx + "avatarLod", Name,
                    new PanelSlider.SliderSettings(BasisLocalization.Get(Gfx + "avatarLod"), "", 0, 1, false, 3, ValueDisplayMode.Percentage));
                AddToggle(rows, BasisSettingsDefaults.LocalHeadBlendShapes, Gfx + "localHeadBlendShapes", Name);
            }, BasisFrameCostSide.Both, nested =>
            {
                AddGroup(nested, page, FineTune, rows =>
                {
                    AddToggle(rows, BasisSettingsDefaults.UseAvatarSkinLod, Gfx + "avatarSkinLod", NameOnly);
                    AddToggle(rows, BasisSettingsDefaults.UseAvatarShadowLod, Gfx + "avatarShadowLod", NameOnly);
                    AddSlider(rows, BasisSettingsDefaults.PoseLOD, Gfx + "poseLod.bias", NameOnly,
                        PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(Gfx + "poseLod.bias"), 0, 5, true, 0, ValueDisplayMode.Raw));
                    AddToggle(rows, BasisSettingsDefaults.UseAvatarVisibilityCull, Gfx + "avatarVisibilityCull", NameOnly);
                }, BasisFrameCostSide.Both);
                SettingsProviderPerformanceLimits.BuildJiggleSection(nested, page);
            });

            ShowState(section, () =>
            {
                string range = PanelSlider.FormatValue(BasisSettingsDefaults.AvatarRange.RawValue, Range());
                return BasisSettingsDefaults.UseMaxVisibleAvatars.RawValue
                    ? range + ", " + BasisLocalization.Get(Gfx + "state.atMost", Mathf.RoundToInt(BasisSettingsDefaults.MaxVisibleAvatars.RawValue))
                    : range;
            }, BasisSettingsDefaults.AvatarRange, BasisSettingsDefaults.UseMaxVisibleAvatars, BasisSettingsDefaults.MaxVisibleAvatars);
        }

        // ---- Advanced: things that are set once, if ever -------------------------------------------

        private static void BuildAdvancedGroup(RectTransform page)
        {
            AddGroup(page, page, "ui.advanced", rows =>
            {
                BuildRendererRows(rows);

                PanelDropdown dropdownOpaqueDownsampling = AddDropdown(rows, BasisSettingsDefaults.OpaqueDownsampling, Gfx + "opaqueDownsampling", Name,
                    new List<string> { "None", "2x Bilinear", "4x Box", "4x Bilinear" },
                    new List<string> { Gfx + "opaqueDownsampling.none", Gfx + "opaqueDownsampling.2xBilinear", Gfx + "opaqueDownsampling.4xBox", Gfx + "opaqueDownsampling.4xBilinear" },
                    new List<string> { Gfx + "opaqueDownsampling.none.tooltip", Gfx + "opaqueDownsampling.2xBilinear.tooltip", Gfx + "opaqueDownsampling.4xBox.tooltip", Gfx + "opaqueDownsampling.4xBilinear.tooltip" });
                dropdownOpaqueDownsampling.Descriptor.AddSearchWords(Gfx + "quality.title");
                // Below Medium there is no copy of the scene to make smaller.
                HoldBack(dropdownOpaqueDownsampling, page, () => Tier < BasisQualityTier.Medium ? OffAtTier() : null);

                PanelDropdown dropdownMemoryAllocation = PanelDropdown.CreateNewEntry(rows);
                Name(dropdownMemoryAllocation, Gfx + "memoryAllocation");
                dropdownMemoryAllocation.Descriptor.AddSearchWords(Gfx + "quality.title");
                dropdownMemoryAllocation.AssignEntries(
                    new List<string> { "Dynamic", "256", "512", "1024", "2048", "4096", "8192" },
                    new List<string> { BasisLocalization.Get(Gfx + "memoryAllocation.dynamic"), "256", "512", "1024", "2048", "4096", "8192" },
                    new List<string> { BasisLocalization.Get(Gfx + "memoryAllocation.dynamic.tooltip") });
                dropdownMemoryAllocation.AssignBinding(BasisSettingsDefaults.MemoryAllocation);

                // Read once, when the GPU Resident Drawer is built at startup. The toggle saves now and
                // lands on the next launch. Not built at all where the drawer is off (Android, headless).
                if (BasisGpuOcclusionCulling.IsSupported)
                {
                    PanelToggle toggleGpuOcclusionCulling = PanelToggle.CreateNewEntry(rows);
                    toggleGpuOcclusionCulling.AssignBinding(BasisSettingsDefaults.UseGpuOcclusionCulling);
                    Name(toggleGpuOcclusionCulling, Gfx + "gpuOcclusionCulling");
                    toggleGpuOcclusionCulling.Descriptor.AddSearchWords("settings.graphics.quality.title");

                    void SyncGpuOcclusionRestartNotice(bool _)
                    {
                        toggleGpuOcclusionCulling.Descriptor.SetTitle(BasisGpuOcclusionCulling.NeedsRestart
                            ? BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart")
                            : BasisLocalization.Get("settings.graphics.gpuOcclusionCulling"));
                    }

                    SyncGpuOcclusionRestartNotice(false);
                    BasisSettingsDefaults.UseGpuOcclusionCulling.OnChanged += SyncGpuOcclusionRestartNotice;
                    toggleGpuOcclusionCulling.OnInstanceReleased += () =>
                        BasisSettingsDefaults.UseGpuOcclusionCulling.OnChanged -= SyncGpuOcclusionRestartNotice;

                    // Offered on the control's own change only, so resetting the whole graphics tab
                    // doesn't throw a relaunch prompt. Flipping back to the booted value clears
                    // NeedsRestart and asks nothing.
                    toggleGpuOcclusionCulling.OnValueChanged += _ =>
                    {
                        if (!BasisGpuOcclusionCulling.NeedsRestart || !BasisAppRelaunch.IsSupported)
                        {
                            return;
                        }

                        if (BasisMainMenu.Instance == null)
                        {
                            return;
                        }

                        if (BasisMainMenu.Instance.Dialogue)
                        {
                            BasisMainMenu.Instance.Dialogue.ReleaseInstance();
                        }

                        BasisMainMenu.Instance.OpenDialogue(
                            BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.title"),
                            BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.prompt"),
                            BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.now"),
                            BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.later"),
                            accepted =>
                            {
                                if (accepted)
                                {
                                    BasisAppRelaunch.RebootAndReconnect();
                                }
                            });
                    };
                }

                PanelToggle toggleCameraClipOverride = AddToggle(rows, BasisSettingsDefaults.UseCameraClipOverride, Gfx + "cameraClip.override", Name);
                toggleCameraClipOverride.Descriptor.AddSearchWords(Gfx + "overrides.title");
                PanelSlider sliderCameraNear = AddSlider(rows, BasisSettingsDefaults.CameraClipNear, Gfx + "cameraClip.near", NameOnly,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(Gfx + "cameraClip.near"), 0.001f, 0.1f, false, 3, ValueDisplayMode.Meters));
                PanelSlider sliderCameraFar = AddSlider(rows, BasisSettingsDefaults.CameraClipFar, Gfx + "cameraClip.far", NameOnly,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(Gfx + "cameraClip.far"), 10f, 5000f, true, 0, ValueDisplayMode.Meters));
                HideBehind(toggleCameraClipOverride, rows, page, sliderCameraNear, sliderCameraFar);
            }, BasisFrameCostSide.Both);
        }
    }
}
