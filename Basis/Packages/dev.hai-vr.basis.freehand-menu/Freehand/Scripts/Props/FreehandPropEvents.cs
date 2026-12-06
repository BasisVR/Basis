// The interaction events of the props' items (BasisFreehandMenuShim.PumpEvents, to the items' listeners): Press, Release, HoverStart, HoverEnd.
//  - Press: every clickable item of a prop, when it is activated (the trigger / left mouse button, or the hold-and-release of the thumbstick / R). Unclickable and hidden items never activate.
//  - Release: when the button that pressed the item goes up (the trigger / mouse button), or when the menu of that hand closes first (the trigger is no longer read then).
//    The hold-and-release of the thumbstick (R) gives Press and Release on the same frame, in that order. Only items with an OnRelease listener (the shim filters).
//  - HoverStart / HoverEnd: the hovered item of a prop page, however it is hovered (the aim, the pointer, the thumbstick). Closing the menu, going back, or opening another page or sub-menu ends
//    the hover. Hidden / HiddenButTakesSpace items are never hovered; Unclickable items are. Only items with an OnHoverStart / OnHoverEnd listener (the shim filters).
// The shim object and the id are kept (not the registration index), so the events go to the right prop even when the registrations move.
// The menu holds it as _propEvents.

using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSlots;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandPropEvents
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandPropEvents(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        private readonly BasisFreehandMenuShim[] _heldShim = new BasisFreehandMenuShim[2];   // per hand: the prop item pressed by the trigger / mouse button, released when it goes up
        private readonly string[] _heldId = new string[2];
        private readonly FreehandHand[] _heldHand = new FreehandHand[2];
        private readonly BasisFreehandMenuShim[] _hovShim = new BasisFreehandMenuShim[2];    // per hand: the prop item hovered now (null: none)
        private readonly string[] _hovId = new string[2];
        private readonly FreehandHand[] _hovHand = new FreehandHand[2];

        // The prop's item was activated: Press, and the item is held until the button goes up.
        internal void SendPress(int hand, int propIndex, int slot)
        {
            SendPressAt(hand, propIndex, _menu._menus.RealItem(hand, slot));
        }

        // The same for item j of registry place reg (the row of an HVR Freehand Menu Item shows one item of an avatar's menu on the Avatar page).
        internal void SendPressAt(int hand, int reg, int j)
        {
            SendRelease(hand);   // (another item was still held: it is released first)
            string id = _menu._registry.ItemId[reg * MaxItems + j];
            FreehandHand apiHand = _menu._propHost.ModeName(hand);
            _menu._registry.Prop[reg].PushInteraction(id, apiHand, FreehandInteractionEventType.Press);
            _heldShim[hand] = _menu._registry.Prop[reg];
            _heldId[hand] = id;
            _heldHand[hand] = apiHand;
        }

        // The button that pressed a prop item went up (or the menu closed while it was held).
        internal void SendRelease(int hand)
        {
            if (_heldShim[hand] == null) return;
            BasisFreehandMenuShim shim = _heldShim[hand];
            _heldShim[hand] = null;
            shim.PushInteraction(_heldId[hand], _heldHand[hand], FreehandInteractionEventType.Release);
            _heldId[hand] = null;
        }

        // Every frame (OnBeforeRender, after the hover is known), for each hand: HoverEnd / HoverStart when the hovered prop item changes, Release when the menu is closed.
        internal void UpdateInteractions()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                bool shown = _menu._hands[hand].Open == 1 && _menu._hands[hand].Drawn == 1;
                if (!shown && !FreehandPlatform.IsDesktop) SendRelease(hand);   // VR: the trigger is not read while the menu is closed (desktop: the mouse button still is)
                BasisFreehandMenuShim shim = null;
                string id = null;
                int slot = _menu._hands[hand].Hover;
                if (shown && slot >= 0 && slot < SlotBack && _menu._nav.PageKind(hand) == KindProp && _menu._nav.PageValid(hand) && slot < _menu._router.ItemCount(hand))
                {
                    int propIndex = _menu._nav.PageArg(hand);
                    int at = propIndex * MaxItems + _menu._menus.RealItem(hand, slot);
                    if (_menu._registry.Prop[propIndex] != null && (_menu._registry.Flags[at] & (FlagHidden | FlagInvisible)) == 0)
                    {
                        shim = _menu._registry.Prop[propIndex];
                        id = _menu._registry.ItemId[at];
                    }
                }
                if (shim == _hovShim[hand] && id == _hovId[hand]) continue;
                if (_hovShim[hand] != null) _hovShim[hand].PushInteraction(_hovId[hand], _hovHand[hand], FreehandInteractionEventType.HoverEnd);
                _hovShim[hand] = shim;
                _hovId[hand] = id;
                _hovHand[hand] = _menu._propHost.ModeName(hand);
                if (shim != null) shim.PushInteraction(id, _hovHand[hand], FreehandInteractionEventType.HoverStart);
            }
        }
    }
}
