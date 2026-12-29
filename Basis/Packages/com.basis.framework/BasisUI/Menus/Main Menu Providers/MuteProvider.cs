#if !BASIS_DISABLE_MICROPHONE
using Basis.BasisUI.Styling;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using UnityEngine;

namespace Basis.BasisUI
{
    public class MuteProvider : BasisMenuActionProvider<BasisMainMenu>
    {
        [RuntimeInitializeOnLoadMethod]
        public static void AddToMenu()
        {
            BasisMenuBase<BasisMainMenu>.AddProvider(new MuteProvider());
            BasisLocalMicrophoneDriver.OnPausedAction -= OnFavouriteChanged;
            BasisLocalMicrophoneDriver.OnPausedAction += OnFavouriteChanged;
        }
        private static void OnFavouriteChanged(bool isMuted) => BasisSettingFavourites.MenuChanged();
        public override string FavouriteTitle => BasisLocalization.Get("menu.provider.mute");
        public override bool FavouriteIsToggle => true;
        public override bool FavouriteOn => BasisLocalMicrophoneDriver.isPaused;
        public override void SetFavouriteOn(bool on)
        {
            if (BasisLocalMicrophoneDriver.isPaused != on) BasisLocalMicrophoneDriver.ToggleIsPaused();
        }

        public override string Title => BasisLocalization.Get(BasisLocalMicrophoneDriver.isPaused ? "menu.provider.unmute" : "menu.provider.mute");
        public override string IconAddress => BasisLocalMicrophoneDriver.isPaused
            ? AddressableAssets.Sprites.MicrophoneMute
            : AddressableAssets.Sprites.Microphone;
        public override int Order => 0; // first — in front of Settings
        public override bool Hidden => false;

        public override void RunAction()
        {
            BasisLocalMicrophoneDriver.ToggleIsPaused();
        }

        public override void OnButtonCreated(PanelButton button)
        {
            // Unsubscribe first to prevent duplicate subscriptions across menu open/close cycles
            BasisLocalMicrophoneDriver.OnPausedAction -= OnMuteChanged;
            BasisLocalMicrophoneDriver.OnPausedAction += OnMuteChanged;
            BasisLocalMicrophoneIconDriver.OnColorChanged -= OnMicrophoneColorChanged;
            BasisLocalMicrophoneIconDriver.OnColorChanged += OnMicrophoneColorChanged;
            UiStyleSettings.Updated -= Recolor;
            UiStyleSettings.Updated += Recolor;

            UpdateButtonVisuals(button, BasisLocalMicrophoneDriver.isPaused);

            // Half the normal hotbar button width — a compact mute button (like Exit).
            float width = button.rectTransform.sizeDelta.x;
            if (width > 0f) button.SetWidth(width * 0.5f);
        }

        private void OnMuteChanged(bool isMuted)
        {
            if (BoundButton == null)
            {
                return;
            }

            UpdateButtonVisuals(BoundButton, isMuted);
        }

        private void Recolor()
        {
            if (BoundButton != null && !BoundButton.IsReleased)
            {
                ApplyColor(BoundButton, BasisLocalMicrophoneDriver.isPaused);
            }
        }

        private void OnMicrophoneColorChanged(Color color)
        {
            BasisDeviceManagement.EnqueueOnMainThread(() =>
            {
                if (BoundButton == null || BoundButton.IsReleased)
                {
                    return;
                }

                ApplyColor(BoundButton, BasisLocalMicrophoneDriver.isPaused);
            });
        }

        private void UpdateButtonVisuals(PanelButton button, bool isMuted)
        {
            string icon = isMuted
                ? AddressableAssets.Sprites.MicrophoneMute
                : AddressableAssets.Sprites.Microphone;

            button.SetIcon(icon);
            button.Descriptor.SetTitle(BasisLocalization.Get(isMuted ? "menu.provider.unmute" : "menu.provider.mute"));
            ApplyColor(button, isMuted);
        }

        private static void ApplyColor(PanelButton button, bool isMuted)
        {
            Color color = isMuted ? UiColors.Or(UiColorSlot.Muted, BasisVoiceColors.Muted) : BasisLocalMicrophoneIconDriver.LastColor;
            button.Descriptor.IconImage.color = color;
            button.Descriptor.TitleLabel.color = color;
        }
    }
}
#endif
