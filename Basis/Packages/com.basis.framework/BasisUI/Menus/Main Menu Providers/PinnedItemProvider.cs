using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Basis.Scripts.UI.UI_Panels;

namespace Basis.BasisUI
{
    [AutoStaticsCleanup]
    public partial class PinnedItemProvider : BasisMenuActionProvider<BasisMainMenu>
    {
        private BasisDataStoreItemKeys.ItemKey _key;
        private readonly CachedMetaData.CachedContent _meta;
        private readonly string _iconAddress;

        public PinnedItemProvider(BasisDataStoreItemKeys.ItemKey item, CachedMetaData.CachedContent cachedItemData)
        {
            _key = item;
            _meta = cachedItemData;
            _iconAddress = IconFor(item);
        }

        public override string Title => _meta.Name;
        public override string IconAddress => _iconAddress;
        public override int Order => 50; // after static items
        public override BasisMenuGroup MenuGroup => BasisMenuGroup.Props;
        public override bool Hidden => false;
        public override string FavouriteKey => PinnedFavouriteKey(_key.Url);
        public override bool FavouriteIsToggle => true;
        public override bool FavouriteOn => IsSpawned;
        public override void SetFavouriteOn(bool on)
        {
            if (on != IsSpawned) RunAction();
        }

        public static string PinnedFavouriteKey(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            uint hash = 2166136261;
            var chars = new System.Text.StringBuilder("menu.pinned.", 12 + System.Math.Min(url.Length, 96) + 9);
            for (int i = 0; i < url.Length; i++)
            {
                char c = url[i];
                hash = (hash ^ c) * 16777619;
                if (i < 96) chars.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-' ? c : '_');
            }
            return chars.Append('.').Append(hash.ToString("x8")).ToString();
        }

        private PanelButton _boundButton;
        private static bool _registryHooked;

        /// <summary>True while at least one instance spawned from this item is live.</summary>
        public bool IsSpawned => BasisRuntimeSpawnRegistry.CountIgnoreCase(_key.Url) > 0;

        public override void OnButtonCreated(PanelButton button)
        {
            _boundButton = button;
            RefreshIndicator();
        }

        private void RefreshIndicator()
        {
            if (_boundButton == null || _boundButton.ButtonStyling == null) return;
            _boundButton.ButtonStyling.SetIndicatorStyle(Styling.UiStyleButton.SpawnedIndicatorStyle);
            _boundButton.ButtonStyling.ShowIndicator(IsSpawned);
        }

        /// <summary>
        /// One process-wide hook refreshes every pinned button, rather than each provider
        /// subscribing — <see cref="RefreshPinnedProviders"/> replaces providers and
        /// per-instance subscriptions would leak the discarded ones.
        /// </summary>
        private static void EnsureRegistryHook()
        {
            if (_registryHooked) return;
            _registryHooked = true;
            BasisRuntimeSpawnRegistry.OnRegistryChanged += (_, __) =>
            {
                RefreshAllIndicators();
                BasisSettingFavourites.MenuChanged();
            };
        }

        private static void RefreshAllIndicators()
        {
            var providers = BasisMenuBase<BasisMainMenu>.Providers;
            for (int Index = 0; Index < providers.Count; Index++)
            {
                if (providers[Index] is PinnedItemProvider pinned) pinned.RefreshIndicator();
            }
        }

        public override async void RunAction()
        {
            if (IsSpawned)
            {
                if (ContentLoader.PropDespawnClaimed(_key.Url))
                {
                    BasisDebug.Log($"Pinned Provider Despawn claimed for item = {_key.Url}");
                    RefreshIndicator();
                    return;
                }

                BasisDebug.Log($"Pinned Provider Despawn for item = {_key.Url}");
                await DespawnAll();
                RefreshIndicator();
                return;
            }

            // load / spawn / do whatever
            BasisDebug.Log($"Pinned Provider Action for item = {_key.Url}");
            await LibraryProvider.LoadSelectedItem(_key, _key.PinnedSettings.NetworkType, !_key.PinnedSettings.IsEphemeral);
            RefreshIndicator();
        }

        private async Task DespawnAll()
        {
            var instances = BasisRuntimeSpawnRegistry.GetInstances(_key.Url);
            var netIds = new List<string>(instances.Count);
            for (int Index = 0; Index < instances.Count; Index++)
            {
                if (instances[Index] != null) netIds.Add(instances[Index].LoadedNetID);
            }

            for (int Index = 0; Index < netIds.Count; Index++)
            {
                await BasisRuntimeSpawnRegistry.RemoveByLoadedNetId(netIds[Index]);
            }
        }

        /// <summary>
        /// Used to Update the Pinned Item provider
        /// </summary>
        public static void RefreshPinnedProviders()
        {
            EnsureRegistryHook();

            var keys = BasisDataStoreItemKeys.DisplayKeys();

            var existing = new List<BasisMenuActionProvider<BasisMainMenu>>(
                BasisMenuBase<BasisMainMenu>.Providers);

            existing.RemoveAll(provider => provider is not PinnedItemProvider);

            // Items that are still pinned keep their provider and with it their button.
            var added = new List<PinnedItemProvider>();
            foreach (var key in keys)
            {
                if (key.PinnedSettings.IsPinned)
                {
                    if (CachedMetaData.TryGetMeta(key.Url, out CachedMetaData.CachedContent cachedMeta))
                    {
                        int kept = existing.FindIndex(provider => ((PinnedItemProvider)provider).Shows(key, cachedMeta));
                        if (kept < 0)
                        {
                            added.Add(new PinnedItemProvider(key, cachedMeta));
                            continue;
                        }
                        ((PinnedItemProvider)existing[kept])._key = key;
                        existing.RemoveAt(kept);
                    }
                    else
                    {
                        BuildWhenCached(key);
                    }
                }
            }
            foreach (var provider in existing)
            {
                BasisMenuBase<BasisMainMenu>.RemoveProvider(provider);
            }
            foreach (var provider in added)
            {
                BasisMenuBase<BasisMainMenu>.AddProvider(provider);
            }
        }

        private bool Shows(BasisDataStoreItemKeys.ItemKey key, CachedMetaData.CachedContent meta)
            => _key != null && _key.Url == key.Url && ReferenceEquals(_meta, meta) && _iconAddress == IconFor(key);
        private static string IconFor(BasisDataStoreItemKeys.ItemKey item)
            => item.EmbeddedSettings.IsEmbedded && item.EmbeddedSettings.SourceType == BasisDataStoreItemKeys.EmbeddedSource.Addressable ? EmbeddedItems.GetAddressableSpriteForEmbeddedItem(item) : AddressableAssets.Sprites.Items;

        private static async void BuildWhenCached(BasisDataStoreItemKeys.ItemKey key)
        {
            try
            {
                await CachedMetaData.PreloadMetaDataForItem(key);
            }
            catch (System.Exception ex)
            {
                BasisDebug.LogError(ex);
            }
            if (!CachedMetaData.TryGetMeta(key.Url, out _))
            {
                BasisDebug.LogError($" Unable to build pinned provider for item = {key.Url} failed to get item from cache");
                return;
            }
            foreach (var provider in BasisMenuBase<BasisMainMenu>.Providers)
            {
                if (provider is PinnedItemProvider pinned && pinned._key != null && pinned._key.Url == key.Url)
                {
                    return;
                }
            }
            RefreshPinnedProviders();
        }

    }
}