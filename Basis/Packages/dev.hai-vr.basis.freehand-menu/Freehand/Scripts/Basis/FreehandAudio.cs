using UnityEngine.Audio;

namespace HVR.Freehand.Internal
{
    // Direct use of Basis' audio mixer: the click of the menu plays through its "menu" group, so the player's Menu volume (Settings > Audio) applies to it.
    internal static class FreehandAudio
    {
        private const string MenuGroupName = "menu";   // the group whose volume SMModuleAudio sets from Menu volume (mixer parameter "menu")

        // The mixer group of Basis' menu sounds; null while Basis' audio settings are not there yet.
        internal static AudioMixerGroup MenuGroup()
        {
            SMModuleAudio audio = SMModuleAudio.Instance;
            if (audio == null || audio.Mixer == null) return null;
            AudioMixerGroup[] groups = audio.Mixer.FindMatchingGroups(MenuGroupName);
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] != null && groups[i].name == MenuGroupName) return groups[i];
            }
            return groups.Length > 0 ? groups[0] : null;
        }
    }
}
