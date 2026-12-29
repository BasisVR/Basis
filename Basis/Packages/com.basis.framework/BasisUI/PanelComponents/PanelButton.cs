using System;
using Basis.BTween;
using Basis.BasisUI.Styling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public class PanelButton : PanelComponent, IPointerDownHandler, IPointerUpHandler
    {
        private bool _isHovered, _isPressed, _wasPressed;
        private Vector4 _restPadding;
        private PanelIconHover _iconHover;

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (_isHovered) return;
            _isHovered = true;
            Resize();
            _iconHover?.SetHovered(true);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            base.OnPointerExit(eventData);
            if (!_isHovered) return;
            _isHovered = false;
            Resize();
            _iconHover?.SetHovered(false);
        }

        /// <summary>
        /// Adds the <see cref="PanelIconHover"/> pop to this button's icon. Opt-in, so buttons that
        /// are built around their icon can use it without every dense panel row moving as well.
        /// </summary>
        public void EnableIconHoverAnimation()
        {
            _iconHover ??= new PanelIconHover();
            _iconHover.Bind(Descriptor);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _isHovered = false;
            SetPressed(false);
            _wasPressed = false;
            UiMotion.Settle(transform);
            _iconHover?.Cancel();
        }
        /// <summary>The size for what the pointer is doing. However wide a button is, it goes in by the same amount.</summary>
        private void Resize()
        {
            float width = rectTransform.rect.width;
            float press = width > 0f ? Mathf.Min(UiLook.PressDepth / width, UiLook.LargestPress) : UiLook.LargestPress;
            UiMotion.Scale(transform, _isPressed ? 1f - press : _isHovered ? UiLook.HoverScale : 1f);
        }
        /// <summary>A button that has gone in still answers where it was, so a press at its edge is not lost.</summary>
        private void SetPressed(bool pressed)
        {
            if (_isPressed == pressed)
            {
                return;
            }
            _isPressed = pressed;
            Graphic area = ButtonComponent != null ? ButtonComponent.targetGraphic : null;
            if (area == null)
            {
                return;
            }
            if (pressed)
            {
                _restPadding = area.raycastPadding;
                area.raycastPadding = _restPadding - Vector4.one * UiLook.PressDepth;
            }
            else
            {
                area.raycastPadding = _restPadding;
            }
        }
        public static class ButtonStyles
        {
            public static string Default => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Button.prefab";
            public static string Tab => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Button - Tab Variant.prefab";
            public static string Hotbar => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Button - Hotbar Variant.prefab";
            public static string Avatar => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Button - Avatar Variant.prefab";
            public static string Prop => "Packages/com.basis.sdk/Prefabs/Panel Elements/PE Button - Library Variant.prefab";
            public static string StandardButton => "Packages/com.basis.sdk/Prefabs/Panel Elements/Button Standard Variant.prefab";
            public static string AcceptButton => "Packages/com.basis.sdk/Prefabs/Panel Elements/Button Yes Variant.prefab";
            public static string CancelButton => "Packages/com.basis.sdk/Prefabs/Panel Elements/Cancel Button Variant.prefab";
            public static string ExitButton => "Packages/com.basis.sdk/Prefabs/Panel Elements/Close Button.prefab";
            public static string ExitButtonOverlay => "Packages/com.basis.sdk/Prefabs/Panel Elements/Close Button - Modal.prefab";
        }

        private PanelButton() { }

        public Button ButtonComponent;
        public UiStyleButton ButtonStyling;

        protected override Selectable InteractableTarget => ButtonComponent;

        /// <summary>See <see cref="UiStyleButton.KeepsFrame"/>.</summary>
        public void KeepFrameWhenDisabled()
        {
            if (ButtonStyling != null)
            {
                ButtonStyling.KeepsFrame = true;
                ButtonStyling.ApplyActiveStyle();
            }
        }

        public override void SetInteractable(bool interactable, string disabledReason = null)
        {
            base.SetInteractable(interactable, disabledReason);
            if (ButtonStyling != null && ButtonStyling.KeepsFrame)
            {
                ButtonStyling.ApplyActiveStyle();
            }
        }

        public Action OnClicked;
        public Action OnPressed;
        public Action OnReleased;

        /// <summary>
        /// Optional "put this back" action. Assigning it opts the button into the shared reset
        /// gesture — right click on desktop, thumbstick click in VR — the same way a slider or
        /// toggle offers its default back. See <see cref="BasisPanelResetGesture"/>.
        /// </summary>
        public Action OnResetRequested;

        protected bool _iconIsAddressable;

        public override bool HasResetDefault => OnResetRequested != null;

        public override bool HasPanelOptions => HasResetDefault || BasisContentShareSetting.CanOffer(this);

        public bool ExcludeFromShare { get; set; }

        public override bool CanShareSetting => !ExcludeFromShare && (HasShareKey || BasisMenuLocation.IsNamedByTitle(this));

        public override void RequestReset()
        {
            if (OnResetRequested != null)
            {
                OnResetRequested();
                return;
            }
            BasisContentShareSetting.OfferShare(this);
        }

        /// <summary>
        /// Writes the default straight in for a section or page reset that has already asked.
        /// Without it a section reset reaches this button and does nothing.
        /// </summary>
        public Action OnApplyResetToDefault;

        public override void ApplyResetToDefault() => OnApplyResetToDefault?.Invoke();

        public delegate bool SettingChangeDescriber(out string label, out string currentText, out string defaultText);

        /// <summary>Lets a reset dialogue list what this button would put back.</summary>
        public SettingChangeDescriber DescribeSettingChange;

        public override bool TryDescribeSettingChange(out string label, out string currentText, out string defaultText)
        {
            if (DescribeSettingChange != null)
            {
                return DescribeSettingChange(out label, out currentText, out defaultText);
            }
            return base.TryDescribeSettingChange(out label, out currentText, out defaultText);
        }


        public static PanelButton CreateNew(Component parent)
            => CreateNew<PanelButton>(ButtonStyles.Default, parent);

        public static PanelButton CreateNew(string style, Component parent)
            => CreateNew<PanelButton>(style, parent);


        public void SetIcon(Sprite icon, bool isAddressable)
        {
            Descriptor.SetIcon(icon);
            _iconIsAddressable = isAddressable;
        }

        public void SetIcon(string iconAddress)
        {
            if (string.IsNullOrEmpty(iconAddress)) return;
            Descriptor.SetIcon(AddressableAssets.GetSprite(iconAddress));
            _iconIsAddressable = true;
        }

        public override void OnCreateEvent()
        {
            base.OnCreateEvent();
            ButtonComponent.onClick.AddListener(OnClick);
        }

        public virtual void OnClick()
        {
            if (!_wasPressed)
            {
                UIAnimations.PunchScale(transform);
            }
            _wasPressed = false;
            OnClicked?.Invoke();
        }

        public virtual void OnPointerDown(PointerEventData eventData)
        {
            if (!IsInteractable) return;
            SetPressed(true);
            _wasPressed = true;
            Resize();
            OnPressed?.Invoke();
        }

        public virtual void OnPointerUp(PointerEventData eventData)
        {
            if (_isPressed)
            {
                SetPressed(false);
                Resize();
            }
            OnReleased?.Invoke();
        }

        /// <summary>
        /// Set this button active until the given element is released.
        /// </summary>
        public void BindActiveStateToAddressablesInstance(IAddressableInstance instance)
        {
            ButtonStyling.ShowIndicator(true);
            PanelMarker.Show(this);
            instance.OnInstanceReleased += () =>
            {
                PanelMarker.Hide(this);
                ButtonStyling.ShowIndicator(false);
            };
        }

        public override void OnReleaseEvent()
        {
            base.OnReleaseEvent();
        }
        public LayoutElement Layout
        {
            get
            {
                if (!_layout) _layout = GetComponent<LayoutElement>();
                return _layout;
            }
        }
        private LayoutElement _layout;
        public void SetSize(Vector2 size)
        {
            rectTransform.sizeDelta = size;

            Layout.minWidth = size.x;
            Layout.minHeight = size.y;
            Layout.preferredWidth = size.x;
            Layout.preferredHeight = size.y;
        }

        public void SetHeight(float height)
        {
            rectTransform.sizeDelta = new Vector2(rectTransform.sizeDelta.x, height);
            Layout.minHeight = height;
            Layout.preferredHeight = height;
        }

        public void SetWidth(float width)
        {
            rectTransform.sizeDelta = new Vector2(width, rectTransform.sizeDelta.y);
            Layout.minWidth = width;
            Layout.preferredWidth = width;
        }

    }
}
