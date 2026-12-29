using Basis.BasisUI.Styling;
using Basis.BTween;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>Lets the mark of the button in use come in from the side of the one that had it before, in a tab column or on the bar.</summary>
    [AutoStaticsCleanup]
    internal static partial class PanelMarker
    {
        private static PanelButton _left;
        private static int _leftFrame;

        /// <summary>Remembers where the mark was. The page that takes over is opened in the same press.</summary>
        internal static void Hide(PanelButton button)
        {
            _left = button;
            _leftFrame = Time.frameCount;
        }
        internal static void Show(PanelButton button)
        {
            PanelButton from = _left;
            _left = null;
            if (from != null && from != button && Time.frameCount - _leftFrame <= 1 && from.transform.parent == button.transform.parent)
            {
                Slide(from, button);
            }
        }
        internal static void Slide(PanelButton from, PanelButton to)
        {
            RectTransform mark = to.ButtonStyling != null ? to.ButtonStyling.IndicatorRect : null;
            if (!UiLook.IsNew || mark == null || !to.isActiveAndEnabled)
            {
                return;
            }
            // The mark is as large as the button. All the way over it would cover the names in between.
            Vector2 offset = from.transform.localPosition - to.transform.localPosition;
            UiMotion.SlideIn(mark, Vector2.ClampMagnitude(offset, UiLook.MarkerSlide), UiLook.DrawerStiffness, UiLook.CalmDamping);
        }
    }
}
