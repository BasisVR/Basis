using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static SerializableBasis;

namespace Basis.BasisUI
{
    public abstract class PanelDataComponent<T> : PanelComponent
    {
        public BasisSettingsBinding<T> SettingsBinding { get; private set; }
        public virtual void AssignBinding(BasisSettingsBinding<T> binding)
        {
            if (SettingsBinding != null && _followBinding != null) SettingsBinding.OnChanged -= _followBinding;
            SettingsBinding = binding;
            _followBinding ??= FollowBinding;
            SettingsBinding.OnChanged += _followBinding;
            SetValueWithoutNotify(SettingsBinding.RawValue);
        }

        private Action<T> _followBinding;

        public override void OnReleaseEvent()
        {
            if (SettingsBinding != null && _followBinding != null)
            {
                SettingsBinding.OnChanged -= _followBinding;
            }
            base.OnReleaseEvent();
        }

        private void FollowBinding(T value)
        {
            if (this == null)
            {
                if (SettingsBinding != null) SettingsBinding.OnChanged -= _followBinding;
                return;
            }
            if (!BasisSettingsModeScope.Applying || EqualityComparer<T>.Default.Equals(Value, value)) return;
            SetValueWithoutNotify(value);
            OnValueChanged?.Invoke(value);
        }

        public T Value { get; protected set; }
        public Action<T> OnValueChanged { get; set; }


        public virtual void SetValue(T value)
        {
            Value = value;
            SettingsBinding?.SetValue(value);
            OnValueChanged?.Invoke(value);
            ApplyValue();
            RefreshChangedMarker();
            if (LiveFavouriteKey != null) BasisSettingFavourites.LiveChanged(LiveFavouriteKey);
        }

        public virtual void SetValueWithoutNotify(T value)
        {
            Value = value;
            ApplyValue();
            RefreshChangedMarker();
        }

        public override void OnCreateEvent()
        {
            base.OnCreateEvent();
            FitTitleToWidth();
        }

        private void FitTitleToWidth()
        {
            TMPro.TextMeshProUGUI title = Descriptor != null ? Descriptor.TitleLabel : null;
            if (title == null || title.enableAutoSizing || title.textWrappingMode != TMPro.TextWrappingModes.NoWrap)
            {
                return;
            }
            float size = title.fontSize;
            title.fontSizeMax = size;
            title.fontSizeMin = Mathf.Round(size * 0.7f);
            title.enableAutoSizing = true;
            title.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            Vector4 margin = title.margin;
            margin.z = Mathf.Max(margin.z, 16f);
            title.margin = margin;
        }

        private PanelChangedMarker changedMarker;

        protected void RefreshChangedMarker()
        {
            if (!Application.isPlaying)
            {
                return;
            }
            PanelChangedMarker.Refresh(this, ref changedMarker, HasResetDefault && !IsDefaultValue(Value));
        }

        private bool IsDefaultValue(T value)
        {
            T standard = ResetDefaultValue;
            if (value is float a && standard is float b)
            {
                return Mathf.Abs(a - b) <= 0.0001f * Mathf.Max(1f, Mathf.Abs(b));
            }
            return EqualityComparer<T>.Default.Equals(value, standard);
        }

        protected virtual void ApplyValue()
        {

        }

        // ---- Reset to default ----------------------------------------------------------------
        // Controls that opt in take a right-click (desktop) or thumbstick click (VR) while hovered
        // as a request to return to their default. Bound controls take the default from their
        // settings binding; callback-driven ones take it from an explicit ResetDefault.

        /// <summary>Opt in to the hover reset gesture. Off by default so only controls that want it get it.</summary>
        protected virtual bool SupportsResetGesture => false;

        /// <summary>Explicit default for controls with no settings binding.</summary>
        private T _resetDefault;
        private bool _hasExplicitResetDefault;

        /// <summary>Sets the value a reset returns to, for controls driven by callbacks rather than a binding.</summary>
        public void SetResetDefault(T value)
        {
            _resetDefault = value;
            _hasExplicitResetDefault = true;
            RefreshChangedMarker();
        }

        public override bool HasResetDefault =>
            SupportsResetGesture && (SettingsBinding != null || _hasExplicitResetDefault);

        public override bool HasPanelOptions => HasResetDefault || BasisContentShareSetting.CanOffer(this) || (LiveFavouriteKey != null && BasisSettingFavourites.CanFavourite(this));

        public override string BoundSettingKey => SettingsBinding?.BindingKey;

        protected T ResetDefaultValue => SettingsBinding != null
            ? SettingsBinding.DefaultValue.GetDefault()
            : (_hasExplicitResetDefault ? _resetDefault : Value);

        /// <summary>
        /// Opens this control's options window: what can be done with it from a hover. Reset to
        /// default is the one every control offers, and it is the accept, so the gesture still
        /// reaches it in a single press. Confirming writes the default through the normal value path
        /// so bindings and callbacks both update; controls with more to offer add it in
        /// <see cref="AddPanelOptions"/>.
        /// </summary>
        public override void RequestReset()
        {
            if (!HasResetDefault)
            {
                if (!BasisSettingFavourites.OfferOptions(this)) BasisContentShareSetting.OfferShare(this);
                return;
            }

            T target = ResetDefaultValue;
            string label = Descriptor && !string.IsNullOrEmpty(Descriptor.Title) ? Descriptor.Title : "this value";

            BasisMenuBase<BasisMainMenu> menu = BasisMenuBase<BasisMainMenu>.Instance;
            if (menu == null)
            {
                // No menu to host a window — reset without asking rather than doing nothing.
                ApplyReset(target);
                return;
            }

            // OpenDialogue refuses while another modal is already up, and would leave that one in
            // Dialogue. Without this the options below would be grafted onto that unrelated window.
            if (menu.Dialogue != null) return;

            menu.OpenDialogue(
                BasisLocalization.Get("ui.panelOptions.title"),
                string.Format(BasisLocalization.Get("ui.panelOptions.body"), label),
                BasisLocalization.Get("ui.reset"),
                BasisLocalization.Get("ui.cancel"),
                confirmed =>
                {
                    if (confirmed) ApplyReset(target);
                });

            if (menu.Dialogue == null) return;
            AddPanelOptions(menu.Dialogue);
            BasisContentShareSetting.AddShareOption(this, menu.Dialogue);
            BasisSettingFavourites.AddOption(this, menu.Dialogue);
        }

        public override void ApplyResetToDefault()
        {
            if (!HasResetDefault) return;
            ApplyReset(ResetDefaultValue);
        }

        /// <summary>
        /// Adds whatever this control offers beyond a reset to its open options window. The third
        /// dialogue button is the only slot going spare, so a control gets one thing;
        /// <see cref="PanelSlider"/> spends it on the thumbstick bind.
        /// </summary>
        protected virtual void AddPanelOptions(BasisMenuDialoguePanel dialogue)
        {
        }

        /// <summary>
        /// Moves the control to the value and applies it. SetValue alone leaves the visual where it
        /// was — it never writes the underlying Slider/Dropdown — so the default would apply without
        /// the control visibly moving. SetValueWithoutNotify moves it without re-firing the live
        /// listener; the binding and callback are then invoked explicitly.
        /// </summary>
        protected virtual void ApplyReset(T target)
        {
            SetValueWithoutNotify(target);
            SettingsBinding?.SetValue(target);
            OnValueChanged?.Invoke(target);
            if (LiveFavouriteKey != null) BasisSettingFavourites.LiveChanged(LiveFavouriteKey);
        }

        /// <summary>
        /// Writes a value that came from somewhere other than this control — a thumbstick driving
        /// it (<see cref="BasisPanelJoystickBind"/>), say. Takes the same path as a reset: the
        /// control is moved without re-firing its own live listener, then the binding and callback
        /// are invoked, which is what a pointer does when it lets go.
        /// </summary>
        public void ApplyDrivenValue(T value) => ApplyReset(value);

        public bool ExcludeFromShare { get; set; }

        public override bool CanShareSetting => !ExcludeFromShare && SupportsResetGesture && (HasShareKey || SettingsBinding != null || !string.IsNullOrEmpty(ShareTitleKey) || (Descriptor != null && !string.IsNullOrEmpty(Descriptor.Title)));

        private T SharedValue => SettingsBinding != null ? SettingsBinding.RawValue : Value;

        public override bool TryGetShareValue(out string type, out string value, out string display)
        {
            if (SharesLocationOnly || HasHookedShareValue)
            {
                return base.TryGetShareValue(out type, out value, out display);
            }
            display = null;
            if (!CanShareSetting || !TryWriteShareValue(SharedValue, out type, out value))
            {
                type = null;
                value = null;
                return false;
            }
            display = FormatSettingValue(SharedValue);
            return true;
        }

        public override bool TryReadShareValue(string type, string value, out string shared, out string current, out bool unchanged)
        {
            shared = null;
            current = null;
            unchanged = false;
            if (SharesLocationOnly || HasHookedShareValue)
            {
                return base.TryReadShareValue(type, value, out shared, out current, out unchanged);
            }
            if (!CanShareSetting || !TryParseShareValue(type, value, out T parsed)) return false;
            T now = SharedValue;
            shared = FormatSettingValue(parsed);
            current = FormatSettingValue(now);
            unchanged = EqualityComparer<T>.Default.Equals(now, parsed);
            return true;
        }

        public override bool TryApplyShareValue(string type, string value)
        {
            if (SharesLocationOnly || HasHookedShareValue)
            {
                return base.TryApplyShareValue(type, value);
            }
            if (!CanShareSetting || !IsInteractable || !TryParseShareValue(type, value, out T parsed)) return false;
            ApplyDrivenValue(parsed);
            return true;
        }

        protected virtual bool TryConformShareValue(ref T value) => true;

        private bool TryParseShareValue(string type, string value, out T parsed)
        {
            parsed = default;
            if (!ContentShareSetting.IsValidValue(type, value)) return false;
            object read;
            if (typeof(T) == typeof(bool) && type == ContentShareSetting.BoolType)
            {
                read = value == ContentShareSetting.TrueText;
            }
            else if (typeof(T) == typeof(float) && type == ContentShareSetting.NumberType && ContentShareSetting.TryReadNumber(value, out double number) && Math.Abs(number) <= float.MaxValue)
            {
                read = (float)number;
            }
            else if (typeof(T) == typeof(int) && type == ContentShareSetting.NumberType && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole))
            {
                read = whole;
            }
            else if (typeof(T) == typeof(string) && type == ContentShareSetting.TextType)
            {
                read = value;
            }
            else
            {
                return false;
            }
            parsed = (T)read;
            return TryConformShareValue(ref parsed);
        }

        private static bool TryWriteShareValue(T value, out string type, out string text)
        {
            switch (value)
            {
                case bool flag:
                    type = ContentShareSetting.BoolType;
                    text = ContentShareSetting.WriteBool(flag);
                    break;
                case float number:
                    type = ContentShareSetting.NumberType;
                    text = ContentShareSetting.WriteNumber(number);
                    break;
                case int whole:
                    type = ContentShareSetting.NumberType;
                    text = ContentShareSetting.WriteNumber(whole);
                    break;
                case string entry:
                    type = ContentShareSetting.TextType;
                    text = entry;
                    break;
                default:
                    type = null;
                    text = null;
                    return false;
            }
            return ContentShareSetting.IsValidValue(type, text);
        }

        public override bool TryDescribeSettingChange(out string label, out string currentText, out string defaultText)
        {
            label = null;
            currentText = null;
            defaultText = null;
            if (SettingsBinding == null && !_hasExplicitResetDefault) return false;

            // A bound control's stored value is the truth even while the page showing it is stale;
            // a callback-driven one — every control on the camera panel — only ever has what it shows.
            T current = SettingsBinding != null ? SettingsBinding.RawValue : Value;
            T standard = ResetDefaultValue;
            if (EqualityComparer<T>.Default.Equals(current, standard)) return false;

            label = Descriptor && !string.IsNullOrEmpty(Descriptor.Title) ? Descriptor.Title : BoundSettingKey;
            if (string.IsNullOrEmpty(label)) return false;

            currentText = FormatSettingValue(current);
            defaultText = FormatSettingValue(standard);
            return true;
        }

        /// <summary>
        /// Writes one of this control's values the way the control itself would show it, for the
        /// reset dialogue's change list. Controls with richer displays (slider units, dropdown
        /// labels) override this.
        /// </summary>
        protected virtual string FormatSettingValue(T value)
        {
            switch (value)
            {
                case bool boolValue:
                    return BasisLocalization.Get(boolValue ? "ui.on" : "ui.off");
                case float floatValue:
                    return floatValue.ToString("0.###", CultureInfo.InvariantCulture);
                default:
                    return value != null ? value.ToString() : string.Empty;
            }
        }
    }
}
