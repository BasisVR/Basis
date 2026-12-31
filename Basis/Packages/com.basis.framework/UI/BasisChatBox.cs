using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Network.Core;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// The desktop chat box: one text field in the bottom left of the screen, open only while a message is typed.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisChatBox
    {
        private const float ReferenceHeight = 1080f;
        private const float Margin = 32f;
        private const float BoxWidth = 620f;
        private const float MinBoxWidth = 280f;
        private const float BoxHeight = 52f;
        private const int MaxLines = 5;
        private const float TextInset = 20f;
        private const float CounterWidth = 90f;
        private const float FontSize = 22f;
        private const float FadeSeconds = 0.1f;
        private const float NoticeSeconds = 2.5f;
        private const int CounterThreshold = 56;
        private const int SortingOrder = 100;

        public static bool IsOpen { get; private set; }

        private static GameObject root;
        private static RectTransform rootRect;
        private static RectTransform box;
        private static CanvasGroup group;
        private static TMP_InputField field;
        private static TextMeshProUGUI placeholder;
        private static TextMeshProUGUI counter;
        private static BaseEventData keyEvent;

        private static string draft = string.Empty;
        private static bool shown;
        private static bool activating;
        private static float lineHeight;
        private static float noticeUntil;

        /// <summary>False where typing needs the virtual keyboard, which this box has no room for.</summary>
        public static bool TryOpen()
        {
            BasisInputModuleHandler handler = BasisInputModuleHandler.Instance;
            if (handler == null || handler.KeyboardRequired() || EventSystem.current == null)
            {
                return false;
            }

            if (IsOpen)
            {
                return true;
            }

            if (root == null)
            {
                Create();
            }

            if (TryGetBlockedReason(out string reasonKey))
            {
                ShowNotice(reasonKey);
                return true;
            }

            IsOpen = true;
            Show(draft, "ui.textField.placeholder");
            field.MoveTextEnd(false);
            Focus();
            BasisNetworkHandleChatTyping.SendTypingState(!string.IsNullOrEmpty(draft));
            return true;
        }

        public static void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            draft = field.text;
            noticeUntil = 0f;
            BasisNetworkHandleChatTyping.SendTypingState(false);
            field.DeactivateInputField();
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem != null && eventSystem.currentSelectedGameObject == field.gameObject)
            {
                eventSystem.SetSelectedGameObject(null);
            }
        }

        /// <summary>Runs before the input module reads the selection, so the typing locks never flicker.</summary>
        internal static void Simulate()
        {
            if (!shown)
            {
                return;
            }

            if (root == null)
            {
                shown = false;
                IsOpen = false;
                return;
            }

            if (IsOpen)
            {
                SimulateTyping();
            }

            bool visible = IsOpen || Time.unscaledTime < noticeUntil;
            group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
            if (!visible && group.alpha <= 0f)
            {
                shown = false;
                root.SetActive(false);
                return;
            }
            LayoutHorizontal();
        }

        private static void SimulateTyping()
        {
            if (BasisInputModuleHandler.Instance.KeyboardRequired())
            {
                Close();
                return;
            }

            if (TryGetBlockedReason(out string reasonKey))
            {
                Close();
                ShowNotice(reasonKey);
                return;
            }

            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected != null && selected != field.gameObject)
            {
                Close();
                return;
            }

            if (field.isFocused)
            {
                activating = false;
                // The raycast process only forwards keys while a pointer is on a menu.
                keyEvent.Reset();
                field.OnUpdateSelected(keyEvent);
                if (!IsOpen)
                {
                    return;
                }
            }

            if (!field.isFocused)
            {
                if (field.wasCanceled && !activating)
                {
                    Close();
                    return;
                }
                Focus();
            }
        }

        private static void Focus()
        {
            activating = true;
            EventSystem.current.SetSelectedGameObject(field.gameObject);
            field.ActivateInputField();
        }

        private static bool TryGetBlockedReason(out string reasonKey)
        {
            if (BasisSettingsDefaults.ChatDisabled.RawValue)
            {
                reasonKey = "menu.individualPlayer.chatHistory.disabled";
            }
            else if (!BasisNetworkConnection.LocalPlayerIsConnected || BasisNetworkConnection.LocalPlayerPeer == null)
            {
                reasonKey = "library.disabled.notConnected";
            }
            else if (BasisNetworkModeration.LocalPlayerTextMutedByModerator)
            {
                reasonKey = "settings.chat.message.mutedByModerator";
            }
            else if (BasisNetworkHandleChat.LockedByServer)
            {
                reasonKey = "settings.chat.message.lockedByServer";
            }
            else
            {
                reasonKey = null;
            }
            return reasonKey != null;
        }

        private static void ShowNotice(string reasonKey)
        {
            noticeUntil = Time.unscaledTime + NoticeSeconds;
            Show(string.Empty, reasonKey);
        }

        private static void Show(string text, string placeholderKey)
        {
            if (!shown)
            {
                shown = true;
                group.alpha = 0f;
                root.SetActive(true);
            }
            placeholder.text = BasisLocalization.Get(placeholderKey);
            field.SetTextWithoutNotify(text);
            LayoutHorizontal();
            Refresh(text);
        }

        private static void OnSubmit(string message)
        {
            if (!IsOpen)
            {
                return;
            }

            Close();
            draft = string.Empty;
            if (!string.IsNullOrWhiteSpace(message))
            {
                BasisNetworkHandleChat.SendChatMessage(message);
            }
        }

        private static void OnValueChanged(string message)
        {
            BasisNetworkHandleChatTyping.SendTypingState(!string.IsNullOrEmpty(message));
            Refresh(message);
        }

        private static char OnValidateInput(string text, int index, char added)
        {
            return added == '\n' || added == '\r' || added == '\t' || added == '\v' ? ' ' : added;
        }

        private static void OnMenuOpenStateChanged(bool open)
        {
            if (open)
            {
                Close();
            }
        }

        private static void Refresh(string text)
        {
            int length = text.Length;
            bool nearLimit = length >= BasisChatSanitizer.MaxMessageCharacters - CounterThreshold;
            counter.enabled = nearLimit;
            if (nearLimit)
            {
                counter.SetText("{0}/{1}", length, BasisChatSanitizer.MaxMessageCharacters);
            }

            TMP_Text label = length == 0 ? placeholder : field.textComponent;
            float width = box.sizeDelta.x - TextInset - CounterWidth;
            float textHeight = label.GetPreferredValues(length == 0 ? placeholder.text : text, width, float.PositiveInfinity).y;
            float height = BoxHeight + Mathf.Clamp(textHeight - lineHeight, 0f, (MaxLines - 1) * lineHeight);
            box.sizeDelta = new Vector2(box.sizeDelta.x, height);
        }

        private static void LayoutHorizontal()
        {
            float screenWidth = rootRect.rect.width;
            float left = Margin;
            if (BasisLocalCameraDriver.HasInstance
                && BasisLocalCameraDriver.Instance.avatarPreviewDriver.TryGetViewportRect(out Rect preview)
                && preview.yMin * ReferenceHeight < Margin + BoxHeight
                && preview.xMin * screenWidth < Margin + BoxWidth)
            {
                float beside = preview.xMax * screenWidth + Margin * 0.5f;
                if (beside > left && screenWidth - beside - Margin >= MinBoxWidth)
                {
                    left = beside;
                }
            }

            float width = Mathf.Min(BoxWidth, screenWidth - left - Margin);
            if (box.anchoredPosition.x == left && box.sizeDelta.x == width)
            {
                return;
            }

            box.anchoredPosition = new Vector2(left, Margin);
            box.sizeDelta = new Vector2(width, box.sizeDelta.y);
            Refresh(field.text);
        }

        private static void Create()
        {
            root = new GameObject("Chat Box", typeof(RectTransform));
            root.layer = LayerMask.NameToLayer("UI");
            root.SetActive(false);
            Object.DontDestroyOnLoad(root);
            rootRect = (RectTransform)root.transform;

            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceHeight * 16f / 9f, ReferenceHeight);
            scaler.matchWidthOrHeight = 1f;
            group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            box = BasisWorldPanelKit.CreateRect("Box", rootRect, new Vector2(Margin, Margin), new Vector2(BoxWidth, BoxHeight));
            box.anchorMin = box.anchorMax = box.pivot = Vector2.zero;
            box.anchoredPosition = new Vector2(Margin, Margin);

            Image edge = BasisWorldPanelKit.CreateStyledImage("Edge", box, Vector2.zero, Vector2.zero, BasisWorldPanelKit.StyleEdge, new Color(0f, 0f, 0f, 0.15f));
            edge.pixelsPerUnitMultiplier = 256f / BoxHeight;
            BasisWorldPanelKit.Stretch(edge.rectTransform, -2f);
            Image background = BasisWorldPanelKit.CreateStyledImage("Background", box, Vector2.zero, Vector2.zero, BasisWorldPanelKit.StyleTrack, new Color(0.09f, 0.09f, 0.11f, 1f));
            background.pixelsPerUnitMultiplier = 256f / BoxHeight;
            BasisWorldPanelKit.Stretch(background.rectTransform);

            // The input field draws a stale caret when its text area is resized, so that stays at full height and only the background grows.
            RectTransform viewport = BasisWorldPanelKit.CreateRect("Text Area", box, Vector2.zero, Vector2.zero);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.right;
            viewport.gameObject.AddComponent<RectMask2D>();

            placeholder = CreateText("Placeholder", viewport, BasisWorldPanelKit.StyleSubtitle);
            TextMeshProUGUI text = CreateText("Text", viewport, BasisWorldPanelKit.StyleButtonLabel);

            counter = CreateText("Counter", box, BasisWorldPanelKit.StyleSubtitle);
            counter.fontSize = FontSize * 0.7f;
            counter.alignment = TextAlignmentOptions.BottomRight;
            counter.rectTransform.offsetMax = new Vector2(-TextInset, 0f);
            counter.rectTransform.offsetMin = new Vector2(0f, 16f);

            field = box.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = viewport;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.targetGraphic = background;
            field.transition = Selectable.Transition.None;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            field.contentType = TMP_InputField.ContentType.Standard;
            field.lineType = TMP_InputField.LineType.MultiLineSubmit;
            field.richText = false;
            field.characterLimit = BasisChatSanitizer.MaxMessageCharacters;
            field.onFocusSelectAll = false;
            field.restoreOriginalTextOnEscape = false;
            field.customCaretColor = true;
            field.caretColor = Color.white;
            field.caretWidth = 2;
            field.onValidateInput = OnValidateInput;
            field.onSubmit.AddListener(OnSubmit);
            field.onValueChanged.AddListener(OnValueChanged);

            keyEvent = new BaseEventData(EventSystem.current);
            BasisMainMenu.OpenStateChanged -= OnMenuOpenStateChanged;
            BasisMainMenu.OpenStateChanged += OnMenuOpenStateChanged;

            // Text only measures at canvas scale once it has been active.
            root.SetActive(true);
            lineHeight = text.GetPreferredValues("A").y;
            float padding = (BoxHeight - lineHeight) * 0.5f;
            viewport.offsetMin = new Vector2(TextInset, padding);
            viewport.offsetMax = new Vector2(-CounterWidth, padding + MaxLines * lineHeight);
        }

        private static TextMeshProUGUI CreateText(string name, Transform parent, string styleId)
        {
            TextMeshProUGUI label = BasisWorldPanelKit.CreateLabel(parent, Vector2.zero, Vector2.zero, styleId, TextAlignmentOptions.BottomLeft);
            label.name = name;
            label.enableAutoSizing = false;
            label.fontSize = FontSize;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            BasisWorldPanelKit.Stretch(label.rectTransform);
            return label;
        }
    }
}
