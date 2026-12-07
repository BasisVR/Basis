// Input: finding the local player's hands and fingers, reading the thumbsticks, triggers, keys and mouse (VR and desktop), opening and closing the menu, the desktop camera lock, and
// blocking the hand's own interactions while its menu is open.
// The menu holds it as _controls.

using System;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.BasisUI;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandColorPickerWidget;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSlots;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandControls
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandControls(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Thresholds ----
        private const float StickDebounceSeconds = 0.04f;
        private const float TriggerOn = 0.6f;
        private const float TriggerOff = 0.4f;

        // ---- Local player ----
        internal Animator _anim;
        private readonly Vector3[] _palm = new Vector3[2];   // per hand: the palm in the hand bone's space (FindPalm)
        private HumanBodyBones[] _fingerBones;
        internal float _scale = 1f;
        private float _pollAt;

        // ---- Sticks, triggers and keys (per hand) ----

        // ---- Desktop ----
        internal byte _tabHeld;
        internal Vector2 _mouseScreen;
        private byte _inputDenied;
        internal byte _lookLocked;                  // 1 while this script holds the LookRotation lock
        private byte _lockDenied;
        internal Vector2 _pointer;                  // desktop pointer, pixels from the screen centre (moved by the mouse while the camera is frozen)

        // Called from Start: the per-hand input state, and the names of the finger bones (the hands and palms are found later, by PollLocal).
        internal void InitInput()
        {
            _fingerBones = new HumanBodyBones[8];
            _fingerBones[0] = HumanBodyBones.LeftIndexProximal;
            _fingerBones[1] = HumanBodyBones.LeftMiddleProximal;
            _fingerBones[2] = HumanBodyBones.LeftRingProximal;
            _fingerBones[3] = HumanBodyBones.LeftLittleProximal;
            _fingerBones[4] = HumanBodyBones.RightIndexProximal;
            _fingerBones[5] = HumanBodyBones.RightMiddleProximal;
            _fingerBones[6] = HumanBodyBones.RightRingProximal;
            _fingerBones[7] = HumanBodyBones.RightLittleProximal;
            _menu._stick.InitStick();
            for (int hand = 0; hand < 2; hand++) _menu._hands[hand].CloseAt = -1f;
        }

        // ---- the local player's hands ----

        private void PollLocal()
        {
            _pollAt = Time.time + 0.5f;
            Animator an = FreehandPlayers.LocalAnimator(out float scale);
            if (an == null) { _anim = null; return; }
            _scale = scale > 0.01f ? scale : 1f;
            if (an != _anim)
            {
                _anim = an;
                _menu._input[0].Hand = FreehandPlayers.Bone(an, HumanBodyBones.LeftHand);
                _menu._input[1].Hand = FreehandPlayers.Bone(an, HumanBodyBones.RightHand);
                FindPalm(an, 0);
                FindPalm(an, 1);
            }
        }

        // The point the hand aims with, where its menu opens: the estimated tip of the index finger on the player's real controller (FreehandControllerPose, whatever the avatar's hand does,
        // e.g. under an IK override of a prop), scaled by the avatar's scale. Without a controller (desktop, no device holds the role) the palm of the avatar's hand.
        internal Vector3 PointerPosition(int hand)
        {
            FreehandControllerHand ch = hand == 0 ? FreehandControllerHand.Left : FreehandControllerHand.Right;
            if (FreehandControllerPose.TryGetFingertip(ch, _scale, out _, out Vector3 fingertip)) return fingertip;
            return AvatarPalmPosition(hand);
        }

        // Palm centre of the avatar's hand: 60% of the way from the wrist to the mean of the finger roots (as in GrabIK). The finger roots do not move within the hand,
        // so the palm is found once per avatar (FindPalm), in the hand bone's own space, and each frame is one transform call.
        private Vector3 AvatarPalmPosition(int hand)
        {
            return _menu._input[hand].Hand.TransformPoint(_palm[hand]);
        }

        // Called when the avatar changes: where the palm of the hand is, in the hand bone's space (zero, the wrist, without a hand or finger bones).
        private void FindPalm(Animator an, int hand)
        {
            _palm[hand] = Vector3.zero;
            Transform handBone = _menu._input[hand].Hand;
            if (handBone == null) return;
            Vector3 mean = Vector3.zero;
            int n = 0;
            for (int f = 0; f < 4; f++)
            {
                Transform t = FreehandPlayers.Bone(an, _fingerBones[hand * 4 + f]);
                if (t == null) continue;
                mean += handBone.InverseTransformPoint(t.position);
                n++;
            }
            if (n > 0) _palm[hand] = mean * (0.6f / n);
        }

        // ---- input (Tick: Basis' OnUpdate, see FreehandTick) ----

        internal void Tick()
        {
            if (!_menu._started) return;
            _menu.FollowGlyphStyle();
            _menu._propHost.ExpireProps();
            _menu._propText.PumpPropText();
            _menu._bigIcons.PumpIcons();
            _menu._settingsFile.TickSettings();
            _menu._mirror.TickSee();
            if (Time.time >= _pollAt) PollLocal();
            if (_anim == null)
            {
                CloseAll();
                _menu._stick.ClearQuiet(0);
                _menu._stick.ClearQuiet(1);
                return;
            }
            if (FreehandPlatform.IsDesktop)
            {
                _menu._stick.ClearQuiet(0);
                _menu._stick.ClearQuiet(1);
                UpdateDesktop();
            }
            else UpdateVr();
        }

        // Freezes / releases the camera rotation of the local player (movement is not touched) with the official lock API (FreehandLocks, LookRotation). Basis releases the
        // lock by itself when this script is disabled or destroyed and when the player respawns, so while the menu is open the lock is re-taken if it was lost.
        private void SetLookLocked(bool on)
        {
            if (_lockDenied == 1) return;
            try
            {
                if (on)
                {
                    if (!FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation)) FreehandLocks.Lock(FreehandPlayerLock.LookRotation);
                    _lookLocked = 1;
                }
                else if (_lookLocked == 1)
                {
                    FreehandLocks.Unlock(FreehandPlayerLock.LookRotation);
                    _lookLocked = 0;
                }
            }
            catch (Exception e)
            {
                _lockDenied = 1;
                BasisDebug.LogWarning("[FreehandMenu] The look lock cannot be used (permission refused?): " + e.Message, BasisDebug.LogTag.Input);
            }
        }

        internal void CloseAll()
        {
            _menu._slider.EndDrag(0);
            _menu._slider.EndDrag(1);
            if (_lookLocked == 1) SetLookLocked(false);
            for (int hand = 0; hand < 2; hand++)
            {
                _menu._hands[hand].Open = 0;
                _menu._hands[hand].Opened = 0;
            }
        }

        // VR: the thumbstick click of a hand opens / closes its menu; with the menu open, the trigger activates the hovered item.
        private void UpdateVr()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                if (_menu._input[hand].Hand == null)
                {
                    _menu._stick.ClearQuiet(hand);
                    continue;
                }
                FreehandControllerHand ch = hand == 0 ? FreehandControllerHand.Left : FreehandControllerHand.Right;
                // the thumbstick click, debounced (a worn stick chatters)
                bool stickRaw = FreehandControllerInput.GetButton(ch, FreehandButton.StickClick);
                bool stickDown = false;
                bool stickUp = false;
                if (stickRaw != (_menu._input[hand].StickDeb == 1) && Time.time - _menu._input[hand].StickDebT >= StickDebounceSeconds)
                {
                    _menu._input[hand].StickDeb = stickRaw ? (byte)1 : (byte)0;
                    _menu._input[hand].StickDebT = Time.time;
                    stickDown = stickRaw;
                    stickUp = !stickRaw;
                }
                if (stickDown && _menu._hands[hand].Open == 0 && !_menu._settings._open.StickOpens(hand)) stickDown = false;   // this stick does not open the menu (a stick that has opened it still closes it)
                if (stickDown && _menu._hands[hand].Open == 1 && _menu._slider.ResetPress(hand)) stickDown = false;   // on a slider page with a default the click asks to reset it, it does not close the menu
                if (stickDown || stickUp || _menu._hands[hand].CloseAt > 0f) MenuButton(hand, stickDown, stickUp);
                _menu._stick.ReadStick(hand, ch);   // Allow thumbstick select (UI/Input/FreehandStickInput.cs)
                _menu._stick.UpdateQuiet(hand, ch);   // with the menu open, the stick does not walk or turn the player
                // the trigger: only read while the menu is open
                if (_menu._hands[hand].Open == 1)
                {
                    float trig = FreehandControllerInput.GetTrigger(ch);
                    bool down = false;
                    if (_menu._input[hand].TrigOn == 0 && trig >= TriggerOn) { _menu._input[hand].TrigOn = 1; down = true; }
                    else if (_menu._input[hand].TrigOn == 1 && trig < TriggerOff) { _menu._input[hand].TrigOn = 0; _menu._org.ReleaseTrigger(hand); }
                    if (down) TriggerClick(hand);
                }
            }
            _menu._mainMenuHold.Update(false);
        }

        // Desktop: R = the thumbstick click of the right hand, the left mouse button = the trigger. TAB shows the cursor, which then does the pointing.
        private void UpdateDesktop()
        {
            if (_inputDenied == 1) return;
            bool rDown;
            bool mouseDown;
            bool middleDown;
            Vector2 delta;
            try
            {
                rDown = FreehandDesktopInput.RKey;
                _tabHeld = FreehandDesktopInput.TabKey ? (byte)1 : (byte)0;
                mouseDown = FreehandDesktopInput.MouseLeft;
                middleDown = FreehandDesktopInput.MouseMiddle;
                delta = FreehandDesktopInput.MouseDelta;
                if (_tabHeld == 1 && FreehandDesktopInput.HasMouse) _mouseScreen = FreehandDesktopInput.MousePosition;
            }
            catch (Exception e)
            {
                _inputDenied = 1;
                BasisDebug.LogWarning("[FreehandMenu] The keyboard / mouse cannot be read (permission refused?): " + e.Message, BasisDebug.LogTag.Input);
                return;
            }
            int hand = 1;
            bool rPressed = rDown && _menu._input[hand].RKeyOn == 0;
            if (BasisMainMenu.Instance != null) rPressed = false;   // Basis' main menu (and its hotbar) is open: R is for it
            if (rPressed && _menu._hands[hand].Open == 0 && !_menu._settings._open.RKey) rPressed = false;   // R does not open the menu (when it has opened it, R still closes it)
            MenuButton(hand, rPressed, !rDown && _menu._input[hand].RKeyOn == 1);
            _menu._mainMenuHold.Update(true);
            _menu._input[hand].RKeyOn = rDown ? (byte)1 : (byte)0;
            // the camera is frozen for as long as the menu is open (also during the short flash before it closes)
            SetLookLocked(_menu._hands[hand].Open == 1);
            if (_menu._hands[hand].Open == 1 && _lookLocked == 1 && _tabHeld == 0)
            {
                Camera pc = FreehandCamera.Main;
                if (pc != null)
                {
                    float hw = pc.pixelWidth * 0.5f;
                    float hh = pc.pixelHeight * 0.5f;
                    _pointer = _pointer + delta;
                    _pointer = new Vector2(Mathf.Clamp(Vector2.Dot(_pointer, Vector2.right), -hw, hw), Mathf.Clamp(Vector2.Dot(_pointer, Vector2.up), -hh, hh));
                }
            }
            if (mouseDown && _menu._input[hand].MouseOn == 0 && _menu._hands[hand].Open == 1) TriggerClick(hand);
            if (!mouseDown && _menu._input[hand].MouseOn == 1) _menu._org.ReleaseTrigger(hand);
            _menu._input[hand].MouseOn = mouseDown ? (byte)1 : (byte)0;
            if (middleDown && _menu._input[hand].MiddleOn == 0 && _menu._hands[hand].Open == 1) _menu._slider.ResetPress(hand);   // middle mouse button: Reset value on a slider page with a default
            _menu._input[hand].MiddleOn = middleDown ? (byte)1 : (byte)0;
        }

        // The API forces the menu of the hand: mode 0 toggles it, 1 opens it (nothing when it is open), 2 closes it (nothing when it is closed). It is as if the thumbstick was clicked, without
        // the hold-and-release part (a button held later does not activate an item).
        internal void ForceMenu(int hand, int mode)
        {
            if (mode == 1 && _menu._hands[hand].Open == 1) return;
            if (mode == 2 && _menu._hands[hand].Open == 0) return;
            MenuButton(hand, true, false);
            _menu._hands[hand].Opened = 0;
        }

        // Hold-and-release (the Alyx weapon switch): whether releasing the button over the hovered item activates it. Only on the circular layouts, where the items are arranged around < Back:
        // Radial, the Up-to-Down Radial, Cardinal and "Center and sides" (the main menu); never on the linear ones (Vertical, Horizontal, Settings). Never on < Back either: a menu opens
        // centred, so the hand was not on < Back when the button went down. Never when "Alyx-style weapon switch" (Options) is OFF.
        internal bool ReleaseActivates(int hand)
        {
            if (_menu._settings._options.HoldClick == 0) return false;
            int lay = _menu._layout.PageLayout(hand);
            if (lay != LayRadial && lay != LayUpDown && lay != LayCardinal && lay != LaySides) return false;
            return _menu._hands[hand].Hover != SlotBack;
        }

        // The thumbstick (R) of the hand. Pressing opens the menu, or closes it when it is open (the trigger activates items now). If this press OPENED the menu and the button is
        // released while an item is hovered, that item is activated; unless it opens a page or is < Back the menu closes MenuAfterSeconds later. Released on nothing, the menu stays open.
        private void MenuButton(int hand, bool down, bool up)
        {
            if (down)
            {
                _menu._input[hand].CloseOnRelease = 0;
                _menu._hands[hand].CloseAt = -1f;
                _menu._hands[hand].Flash = -1;
                if (_menu._hands[hand].Open == 1)
                {
                    _menu._hands[hand].Open = 0;
                    _menu._hands[hand].Opened = 0;
                }
                else
                {
                    _menu._hands[hand].Open = 1;
                    _menu._hands[hand].Opened = 1;
                    _pointer = Vector2.zero;
                    _menu._stick.StickRearm(hand);
                    _menu._input[hand].TrigOn = 0;
                    if (!FreehandPlatform.IsDesktop && FreehandControllerInput.GetTrigger(hand == 0 ? FreehandControllerHand.Left : FreehandControllerHand.Right) >= TriggerOn) _menu._input[hand].TrigOn = 1;   // a trigger already held when the menu opens is not a click
                }
            }
            else if (_menu._hands[hand].Opened == 1 && up)
            {
                _menu._hands[hand].Opened = 0;
                // a "settings" page (rows of label + value) has no hold-and-release: releasing the button over a row does nothing
                if (_menu._hands[hand].Open == 1 && _menu._hands[hand].Hover >= 0 && ReleaseActivates(hand) && !(_menu._nav.PageKind(hand) != KindMain && (_menu._layout.PageLayout(hand) == LaySettings || _menu._nav.IsSliderPage(hand))) && _menu._hands[hand].Hover != SlotStar && _menu._hands[hand].Hover != SlotLeft && _menu._hands[hand].Hover != SlotRight && _menu._hands[hand].Hover != SlotClose)
                {
                    int item = _menu._hands[hand].Hover;
                    bool keepOpen = _menu._router.Activate(hand, item);
                    _menu._propEvents.SendRelease(hand);   // hold-and-release: a prop item gets Press and Release on the same frame, in that order
                    if (!keepOpen)
                    {
                        _menu._hands[hand].CloseAt = Time.time + MenuAfterSeconds;
                        _menu._hands[hand].Flash = item;
                        _menu._hands[hand].FlashT = Time.time;
                        _menu._mirror.MirrorClick(hand, item, 2);
                    }
                }
            }
            if (_menu._hands[hand].CloseAt > 0f && Time.time >= _menu._hands[hand].CloseAt)
            {
                _menu._hands[hand].CloseAt = -1f;
                _menu._hands[hand].Flash = -1;
                _menu._hands[hand].Open = 0;
            }
        }

        // The trigger (left mouse button) on the hovered item; the menu stays open.
        private void TriggerClick(int hand)
        {
            if (_menu._hands[hand].Hover < 0 || _menu._hands[hand].Flash >= 0) return;
            _menu._hands[hand].Opened = 0;
            int slot = _menu._hands[hand].Hover;
            if (_menu._org.OrgTopPage(hand) && _menu._org.EditPress(hand, slot)) return;   // edit mode: the handle starts a drag, the "x" takes an item out of its group
            if (_menu._nav.IsColorPage(hand) && (slot == 0 || slot == 2))
            {
                _menu._router.Click(hand, slot);
                _menu._input[hand].Drag = 1;            // the hue / the chroma (and lightness) follows the aim while the trigger / mouse button stays held
                _menu._input[hand].DragSlot = (byte)_menu._colorPicker.ColorDragPart(hand, slot);
                _menu._input[hand].DragAt = 0f;
                _menu._input[hand].DragSet = 0;
                return;
            }
            if (_menu._nav.IsSliderPage(hand) && slot == 1)
            {
                _menu._router.Click(hand, slot);
                _menu._slider.StartDrag(hand);   // the value follows the aim while the trigger / mouse button stays held
                return;
            }
            byte closeOnRelease = PropItemClosesOnRelease(hand, slot) ? (byte)1 : (byte)0;
            if (!_menu._router.Activate(hand, slot))
            {
                _menu._input[hand].CloseOnRelease = closeOnRelease;
                _menu._nav._pulseT[hand * Slots + slot] = Time.time;
                _menu._mirror.MirrorClick(hand, slot, 1);
            }
        }

        // A clickable item of a prop's menu with CloseMenuOnRelease (and not one that opens a sub-menu).
        private bool PropItemClosesOnRelease(int hand, int slot)
        {
            if (_menu._nav.PageKind(hand) != KindProp || !_menu._nav.PageValid(hand) || slot >= SlotBack || slot >= _menu._router.ItemCount(hand)) return false;
            int at = _menu._nav.PageArg(hand) * FreehandPropHost.MaxItems + _menu._menus.RealItem(hand, slot);
            int flags = _menu._registry.Flags[at];
            return (flags & (FreehandMenuRegistry.FlagCloseOnRelease | FreehandMenuRegistry.FlagNoClick | FreehandMenuRegistry.FlagSub | FreehandMenuRegistry.FlagSlider | FreehandMenuRegistry.FlagHidden | FreehandMenuRegistry.FlagInvisible)) == FreehandMenuRegistry.FlagCloseOnRelease;
        }

        // The trigger / left mouse button went up: when it had clicked an item with CloseMenuOnRelease (after that item's Release event), the menu of the hand closes.
        internal void CloseAfterRelease(int hand)
        {
            if (_menu._input[hand].CloseOnRelease == 0) return;
            _menu._input[hand].CloseOnRelease = 0;
            ForceMenu(hand, 2);
        }

        // While a menu is open its hand does not act on the world: no pointer ray (so nothing is hovered or selected by it) and no pickups (grabs, jiggle bones, proximity hover).
        // Through Basis' hand blocks (Basis/FreehandHandBlocks.cs). Released when the menu closes, and by Basis when this script is disabled.
        internal void SetHandBlock(int hand, bool on)
        {
            if ((_menu._input[hand].Blocked == 1) == on) return;
            _menu._input[hand].Blocked = on ? (byte)1 : (byte)0;
            try
            {
                // desktop: the camera pointer counts as the player's DOMINANT hand (which may be the left one), and the desktop menu lives on hand 1: block both hands there
                int target = FreehandPlatform.IsDesktop ? FreehandHandBlocks.Both : hand;
                if (on) FreehandHandBlocks.Block(target, BasisHandBlockKind.Raycast | BasisHandBlockKind.Pickup);
                else FreehandHandBlocks.Unblock(target, BasisHandBlockKind.Raycast | BasisHandBlockKind.Pickup);
            }
            catch (Exception e) { BasisDebug.LogWarningOnce("[FreehandMenu] The hand block failed: " + e.Message, BasisDebug.LogTag.Input); }
        }
    }
}
