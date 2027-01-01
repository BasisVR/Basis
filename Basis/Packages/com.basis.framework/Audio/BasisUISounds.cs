using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using UnityEngine;
using UnityEngine.Audio;

namespace Basis.Scripts.Audio
{
    [AutoStaticsCleanup]
    public static partial class BasisUISounds
    {
        private static BasisSoundPack _pack;
        private static bool _resolved;
        private static AudioSource _pressSource;

        public static BasisSoundPack Pack
        {
            get
            {
                if (!_resolved)
                {
                    _pack = Resources.Load<BasisSoundPack>("BasisSoundPack");
                    _resolved = true;
                }
                return _pack;
            }
        }

        public static void Reload()
        {
            _resolved = false;
            _pack = null;
        }

        public static bool IsEnabled(BasisUISoundEvent soundEvent)
        {
            switch (soundEvent)
            {
                case BasisUISoundEvent.Hover: return BasisSettingsDefaults.SoundHover.RawValue;
                case BasisUISoundEvent.Press: return BasisSettingsDefaults.SoundPress.RawValue;
                case BasisUISoundEvent.Grab: return BasisSettingsDefaults.SoundGrab.RawValue;
                case BasisUISoundEvent.Chat: return BasisSettingsDefaults.SoundChat.RawValue;
                case BasisUISoundEvent.MicMute:
                case BasisUISoundEvent.MicUnmute:
                    if (BasisSettingsDefaults.SoundMicrophone.RawValue == false)
                    {
                        return false;
                    }
#if !BASIS_DISABLE_MICROPHONE
                    if (SMDMicrophone.Current.TalkMode == SMDMicrophone.BasisMicrophoneMode.PushToTalk)
                    {
                        return BasisSettingsDefaults.SoundMicrophonePushToTalk.RawValue;
                    }
#endif
                    return true;
                case BasisUISoundEvent.CameraShutter:
                case BasisUISoundEvent.CameraCountdownTick: return BasisSettingsDefaults.SoundCamera.RawValue;
                default: return true;
            }
        }

        public static AudioClip Resolve(BasisUISoundEvent soundEvent, AudioClip fallback)
        {
            BasisSoundPack pack = Pack;
            if (pack != null)
            {
                AudioClip clip = pack.Get(soundEvent);
                if (clip != null)
                {
                    return clip;
                }
            }
            return fallback;
        }

        /// <summary>The click of a control, from where that control is. Set up like the click of the Freehand menu.</summary>
        public static void PlayPress(Vector3 position)
        {
            if (!IsEnabled(BasisUISoundEvent.Press))
            {
                return;
            }
            AudioClip clip = Resolve(BasisUISoundEvent.Press, BasisDeviceManagement.Instance != null ? BasisDeviceManagement.Instance.pressUI : null);
            if (clip == null)
            {
                return;
            }
            if (_pressSource == null)
            {
                _pressSource = MakePressSource();
            }
            if (_pressSource.outputAudioMixerGroup == null)
            {
                _pressSource.outputAudioMixerGroup = MenuGroup();
            }
            // The group sets how loud the menus are. Without it that has to be done here.
            _pressSource.volume = _pressSource.outputAudioMixerGroup != null ? PressVolume : PressVolume * SMModuleAudio.ActiveMenusVolume;
            _pressSource.transform.position = position;
            _pressSource.PlayOneShot(clip);
        }
        private const float PressVolume = 0.7f;
        private static AudioSource MakePressSource()
        {
            GameObject holder = new GameObject("Basis UI Press Sound");
            Object.DontDestroyOnLoad(holder);
            AudioSource source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1f;
            source.maxDistance = 25f;
            return source;
        }
        internal static AudioMixerGroup MenuGroup()
        {
            SMModuleAudio audio = SMModuleAudio.Instance;
            if (audio == null || audio.Mixer == null)
            {
                return null;
            }
            foreach (AudioMixerGroup group in audio.Mixer.FindMatchingGroups("menu"))
            {
                if (group.name == "menu")
                {
                    return group;
                }
            }
            return null;
        }

        public static void PlayAt(BasisUISoundEvent soundEvent, AudioClip fallback, Vector3 position, float volume)
        {
            if (!IsEnabled(soundEvent))
            {
                return;
            }
            AudioClip clip = Resolve(soundEvent, fallback);
            if (clip != null)
            {
                AudioSource.PlayClipAtPoint(clip, position, volume);
            }
        }
    }
}
