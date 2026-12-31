using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.BasisSdk.Players;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
namespace Basis.Scripts.Drivers
{
    [AutoStaticsCleanup]
    public static partial class BasisSceneLoad
    {
        public static BasisProgressReport progressCallback = new BasisProgressReport();
        /// <summary>
        /// Loads a scene via Addressables, optionally reporting progress and spawning the player.
        /// </summary>
        /// <param name="sceneToLoad">Scene key or address to load.</param>
        /// <param name="spawnPlayerOnSceneLoad">If true, will spawn player after loading.</param>
        /// <param name="mode">Scene load mode (Additive or Single).</param>
        /// <param name="progress">Optional progress reporter (0-1).</param>
        public static async Task LoadSceneAddressables(string sceneToLoad, bool spawnPlayerOnSceneLoad = true, LoadSceneMode mode = LoadSceneMode.Additive)
        {
            SetIfPlayerShouldSpawnOnSceneLoad(spawnPlayerOnSceneLoad);
            BasisDebug.Log("Loading Scene " + sceneToLoad, BasisDebug.LogTag.Event);
            string UUID = BasisGenerateUniqueID.GenerateUniqueID();
            System.Func<object, Task<System.Action>> beforeActivation = BasisBundleLoadAsset.BeforeSceneActivation;
            System.Action whenOver = null;
            AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(sceneToLoad, mode, activateOnLoad: beforeActivation == null, priority: 100, SceneReleaseMode.ReleaseSceneWhenSceneUnloaded);

            BasisProgressReport load = progressCallback.BeginLoad(UUID);
            BasisProgressReport download = null;
            BasisLoadStep activate = null;
            load.ReportProgress(UUID, 0f, BasisLoadStage.Preparing);
            try
            {
                while (!handle.IsDone)
                {
                    DownloadStatus dl = handle.GetDownloadStatus();
                    if (dl.TotalBytes > 0 && dl.DownloadedBytes < dl.TotalBytes)
                    {
                        activate?.Dispose();
                        activate = null;
                        download ??= load.Next(60f, 40f);
                        download.ReportBytes(UUID, dl.DownloadedBytes, dl.TotalBytes, BasisLoadStage.Downloading);
                    }
                    else
                    {
                        activate ??= BasisLoadPace.Begin(load.Next(100f, 0f), BasisLoadStage.Scene, "addressable.scene", 1d, 4d);
                        activate.Observe(handle.PercentComplete);
                    }
                    await Task.Yield();
                }

                await handle.Task;
                if (beforeActivation != null && handle.Status == AsyncOperationStatus.Succeeded)
                {
                    whenOver = await beforeActivation(null);
                    AsyncOperation activation = handle.Result.ActivateAsync();
                    await activation;
                }
                activate?.Complete();
            }
            finally
            {
                activate?.Dispose();
                load.ReportProgress(UUID, 100f, BasisLoadStage.Ready);
                whenOver?.Invoke();
            }
            BasisDebug.Log($"Loaded Scene {sceneToLoad}", BasisDebug.LogTag.Event);
        }

        /// <summary>
        /// remote but can be used local.
        /// </summary>
        /// <returns></returns>
        public static Task<Scene> LoadSceneAssetBundle(BasisLoadableBundle BasisLoadableBundle, bool SpawnPlayerOnSceneLoad = true, bool MakeSceneActiveScene = true)
        {
            return LoadSceneAssetBundle(BasisLoadableBundle, progressCallback, CancellationToken.None, SpawnPlayerOnSceneLoad, MakeSceneActiveScene);
        }

        public static async Task<Scene> LoadSceneAssetBundle(BasisLoadableBundle BasisLoadableBundle, BasisProgressReport report, CancellationToken cancellationToken, bool SpawnPlayerOnSceneLoad = true, bool MakeSceneActiveScene = true)
        {
            SetIfPlayerShouldSpawnOnSceneLoad(SpawnPlayerOnSceneLoad);
            BasisDebug.Log("Loading Scene ", BasisDebug.LogTag.Scene);
            Scene Scene = await BasisLoadHandler.LoadSceneBundle(MakeSceneActiveScene, BasisLoadableBundle, report, cancellationToken);
            BasisDebug.Log("Loaded Scene ", BasisDebug.LogTag.Scene);
            return Scene;
        }
        /// <summary>
        /// turning this off for loading in additional levels is recommended. :) 
        /// so first run its on after that off. unless your handling it yourself.
        /// </summary>
        public static void SetIfPlayerShouldSpawnOnSceneLoad(bool SpawnPlayerOnSceneLoad)
        {
            BasisLocalPlayer.SpawnPlayerOnSceneLoad = SpawnPlayerOnSceneLoad;
        }
    }
}
