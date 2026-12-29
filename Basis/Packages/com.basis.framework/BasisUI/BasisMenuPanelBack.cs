using Basis.BasisUI.Styling;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The back of a menu panel, so an open menu is found from behind: the accent colour in the panel's own outline, and on
    /// the bar and the pages their names, readable from there. It is turned round and culled from its own behind, so nothing
    /// of it is drawn from the front. It takes no raycasts.
    /// </summary>
    public class BasisMenuPanelBack : BaseUiStyleComponent
    {
        private const float PageFont = 96f;
        private const float BarFont = 72f;
        private const float MinFont = 32f;
        private const float TextMargin = 80f;
        /// <summary>
        /// Panels do not test depth, so from behind the back has to be drawn after every panel's front. The nearest panel
        /// from there, the page, comes last.
        /// </summary>
        private const int BackOrder = 600;
        private static readonly int CullMode = Shader.PropertyToID("_CullMode");

        private static Material faceMaterial;
        private static Material textMaterial;

        private Canvas canvas;
        private Image face;
        private TextMeshProUGUI title;
        private int order;

        /// <summary>Makes the panel's back if it has none, and puts it in order with the panel's layer and title.</summary>
        public static void Show(BasisMenuPanel panel)
        {
            BasisMenuPanelBack back = Find(panel);
            if (back == null)
            {
                back = Create(panel);
                if (back == null)
                {
                    return;
                }
            }
            back.order = BackOrder - (int)panel.Layer;
            back.ApplyOrder();
            bool bar = panel.Layer == BasisMenuPanel.PanelLayer.MainMenu;
            back.title.fontSizeMax = bar ? BarFont : PageFont;
            back.title.text = panel.Layer is BasisMenuPanel.PanelLayer.Window or BasisMenuPanel.PanelLayer.Overlay or BasisMenuPanel.PanelLayer.Keyboard ? string.Empty : panel.Data.Title;
        }

        /// <summary>For a panel whose title is not its page's name, as a player's page.</summary>
        public static void SetTitle(BasisMenuPanel panel, string text)
        {
            BasisMenuPanelBack back = Find(panel);
            if (back != null)
            {
                back.title.text = text;
            }
        }

        private static BasisMenuPanelBack Find(BasisMenuPanel panel)
        {
            BasisMenuPanelBack back = null;
            Transform root = panel.transform;
            for (int index = 0; index < root.childCount && back == null; index++)
            {
                root.GetChild(index).TryGetComponent(out back);
            }
            return back;
        }

        private static BasisMenuPanelBack Create(BasisMenuPanel panel)
        {
            Transform front = panel.transform.Find("Background");
            if (front == null || !front.TryGetComponent(out Image look) || look.material == null)
            {
                return null;
            }
            RectTransform rect = BasisWorldPanelKit.CreateRect("Back", panel.transform, Vector2.zero, Vector2.zero);
            BasisWorldPanelKit.Stretch(rect);
            rect.localRotation = Quaternion.Euler(0f, 180f, 0f);
            GameObject holder = rect.gameObject;
            holder.AddComponent<LayoutElement>().ignoreLayout = true;
            BasisMenuPanelBack back = holder.AddComponent<BasisMenuPanelBack>();
            back.canvas = holder.AddComponent<Canvas>();
            back.canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3;

            Image image = holder.AddComponent<Image>();
            image.sprite = look.sprite;
            image.type = look.type;
            image.pixelsPerUnitMultiplier = look.pixelsPerUnitMultiplier;
            image.raycastTarget = false;
            image.material = OneSided(ref faceMaterial, look.material);
            back.face = image;

            RectTransform labelRect = BasisWorldPanelKit.CreateRect("Title", rect, Vector2.zero, Vector2.zero);
            BasisWorldPanelKit.Stretch(labelRect);
            labelRect.offsetMin = new Vector2(TextMargin, 0f);
            labelRect.offsetMax = new Vector2(-TextMargin, 0f);
            TextMeshProUGUI label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            back.title = label;
            label.ApplyStyle(BasisWorldPanelKit.StyleHeader);
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = MinFont;
            if (label.font != null)
            {
                label.fontSharedMaterial = OneSided(ref textMaterial, label.font.material);
            }
            back.ApplyActiveStyle();
            return back;
        }

        private static Material OneSided(ref Material shared, Material source)
        {
            if (shared == null)
            {
                shared = new Material(source) { name = source.name + " (One Sided)", hideFlags = HideFlags.HideAndDontSave };
                shared.SetFloat(CullMode, (float)UnityEngine.Rendering.CullMode.Back);
            }
            return shared;
        }

        private void OnEnable() => ApplyOrder();

        /// <summary>A nested canvas forgets this while it is inactive.</summary>
        private void ApplyOrder()
        {
            if (canvas != null && order != 0)
            {
                canvas.overrideSorting = true;
                canvas.sortingOrder = order;
            }
        }

        public override void ApplyActiveStyle()
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            if (palette == null || face == null || title == null)
            {
                return;
            }
            Color accent = palette.GetColor(UiPaletteStyle.AccentColor);
            accent.a = 1f;
            face.color = accent;
            title.color = palette.GetColor(UiPaletteStyle.FontColor1);
        }
    }
}
