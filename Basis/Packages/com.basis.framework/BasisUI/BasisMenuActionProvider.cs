using System;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>The part of the main menu a provider's button belongs to, in the order they are shown.</summary>
    public enum BasisMenuGroup
    {
        /// <summary>The bar itself, for what is always there.</summary>
        Core,
        /// <summary>Items the player pinned.</summary>
        Props,
        /// <summary>What is in the world right now, such as a camera or a mirror.</summary>
        World,
        /// <summary>What packages and content add.</summary>
        AddOns,
    }

    public abstract class BasisMenuActionProvider<TMenu> :
        IComparable<BasisMenuActionProvider<TMenu>>
        where TMenu : BasisMenuBase<TMenu>
    {
        public int CompareTo(BasisMenuActionProvider<TMenu> target)
        {
            if (Order < target.Order) return -1;
            if (Order > target.Order) return 1;
            return string.CompareOrdinal(Title, target.Title);
        }
        public abstract bool Hidden { get; }
        public abstract string Title { get; }
        public abstract string IconAddress { get; }
        public abstract int Order { get; }
        public abstract void RunAction();
        /// <summary>Where the button goes. What the framework brings itself is on the bar, everything else is an add-on unless it says otherwise.</summary>
        public virtual BasisMenuGroup MenuGroup => GetType().Assembly == typeof(BasisMenuGroup).Assembly ? BasisMenuGroup.Core : BasisMenuGroup.AddOns;

        public BasisMenuBase<TMenu> BoundMenu { get; private set; }
        public PanelButton BoundButton { get; private set; }

        public virtual void BindToButton(BasisMenuBase<TMenu> menu, PanelButton button)
        {
            BoundMenu = menu;
            BoundButton = button;

            BoundButton.OnClicked += () =>
            {
                if (!BoundMenu.Dialogue || !BoundMenu.Dialogue.BlocksOtherActions) RunAction();
            };
            if (this is BasisMenuActionProvider<BasisMainMenu> main) BasisSettingFavourites.BindMenuOptions(main, button);
        }
        public virtual string FavouriteKey => "menu." + GetType().Name;
        public virtual string FavouriteTitle => Title;
        public virtual bool FavouriteIsToggle => false;
        public virtual bool FavouriteOn => false;
        public virtual void SetFavouriteOn(bool on)
        {
        }
        public virtual bool CanRemoveFromMenu => false;
        public virtual void RemoveFromMenu()
        {
        }

        public virtual void OnButtonCreated(PanelButton button)
        {
        }

        /// <summary>
        /// Called when this provider's active menu panel is being released
        /// (e.g. when switching to another provider's tab).
        /// Override to unsubscribe from events or perform cleanup.
        /// </summary>
        public virtual void OnReleaseEvent()
        {
        }
    }
}
