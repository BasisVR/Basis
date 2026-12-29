using Unity.Scripting.LifecycleManagement;
#if !BASIS_DISABLE_MICROPHONE
using Basis;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using System;
using System.Globalization;
using UnityEngine;

[AutoStaticsCleanup]
public partial class SMDMicrophone : BasisSettingsBase
{
    public static string[] MicrophoneDevices;

    public static event Action OnMicrophoneDevicesChanged;

    public static void SetDeviceList(string[] devices)
    {
        MicrophoneDevices = devices ?? Array.Empty<string>();
        OnMicrophoneDevicesChanged?.Invoke();
    }

    public enum BasisMicrophoneMode { OnActivation = 0, PushToTalk = 1 }

    public const float NoiseGateThresholdMax = 0.1f;

    [Serializable]
    public struct MicSettings
    {
        public string Microphone;
        public float Volume01;

        public bool UseDenoiser;

        public float LimitThreshold;
        public float LimitKnee;

        public float DenoiseMakeupDb;
        public float DenoiseWet;

        public bool UseAGC;
        public float AgcTargetRms;
        public float AgcMaxGainDb;
        public float AgcAttack;
        public float AgcRelease;

        public bool UseNoiseGate;
        public bool AutoNoiseGate;
        public float NoiseGateThreshold;
        public float NoiseGateAttack;
        public float NoiseGateRelease;

        public BasisMicrophoneMode TalkMode;
    }

    // ONE EVENT
    public static event Action<MicSettings> OnMicrophoneSettingsChanged;

    // Current (active-mode) snapshot
    public static MicSettings Current { get; private set; }

    public static string CurrentMode { get; private set; }

    // Consistent prefs key namespace
    private static string P(string mode, string key) => $"{mode}_Mic_{key}";

    private const string K_MIC = "Microphone";
    private const string K_VOL = "Volume01";
    private const string K_DENOISER = "Denoiser";
    private const string K_LIMIT_TH = "LimitThreshold";
    private const string K_LIMIT_KNEE = "LimitKnee";
    private const string K_DN_MK = "DenoiseMakeupDb";
    private const string K_DN_WET = "DenoiseWet";
    private const string K_AGC_ON = "UseAGC";
    private const string K_AGC_TR = "AgcTargetRmsV3";
    private const string K_AGC_MG = "AgcMaxGainDbV2";
    private const string K_AGC_AT = "AgcAttackV2";
    private const string K_AGC_RL = "AgcReleaseV3";
    private const string K_NG_ON = "UseNoiseGateV2";
    private const string K_NG_AUTO = "AutoNoiseGateV2";
    private const string K_NG_TH = "NoiseGateThresholdV2";
    private const string K_NG_AT = "NoiseGateAttackV2";
    private const string K_NG_RL = "NoiseGateRelease";
    private const string K_TALK = "TalkMode";

    /// <summary>
    /// Reads a binding's platform-resolved default. Every value mirrored here and in
    /// <see cref="BasisSettingsDefaults"/> MUST come through this: binding loads use
    /// SetValueWithoutNotify and never reach this class, so a hardcoded copy that drifts
    /// leaves the toggle reading one way while the driver does the other.
    /// </summary>
    private static T BindingDefault<T>(BasisSettingsBinding<T> binding, T fallback)
    {
        if (binding == null || binding.DefaultValue == null)
        {
            return fallback;
        }

        return binding.DefaultValue.GetDefault();
    }

    private static MicSettings Defaults()
    {
        string defaultMic = (MicrophoneDevices != null && MicrophoneDevices.Length > 0) ? MicrophoneDevices[0] : "";

        BasisMicrophoneMode talkMode = BasisMicrophoneMode.OnActivation;
        string modeDefault = BindingDefault(BasisSettingsDefaults.MicrophoneMode, "onactivation");
        if (!string.IsNullOrEmpty(modeDefault))
        {
            Enum.TryParse(modeDefault.Replace(" ", ""), true, out talkMode);
        }

        return new MicSettings
        {
            Microphone = defaultMic,
            Volume01 = BindingDefault(BasisSettingsDefaults.MicrophoneVolume, 1f),
            UseDenoiser = BindingDefault(BasisSettingsDefaults.MicrophoneDenoiser, false),
            LimitThreshold = BindingDefault(BasisSettingsDefaults.LimitThreshold, 0.95f),
            LimitKnee = BindingDefault(BasisSettingsDefaults.LimitKnee, 0.05f),
            DenoiseMakeupDb = BindingDefault(BasisSettingsDefaults.DenoiseMakeupDb, 3f),
            DenoiseWet = BindingDefault(BasisSettingsDefaults.DenoiseWet, 1f),
            UseAGC = BindingDefault(BasisSettingsDefaults.UseAutomaticGain, true),
            AgcTargetRms = BasisMicrophoneAgc.DefaultTargetRms,
            AgcMaxGainDb = BindingDefault(BasisSettingsDefaults.AgcMaxGainDb, 24f),
            AgcAttack = BindingDefault(BasisSettingsDefaults.AgcAttack, 0.75f),
            AgcRelease = BindingDefault(BasisSettingsDefaults.AgcRelease, 0.85f),
            UseNoiseGate = BindingDefault(BasisSettingsDefaults.UseNoiseGate, true),
            AutoNoiseGate = BindingDefault(BasisSettingsDefaults.AutoNoiseGate, false),
            NoiseGateThreshold = BindingDefault(BasisSettingsDefaults.NoiseGateThreshold, 0.02f),
            NoiseGateAttack = BindingDefault(BasisSettingsDefaults.NoiseGateAttack, 0.10f),
            NoiseGateRelease = BindingDefault(BasisSettingsDefaults.NoiseGateRelease, 0.05f),
            TalkMode = talkMode
        };
    }

    private static void ClampAndValidate(ref MicSettings s)
    {
        s.Volume01 = Mathf.Clamp01(s.Volume01);
        s.LimitThreshold = Mathf.Clamp01(s.LimitThreshold);
        s.LimitKnee = Mathf.Clamp01(s.LimitKnee);
        s.DenoiseWet = Mathf.Clamp01(s.DenoiseWet);
        s.AgcTargetRms = BasisMicrophoneAgc.DefaultTargetRms;
        s.AgcAttack = Mathf.Clamp01(s.AgcAttack);
        s.AgcRelease = Mathf.Clamp01(s.AgcRelease);
        s.NoiseGateThreshold = Mathf.Clamp(s.NoiseGateThreshold, 0f, NoiseGateThresholdMax);
        s.NoiseGateAttack = Mathf.Clamp01(s.NoiseGateAttack);
        s.NoiseGateRelease = Mathf.Clamp01(s.NoiseGateRelease);

        if (string.IsNullOrEmpty(s.Microphone) && MicrophoneDevices != null && MicrophoneDevices.Length > 0)
        {
            s.Microphone = MicrophoneDevices[0];
        }
    }

    private static void Emit()
    {
        OnMicrophoneSettingsChanged?.Invoke(Current);
    }

    // Load active mode (sets Current and emits once)
    public static void LoadInMicrophoneData(string mode)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        MicrophoneDevices = BasisLocalMicrophoneDriver.WebMicrophoneDevices;
#else
        MicrophoneDevices = Microphone.devices;
#endif

        if (string.IsNullOrEmpty(mode))
        {
            BasisDebug.LogError("Missing Device Mode!");
            return;
        }

        CurrentMode = mode;

        var s = Defaults();

        s.Microphone = PlayerPrefs.GetString(P(mode, K_MIC), s.Microphone);
        s.Volume01 = PlayerPrefs.GetFloat(P(mode, K_VOL), s.Volume01);

        s.UseDenoiser = PlayerPrefs.GetInt(P(mode, K_DENOISER), s.UseDenoiser ? 1 : 0) == 1;

        s.LimitThreshold = PlayerPrefs.GetFloat(P(mode, K_LIMIT_TH), s.LimitThreshold);
        s.LimitKnee = PlayerPrefs.GetFloat(P(mode, K_LIMIT_KNEE), s.LimitKnee);

        s.DenoiseMakeupDb = PlayerPrefs.GetFloat(P(mode, K_DN_MK), s.DenoiseMakeupDb);
        s.DenoiseWet = PlayerPrefs.GetFloat(P(mode, K_DN_WET), s.DenoiseWet);

        s.UseAGC = PlayerPrefs.GetInt(P(mode, K_AGC_ON), s.UseAGC ? 1 : 0) == 1;
        // s.AgcTargetRms = PlayerPrefs.GetFloat(P(mode, K_AGC_TR), s.AgcTargetRms);
        s.AgcMaxGainDb = PlayerPrefs.GetFloat(P(mode, K_AGC_MG), s.AgcMaxGainDb);
        s.AgcAttack = PlayerPrefs.GetFloat(P(mode, K_AGC_AT), s.AgcAttack);
        s.AgcRelease = PlayerPrefs.GetFloat(P(mode, K_AGC_RL), s.AgcRelease);

        s.UseNoiseGate = PlayerPrefs.GetInt(P(mode, K_NG_ON), s.UseNoiseGate ? 1 : 0) == 1;
        s.AutoNoiseGate = PlayerPrefs.GetInt(P(mode, K_NG_AUTO), s.AutoNoiseGate ? 1 : 0) == 1;
        s.NoiseGateThreshold = PlayerPrefs.GetFloat(P(mode, K_NG_TH), s.NoiseGateThreshold);
        s.NoiseGateAttack = PlayerPrefs.GetFloat(P(mode, K_NG_AT), s.NoiseGateAttack);
        s.NoiseGateRelease = PlayerPrefs.GetFloat(P(mode, K_NG_RL), s.NoiseGateRelease);

        s.TalkMode = (BasisMicrophoneMode)PlayerPrefs.GetInt(P(mode, K_TALK), (int)s.TalkMode);

        ClampAndValidate(ref s);
        Current = s;

        Emit();
    }

    // Save helper: writes Current to prefs and emits once
    private static void SaveCurrent()
    {
        string mode = CurrentMode;
        if (string.IsNullOrEmpty(mode))
        {
            BasisDebug.LogError("Missing Device Mode!");
            return;
        }

        var s = Current;
        ClampAndValidate(ref s);
        Current = s;

        PlayerPrefs.SetString(P(mode, K_MIC), s.Microphone);
        PlayerPrefs.SetFloat(P(mode, K_VOL), s.Volume01);

        PlayerPrefs.SetInt(P(mode, K_DENOISER), s.UseDenoiser ? 1 : 0);

        PlayerPrefs.SetFloat(P(mode, K_LIMIT_TH), s.LimitThreshold);
        PlayerPrefs.SetFloat(P(mode, K_LIMIT_KNEE), s.LimitKnee);

        PlayerPrefs.SetFloat(P(mode, K_DN_MK), s.DenoiseMakeupDb);
        PlayerPrefs.SetFloat(P(mode, K_DN_WET), s.DenoiseWet);

        PlayerPrefs.SetInt(P(mode, K_AGC_ON), s.UseAGC ? 1 : 0);
        // PlayerPrefs.SetFloat(P(mode, K_AGC_TR), s.AgcTargetRms);
        PlayerPrefs.SetFloat(P(mode, K_AGC_MG), s.AgcMaxGainDb);
        PlayerPrefs.SetFloat(P(mode, K_AGC_AT), s.AgcAttack);
        PlayerPrefs.SetFloat(P(mode, K_AGC_RL), s.AgcRelease);

        PlayerPrefs.SetInt(P(mode, K_NG_ON), s.UseNoiseGate ? 1 : 0);
        PlayerPrefs.SetInt(P(mode, K_NG_AUTO), s.AutoNoiseGate ? 1 : 0);
        PlayerPrefs.SetFloat(P(mode, K_NG_TH), s.NoiseGateThreshold);
        PlayerPrefs.SetFloat(P(mode, K_NG_AT), s.NoiseGateAttack);
        PlayerPrefs.SetFloat(P(mode, K_NG_RL), s.NoiseGateRelease);

        PlayerPrefs.SetInt(P(mode, K_TALK), (int)s.TalkMode);

        PlayerPrefs.Save();

        Emit();
    }

    // Public “setters” mutate Current then SaveCurrent()

    public static void SetMicrophone(string mic)
    {
        var s = Current;
        s.Microphone = mic;
        Current = s;
        SaveCurrent();
    }

    public static void SetVolume(float volume01)
    {
        var s = Current;
        s.Volume01 = volume01;
        Current = s;
        SaveCurrent();
    }

    public static void SetDenoiser(bool enabled)
    {
        var s = Current;
        s.UseDenoiser = enabled;
        Current = s;
        SaveCurrent();
    }

    public static void SetLimiter(float threshold, float knee)
    {
        var s = Current;
        s.LimitThreshold = threshold;
        s.LimitKnee = knee;
        Current = s;
        SaveCurrent();
    }

    public static void SetDenoiseParams(float makeupDb, float wet)
    {
        var s = Current;
        s.DenoiseMakeupDb = makeupDb;
        s.DenoiseWet = wet;
        Current = s;
        SaveCurrent();
    }

    public static void SetAgcEnabled(bool enabled)
    {
        var s = Current;
        s.UseAGC = enabled;
        Current = s;
        SaveCurrent();
    }

    public static void SetAgcParams(float targetRms, float maxGainDb, float attack, float release)
    {
        var s = Current;
        s.AgcTargetRms = BasisMicrophoneAgc.DefaultTargetRms;
        s.AgcMaxGainDb = maxGainDb;
        s.AgcAttack = attack;
        s.AgcRelease = release;
        Current = s;
        SaveCurrent();
    }

    public static void SetNoiseGateEnabled(bool enabled)
    {
        var s = Current;
        s.UseNoiseGate = enabled;
        Current = s;
        SaveCurrent();
    }

    public static void SetAutoNoiseGate(bool enabled)
    {
        var s = Current;
        s.AutoNoiseGate = enabled;
        Current = s;
        SaveCurrent();
    }

    public static void SetNoiseGateParams(float threshold, float attack, float release)
    {
        var s = Current;
        s.NoiseGateThreshold = threshold;
        s.NoiseGateAttack = attack;
        s.NoiseGateRelease = release;
        Current = s;
        SaveCurrent();
    }

    public static void SetTalkMode(BasisMicrophoneMode mode)
    {
        var s = Current;
        s.TalkMode = mode;
        Current = s;
        SaveCurrent();
    }

    // ---- Hook to your settings system (BindingKey mapping stays the same) ----
    private static string B_LIMIT_THRESHOLD => BasisSettingsDefaults.LimitThreshold.BindingKey;
    private static string B_LIMIT_KNEE => BasisSettingsDefaults.LimitKnee.BindingKey;
    private static string B_DENOISE_MAKEUP => BasisSettingsDefaults.DenoiseMakeupDb.BindingKey;
    private static string B_DENOISE_WET => BasisSettingsDefaults.DenoiseWet.BindingKey;

    private static string B_AGC => BasisSettingsDefaults.UseAutomaticGain.BindingKey;
    // private static string B_AGC_TARGET => BasisSettingsDefaults.AgcTargetRms.BindingKey;
    private static string B_AGC_MAXGAIN => BasisSettingsDefaults.AgcMaxGainDb.BindingKey;
    private static string B_AGC_ATTACK => BasisSettingsDefaults.AgcAttack.BindingKey;
    private static string B_AGC_RELEASE => BasisSettingsDefaults.AgcRelease.BindingKey;

    private static string B_NG => BasisSettingsDefaults.UseNoiseGate.BindingKey;
    private static string B_NG_AUTO => BasisSettingsDefaults.AutoNoiseGate.BindingKey;
    private static string B_NG_TH => BasisSettingsDefaults.NoiseGateThreshold.BindingKey;
    private static string B_NG_AT => BasisSettingsDefaults.NoiseGateAttack.BindingKey;
    private static string B_NG_RL => BasisSettingsDefaults.NoiseGateRelease.BindingKey;

    private static string B_DENOISER => BasisSettingsDefaults.MicrophoneDenoiser.BindingKey;
    private static string B_MIC_MODE => BasisSettingsDefaults.MicrophoneMode.BindingKey;

    public override void ValidSettingsChange(string matchedSettingName, string optionValue)
    {
        string mode = BasisDeviceManagement.StaticCurrentMode;
        if (string.IsNullOrEmpty(mode))
        {
            BasisDebug.LogError("Missing Device Mode!");
            return;
        }

        // Make sure CurrentMode/Current are initialized for this mode
        if (CurrentMode != mode) LoadInMicrophoneData(mode);

        var st = NumberStyles.Float | NumberStyles.AllowThousands;
        var ci = CultureInfo.InvariantCulture;

        try
        {
            switch (matchedSettingName)
            {
                case var s when s == B_DENOISER:
                    if (bool.TryParse(optionValue, out bool den)) SetDenoiser(den);
                    break;

                case var s when s == B_LIMIT_THRESHOLD:
                    if (float.TryParse(optionValue, st, ci, out float th)) SetLimiter(th, Current.LimitKnee);
                    break;

                case var s when s == B_LIMIT_KNEE:
                    if (float.TryParse(optionValue, st, ci, out float kn)) SetLimiter(Current.LimitThreshold, kn);
                    break;

                case var s when s == B_DENOISE_MAKEUP:
                    if (float.TryParse(optionValue, st, ci, out float mk)) SetDenoiseParams(mk, Current.DenoiseWet);
                    break;

                case var s when s == B_DENOISE_WET:
                    if (float.TryParse(optionValue, st, ci, out float wet)) SetDenoiseParams(Current.DenoiseMakeupDb, wet);
                    break;

                case var s when s == B_AGC:
                    if (bool.TryParse(optionValue, out bool agcOn)) SetAgcEnabled(agcOn);
                    break;

                // case var s when s == B_AGC_TARGET:
                //     if (float.TryParse(optionValue, st, ci, out float tr))
                //         SetAgcParams(tr, Current.AgcMaxGainDb, Current.AgcAttack, Current.AgcRelease);
                //     break;

                case var s when s == B_AGC_MAXGAIN:
                    if (float.TryParse(optionValue, st, ci, out float mg))
                        SetAgcParams(Current.AgcTargetRms, mg, Current.AgcAttack, Current.AgcRelease);
                    break;

                case var s when s == B_AGC_ATTACK:
                    if (float.TryParse(optionValue, st, ci, out float att))
                        SetAgcParams(Current.AgcTargetRms, Current.AgcMaxGainDb, att, Current.AgcRelease);
                    break;

                case var s when s == B_AGC_RELEASE:
                    if (float.TryParse(optionValue, st, ci, out float rel))
                        SetAgcParams(Current.AgcTargetRms, Current.AgcMaxGainDb, Current.AgcAttack, rel);
                    break;

                case var s when s == B_NG:
                    if (bool.TryParse(optionValue, out bool ngOn)) SetNoiseGateEnabled(ngOn);
                    break;

                case var s when s == B_NG_AUTO:
                    if (bool.TryParse(optionValue, out bool ngAuto)) SetAutoNoiseGate(ngAuto);
                    break;

                case var s when s == B_NG_TH:
                    if (float.TryParse(optionValue, st, ci, out float ngTh))
                        SetNoiseGateParams(ngTh, Current.NoiseGateAttack, Current.NoiseGateRelease);
                    break;

                case var s when s == B_NG_AT:
                    if (float.TryParse(optionValue, st, ci, out float ngAtt))
                        SetNoiseGateParams(Current.NoiseGateThreshold, ngAtt, Current.NoiseGateRelease);
                    break;

                case var s when s == B_NG_RL:
                    if (float.TryParse(optionValue, st, ci, out float ngRel))
                        SetNoiseGateParams(Current.NoiseGateThreshold, Current.NoiseGateAttack, ngRel);
                    break;

                case var s when s == B_MIC_MODE:
                    if (Enum.TryParse<BasisMicrophoneMode>(optionValue.Replace(" ", ""), true, out var m))
                        SetTalkMode(m);
                    break;
            }
        }
        catch (Exception ex)
        {
            BasisDebug.LogError($"ValidSettingsChange error for '{matchedSettingName}': {ex}");
        }
    }

    public override void ChangedSettings() { }
}

#endif
