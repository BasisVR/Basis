using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// Marks a control, or everything under a panel, that a click must really be aimed at: whatever deletes, leaves, blocks or
    /// gives a permission. The pointer is never held on it, so a press there has to begin on it, and a press that is let go beside
    /// it does nothing. The danger button styles count as marked.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BasisExactClick : MonoBehaviour
    {
        private const string DangerStyle = "Button Danger";
        private const string HotbarDangerStyle = "Hotbar Button Danger";

        public static void Mark(Component target)
        {
            if (target != null && !target.TryGetComponent(out BasisExactClick _))
            {
                target.gameObject.AddComponent<BasisExactClick>();
            }
        }

        public static bool On(Component target)
        {
            if (target.GetComponentInParent<BasisExactClick>() != null)
            {
                return true;
            }
            UiStyleButton button = target.GetComponentInParent<UiStyleButton>();
            return button != null && (button.ColorStyle == DangerStyle || button.ColorStyle == HotbarDangerStyle);
        }

        /// <summary>
        /// Whether letting go of a press must not click <paramref name="control"/>: it has to be aimed at, or had to when it was
        /// pressed, and the pointer is no longer on it. Every other control takes the click wherever the pointer is let go.
        /// </summary>
        /// <param name="over">What the pointer is on now, null when it is on nothing or was lost.</param>
        public static bool SlidOff(BasisPointerEventData press, GameObject control, GameObject over)
        {
            GameObject pressed = press.rawPointerPress;
            if (!press.PressExact && !On(pressed != null ? pressed.transform : control.transform))
            {
                return false;
            }
            return over == null || (over != pressed && ExecuteEvents.GetEventHandler<IPointerClickHandler>(over) != control);
        }
    }
}
