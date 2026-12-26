using System.Collections.Generic;
using System.IO;
using Basis.BasisUI;
using Basis.Network.Core;
using Basis.Scripts.Networking;
using OpenLipSync.Inference;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]

namespace Basis.SpeechToText
{
    /// <summary>
    /// Speech to text: while its setting is on, the processed microphone goes to a speech model on this device and what it wrote
    /// goes to the chat, or into the message box.
    /// </summary>
    public sealed class BasisSpeechToText : MonoBehaviour
    {
        public static BasisSpeechToText Instance { get; private set; }

        // Written on the main thread, read by the microphone's.
        private volatile SpeechToTextEngine _engine;
        private volatile bool _listening;
        private volatile string _language;
        private volatile bool _toEnglish;
        private bool _failureTold;

        public SpeechToTextEngine Engine => _engine;
        /// <summary>The microphone reaches the model: not muted, and nobody is spoken to in private.</summary>
        public bool Listening => _listening;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            GameObject host = new GameObject("BasisSpeechToText");
            DontDestroyOnLoad(host);
            host.AddComponent<BasisSpeechToText>();
        }

        private void OnEnable()
        {
            Instance = this;
            BasisLocalMicrophoneDriver.OnHasAudio += OnFrame;
            BasisLocalMicrophoneDriver.OnHasSilence += OnFrame;
        }

        private void OnDisable()
        {
            BasisLocalMicrophoneDriver.OnHasAudio -= OnFrame;
            BasisLocalMicrophoneDriver.OnHasSilence -= OnFrame;
            _listening = false;
            SpeechToTextEngine engine = _engine;
            _engine = null;
            engine?.Dispose();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnFrame()
        {
            SpeechToTextEngine engine = _engine;
            if (engine != null && _listening)
            {
                engine.Push(BasisLocalMicrophoneDriver.processBufferArray, BasisLocalMicrophoneDriver.ProcessFrameSize, _language, _toEnglish);
            }
        }

        private void Update()
        {
            _language = SpeechToTextRules.RecognizerLanguage(BasisSpeechToTextSettings.Language.RawValue);
            _toEnglish = BasisSpeechToTextSettings.ToEnglish.RawValue;

            SpeechToTextEngine engine = _engine;
            SpeechModel model = BasisSpeechToTextSettings.Enabled.RawValue ? SpeechModel.Find(BasisSpeechToTextSettings.Model.RawValue) : null;
            if (engine?.Model != model)
            {
                _listening = false;
                engine?.Stop();
                engine = null;
                if (model != null)
                {
                    OpenLipSyncBackend.EnsureNativeRuntime();
                    _failureTold = false;
                    engine = new SpeechToTextEngine(model, Path.Combine(Application.persistentDataPath, "SpeechModels"));
                }
                _engine = engine;
            }
            if (engine == null)
            {
                return;
            }

            bool may = MayListen();
            if (_listening && !may)
            {
                _listening = false;
                // Muting ends the sentence; going private drops it, so nothing said there can reach the chat.
                if (BasisLocalMicrophoneDriver.isPaused)
                {
                    engine.EndSentence(_language, _toEnglish);
                }
                else
                {
                    engine.Discard();
                }
            }
            _listening = may;

            while (engine.TryTake(out SpeechResult result))
            {
                Deliver(result.Text);
            }
            if (engine.State == SpeechToTextState.Failed && !_failureTold)
            {
                _failureTold = true;
                BasisDebug.LogError($"Speech to text could not start: {engine.Error}");
            }
        }

        private static bool MayListen()
        {
            BasisTalkMode mode = BasisTalkModeManager.CurrentMode;
            bool everyone = mode == BasisTalkMode.Normal || mode == BasisTalkMode.Announce || mode == BasisTalkMode.Shout;
            return !BasisSettingsDefaults.ChatDisabled.RawValue
                && SpeechToTextRules.MayListen(BasisLocalMicrophoneDriver.isPaused, BasisTalkModeManager.LocalOnlyHeld, everyone, BasisSpeechToTextSettings.Output.RawValue);
        }

        private static void Deliver(string text)
        {
            if (BasisSettingsDefaults.ChatDisabled.RawValue)
            {
                return;
            }
            if (BasisSpeechToTextSettings.Output.RawValue == SpeechToTextRules.OutputReview)
            {
                SettingsProvider.AppendDictatedChat(text);
                return;
            }
            List<string> messages = SpeechChatText.Split(text, BasisChatSanitizer.MaxMessageCharacters, BasisChatSanitizer.MaxMessageBytes);
            foreach (string message in messages)
            {
                BasisNetworkHandleChat.SendChatMessage(message, playNotificationSound: false);
            }
        }
    }
}
