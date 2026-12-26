using Basis.BasisUI;
using UnityEngine;

namespace Basis.SpeechToText
{
    /// <summary>The settings section's status line: the download, and what the recognizer is doing.</summary>
    public sealed class SpeechToTextStatus : MonoBehaviour
    {
        private const float RefreshSeconds = 0.25f;

        private PanelElementDescriptor _status;
        private string _shown;
        private float _next;

        public void Initialize(PanelElementDescriptor status)
        {
            _status = status;
            Refresh();
        }

        private void Update()
        {
            if (Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + RefreshSeconds;
                Refresh();
            }
        }

        private void Refresh()
        {
            string text = Describe();
            if (text != _shown)
            {
                _shown = text;
                _status.SetDescription(text);
            }
        }

        private static string Describe()
        {
            BasisSpeechToText speech = BasisSpeechToText.Instance;
            SpeechToTextEngine engine = speech != null ? speech.Engine : null;
            if (engine == null)
            {
                return string.Empty;
            }
            switch (engine.State)
            {
                case SpeechToTextState.Downloading:
                    return BasisLocalization.Get("settings.speechtotext.status.downloading", (int)(engine.Progress * 100f));
                case SpeechToTextState.Loading:
                    return BasisLocalization.Get("settings.speechtotext.status.loading");
                case SpeechToTextState.Ready:
                    return BasisLocalization.Get(engine.Busy ? "settings.speechtotext.status.writing" : speech.Listening ? "settings.speechtotext.status.listening" : "settings.speechtotext.status.paused");
                default:
                    return BasisLocalization.Get("settings.speechtotext.status.failed");
            }
        }
    }
}
