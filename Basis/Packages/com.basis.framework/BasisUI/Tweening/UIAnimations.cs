using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BTween
{
    /// <summary>
    /// Reusable UI animation patterns built on the BTween system.
    /// </summary>
    public static class UIAnimations
    {
        /// <summary>
        /// Fade a CanvasGroup alpha from 0 to 1. Adds a CanvasGroup if one doesn't exist.
        /// </summary>
        public static TweenCanvasGroupAlpha FadeIn(Component target, float duration = 0.2f, float delay = 0f, Easing ease = Easing.OutCubic)
        {
            if (!Application.isPlaying || target == null) return null;

            CanvasGroup cg = GetOrAddCanvasGroup(target.gameObject);
            cg.alpha = 0f;
            return cg.TweenAlpha(duration, 0f, 1f).SetEase(ease).SetDelay(delay);
        }

        /// <summary>
        /// Entrance for dialogs and other elements that have to be noticed.
        /// </summary>
        public static void PopIn(Component target, float delay = 0f)
        {
            if (!Application.isPlaying || target == null) return;

            UiMotion.Open(target.transform, delay: delay);
        }

        /// <summary>
        /// Panel entrance.
        /// </summary>
        public static void PanelIn(Component target, float delay = 0f)
        {
            if (!Application.isPlaying || target == null) return;

            UiMotion.Open(target.transform, delay: delay);
        }

        /// <summary>
        /// Page entrance. A page is built in the press that opens it, so that frame is a long one: movement would start with a jump.
        /// </summary>
        public static void PageIn(Component target)
        {
            if (!Application.isPlaying || target == null) return;

            UiMotion.Reveal(GetOrAddCanvasGroup(target.gameObject));
        }

        /// <summary>
        /// Quick scale punch: shrink then spring back. Great for button press feedback.
        /// </summary>
        public static void PunchScale(Transform target, float punchScale = 0.92f)
        {
            if (!Application.isPlaying || target == null) return;

            UiMotion.Kick(target, 1f - punchScale);
        }

        /// <summary>
        /// Staggered entrance for a group of UI elements.
        /// </summary>
        public static void StaggerEntrance(RectTransform[] targets, float slideOffset = -15f)
        {
            if (!Application.isPlaying || targets == null) return;

            for (int i = 0; i < targets.Length; i++)
            {
                RectTransform target = targets[i];
                if (target == null) continue;

                UiMotion.SlideIn(target, new Vector2(0f, slideOffset), delay: i * UiLook.Stagger);
            }
        }

        /// <summary>
        /// Hover lift: scale up for a 3D pop-out feel in VR.
        /// Uses scale instead of position so it works inside layout groups.
        /// </summary>
        public static void HoverLift(Transform target, float scaleAmount = 1.0125f)
        {
            if (!Application.isPlaying || target == null) return;

            UiMotion.Scale(target, scaleAmount);
        }

        /// <summary>
        /// Reset hover: return to original scale.
        /// </summary>
        public static void HoverReset(Transform target)
        {
            if (!Application.isPlaying || target == null) return;

            UiMotion.Scale(target, 1f);
        }

        private static CanvasGroup GetOrAddCanvasGroup(GameObject go)
        {
            if (!go.TryGetComponent<CanvasGroup>(out CanvasGroup cg))
            {
                cg = go.AddComponent<CanvasGroup>();
            }
            return cg;
        }
    }
}
