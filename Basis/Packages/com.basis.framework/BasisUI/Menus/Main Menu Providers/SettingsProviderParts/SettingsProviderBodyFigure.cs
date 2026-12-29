using System;
using Basis.BTween;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// A small body above the device list that shows which parts are driven, each in the colour of its device's row.
    /// Seen from behind, so left is left. Only drawn anew when the list changes. Pressing a part opens what can be set for it.
    /// </summary>
    internal sealed class SettingsProviderBodyFigure
    {
        private const float Height = 236f;
        private const float Idle = 0.45f, Rest = 0.85f;

        private readonly struct Part
        {
            public readonly BasisBoneTrackedRole Role;
            public readonly Rect Shape;

            /// <param name="x">Middle of the part, from the middle of the body.</param>
            /// <param name="y">Middle of the part, from the top of the head down.</param>
            public Part(BasisBoneTrackedRole role, float x, float y, float width, float height)
            {
                Role = role;
                Shape = new Rect(x, y, width, height);
            }
        }

        private static readonly Part[] Parts =
        {
            new Part(BasisBoneTrackedRole.Head, 0f, 18f, 34f, 34f),
            new Part(BasisBoneTrackedRole.Chest, 0f, 70f, 46f, 58f),
            new Part(BasisBoneTrackedRole.Hips, 0f, 118f, 50f, 28f),
            new Part(BasisBoneTrackedRole.LeftShoulder, -40f, 56f, 22f, 22f),
            new Part(BasisBoneTrackedRole.RightShoulder, 40f, 56f, 22f, 22f),
            new Part(BasisBoneTrackedRole.LeftLowerArm, -56f, 92f, 17f, 40f),
            new Part(BasisBoneTrackedRole.RightLowerArm, 56f, 92f, 17f, 40f),
            new Part(BasisBoneTrackedRole.LeftHand, -64f, 128f, 21f, 21f),
            new Part(BasisBoneTrackedRole.RightHand, 64f, 128f, 21f, 21f),
            new Part(BasisBoneTrackedRole.LeftLowerLeg, -15f, 188f, 18f, 38f),
            new Part(BasisBoneTrackedRole.RightLowerLeg, 15f, 188f, 18f, 38f),
            new Part(BasisBoneTrackedRole.LeftFoot, -17f, 219f, 22f, 14f),
            new Part(BasisBoneTrackedRole.RightFoot, 17f, 219f, 22f, 14f),
            new Part(BasisBoneTrackedRole.LeftToes, -37f, 220f, 14f, 12f),
            new Part(BasisBoneTrackedRole.RightToes, 37f, 220f, 14f, 12f),
        };

        // Nothing drives the thighs, they only join the hips to the legs.
        private static readonly Rect[] Joints = { new Rect(-15f, 150f, 18f, 32f), new Rect(15f, 150f, 18f, 32f) };

        private readonly PanelElementDescriptor _card;
        private readonly Image[] _images = new Image[Parts.Length];
        private readonly Button[] _buttons = new Button[Parts.Length];
        private readonly BodyFigurePart[] _hovers = new BodyFigurePart[Parts.Length];
        private readonly string[] _names = new string[Parts.Length];
        private readonly Color[] _colors = new Color[Parts.Length];
        private readonly bool[] _driven = new bool[Parts.Length];
        private readonly Color _idle;
        private int _shownCount = -1;

        public Transform Transform => _card.transform;

        public RectTransform Content => _card.ContentParent;

        public SettingsProviderBodyFigure(RectTransform parent, Action<BasisBoneTrackedRole> onPressed)
        {
            _card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
            _card.SetDescription(BasisLocalization.Get("trackerLinking.figure.description"));
            _idle = SettingsProviderTrackerSettings.PaletteColor(p => p.FontColor2, SettingsProviderTrackerSettings.MutedFallback);

            GameObject figure = new GameObject("Body", typeof(RectTransform)) { layer = parent.gameObject.layer };
            figure.transform.SetParent(_card.ContentParent, false);
            LayoutElement layout = figure.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = Height;
            // The card does not set the height of what it holds.
            ((RectTransform)figure.transform).sizeDelta = new Vector2(0f, Height);
            for (int Index = 0; Index < Joints.Length; Index++)
            {
                CreateShape(figure.transform, Joints[Index]).color = new Color(_idle.r, _idle.g, _idle.b, Idle);
            }
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                BasisBoneTrackedRole role = Parts[Index].Role;
                Image image = _images[Index] = CreateShape(figure.transform, Parts[Index].Shape);
                image.raycastTarget = true;
                Button button = _buttons[Index] = image.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                // The headset has nothing to set.
                button.interactable = SettingsProviderBodyParts.IsPart(role);
                button.onClick.AddListener(() => onPressed(role));
                _hovers[Index] = image.gameObject.AddComponent<BodyFigurePart>();
            }
        }

        public void Clear()
        {
            Array.Clear(_driven, 0, _driven.Length);
        }

        public void Mark(BasisBoneTrackedRole role, Color color, string device)
        {
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                if (Parts[Index].Role == role)
                {
                    _driven[Index] = true;
                    _colors[Index] = color;
                    _names[Index] = device;
                    return;
                }
            }
        }

        public void Show()
        {
            int count = 0;
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                count += _driven[Index] ? 1 : 0;
                _images[Index].color = _driven[Index] ? _colors[Index] : _idle;
                ColorBlock colors = _buttons[Index].colors;
                colors.normalColor = colors.disabledColor = new Color(1f, 1f, 1f, _driven[Index] ? Rest : Idle);
                colors.highlightedColor = colors.selectedColor = colors.pressedColor = Color.white;
                _buttons[Index].colors = colors;
                _hovers[Index].Text = $"{SettingsProviderTrackerSettings.FormatRole(Parts[Index].Role)}: {(_driven[Index] ? _names[Index] : BasisLocalization.Get("trackerLinking.parts.free"))}";
            }
            if (count != _shownCount)
            {
                _shownCount = count;
                _card.SetTitle(BasisLocalization.Get("trackerLinking.figure.count", count, Parts.Length));
            }
        }

        private Image CreateShape(Transform parent, Rect shape)
        {
            GameObject part = new GameObject("Part", typeof(RectTransform)) { layer = parent.gameObject.layer };
            RectTransform rect = (RectTransform)part.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(shape.x, -shape.y);
            rect.sizeDelta = new Vector2(shape.width, shape.height);
            Image image = part.AddComponent<Image>();
            image.raycastTarget = false;
            // Asked from the card itself: its ElementBaseImage is only filled in by the editor.
            if (_card.TryGetComponent(out Image back))
            {
                // Without the menu's own material it would be drawn behind the menu.
                image.material = back.material;
                image.sprite = back.sprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = SettingsProviderDeviceList.SquareCorners(4f);
            }
            return image;
        }
    }

    /// <summary>Says which part it is and what drives it while the pointer or the selection is on it.</summary>
    internal sealed class BodyFigurePart : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        private const float Lift = 1.12f;

        public string Text;

        private bool _shown;

        public void OnPointerEnter(PointerEventData eventData) => Show();
        public void OnPointerExit(PointerEventData eventData) => Hide();
        public void OnSelect(BaseEventData eventData) => Show();
        public void OnDeselect(BaseEventData eventData) => Hide();
        private void OnDisable() => Hide();

        private void Show()
        {
            if (_shown)
            {
                return;
            }
            _shown = true;
            UIAnimations.HoverLift(transform, Lift);
            BasisMainMenu.ShowTooltip(Text, (RectTransform)transform);
        }

        private void Hide()
        {
            if (!_shown)
            {
                return;
            }
            _shown = false;
            UIAnimations.HoverReset(transform);
            BasisMainMenu.HideTooltip();
        }
    }
}
