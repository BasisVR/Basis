using Basis.BasisUI.Styling;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;
using BasisInputKey = Basis.Scripts.BasisSdk.Interactions.BasisInteractableObject.BasisInputKey;

namespace Basis.BasisUI
{
    /// <summary>
    /// Says which buttons do what while something is being placed: along the bottom of the screen on desktop, above the
    /// placing hand in a headset.
    /// </summary>
    [AutoStaticsCleanup]
    internal static partial class BasisPlacementHint
    {
        private const float ReferenceHeight = 1080f, ScreenMargin = 104f, SideMargin = 32f;
        private const float Padding = 14f, LineHeight = 34f, LineGap = 6f, ItemGap = 26f, KeyInset = 12f, KeyGap = 10f, FontSize = 20f, IdleAlpha = 0.4f;
        private const float PlateRadius = 31f, KeyRadius = 12f, SpriteRadius = 128f;
        private const float WorldScale = 0.0005f, AboveHand = 0.09f;
        private const int SortingOrder = 90;

        private readonly struct Item
        {
            public readonly RectTransform Key;
            public readonly TextMeshProUGUI KeyText, Action;

            public Item(RectTransform key, TextMeshProUGUI keyText, TextMeshProUGUI action)
            {
                Key = key;
                KeyText = keyText;
                Action = action;
            }
        }

        private static GameObject _root;
        private static RectTransform _rootRect, _plate;
        private static CanvasGroup _group;
        private static Item[] _items;
        private static bool _onScreen, _tiltUsable;
        private static string _tiltAction;

        public static void Show(BasisInput input, bool onScreen, bool turns)
        {
            Hide();
            _onScreen = onScreen;
            _root = new GameObject("Placement Hint", typeof(RectTransform)) { layer = LayerMask.NameToLayer("UI") };
            Object.DontDestroyOnLoad(_root);
            _rootRect = (RectTransform)_root.transform;
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.sortingOrder = SortingOrder;
            if (onScreen)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(ReferenceHeight * 16f / 9f, ReferenceHeight);
                scaler.matchWidthOrHeight = 1f;
            }
            else
            {
                canvas.renderMode = RenderMode.WorldSpace;
                _root.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
                _rootRect.sizeDelta = Vector2.zero;
            }
            _group = _root.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = _group.interactable = false;
            _group.alpha = 0f;

            _plate = BasisWorldPanelKit.CreateRect("Plate", _rootRect, Vector2.zero, Vector2.zero);
            _plate.anchorMin = _plate.anchorMax = _plate.pivot = new Vector2(0.5f, 0f);
            _plate.anchoredPosition = new Vector2(0f, onScreen ? ScreenMargin : 0f);
            Image edge = BasisWorldPanelKit.CreateStyledImage("Edge", _plate, Vector2.zero, Vector2.zero, BasisWorldPanelKit.StyleEdge, new Color(0f, 0f, 0f, 0.15f));
            edge.pixelsPerUnitMultiplier = SpriteRadius / PlateRadius;
            BasisWorldPanelKit.Stretch(edge.rectTransform, -2f);
            Image background = BasisWorldPanelKit.CreateStyledImage("Background", _plate, Vector2.zero, Vector2.zero, BasisWorldPanelKit.StyleTrack, new Color(0.09f, 0.09f, 0.11f, 1f));
            background.pixelsPerUnitMultiplier = SpriteRadius / PlateRadius;
            BasisWorldPanelKit.Stretch(background.rectTransform);

            Item place = Create(KeyName(input, BasisInputKey.Trigger, "placement.key.leftClick"), "placement.hint.place");
            Item cancel = Create(KeyName(input, BasisInputKey.SecondaryButtonGetState, "placement.key.rightClick"), "placement.hint.cancel");
            _items = !turns ? new[] { place, cancel } : new[]
            {
                place,
                Create(onScreen ? BasisLocalization.Get("placement.key.wheel") : ControllerName(input, BasisInputKey.GripButton) + " + " + ControllerName(input, BasisInputKey.Primary2DAxis), "placement.hint.turn"),
                Create(onScreen ? BasisLocalization.Get("placement.key.middleClick") : StickClickName(input), _tiltAction = "placement.hint.standUpright"),
                cancel,
            };
            _tiltUsable = true;
            Canvas.ForceUpdateCanvases();
            Arrange();
        }

        public static void Hide()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
            }
            _root = null;
            _items = null;
        }

        /// <summary>What the tilt button would do here. In the air it does nothing.</summary>
        public static void SetTilt(bool usable, string actionKey)
        {
            if (_root == null || _items.Length < 4)
            {
                return;
            }
            Item tilt = _items[2];
            if (usable != _tiltUsable)
            {
                _tiltUsable = usable;
                tilt.KeyText.alpha = tilt.Action.alpha = usable ? 1f : IdleAlpha;
            }
            if (usable && actionKey != _tiltAction)
            {
                _tiltAction = actionKey;
                tilt.Action.text = BasisLocalization.Get(actionKey);
                Arrange();
            }
        }

        public static void Tick(BasisInput input)
        {
            if (_root == null)
            {
                return;
            }
            if (_group.alpha < 1f)
            {
                _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, Time.deltaTime / UiLook.FadeIn);
            }
            if (_onScreen || !BasisLocalCameraDriver.HasInstance || BasisLocalCameraDriver.CameraInstance == null)
            {
                return;
            }
            Vector3 eye = BasisLocalCameraDriver.CameraInstance.transform.position;
            Vector3 position = input.RaycastCoord.position + Vector3.up * BasisPlayerInteract.AvatarScaledRange(AboveHand);
            Vector3 away = position - eye;
            if (away.sqrMagnitude > 1e-6f)
            {
                _rootRect.SetPositionAndRotation(position, Quaternion.LookRotation(away, Vector3.up));
            }
            _rootRect.localScale = Vector3.one * BasisPlayerInteract.AvatarScaledRange(WorldScale);
        }

        private static string KeyName(BasisInput input, BasisInputKey key, string onScreenKey)
        {
            return _onScreen ? BasisLocalization.Get(onScreenKey) : ControllerName(input, key);
        }

        private static string ControllerName(BasisInput input, BasisInputKey key)
        {
            return BasisSettingsDefaults.DevGenericInputNames.RawValue ? BasisInputDisplayNames.Generic(key) : BasisInputDisplayNames.Get(input, key);
        }

        /// <summary>Runtimes name the part of the controller, which is the same for pushing and clicking the stick.</summary>
        private static string StickClickName(BasisInput input)
        {
            string click = ControllerName(input, BasisInputKey.Primary2DAxisClick);
            return click == ControllerName(input, BasisInputKey.Primary2DAxis) ? BasisLocalization.Get("placement.key.click", click) : click;
        }

        private static Item Create(string key, string actionKey)
        {
            Image plate = BasisWorldPanelKit.CreateStyledImage("Key", _plate, Vector2.zero, Vector2.zero, BasisWorldPanelKit.StyleButton, new Color(0.31f, 0.32f, 0.32f, 1f));
            plate.pixelsPerUnitMultiplier = SpriteRadius / KeyRadius;
            TextMeshProUGUI keyText = CreateText(plate.rectTransform, key);
            keyText.alignment = TextAlignmentOptions.Center;
            BasisWorldPanelKit.Stretch(keyText.rectTransform);
            return new Item(plate.rectTransform, keyText, CreateText(_plate, BasisLocalization.Get(actionKey)));
        }

        private static TextMeshProUGUI CreateText(Transform parent, string text)
        {
            TextMeshProUGUI label = BasisWorldPanelKit.CreateLabel(parent, Vector2.zero, Vector2.zero, BasisWorldPanelKit.StyleButtonLabel, TextAlignmentOptions.Left);
            label.enableAutoSizing = false;
            label.fontSize = FontSize;
            label.overflowMode = TextOverflowModes.Overflow;
            label.text = text;
            return label;
        }

        private static float KeyWidth(in Item item) => Mathf.Max(item.KeyText.GetPreferredValues().x + KeyInset * 2f, LineHeight);

        /// <summary>One line on a screen that has the room, otherwise one under the other.</summary>
        private static void Arrange()
        {
            float widestKey = 0f, widestAction = 0f, line = -ItemGap;
            foreach (Item item in _items)
            {
                float key = KeyWidth(item), action = item.Action.GetPreferredValues().x;
                widestKey = Mathf.Max(widestKey, key);
                widestAction = Mathf.Max(widestAction, action);
                line += key + KeyGap + action + ItemGap;
            }

            float endPadding = Padding + KeyInset * 0.5f;
            bool inLine = _onScreen && line + Padding + endPadding <= _rootRect.rect.width - SideMargin * 2f;
            float left = Padding, top = -Padding;
            foreach (Item item in _items)
            {
                float key = inLine ? KeyWidth(item) : widestKey, action = item.Action.GetPreferredValues().x;
                Seat(item.Key, left, top, key);
                Seat(item.Action.rectTransform, left + key + KeyGap, top, action);
                if (inLine)
                {
                    left += key + KeyGap + action + ItemGap;
                }
                else
                {
                    top -= LineHeight + LineGap;
                }
            }
            float width = inLine ? line : widestKey + KeyGap + widestAction;
            float height = inLine ? LineHeight : _items.Length * (LineHeight + LineGap) - LineGap;
            _plate.sizeDelta = new Vector2(width + Padding + endPadding, height + Padding * 2f);
        }

        private static void Seat(RectTransform rect, float left, float top, float width)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, top);
            rect.sizeDelta = new Vector2(width, LineHeight);
        }
    }
}
