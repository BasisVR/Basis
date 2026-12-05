using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace HVR.Freehand.Internal
{
    // Starts the menu: when the first scene has loaded, the menu prefab (Freehand/InternalPrefabs/FreehandMenu.prefab, made by FreehandMenuBuilder) is loaded through Addressables
    // (address Address, in the Addressables group "HVR Freehand Menu"), instantiated once and kept across scene
    // changes. When the user respawns, whatever the menu holds of the player's controls is released.
    [AutoStaticsCleanup]
    internal static partial class FreehandBootstrap
    {
        internal const string Address = "HVR.Freehand/FreehandMenu";
        internal const string PrefabGuid = "b30e5580565b44846ac6bfbd5841ea31";   // FreehandMenu.prefab (the editor finds it by this wherever the package is installed)

        private static GameObject _instance;
        private static FreehandMenu _shell;        // the component on the prefab
        private static AsyncOperationHandle<GameObject> _handle;
        private static bool _loading;

        // The menu (null before it exists).
        internal static FreehandMenuCore Menu => _shell != null ? _shell.Core : null;

        // True while the prefab is being loaded (tests wait for it before they make their own menu).
        internal static bool Loading => _loading;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (_instance != null || _loading) return;
            _loading = true;
            _handle = Addressables.LoadAssetAsync<GameObject>(Address);
            _handle.Completed += OnLoaded;
        }

        private static void OnLoaded(AsyncOperationHandle<GameObject> handle)
        {
            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                BasisDebug.LogWarning("[Freehand] The menu prefab (Addressables address \"" + Address + "\") could not be loaded: run FreehandMenuBuilder, then build the Addressables content.", BasisDebug.LogTag.Core);
                _loading = false;
                if (handle.IsValid()) Addressables.Release(handle);
                _handle = default;
                return;
            }
            if (_instance != null) { _loading = false; return; }
            Create();   // (the menu's texts come from the framework's localization: nothing to load first)
        }

        private static void Create()
        {
            _loading = false;
            if (_instance != null || !_handle.IsValid()) return;
            _instance = Object.Instantiate(_handle.Result);
            _instance.name = "FreehandMenu";
            Object.DontDestroyOnLoad(_instance);
            _shell = _instance.GetComponentInChildren<FreehandMenu>(true);   // (no TryGet form exists for children; once, not per frame)
            BasisSceneFactory.OnUserRespawn -= OnUserRespawn;
            BasisSceneFactory.OnUserRespawn += OnUserRespawn;
            Application.quitting -= Shutdown;
            Application.quitting += Shutdown;
        }

        private static void OnUserRespawn()
        {
            if (_instance == null) return;
            if (_shell != null && _shell.Core != null) _shell.Core.ReleasePlayer();
        }

        private static void Shutdown()
        {
            BasisSceneFactory.OnUserRespawn -= OnUserRespawn;
            Application.quitting -= Shutdown;
            if (_instance != null) Object.Destroy(_instance);
            _instance = null;
            _shell = null;
            if (_handle.IsValid()) Addressables.Release(_handle);
            _handle = default;
        }
    }
}
