using System.Globalization;
using Basis.BasisUI.Styling;
using Basis.Scripts.Drivers;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The two small round labels of the main menu: what the control under the pointer does, right beside that control, and what is
    /// loading. They take no raycasts and are only worked on while one of them is seen.
    /// </summary>
    internal sealed class BasisMenuChips
    {
        /// <summary>What a chip stands beside, which decides on which side of it there is room.</summary>
        internal enum Seat
        {
            Page,
            Bar,
            Row,
        }

        private const int Order = 250;
        private const float Height = 54f, Radius = 27f, Padding = 22f, LinePadding = 13f, TextSize = 24f, WidestText = 760f, WidestLongText = 1000f, UsualLines = 4f;
        private const float Delay = 2f, Hold = 0.08f, Fast = 0.12f, MovesAway = 12f, FarJump = 420f;
        private const float Stiffness = 380f, Damping = 32f, LongestTick = 1f / 30f, LongestStep = 1f / 90f;
        private const float SideGap = 16f, Gap = 8f, RowGap = 4f, BarOverlap = 3f, AreaInset = 8f, SideColumn = 0.3f, NarrowControl = 460f, HeaderHeight = 100f;
        private const float BelowBar = -738f, AboveBar = -498f;
        private const float LoadingWidth = 430f, WidestLoading = 860f, LoadingInset = 24f, LoadingText = 20f, SmallestLoadingText = 14f, TextY = 7f, TrackY = -15f, TrackHeight = 8f, PercentWidth = 70f;
        private const float GlideRate = 10f, UnknownWidth = 0.28f, UnknownSeconds = 2.4f;

        private sealed class Chip
        {
            public GameObject Object;
            public RectTransform Rect;
            public Canvas Canvas;
            public CanvasGroup Group;
            public Image Body;
            public float Alpha;

            public void Show()
            {
                if (!Object.activeSelf)
                {
                    Object.SetActive(true);
                }
                // A nested canvas forgets this while it is inactive.
                Canvas.overrideSorting = true;
                Canvas.sortingOrder = Order;
            }
            public void SetAlpha(float alpha)
            {
                if (Alpha == alpha)
                {
                    return;
                }
                Alpha = alpha;
                Group.alpha = alpha;
                if (alpha <= 0f)
                {
                    Object.SetActive(false);
                }
            }
        }

        [NoAutoStaticsCleanup] private static readonly Vector3[] Corners = new Vector3[4];
        [NoAutoStaticsCleanup] private static readonly string[] Percents = new string[101];

        private readonly RectTransform _root;
        private readonly Material _material;
        private readonly System.Func<bool> _rowBelow;
        private bool _ticking;

        private Chip _tip;
        private TextMeshProUGUI _tipLabel;
        private RectTransform _anchor, _area;
        private Seat _seat;
        private string _text;
        private bool _wanted, _anchored, _seated;
        private float _wait, _hold;
        private Vector2 _seatedAt, _tipPlace, _tipSpeed, _tipSize, _tipGrowth, _tipGoalSize;

        private Chip _load;
        private TextMeshProUGUI _loadLabel, _loadPercent;
        private RectTransform _fill;
        private Image _fillImage;
        private bool _loads, _unknown;
        private float _percentage, _shown, _time, _loadWidth = LoadingWidth;
        private int _whole = -1;

        /// <param name="material">What the menu's own pictures are drawn with.</param>
        public BasisMenuChips(Transform root, Material material, System.Func<bool> rowBelow)
        {
            _root = (RectTransform)root;
            _material = material;
            _rowBelow = rowBelow;
        }

        /// <summary>Shows a text beside a control, or at the bar when it has none.</summary>
        public void Show(string text, RectTransform anchor)
        {
            if (string.IsNullOrEmpty(text))
            {
                Hide();
                return;
            }
            if (anchor != null && !anchor.IsChildOf(_root))
            {
                anchor = null;
            }
            if (_wanted && _anchor == anchor && _text == text)
            {
                return;
            }
            bool sameControl = _wanted && _anchor == anchor;
            CreateTip();
            if (!sameControl)
            {
                _wait = Delay;
                _tip.SetAlpha(0f);
            }
            _wanted = true;
            _text = text;
            if (!sameControl)
            {
                _anchor = anchor;
                _anchored = anchor != null;
                _seated = false;
                BasisMenuPanel panel = anchor != null ? anchor.GetComponentInParent<BasisMenuPanel>() : null;
                _area = panel != null ? panel.rectTransform : null;
                _seat = panel == null || panel.Layer != BasisMenuPanel.PanelLayer.MainMenu ? Seat.Page : panel.Data.PanelSize.y > Height * 2f ? Seat.Bar : Seat.Row;
            }
            _tipLabel.text = text;
            Vector2 size = _tipLabel.GetPreferredValues(text, WidestText, Mathf.Infinity);
            if (size.y > TextSize * 1.3f * UsualLines)
            {
                size = _tipLabel.GetPreferredValues(text, WidestLongText, Mathf.Infinity);
            }
            _tipGoalSize = new Vector2(Mathf.Ceil(size.x) + Padding * 2f + 1f, Mathf.Max(Height, Mathf.Ceil(size.y) + LinePadding * 2f));
            StartTick();
        }
        public void Hide()
        {
            if (!_wanted)
            {
                return;
            }
            _wanted = false;
            _hold = Hold;
            if (_tip.Alpha <= 0f)
            {
                Drop();
            }
        }
        /// <summary>Takes the text away at once, as when its control has moved or is gone.</summary>
        private void Drop()
        {
            _wanted = _anchored = false;
            _anchor = null;
            _text = null;
            _tip?.SetAlpha(0f);
        }

        public void ShowLoading(string text, float percentage, bool unknown, bool active)
        {
            if (!active)
            {
                if (_loads)
                {
                    _loads = false;
                    StartTick();
                }
                return;
            }
            CreateLoading();
            bool fresh = !_loads || _unknown != unknown || percentage < _percentage - 1f;
            if (fresh)
            {
                _loadWidth = LoadingWidth;
                _shown = _load.Alpha > 0f && _unknown == unknown && percentage >= _percentage - 1f ? _shown : 0f;
            }
            _loads = true;
            _unknown = unknown;
            _percentage = Mathf.Clamp(percentage, 0f, 100f);
            if (fresh || _loadLabel.text != text)
            {
                _loadLabel.text = text;
                // Longer than the chip at its smallest letters: the chip grows, and stays that wide until something else loads.
                float wide = _loadLabel.GetPreferredValues(text, Mathf.Infinity, Mathf.Infinity).x * (SmallestLoadingText / LoadingText);
                _loadWidth = Mathf.Clamp(Mathf.Ceil(wide) + 1f + LoadingInset * 2f + PercentWidth, _loadWidth, WidestLoading);
            }
            int whole = unknown ? -1 : Mathf.RoundToInt(_percentage);
            if (_whole != whole)
            {
                _whole = whole;
                _loadPercent.text = whole < 0 ? string.Empty : Percents[whole] ??= whole.ToString(CultureInfo.InvariantCulture) + "%";
            }
            StartTick();
        }

        public void Release()
        {
            StopTick();
            if (_tip != null)
            {
                Object.Destroy(_tip.Object);
            }
            if (_load != null)
            {
                Object.Destroy(_load.Object);
            }
            _tip = _load = null;
            _wanted = _loads = false;
        }

        /// <summary>The row of plates came or went, which moves what is loading.</summary>
        public void Wake() => StartTick();

        private void StartTick()
        {
            if (!_ticking)
            {
                _ticking = true;
                BasisFrameClock.AddRequest();
                BasisFrameClock.OnTick += Tick;
            }
        }
        private void StopTick()
        {
            if (_ticking)
            {
                _ticking = false;
                BasisFrameClock.OnTick -= Tick;
                BasisFrameClock.RemoveRequest();
            }
        }
        private void Tick()
        {
            if (_root == null)
            {
                StopTick();
                return;
            }
            float step = Mathf.Min(Time.unscaledDeltaTime, LongestTick);
            bool busy = TickTip(step);
            if (!(TickLoading(step) | busy))
            {
                StopTick();
            }
        }

        private bool TickTip(float step)
        {
            if (_tip == null || (!_wanted && _tip.Alpha <= 0f))
            {
                return false;
            }
            if (_anchored && (_anchor == null || !_anchor.gameObject.activeInHierarchy))
            {
                Drop();
                return false;
            }
            if (!_wanted)
            {
                _hold -= step;
                if (_hold <= 0f)
                {
                    _tip.SetAlpha(Mathf.MoveTowards(_tip.Alpha, 0f, step / Fast));
                }
                return _tip.Alpha > 0f;
            }
            if (_wait > 0f)
            {
                _wait -= step;
                return true;
            }
            Vector2 goal = new Vector2(0f, _rowBelow() ? AboveBar : BelowBar);
            if (_anchored)
            {
                Rect anchor = RectOf(_anchor), area = _area != null ? RectOf(_area) : anchor;
                if (!_seated)
                {
                    _seated = true;
                    _seatedAt = anchor.center;
                }
                else if ((anchor.center - _seatedAt).sqrMagnitude > MovesAway * MovesAway)
                {
                    Drop();
                    return false;
                }
                goal = Place(anchor, area, _tipGoalSize, _seat);
            }
            if (_tip.Alpha <= 0f)
            {
                Paint(_tip);
                _tip.Show();
            }
            if (_tip.Alpha <= 0f || UiLook.ReducedMotion || (goal - _tipPlace).sqrMagnitude > FarJump * FarJump)
            {
                _tipPlace = goal;
                _tipSize = _tipGoalSize;
                _tipSpeed = _tipGrowth = Vector2.zero;
            }
            else
            {
                Follow(ref _tipPlace, ref _tipSpeed, goal, step);
                Follow(ref _tipSize, ref _tipGrowth, _tipGoalSize, step);
            }
            SetRect(_tip.Rect, _tipPlace, _tipSize);
            _tip.SetAlpha(Mathf.MoveTowards(_tip.Alpha, 1f, step / Fast));
            return true;
        }

        private static void Follow(ref Vector2 value, ref Vector2 speed, Vector2 goal, float time)
        {
            if (value == goal && speed == Vector2.zero)
            {
                return;
            }
            while (time > 0f)
            {
                float step = Mathf.Min(time, LongestStep);
                speed += ((goal - value) * Stiffness - speed * Damping) * step;
                value += speed * step;
                time -= step;
            }
            if ((goal - value).sqrMagnitude < 0.01f && speed.sqrMagnitude < 1f)
            {
                value = goal;
                speed = Vector2.zero;
            }
        }

        /// <summary>
        /// Where the middle of a chip goes. It never lies on the control itself: buttons of the bar and the row have it above them, a
        /// tab in the column at the side has it beside it, anything else above it, or below it at the top of a page.
        /// </summary>
        internal static Vector2 Place(Rect anchor, Rect area, Vector2 size, Seat seat)
        {
            Vector2 half = size * 0.5f, place;
            if (seat != Seat.Page)
            {
                place = new Vector2(anchor.center.x, anchor.yMax + half.y + (seat == Seat.Bar ? -BarOverlap : RowGap));
                float edge = Mathf.Max(BasisMenuPanel.PanelData.Toolbar(null).PanelSize.x * 0.5f - half.x, 0f);
                place.x = Mathf.Clamp(place.x, -edge, edge);
                return place;
            }
            bool narrow = anchor.width < NarrowControl;
            if (narrow && anchor.center.x < area.xMin + area.width * SideColumn && anchor.yMax < area.yMax - HeaderHeight && anchor.xMax + SideGap + size.x <= area.xMax - AreaInset)
            {
                return new Vector2(anchor.xMax + SideGap + half.x, Within(anchor.center.y, half.y, area.yMin, area.yMax));
            }
            place.x = Within(anchor.center.x, half.x, area.xMin, area.xMax);
            place.y = anchor.yMax + Gap + half.y;
            if (place.y + half.y > area.yMax || (narrow && anchor.yMax >= area.yMax - HeaderHeight))
            {
                float below = anchor.yMin - Gap - half.y;
                // A control that fills the page leaves room on neither side.
                if (below - half.y >= area.yMin)
                {
                    place.y = below;
                }
            }
            return place;
        }
        private static float Within(float middle, float half, float low, float high)
        {
            low += AreaInset + half;
            high -= AreaInset + half;
            return low > high ? (low + high) * 0.5f : Mathf.Clamp(middle, low, high);
        }

        private Rect RectOf(RectTransform rect)
        {
            rect.GetWorldCorners(Corners);
            Vector3 low = _root.InverseTransformPoint(Corners[0]), high = _root.InverseTransformPoint(Corners[2]);
            return Rect.MinMaxRect(Mathf.Min(low.x, high.x), Mathf.Min(low.y, high.y), Mathf.Max(low.x, high.x), Mathf.Max(low.y, high.y));
        }
        private static void SetRect(RectTransform rect, Vector2 place, Vector2 size)
        {
            if ((Vector2)rect.localPosition != place)
            {
                rect.localPosition = place;
            }
            if (rect.sizeDelta != size)
            {
                rect.sizeDelta = size;
            }
        }

        private bool TickLoading(float step)
        {
            if (_load == null || (!_loads && _load.Alpha <= 0f))
            {
                return false;
            }
            Vector2 place = new Vector2(0f, _rowBelow() ? AboveBar : BelowBar), size = new Vector2(_loadWidth, Height);
            bool covered = _tip != null && _wanted && _wait <= 0f && Mathf.Abs(_tipPlace.x - place.x) < (_tipGoalSize.x + size.x) * 0.5f && Mathf.Abs(_tipPlace.y - place.y) < (_tipGoalSize.y + size.y) * 0.5f;
            bool seen = _loads && !covered;
            if (seen && _load.Alpha <= 0f)
            {
                Paint(_load);
                _load.Show();
            }
            float alpha = Mathf.MoveTowards(_load.Alpha, seen ? 1f : 0f, step / (seen ? UiLook.FadeIn : UiLook.FadeOut));
            bool moves = alpha != _load.Alpha;
            _load.SetAlpha(alpha);
            if (alpha <= 0f)
            {
                // While a text covers its place the frame clock is running for that text, which brings it back.
                return false;
            }
            float away = UiLook.ReducedMotion ? 0f : (1f - Mathf.SmoothStep(0f, 1f, alpha)) * UiLook.TooltipSlide;
            SetRect(_load.Rect, place + new Vector2(0f, away), size);

            bool still = UiLook.ReducedMotion;
            _shown = still || _percentage - _shown < 0.05f ? Mathf.Max(_shown, _percentage) : _shown + (_percentage - _shown) * (1f - Mathf.Exp(-GlideRate * step));
            float room = _loadWidth - LoadingInset * 2f, amount = Mathf.Clamp01(_shown / 100f), width = TrackHeight + (room - TrackHeight) * amount, start = 0f, strength = 1f;
            if (_unknown)
            {
                _time = Mathf.Repeat(_time + step, UnknownSeconds);
                amount = still ? 0.5f : 0.5f - 0.5f * Mathf.Cos(_time / UnknownSeconds * Mathf.PI * 2f);
                width = still ? room : room * UnknownWidth;
                start = (room - width) * amount;
                strength = still ? 0.4f : 0.85f;
            }
            Vector2 fill = new Vector2(width, TrackHeight), at = new Vector2(LoadingInset + start, TrackY);
            if (_fill.sizeDelta != fill || _fill.anchoredPosition != at)
            {
                _fill.sizeDelta = fill;
                _fill.anchoredPosition = at;
            }
            Color color = Color.Lerp(UiLook.FillStart, UiLook.FillEnd, amount);
            color.a = strength;
            _fillImage.color = color;
            return moves || !_loads || _shown < _percentage || (_unknown && !still);
        }

        private Chip Create(string name)
        {
            RectTransform rect = BasisWorldPanelKit.CreateRect(name, _root, Vector2.zero, new Vector2(Height, Height));
            rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Chip chip = new Chip { Object = rect.gameObject, Rect = rect, Canvas = rect.gameObject.AddComponent<Canvas>(), Group = rect.gameObject.AddComponent<CanvasGroup>() };
            chip.Canvas.additionalShaderChannels = UiShape.Channels | AdditionalCanvasShaderChannels.TexCoord3;
            chip.Group.alpha = 0f;
            chip.Group.interactable = chip.Group.blocksRaycasts = false;
            chip.Body = CreateShape("Body", rect, Radius, UiShape.Finish.Panel);
            BasisWorldPanelKit.Stretch(chip.Body.rectTransform);
            return chip;
        }
        private Image CreateShape(string name, RectTransform parent, float radius, UiShape.Finish finish)
        {
            Image image = BasisWorldPanelKit.CreateRect(name, parent, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            image.material = _material;
            image.raycastTarget = false;
            UiShape.Round(image, radius);
            UiShape.Attach(image, finish);
            return image;
        }
        private static TextMeshProUGUI CreateLabel(string name, RectTransform parent, float size, float smallest)
        {
            TextMeshProUGUI label = BasisWorldPanelKit.CreateRect(name, parent, Vector2.zero, Vector2.zero).gameObject.AddComponent<TextMeshProUGUI>();
            label.gameObject.AddComponent<UiStyleLabel>().SetStyle(BasisWorldPanelKit.StyleHeader);
            // The size the style brings is replaced this way, also when the style is applied again.
            label.fontSizeMin = smallest;
            label.fontSizeMax = size;
            label.enableAutoSizing = true;
            label.raycastTarget = false;
            return label;
        }
        private static void Paint(Chip chip)
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            Color color = palette != null ? UiLook.PanelColor(palette) : new Color(0.15f, 0.14f, 0.25f);
            color.a = 1f;
            chip.Body.color = color;
        }

        private void CreateTip()
        {
            if (_tip != null)
            {
                return;
            }
            _tip = Create("Hover Text");
            _tipLabel = CreateLabel("Label", _tip.Rect, TextSize, TextSize);
            BasisWorldPanelKit.Stretch(_tipLabel.rectTransform);
            _tipLabel.rectTransform.offsetMin = new Vector2(Padding, 0f);
            _tipLabel.rectTransform.offsetMax = new Vector2(-Padding, 0f);
            _tipLabel.alignment = TextAlignmentOptions.Center;
            _tipLabel.textWrappingMode = TextWrappingModes.Normal;
            _tipLabel.overflowMode = TextOverflowModes.Overflow;
            // Only now: a text that was never active measures itself too small.
            _tip.Object.SetActive(false);
        }
        private void CreateLoading()
        {
            if (_load != null)
            {
                return;
            }
            _load = Create("Loading");
            Image track = CreateShape("Track", _load.Rect, TrackHeight, UiShape.Finish.Control);
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            Color dark = palette != null ? palette.BlackColor : Color.black;
            dark.a = UiLook.TrackAlpha;
            track.color = dark;
            RectTransform rect = track.rectTransform;
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(-LoadingInset * 2f, TrackHeight);
            rect.anchoredPosition = new Vector2(0f, TrackY);

            _fillImage = CreateShape("Fill", _load.Rect, TrackHeight, UiShape.Finish.Fill);
            _fill = _fillImage.rectTransform;
            _fill.anchorMin = _fill.anchorMax = _fill.pivot = new Vector2(0f, 0.5f);

            _loadLabel = CreateLabel("Label", _load.Rect, LoadingText, SmallestLoadingText);
            BasisWorldPanelKit.Stretch(_loadLabel.rectTransform);
            _loadLabel.rectTransform.offsetMin = new Vector2(LoadingInset, TextY * 2f);
            _loadLabel.rectTransform.offsetMax = new Vector2(-LoadingInset - PercentWidth, 0f);
            _loadLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _loadLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _loadLabel.overflowMode = TextOverflowModes.Ellipsis;

            _loadPercent = CreateLabel("Percentage", _load.Rect, LoadingText, LoadingText);
            BasisWorldPanelKit.Stretch(_loadPercent.rectTransform);
            _loadPercent.rectTransform.offsetMin = new Vector2(LoadingInset, TextY * 2f);
            _loadPercent.rectTransform.offsetMax = new Vector2(-LoadingInset, 0f);
            _loadPercent.alignment = TextAlignmentOptions.MidlineRight;
            _loadPercent.textWrappingMode = TextWrappingModes.NoWrap;
            _load.Object.SetActive(false);
        }
    }
}
