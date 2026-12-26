using Basis.BasisUI;
using Basis.Scripts.Settings;
using Unity.Scripting.LifecycleManagement;

namespace Basis.SpeechToText
{
    [NoAutoStaticsCleanup]
    public static class BasisSpeechToTextSettings
    {
        public static BasisSettingsBinding<bool> Enabled = new(SpeechToTextRules.EnabledKey, new BasisPlatformDefault<bool>(false));
        public static BasisSettingsBinding<string> Language = new(SpeechToTextRules.LanguageKey, new BasisPlatformDefault<string>(SpeechToTextRules.DetectLanguage));
        public static BasisSettingsBinding<bool> ToEnglish = new(SpeechToTextRules.ToEnglishKey, new BasisPlatformDefault<bool>(false));
        public static BasisSettingsBinding<string> Model = new(SpeechToTextRules.ModelKey, new BasisPlatformDefault<string>
        {
            android = SpeechModel.BaseId,
            ios = SpeechModel.BaseId,
            linux = SpeechModel.SmallId,
            other = SpeechModel.SmallId,
            windows = SpeechModel.SmallId,
        });
        public static BasisSettingsBinding<string> Output = new(SpeechToTextRules.OutputKey, new BasisPlatformDefault<string>(SpeechToTextRules.OutputSend));

        static BasisSpeechToTextSettings()
        {
            BasisSettingsBindingPostLoad.Register(typeof(BasisSpeechToTextSettings));
        }

        public static void ResetDefaults()
        {
            Enabled.ResetToDefault();
            Language.ResetToDefault();
            ToEnglish.ResetToDefault();
            Model.ResetToDefault();
            Output.ResetToDefault();
        }
    }
}
