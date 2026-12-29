using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public sealed class PanelChangedMarker : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private const float HitWidth = 18f, BarWidth = 5f, BarInset = 7f;
        internal static readonly Color StandardColor = new Color(0.74f, 0.64f, 1f, 1f);
        internal static Color BarColor => UiColors.Or(UiColorSlot.ChangedMark, StandardColor);
        private PanelComponent owner;
        private Image bar;
        private bool pointerInside;
        public static void Refresh(PanelComponent component, ref PanelChangedMarker marker, bool changed)
        {
            if (!changed)
            {
                if (marker != null && marker.gameObject.activeSelf)
                {
                    marker.gameObject.SetActive(false);
                }
                return;
            }
            if (marker == null)
            {
                marker = Create(component);
            }
            if (!marker.gameObject.activeSelf)
            {
                marker.gameObject.SetActive(true);
            }
        }
        private static PanelChangedMarker Create(PanelComponent component)
        {
            GameObject hit = new GameObject("Changed Marker", typeof(RectTransform));
            hit.layer = component.gameObject.layer;
            RectTransform hitRect = (RectTransform)hit.transform;
            hitRect.SetParent(component.transform, false);
            hitRect.anchorMin = new Vector2(0f, 0f);
            hitRect.anchorMax = new Vector2(0f, 1f);
            hitRect.pivot = new Vector2(0f, 0.5f);
            hitRect.sizeDelta = new Vector2(HitWidth, 0f);
            hitRect.anchoredPosition = new Vector2(-HitWidth, 0f);
            hit.AddComponent<LayoutElement>().ignoreLayout = true;
            component.TryGetComponent(out Image rowImage);
            Image hitArea = hit.AddComponent<Image>();
            hitArea.color = new Color(0f, 0f, 0f, 0f);
            if (rowImage != null)
            {
                hitArea.material = rowImage.material;
            }
            GameObject barObject = new GameObject("Bar", typeof(RectTransform));
            barObject.layer = hit.layer;
            RectTransform barRect = (RectTransform)barObject.transform;
            barRect.SetParent(hitRect, false);
            barRect.anchorMin = new Vector2(0f, 0.22f);
            barRect.anchorMax = new Vector2(0f, 0.78f);
            barRect.pivot = new Vector2(0f, 0.5f);
            barRect.sizeDelta = new Vector2(BarWidth, 0f);
            barRect.anchoredPosition = new Vector2(BarInset, 0f);
            PanelChangedMarker marker = hit.AddComponent<PanelChangedMarker>();
            marker.owner = component;
            marker.bar = barObject.AddComponent<Image>();
            marker.bar.raycastTarget = false;
            marker.bar.color = BarColor;
            if (rowImage != null)
            {
                marker.bar.material = rowImage.material;
                marker.bar.sprite = rowImage.sprite;
                marker.bar.type = rowImage.sprite != null ? Image.Type.Sliced : Image.Type.Simple;
                marker.bar.pixelsPerUnitMultiplier = 40f;
            }
            hitRect.SetAsLastSibling();
            return marker;
        }
        private string TooltipText()
        {
            if (owner != null && owner.TryDescribeSettingChange(out _, out string current, out string standard))
            {
                return string.Format(BasisLocalization.Get("ui.changedMarker.tooltip"), current, standard);
            }
            return BasisLocalization.Get("ui.changedMarker.tooltip.short");
        }
        public void OnPointerEnter(PointerEventData eventData)
        {
            pointerInside = true;
            bar.color = Color.white;
            BasisMainMenu.ShowTooltip(TooltipText(), owner != null ? owner.rectTransform : (RectTransform)transform);
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            pointerInside = false;
            bar.color = BarColor;
            BasisMainMenu.HideTooltip();
        }
        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner != null && owner.IsInteractable)
            {
                owner.RequestReset();
            }
        }
        private void OnEnable()
        {
            UiStyleSettings.Updated += Recolor;
            Recolor();
        }
        private void Recolor()
        {
            if (bar != null && !pointerInside)
            {
                bar.color = BarColor;
            }
        }
        private void OnDisable()
        {
            UiStyleSettings.Updated -= Recolor;
            if (pointerInside)
            {
                BasisMainMenu.HideTooltip();
            }
            pointerInside = false;
            if (bar != null)
            {
                bar.color = BarColor;
            }
        }
    }
}
