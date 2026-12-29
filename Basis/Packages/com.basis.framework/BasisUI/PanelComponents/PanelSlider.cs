using System;
using System.Globalization;
using Basis.BTween;
using TMPro;
using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{

    public class PanelSlider : PanelDataComponent<float>, IPointerDownHandler, IPointerUpHandler
    {

        [Serializable]
        public struct SliderSettings
        {
            public string Title;
            public string Description;
            public float SliderMin;
            public float SliderMax;
            public bool UseWholeNumbers;
            [Min(0)] public int DecimalPlaces;
            public ValueDisplayMode DisplayMode;

            public SliderSettings(string title, string description, float sliderMin, float sliderMax, bool useWholeNumbers, int decimalPlaces, ValueDisplayMode displayMode)
            {
                Title = title;
                Description = description;
                SliderMin = sliderMin;
                SliderMax = sliderMax;
                UseWholeNumbers = useWholeNumbers;
                DecimalPlaces = decimalPlaces;
                DisplayMode = displayMode;
            }
            public static SliderSettings Advanced(string title, float sliderMin, float sliderMax, bool useWholeNumbers, int decimalPlaces, ValueDisplayMode displayMode)
            {
                return new SliderSettings
                {
                    Title = title,
                    SliderMin = sliderMin,
                    SliderMax = sliderMax,
                    UseWholeNumbers = useWholeNumbers,
                    DecimalPlaces = decimalPlaces,
                    DisplayMode = displayMode,
                };
            }
            public static SliderSettings Degrees(string title, float sliderMin, float sliderMax, bool useWholeNumbers, int decimalPlaces)
            {
                return new SliderSettings
                {
                    Title = title,
                    SliderMin = sliderMin,
                    SliderMax = sliderMax,
                    UseWholeNumbers = useWholeNumbers,
                    DecimalPlaces = decimalPlaces,
                    DisplayMode =  ValueDisplayMode.Degrees,
                };
            }

            public static SliderSettings Percentage(string title)
            {
                return new SliderSettings
                {
                    Title = title,
                    SliderMin = 0,
                    SliderMax = 100,
                    UseWholeNumbers = true,
                    DecimalPlaces = 0,
                    DisplayMode = ValueDisplayMode.Percentage,
                };
            }

            public static SliderSettings Distance(string title, float max)
            {
                return new SliderSettings
                {
                    Title = title,
                    SliderMin = 0,
                    SliderMax = max,
                    UseWholeNumbers = true,
                    DecimalPlaces = 0,
                    DisplayMode = ValueDisplayMode.Meters,
                };
            }

        }

        /// <summary>When a drag reaches the setting or callback.</summary>
        public enum ApplyModes
        {
            /// <summary>Applies once, when the slider is let go.</summary>
            OnRelease,
            /// <summary>Applies as the handle moves, then saves when the slider is let go.</summary>
            WhileDragging,
        }

        public ApplyModes ApplyMode = ApplyModes.OnRelease;

        /// <summary>Every move of the handle under a drag, whatever <see cref="ApplyMode"/> is.</summary>
        public Action<float> OnValueDragged;

        public bool AppliesWhileDragging => ApplyMode == ApplyModes.WhileDragging;

        /// <summary>A pointer or thumbstick took the handle.</summary>
        public Action OnDragBegan;

        /// <summary>The handle was let go, after the release value has been applied.</summary>
        public Action OnDragEnded;

        /// <summary>
        /// Snap interval counted from <see cref="SliderSettings.SliderMin"/>; zero or less is off.
        /// The top of the range stays reachable only when the range is a whole number of steps.
        /// </summary>
        public float Step;

        public float Snap(float value)
        {
            if (!(Step > 0f) || SliderComponent == null) return value;
            float min = SliderComponent.minValue, max = SliderComponent.maxValue;
            float snapped = min + Mathf.Round((value - min) / Step) * Step;
            if (snapped > max + Step * 0.001f) snapped -= Step;
            return Mathf.Clamp(snapped, min, max);
        }

        /// <summary>
        /// A bound setting previews at most this often. Some listeners rebuild real resources, the
        /// same reason the thumbstick drive is held to this rate.
        /// </summary>
        public const float LivePreviewInterval = 0.1f;

        public TextMeshProUGUI CurrentValueLabel;
        public TextMeshProUGUI MinValueLabel;
        public TextMeshProUGUI MaxValueLabel;
        public SliderValueConfirmedListener SliderConfirmedListener;

        [field: SerializeField] public SliderSettings Settings { get; protected set; }

        [Header("Slider Fill")]
        public Graphic FillGraphic;
        public Color FillColorMin = new Color(0.35f, 0.55f, 0.85f, 1f);
        public Color FillColorMax = new Color(0.25f, 0.8f, 0.5f, 1f);
        [Tooltip("When set, the fill color is sampled from this gradient (t = normalized slider position) instead of lerping FillColorMin -> FillColorMax.")]
        public Gradient FillColorGradient;
        public bool UseFillColorGradient;

        public static class SliderStyles
        {
            public static string Default => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Slider.prefab";
            public static string Entry => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Slider - Entry Variant.prefab";
        }

        public Slider SliderComponent;

        protected override Selectable InteractableTarget => SliderComponent;

        private RectTransform _handleRect;
        private Graphic _roundedFrontGraphic;
        private TweenGraphicColor _fillColorTween;
        private bool _isDragging;
        private bool _fillPainted, _recoloring;
        private bool _previewed;
        private float _nextPreview;
        private bool _dragOpen;
        private bool _committed;

        protected override bool SupportsResetGesture => true;

        public static PanelSlider CreateNew(Component parent)
            => CreateNew<PanelSlider>(SliderStyles.Default, parent);


        public static PanelSlider CreateAndBind(
            Component parent,
            SliderSettings settings,
            BasisSettingsBinding<float> binding)
        {
            PanelSlider slider = CreateNew<PanelSlider>(SliderStyles.Default, parent);
            slider.SetSliderSettings(settings);
            slider.AssignBinding(binding);
            return slider;
        }

        public static PanelSlider CreateEntryAndBind(
            Component parent,
            SliderSettings settings,
            BasisSettingsBinding<float> binding)
        {
            PanelSlider slider = CreateNew<PanelSlider>(SliderStyles.Entry, parent);
            slider.SetSliderSettings(settings);
            slider.AssignBinding(binding);
            return slider;
        }

        public static PanelSlider CreateNew(string style, Component parent)
            => CreateNew<PanelSlider>(style, parent);

        private const float StackedHeaderHeight = 44f, StackedValueWidth = 150f;

        /// <summary>
        /// Name and value on one line, the bar below them at full width, for a panel too narrow to put them side by side.
        /// Only for the <see cref="SliderStyles.Default"/> style, and before the page is laid out.
        /// </summary>
        public void UseStackedLayout()
        {
            Descriptor.SetBackgroundVisible(false);
            if (Descriptor.rectTransform.TryGetComponent(out HorizontalOrVerticalLayoutGroup rows))
            {
                rows.padding = new RectOffset(16, 16, 2, 10);
                rows.spacing = 2f;
            }
            LimitHeight(Descriptor.Header);
            Transform slot = Descriptor.Header != null ? Descriptor.Header.Find("Title/Element") : null;
            LimitHeight(slot);
            if (slot != null && slot.TryGetComponent(out LayoutElement value))
            {
                // The rest of the line is for the name.
                value.minWidth = StackedValueWidth;
                value.preferredWidth = StackedValueWidth;
            }
            if (MinValueLabel != null)
            {
                MinValueLabel.transform.parent.gameObject.SetActive(false);
            }
        }

        private static void LimitHeight(Transform part)
        {
            if (part != null && part.TryGetComponent(out LayoutElement layout))
            {
                layout.minHeight = StackedHeaderHeight;
                layout.preferredHeight = StackedHeaderHeight;
            }
        }


        public override void OnCreateEvent()
        {
            base.OnCreateEvent();

            // Cache handle rect for scale animations
            if (SliderComponent.handleRect != null)
            {
                _handleRect = SliderComponent.handleRect;
            }

            // Try to find fill graphic if not assigned
            if (FillGraphic == null && SliderComponent.fillRect != null)
            {
                FillGraphic = SliderComponent.fillRect.GetComponent<Graphic>();
            }

            // Color-match the rounded front cap to the fill so it blends seamlessly
            if (SliderComponent.fillRect != null)
            {
                Transform roundedFront = SliderComponent.fillRect.parent.Find("Rounded Front");
                if (roundedFront != null)
                {
                    _roundedFrontGraphic = roundedFront.GetComponent<Graphic>();
                }
            }

            // After the graphics are cached — ApplySliderSettings paints the fill and value label,
            // and can only do that once it knows what to paint.
            UiShape.Attach(_handleRect != null ? _handleRect.GetComponent<Graphic>() : null, UiShape.Finish.Knob);
            ApplySliderSettings();
            SliderComponent.onValueChanged.AddListener(OnSliderValueChanged);
            SliderConfirmedListener.OnValueConfirmed += OnSliderConfirmed;
        }

        /// <summary>
        /// A rebuilt page hands a fresh slider to a setting a thumbstick may already be driving —
        /// offer it back, or the reopened menu shows a handle frozen where the old page left it.
        /// </summary>
        public override void AssignBinding(BasisSettingsBinding<float> binding)
        {
            base.AssignBinding(binding);
            BasisPanelJoystickBind.NotifySliderCreated(this);
        }

        /// <summary>
        /// A slider is the one control a thumbstick can drive, so its options window offers one.
        /// </summary>
        protected override void AddPanelOptions(BasisMenuDialoguePanel dialogue) =>
            BasisPanelJoystickBind.AddDialogueOption(this, dialogue);

        protected override bool TryConformShareValue(ref float value)
        {
            if (SliderComponent == null) return false;
            value = Snap(Mathf.Clamp(value, SliderComponent.minValue, SliderComponent.maxValue));
            if (SliderComponent.wholeNumbers) value = Mathf.Round(value);
            return true;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!Application.isPlaying) return;

            // Some input paths do report a real right button; honour it. BasisUIInput never fills
            // its right-button state, so the hovered poll is the actual desktop path.
            if (eventData.button == PointerEventData.InputButton.Right)
            {
                RequestReset();
                return;
            }

            BeginDragVisual();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!Application.isPlaying) return;
            EndDragVisual();
        }

        /// <summary>
        /// Hands the slider to a driver other than the pointer — a bound thumbstick
        /// (<see cref="BasisPanelJoystickBind"/>) — for as long as it is moving the value. The
        /// handle lifts as it would under a finger, and the fill tracks instantly instead of
        /// starting a fresh colour tween on every frame of the sweep.
        /// </summary>
        public void SetExternalDrive(bool driving)
        {
            if (driving)
            {
                BeginDragVisual();
                return;
            }
            EndDragVisual();
        }

        // Scale up handle on grab
        private void BeginDragVisual()
        {
            _isDragging = true;
            if (!_dragOpen)
            {
                _dragOpen = true;
                OnDragBegan?.Invoke();
            }
            if (_handleRect != null)
            {
                UiMotion.Scale(_handleRect, UiLook.GrabScale);
            }
        }

        // Scale down handle on release
        private void EndDragVisual()
        {
            _isDragging = false;
            if (_handleRect != null)
            {
                UiMotion.Scale(_handleRect, 1f);
            }
        }

        // Applies visually. Writes to settings only on release, unless applying while dragging.
        private void OnSliderValueChanged(float value)
        {
            float snapped = Snap(value);
            if (snapped != value)
            {
                SliderComponent.SetValueWithoutNotify(snapped);
                value = SliderComponent.value;
            }
            bool moved = value != Value;
            Value = value;
            ApplyValue();
            if (!moved) return;
            _committed = false;
            if (_isDragging) ReportDriven(value, true);
        }

        /// <summary>
        /// A move made under a drag: the pointer's own, or a thumbstick's through
        /// <see cref="BasisPanelJoystickBind"/>. The stick previews a bound setting itself, so it
        /// passes <paramref name="preview"/> false for one.
        /// </summary>
        public void ReportDriven(float value, bool preview)
        {
            OnValueDragged?.Invoke(value);
            if (preview && AppliesWhileDragging) PreviewLive(value);
        }

        /// <summary>Ends the drag <see cref="OnDragBegan"/> opened, once.</summary>
        public void CloseDrag()
        {
            if (!_dragOpen) return;
            _dragOpen = false;
            OnDragEnded?.Invoke();
        }

        /// <summary>
        /// Puts a dragged value in force without saving it. A bound setting goes through
        /// <see cref="BasisSettingsBinding{T}.PreviewValue"/> at <see cref="LivePreviewInterval"/>;
        /// a callback-driven slider hears every move. Release still commits through
        /// <see cref="SetValue"/>, so the save happens once per drag.
        /// </summary>
        private void PreviewLive(float value)
        {
            if (SettingsBinding != null)
            {
                float now = Time.unscaledTime;
                if (now < _nextPreview) return;
                _nextPreview = now + LivePreviewInterval;
                SettingsBinding.PreviewValue(value);
            }
            _previewed = true;
            OnValueChanged?.Invoke(value);
        }

        // A menu closing under a drag gets no pointer up. Keep what was previewed rather than
        // leave it in force but unsaved.
        protected override void OnEnable()
        {
            base.OnEnable();
            UiStyleSettings.Updated += Recolor;
            Recolor();
        }

        private void Recolor()
        {
            if (!_fillPainted || SliderComponent == null)
            {
                return;
            }
            if (_fillColorTween != null && _fillColorTween.Active && _fillColorTween.Target == FillGraphic)
            {
                _fillColorTween.Reset();
            }
            _recoloring = true;
            ApplyValue();
            _recoloring = false;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            UiStyleSettings.Updated -= Recolor;
            _isDragging = false;
            if (_previewed && SliderComponent != null)
            {
                _previewed = false;
                _committed = true;
                SetValue(SliderComponent.value);
            }
            CloseDrag();
        }

        // Applies to settings once the user is done moving the slider. Pointer up and end drag
        // both confirm; only the first commits a release.
        private void OnSliderConfirmed()
        {
            if (_committed)
            {
                CloseDrag();
                return;
            }
            _committed = true;
            _previewed = false;
            SetValue(SliderComponent.value);
            CloseDrag();

            // Punch the value label when user confirms
            if (Application.isPlaying && CurrentValueLabel != null)
            {
                UiMotion.Kick(CurrentValueLabel.transform);
            }
        }

        private TMP_InputField _typedInput;

        public bool HasTypedEntry => _typedInput != null;

        public void EnableTypedEntry()
        {
            if (_typedInput != null || CurrentValueLabel == null || SliderComponent == null) return;

            GameObject labelObject = CurrentValueLabel.gameObject;
            bool wasActive = labelObject.activeSelf;
            labelObject.SetActive(false);

            _typedInput = labelObject.AddComponent<TMP_InputField>();
            _typedInput.textViewport = CurrentValueLabel.rectTransform;
            _typedInput.textComponent = CurrentValueLabel;
            _typedInput.targetGraphic = CurrentValueLabel;
            _typedInput.transition = Selectable.Transition.None;
            _typedInput.richText = false;
            _typedInput.lineType = TMP_InputField.LineType.SingleLine;
            _typedInput.contentType = TMP_InputField.ContentType.Standard;
            _typedInput.restoreOriginalTextOnEscape = false;
            _typedInput.resetOnDeActivation = true;
            _typedInput.SetTextWithoutNotify(FormatDisplayValue(Value) ?? string.Empty);

            _typedInput.onSelect.AddListener(_ => BeginTypedEdit());
            _typedInput.onEndEdit.AddListener(SubmitTypedValue);

            labelObject.SetActive(wasActive);
        }

        private float ToTypedNumber(float value)
        {
            switch (Settings.DisplayMode)
            {
                case ValueDisplayMode.Percentage:
                    float range = Settings.SliderMax - Settings.SliderMin;
                    return range > 0f ? (value - Settings.SliderMin) / range * 100f : 0f;
                case ValueDisplayMode.percentageFromZero:
                case ValueDisplayMode.PercentageFromZeroTwoDecimals:
                    return value * 100f;
                default:
                    return value;
            }
        }

        private float FromTypedNumber(float typed)
        {
            switch (Settings.DisplayMode)
            {
                case ValueDisplayMode.Percentage:
                    return Settings.SliderMin + typed / 100f * (Settings.SliderMax - Settings.SliderMin);
                case ValueDisplayMode.percentageFromZero:
                case ValueDisplayMode.PercentageFromZeroTwoDecimals:
                    return typed / 100f;
                default:
                    return typed;
            }
        }

        private void BeginTypedEdit()
        {
            if (_typedInput == null) return;
            _typedInput.contentType = TMP_InputField.ContentType.DecimalNumber;
            _typedInput.SetTextWithoutNotify(ToTypedNumber(Value).ToString("0.####", CultureInfo.InvariantCulture));
        }

        private void SubmitTypedValue(string text)
        {
            if (_typedInput == null) return;
            _typedInput.contentType = TMP_InputField.ContentType.Standard;

            string cleaned = (text ?? string.Empty).Replace("%", string.Empty).Replace(',', '.').Trim();
            if (IsInteractable
                && float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed)
                && !float.IsNaN(typed) && !float.IsInfinity(typed))
            {
                float target = FromTypedNumber(typed);
                if (TryConformShareValue(ref target) && target != Value)
                {
                    ApplyDrivenValue(target);
                }
            }

            _lastCurrentValueText = null;
            _hasLastFormattedValue = false;
            _typedInput.SetTextWithoutNotify(FormatDisplayValue(Value) ?? string.Empty);
        }

        public void SetSliderSettings(SliderSettings settings)
        {
            Settings = settings;
            ApplySliderSettings();
        }

        /// <summary>
        /// Moves the slider's upper bound after creation, for ceilings that can change while the
        /// panel is up (see <see cref="BasisAudioRangeSliderLimit"/>). Only the range and its
        /// labels are touched — a full <see cref="SetSliderSettings"/> would also rewrite the title
        /// and description, which callers commonly set after the settings.
        /// <para>
        /// A lowered bound clamps the handle but is deliberately never written back to the settings
        /// binding: whoever consumes the value caps it themselves, so raising the ceiling again has
        /// to restore the choice the user actually made.
        /// </para>
        /// </summary>
        public void SetSliderMax(float max)
        {
            if (Settings.SliderMax == max) return;

            SliderSettings settings = Settings;
            settings.SliderMax = max;
            Settings = settings;
            ApplySliderRange();

            // Re-seat on the stored preference. An earlier, lower bound may have clamped the handle
            // below it, and the Slider has no way back up on its own — raising the bound would
            // otherwise leave the handle on the old ceiling while the value actually in force is the
            // higher stored one. Skipped mid-drag rather than yank the handle out from under the user.
            if (SettingsBinding != null && !_isDragging)
            {
                SetValueWithoutNotify(SettingsBinding.RawValue);
            }
        }

        private string _cachedDecimalFormat;
        private int _cachedDecimalPlaces = -1;
        private string _lastCurrentValueText;
        private float _lastFormattedValue;
        private bool _hasLastFormattedValue;

        protected virtual void ApplySliderSettings()
        {
            Descriptor.SetTitle(Settings.Title);
            Descriptor.SetDescription(Settings.Description);

            if (CurrentValueLabel)
            {
                CurrentValueLabel.richText = false;
            }

            // Prebuild the decimal format string once so ApplyValue doesn't allocate
            // a fresh "0.##" string every time the slider moves.
            if (_cachedDecimalPlaces != Settings.DecimalPlaces)
            {
                _cachedDecimalPlaces = Settings.DecimalPlaces;
                _cachedDecimalFormat = "0." + new string('#', Mathf.Max(0, Settings.DecimalPlaces));
            }

            ApplySliderRange();
        }

        /// <summary>
        /// Pushes <see cref="SliderSettings.SliderMin"/>/<see cref="SliderSettings.SliderMax"/> onto
        /// the Slider and repaints everything that reads from them. Split out of
        /// <see cref="ApplySliderSettings"/> so a live bound change can reuse it without touching
        /// the title, description or number formatting.
        /// </summary>
        private void ApplySliderRange()
        {
            if (SliderComponent == null) return;

            SliderComponent.minValue = Settings.SliderMin;
            SliderComponent.maxValue = Settings.SliderMax;
            SliderComponent.wholeNumbers = Settings.UseWholeNumbers;

            // Value labels only ever display plain numbers — skip TMP rich-text parsing.
            if (MinValueLabel)
            {
                MinValueLabel.richText = false;
                MinValueLabel.SetText(Settings.SliderMin.ToString(CultureInfo.InvariantCulture));
            }
            if (MaxValueLabel)
            {
                MaxValueLabel.richText = false;
                MaxValueLabel.SetText(Settings.SliderMax.ToString(CultureInfo.InvariantCulture));
            }

            _lastCurrentValueText = null;
            _hasLastFormattedValue = false;
            FitValueLabel();

            // Paint the fill and the value label now. Nothing else calls ApplyValue until the
            // value changes, so a slider that is never pushed a value — or is pushed one only
            // after a section is first expanded — would otherwise sit on the prefab's authored
            // fill colour and placeholder label until the user dragged it. Reading back from the
            // Slider rather than Value also picks up the clamp the new min/max just applied.
            Value = SliderComponent.value;
            ApplyValue();
        }

        private LayoutElement valueLabelLayout;
        private float valueLabelBaseMin = -1f;

        private void FitValueLabel()
        {
            if (CurrentValueLabel == null || !Application.isPlaying)
            {
                return;
            }
            if (valueLabelLayout == null && !CurrentValueLabel.TryGetComponent(out valueLabelLayout))
            {
                return;
            }
            if (valueLabelBaseMin < 0f)
            {
                valueLabelBaseMin = Mathf.Max(0f, valueLabelLayout.minWidth);
            }
            CurrentValueLabel.textWrappingMode = TextWrappingModes.NoWrap;
            float widest = Mathf.Max(MeasureValueLabel(Settings.SliderMin), MeasureValueLabel(Settings.SliderMax), MeasureValueLabel(SliderComponent.value));
            if (!Settings.UseWholeNumbers && Settings.DecimalPlaces > 0)
            {
                // The ends are often round numbers, the values between them have all their decimals.
                float smallest = Mathf.Pow(10f, -Settings.DecimalPlaces);
                widest = Mathf.Max(widest, MeasureValueLabel(Settings.SliderMin + smallest), MeasureValueLabel(Settings.SliderMax - smallest));
            }
            float room = 4f;
            Transform row = CurrentValueLabel.transform.parent;
            if (SliderComponent.transform.parent == row && row.TryGetComponent(out HorizontalLayoutGroup beside))
            {
                room = Mathf.Max(room, BarGap - beside.spacing);
                CurrentValueLabel.horizontalAlignment = HorizontalAlignmentOptions.Right;
            }
            valueLabelLayout.minWidth = Mathf.Max(valueLabelBaseMin, Mathf.Ceil(widest) + room);
        }

        /// <summary>The bar ends this far before the widest value its row can show.</summary>
        private const float BarGap = 24f;

        private float MeasureValueLabel(float value)
        {
            string text = FormatDisplayValue(value);
            return string.IsNullOrEmpty(text) ? 0f : CurrentValueLabel.GetPreferredValues(text).x;
        }

        public override void SetValueWithoutNotify(float value)
        {
            if (SliderComponent == null)
            {
                BasisDebug.LogError("Missing Slider Component!");
                base.SetValueWithoutNotify(value);
                return;
            }

            // Move the Slider first, then take its value back: it clamps to min/max and rounds for
            // wholeNumbers, and base.SetValueWithoutNotify paints from Value. Applying in the other
            // order left an out-of-range push colouring the fill and labelling the value for a
            // position the handle was never at.
            SliderComponent.SetValueWithoutNotify(value);
            base.SetValueWithoutNotify(SliderComponent.value);
        }

        protected override void ApplyValue()
        {
            base.ApplyValue();

            // Animate fill color based on normalized position
            if (Application.isPlaying && FillGraphic != null)
            {
                float range = SliderComponent.maxValue - SliderComponent.minValue;
                float t = (range > 0f) ? (Value - SliderComponent.minValue) / range : 0f;
                Color targetFillColor = (UseFillColorGradient && FillColorGradient != null)
                    ? FillColorGradient.Evaluate(t)
                    : Color.Lerp(UiColors.Or(UiColorSlot.SliderStart, FillColorMin), UiColors.Or(UiColorSlot.SliderEnd, FillColorMax), t);

                // Instant color while dragging for responsiveness, and on the first paint —
                // a panel opening should not show every slider fading up from its prefab colour.
                if (_isDragging || !_fillPainted || _recoloring)
                {
                    _fillPainted = true;
                    FillGraphic.color = targetFillColor;
                    if (_roundedFrontGraphic != null) _roundedFrontGraphic.color = targetFillColor;
                }
                else
                {
                    if (_fillColorTween != null && _fillColorTween.Active && _fillColorTween.Target == FillGraphic) _fillColorTween.Reset();
                    _fillColorTween = FillGraphic.TweenColor(0.15f, FillGraphic.color, targetFillColor)
                        .SetEase(Easing.OutCubic);
                    if (_roundedFrontGraphic != null) _roundedFrontGraphic.color = targetFillColor;
                }
            }

            if (CurrentValueLabel == null) return;

            // The label is a pure function of Value, so an unchanged value skips the string
            // build entirely — the dedup below only saved the SetText, not the allocation.
            if (_hasLastFormattedValue && Value == _lastFormattedValue) return;
            _hasLastFormattedValue = true;
            _lastFormattedValue = Value;

            string next = FormatDisplayValue(Value);
            if (next == null) return;

            // Dedup — dragging a slider fires ApplyValue many times per second, and the
            // rounded/formatted text is often identical between frames.
            if (_lastCurrentValueText == next) return;
            _lastCurrentValueText = next;
            if (_typedInput != null)
            {
                if (!_typedInput.isFocused) _typedInput.SetTextWithoutNotify(next);
                return;
            }
            CurrentValueLabel.SetText(next);
        }

        /// <summary>
        /// A value written the way this slider's value label writes it — same display mode, same
        /// unit suffix — or null for a display mode with no text form.
        /// </summary>
        private string FormatDisplayValue(float value) => FormatValue(value, Settings, _cachedDecimalPlaces == Settings.DecimalPlaces ? _cachedDecimalFormat : null);

        /// <summary>
        /// A value written the way a slider with these settings labels it, or null for a display
        /// mode with no text form. Lets a copy of a slider elsewhere (a favourite) read the same.
        /// </summary>
        public static string FormatValue(float value, SliderSettings settings) => FormatValue(value, settings, null);

        private static string FormatValue(float value, SliderSettings settings, string decimalFormat)
        {
            decimalFormat ??= "0." + new string('#', Mathf.Max(0, settings.DecimalPlaces));
            switch (settings.DisplayMode)
            {
                case ValueDisplayMode.Percentage:
                    float range = settings.SliderMax - settings.SliderMin;
                    float normalized = (range > 0f) ? (value - settings.SliderMin) / range : 0f;
                    return $"{Mathf.RoundToInt(normalized * 100f)}%";
                case ValueDisplayMode.PercentageAsSet:
                    return $"{Mathf.RoundToInt(value)}%";
                case ValueDisplayMode.percentageFromZero:
                    return $"{Mathf.RoundToInt(value * 100f)}%";
                case ValueDisplayMode.PercentageFromZeroTwoDecimals:
                    return (value * 100f).ToString("0.00") + "%";
                case ValueDisplayMode.Raw:
                    return value.ToString(decimalFormat);
                case ValueDisplayMode.Meters:
                    return value.ToString(decimalFormat) + " m";
                case ValueDisplayMode.Degrees:
                    return value.ToString(decimalFormat) + "°";
                case ValueDisplayMode.MemorySize:
                    return FormatMemorySize(value * 1024 * 1024, settings.DecimalPlaces);
                case ValueDisplayMode.Compact:
                    return FormatCompact(value);
                case ValueDisplayMode.Hz:
                    return value.ToString(decimalFormat) + " Hz";
                case ValueDisplayMode.DegreesPerSecond:
                    return value.ToString(decimalFormat) + " °/s";
                case ValueDisplayMode.Seconds:
                    return value.ToString(decimalFormat) + " s";
                default:
                    return null;
            }
        }

        protected override string FormatSettingValue(float value) => FormatDisplayValue(value) ?? base.FormatSettingValue(value);
        private static string FormatMemorySize(float bytes, int decimalPlaces = 2)
        {
            if (bytes < 0f)
                return "0 B";

            string[] units = { "B", "KB", "MB", "GB", "TB" };
            int unitIndex = 0;

            while (bytes >= 1024f && unitIndex < units.Length - 1)
            {
                bytes /= 1024f;
                unitIndex++;
            }

            return bytes.ToString($"0.{new string('#', decimalPlaces)}") + " " + units[unitIndex];
        }

        /// <summary>
        /// SI-style short number (<c>Compact</c> display mode).
        ///   < 1000        → plain integer
        ///   1k – 999k     → "1k" / "32.5k" (one decimal only when non-zero)
        ///   &gt;= 1M      → "1M" / "2.5M"
        /// Negative values are formatted the same way with a leading minus.
        /// </summary>
        private static string FormatCompact(float value)
        {
            float abs = Mathf.Abs(value);
            if (abs >= 1_000_000f)
            {
                float scaled = value / 1_000_000f;
                return scaled.ToString(scaled % 1f == 0f ? "0" : "0.#", CultureInfo.InvariantCulture) + "M";
            }
            if (abs >= 1000f)
            {
                float scaled = value / 1000f;
                return scaled.ToString(scaled % 1f == 0f ? "0" : "0.#", CultureInfo.InvariantCulture) + "k";
            }
            return value.ToString("0", CultureInfo.InvariantCulture);
        }
    }
}
