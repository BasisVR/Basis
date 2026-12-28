using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// Marks a control, or everything under a panel, that a click must really be aimed at: whatever deletes, leaves, blocks or
    /// gives a permission. The pointer is never held on it, so a press there has to begin on it. The danger button styles count
    /// as marked.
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

        public static bool On(Graphic graphic)
        {
            if (graphic.GetComponentInParent<BasisExactClick>() != null)
            {
                return true;
            }
            UiStyleButton button = graphic.GetComponentInParent<UiStyleButton>();
            return button != null && (button.ColorStyle == DangerStyle || button.ColorStyle == HotbarDangerStyle);
        }
    }
}
