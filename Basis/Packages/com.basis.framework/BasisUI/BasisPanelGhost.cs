using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.BTween;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// What is seen of a panel for the moment after it closes. The panel itself is released at once, with its scripts, its
    /// collider and its raycaster. This is only its plain outline, which takes no input and is gone after
    /// <see cref="UiLook.FadeOut"/>.
    /// </summary>
    [AutoStaticsCleanup]
    internal static partial class BasisPanelGhost
    {
        private sealed class Ghost
        {
            public GameObject Object;
            public CanvasGroup Group;
            public Vector3 Scale;
            public double Start;
        }

        private static readonly List<Ghost> Ghosts = new List<Ghost>();
        [NoAutoStaticsCleanup] private static readonly List<BasisMenuPanel> Open = new List<BasisMenuPanel>();
        private static bool _menuCloses;

        /// <summary>Set while the menu is only being built again, where nothing is seen to close.</summary>
        internal static bool Rebuilding;
        internal static bool Any => Ghosts.Count > 0;

        /// <summary>For a panel that closes while the menu stays.</summary>
        internal static void Leave(BasisMenuPanel panel)
        {
            if (!_menuCloses && !Rebuilding)
            {
                Create(panel, panel.transform.parent);
            }
        }
        /// <summary>For the whole menu. Its panels are left behind here, since what they hang on goes with it.</summary>
        internal static void MenuCloses(BasisMenuInstance menu)
        {
            _menuCloses = true;
            if (Rebuilding || menu == null || !menu.isActiveAndEnabled)
            {
                return;
            }
            Transform follow = Follow(menu);
            menu.GetComponentsInChildren(Open);
            for (int Index = 0; Index < Open.Count; Index++)
            {
                if (!Open[Index].IsReleased)
                {
                    Create(Open[Index], follow);
                }
            }
            Open.Clear();
        }
        internal static void MenuClosed() => _menuCloses = false;

        /// <summary>What the menu was moving with, so that it does not stay behind a player who is walking.</summary>
        private static Transform Follow(BasisMenuInstance menu)
        {
            if (!menu.TryGetComponent(out BasisMenuMover mover))
            {
                return null;
            }
            if (mover.InUse == BasisMenuMover.PanelGroupRootMode.Eye)
            {
                return BasisLocalCameraDriver.HasInstance ? BasisLocalCameraDriver.CameraInstance.transform : null;
            }
            return mover.InUse == BasisMenuMover.PanelGroupRootMode.PlaySpaceStable && BasisLocalPlayer.PlayerReady ? BasisLocalPlayer.Instance.PlayerSelf : null;
        }
        private static void Create(BasisMenuPanel panel, Transform parent)
        {
            UiStylePalette palette = UiLook.IsNew && Application.isPlaying && panel.isActiveAndEnabled ? UiStyleSettings.GetActivePalette() : null;
            if (palette == null)
            {
                return;
            }
            RectTransform from = panel.rectTransform;
            GameObject holder = new GameObject("Closed Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup)) { layer = panel.gameObject.layer };
            Canvas canvas = holder.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform rect = (RectTransform)holder.transform;
            rect.pivot = from.pivot;
            rect.SetPositionAndRotation(from.position, from.rotation);
            rect.localScale = from.lossyScale;
            rect.SetParent(parent, true);
            rect.sizeDelta = from.rect.size;

            canvas.overrideSorting = true;
            canvas.sortingOrder = (int)panel.Layer - 1;
            CanvasGroup group = holder.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;

            Transform edge = from.Find("Edge"), face = from.Find("Background");
            Copy(edge, rect, null);
            Copy(face, rect, UiLook.PanelColor(palette));
            Ghosts.Add(new Ghost { Object = holder, Group = group, Scale = rect.localScale, Start = Time.realtimeSinceStartupAsDouble });
        }
        private static void Copy(Transform source, RectTransform parent, Color? color)
        {
            if (source == null || !source.TryGetComponent(out Image look))
            {
                return;
            }
            GameObject holder = new GameObject(source.name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = parent.gameObject.layer };
            RectTransform rect = (RectTransform)holder.transform, from = (RectTransform)source;
            rect.SetParent(parent, false);
            rect.anchorMin = from.anchorMin;
            rect.anchorMax = from.anchorMax;
            rect.pivot = from.pivot;
            rect.sizeDelta = from.sizeDelta;
            rect.anchoredPosition = from.anchoredPosition;
            Image image = holder.GetComponent<Image>();
            image.sprite = look.sprite;
            image.type = look.type;
            image.pixelsPerUnitMultiplier = UiRoundMask.SizeOf(look);
            image.material = look.material;
            image.color = color ?? look.color;
            image.raycastTarget = false;
            UiShape.Attach(image, color.HasValue ? UiShape.Finish.Plain : UiShape.Finish.Panel);
        }

        /// <summary>Runs with the menu closed as well, but only while something is left to fade.</summary>
        internal static void Tick(double now)
        {
            for (int Index = Ghosts.Count - 1; Index >= 0; Index--)
            {
                Ghost ghost = Ghosts[Index];
                float done = Mathf.Clamp01((float)(now - ghost.Start) / UiLook.FadeOut);
                if (ghost.Object == null || done >= 1f)
                {
                    Ghosts.RemoveAt(Index);
                    if (ghost.Object != null)
                    {
                        Object.Destroy(ghost.Object);
                    }
                    continue;
                }
                ghost.Group.alpha = 1f - done;
                if (!UiLook.ReducedMotion)
                {
                    ghost.Object.transform.localScale = ghost.Scale * Mathf.Lerp(1f, UiLook.ClosedScale, 1f - (1f - done) * (1f - done));
                }
            }
        }
    }
}
