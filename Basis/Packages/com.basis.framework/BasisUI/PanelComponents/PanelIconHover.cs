using Basis.BTween;
using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Hover motion for a panel element's icon: it gets slightly larger and settles back when the pointer leaves.
    /// Scale only, so it reads the same on every icon style and never fights the active theme colours.
    /// </summary>
    public class PanelIconHover
    {
        private RectTransform _icon;
        private bool _hovered;

        public void Bind(PanelElementDescriptor descriptor)
        {
            if (descriptor == null || !descriptor.HasIcon)
            {
                _icon = null;
                return;
            }

            _icon = descriptor.IconImage.rectTransform;
            _hovered = false;
        }

        public void SetHovered(bool hovered)
        {
            if (!Application.isPlaying || !_icon || _hovered == hovered) return;
            _hovered = hovered;

            UiMotion.Scale(_icon, hovered ? UiLook.IconHoverScale : 1f);
        }

        /// <summary>
        /// Drops the hover and puts the icon back at rest immediately, for a button that is being
        /// hidden or torn down while the pointer is still over it.
        /// </summary>
        public void Cancel()
        {
            _hovered = false;
            if (!_icon) return;

            UiMotion.Settle(_icon);
            _icon.localScale = Vector3.one;
        }
    }
}
