using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// This is the backing data that supports and manages the MenuInstance in the scene.
    /// </summary>
    [AutoStaticsCleanup]
    [Serializable]
    public abstract partial class BasisMenuBase<TMenu> where TMenu : BasisMenuBase<TMenu>
    {

        public static implicit operator bool(BasisMenuBase<TMenu> menu) => menu != null;

        #region Providers

        public static List<BasisMenuActionProvider<TMenu>> Providers = new();

        private static readonly HashSet<Type> SuppressedProviderTypes = new();

        /// <summary>
        /// Parent component used containing Action Provider buttons.
        /// </summary>
        public abstract Component ProviderButtonParent { get; }

        /// <summary>
        /// All current buttons used by the ActionProviders.
        /// </summary>
        public List<PanelButton> ProviderButtons = new();

        /// <summary>
        /// Add a provider that will supply an action through a button press on this menu.
        /// </summary>
        public static void AddProvider(BasisMenuActionProvider<TMenu> provider)
        {
            if (provider == null || SuppressedProviderTypes.Contains(provider.GetType())) return;
            Providers.Add(provider);
            Providers.Sort();
            if (Instance) Instance.BindProvidersToButtons();
        }

        /// <summary>
        /// Remove a provider, removing its button on this menu as well.
        /// </summary>
        public static void RemoveProvider(BasisMenuActionProvider<TMenu> provider)
        {
            Providers.Remove(provider);
            Providers.Sort();
            if (Instance) Instance.BindProvidersToButtons();
        }

        /// <summary>
        /// Prevent a provider type from appearing on this menu, regardless of when its
        /// registrar runs. Order-independent: removes the provider if already present and
        /// blocks any later registration, rebinding the menu if it is open.
        /// </summary>
        public static void SuppressProvider<T>() where T : BasisMenuActionProvider<TMenu>
            => SuppressProvider(typeof(T));

        public static void SuppressProvider(Type providerType)
        {
            if (providerType == null)
            {
                BasisDebug.LogError("SuppressProvider was called with a null providerType; nothing suppressed.");
                return;
            }

            SuppressedProviderTypes.Add(providerType);

            if (Providers.RemoveAll(p => providerType.IsInstanceOfType(p)) > 0)
            {
                Providers.Sort();
                if (Instance) Instance.BindProvidersToButtons();
                BasisDebug.Log($"SuppressProvider removed and blocked provider '{providerType.Name}'.");
            }
            else
            {
                BasisDebug.LogWarning($"SuppressProvider could not find a registered provider of type '{providerType.Name}' to remove; it is now blocked from registering later.");
            }
        }

        public static void AllowProvider(Type providerType)
        {
            if (providerType != null) SuppressedProviderTypes.Remove(providerType);
        }


        protected struct BoundButton
        {
            public BasisMenuActionProvider<TMenu> Provider;
            public PanelButton Button;
            public string Title, Icon;
            /// <summary>The width the provider gave its button.</summary>
            public float Width;
        }

        /// <summary>What each of <see cref="ProviderButtons"/> was made for, in the same order.</summary>
        protected readonly List<BoundButton> BoundButtons = new();

        protected virtual Component ButtonParentOf(BasisMenuActionProvider<TMenu> provider) => ProviderButtonParent;
        protected virtual void DressButton(BasisMenuActionProvider<TMenu> provider, PanelButton button)
        {
        }
        /// <summary>The buttons are complete. <paramref name="changed"/> is off when nothing came, went or was renamed.</summary>
        protected virtual void OnButtonsBound(bool changed)
        {
        }

        /// <summary>
        /// Brings the buttons in line with the providers. A button whose provider is still there stays as it is, so nothing else
        /// moves or loses its state when one comes or goes.
        /// </summary>
        public void BindProvidersToButtons()
        {
            bool changed = false;
            for (int Index = BoundButtons.Count - 1; Index >= 0; Index--)
            {
                BoundButton bound = BoundButtons[Index];
                if (bound.Button && !bound.Button.IsReleased && !bound.Provider.Hidden && Providers.Contains(bound.Provider)) continue;
                if (bound.Button) bound.Button.ReleaseInstance();
                BoundButtons.RemoveAt(Index);
                changed = true;
            }
            ProviderButtons.Clear();

            if (ProviderButtonParent == null)
            {
                foreach (BoundButton bound in BoundButtons)
                {
                    if (bound.Button) bound.Button.ReleaseInstance();
                }
                BoundButtons.Clear();
                return;
            }

            int place = 0;
            foreach (BasisMenuActionProvider<TMenu> provider in Providers)
            {
                if (provider.Hidden)
                {
                    continue;
                }
                int old = place;
                while (old < BoundButtons.Count && BoundButtons[old].Provider != provider)
                {
                    old++;
                }
                BoundButton bound;
                if (old < BoundButtons.Count)
                {
                    bound = BoundButtons[old];
                    BoundButtons.RemoveAt(old);
                    changed |= Refresh(ref bound) || old != place;
                }
                else if (TryCreateButton(provider, out bound))
                {
                    changed = true;
                }
                else
                {
                    continue;
                }
                // Moved behind its neighbours in turn, the buttons of every parent end up in the order of their providers.
                if (changed) bound.Button.transform.SetAsLastSibling();
                BoundButtons.Insert(place, bound);
                ProviderButtons.Add(bound.Button);
                place++;
            }
            OnButtonsBound(changed);
        }

        private bool TryCreateButton(BasisMenuActionProvider<TMenu> provider, out BoundButton bound)
        {
            bound = new BoundButton { Provider = provider, Title = provider.Title, Icon = provider.IconAddress };
            PanelButton button = PanelButton.CreateNew(PanelButton.ButtonStyles.Hotbar, ButtonParentOf(provider));
            if (button == null) return false;

            button.Descriptor.SetTitle(bound.Title);
            button.SetIcon(bound.Icon);
            DressButton(provider, button);
            button.EnableIconHoverAnimation();
            provider.BindToButton(this, button);
            provider.OnButtonCreated(button);
            bound.Button = button;
            bound.Width = button.Layout.minWidth;
            return true;
        }

        /// <summary>
        /// Shows a new name or icon of a provider whose button stays. What the provider wrote on its button itself is left alone.
        /// </summary>
        private static bool Refresh(ref BoundButton bound)
        {
            string title = bound.Provider.Title, icon = bound.Provider.IconAddress;
            bool renamed = title != bound.Title;
            if (renamed) bound.Button.Descriptor.SetTitle(title);
            if (icon != bound.Icon) bound.Button.SetIcon(icon);
            bound.Title = title;
            bound.Icon = icon;
            return renamed;
        }

        #endregion

        public static BasisMenuBase<TMenu> Instance;
        public BasisMenuInstance MenuObjectInstance = BasisMenuInstance.CreateNew();

        public BasisMenuPanel ActiveMenu;
        public BasisMenuDialoguePanel Dialogue;

        /// <summary>
        /// The provider that currently owns the active menu panel.
        /// </summary>
        [System.NonSerialized] public BasisMenuActionProvider<TMenu> ActiveProvider;

        public virtual void Release()
        {
            BasisPanelGhost.MenuCloses(MenuObjectInstance);
            try
            {
                ReleaseParts();
            }
            finally
            {
                BasisPanelGhost.MenuClosed();
            }
        }
        private void ReleaseParts()
        {
            // if the active provider exists, notify it that its panel is being released
            if (ActiveProvider != null)
            {
                ActiveProvider.OnReleaseEvent();
            }

            if (ActiveMenu) ActiveMenu.ReleaseInstance();
            ActiveMenu = null;
            ActiveProvider = null;

            foreach (PanelButton button in ProviderButtons)
            {
                if (button) button.ReleaseInstance();
            }
            ProviderButtons.Clear();
            BoundButtons.Clear();

            if (MenuObjectInstance) MenuObjectInstance.ReleaseInstance();
        }

        public void OpenDialogue(
            string title,
            string description,
            string accept,
            string deny,
            Action<bool> callback,
            bool divertible = false,
            BasisPanelSeverity severity = BasisPanelSeverity.None,
            BasisNotificationCategory category = BasisNotificationCategory.System,
            bool destructive = false)
        {
            bool route = divertible && BasisNotificationCenter.RouteToNotifications;
            if (!route && Dialogue && !Dialogue.IsReleased)
            {
                BasisDebug.LogWarning("An existing Dialogue window is already active.");
                return;
            }

            BasisMenuDialoguePanel created = BasisMenuDialoguePanel.CreateNew(title,
                description,
                accept,
                deny,
                callback,
                divertible,
                severity,
                category,
                destructive);
            if (!route) Dialogue = created;
        }

        public void OpenDialogue(
            string title,
            string description,
            string accept,
            Action<bool> callback,
            bool divertible = false,
            BasisPanelSeverity severity = BasisPanelSeverity.None,
            BasisNotificationCategory category = BasisNotificationCategory.System,
            bool destructive = false)
        {
            bool route = divertible && BasisNotificationCenter.RouteToNotifications;
            if (!route && Dialogue && !Dialogue.IsReleased)
            {
                BasisDebug.LogWarning("An existing Dialogue window is already active.");
                return;
            }

            BasisMenuDialoguePanel created = BasisMenuDialoguePanel.CreateNew(title,
                description,
                accept,
                callback,
                divertible,
                severity,
                category,
                destructive);
            if (!route) Dialogue = created;
        }
    }
}
