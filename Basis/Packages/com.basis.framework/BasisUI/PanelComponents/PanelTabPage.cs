using Basis.BTween;
using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BasisUI
{
    public class PanelTabPage : PanelComponent
    {
        private const float FadeDuration = 0.15f;

        public static class TabPageStyles
        {
            public static string Default =>
                "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Page.prefab";
        }

        private CanvasGroup _canvasGroup;
        private TweenCanvasGroupAlpha _fadeTween;
        private bool _hasBeenShown;

        public static PanelTabPage CreateNew(Component parent) =>
            CreateNew<PanelTabPage>(TabPageStyles.Default, parent);

        public static PanelTabPage CreateNew(string style, Component parent) =>
            CreateNew<PanelTabPage>(style, parent);

        /// <summary>
        /// Create a TabPage with a vertical layout predefined for the content parent.
        /// </summary>
        public static PanelTabPage CreateVertical(Component component)
        {
            PanelTabPage page = CreateNew(component);
            PanelElementDescriptor descriptor = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewVertical, page.Descriptor.ContentParent);
            page.Descriptor.ContentParent = descriptor.ContentParent;
            return page;
        }

        public static PanelTabPage CreateVerticalAlternate(Component component)
        {
            PanelTabPage page = CreateNew(component);
            PanelElementDescriptor descriptor = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewVerticalLibrary, page.Descriptor.ContentParent);
            page.Descriptor.ContentParent = descriptor.ContentParent;
            return page;
        }

        /// <summary>
        /// Create a TabPage with a Horizontal layout predefined for the content parent.
        /// </summary>
        public static PanelTabPage CreateHorizontal(Component component)
        {
            PanelTabPage page = CreateNew(component);
            PanelElementDescriptor descriptor = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewHorizontal, page.Descriptor.ContentParent);
            page.Descriptor.ContentParent = descriptor.ContentParent;
            return page;
        }
        /// <summary>
        /// Create a TabPage with a Grid layout predefined for the content parent.
        /// </summary>
        public static PanelTabPage CreateGrid(Component component)
        {
            PanelTabPage page = CreateNew(component);
            PanelElementDescriptor descriptor = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewGrid, page.Descriptor.ContentParent);
            page.Descriptor.ContentParent = descriptor.ContentParent;
            return page;
        }

        private CanvasGroup GetCanvasGroup()
        {
            if (!_canvasGroup)
            {
                if (!TryGetComponent(out _canvasGroup))
                {
                    _canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }
            return _canvasGroup;
        }

        /// <summary>
        /// Hides the page at once, with no fade. For a page built without being selected — search
        /// realizes every tab so it can look inside them — where fading out a page the user never
        /// asked for would flash it over the one they are on.
        /// </summary>
        public void HideImmediate()
        {
            CanvasGroup cg = GetCanvasGroup();
            if (_fadeTween != null && _fadeTween.Active && _fadeTween.Target == cg) _fadeTween.Reset();

            cg.alpha = 0f;
            cg.interactable = false;
            cg.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Keeps the page switched on but out of sight and out of reach. For a page rows are still made on: each time it is
        /// switched on again, everything on it would start up anew.
        /// </summary>
        internal void StandBy()
        {
            CanvasGroup cg = GetCanvasGroup();
            if (_fadeTween != null && _fadeTween.Active && _fadeTween.Target == cg) _fadeTween.Reset();

            cg.alpha = 0f;
            cg.interactable = false;
            cg.blocksRaycasts = false;
            gameObject.SetActive(true);
        }

        private void ShowInNewLook(bool value, CanvasGroup group, Vector2 side)
        {
            bool wasShown = gameObject.activeSelf && group.interactable;
            group.interactable = group.blocksRaycasts = value;
            if (!value)
            {
                if (gameObject.activeInHierarchy && group.alpha > 0f)
                {
                    _fadeTween = group.TweenAlpha(UiLook.PageFadeOut, group.alpha, 0f).SetEase(Easing.OutCubic).AddCallback(() =>
                    {
                        if (this != null) gameObject.SetActive(false);
                    });
                    return;
                }
                group.alpha = 0f;
                gameObject.SetActive(false);
                return;
            }
            // A page built for this very press stands there in full already, it has to come in like the others.
            bool isNew = !_hasBeenShown && side != Vector2.zero;
            _hasBeenShown = true;
            wasShown &= !isNew;
            float from = gameObject.activeSelf && !isNew ? group.alpha : 0f;
            gameObject.SetActive(true);
            if (!wasShown || from == 0f)
            {
                from = wasShown ? 0f : from;
                UiMotion.SlideIn(rectTransform, side * UiLook.PageSlide, damping: UiLook.CalmDamping);
            }
            group.alpha = from;
            _fadeTween = group.TweenAlpha(UiLook.FadeIn, from, 1f).SetEase(Easing.OutCubic);
        }

        /// <summary>Shows or hides the page. <paramref name="side"/> is where a shown one comes in from, none for in place.</summary>
        public void ShowPage(bool value, Vector2 side = default)
        {
            if (!Application.isPlaying)
            {
                gameObject.SetActive(value);
                return;
            }

            CanvasGroup cg = GetCanvasGroup();

            // Cancel any active tween without completing it
            if (_fadeTween != null && _fadeTween.Active && _fadeTween.Target == cg) _fadeTween.Reset();

            if (UiLook.IsNew)
            {
                ShowInNewLook(value, cg, side);
                return;
            }

            if (value)
            {
                gameObject.SetActive(true);
                cg.alpha = 0f;
                cg.interactable = true;
                cg.blocksRaycasts = true;
                _fadeTween = cg.TweenAlpha(FadeDuration, 0f, 1f).SetEase(Easing.OutCubic);
            }
            else
            {
                cg.interactable = false;
                cg.blocksRaycasts = false;
                _fadeTween = cg.TweenAlpha(FadeDuration, cg.alpha, 0f)
                    .SetEase(Easing.OutCubic)
                    .AddCallback(() =>
                    {
                        if (this != null) gameObject.SetActive(false);
                    });
            }
        }
    }
}
