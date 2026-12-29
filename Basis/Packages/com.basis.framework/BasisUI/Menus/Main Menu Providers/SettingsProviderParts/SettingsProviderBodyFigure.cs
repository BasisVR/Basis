using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// A small body above the device list that shows which parts are driven, each in the colour of its device's row.
    /// Seen from behind, so left is left. Only drawn anew when the list changes.
    /// </summary>
    internal sealed class SettingsProviderBodyFigure
    {
        private const float Height = 236f;
        private const float Idle = 0.22f;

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
        private readonly Color[] _colors = new Color[Parts.Length];
        private readonly bool[] _driven = new bool[Parts.Length];
        private readonly Color _idle;
        private int _shownCount = -1;

        public Transform Transform => _card.transform;

        public SettingsProviderBodyFigure(RectTransform parent)
        {
            _card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
            _card.SetDescription(BasisLocalization.Get("trackerLinking.figure.description"));
            _idle = SettingsProviderTrackerSettings.PaletteColor(p => p.FontColor2, SettingsProviderTrackerSettings.MutedFallback);
            _idle.a = Idle;

            GameObject figure = new GameObject("Body", typeof(RectTransform)) { layer = parent.gameObject.layer };
            figure.transform.SetParent(_card.ContentParent, false);
            LayoutElement layout = figure.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = Height;
            for (int Index = 0; Index < Joints.Length; Index++)
            {
                CreateShape(figure.transform, Joints[Index]).color = _idle;
            }
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                _images[Index] = CreateShape(figure.transform, Parts[Index].Shape);
            }
        }

        public void Clear()
        {
            System.Array.Clear(_driven, 0, _driven.Length);
        }

        public void Mark(BasisBoneTrackedRole role, Color color)
        {
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                if (Parts[Index].Role == role)
                {
                    _driven[Index] = true;
                    _colors[Index] = color;
                    return;
                }
            }
        }

        public void Show(bool visible)
        {
            _card.SetActive(visible);
            if (!visible)
            {
                return;
            }
            int count = 0;
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                count += _driven[Index] ? 1 : 0;
                _images[Index].color = _driven[Index] ? _colors[Index] : _idle;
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
            if (_card.ElementBaseImage != null)
            {
                image.sprite = _card.ElementBaseImage.sprite;
                image.type = Image.Type.Sliced;
            }
            return image;
        }
    }
}
