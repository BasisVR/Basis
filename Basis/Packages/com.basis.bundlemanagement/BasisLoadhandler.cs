using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk;
using UnityEngine;
using UnityEngine.SceneManagement;
using static BasisSerialization;
using static BundledContentHolder;
[AutoStaticsCleanup]
public static partial class BasisLoadHandler
{
    public static bool IsInitialized = false;
    /// <summary>Progress of the latest world load still running, or null. Its <c>Furthest</c> is 0 to 100.</summary>
    public static BasisProgressReport WorldLoad;
    /// <summary>When that load began, in <c>Time.unscaledTime</c>.</summary>
    public static float WorldLoadStartedAt;
    public static ConcurrentDictionary<string, BasisTrackedBundleWrapper> LoadedBundles = new ConcurrentDictionary<string, BasisTrackedBundleWrapper>();
    public static ConcurrentDictionary<string, BasisBEEExtensionMeta> OnDiscData = new ConcurrentDictionary<string, BasisBEEExtensionMeta>();
    public static SemaphoreSlim _initSemaphore = new SemaphoreSlim(1, 1);
    private static readonly Dictionary<string, Dictionary<string, BasisBEEExtensionMeta>> discInfoByUrl = new Dictionary<string, Dictionary<string, BasisBEEExtensionMeta>>(StringComparer.Ordinal);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static async void Initialization()
    {
        BasisDebug.Log("Game has started after scene load.", BasisDebug.LogTag.Event);
        await EnsureInitializationComplete();
        SceneManager.sceneUnloaded -= SceneUnloaded;
        SceneManager.sceneUnloaded += SceneUnloaded;
        Application.quitting -= OnQuitting;
        Application.quitting += OnQuitting;
    }
    private static void OnQuitting()
    {
        Application.quitting -= OnQuitting;
        SceneManager.sceneUnloaded -= SceneUnloaded;
        for (int Index = unloadingBundles.Count - 1; Index >= 0; Index--)
        {
            unloadingBundles[Index].Value.WaitForCompletion();
        }
        unloadingBundles.Clear();
    }
    private static async void SceneUnloaded(Scene UnloadedScene)
    {
        if (LoadedBundles == null || string.IsNullOrEmpty(UnloadedScene.path))
        {
            return;
        }
        List<KeyValuePair<string, BasisTrackedBundleWrapper>> keysToRemove = new List<KeyValuePair<string, BasisTrackedBundleWrapper>>();
        foreach (KeyValuePair<string, BasisTrackedBundleWrapper> kvp in LoadedBundles)
        {
            var bundle = kvp.Value;

            if (bundle == null || string.IsNullOrEmpty(bundle.MetaLink))
                continue;

            if (bundle.MetaLink == UnloadedScene.path)
            {
                bundle.DeIncrement();

                bool state = false;
                try
                {
                    state = await bundle.UnloadIfReady();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"Error while unloading bundle '{kvp.Key}': {ex}");
                }

                if (state)
                {
                    keysToRemove.Add(kvp);
                }
            }
        }

        foreach (KeyValuePair<string, BasisTrackedBundleWrapper> pair in keysToRemove)
        {
            if (LoadedBundles.TryGetValue(pair.Key, out BasisTrackedBundleWrapper current) && ReferenceEquals(current, pair.Value))
            {
                LoadedBundles.TryRemove(pair.Key, out var data);
            }
        }
    }
    /// <summary>
    /// Destroys a wrapper's AssetBundle assets, but only when no other registered wrapper pointing
    /// at that same AssetBundle still holds reservations. Wrappers alias one AssetBundle whenever
    /// the registry key changes for content already in memory, and each counts its worn instances
    /// separately, so an unload driven by one count reaching zero must not destroy the meshes and
    /// rigs another wrapper's live avatars are still driven with.
    /// </summary>
    public static bool TryUnloadBundleAssets(BasisTrackedBundleWrapper wrapper)
    {
        AssetBundle bundle = wrapper?.AssetBundle;
        if (bundle == null)
        {
            return false;
        }
        // Claim, don't just read. An IsInUse check here and an Unload(true) below is a gap another
        // thread can Increment through, handing out a reservation on a bundle that is one statement
        // from having every asset destroyed under it.
        List<BasisTrackedBundleWrapper> claimed = null;
        foreach (BasisTrackedBundleWrapper other in LoadedBundles.Values)
        {
            if (other == null || ReferenceEquals(other, wrapper) || !ReferenceEquals(other.AssetBundle, bundle))
            {
                continue;
            }
            if (!other.TryClaimUnload())
            {
                BasisDebug.Log($"Skipping unload of {bundle.name}; another loaded wrapper still has instances of it.", BasisDebug.LogTag.Event);
                if (claimed != null)
                {
                    foreach (BasisTrackedBundleWrapper release in claimed)
                    {
                        release.ReleaseUnloadClaim();
                    }
                }
                return false;
            }
            claimed ??= new List<BasisTrackedBundleWrapper>();
            claimed.Add(other);
        }
        wrapper.IsUnloaded = true;
        foreach (KeyValuePair<string, BasisTrackedBundleWrapper> pair in LoadedBundles)
        {
            BasisTrackedBundleWrapper other = pair.Value;
            if (other == null || ReferenceEquals(other, wrapper) || !ReferenceEquals(other.AssetBundle, bundle))
            {
                continue;
            }
            other.IsUnloaded = true;
            other.UnloadEmbeddedGraphicsStates();
            if (LoadedBundles.TryGetValue(pair.Key, out BasisTrackedBundleWrapper current) && ReferenceEquals(current, other))
            {
                LoadedBundles.Remove(pair.Key, out var husk);
            }
        }
        BeginUnload(bundle);
        wrapper.UnloadEmbeddedGraphicsStates();
        return true;
    }
    // Main thread only. AssetBundle.Unload waits for every load in flight, UnloadAsync does not.
    private static readonly List<KeyValuePair<AssetBundle, AssetBundleUnloadOperation>> unloadingBundles = new List<KeyValuePair<AssetBundle, AssetBundleUnloadOperation>>();
    private static void BeginUnload(AssetBundle bundle)
    {
        BasisBeeManagement.ForgetBundleSource(bundle);
        AssetBundleUnloadOperation operation = bundle.UnloadAsync(true);
        if (operation != null && !operation.isDone)
        {
            unloadingBundles.Add(new KeyValuePair<AssetBundle, AssetBundleUnloadOperation>(bundle, operation));
        }
    }
    public static bool IsUnloading(AssetBundle bundle)
    {
        for (int Index = 0; Index < unloadingBundles.Count; Index++)
        {
            if (ReferenceEquals(unloadingBundles[Index].Key, bundle))
            {
                return true;
            }
        }
        return false;
    }
    /// <summary>
    /// Completes once no unload is running. Unity refuses to load a bundle while an older copy of
    /// it is still being unloaded, so every bundle load waits here first.
    /// </summary>
    public static async Task WaitForUnloadsAsync()
    {
        while (true)
        {
            for (int Index = unloadingBundles.Count - 1; Index >= 0; Index--)
            {
                if (unloadingBundles[Index].Value.isDone)
                {
                    unloadingBundles.RemoveAt(Index);
                }
            }
            if (unloadingBundles.Count == 0)
            {
                return;
            }
            await Task.Yield();
        }
    }
    /// <summary>
    /// this will take 30 seconds to execute
    /// after that we wait for 30 seconds to see if we can also remove the bundle!
    /// </summary>
    /// <param name="LoadedKey"></param>
    /// <returns></returns>
    public static async Task RequestDeIncrementOfBundle(BasisLoadableBundle loadableBundle)
    {
        if (loadableBundle == null)
        {
            BasisDebug.LogWarning("Asked to release a bundle with no load record; nothing to release.", BasisDebug.LogTag.Event);
            return;
        }
        string CombinedURL = loadableBundle.BasisRemoteBundleEncrypted?.RemoteBeeFileLocation;
        // Release against the wrapper the reservation was actually taken on, and consume the
        // ticket so the same reservation can never be paid twice. Recomputing the key here reads
        // a version tag that other systems write onto this record after the load reserved, and a
        // drifted key silently decrements whichever wrapper it lands on instead — a count that
        // belongs to somebody else's live avatar.
        string Key = loadableBundle.ReservedWrapperKey;
        loadableBundle.ReservedWrapperKey = null;
        bool IsDefaultAvatar = string.Equals(CombinedURL, BasisBeeConstants.DefaultAvatar, StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(Key))
        {
            Key = GetBundleKey(loadableBundle);
            if (!IsDefaultAvatar)
            {
                BasisDebug.LogWarning($"No load reservation recorded for {CombinedURL}; releasing against recomputed key '{Key}'. Either this is a double release, or the content was loaded by a path that never reserved.", BasisDebug.LogTag.Event);
            }
        }
        if (LoadedBundles.TryGetValue(Key, out BasisTrackedBundleWrapper Wrapper))
        {
            Wrapper.DeIncrement();
            bool State = await Wrapper.UnloadIfReady();
            if (State)
            {
                // Only remove OUR wrapper: a lookup during the unload continuation may have
                // seen IsUnloaded, dropped the husk, and registered a fresh wrapper under the
                // same key — removing blindly here would tear that replacement out.
                string registeredKey = Wrapper.RegisteredKey ?? Key;
                if (LoadedBundles.TryGetValue(registeredKey, out BasisTrackedBundleWrapper current) && ReferenceEquals(current, Wrapper))
                {
                    LoadedBundles.Remove(registeredKey, out var data);
                }
                return;
            }
        }
        else
        {
            if (!IsDefaultAvatar)
            {
                // The key is logged because a miss here is almost always key drift rather than a
                // genuinely absent bundle: the reservation stays held, so the wrapper never
                // unloads, and whatever DID get found under the drifted key was decremented in
                // its place.
                BasisDebug.LogError($"tried to find Loaded Key {CombinedURL} (key '{Key}') but could not find it!");
            }
        }
    }
    public static async Task<GameObject> LoadGameObjectBundle(GameObject DisabledGameobject,BasisLoadableBundle loadableBundle, bool useContentRemoval, BasisProgressReport report, CancellationToken cancellationToken, Vector3 Position, Quaternion Rotation, Vector3 Scale, bool ModifyScale, Selector Selector, Transform Parent = null, bool DestroyColliders = false,bool ChangeColidersToCorrectLayer = false, long MaxDownloadSizeInMB = 4L * 1024 * 1024 * 1024, List<BasisHeadChop.HeadChopTarget> HarvestedHeadChop = null, int RendererLayer = -1)
    {
        await EnsureInitializationComplete();
        await BasisBeeKeyGrant.EnsureResolvedAsync(loadableBundle, cancellationToken);

        string Key = GetBundleKey(loadableBundle);
        if (LoadedBundles.TryGetValue(Key, out BasisTrackedBundleWrapper wrapper))
        {
            // Reserve BEFORE any await: the unload grace period re-checks the count, and
            // the budgeted instantiate spans frames. Incrementing only at instantiate-end
            // (the old LoadFromWrapper behavior) let the grace expire mid-load on a
            // range-boundary re-entry and Unload(true) killed the clone's assets.
            // A refused Increment means an unload is already claimed, which is the same MISS
            // as an IsUnloaded husk.
            if (wrapper.IsUnloaded || !wrapper.Increment())
            {
                // Unload(true) already destroyed this wrapper's assets — instantiating from
                // it produces an avatar whose Animator.avatar and meshes are dead. Drop the
                // husk and load fresh.
                if (LoadedBundles.TryGetValue(Key, out BasisTrackedBundleWrapper stale) && ReferenceEquals(stale, wrapper))
                {
                    LoadedBundles.Remove(Key, out var husk);
                }
            }
            else
            {
                // Ticket the reservation with the wrapper it was taken on, so the release finds
                // this exact wrapper rather than re-deriving a key that may have drifted.
                loadableBundle.ReservedWrapperKey = wrapper.RegisteredKey ?? Key;
                string waitKey = BasisGenerateUniqueID.GenerateUniqueID();
                BasisProgressReport waitLoad = wrapper.AssetBundle != null || wrapper.HasGltfTemplate ? null : report?.BeginLoad(waitKey);
                try
                {
                    using (BasisLoadStep wait = waitLoad != null ? BasisLoadPace.Begin(waitLoad.Next(70, 30), BasisLoadStage.Waiting, null, 1d, 5d) : null)
                    {
                        await wrapper.WaitForBundleLoadAsync();
                        wait?.Complete();
                    }

                    // ensure the bundle connector is updated from the wrapper
                    loadableBundle.BasisBundleConnector = wrapper.LoadableBundle.BasisBundleConnector;

                    GameObject result = await BasisBundleLoadAsset.LoadFromWrapper(DisabledGameobject,wrapper, useContentRemoval, Position, Rotation, ModifyScale, Scale, Selector, Parent, DestroyColliders, ChangeColidersToCorrectLayer, HarvestedHeadChop, RendererLayer, waitLoad);
                    if (result == null)
                    {
                        wrapper.DeIncrement();
                        loadableBundle.ReservedWrapperKey = null;
                    }
                    return result;
                }
                catch (Exception ex)
                {
                    wrapper.DeIncrement();
                    loadableBundle.ReservedWrapperKey = null;
                    BasisDebug.LogError($"Failed to load content: {ex}");
                    LoadedBundles.Remove(Key, out var data);
                    return null;
                }
                finally
                {
                    waitLoad?.ReportProgress(waitKey, 100, BasisLoadStage.Ready);
                }
            }
        }

        return await HandleFirstBundleLoad(DisabledGameobject,loadableBundle, useContentRemoval, report, cancellationToken, Position, Rotation, Scale, ModifyScale, Selector, Parent, DestroyColliders, ChangeColidersToCorrectLayer, MaxDownloadSizeInMB, HarvestedHeadChop, RendererLayer);
    }
    public static async Task<Scene> LoadSceneBundle(bool makeActiveScene, BasisLoadableBundle loadableBundle, BasisProgressReport report, CancellationToken cancellationToken, long MaxDownloadSizeInMB = 4L * 1024 * 1024 * 1024, object sceneTag = null)
    {
        if (report == null)
        {
            report = new BasisProgressReport();
        }
        string progressKey = BasisGenerateUniqueID.GenerateUniqueID();
        BasisProgressReport load = report.BeginLoad(progressKey);
        load.ReportProgress(progressKey, 0, BasisLoadStage.Preparing);
        if (sceneTag == null)
        {
            WorldLoad = load;
            WorldLoadStartedAt = Time.unscaledTime;
        }
        try
        {
            Scene scene = await LoadSceneBundleStaged(makeActiveScene, loadableBundle, load, cancellationToken, MaxDownloadSizeInMB, sceneTag);
            await ThrowIfSceneLoadCancelled(scene, cancellationToken);
            return scene;
        }
        finally
        {
            load.ReportProgress(progressKey, 100, BasisLoadStage.Ready);
            if (WorldLoad == load)
            {
                WorldLoad = null;
            }
        }
    }
    public static async Task ThrowIfSceneLoadCancelled(Scene scene, CancellationToken cancellationToken)
    {
        if (!cancellationToken.IsCancellationRequested)
        {
            return;
        }
        if (scene.IsValid() && scene.isLoaded)
        {
            AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
            if (unload != null)
            {
                await unload;
            }
        }
        throw new OperationCanceledException(cancellationToken);
    }
    private static async Task<Scene> LoadSceneBundleStaged(bool makeActiveScene, BasisLoadableBundle loadableBundle, BasisProgressReport load, CancellationToken cancellationToken, long MaxDownloadSizeInMB, object sceneTag)
    {
        await EnsureInitializationComplete();
        await BasisBeeKeyGrant.EnsureResolvedAsync(loadableBundle, cancellationToken);

        string Key = GetBundleKey(loadableBundle);
        if (LoadedBundles.TryGetValue(Key, out BasisTrackedBundleWrapper wrapper) && wrapper.IsUnloaded)
        {
            // Dead husk from a completed unload — drop it and take the first-load path.
            if (LoadedBundles.TryGetValue(Key, out BasisTrackedBundleWrapper stale) && ReferenceEquals(stale, wrapper))
            {
                LoadedBundles.Remove(Key, out var husk);
            }
            wrapper = null;
        }
        // Reserve BEFORE any await, exactly as the GameObject path does. A scene wrapper sits
        // at zero between unloads (its durable count is taken by LoadSceneFromBundleAsync only
        // once the scene is live), so without this the awaits below span a window where the
        // grace period can expire — or an aliasing wrapper reaching zero can Unload(true) the
        // bundle we are about to load the scene out of. A refused Increment is an unload already
        // claimed: same MISS as a husk.
        if (wrapper != null && !wrapper.Increment())
        {
            if (LoadedBundles.TryGetValue(Key, out BasisTrackedBundleWrapper claimedStale) && ReferenceEquals(claimedStale, wrapper))
            {
                LoadedBundles.Remove(Key, out var husk);
            }
            wrapper = null;
        }
        if (wrapper != null)
        {
            BasisDebug.Log($"Bundle On Disc Loading", BasisDebug.LogTag.Networking);
            try
            {
                if (wrapper.AssetBundle == null)
                {
                    await BasisBeeManagement.HandleBundleAndMetaLoading(wrapper, await BundleShare(loadableBundle, load, 50, 75), cancellationToken, MaxDownloadSizeInMB);
                }
                else
                {
                    await wrapper.WaitForBundleLoadAsync();
                }

                if (wrapper.AssetBundle == null)
                {
                    BasisDebug.LogError("Scene bundle was not available after load attempt.");
                    return new Scene();
                }
                cancellationToken.ThrowIfCancellationRequested();
                BasisDebug.Log($"Bundle Loaded, Loading Scene", BasisDebug.LogTag.Networking);
                return await BasisBundleLoadAsset.LoadSceneFromBundleAsync(wrapper, makeActiveScene, load.Next(100, 0), cancellationToken, sceneTag);
            }
            finally
            {
                // Hand-off, not a release: a scene that came up holds its own reservation, paired
                // with SceneUnloaded. This only gives back the one held across the load.
                wrapper.DeIncrement();
            }
        }

        return await HandleFirstSceneLoad(loadableBundle, makeActiveScene, load, cancellationToken, MaxDownloadSizeInMB, sceneTag);
    }

    private static async Task<BasisProgressReport> BundleShare(BasisLoadableBundle loadableBundle, BasisProgressReport load, float shareOnDisc, float shareDownloading)
    {
        string location = loadableBundle?.BasisRemoteBundleEncrypted?.RemoteBeeFileLocation;
        bool onDisc = false;
        if (!string.IsNullOrEmpty(location))
        {
            onDisc = !loadableBundle.BasisRemoteBundleEncrypted.IsNetworkSourced && BasisIOManagement.TryResolveLocalBeePath(location, out _);
            if (!onDisc)
            {
                (bool found, BasisBEEExtensionMeta info) = await IsMetaDataOnDiscAsync(location);
                onDisc = found && !string.IsNullOrEmpty(info?.StoredLocal?.DownloadedBeeFileLocation);
            }
        }
        float share = onDisc ? shareOnDisc : shareDownloading;
        return load.Next(share, 100f - share);
    }

    private static async Task<Scene> HandleFirstSceneLoad(BasisLoadableBundle loadableBundle, bool makeActiveScene, BasisProgressReport load, CancellationToken cancellationToken, long MaxDownloadSizeInMB, object sceneTag)
    {
        string Key = GetBundleKey(loadableBundle);
        BasisTrackedBundleWrapper wrapper = new BasisTrackedBundleWrapper { AssetBundle = null, LoadableBundle = loadableBundle, RegisteredKey = Key };

        // Held across the load for the same reason as the GameObject path: until the scene is
        // live nothing counts this wrapper as in use, and an aliasing wrapper reaching zero
        // would Unload(true) the bundle out from under the load in flight. Taken before the
        // wrapper is published so no other thread can claim an unload on it at zero first.
        wrapper.Increment();

        if (!LoadedBundles.TryAdd(Key, wrapper))
        {
            BasisDebug.LogError("Unable to add bundle wrapper.");
            return new Scene();
        }

        try
        {
            await BasisBeeManagement.HandleBundleAndMetaLoading(wrapper, await BundleShare(loadableBundle, load, 50, 75), cancellationToken, MaxDownloadSizeInMB);
            cancellationToken.ThrowIfCancellationRequested();
            return await BasisBundleLoadAsset.LoadSceneFromBundleAsync(wrapper, makeActiveScene, load.Next(100, 0), cancellationToken, sceneTag);
        }
        catch
        {
            wrapper.DidErrorOccur = true;
            if (TryUnloadBundleAssets(wrapper))
            {
                wrapper.AssetBundle = null;
            }
            LoadedBundles.Remove(Key, out var data);
            throw;
        }
        finally
        {
            // Hand-off, not a release: a scene that came up holds its own reservation, paired
            // with SceneUnloaded. This only gives back the one held across the load.
            wrapper.DeIncrement();
        }
    }

    private static async Task<GameObject> HandleFirstBundleLoad(GameObject DisabledGameobject,BasisLoadableBundle loadableBundle, bool useContentRemoval, BasisProgressReport report, CancellationToken cancellationToken, Vector3 Position, Quaternion Rotation, Vector3 Scale, bool ModifyScale, Selector Selector, Transform Parent = null, bool DestroyColliders = false, bool ChangeColidersToCorrectLayer = false, long MaxDownloadSizeInMB = 4L * 1024 * 1024 * 1024, List<BasisHeadChop.HeadChopTarget> HarvestedHeadChop = null, int RendererLayer = -1)
    {
        string Key = GetBundleKey(loadableBundle);
        BasisTrackedBundleWrapper wrapper = new BasisTrackedBundleWrapper
        {
            AssetBundle = null,
            LoadableBundle = loadableBundle,
            RegisteredKey = Key
        };

        // The instantiate reservation, held from registration so the unload grace can never
        // fire between the download completing and the budgeted instantiate finishing. Taken
        // before the wrapper is published so no other thread can claim an unload on it at zero.
        wrapper.Increment();

        if (!LoadedBundles.TryAdd(Key, wrapper))
        {
            BasisDebug.LogError("Unable to add bundle wrapper.");
            return null;
        }

        // Ticket the reservation with the wrapper it was taken on, so the release finds this
        // exact wrapper rather than re-deriving a key that may have drifted.
        loadableBundle.ReservedWrapperKey = wrapper.RegisteredKey ?? Key;
        string progressKey = BasisGenerateUniqueID.GenerateUniqueID();
        BasisProgressReport load = (report ?? new BasisProgressReport()).BeginLoad(progressKey);
        try
        {
            load.ReportProgress(progressKey, 0, BasisLoadStage.Preparing);
            await BasisBeeManagement.HandleBundleAndMetaLoading(wrapper, await BundleShare(loadableBundle, load, 65, 85), cancellationToken, MaxDownloadSizeInMB);
            GameObject result = await BasisBundleLoadAsset.LoadFromWrapper(DisabledGameobject, wrapper, useContentRemoval, Position, Rotation, ModifyScale, Scale, Selector, Parent, DestroyColliders, ChangeColidersToCorrectLayer, HarvestedHeadChop, RendererLayer, load);
            if (result == null)
            {
                wrapper.DeIncrement();
                loadableBundle.ReservedWrapperKey = null;
            }
            return result;
        }
        catch (Exception ex)
        {
            if (ex is OperationCanceledException) BasisDebug.Log($"Bundle load cancelled for {Key}");
            else BasisDebug.LogError($"{ex.Message} {ex.StackTrace}");
            wrapper.DeIncrement();
            loadableBundle.ReservedWrapperKey = null;
            wrapper.DidErrorOccur = true;
            if (TryUnloadBundleAssets(wrapper))
            {
                wrapper.AssetBundle = null;
            }
            wrapper.UnloadGltfTemplate();
            LoadedBundles.Remove(Key, out var data);
            CleanupFiles(loadableBundle.BasisLocalEncryptedBundle);
            return null;
        }
        finally
        {
            load.ReportProgress(progressKey, 100, BasisLoadStage.Ready);
        }
    }

    public static string GetBundleKey(BasisLoadableBundle loadableBundle)
    {
        string url = BasisIOManagement.CanonicalizeRemoteUrl(loadableBundle?.BasisRemoteBundleEncrypted?.RemoteBeeFileLocation);
        string key = $"{url}|{HashUnlockPassword(loadableBundle?.UnlockPassword)}";

        // Version-aware only when a version is actually declared, so unversioned content produces
        // the exact key it did before and its load/DeIncrement pairing is untouched. When a url is
        // republished, this is what stops two players wearing the same url at different versions
        // from collapsing onto one wrapper — the in-memory cache is keyed by url alone otherwise,
        // and would hand the stale bundle to whoever asked for the new one.
        string versionTag = BasisContentVersion.Normalize(loadableBundle?.BasisRemoteBundleEncrypted?.RemoteVersionTag);
        return versionTag.Length == 0 ? key : $"{key}|{versionTag}";
    }

    // Hashing the unlock password (SHA256.Create + ComputeHash) is the bulk of GetBundleKey's
    // cost and the key is recomputed several times per load for the same (usually empty) password.
    // Memoize per distinct password so it is paid once.
    private static readonly ConcurrentDictionary<string, string> _passwordHashCache = new ConcurrentDictionary<string, string>();

    private static string HashUnlockPassword(string unlockPassword)
    {
        return _passwordHashCache.GetOrAdd(unlockPassword ?? string.Empty, password =>
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
            return BitConverter.ToString(hash).Replace("-", string.Empty);
        });
    }

    public static bool IsUrlLoadedInMemory(string remoteUrl)
    {
        if (string.IsNullOrEmpty(remoteUrl))
        {
            return false;
        }
        foreach (BasisTrackedBundleWrapper wrapper in LoadedBundles.Values)
        {
            if (wrapper?.LoadableBundle?.BasisRemoteBundleEncrypted?.RemoteBeeFileLocation == remoteUrl)
            {
                return true;
            }
        }
        return false;
    }

    public static void UnloadAllForUrl(string remoteUrl)
    {
        if (string.IsNullOrEmpty(remoteUrl))
        {
            return;
        }
        List<string> keysToRemove = new List<string>();
        string canonicalUrl = BasisIOManagement.CanonicalizeRemoteUrl(remoteUrl);
        foreach (KeyValuePair<string, BasisTrackedBundleWrapper> kvp in LoadedBundles)
        {
            if (BasisIOManagement.CanonicalizeRemoteUrl(kvp.Value?.LoadableBundle?.BasisRemoteBundleEncrypted?.RemoteBeeFileLocation) == canonicalUrl)
            {
                keysToRemove.Add(kvp.Key);
            }
        }
        foreach (string key in keysToRemove)
        {
            if (LoadedBundles.TryGetValue(key, out BasisTrackedBundleWrapper inUseCheck) && inUseCheck != null && inUseCheck.IsInUse)
            {
                BasisDebug.LogWarning($"Skipping in-memory unload for: {remoteUrl}; bundle is still in use.", BasisDebug.LogTag.Event);
                continue;
            }
            if (LoadedBundles.TryRemove(key, out BasisTrackedBundleWrapper removed) && removed != null)
            {
                try
                {
                    if (removed.AssetBundle != null)
                    {
                        BasisDebug.Log($"Unloading in-memory AssetBundle for: {remoteUrl}", BasisDebug.LogTag.Event);
                        TryUnloadBundleAssets(removed);
                    }
                    else
                    {
                        removed.IsUnloaded = true;
                    }
                    removed.UnloadGltfTemplate();
                }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"Error unloading AssetBundle: {ex.Message}");
                }
            }
        }
    }

    public static string GetDiscInfoKey(string remoteUrl, string downloadedPlatform)
    {
        string safeUrl = BasisIOManagement.CanonicalizeRemoteUrl(remoteUrl);
        string safePlatform = string.IsNullOrWhiteSpace(downloadedPlatform) ? "legacy" : downloadedPlatform.Trim();
        return $"{safePlatform}|{safeUrl}";
    }

    private static bool TryResolveStoredBeePath(BasisBEEExtensionMeta discInfo, out string beePath)
    {
        if (TryResolveRecordedCachePath(discInfo.StoredLocal.DownloadedBeeFileLocation, out beePath))
        {
            discInfo.StoredLocal.DownloadedBeeFileLocation = beePath;
            return true;
        }
        discInfo.StoredLocal.DownloadedBeeFileLocation = string.Empty;
        return false;
    }

    private static bool TryResolveStoredConnectorPath(BasisBEEExtensionMeta discInfo, out string connectorPath)
    {
        if (TryResolveRecordedCachePath(discInfo.StoredLocal.DownloadedConnectorFileLocation, out connectorPath))
        {
            discInfo.StoredLocal.DownloadedConnectorFileLocation = connectorPath;
            return true;
        }
        discInfo.StoredLocal.DownloadedConnectorFileLocation = string.Empty;
        return false;
    }

    public static bool TryResolveRecordedCachePath(string recordedPath, out string path)
    {
        path = null;
        if (string.IsNullOrWhiteSpace(recordedPath)) return false;
        if (BasisCacheFiles.TryGetExisting(recordedPath, out path))
        {
            return true;
        }
        string name;
        try
        {
            name = Path.GetFileName(recordedPath);
        }
        catch (Exception)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(name)) return false;
        return BasisCacheFiles.IsPlainFileName(name) && BasisCacheFiles.TryGetExisting(Path.Combine(BasisCacheFiles.Folder, name), out path);
    }

    public static BasisBEEExtensionMeta MigrateToSourceScopedFiles(string loadedFromMetaPath, BasisBEEExtensionMeta discInfo)
    {
        if (discInfo == null || !BasisIOManagement.TryGetMetaCacheFilePath(discInfo, out string scopedMetaPath)) return discInfo;
        if (string.Equals(Path.GetFullPath(loadedFromMetaPath), Path.GetFullPath(scopedMetaPath), StringComparison.OrdinalIgnoreCase)) return discInfo;
        string url = discInfo.StoredRemote.RemoteBeeFileLocation;
        try
        {
            discInfo.StoredLocal ??= new BasisStoredEncryptedBundle();
            discInfo.StoredLocal.DownloadedBeeFileLocation = MoveIntoScopedName(discInfo.StoredLocal.DownloadedBeeFileLocation, BasisIOManagement.GetBeeCacheFilePath(url, discInfo.UniqueVersion, discInfo.DownloadedPlatform));
            discInfo.StoredLocal.DownloadedConnectorFileLocation = MoveIntoScopedName(discInfo.StoredLocal.DownloadedConnectorFileLocation, BasisIOManagement.GetConnectorCacheFilePath(url, discInfo.UniqueVersion, discInfo.DownloadedPlatform));
            byte[] serialized = BasisSerialization.SerializeValue(discInfo);
            File.WriteAllBytes(scopedMetaPath, serialized);
            File.Delete(loadedFromMetaPath);
            BasisDebug.Log($"Moved cached content for {url} to source-scoped files.", BasisDebug.LogTag.Event);
        }
        catch (Exception ex)
        {
            BasisDebug.LogWarning($"Could not move cached content for {url} to source-scoped files: {ex.Message}", BasisDebug.LogTag.Event);
        }
        return discInfo;
    }

    private static string MoveIntoScopedName(string recordedPath, string scopedPath)
    {
        if (!TryResolveRecordedCachePath(recordedPath, out string current)) return recordedPath;
        string cacheFolder = Path.GetFullPath(BasisIOManagement.GenerateFolderPath(BasisBeeConstants.AssetBundlesFolder));
        string currentFull = Path.GetFullPath(current);
        if (!string.Equals(Path.GetDirectoryName(currentFull), cacheFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return current;
        if (string.Equals(currentFull, Path.GetFullPath(scopedPath), StringComparison.OrdinalIgnoreCase)) return scopedPath;
        if (File.Exists(scopedPath)) File.Delete(scopedPath);
        File.Move(current, scopedPath);
        return scopedPath;
    }

    private static void DeleteMetaIfOwnedBy(string metaPath, string canonicalUrl)
    {
        try
        {
            if (string.IsNullOrEmpty(metaPath) || !File.Exists(metaPath)) return;
            BasisBEEExtensionMeta existing = BasisSerialization.DeserializeValue<BasisBEEExtensionMeta>(File.ReadAllBytes(metaPath));
            if (BasisIOManagement.CanonicalizeRemoteUrl(existing?.StoredRemote?.RemoteBeeFileLocation) == canonicalUrl) File.Delete(metaPath);
        }
        catch (Exception ex)
        {
            BasisDebug.LogWarning($"Could not check old cache meta {Path.GetFileName(metaPath)}: {ex.Message}", BasisDebug.LogTag.Event);
        }
    }

    public static int SweepUnreferencedCacheFiles(DateTime olderThanUtc)
    {
        string folder = BasisIOManagement.GenerateFolderPath(BasisBeeConstants.AssetBundlesFolder);
        if (!Directory.Exists(folder)) return 0;
        HashSet<string> referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (BasisBEEExtensionMeta meta in OnDiscData.Values)
        {
            if (meta?.StoredLocal == null) continue;
            if (TryResolveRecordedCachePath(meta.StoredLocal.DownloadedBeeFileLocation, out string bee)) referenced.Add(Path.GetFullPath(bee));
            if (TryResolveRecordedCachePath(meta.StoredLocal.DownloadedConnectorFileLocation, out string connector)) referenced.Add(Path.GetFullPath(connector));
        }
        HashSet<string> referencedStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in referenced)
        {
            referencedStems.Add(CacheStemOf(Path.GetFileName(path)));
        }
        int removed = 0;
        foreach (string file in Directory.GetFiles(folder))
        {
            string extension = Path.GetExtension(file);
            if (string.Equals(extension, BasisBeeConstants.BasisSectionExtension, StringComparison.OrdinalIgnoreCase))
            {
                if (referencedStems.Contains(CacheStemOf(Path.GetFileName(file)))) continue;
            }
            else if (!string.Equals(extension, BasisBeeConstants.BasisEncryptedExtension, StringComparison.OrdinalIgnoreCase) && !string.Equals(extension, BasisBeeConstants.BasisConnectorExtension, StringComparison.OrdinalIgnoreCase)) continue;
            else if (referenced.Contains(Path.GetFullPath(file))) continue;
            try
            {
                if (File.GetLastWriteTimeUtc(file) >= olderThanUtc) continue;
                File.Delete(file);
                removed++;
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Could not remove unreferenced cache file {Path.GetFileName(file)}: {ex.Message}", BasisDebug.LogTag.Event);
            }
        }
        if (removed > 0) BasisDebug.Log($"Removed {removed} cached files no entry refers to.", BasisDebug.LogTag.Event);
        return removed;
    }

    private static string CacheStemOf(string fileName)
    {
        int first = fileName.IndexOf('.');
        int second = first < 0 ? -1 : fileName.IndexOf('.', first + 1);
        return second < 0 ? fileName : fileName.Substring(0, second);
    }

    private static bool HasAnyCachedPayload(BasisBEEExtensionMeta discInfo)
    {
        discInfo.StoredLocal ??= new BasisStoredEncryptedBundle();
        bool bee = TryResolveStoredBeePath(discInfo, out _);
        bool connector = TryResolveStoredConnectorPath(discInfo, out _);
        return bee || connector;
    }

    private static bool TryLazyLoadDiscInfo(string metaUrl, string currentPlatform, out BasisBEEExtensionMeta info)
    {
        info = null;

        string path = BasisIOManagement.GenerateFolderPath(BasisBeeConstants.AssetBundlesFolder);
        if (!Directory.Exists(path))
        {
            return false;
        }

        BasisBEEExtensionMeta legacyCandidate = null;
        string canonicalUrl = BasisIOManagement.CanonicalizeRemoteUrl(metaUrl);

        foreach (string file in Directory.GetFiles(path, $"*{BasisBeeConstants.BasisMetaExtension}"))
        {
            try
            {
                byte[] fileData = File.ReadAllBytes(file);
                BasisBEEExtensionMeta discInfo = BasisSerialization.DeserializeValue<BasisBEEExtensionMeta>(fileData);
                if (BasisIOManagement.CanonicalizeRemoteUrl(discInfo?.StoredRemote?.RemoteBeeFileLocation) != canonicalUrl)
                {
                    continue;
                }
                discInfo = MigrateToSourceScopedFiles(file, discInfo);

                OnDiscData[GetDiscInfoKey(discInfo.StoredRemote.RemoteBeeFileLocation, discInfo.DownloadedPlatform)] = discInfo;

                if (!HasAnyCachedPayload(discInfo))
                {
                    continue;
                }

                if (BasisIOManagement.CachePlatformMatchesCurrent(discInfo.DownloadedPlatform))
                {
                    info = discInfo;
                    return true;
                }

                if (string.IsNullOrWhiteSpace(discInfo.DownloadedPlatform) && legacyCandidate == null)
                {
                    legacyCandidate = discInfo;
                }
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Failed lazy-loading disc info from {file}: {ex.Message}", BasisDebug.LogTag.Event);
            }
        }

        if (legacyCandidate != null)
        {
            info = legacyCandidate;
            return true;
        }

        return false;
    }

    private static void IndexDiscInfo(BasisBEEExtensionMeta discInfo)
    {
        string url = BasisIOManagement.CanonicalizeRemoteUrl(discInfo?.StoredRemote?.RemoteBeeFileLocation);
        if (url.Length == 0) return;
        string version = $"{discInfo.DownloadedPlatform}|{discInfo.UniqueVersion}";
        lock (discInfoByUrl)
        {
            if (!discInfoByUrl.TryGetValue(url, out Dictionary<string, BasisBEEExtensionMeta> versions))
            {
                versions = new Dictionary<string, BasisBEEExtensionMeta>(StringComparer.Ordinal);
                discInfoByUrl[url] = versions;
            }
            versions[version] = discInfo;
        }
    }

    private static bool TryFindIndexedDiscInfo(string metaUrl, out BasisBEEExtensionMeta info)
    {
        info = null;
        string canonicalUrl = BasisIOManagement.CanonicalizeRemoteUrl(metaUrl);
        BasisBEEExtensionMeta[] candidates;
        lock (discInfoByUrl)
        {
            if (!discInfoByUrl.TryGetValue(canonicalUrl, out Dictionary<string, BasisBEEExtensionMeta> versions)) return false;
            candidates = new BasisBEEExtensionMeta[versions.Count];
            versions.Values.CopyTo(candidates, 0);
        }
        BasisBEEExtensionMeta legacyCandidate = null;
        foreach (BasisBEEExtensionMeta discInfo in candidates)
        {
            if (!HasAnyCachedPayload(discInfo)) continue;
            OnDiscData[GetDiscInfoKey(discInfo.StoredRemote.RemoteBeeFileLocation, discInfo.DownloadedPlatform)] = discInfo;
            if (BasisIOManagement.CachePlatformMatchesCurrent(discInfo.DownloadedPlatform))
            {
                info = discInfo;
                return true;
            }
            if (string.IsNullOrWhiteSpace(discInfo.DownloadedPlatform) && legacyCandidate == null) legacyCandidate = discInfo;
        }
        info = legacyCandidate;
        return info != null;
    }

    private static bool TryGetInMemoryDiscInfo(string MetaURL, out BasisBEEExtensionMeta info)
    {
        BasisBEEExtensionMeta legacyCandidate = null;
        string canonicalUrl = BasisIOManagement.CanonicalizeRemoteUrl(MetaURL);
        if (OnDiscData.TryGetValue(GetDiscInfoKey(canonicalUrl, BasisIOManagement.GetCurrentCachePlatform()), out BasisBEEExtensionMeta direct) && direct?.StoredRemote != null && BasisIOManagement.CachePlatformMatchesCurrent(direct.DownloadedPlatform) && HasAnyCachedPayload(direct))
        {
            info = direct;
            return true;
        }
        string keySuffix = "|" + canonicalUrl;

        foreach (var pair in OnDiscData)
        {
            BasisBEEExtensionMeta discInfo = pair.Value;
            if (pair.Key.EndsWith(keySuffix, StringComparison.Ordinal) && BasisIOManagement.CanonicalizeRemoteUrl(discInfo.StoredRemote.RemoteBeeFileLocation) == canonicalUrl)
            {
                if (!string.IsNullOrWhiteSpace(discInfo.DownloadedPlatform) &&
                    !BasisIOManagement.CachePlatformMatchesCurrent(discInfo.DownloadedPlatform))
                {
                    continue;
                }

                if (HasAnyCachedPayload(discInfo))
                {
                    if (BasisIOManagement.CachePlatformMatchesCurrent(discInfo.DownloadedPlatform))
                    {
                        info = discInfo;
                        return true;
                    }

                    legacyCandidate = discInfo;
                }
            }
        }

        if (legacyCandidate != null)
        {
            info = legacyCandidate;
            return true;
        }

        info = null;
        return false;
    }

    public static bool IsMetaDataOnDisc(string MetaURL, out BasisBEEExtensionMeta info)
    {
        if (TryGetInMemoryDiscInfo(MetaURL, out info))
        {
            return true;
        }

        string currentPlatform = BasisIOManagement.GetCurrentCachePlatform();
        if (TryLazyLoadDiscInfo(MetaURL, currentPlatform, out BasisBEEExtensionMeta lazyLoadedInfo))
        {
            info = lazyLoadedInfo;
            return true;
        }

        info = new BasisBEEExtensionMeta();
        return false;
    }

    public static async Task<(bool found, BasisBEEExtensionMeta info)> IsMetaDataOnDiscAsync(string MetaURL)
    {
        if (TryGetInMemoryDiscInfo(MetaURL, out BasisBEEExtensionMeta inMemory))
        {
            return (true, inMemory);
        }
        await EnsureInitializationComplete();
        if (TryGetInMemoryDiscInfo(MetaURL, out inMemory) || TryFindIndexedDiscInfo(MetaURL, out inMemory))
        {
            return (true, inMemory);
        }
        return (false, new BasisBEEExtensionMeta());
    }

    public static async Task AddDiscInfo(BasisBEEExtensionMeta discInfo)
    {
        string discKey = GetDiscInfoKey(discInfo.StoredRemote.RemoteBeeFileLocation, discInfo.DownloadedPlatform);
        OnDiscData[discKey] = discInfo;
        IndexDiscInfo(discInfo);
        byte[] serializedData = BasisSerialization.SerializeValue(discInfo);

        try
        {
            string filePath = BasisIOManagement.GetMetaCacheFilePath(discInfo.StoredRemote.RemoteBeeFileLocation, discInfo.UniqueVersion, discInfo.DownloadedPlatform);
            string canonicalUrl = BasisIOManagement.CanonicalizeRemoteUrl(discInfo.StoredRemote.RemoteBeeFileLocation);
            string legacyPath = BasisIOManagement.GetLegacyMetaCacheFilePath(discInfo.UniqueVersion);
            string unscopedPath = BasisIOManagement.GetUnscopedMetaCacheFilePath(discInfo.UniqueVersion, discInfo.DownloadedPlatform);
            string tempPath = filePath + ".tmp";
            await BasisTasks.Run(() =>
            {
                DeleteMetaIfOwnedBy(legacyPath, canonicalUrl);
                DeleteMetaIfOwnedBy(unscopedPath, canonicalUrl);
                File.WriteAllBytes(tempPath, serializedData);
                if (File.Exists(filePath))
                {
                    File.Replace(tempPath, filePath, null);
                }
                else
                {
                    File.Move(tempPath, filePath);
                }
            });
            BasisDebug.Log($"Disc info saved to {filePath}", BasisDebug.LogTag.Event);
        }
        catch (Exception ex)
        {
            BasisDebug.LogError($"Failed to save disc info: {ex.Message}", BasisDebug.LogTag.Event);
        }
    }

    public static void RemoveDiscInfo(string metaUrl)
    {
        BasisStorageManagement.DeleteStoredFile(metaUrl);
    }

    public static async Task EnsureInitializationComplete()
    {
        if (!IsInitialized)
        {
            await _initSemaphore.WaitAsync();
            try
            {
                if (!IsInitialized)
                {
                    await LoadAllDiscData();
                    IsInitialized = true;
                    _ = BasisTasks.Run(() => { try { SweepUnreferencedCacheFiles(BasisIOManagement.SessionStartUtc); } catch (Exception ex) { BasisDebug.LogWarning($"Cache sweep failed: {ex.Message}", BasisDebug.LogTag.Event); } });
                }
            }
            finally
            {
                _initSemaphore.Release();
            }
        }
    }

    private static async Task LoadAllDiscData()
    {
        BasisDebug.Log("Loading all disc data...", BasisDebug.LogTag.Event);
        string path = BasisIOManagement.GenerateFolderPath(BasisBeeConstants.AssetBundlesFolder);
        string[] files = Directory.GetFiles(path, $"*{BasisBeeConstants.BasisMetaExtension}");

        List<Task> loadTasks = new List<Task>();

        foreach (string file in files)
        {
            loadTasks.Add(BasisTasks.Run(async () =>
            {
               // BasisDebug.Log($"Loading file: {file}");
                try
                {
                    byte[] fileData = await BasisFiles.ReadAllBytesAsync(file);
                    BasisBEEExtensionMeta discInfo = MigrateToSourceScopedFiles(file, BasisSerialization.DeserializeValue<BasisBEEExtensionMeta>(fileData));
                    OnDiscData[GetDiscInfoKey(discInfo.StoredRemote.RemoteBeeFileLocation, discInfo.DownloadedPlatform)] = discInfo;
                    IndexDiscInfo(discInfo);
                }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"Failed to load disc info from {file}: {ex.Message}", BasisDebug.LogTag.Event);
                    File.Delete(file);
                }
            }));
        }

        await Task.WhenAll(loadTasks);

        BasisDebug.Log("Completed loading all disc data.");
    }

    private static void CleanupFiles(BasisStoredEncryptedBundle bundle)
    {
        BasisCacheFiles.Delete(bundle?.DownloadedBeeFileLocation);
    }
}
