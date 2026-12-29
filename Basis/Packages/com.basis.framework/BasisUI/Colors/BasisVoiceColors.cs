using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>What the voice modes look like on the microphone icon, the menu's buttons and the name plates.</summary>
    public static class BasisVoiceColors
    {
        public static readonly Color Muted = new Color(1f, 0.3f, 0.3f, 1f);
        public static readonly Color Speaking = new Color(0.3529412f, 0.72156864f, 0.90588236f, 1f);
        public static readonly Color Private = new Color(0.6078432f, 0.1882353f, 1f, 1f);
        public static readonly Color Direct = new Color(0.12156863f, 0.7490196f, 0.3529412f, 1f);
        public static readonly Color ThisPerson = new Color(1f, 0.3098039f, 0.627451f, 1f);
        public static readonly Color Announce = new Color(1f, 0.5490196f, 0f, 1f);
        public static readonly Color Shout = new Color(1f, 0.8117647f, 0.1607843f, 1f);
        public static readonly Color NoOne = new Color(0.3921569f, 0.5882353f, 0.7843137f, 1f);

        /// <summary>How much of a mode's colour is left while nothing is being said, and how much white joins it on a name plate while something is.</summary>
        private const float Quiet = 0.6f, Bright = 0.5f;

        public static Color Resting(UiColorSlot slot, Color standard) => UiColors.IsChosen(slot) ? Scaled(UiColors.Or(slot, standard), Quiet, standard.a) : standard;

        public static Color Talking(UiColorSlot slot, Color standard)
        {
            if (!UiColors.IsChosen(slot))
            {
                return standard;
            }
            Color color = Color.Lerp(UiColors.Or(slot, standard), Color.white, Bright);
            color.a = standard.a;
            return color;
        }

        private static Color Scaled(Color color, float amount, float alpha) => new Color(color.r * amount, color.g * amount, color.b * amount, alpha);
    }
}
