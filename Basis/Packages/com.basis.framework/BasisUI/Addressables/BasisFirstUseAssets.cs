using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.UI.UI_Panels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace Basis.BasisUI
{
    /// <summary>
    /// Loads the small built-in assets that are fetched with WaitForCompletion at their first use, one
    /// after another in the background once the client has started. WaitForCompletion finishes every
    /// load in flight, so a first use while content arrives costs as much as that content. With the
    /// handles held here the same call finds a finished load.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisFirstUseAssets
    {
        private static readonly List<AsyncOperationHandle> Held = new List<AsyncOperationHandle>();
        private static bool _started;

        public static async void Load()
        {
#if !UNITY_SERVER
            if (_started)
            {
                return;
            }
            _started = true;
            try
            {
                await Hold(Addressables.LoadAssetAsync<GameObject>(BasisRemotePlayer.NamePlateAddress));
                await Hold(Addressables.LoadAssetAsync<GameObject>(BasisUILoadingBar.LoadingBar));
                await Hold(Addressables.LoadAssetAsync<GameObject>(PlacementManager.SpawnOutlineAddress));
                await Hold(Addressables.LoadAssetAsync<GameObject>(BasisNetworkPIPCameraDriver.RemotePIPPrefabPath));
                await Hold(Addressables.LoadAssetAsync<Material>(BasisPickupInteractable.k_LoadMaterialAddress));
                await Hold(Addressables.LoadAssetAsync<BasisDefaultTrustedUrlsAsset>(BasisTrustedUrls.DefaultsAddress));
                await Hold(Addressables.LoadAssetAsync<Basis.Scripts.Virtual_keyboard.KeyboardLayoutData>(BasisMenuVirtualKeyboardPanel.DefaultLayoutAddress));
                await Hold(Addressables.LoadAssetAsync<EmbeddedItemsCatalogAsset>(EmbeddedItems.CatalogAddress));
#if !UNITY_EDITOR
                foreach (IResourceLocation location in MenuAssets())
                {
                    if (location.ResourceType == typeof(Sprite))
                    {
                        await Hold(Addressables.LoadAssetAsync<Sprite>(location));
                    }
                    else
                    {
                        await Hold(Addressables.LoadAssetAsync<GameObject>(location));
                    }
                }
#endif
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"Loading the first use assets stopped: {e}");
            }
#else
            await Task.CompletedTask;
#endif
        }

        private static Task Hold<T>(AsyncOperationHandle<T> handle)
        {
            Held.Add(handle);
            return handle.Task;
        }

        private static List<IResourceLocation> MenuAssets()
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<IResourceLocation> assets = new List<IResourceLocation>();
            foreach (IResourceLocator locator in Addressables.ResourceLocators)
            {
                foreach (IResourceLocation location in locator.AllLocations)
                {
                    if (IsMenuAsset(location) && seen.Add(location.PrimaryKey))
                    {
                        assets.Add(location);
                    }
                }
            }
            return assets;
        }

        private static bool IsMenuAsset(IResourceLocation location)
        {
            string address = location.PrimaryKey;
            if (location.ResourceType == typeof(GameObject))
            {
                return address.Contains("Panel Elements/") || address.StartsWith("Packages/com.basis.sdk/Prefabs/Menu Panel", StringComparison.Ordinal) || address == BasisMenuInstance.Styles.Default || address == BasisMenuDialoguePanel.DialogueStyles.Default;
            }
            return location.ResourceType == typeof(Sprite) && (address.StartsWith("Packages/com.basis.sdk/Textures/Runtime/", StringComparison.Ordinal) || address.StartsWith("Packages/com.basis.sdk/Sprites/Icons/", StringComparison.Ordinal));
        }
    }
}
