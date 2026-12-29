using Basis.BasisUI.Styling;
using Basis.BasisUI;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

public static partial class SettingsProviderKeyboardBindings
{
    private const int CategoryMovement = 0, CategoryVertical = 1, CategoryActions = 2, CategoryCamera = 3, CategoryMenu = 4, CategoryMode = 5;
    private const float KeyUnit = 52f, KeyInset = 2.5f, FunctionRowGap = 10f, ClusterGap = 0.5f, LegendGap = 14f, LegendHeight = 30f;
    private static readonly Color UnboundKeyColor = new Color(0.17f, 0.16f, 0.23f, 0.92f);
    private static readonly Color ListeningKeyColor = new Color(1f, 1f, 1f, 1f);
    private static Color ListeningFlashColor => UiColors.Or(UiPaletteStyle.CautionColor, new Color(1f, 0.78f, 0.2f, 1f));
    private static readonly Color ListeningBannerColor = new Color(0.12f, 0.1f, 0.2f, 0.96f);
    private const float ListeningFlashRate = 3f, ListeningScale = 1.18f, IdleKeyFade = 0.35f;
    private static readonly Color KeyUnderlineColor = new Color(0.62f, 0.61f, 0.68f, 0.55f);
    private static Color ChangedDotColor => PanelChangedMarker.BarColor;
    private static readonly Color[] CategoryColors =
    {
        new Color(0.36f, 0.56f, 0.98f, 1f),
        new Color(0.30f, 0.72f, 0.92f, 1f),
        new Color(0.55f, 0.43f, 0.98f, 1f),
        new Color(0.28f, 0.74f, 0.62f, 1f),
        new Color(0.94f, 0.66f, 0.30f, 1f),
        new Color(0.90f, 0.42f, 0.55f, 1f),
    };
    private static readonly string[] CategoryTitleKeys =
    {
        "settings.controls.keyboard.map.movement",
        "settings.controls.keyboard.verticalMovement",
        "settings.controls.keyboard.actions",
        "settings.controls.keyboard.camera",
        "settings.controls.keyboard.menu",
        "settings.controls.keyboard.modeSwitching",
    };

    private readonly struct KeySpec
    {
        public readonly string Control, Label;
        public readonly float X, Y, Width;
        public KeySpec(string control, string label, float x, float y, float width)
        {
            Control = control;
            Label = label;
            X = x;
            Y = y;
            Width = width;
        }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    private static readonly List<KeySpec> KeyLayout = BuildKeyLayout();

    private static List<KeySpec> BuildKeyLayout()
    {
        List<KeySpec> keys = new List<KeySpec>(110);
        float x = 0f;
        void Row(float y, params (string control, string label, float width)[] row)
        {
            x = 0f;
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i].control != null)
                {
                    keys.Add(new KeySpec(row[i].control, row[i].label, x, y, row[i].width));
                }
                x += row[i].width;
            }
        }
        Row(0f, ("escape", "Esc", 1f), (null, null, 1f), ("f1", "F1", 1f), ("f2", "F2", 1f), ("f3", "F3", 1f), ("f4", "F4", 1f), (null, null, 0.5f), ("f5", "F5", 1f), ("f6", "F6", 1f), ("f7", "F7", 1f), ("f8", "F8", 1f), (null, null, 0.5f), ("f9", "F9", 1f), ("f10", "F10", 1f), ("f11", "F11", 1f), ("f12", "F12", 1f));
        float top = 1f + FunctionRowGap / KeyUnit;
        Row(top, ("backquote", "`", 1f), ("digit1", "1", 1f), ("digit2", "2", 1f), ("digit3", "3", 1f), ("digit4", "4", 1f), ("digit5", "5", 1f), ("digit6", "6", 1f), ("digit7", "7", 1f), ("digit8", "8", 1f), ("digit9", "9", 1f), ("digit0", "0", 1f), ("minus", "-", 1f), ("equals", "=", 1f), ("backspace", "Bksp", 2f));
        Row(top + 1f, ("tab", "Tab", 1.5f), ("q", "Q", 1f), ("w", "W", 1f), ("e", "E", 1f), ("r", "R", 1f), ("t", "T", 1f), ("y", "Y", 1f), ("u", "U", 1f), ("i", "I", 1f), ("o", "O", 1f), ("p", "P", 1f), ("leftBracket", "[", 1f), ("rightBracket", "]", 1f), ("backslash", "\\", 1.5f));
        Row(top + 2f, ("capsLock", "Caps", 1.75f), ("a", "A", 1f), ("s", "S", 1f), ("d", "D", 1f), ("f", "F", 1f), ("g", "G", 1f), ("h", "H", 1f), ("j", "J", 1f), ("k", "K", 1f), ("l", "L", 1f), ("semicolon", ";", 1f), ("quote", "'", 1f), ("enter", "Enter", 2.25f));
        Row(top + 3f, ("leftShift", "Shift", 2.25f), ("z", "Z", 1f), ("x", "X", 1f), ("c", "C", 1f), ("v", "V", 1f), ("b", "B", 1f), ("n", "N", 1f), ("m", "M", 1f), ("comma", ",", 1f), ("period", ".", 1f), ("slash", "/", 1f), ("rightShift", "Shift", 2.75f));
        Row(top + 4f, ("leftCtrl", "Ctrl", 1.25f), ("leftMeta", "Win", 1.25f), ("leftAlt", "Alt", 1.25f), ("space", "Space", 6.25f), ("rightAlt", "Alt", 1.25f), ("rightMeta", "Win", 1.25f), ("contextMenu", "Menu", 1.25f), ("rightCtrl", "Ctrl", 1.25f));
        float cluster = 15f + ClusterGap;
        keys.Add(new KeySpec("printScreen", "PrtSc", cluster, 0f, 1f));
        keys.Add(new KeySpec("scrollLock", "ScrLk", cluster + 1f, 0f, 1f));
        keys.Add(new KeySpec("pause", "Pause", cluster + 2f, 0f, 1f));
        keys.Add(new KeySpec("insert", "Ins", cluster, top, 1f));
        keys.Add(new KeySpec("home", "Home", cluster + 1f, top, 1f));
        keys.Add(new KeySpec("pageUp", "PgUp", cluster + 2f, top, 1f));
        keys.Add(new KeySpec("delete", "Del", cluster, top + 1f, 1f));
        keys.Add(new KeySpec("end", "End", cluster + 1f, top + 1f, 1f));
        keys.Add(new KeySpec("pageDown", "PgDn", cluster + 2f, top + 1f, 1f));
        keys.Add(new KeySpec("upArrow", "↑", cluster + 1f, top + 3f, 1f));
        keys.Add(new KeySpec("leftArrow", "←", cluster, top + 4f, 1f));
        keys.Add(new KeySpec("downArrow", "↓", cluster + 1f, top + 4f, 1f));
        keys.Add(new KeySpec("rightArrow", "→", cluster + 2f, top + 4f, 1f));
        return keys;
    }

    private static float BoardWidth => (15f + ClusterGap + 3f) * KeyUnit;
    private static float BoardHeight => 6f * KeyUnit + FunctionRowGap;

    private static string ControlNameFromPath(string path)
    {
        const string prefix = "<Keyboard>/";
        if (string.IsNullOrEmpty(path) || !path.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return path.Substring(prefix.Length);
    }

    private static void RebuildUpward(RectTransform changed)
    {
        if (changed == null)
        {
            return;
        }
        ScrollRect scroll = changed.GetComponentInParent<ScrollRect>();
        RectTransform stop = scroll != null ? scroll.content : null;
        RectTransform start = changed.gameObject.activeInHierarchy ? changed : changed.parent as RectTransform;
        PanelElementDescriptor.RebuildLayoutChain(start, stop);
    }

    private static KeyboardMapView CreateKeyboardMap(PanelElementDescriptor section)
    {
        GameObject root = new GameObject("Keyboard Map", typeof(RectTransform));
        root.layer = section.gameObject.layer;
        RectTransform rootRect = (RectTransform)root.transform;
        rootRect.SetParent(section.ContentParent, false);
        rootRect.anchorMin = new Vector2(0f, 1f);
        rootRect.anchorMax = new Vector2(1f, 1f);
        rootRect.pivot = new Vector2(0.5f, 1f);
        LayoutElement layout = root.AddComponent<LayoutElement>();
        KeyboardMapView view = root.AddComponent<KeyboardMapView>();
        view.Build(section, layout);
        return view;
    }

    private sealed class KeyboardMapView : MonoBehaviour
    {
        private readonly Dictionary<string, KeyboardMapKey> keys = new Dictionary<string, KeyboardMapKey>(System.StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<BindingRow>> rowsByKey = new Dictionary<string, List<BindingRow>>(System.StringComparer.OrdinalIgnoreCase);
        private readonly List<GameObject> legendItems = new List<GameObject>();
        private readonly Dictionary<PanelElementDescriptor, bool> groupsShown = new Dictionary<PanelElementDescriptor, bool>();
        private PanelElementDescriptor owner;
        private RectTransform banner;
        private Image bannerBackground;
        private TextMeshProUGUI bannerText;
        private bool bannerShown;
        private RectTransform board, legend;
        private LayoutElement layout;
        private RebindSession session;
        private Sprite sprite;
        private Material material;
        private TMP_FontAsset font;
        private Material fontMaterial;
        private float lastWidth = -1f;

        public void Build(PanelElementDescriptor section, LayoutElement layoutElement)
        {
            owner = section;
            layout = layoutElement;
            Image reference = section.GetComponentInChildren<Image>(true);
            if (reference != null)
            {
                sprite = reference.sprite;
                material = reference.material;
            }
            TextMeshProUGUI referenceText = section.GetComponentInChildren<TextMeshProUGUI>(true);
            if (referenceText != null)
            {
                font = referenceText.font;
                fontMaterial = referenceText.fontSharedMaterial;
            }
            board = NewRect("Board", (RectTransform)transform);
            board.anchorMin = board.anchorMax = new Vector2(0.5f, 1f);
            board.pivot = new Vector2(0.5f, 1f);
            board.sizeDelta = new Vector2(BoardWidth, BoardHeight);
            Keyboard keyboard = Keyboard.current;
            List<KeySpec> specs = KeyLayout;
            for (int i = 0; i < specs.Count; i++)
            {
                KeySpec spec = specs[i];
                string label = spec.Label;
                if (keyboard != null && label.Length == 1 && char.IsLetter(label[0]))
                {
                    KeyControl control = keyboard.TryGetChildControl<KeyControl>(spec.Control);
                    if (control != null && !string.IsNullOrEmpty(control.displayName) && control.displayName.Length <= 2)
                    {
                        label = control.displayName.ToUpperInvariant();
                    }
                }
                keys[spec.Control] = CreateKey(spec, label);
            }
            legend = NewRect("Legend", (RectTransform)transform);
            legend.anchorMin = legend.anchorMax = new Vector2(0.5f, 1f);
            legend.pivot = new Vector2(0.5f, 1f);
            legend.sizeDelta = new Vector2(BoardWidth, LegendHeight);
            HorizontalLayoutGroup row = legend.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 22f;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            for (int i = 0; i < CategoryColors.Length; i++)
            {
                legendItems.Add(CreateLegendItem(i));
            }
            banner = NewRect("Listening", (RectTransform)transform);
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 1f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.sizeDelta = new Vector2(BoardWidth, LegendHeight + 8f);
            bannerBackground = banner.gameObject.AddComponent<Image>();
            StyleImage(bannerBackground, 3f);
            bannerBackground.raycastTarget = false;
            bannerBackground.color = ListeningBannerColor;
            bannerText = NewText("Text", banner, string.Empty, 20f, FontStyles.Bold);
            RectTransform bannerTextRect = bannerText.rectTransform;
            bannerTextRect.anchorMin = Vector2.zero;
            bannerTextRect.anchorMax = Vector2.one;
            bannerTextRect.offsetMin = new Vector2(12f, 0f);
            bannerTextRect.offsetMax = new Vector2(-12f, 0f);
            bannerText.enableAutoSizing = true;
            bannerText.fontSizeMin = 14f;
            bannerText.fontSizeMax = 20f;
            banner.gameObject.SetActive(false);
            ApplyScale();
        }

        public void Bind(RebindSession rebindSession)
        {
            session = rebindSession;
            session.GuardHost = gameObject;
            session.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (session != null)
            {
                session.Changed -= Refresh;
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            if (board != null && !Mathf.Approximately(((RectTransform)transform).rect.width, lastWidth))
            {
                ApplyScale();
            }
        }

        public static float Flash()
        {
            return Mathf.PingPong(Time.unscaledTime * ListeningFlashRate * 2f, 1f);
        }

        private void Update()
        {
            if (bannerShown)
            {
                float flash = Flash();
                bannerText.color = Color.Lerp(ListeningKeyColor, ListeningFlashColor, flash);
                bannerBackground.color = Color.Lerp(ListeningBannerColor, new Color(0.3f, 0.22f, 0.5f, 0.96f), flash);
            }
        }

        private void ApplyScale()
        {
            RectTransform rect = (RectTransform)transform;
            lastWidth = rect.rect.width;
            float scale = lastWidth > 1f ? Mathf.Min(1f, lastWidth / BoardWidth) : 1f;
            board.localScale = new Vector3(scale, scale, 1f);
            board.anchoredPosition = Vector2.zero;
            legend.localScale = board.localScale;
            legend.anchoredPosition = new Vector2(0f, -(BoardHeight + LegendGap) * scale);
            banner.localScale = board.localScale;
            banner.anchoredPosition = new Vector2(0f, -(BoardHeight + LegendGap - 4f) * scale);
            float height = (BoardHeight + LegendGap + LegendHeight) * scale;
            layout.minHeight = height;
            layout.preferredHeight = height;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
        }

        public void Refresh()
        {
            if (this == null || session == null)
            {
                return;
            }
            foreach (List<BindingRow> list in rowsByKey.Values)
            {
                list.Clear();
            }
            bool[] used = new bool[CategoryColors.Length];
            for (int i = 0; i < session.Rows.Count; i++)
            {
                BindingRow row = session.Rows[i];
                string control = ControlNameFromPath(row.Action.bindings[row.Index].effectivePath);
                if (control == null)
                {
                    continue;
                }
                if (!rowsByKey.TryGetValue(control, out List<BindingRow> list))
                {
                    list = new List<BindingRow>(2);
                    rowsByKey[control] = list;
                }
                list.Add(row);
                if (row.Category >= 0 && row.Category < used.Length)
                {
                    used[row.Category] = true;
                }
            }
            foreach (KeyValuePair<string, KeyboardMapKey> pair in keys)
            {
                rowsByKey.TryGetValue(pair.Key, out List<BindingRow> list);
                pair.Value.Show(list, session.Active);
            }
            bannerShown = session.Active != null;
            if (bannerShown)
            {
                bannerText.SetText(BasisLocalization.Get("settings.controls.keyboard.map.listening", session.Active.Label));
            }
            banner.gameObject.SetActive(bannerShown);
            legend.gameObject.SetActive(!bannerShown);
            for (int i = 0; i < legendItems.Count; i++)
            {
                legendItems[i].SetActive(used[i]);
            }
            UpdateListRows();
        }

        private void UpdateListRows()
        {
            bool changed = false;
            groupsShown.Clear();
            for (int i = 0; i < session.Rows.Count; i++)
            {
                BindingRow row = session.Rows[i];
                if (row.IsGone)
                {
                    continue;
                }
                string control = ControlNameFromPath(row.Action.bindings[row.Index].effectivePath);
                List<BindingRow> list = control != null && keys.ContainsKey(control) ? RowsFor(control) : null;
                bool onMap = list != null && list.Count > 0 && list[0] == row;
                bool visible = !onMap || row.Note != null;
                GameObject rowObject = row.Button.gameObject;
                if (rowObject.activeSelf != visible)
                {
                    rowObject.SetActive(visible);
                    changed = true;
                }
                if (row.Group != null)
                {
                    groupsShown.TryGetValue(row.Group, out bool shown);
                    groupsShown[row.Group] = shown || visible;
                }
            }
            foreach (KeyValuePair<PanelElementDescriptor, bool> pair in groupsShown)
            {
                if (pair.Key != null && pair.Key.gameObject.activeSelf != pair.Value)
                {
                    pair.Key.gameObject.SetActive(pair.Value);
                    changed = true;
                }
            }
            if (changed && owner != null && !owner.IsReleased)
            {
                RebuildUpward(owner.ContentParent);
            }
        }

        public List<BindingRow> RowsFor(string control)
        {
            rowsByKey.TryGetValue(control, out List<BindingRow> list);
            return list;
        }

        public void Click(string control)
        {
            List<BindingRow> list = RowsFor(control);
            if (session == null || list == null || list.Count == 0)
            {
                return;
            }
            BindingRow target = list[0];
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == session.Active)
                {
                    target = list[i];
                    break;
                }
            }
            StartRebind(target, session);
        }

        private KeyboardMapKey CreateKey(KeySpec spec, string label)
        {
            RectTransform rect = NewRect(spec.Control, board);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(spec.X * KeyUnit + KeyInset, -(spec.Y * KeyUnit + KeyInset));
            rect.sizeDelta = new Vector2(spec.Width * KeyUnit - KeyInset * 2f, KeyUnit - KeyInset * 2f);
            Image background = rect.gameObject.AddComponent<Image>();
            StyleImage(background, 5f);
            background.color = UnboundKeyColor;
            RectTransform underlineRect = NewRect("Underline", rect);
            underlineRect.anchorMin = new Vector2(0f, 0f);
            underlineRect.anchorMax = new Vector2(1f, 0f);
            underlineRect.pivot = new Vector2(0.5f, 1f);
            underlineRect.sizeDelta = new Vector2(-12f, 4f);
            underlineRect.anchoredPosition = new Vector2(0f, 1.5f);
            Image underline = underlineRect.gameObject.AddComponent<Image>();
            StyleImage(underline, 13f);
            underline.raycastTarget = false;
            underline.color = KeyUnderlineColor;
            TextMeshProUGUI keyText = NewText("Key", rect, label, 15f, FontStyles.Bold);
            RectTransform keyRect = keyText.rectTransform;
            keyRect.anchorMin = new Vector2(0f, 0.5f);
            keyRect.anchorMax = new Vector2(1f, 1f);
            keyRect.offsetMin = new Vector2(3f, 0f);
            keyRect.offsetMax = new Vector2(-3f, -2f);
            TextMeshProUGUI actionText = NewText("Action", rect, string.Empty, 10f, FontStyles.Normal);
            actionText.enableAutoSizing = true;
            actionText.fontSizeMin = 9f;
            actionText.fontSizeMax = 13f;
            actionText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform actionRect = actionText.rectTransform;
            actionRect.anchorMin = new Vector2(0f, 0f);
            actionRect.anchorMax = new Vector2(1f, 0.54f);
            actionRect.offsetMin = new Vector2(2f, 2f);
            actionRect.offsetMax = new Vector2(-2f, 0f);
            RectTransform dotRect = NewRect("Changed", rect);
            dotRect.anchorMin = dotRect.anchorMax = new Vector2(1f, 1f);
            dotRect.pivot = new Vector2(1f, 1f);
            dotRect.sizeDelta = new Vector2(8f, 8f);
            dotRect.anchoredPosition = new Vector2(-4f, -4f);
            Image dot = dotRect.gameObject.AddComponent<Image>();
            StyleImage(dot, 1f);
            dot.raycastTarget = false;
            dot.color = ChangedDotColor;
            dot.gameObject.SetActive(false);
            KeyboardMapKey key = rect.gameObject.AddComponent<KeyboardMapKey>();
            key.Setup(this, spec.Control, label, background, keyText, actionText, dot);
            key.SetUnderline(underline);
            key.Place(rect.anchoredPosition);
            return key;
        }

        private GameObject CreateLegendItem(int category)
        {
            RectTransform item = NewRect("Legend " + category, legend);
            HorizontalLayoutGroup row = item.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            RectTransform chip = NewRect("Chip", item);
            Image chipImage = chip.gameObject.AddComponent<Image>();
            StyleImage(chipImage, 4f);
            chipImage.raycastTarget = false;
            chipImage.color = CategoryColors[category];
            LayoutElement chipLayout = chip.gameObject.AddComponent<LayoutElement>();
            chipLayout.preferredWidth = chipLayout.minWidth = 18f;
            chipLayout.preferredHeight = chipLayout.minHeight = 18f;
            TextMeshProUGUI text = NewText("Label", item, BasisLocalization.Get(CategoryTitleKeys[category]), 17f, FontStyles.Normal);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            return item.gameObject;
        }

        private void StyleImage(Image image, float pixelsPerUnit)
        {
            if (material != null)
            {
                image.material = material;
            }
            if (sprite != null)
            {
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = pixelsPerUnit;
                Basis.BasisUI.Styling.UiShape.Dress(image);
            }
        }

        private TextMeshProUGUI NewText(string name, RectTransform parent, string text, float size, FontStyles style)
        {
            RectTransform rect = NewRect(name, parent);
            TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
            {
                label.font = font;
                label.fontSharedMaterial = fontMaterial;
            }
            label.raycastTarget = false;
            label.richText = false;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.SetText(text);
            return label;
        }

        private static RectTransform NewRect(string name, RectTransform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }
    }

    private sealed class KeyboardMapKey : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private KeyboardMapView view;
        private string control, keyLabel;
        private Image background, changedDot;
        private TextMeshProUGUI keyText, actionText;
        private Color restColor;
        private Image underline;

        public void SetUnderline(Image image)
        {
            underline = image;
        }
        private bool hovered, listening, faded;
        private RectTransform rect;
        private readonly StringBuilder builder = new StringBuilder(32);

        public void Setup(KeyboardMapView owner, string controlName, string label, Image backgroundImage, TextMeshProUGUI key, TextMeshProUGUI action, Image dot)
        {
            view = owner;
            control = controlName;
            keyLabel = label;
            background = backgroundImage;
            keyText = key;
            actionText = action;
            changedDot = dot;
            restColor = UnboundKeyColor;
            rect = (RectTransform)transform;
        }

        public void Show(List<BindingRow> rows, BindingRow active)
        {
            bool bound = rows != null && rows.Count > 0;
            listening = false;
            bool changed = false;
            builder.Clear();
            if (bound)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(", ");
                    }
                    builder.Append(rows[i].Label);
                    listening |= rows[i] == active;
                    changed |= rows[i].IsOverridden;
                }
                int category = Mathf.Clamp(rows[0].Category, 0, CategoryColors.Length - 1);
                restColor = CategoryColors[category];
            }
            else
            {
                restColor = UnboundKeyColor;
            }
            faded = active != null && !listening;
            actionText.SetText(listening ? BasisLocalization.Get("settings.controls.keyboard.pressKey") : builder.ToString());
            Color textColor = listening ? new Color(0.1f, 0.1f, 0.15f, 1f) : (bound ? Color.white : new Color(1f, 1f, 1f, 0.45f));
            if (faded)
            {
                textColor.a *= IdleKeyFade;
            }
            keyText.color = textColor;
            actionText.color = textColor;
            changedDot.gameObject.SetActive(changed && !listening);
            rect.localScale = listening ? new Vector3(ListeningScale, ListeningScale, 1f) : Vector3.one;
            rect.pivot = listening ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
            Vector2 size = rect.sizeDelta;
            rect.anchoredPosition = listening ? restPosition + new Vector2(size.x * 0.5f, -size.y * 0.5f) : restPosition;
            if (listening)
            {
                rect.SetAsLastSibling();
            }
            Paint();
        }

        private Vector2 restPosition;

        public void Place(Vector2 position)
        {
            restPosition = position;
        }

        private void Update()
        {
            if (listening)
            {
                Paint();
            }
        }

        private void Paint()
        {
            Color color = listening ? Color.Lerp(ListeningKeyColor, ListeningFlashColor, KeyboardMapView.Flash()) : restColor;
            if (hovered && !listening)
            {
                color = Color.Lerp(color, Color.white, 0.25f);
            }
            if (faded)
            {
                color.a *= IdleKeyFade;
            }
            background.color = color;
            if (underline != null)
            {
                Color line = KeyUnderlineColor;
                if (faded)
                {
                    line.a *= IdleKeyFade;
                }
                underline.color = line;
            }
        }

        private string Tooltip()
        {
            List<BindingRow> rows = view.RowsFor(control);
            if (rows == null || rows.Count == 0)
            {
                return BasisLocalization.Get("settings.controls.keyboard.map.key.unbound", keyLabel);
            }
            return BasisLocalization.Get("settings.controls.keyboard.map.key.tooltip", keyLabel, builder.ToString());
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            Paint();
            BasisMainMenu.ShowTooltip(Tooltip(), (RectTransform)transform);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            Paint();
            BasisMainMenu.HideTooltip();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            view.Click(control);
        }

        private void OnDisable()
        {
            if (hovered)
            {
                BasisMainMenu.HideTooltip();
            }
            hovered = false;
        }
    }
}
