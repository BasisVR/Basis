// Hold main menu button down to open Freehand menu (Basis' Settings > Freehand menu, FreehandOpenSettings.HoldMainMenu): holding the button that opens Basis' main menu for HoldSeconds
// toggles the Freehand menu of the hand that button is on. In VR that is the hand of the role the main menu action is bound to (FreehandControllerInput.GetMainMenuButton); a button on
// anything that is not a controller (the Escape key, a tracker) belongs to the right hand.
// Basis' own menu is not touched by a short press. A long press cannot keep it from reacting, as that is Basis' code: on the desktop it has opened on the press and is closed again when the
// hold is recognised; in VR it opens on the release, and is closed again in the next few frames.
using UnityEngine;
using Basis.BasisUI;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandMainMenuHold
    {
        internal const float HoldSeconds = 0.25f;
        private const int CloseFrames = 3;

        private readonly FreehandMenuCore _menu;
        private bool _down;
        private bool _armed;            // the press started while Basis' main menu was closed (a press that closes it is not a hold)
        private bool _fired;
        private float _since;
        private int _hand = 1;
        private int _closeUntilFrame = -1;
        private bool _basisOpenBefore;
        private bool _desktop;
        private bool _hiddenByUs;       // desktop: Basis' menu was hidden on the press, to be shown again if the press turns out to be a tap
        private bool _closedByBasis;     // Basis' menu opening on this press has already closed the Freehand menu (the hold then has nothing left to close)

        internal FreehandMainMenuHold(FreehandMenuCore menu)
        {
            _menu = menu;
            BasisMainMenu.OpenStateChanged += OnBasisMenuState;
        }

        internal void Dispose()
        {
            BasisMainMenu.OpenStateChanged -= OnBasisMenuState;
        }

        // Runs inside Basis' own Open(), so the menu is dealt with before a frame is drawn: no flash.
        // VR: Basis opens on the release of a long press -> closed again at once. Desktop: Basis opens on the press, before we know if it is a hold -> hidden until we know.
        private void OnBasisMenuState(bool open)
        {
            if (!open || _menu == null || _menu._settings == null || !_menu._settings._open.HoldMainMenu) return;
            if (_desktop)
            {
                if (_basisOpenBefore || !FreehandDesktopInput.MainMenuKey) return;   // not the press of a button that was up
                BasisMainMenu.HideTemporarily(null);
                _hiddenByUs = true;
            }
            else if (_fired && (_down || Time.frameCount <= _closeUntilFrame))
            {
                BasisMainMenu.Close();
            }
        }

        // Every frame, after the menu buttons: desktop is the key, otherwise the controller button.
        internal void Update(bool desktop)
        {
            bool pressed;
            int hand = 1;
            _desktop = desktop;
            if (desktop)
            {
                pressed = FreehandDesktopInput.MainMenuKey;
            }
            else
            {
                pressed = FreehandControllerInput.GetMainMenuButton(out FreehandControllerHand ch);
                hand = (int)ch;
            }
            if (!_menu._settings._open.HoldMainMenu)
            {
                _down = false;
                pressed = false;
            }
            if (pressed && !_down)
            {
                _down = true;
                _fired = false;
                _since = Time.unscaledTime;
                _hand = hand;
                _armed = !_basisOpenBefore;
                _closedByBasis = false;
            }
            else if (pressed && _armed && !_fired && Time.unscaledTime - _since >= HoldSeconds)
            {
                _fired = true;
                _hiddenByUs = false;
                if (desktop && BasisMainMenu.Instance != null) BasisMainMenu.Close();   // Basis opened its menu on the press
                if (!_closedByBasis) _menu._controls.ForceMenu(_hand, 0);
            }
            else if (!pressed && _down)
            {
                _down = false;
                if (_hiddenByUs && !_fired && BasisMainMenu.Instance != null) BasisMainMenu.RestoreFromHide();   // a tap: the menu is Basis' own
                _hiddenByUs = false;
                if (_fired && !desktop) _closeUntilFrame = Time.frameCount + CloseFrames;   // Basis opens its menu on the release
            }
            if (Time.frameCount <= _closeUntilFrame && BasisMainMenu.Instance != null) BasisMainMenu.Close();
            bool basisOpen = BasisMainMenu.Instance != null;
            // Whenever Basis' main menu opens, no Freehand menu stays open (except for the open Basis itself does at the end of our own long press, which is closed again).
            if (basisOpen && !_basisOpenBefore && !(_fired && (_down || Time.frameCount <= _closeUntilFrame)))
            {
                if (_down && (_menu._hands[0].Open == 1 || _menu._hands[1].Open == 1)) _closedByBasis = true;
                _menu._controls.CloseAll();
            }
            _basisOpenBefore = basisOpen;
        }
    }
}
