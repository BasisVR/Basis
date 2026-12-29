using System;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>A small field of one colour with a thin frame, so that black and see-through ones can be found too.</summary>
    [DisallowMultipleComponent]
    public sealed class BasisColorSwatch : MonoBehaviour
    {
        private const float FrameWidth = 2f, Corner = 10f;

        public Image Frame { get; private set; }
        public Image Fill { get; private set; }

        public Color Color
        {
            get => Fill.color;
            set => Fill.color = value;
        }

        public RectTransform Rect => (RectTransform)transform;

        public static BasisColorSwatch Create(Transform parent, string name)
        {
            GameObject made = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            made.transform.SetParent(parent, false);
            BasisColorSwatch swatch = made.AddComponent<BasisColorSwatch>();
            swatch.Frame = Dress(Add<Image>(made), Corner);
            GameObject inside = new GameObject("Colour", typeof(RectTransform)) { layer = made.layer };
            RectTransform rect = (RectTransform)inside.transform;
            rect.SetParent(made.transform, false);
            Stretch(rect, FrameWidth);
            swatch.Fill = Dress(Add<Image>(inside), Corner - FrameWidth);
            swatch.Fill.raycastTarget = false;
            return swatch;
        }

        /// <summary>Makes a press on <paramref name="area"/> count for the swatch, and its frame show where the pointer or the selection is.</summary>
        public Button MakeButton(GameObject area, Action pressed)
        {
            Button button = area.AddComponent<Button>();
            button.targetGraphic = Frame;
            Frame.color = Color.white;
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0.35f);
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.15f);
            button.colors = colors;
            button.onClick.AddListener(() => pressed());
            return button;
        }

        /// <summary>
        /// A graphic in the menu's own material. With the one graphics come with it would be drawn before the menu's background
        /// and never be seen.
        /// </summary>
        internal static T Add<T>(GameObject made) where T : Graphic
        {
            T graphic = made.AddComponent<T>();
            graphic.material = BasisWaveformGraphic.ResolveOverlayMaterial();
            return graphic;
        }

        private static Image Dress(Image image, float corner)
        {
            image.sprite = BasisWorldPanelKit.RoundedSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = SettingsProviderDeviceList.SquareCorners(corner);
            return image;
        }

        internal static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }
    }
}
