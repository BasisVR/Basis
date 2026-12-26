using System.Collections.Generic;
using Basis.BasisUI;
using UnityEngine;

namespace Basis.SpeechToText
{
    public static class SettingsProviderSpeechToText
    {
        [RuntimeInitializeOnLoadMethod]
        private static void Register()
        {
            SettingsProvider.AddPackageSection(SettingsPackageSlot.ChatUI, 0, BuildSection, BasisSpeechToTextSettings.ResetDefaults);
        }

        private static void BuildSection(RectTransform container, RectTransform page)
        {
            PanelElementDescriptor status = null;
            PanelDropdown language = null;
            PanelToggle english = null;
            PanelDropdown output = null;
            PanelDropdown model = null;

            void ShowRows(bool enabled)
            {
                status.SetActive(enabled);
                language.Descriptor.SetActive(enabled);
                english.Descriptor.SetActive(enabled);
                output.Descriptor.SetActive(enabled);
                model.Descriptor.SetActive(enabled);
                PanelElementDescriptor.RebuildLayoutChain(language.transform.parent as RectTransform, page);
            }

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container, BasisLocalization.Get("settings.speechtotext.title"), () =>
            {
                PanelToggle enable = PanelToggle.CreateNewEntry(container);
                enable.Descriptor.SetTitle(BasisLocalization.Get("settings.speechtotext.enable"));
                enable.Descriptor.SetTooltip(BasisLocalization.Get("settings.speechtotext.enable.tooltip"));
                enable.AssignBinding(BasisSpeechToTextSettings.Enabled);

                status = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
                status.SetTitle(BasisLocalization.Get("settings.speechtotext.status"));
                status.IsolateAsCanvas();
                status.gameObject.AddComponent<SpeechToTextStatus>().Initialize(status);

                List<string> languages = new List<string>(SpeechToTextRules.Languages);
                language = Dropdown(container, "settings.speechtotext.language", languages, languages.ConvertAll(code => "settings.speechtotext.language." + code), BasisSpeechToTextSettings.Language);

                english = PanelToggle.CreateNewEntry(container);
                english.Descriptor.SetTitle(BasisLocalization.Get("settings.speechtotext.english"));
                english.Descriptor.SetTooltip(BasisLocalization.Get("settings.speechtotext.english.tooltip"));
                english.AssignBinding(BasisSpeechToTextSettings.ToEnglish);

                output = Dropdown(container, "settings.speechtotext.output",
                    new List<string> { SpeechToTextRules.OutputSend, SpeechToTextRules.OutputReview },
                    new List<string> { "settings.speechtotext.output.send", "settings.speechtotext.output.review" }, BasisSpeechToTextSettings.Output);
                model = Dropdown(container, "settings.speechtotext.model",
                    new List<string> { SpeechModel.SmallId, SpeechModel.BaseId },
                    new List<string> { "settings.speechtotext.model.small", "settings.speechtotext.model.base" }, BasisSpeechToTextSettings.Model);

                ShowRows(BasisSpeechToTextSettings.Enabled.RawValue);
                enable.OnValueChanged += ShowRows;
            }, false, visible =>
            {
                // Section expand re-shows every row; re-apply the enabled gate.
                if (visible && language != null)
                {
                    ShowRows(BasisSpeechToTextSettings.Enabled.RawValue);
                }
            });
        }

        private static PanelDropdown Dropdown(RectTransform container, string key, List<string> values, List<string> labels, BasisSettingsBinding<string> binding)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(container);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get(key));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip"));
            dropdown.AssignLocalizedEntries(values, labels);
            dropdown.AssignBinding(binding);
            return dropdown;
        }
    }
}
