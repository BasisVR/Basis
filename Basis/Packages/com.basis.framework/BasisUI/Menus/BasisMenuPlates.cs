using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.BTween;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The row below the bar: one plate each for the props, for what is in the world right now and for what packages add. A plate
    /// is only there while it has a button. The desktop view ends a little below the row, so it cannot be any higher.
    /// </summary>
    internal sealed class BasisMenuPlates
    {
        private const float Row = -746f, Height = 72f, Inset = 6f, EndInset = 12f, Gap = 24f, RowWidth = 1500f;
        private const float CaptionLeft = 20f, CaptionGap = 14f, WidestCaption = 150f, CaptionSize = 18f, SmallestCaption = 13f, CaptionAlpha = 0.7f;
        private const float IconSize = 36f, IconLeft = 12f, TextLeft = 56f, TextRight = 14f, TextSize = 20f, SmallestText = 16f, NarrowestButton = 100f, WidestButton = 240f, WidestWhenFull = 170f;

        private sealed class Plate
        {
            public BasisMenuGroup Group;
            public BasisMenuPanel Panel;
            public RectTransform Content;
            public readonly List<PanelButton> Buttons = new List<PanelButton>();
            public float CaptionWidth, Needed, Width;
            public bool IsNew;
        }

        private readonly List<Plate> _plates = new List<Plate>();
        private readonly Transform _root;

        public BasisMenuPlates(Transform root) => _root = root;

        public bool Any => _plates.Count > 0;

        public void Entrance()
        {
            foreach (Plate plate in _plates)
            {
                UIAnimations.PanelIn(plate.Panel);
            }
        }

        /// <summary>Where the buttons of a group go.</summary>
        public Component ParentOf(BasisMenuGroup group)
        {
            int index = 0;
            while (index < _plates.Count && _plates[index].Group < group)
            {
                index++;
            }
            if (index < _plates.Count && _plates[index].Group == group)
            {
                return _plates[index].Content;
            }
            Plate plate = Create(group);
            _plates.Insert(index, plate);
            return plate.Content;
        }

        private Plate Create(BasisMenuGroup group)
        {
            string caption = BasisLocalization.Get(group switch
            {
                BasisMenuGroup.Props => "menu.group.props",
                BasisMenuGroup.World => "menu.group.world",
                _ => "menu.group.addOns",
            });
            BasisMenuPanel panel = BasisMenuPanel.CreateNew(new BasisMenuPanel.PanelData
            {
                Title = caption,
                PanelSize = new Vector2(RowWidth, Height),
                PanelPosition = new Vector3(0f, Row),
            }, _root);
            panel.SetLayer(BasisMenuPanel.PanelLayer.MainMenu);

            RectTransform inside = panel.Descriptor.ContentParent;
            RectTransform captionRect = BasisWorldPanelKit.CreateRect("Caption", inside.parent, Vector2.zero, Vector2.zero);
            captionRect.anchorMin = Vector2.zero;
            captionRect.anchorMax = new Vector2(0f, 1f);
            captionRect.pivot = new Vector2(0f, 0.5f);
            captionRect.anchoredPosition = new Vector2(CaptionLeft, 0f);
            TextMeshProUGUI label = captionRect.gameObject.AddComponent<TextMeshProUGUI>();
            captionRect.gameObject.AddComponent<UiStyleLabel>().SetStyle(BasisWorldPanelKit.StyleHeader);
            CanvasGroup dim = captionRect.gameObject.AddComponent<CanvasGroup>();
            dim.alpha = CaptionAlpha;
            dim.interactable = dim.blocksRaycasts = false;
            label.fontSize = label.fontSizeMax = CaptionSize;
            label.fontSizeMin = SmallestCaption;
            label.alignment = TextAlignmentOptions.Left;
            label.richText = false;
            label.raycastTarget = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.text = caption;
            float width = Mathf.Min(Mathf.Ceil(label.GetPreferredValues(caption, Mathf.Infinity, Mathf.Infinity).x), WidestCaption);
            // A longer caption takes a second line, and only gets smaller when that is not enough.
            label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = true;
            captionRect.sizeDelta = new Vector2(width, -Inset * 2f);
            if (PageOf(group) is LibraryProvider.Page page)
            {
                CaptionLink.Create(captionRect, CaptionLeft + width + CaptionGap * 0.5f, label, dim, page);
            }

            inside.offsetMin = new Vector2(CaptionLeft + width + CaptionGap, Inset);
            inside.offsetMax = new Vector2(-EndInset, -Inset);
            PanelElementDescriptor scroll = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewHorizontal, inside);
            if (scroll.ContentParent.TryGetComponent(out BasisHorizontalLayout layout))
            {
                layout.spacing = 0f;
            }
            return new Plate { Group = group, Panel = panel, Content = scroll.ContentParent, CaptionWidth = width, IsNew = true };
        }

        /// <summary>The library page that lists what a plate is about, none for the add-ons.</summary>
        internal static LibraryProvider.Page? PageOf(BasisMenuGroup group) => group switch
        {
            BasisMenuGroup.Props => LibraryProvider.Page.Prop,
            BasisMenuGroup.World => LibraryProvider.Page.Instantiated,
            _ => null,
        };

        /// <summary>Makes a plate's caption open its page in the library. The area reaches from the plate's edge to its first button.</summary>
        private sealed class CaptionLink : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            private TextMeshProUGUI _label;
            private CanvasGroup _dim;
            private LibraryProvider.Page _page;
            private bool _hovered;

            public static void Create(RectTransform caption, float width, TextMeshProUGUI label, CanvasGroup dim, LibraryProvider.Page page)
            {
                RectTransform area = BasisWorldPanelKit.CreateRect("Caption Link", caption.parent, Vector2.zero, Vector2.zero);
                area.anchorMin = Vector2.zero;
                area.anchorMax = new Vector2(0f, 1f);
                area.pivot = new Vector2(0f, 0.5f);
                area.sizeDelta = new Vector2(width, 0f);
                area.anchoredPosition = Vector2.zero;
                area.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                area.gameObject.AddComponent<Image>().color = Color.clear;
                CaptionLink link = area.gameObject.AddComponent<CaptionLink>();
                link._label = label;
                link._dim = dim;
                link._page = page;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                SetHovered(true);
                BasisMainMenu.ShowTooltip(LibraryProvider.NameOf(_page), (RectTransform)transform);
            }
            public void OnPointerExit(PointerEventData eventData) => Leave();
            public void OnPointerClick(PointerEventData eventData) => LibraryProvider.OpenToPage(_page);
            private void OnDisable() => Leave();

            private void Leave()
            {
                if (_hovered)
                {
                    SetHovered(false);
                    BasisMainMenu.HideTooltip();
                }
            }
            private void SetHovered(bool hovered)
            {
                _hovered = hovered;
                if (_label != null)
                {
                    _dim.alpha = hovered ? 1f : CaptionAlpha;
                    _label.fontStyle = hovered ? _label.fontStyle | FontStyles.Underline : _label.fontStyle & ~FontStyles.Underline;
                }
            }
        }

        /// <summary>Puts the icon beside the name, since there is no height for one above the other.</summary>
        public static void Dress(PanelButton button)
        {
            PanelElementDescriptor look = button.Descriptor;
            if (look.HasIcon)
            {
                RectTransform icon = look.IconImage.rectTransform;
                icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
                icon.pivot = new Vector2(0.5f, 0.5f);
                icon.sizeDelta = new Vector2(IconSize, IconSize);
                icon.anchoredPosition = new Vector2(IconLeft + IconSize * 0.5f, 0f);
                look.IconImage.preserveAspect = true;
            }
            if (look.HasTitle)
            {
                RectTransform text = look.TitleLabel.rectTransform;
                text.anchorMin = Vector2.zero;
                text.anchorMax = Vector2.one;
                text.offsetMin = new Vector2(TextLeft, 0f);
                text.offsetMax = new Vector2(-TextRight, 0f);
                look.TitleLabel.alignment = TextAlignmentOptions.Left;
                look.TitleLabel.textWrappingMode = TextWrappingModes.NoWrap;
                look.TitleLabel.overflowMode = TextOverflowModes.Ellipsis;
                look.TitleLabel.fontSizeMin = SmallestText;
                look.TitleLabel.fontSizeMax = TextSize;
                look.TitleLabel.enableAutoSizing = true;
            }
        }

        public void Clear()
        {
            foreach (Plate plate in _plates)
            {
                plate.Buttons.Clear();
            }
        }
        public void Add(BasisMenuGroup group, PanelButton button)
        {
            foreach (Plate plate in _plates)
            {
                if (plate.Group == group)
                {
                    plate.Buttons.Add(button);
                    return;
                }
            }
        }

        /// <summary>Gives every plate its width and its place, and takes away those without a button.</summary>
        public void Arrange()
        {
            float needed = Measure(WidestButton);
            if (needed > RowWidth - Gap * (_plates.Count - 1))
            {
                needed = Measure(WidestWhenFull);
            }
            if (_plates.Count == 0)
            {
                return;
            }
            float room = RowWidth - Gap * (_plates.Count - 1), widest = needed > room ? WidestPlate(room) : room, total = Gap * (_plates.Count - 1);
            foreach (Plate plate in _plates)
            {
                total += Mathf.Min(plate.Needed, widest);
            }
            float left = -total * 0.5f;
            foreach (Plate plate in _plates)
            {
                float width = Mathf.Min(plate.Needed, widest);
                Place(plate, left + width * 0.5f, width);
                left += width + Gap;
            }
            BasisPhysicsSyncGate.MarkColliderMoved();
        }

        private float Measure(float widestButton)
        {
            float needed = 0f;
            for (int Index = _plates.Count - 1; Index >= 0; Index--)
            {
                Plate plate = _plates[Index];
                if (plate.Buttons.Count == 0)
                {
                    plate.Panel.ReleaseInstance();
                    _plates.RemoveAt(Index);
                    continue;
                }
                plate.Needed = CaptionLeft + plate.CaptionWidth + CaptionGap + EndInset;
                foreach (PanelButton button in plate.Buttons)
                {
                    TextMeshProUGUI title = button.Descriptor.TitleLabel;
                    float text = title != null ? title.GetPreferredValues(title.text, Mathf.Infinity, Mathf.Infinity).x : 0f;
                    float width = Mathf.Clamp(Mathf.Ceil(TextLeft + text + TextRight), NarrowestButton, widestButton);
                    if (!Mathf.Approximately(button.Layout.preferredWidth, width))
                    {
                        button.SetWidth(width);
                    }
                    plate.Needed += width;
                }
                needed += plate.Needed;
            }
            return needed;
        }

        /// <summary>The width at which the wide plates share what the small ones leave. A plate that needs more scrolls.</summary>
        private float WidestPlate(float room)
        {
            float widest = room / _plates.Count;
            for (int Round = 0; Round < _plates.Count; Round++)
            {
                float left = room;
                int wide = 0;
                foreach (Plate plate in _plates)
                {
                    if (plate.Needed <= widest)
                    {
                        left -= plate.Needed;
                    }
                    else
                    {
                        wide++;
                    }
                }
                if (wide == 0)
                {
                    break;
                }
                widest = left / wide;
            }
            return widest;
        }

        private static void Place(Plate plate, float x, float width)
        {
            RectTransform rect = plate.Panel.rectTransform;
            float moved = rect.localPosition.x - x;
            if (moved == 0f && plate.Width == width && !plate.IsNew)
            {
                return;
            }
            rect.localPosition = new Vector3(x, Row, 0f);
            rect.sizeDelta = new Vector2(width, Height);
            BasisGraphicUIRayCaster.SetBoxColliderToRectTransform(plate.Panel.gameObject);
            if (!plate.IsNew && UiLook.IsNew)
            {
                // The panel is there at once, with its collider. What is seen of it follows.
                foreach (Transform part in rect)
                {
                    if (part is RectTransform look && !look.TryGetComponent(out BasisMenuPanelBack _))
                    {
                        UiMotion.SlideIn(look, new Vector2(moved, 0f), UiLook.DrawerStiffness, UiLook.CalmDamping);
                    }
                }
            }
            else if (plate.IsNew && UiLook.IsNew)
            {
                UIAnimations.PageIn(plate.Panel);
            }
            plate.IsNew = false;
            plate.Width = width;
        }
    }
}
