using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.Receivers;
#if BASIS_HAS_STEAMAUDIO && STEAMAUDIO_ENABLED && !UNITY_WEBGL
using SteamAudio;
#endif
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Basis.Scripts.Settings;

namespace Basis.BasisUI
{
    /// <summary>
    /// Settings tab for remote player audio configuration.
    /// Exposes AudioSource and Steam Audio settings that apply to all remote players.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class SettingsProviderRemoteAudio
    {
        [RuntimeInitializeOnLoadMethod]
        static void Init()
        {
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyRemoteAudioToAll;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplyRemoteAudioToAll;
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyHrtfProfile;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplyHrtfProfile;
        }

        /// <summary>
        /// The microphone modes only admins may put on their menu bar. Nobody else sees the section, and an admin gets or loses it
        /// while the page is open.
        /// </summary>
        private static void AddAdminModes(RectTransform container, Action rebuildLayout)
        {
            PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor group = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                section, container, BasisLocalization.Get("settings.audio.announceShout"), showGroupTitle: false);

            PanelToggle announceToggle = PanelToggle.CreateNewEntry(group);
            announceToggle.Descriptor.SetTitle(BasisLocalization.Get("settings.admin.title.showAnnounceOnMenuBar"));
            announceToggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.admin.title.showAnnounceOnMenuBar.tooltip"));
            announceToggle.Descriptor.AddSearchWords("settings.admin.title.audioModes");
            announceToggle.AssignBinding(BasisSettingsDefaults.AnnounceShowOnMenuBar);

            PanelToggle shoutToggle = PanelToggle.CreateNewEntry(group);
            shoutToggle.Descriptor.SetTitle(BasisLocalization.Get("settings.admin.title.showShoutOnMenuBar"));
            shoutToggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.admin.title.showShoutOnMenuBar.tooltip"));
            shoutToggle.Descriptor.AddSearchWords("settings.admin.title.audioModes");
            shoutToggle.AssignBinding(BasisSettingsDefaults.ShoutMode);

            void ShowForAdmins()
            {
                bool announce = BasisTalkModeManager.LocalCanAnnounce(), shout = BasisTalkModeManager.LocalCanShout();
                announceToggle.Descriptor.SetActive(announce);
                shoutToggle.Descriptor.SetActive(shout);
                PanelSectionToggleHelpers.SetSectionVisible(section, group, announce || shout);
                rebuildLayout();
            }

            BasisNetworkManagement.OnlocalPermissionsChanged += ShowForAdmins;
            announceToggle.OnInstanceReleased += () => BasisNetworkManagement.OnlocalPermissionsChanged -= ShowForAdmins;
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(section, group, true, _ => rebuildLayout());
            ShowForAdmins();
        }

        public static void BuildRemoteAudioUI(RectTransform container)
        {
            RectTransform layoutRoot = container;
            void RebuildLayout() => LayoutRebuilder.ForceRebuildLayoutImmediate(layoutRoot);

            // ─────────────── LISTENER DIRECTIONAL DAMPENING (always visible) ───────────────
            PanelSectionToggle remotePlayersToggle = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor listenerDampenGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                remotePlayersToggle,
                container,
                BasisLocalization.Get("settings.remoteAudio.remotePlayers"),
                showGroupTitle: false);

            // Hearing Range (relocated from General). Lives here because it
            // governs at what distance any remote player becomes audible.
            // The "Limit Audio Sources" cap is an advanced control and lives
            // in the Audio Source group below.
            PanelSlider sliderHearingRange = PanelSlider.CreateEntryAndBind(
                listenerDampenGroup,
                PanelSlider.SliderSettings.Distance(BasisLocalization.Get("settings.general.hearingRange"), BasisNetworkModeration.ServerMaxHearingRangeMeters),
                BasisSettingsDefaults.HearingRange);
            sliderHearingRange.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.hearingRange.tooltip"));
            BasisAudioRangeSliderLimit.Attach(sliderHearingRange, BasisAudioRangeSliderLimit.RangeKind.Hearing);

            PanelToggle toggleHearingRangeIndicator = PanelToggle.CreateNewEntry(listenerDampenGroup);
            toggleHearingRangeIndicator.AssignBinding(BasisSettingsDefaults.HearingRangeIndicator);
            toggleHearingRangeIndicator.Descriptor.SetTitle(BasisLocalization.Get("settings.remoteAudio.hearingRangeIndicator"));
            toggleHearingRangeIndicator.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.hearingRangeIndicator.tooltip"));

            PanelToggle toggleAlternateHearing = PanelToggle.CreateNewEntry(listenerDampenGroup);
            toggleAlternateHearing.AssignBinding(BasisSettingsDefaults.UseAlternateHearingRange);
            toggleAlternateHearing.Descriptor.SetTitle(BasisLocalization.Get("settings.remoteAudio.useAlternateHearingRange"));
            toggleAlternateHearing.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.useAlternateHearingRange.tooltip"));

            PanelSlider sliderAlternateHearing = PanelSlider.CreateEntryAndBind(
                listenerDampenGroup,
                PanelSlider.SliderSettings.Distance(BasisLocalization.Get("settings.remoteAudio.alternateHearingRange"), BasisNetworkModeration.ServerMaxHearingRangeMeters),
                BasisSettingsDefaults.AlternateHearingRange);
            sliderAlternateHearing.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.alternateHearingRange.tooltip"));
            BasisAudioRangeSliderLimit.Attach(sliderAlternateHearing, BasisAudioRangeSliderLimit.RangeKind.Hearing);

            // Only the range in use is shown.
            void ShowRangeInUse(bool alternate)
            {
                sliderHearingRange.Descriptor.SetActive(!alternate);
                sliderAlternateHearing.Descriptor.SetActive(alternate);
            }
            ShowRangeInUse(toggleAlternateHearing.Value);
            toggleAlternateHearing.OnValueChanged += alternate =>
            {
                ShowRangeInUse(alternate);
                RebuildLayout();
            };

            PanelSlider sliderListenerConeAngle = PanelSlider.CreateEntryAndBind(
                listenerDampenGroup,
                PanelSlider.SliderSettings.Degrees(BasisLocalization.Get("settings.remoteAudio.coneOfInfluence"), 30f, 360f, true, 0),
                BasisSettingsDefaults.RAListenerConeAngle);
            sliderListenerConeAngle.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.coneOfInfluence.tooltip"));

            PanelSlider sliderListenerDampenAmount = PanelSlider.CreateEntryAndBind(
                listenerDampenGroup,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.remoteAudio.maxDampening"), 1f, 95f, true, 0, ValueDisplayMode.Percentage),
                BasisSettingsDefaults.RAListenerDampenAmount);
            sliderListenerDampenAmount.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.maxDampening.tooltip"));

            // Dampen amount only visible when cone angle < 360 (otherwise no dampening occurs)
            bool dampeningActive = BasisSettingsDefaults.RAListenerConeAngle.RawValue < 360f;
            sliderListenerDampenAmount.Descriptor.SetActive(dampeningActive);
            sliderListenerConeAngle.OnValueChanged += (val) =>
            {
                sliderListenerDampenAmount.Descriptor.SetActive(val < 360f);
                RebuildLayout();
            };

            SettingsProvider.AddDeveloperGizmoToggle(listenerDampenGroup, "settings.developer.audioRanges", BasisSettingsDefaults.GizmoAudioRanges);
            SettingsProvider.AddDeveloperGizmoToggle(listenerDampenGroup, "settings.developer.audioListenerCone", BasisSettingsDefaults.GizmoAudioListenerCone);
            SettingsProvider.AddDeveloperGizmoToggle(listenerDampenGroup, "settings.developer.audioLevels", BasisSettingsDefaults.GizmoAudioLevels);

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(remotePlayersToggle, listenerDampenGroup, true,
                _ => RebuildLayout());

            AddAdminModes(container, RebuildLayout);

            // ─────────────── ADVANCED ───────────────
            PanelSectionToggle advancedToggle = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor advancedGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                advancedToggle, container, BasisLocalization.Get("ui.advanced"), showGroupTitle: false);
            container = advancedGroup.ContentParent;

            // ─────────────── INTERFACE SOUNDS (advanced) ───────────────
            PanelSectionToggleHelpers.CreateDeferredBoxedSection(container,
                BasisLocalization.Get("settings.audio.sounds.title"), container =>
            {
                PanelToggle toggleSoundHover = PanelToggle.CreateNewEntry(container);
                toggleSoundHover.AssignBinding(BasisSettingsDefaults.SoundHover);
                toggleSoundHover.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.hover"));
                toggleSoundHover.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.hover.tooltip"));

                PanelToggle toggleSoundPress = PanelToggle.CreateNewEntry(container);
                toggleSoundPress.AssignBinding(BasisSettingsDefaults.SoundPress);
                toggleSoundPress.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.press"));
                toggleSoundPress.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.press.tooltip"));

                PanelToggle toggleSoundGrab = PanelToggle.CreateNewEntry(container);
                toggleSoundGrab.AssignBinding(BasisSettingsDefaults.SoundGrab);
                toggleSoundGrab.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.grab"));
                toggleSoundGrab.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.grab.tooltip"));

                PanelToggle toggleSoundChat = PanelToggle.CreateNewEntry(container);
                toggleSoundChat.AssignBinding(BasisSettingsDefaults.SoundChat);
                toggleSoundChat.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.chat"));
                toggleSoundChat.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.chat.tooltip"));

                PanelToggle toggleSoundMicrophone = PanelToggle.CreateNewEntry(container);
                toggleSoundMicrophone.AssignBinding(BasisSettingsDefaults.SoundMicrophone);
                toggleSoundMicrophone.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.microphone"));
                toggleSoundMicrophone.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.microphone.tooltip"));

                PanelToggle toggleSoundMicrophonePushToTalk = PanelToggle.CreateNewEntry(container);
                toggleSoundMicrophonePushToTalk.AssignBinding(BasisSettingsDefaults.SoundMicrophonePushToTalk);
                toggleSoundMicrophonePushToTalk.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.microphone.pushToTalk"));
                toggleSoundMicrophonePushToTalk.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.microphone.pushToTalk.tooltip"));

                PanelToggle toggleSoundCamera = PanelToggle.CreateNewEntry(container);
                toggleSoundCamera.AssignBinding(BasisSettingsDefaults.SoundCamera);
                toggleSoundCamera.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.camera"));
                toggleSoundCamera.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.camera.tooltip"));
            }, _ => RebuildLayout());

            // ─────────────── AUDIO SOURCE (advanced) ───────────────
            PanelSlider sliderMaxAudioSources = null;
            PanelDropdown dropdownCurvePreset = null;
            PanelSlider sliderCurvePoint25 = null;
            PanelSlider sliderCurvePoint50 = null;
            PanelSlider sliderCurvePoint75 = null;
            PanelSectionToggleHelpers.CreateDeferredBoxedSection(container,
                BasisLocalization.Get("settings.remoteAudio.audioSource"), container =>
            {
                PanelToggle toggleLimitAudio = PanelToggle.CreateNewEntry(container);
                toggleLimitAudio.AssignBinding(BasisSettingsDefaults.UseMaxAudioSources);
                toggleLimitAudio.Descriptor.SetTitle(BasisLocalization.Get("settings.general.limitAudio"));
                toggleLimitAudio.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.limitAudio.tooltip"));

                sliderMaxAudioSources = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.maxAudio"), 0, 250, true, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.MaxAudioSources);
                sliderMaxAudioSources.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.maxAudio.tooltip"));

                sliderMaxAudioSources.Descriptor.SetActive(toggleLimitAudio.Value);
                toggleLimitAudio.OnValueChanged += (val) =>
                {
                    sliderMaxAudioSources.Descriptor.SetActive(val);
                    RebuildLayout();
                };

                PanelSlider sliderMinDistance = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.remoteAudio.minDistance"), 0.1f, 10f, false, 2, ValueDisplayMode.Meters),
                    BasisSettingsDefaults.RAMinDistance);
                sliderMinDistance.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.minDistance.tooltip"));

                PanelDropdown dropdownRolloffMode = PanelDropdown.CreateNewEntry(container);
                dropdownRolloffMode.Descriptor.SetTitle(BasisLocalization.Get("settings.remoteAudio.rolloffMode"));
                dropdownRolloffMode.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.rolloffMode.tooltip"));
                dropdownRolloffMode.AssignLocalizedEntries(
                    new List<string> { "Logarithmic", "Linear", "Custom" },
                    new List<string> { "settings.remoteAudio.rolloff.logarithmic", "settings.remoteAudio.rolloff.linear", "settings.remoteAudio.rolloff.custom" });
                dropdownRolloffMode.AssignBinding(BasisSettingsDefaults.RARolloffMode);

                dropdownCurvePreset = PanelDropdown.CreateNewEntry(container);
                dropdownCurvePreset.Descriptor.SetTitle(BasisLocalization.Get("settings.remoteAudio.curvePreset"));
                dropdownCurvePreset.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.curvePreset.tooltip"));
                dropdownCurvePreset.AssignLocalizedEntries(
                    new List<string> { "Natural", "Legacy", "Sharp Falloff", "Gradual", "Inverse Square", "Flat", "User Defined" },
                    new List<string> { "settings.remoteAudio.curve.natural", "settings.remoteAudio.curve.legacy", "settings.remoteAudio.curve.sharp", "settings.remoteAudio.curve.gradual", "settings.remoteAudio.curve.inverseSquare", "settings.remoteAudio.curve.flat", "settings.remoteAudio.curve.userDefined" });
                dropdownCurvePreset.AssignBinding(BasisSettingsDefaults.RARolloffCurvePreset);

                sliderCurvePoint25 = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.remoteAudio.volume25"), 0f, 1f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RACurvePoint25);
                sliderCurvePoint25.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.volume25.tooltip"));

                sliderCurvePoint50 = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.remoteAudio.volume50"), 0f, 1f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RACurvePoint50);
                sliderCurvePoint50.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.volume50.tooltip"));

                sliderCurvePoint75 = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.remoteAudio.volume75"), 0f, 1f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RACurvePoint75);
                sliderCurvePoint75.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.volume75.tooltip"));

                // Curve preset visible when rolloff mode is Custom
                // User curve sliders visible when rolloff is Custom AND preset is User Defined
                bool isCustomRolloff = string.Equals(BasisSettingsDefaults.RARolloffMode.RawValue, "custom", StringComparison.OrdinalIgnoreCase);
                bool isUserCurve = string.Equals(BasisSettingsDefaults.RARolloffCurvePreset.RawValue, "user defined", StringComparison.OrdinalIgnoreCase);
                dropdownCurvePreset.Descriptor.SetActive(isCustomRolloff);
                sliderCurvePoint25.Descriptor.SetActive(isCustomRolloff && isUserCurve);
                sliderCurvePoint50.Descriptor.SetActive(isCustomRolloff && isUserCurve);
                sliderCurvePoint75.Descriptor.SetActive(isCustomRolloff && isUserCurve);

                dropdownRolloffMode.OnValueChanged += (val) =>
                {
                    bool custom = string.Equals(val, "custom", StringComparison.OrdinalIgnoreCase);
                    bool userDefined = string.Equals(BasisSettingsDefaults.RARolloffCurvePreset.RawValue, "user defined", StringComparison.OrdinalIgnoreCase);
                    dropdownCurvePreset.Descriptor.SetActive(custom);
                    sliderCurvePoint25.Descriptor.SetActive(custom && userDefined);
                    sliderCurvePoint50.Descriptor.SetActive(custom && userDefined);
                    sliderCurvePoint75.Descriptor.SetActive(custom && userDefined);
                    RebuildLayout();
                };

                dropdownCurvePreset.OnValueChanged += (val) =>
                {
                    bool userDefined = string.Equals(val, "user defined", StringComparison.OrdinalIgnoreCase);
                    sliderCurvePoint25.Descriptor.SetActive(userDefined);
                    sliderCurvePoint50.Descriptor.SetActive(userDefined);
                    sliderCurvePoint75.Descriptor.SetActive(userDefined);
                    RebuildLayout();
                };
                /*
                PanelSlider sliderSpread = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Degrees("Spread", 0f, 360f, true, 0),
                    BasisSettingsDefaults.RASpread);

                PanelSlider sliderDoppler = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced("Doppler Level", 0f, 5f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RADopplerLevel);
                */
                PanelSlider sliderSpatialBlend = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.remoteAudio.spatialBlend"), 0f, 1f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RASpatialBlend);
                sliderSpatialBlend.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.spatialBlend.tooltip"));

                PanelToggle toggleToneShaping = PanelToggle.CreateNewEntry(container);
                toggleToneShaping.Descriptor.SetTitle(BasisLocalization.Get("settings.remoteAudio.toneShaping"));
                toggleToneShaping.Descriptor.SetTooltip(BasisLocalization.Get("settings.remoteAudio.toneShaping.tooltip"));
                toggleToneShaping.AssignBinding(BasisSettingsDefaults.RAVoiceToneShaping);
                /*
                PanelSlider sliderPriority = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced("Priority", 0f, 256f, true, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RAPriority);
                */
            }, visible =>
            {
                if (visible && sliderMaxAudioSources != null)
                {
                    sliderMaxAudioSources.Descriptor.SetActive(BasisSettingsDefaults.UseMaxAudioSources.RawValue);
                    bool custom = string.Equals(BasisSettingsDefaults.RARolloffMode.RawValue, "custom", StringComparison.OrdinalIgnoreCase);
                    bool userDefined = string.Equals(BasisSettingsDefaults.RARolloffCurvePreset.RawValue, "user defined", StringComparison.OrdinalIgnoreCase);
                    dropdownCurvePreset.Descriptor.SetActive(custom);
                    sliderCurvePoint25.Descriptor.SetActive(custom && userDefined);
                    sliderCurvePoint50.Descriptor.SetActive(custom && userDefined);
                    sliderCurvePoint75.Descriptor.SetActive(custom && userDefined);
                }
                RebuildLayout();
            });

            SettingsProvider.BuildPackageSections(SettingsPackageSlot.AudioAdvanced, container, layoutRoot);

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(advancedToggle, advancedGroup, false,
                _ => RebuildLayout());
        }

        public static void ResetRemoteAudioToDefaults()
        {
            // AudioSource
            BasisSettingsDefaults.RAMinDistance.ResetToDefault();
            BasisSettingsDefaults.RAVoiceToneShaping.ResetToDefault();
            BasisSettingsDefaults.RARolloffMode.ResetToDefault();
            BasisSettingsDefaults.RARolloffCurvePreset.ResetToDefault();
            BasisSettingsDefaults.RACurvePoint25.ResetToDefault();
            BasisSettingsDefaults.RACurvePoint50.ResetToDefault();
            BasisSettingsDefaults.RACurvePoint75.ResetToDefault();
            BasisSettingsDefaults.RASpread.ResetToDefault();
            BasisSettingsDefaults.RADopplerLevel.ResetToDefault();
            BasisSettingsDefaults.RASpatialBlend.ResetToDefault();
            BasisSettingsDefaults.RAPriority.ResetToDefault();

            // Listener Dampening
            BasisSettingsDefaults.RAListenerConeAngle.ResetToDefault();
            BasisSettingsDefaults.RAListenerDampenAmount.ResetToDefault();

            ApplyRemoteAudioToAll();
        }

        /// <summary>
        /// Applies current remote audio settings to all active remote players.
        /// </summary>
        public static void ApplyRemoteAudioToAll()
        {
            foreach (var kvp in BasisNetworkPlayers.RemotePlayerReceivers)
            {
                BasisNetworkReceiver receiver = kvp.Value;
                if (receiver?.AudioReceiverModule != null && receiver.AudioReceiverModule.HasAudioSource)
                {
                    ApplyRemoteAudioTo(receiver.AudioReceiverModule);
                }
            }
        }

        /// <summary>
        /// (Re)builds the distance rolloff curve. Split out of <see cref="ApplyRemoteAudioTo"/>
        /// because <c>BasisAudioReceiver.ApplyRangeData</c> has to redo exactly this
        /// whenever <c>maxDistance</c> moves — a custom rolloff curve is evaluated at
        /// <c>distance / maxDistance</c>, so it is denominated in hearing ranges and
        /// cannot simply be carried across a range change.
        /// </summary>
        public static void ApplyDistanceCurves(BasisAudioReceiver receiver)
        {
            if (receiver == null || receiver.audioSource == null) return;
            AudioSource source = receiver.audioSource;

            if (source.rolloffMode == AudioRolloffMode.Custom)
            {
                AnimationCurve rolloff = GetRolloffCurvePreset(BasisSettingsDefaults.RARolloffCurvePreset.RawValue,
                                                               source.maxDistance);
                receiver.RolloffCurve = rolloff;
                source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, rolloff);
            }
            else
            {
                receiver.RolloffCurve = null;
            }
        }

        /// <summary>
        /// Applies current remote audio settings to a single audio receiver.
        /// </summary>
        public static void ApplyRemoteAudioTo(BasisAudioReceiver receiver)
        {
            if (receiver == null || receiver.audioSource == null)
            {
                return;
            }

            AudioSource source = receiver.audioSource;

            // AudioSource settings
            source.minDistance = BasisSettingsDefaults.RAMinDistance.RawValue;
            // Before ApplyDistanceCurves, which only bakes the custom curve when the mode is
            // already Custom. Nothing used to write this at all: the dropdown was bound,
            // localized and persisted, but every remote source just kept whatever the prefab
            // authored, so picking Logarithmic or Linear did nothing.
            source.rolloffMode = ParseRolloffMode(BasisSettingsDefaults.RARolloffMode.RawValue);
            ApplyDistanceCurves(receiver);
            source.spread = BasisSettingsDefaults.RASpread.RawValue;
            source.dopplerLevel = BasisSettingsDefaults.RADopplerLevel.RawValue;
            source.spatialBlend = BasisSettingsDefaults.RASpatialBlend.RawValue;
            source.priority = (int)BasisSettingsDefaults.RAPriority.RawValue;
            source.spatialize = true;
            source.spatializePostEffects = true;

#if BASIS_HAS_STEAMAUDIO && STEAMAUDIO_ENABLED && !UNITY_WEBGL
            // Steam Audio settings
            if (source.TryGetComponent<SteamAudioSource>(out var sa))
            {
                // HRTF
                sa.directBinaural = BasisSettingsDefaults.RADirectBinaural.RawValue;
                sa.perspectiveCorrection = BasisSettingsDefaults.RAPerspectiveCorrection.RawValue;
                sa.interpolation = ParseInterpolation(BasisSettingsDefaults.RAInterpolation.RawValue);

                // Propagation
                sa.distanceAttenuation = BasisSettingsDefaults.RADistanceAttenuation.RawValue;
                sa.distanceAttenuationInput = ParseDistanceAttenuationInput(BasisSettingsDefaults.RADistanceAttenuationInput.RawValue);
                sa.airAbsorption = BasisSettingsDefaults.RAAirAbsorption.RawValue;
                sa.airAbsorptionInput = ParseAirAbsorptionInput(BasisSettingsDefaults.RAAirAbsorptionInput.RawValue);
                sa.airAbsorptionLow = BasisSettingsDefaults.RAAirAbsorptionLow.RawValue;
                sa.airAbsorptionMid = BasisSettingsDefaults.RAAirAbsorptionMid.RawValue;
                sa.airAbsorptionHigh = BasisSettingsDefaults.RAAirAbsorptionHigh.RawValue;

                // Directivity
                sa.directivity = BasisSettingsDefaults.RADirectivity.RawValue;
                sa.dipoleWeight = BasisSettingsDefaults.RADipoleWeight.RawValue;
                sa.dipolePower = BasisSettingsDefaults.RADipolePower.RawValue;

                // Occlusion
                sa.occlusion = BasisSettingsDefaults.RAOcclusion.RawValue;
                sa.occlusionType = ParseOcclusionType(BasisSettingsDefaults.RAOcclusionType.RawValue);
                sa.occlusionRadius = BasisSettingsDefaults.RAOcclusionRadius.RawValue;
                sa.occlusionSamples = (int)BasisSettingsDefaults.RAOcclusionSamples.RawValue;

                // Transmission
                sa.transmission = BasisSettingsDefaults.RATransmission.RawValue;
                sa.transmissionType = ParseTransmissionType(BasisSettingsDefaults.RATransmissionType.RawValue);
                sa.maxTransmissionSurfaces = (int)BasisSettingsDefaults.RAMaxTransmissionSurfaces.RawValue;

                // Mix
                sa.directMixLevel = BasisSettingsDefaults.RADirectMixLevel.RawValue;

                // Reflections
                sa.reflections = BasisSettingsDefaults.RAReflections.RawValue;
                sa.reflectionsMixLevel = BasisSettingsDefaults.RAReflectionsMixLevel.RawValue;
                sa.applyHRTFToReflections = BasisSettingsDefaults.RAApplyHRTFToReflections.RawValue;

                // Every boolean above feeds a flag set SteamAudioSource caches and only rebuilds
                // when it is told to. Without this the simulator keeps whatever the prefab
                // authored — occlusion, transmission and directivity silently never turn on in a
                // build, no matter what the settings say — because the only invalidation that
                // covers a plain field write is OnValidate, which is editor-only. ForceUpdate
                // below does not cover it; it pushes DSP parameters, not simulation flags.
                sa.MarkCacheDirty();
                // The rolloff mode, distances and baked curve all just moved; the native
                // attenuation callback reads its own snapshot of them, taken at init.
                sa.RefreshAttenuationData();
                sa.ForceUpdate();
            }
            else
            {
                BasisDebug.LogError("Missing SteamAudio");
            }
#endif

            // Global listener state, not per-source — but this stays on the per-source path
            // because it doubles as the retry that lands the profile once SteamAudioManager's
            // singleton exists, which it need not when the settings load event fires at startup.
            // ApplyHrtfProfile only latches on a successful apply, so every call after that one
            // is a string compare.
            ApplyHrtfProfile();

            RemoteAudioApplied?.Invoke(receiver);
        }

        /// <summary>
        /// Raised at the end of <see cref="ApplyRemoteAudioTo"/>, after the remote-audio settings
        /// have been written onto a receiver's AudioSource and Steam Audio source. A world or
        /// package that layers its own per-source changes on top (for example its own reflection
        /// policy) re-applies them here, so a settings pass or a pooled source being handed to a
        /// new player does not silently undo them. Main thread.
        /// </summary>
        public static event Action<BasisAudioReceiver> RemoteAudioApplied;

        /// <summary>
        /// Name of the HRTF profile the last <see cref="ApplyHrtfProfile"/> call actually landed
        /// on the Steam Audio listener. Latched on success only, so a call made before the
        /// manager singleton exists — <c>SetActiveHRTF</c> returns false — is retried rather
        /// than swallowed. Null until the first successful apply.
        /// </summary>
#if BASIS_HAS_STEAMAUDIO && STEAMAUDIO_ENABLED && !UNITY_WEBGL
        private static string _appliedHrtfProfile;
#endif

        /// <summary>
        /// Applies the user-selected HRTF profile to the Steam Audio listener. Reached once per
        /// remote source start, so the common case — profile unchanged and already applied — must
        /// not re-walk the name table: it is a single reference/string compare.
        /// </summary>
        public static void ApplyHrtfProfile()
        {
#if BASIS_HAS_STEAMAUDIO && STEAMAUDIO_ENABLED && !UNITY_WEBGL
            string requested = BasisSettingsDefaults.RAHrtfProfile.RawValue;
            if (_appliedHrtfProfile != null && string.Equals(_appliedHrtfProfile, requested, StringComparison.Ordinal))
            {
                return;
            }

            int index = SteamAudioManager.GetHRTFIndexByName(requested);
            bool applied = SteamAudioManager.SetActiveHRTF(index);

            // Latch only once the name table is actually populated. GetHRTFIndexByName cannot
            // distinguish "matched the first profile" from "found nothing, take 0", so latching
            // on an empty table would pin us to index 0 and never retry the real profile.
            string[] names = (SteamAudioManager.Singleton != null) ? SteamAudioManager.Singleton.hrtfNames : null;
            if (applied && names != null && names.Length > 0)
            {
                _appliedHrtfProfile = requested;
            }
#endif
        }

        private static AudioRolloffMode ParseRolloffMode(string value)
        {
            if (string.Equals(value, "logarithmic", StringComparison.OrdinalIgnoreCase))
                return AudioRolloffMode.Logarithmic;
            if (string.Equals(value, "linear", StringComparison.OrdinalIgnoreCase))
                return AudioRolloffMode.Linear;
            return AudioRolloffMode.Custom;
        }

#if BASIS_HAS_STEAMAUDIO && STEAMAUDIO_ENABLED && !UNITY_WEBGL
        private static HRTFInterpolation ParseInterpolation(string value)
        {
            if (string.Equals(value, "bilinear", StringComparison.OrdinalIgnoreCase))
                return HRTFInterpolation.Bilinear;
            return HRTFInterpolation.Nearest;
        }

        private static DistanceAttenuationInput ParseDistanceAttenuationInput(string value)
        {
            if (string.Equals(value, "physics based", StringComparison.OrdinalIgnoreCase))
                return DistanceAttenuationInput.PhysicsBased;
            return DistanceAttenuationInput.CurveDriven;
        }

        private static AirAbsorptionInput ParseAirAbsorptionInput(string value)
        {
            if (string.Equals(value, "user defined", StringComparison.OrdinalIgnoreCase))
                return AirAbsorptionInput.UserDefined;
            return AirAbsorptionInput.SimulationDefined;
        }

        private static OcclusionType ParseOcclusionType(string value)
        {
            if (string.Equals(value, "volumetric", StringComparison.OrdinalIgnoreCase))
                return OcclusionType.Volumetric;
            return OcclusionType.Raycast;
        }

        private static TransmissionType ParseTransmissionType(string value)
        {
            if (string.Equals(value, "frequency dependent", StringComparison.OrdinalIgnoreCase))
                return TransmissionType.FrequencyDependent;
            return TransmissionType.FrequencyIndependent;
        }
#endif

        /// <summary>
        /// Returns a custom rolloff AnimationCurve for the given preset name.
        /// Unity evaluates a custom rolloff at <c>distance / maxDistance</c> and
        /// ignores <c>minDistance</c> entirely, so every curve here is defined over
        /// 0..maxDistance and any near-field reference has to be baked in.
        /// </summary>
        private static AnimationCurve GetRolloffCurvePreset(string preset, float maxDistance)
        {
            if (string.Equals(preset, "natural", StringComparison.OrdinalIgnoreCase))
            {
                // Generated from the acoustic model rather than drawn by hand: the
                // inverse distance law, tapered to zero so the hearing-range cull is silent.
                return BasisVoiceAcoustics.BuildRolloffCurve(
                    BasisSettingsDefaults.RAMinDistance.RawValue,
                    maxDistance);
            }

            if (string.Equals(preset, "sharp falloff", StringComparison.OrdinalIgnoreCase))
            {
                // Drops quickly near the source, nearly silent by halfway
                return new AnimationCurve(
                    new Keyframe(0f, 1f, 0f, -6f),
                    new Keyframe(0.15f, 0.4f, -2.5f, -2.5f),
                    new Keyframe(0.35f, 0.1f, -0.5f, -0.5f),
                    new Keyframe(1f, 0f, -0.05f, 0f)
                );
            }

            if (string.Equals(preset, "gradual", StringComparison.OrdinalIgnoreCase))
            {
                // Slow, even falloff across the full range
                return new AnimationCurve(
                    new Keyframe(0f, 1f, 0f, -0.5f),
                    new Keyframe(0.5f, 0.6f, -0.7f, -0.7f),
                    new Keyframe(0.85f, 0.2f, -0.8f, -0.8f),
                    new Keyframe(1f, 0f, -0.5f, 0f)
                );
            }

            if (string.Equals(preset, "inverse square", StringComparison.OrdinalIgnoreCase))
            {
                // Physically realistic 1/r^2 approximation
                return new AnimationCurve(
                    new Keyframe(0f, 1f, 0f, -4f),
                    new Keyframe(0.1f, 0.7f, -3f, -3f),
                    new Keyframe(0.25f, 0.35f, -1.5f, -1.5f),
                    new Keyframe(0.5f, 0.1f, -0.3f, -0.3f),
                    new Keyframe(1f, 0f, -0.02f, 0f)
                );
            }

            if (string.Equals(preset, "flat", StringComparison.OrdinalIgnoreCase))
            {
                // Constant volume regardless of distance
                return AnimationCurve.Constant(0f, 1f, 1f);
            }

            if (string.Equals(preset, "user defined", StringComparison.OrdinalIgnoreCase))
            {
                // Build curve from user control points
                float v25 = Mathf.Clamp01(BasisSettingsDefaults.RACurvePoint25.RawValue);
                float v50 = Mathf.Clamp01(BasisSettingsDefaults.RACurvePoint50.RawValue);
                float v75 = Mathf.Clamp01(BasisSettingsDefaults.RACurvePoint75.RawValue);

                return new AnimationCurve(
                    new Keyframe(0f, 1f, 0f, 0f),
                    new Keyframe(0.25f, v25, 0f, 0f),
                    new Keyframe(0.5f, v50, 0f, 0f),
                    new Keyframe(0.75f, v75, 0f, 0f),
                    new Keyframe(1f, 0f, 0f, 0f)
                );
            }

            // "Legacy" — the hand-drawn curve that shipped before the acoustic model.
            // Kept selectable, but it is flat to ~6 m (only 21 % of the real level
            // change between 1 m and 4 m) and then falls 36 dB across the last
            // doubling, which is what made everyone sound equally close and then
            // vanish. Measured 8.3 dB RMS from a real talker over 0.5-15 m.
            return new AnimationCurve(
                new Keyframe(0.036f, 1f, -2.214f, -2.214f),
                new Keyframe(0.239f, 0.575f, -2.305f, -2.305f),
                new Keyframe(0.372f, 0.328f, -1.068f, -1.068f),
                new Keyframe(0.621f, 0.144f, -0.515f, -0.515f),
                new Keyframe(1f, 0f, -0.031f, -0.031f)
            );
        }
    }
}
