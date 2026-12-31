using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// The user's own choice of world to stand in while there is no other world: offline, connecting,
/// switching worlds, or on a server without a world. It takes the place of the default loading scene.
/// <para>A lightweight one stays loaded with its objects switched off; a heavy one is unloaded.</para>
/// </summary>
[AutoStaticsCleanup]
public static partial class BasisLoadingWorld
{
    private const string SelectionFile = "LoadingWorld.BAS";

    /// <summary>Above either estimate the world is unloaded when a real world takes over.</summary>
    public static long LightweightVideoBytes => Application.isMobilePlatform ? 96L << 20 : 256L << 20;
    public static long LightweightMemoryBytes => Application.isMobilePlatform ? 96L << 20 : 256L << 20;

    private const float FloorTolerance = 0.05f;

    private sealed class Loaded
    {
        public string Url;
        public Scene Scene;
        public BasisScene BasisScene;
        public bool Lightweight;
        public bool Showing;
        public readonly List<GameObject> SwitchedOff = new List<GameObject>();
        /// <summary>The objects the world came with. Anything else in its scene was put there by the client.</summary>
        public HashSet<GameObject> Own;
    }

    /// <summary>Marks our own loads in the world scene gate.</summary>
    [NoAutoStaticsCleanup] private static readonly object LoadTag = new object();
    private static readonly HashSet<Scene> owned = new HashSet<Scene>();
    private static bool selectionRead;
    private static string url = string.Empty;
    private static string pass = string.Empty;
    private static Loaded current;
    private static bool unusable;
    private static bool loading;
    private static int arrivals;
    /// <summary>The awake scenes, but for the default loading scene.</summary>
    [NoAutoStaticsCleanup] private static readonly List<BasisScene> scenes = new List<BasisScene>();

    public static bool HasSelection
    {
        get
        {
            ReadSelection();
            return url.Length != 0;
        }
    }
    public static bool IsSelected(string candidate) => HasSelection && string.Equals(url, candidate, StringComparison.Ordinal);
    public static bool IsShowing => current != null && current.Showing;
    public static bool CanSelect => !BasisNetworkConnection.LocalPlayerIsConnected && !BasisConnectionService.ConnectInProgress;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void TrackScenes()
    {
        scenes.Clear();
        BasisScene.Ready -= AddScene;
        BasisScene.Ready += AddScene;
        BasisScene.Destroyed -= RemoveScene;
        BasisScene.Destroyed += RemoveScene;
    }

    private static void AddScene(BasisScene scene)
    {
        if (!BasisSceneFactory.IsDefaultLoadingScene(scene))
        {
            scenes.Add(scene);
        }
    }

    private static void RemoveScene(BasisScene scene) => scenes.Remove(scene);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
#if !UNITY_SERVER
        BasisSceneSnapshot.Prepare();
        BasisBundleLoadAsset.BeforeSceneActivation = BeforeActivation;
        if (BasisLocalPlayer.PlayerReady)
        {
            OnLocalPlayerReady();
        }
        else
        {
            BasisLocalPlayer.OnLocalPlayerInitialized += OnLocalPlayerReady;
        }
#endif
    }

    private static void OnLocalPlayerReady()
    {
        BasisLocalPlayer.OnLocalPlayerInitialized -= OnLocalPlayerReady;
        if (HasSelection && !AnyRealWorld(default))
        {
            _ = LoadThenShow();
        }
    }

    /// <summary>True for the scene objects of a Loading world, from their Awake on.</summary>
    public static bool Owns(Scene scene)
    {
        if (!scene.IsValid())
        {
            return false;
        }
        if (owned.Contains(scene))
        {
            return true;
        }
        // Waking up, its load is still waiting for it; once loaded, the gate has matched the two.
        object tag = scene.isLoaded ? BasisWorldSceneGate.ClaimedTag(scene) : BasisWorldSceneGate.PendingTag(scene.path);
        if (tag == LoadTag)
        {
            owned.Add(scene);
            return true;
        }
        return false;
    }

    private static bool AnyRealWorld(Scene except)
    {
        int count = scenes.Count;
        for (int index = 0; index < count; index++)
        {
            BasisScene scene = scenes[index];
            if (scene == null)
            {
                continue;
            }
            Scene unityScene = scene.gameObject.scene;
            if (unityScene != except && unityScene.isLoaded && !Owns(unityScene) && !BasisSceneFactory.IsBootFloor(scene))
            {
                return true;
            }
        }
        return false;
    }

    #region Selection

    /// <returns>null when the world is now the Loading world, else the localization key saying why not.</returns>
    public static async Task<string> TrySelect(string worldUrl, string worldPass)
    {
        if (!CanSelect)
        {
            return "library.loadingWorld.offlineOnly";
        }
        if (loading)
        {
            return "library.loadingWorld.busy";
        }
        ReadSelection();
        loading = true;
        Loaded candidate;
        string error;
        try
        {
            (candidate, error) = await Load(worldUrl, worldPass);
        }
        finally
        {
            loading = false;
        }
        if (candidate == null)
        {
            if (arrivals == 0 && BasisSceneSnapshot.Covering)
            {
                GiveViewBack();
            }
            return error;
        }
        Loaded previous = current;
        url = worldUrl;
        pass = worldPass;
        unusable = false;
        current = candidate;
        WriteSelection();
        bool show = !AnyRealWorld(default);
        if (show)
        {
            await BasisSceneSnapshot.Cover();
            show = current == candidate && !AnyRealWorld(default);
        }
        if (previous != null)
        {
            previous.Showing = false;
        }
        if (show)
        {
            Show(candidate);
        }
        else if (!candidate.Lightweight)
        {
            current = null;
            await Unload(candidate);
        }
        if (previous != null)
        {
            await Unload(previous);
        }
        if (arrivals == 0)
        {
            GiveViewBack();
        }
        return null;
    }

    public static async Task Clear()
    {
        ReadSelection();
        url = string.Empty;
        pass = string.Empty;
        unusable = false;
        WriteSelection();
        Loaded old = current;
        current = null;
        if (old == null)
        {
            return;
        }
        if (old.Showing)
        {
            // Bring the default scene in first so there is always a floor under the player.
            await BasisSceneSnapshot.Cover();
            if (!AnyRealWorld(default))
            {
                await BasisSceneFactory.LoadLoadingScene();
            }
        }
        await Unload(old);
        if (arrivals == 0)
        {
            GiveViewBack();
        }
    }

    private static void ReadSelection()
    {
        if (selectionRead)
        {
            return;
        }
        selectionRead = true;
        string[] parts = BasisDataStore.LoadString(SelectionFile, string.Empty).Split('\n');
        if (parts.Length == 2)
        {
            url = parts[0];
            pass = parts[1];
        }
    }

    private static void WriteSelection() => BasisDataStore.SaveString(url.Length == 0 ? string.Empty : url + "\n" + pass, SelectionFile);

    #endregion

    #region World changes

    /// <summary>The last world has gone.</summary>
    /// <returns>True when the Loading world is up, false when the default loading scene is needed.</returns>
    public static bool OnNoWorld()
    {
#if UNITY_SERVER
        return false;
#else
        if (!HasSelection || unusable || DirectHolding)
        {
            return false;
        }
        if (current != null && current.Scene.isLoaded)
        {
            // The old world is already gone, so there is nothing left to take a picture of.
            Show(current);
            GiveViewBack();
            return true;
        }
        // During a quick reconnection a world still to be loaded waits: the server's is on its way.
        if (!quickReconnect)
        {
            _ = LoadThenShow();
        }
        return false;
#endif
    }

    /// <summary>A world that is not ours has woken up.</summary>
    public static void OnWorldArrived(Scene arrived)
    {
        if (current == null || !current.Showing)
        {
            return;
        }
        Hide(current);
        UseProbesOf(arrived);
        if (!current.Lightweight)
        {
            Loaded heavy = current;
            current = null;
            _ = UnloadNextFrame(heavy);
        }
    }

    /// <summary>Called before a world is unloaded, to have a picture of it in front of the view when it goes.</summary>
    public static async Task BeforeWorldRemoval(Scene scene)
    {
#if !UNITY_SERVER
        if (HasSelection && !unusable && !IsShowing && !AnyRealWorld(scene))
        {
            await BasisSceneSnapshot.Cover();
        }
#else
        await Task.CompletedTask;
#endif
    }

    /// <summary>Called after a world was unloaded: gives the view back unless a load of ours is still going to.</summary>
    public static void AfterWorldRemoval()
    {
        if (BasisSceneSnapshot.Covering && arrivals == 0 && !loading)
        {
            GiveViewBack();
        }
    }

    /// <summary>Has a picture of the view in front of it before a world appears over the Loading world, or before ours appears.</summary>
    private static async Task<Action> BeforeActivation(object sceneTag)
    {
        if (Equals(sceneTag, LoadTag))
        {
            // Whoever asked for our world fades the picture out.
            if (!AnyRealWorld(default))
            {
                await BasisSceneSnapshot.Cover();
            }
            return null;
        }
        if (!IsShowing)
        {
            return null;
        }
        arrivals++;
        await BasisSceneSnapshot.Cover();
        return () =>
        {
            if (--arrivals == 0)
            {
                GiveViewBack();
            }
        };
    }

    #endregion

    #region Direct switch

    private static int directSwitches;
    private static bool directPromoted;
    private static float directStartedAt;

    /// <summary>
    /// A direct switch normally shows nothing but the picture. If the new world has not appeared after this long, and the user
    /// has a Loading world, the Loading world is put underneath the picture, as for any other wait.
    /// </summary>
    private const float DirectPatienceSeconds = 2f;

    /// <summary>True while a direct switch keeps the picture up and nothing is put in between.</summary>
    private static bool DirectHolding => directSwitches > 0 && !directPromoted;

    /// <summary>
    /// Called before the worlds are swapped for one that is already downloaded (a synchronized preload): a picture of the
    /// view is put up first, and nothing is put in between, not the Loading world and not the default scene. The callback
    /// it returns must be run once the new world is in; it fades the picture out.
    /// </summary>
    public static async Task<Action> BeforeDirectSwitch()
    {
#if !UNITY_SERVER
        directSwitches++;
        try
        {
            await BasisSceneSnapshot.Cover();
        }
        catch
        {
            EndDirectSwitch();
            throw;
        }
        if (directSwitches == 1)
        {
            directStartedAt = Time.unscaledTime;
        }
        return EndDirectSwitch;
#else
        await Task.CompletedTask;
        return null;
#endif
    }

    private static void EndDirectSwitch()
    {
        if (directSwitches > 0 && --directSwitches == 0)
        {
            directPromoted = false;
            if (arrivals == 0 && !loading && BasisSceneSnapshot.Covering)
            {
                GiveViewBack();
            }
        }
    }

    #endregion

    #region Server switch

    /// <summary>
    /// A reconnection keeps the picture of the old world up this long whatever happens. After that it goes on only while the server's world
    /// looks nearly loaded, and never past the longest.
    /// </summary>
    private const float QuickReconnectPatienceSeconds = 2f;
    private const float QuickReconnectLongestSeconds = 6f;
    private const float NearlyLoadedSeconds = 1.5f;
    private const float LoadStalledSeconds = 1f;
    private const float QuickFadeSeconds = 0.2f;
    private static bool quickReconnect;
    private static bool switching;
    private static bool switchQuick;
    private static bool oldWorldGone;
    private static float switchStartedAt;
    private static float movedAt;
    private static float furthest;

    private static void GiveViewBack()
    {
        // A quick reconnection keeps the picture up until the server's world is back, or it has taken too long.
        // A direct switch fades it out itself, once the new world is in.
        if (!quickReconnect && !DirectHolding)
        {
            BasisSceneSnapshot.FadeOut();
        }
    }

    /// <summary>
    /// Called before leaving a server for another, or for the same one again: has a picture of the view in front of it
    /// first, so that nothing disappears in view. The task it returns a callback from must be run once the old session is gone.
    /// </summary>
    public static async Task<Action> BeforeServerSwitch(bool sameServer)
    {
#if !UNITY_SERVER
        if (HasSelection && !unusable && AnyRealWorld(default))
        {
            // A switch still being waited out is replaced by this one.
            switching = false;
            quickReconnect = sameServer;
            await BasisSceneSnapshot.Cover();
            return () => EndServerSwitch(sameServer);
        }
#else
        await Task.CompletedTask;
#endif
        return null;
    }

    private static void EndServerSwitch(bool quick)
    {
        switching = true;
        switchQuick = quick;
        switchStartedAt = Time.unscaledTime;
        oldWorldGone = false;
        furthest = 0f;
        movedAt = switchStartedAt;
    }

    /// <summary>Waits out a server switch. Called every frame by BasisEventDriver.</summary>
    public static void Simulate()
    {
        if (DirectHolding && HasSelection && !unusable && !IsShowing && !loading && arrivals == 0
            && Time.unscaledTime - directStartedAt >= DirectPatienceSeconds && !AnyRealWorld(default))
        {
            // The new world is taking its time: the Loading world goes underneath the picture, which then fades into it.
            directPromoted = true;
            _ = LoadThenShow();
        }
        if (!switching)
        {
            return;
        }
        float now = Time.unscaledTime;
        BasisProgressReport worldLoad = BasisLoadHandler.WorldLoad;
        if (worldLoad != null && worldLoad.Furthest != furthest)
        {
            furthest = worldLoad.Furthest;
            movedAt = now;
        }
        if (now - switchStartedAt < QuickReconnectPatienceSeconds
            || (switchQuick && now - switchStartedAt < QuickReconnectLongestSeconds && IsWorldNearlyLoaded(now - movedAt)))
        {
            if (!AnyRealWorld(default))
            {
                oldWorldGone = true;
                // Not a reconnection: from here the Loading world is what there is to see.
                if (switchQuick)
                {
                    return;
                }
            }
            else if (!oldWorldGone || arrivals > 0 || loading)
            {
                return;
            }
        }
        switching = false;
        quickReconnect = false;
        // A heavy Loading world was left out so as not to load it beside the server's. It is wanted after all.
        if (switchQuick && HasSelection && !unusable && !IsShowing && !AnyRealWorld(default))
        {
            _ = LoadThenShow();
        }
        if (BasisSceneSnapshot.Covering && arrivals == 0 && !loading && !DirectHolding)
        {
            BasisSceneSnapshot.FadeOut(switchQuick && oldWorldGone && AnyRealWorld(default) ? QuickFadeSeconds : BasisSceneSnapshot.Seconds);
        }
    }

    /// <summary>
    /// Guesses from the pace so far whether the world being loaded is about to appear.
    /// </summary>
    private static bool IsWorldNearlyLoaded(float sinceProgress)
    {
        // Held just before appearing, waiting for the picture or activating.
        if (arrivals > 0)
        {
            return true;
        }
        BasisProgressReport worldLoad = BasisLoadHandler.WorldLoad;
        if (worldLoad == null || worldLoad.Furthest <= 0f || sinceProgress > LoadStalledSeconds)
        {
            return false;
        }
        float elapsed = Time.unscaledTime - BasisLoadHandler.WorldLoadStartedAt;
        float remaining = elapsed * (BasisProgressReport.MaxValue - worldLoad.Furthest) / worldLoad.Furthest;
        return remaining <= NearlyLoadedSeconds;
    }

    #endregion

    #region Loading

    private static async Task LoadThenShow()
    {
        if (loading)
        {
            return;
        }
        loading = true;
        string wanted = url;
        try
        {
            (Loaded loadedWorld, string error) = await Load(url, pass);
            if (loadedWorld == null)
            {
                // The default loading scene stays. Not tried again until the next start or selection.
                unusable = wanted == url;
                BasisDebug.LogWarning($"Loading world {wanted} was not used: {error}", BasisDebug.LogTag.Scene);
                return;
            }
            if (wanted != url)
            {
                await Unload(loadedWorld);
                return;
            }
            current = loadedWorld;
            if (!AnyRealWorld(default))
            {
                await BasisSceneSnapshot.Cover();
            }
            if (current != loadedWorld)
            {
                return;
            }
            if (!DirectHolding && !AnyRealWorld(default))
            {
                Show(loadedWorld);
            }
            else if (!loadedWorld.Lightweight)
            {
                current = null;
                await Unload(loadedWorld);
            }
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"Loading world failed: {e}", BasisDebug.LogTag.Scene);
        }
        finally
        {
            loading = false;
            if (arrivals == 0 && BasisSceneSnapshot.Covering)
            {
                GiveViewBack();
            }
        }
    }

    /// <summary>Loads and checks a world, and leaves it switched off.</summary>
    private static async Task<(Loaded, string)> Load(string worldUrl, string worldPass)
    {
        BasisLoadableBundle bundle = new BasisLoadableBundle
        {
            BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle
            {
                RemoteBeeFileLocation = worldUrl,
                IsNetworkSourced = !BasisIOManagement.IsLocalBeeUrl(worldUrl),
            },
            UnlockPassword = worldPass,
        };
        BasisScene previousInstance = BasisScene.Instance;
        Scene scene;
        try
        {
            await BasisLoadHandler.EnsureInitializationComplete();
            scene = await BasisLoadHandler.LoadSceneBundle(false, bundle, new BasisProgressReport(), CancellationToken.None, sceneTag: LoadTag);
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"Loading world could not be loaded: {e}", BasisDebug.LogTag.Scene);
            return (null, "library.loadingWorld.loadFailed");
        }
        if (previousInstance != null)
        {
            BasisScene.Instance = previousInstance;
        }
        if (!scene.IsValid() || !scene.isLoaded)
        {
            return (null, "library.loadingWorld.loadFailed");
        }
        owned.Add(scene);
        Loaded result = new Loaded { Url = worldUrl, Scene = scene };
        string error = BasisScene.SceneTraversalFindBasisScene(scene, out result.BasisScene) ? Check(result.BasisScene) : "library.loadingWorld.loadFailed";
        if (error != null)
        {
            await Unload(result);
            return (null, error);
        }
        long bundleBytes = bundle.BasisBundleConnector != null && bundle.BasisBundleConnector.GetPlatform(out BasisBundleGenerated generated) ? generated.EndByte : 0;
        result.Lightweight = IsLightweight(scene, bundleBytes);
        result.Own = new HashSet<GameObject>(scene.GetRootGameObjects());
        Hide(result);
        return (result, null);
    }

    /// <summary>
    /// The spawn must be the origin, and there must be ground at Y=0 under the whole 1m x 1m around it.
    /// </summary>
    private static string Check(BasisScene basisScene)
    {
        if (basisScene.SpawnMode != BasisSceneSpawnMode.SpawnPoint || (basisScene.SpawnPoint != null && basisScene.SpawnPoint.position != Vector3.zero))
        {
            return "library.loadingWorld.spawnNotOrigin";
        }
        Scene scene = basisScene.gameObject.scene;
        int playerLayer = BasisLocalPlayer.Instance.LocalCharacterDriver.characterController.gameObject.layer;
        Physics.SyncTransforms();
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                Vector3 origin = new Vector3(x * 0.245f, 0.5f, z * 0.245f);
                bool ground = false;
                foreach (RaycastHit hit in Physics.RaycastAll(origin, Vector3.down, 0.5f + FloorTolerance, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                {
                    Collider collider = hit.collider;
                    if (collider.gameObject.scene == scene && Mathf.Abs(hit.point.y) <= FloorTolerance
                        && !Physics.GetIgnoreLayerCollision(playerLayer, collider.gameObject.layer)
                        && (collider.attachedRigidbody == null || collider.attachedRigidbody.isKinematic))
                    {
                        ground = true;
                        break;
                    }
                }
                if (!ground)
                {
                    return "library.loadingWorld.noFloor";
                }
            }
        }
        return null;
    }

    private static void Show(Loaded world)
    {
        foreach (GameObject root in world.SwitchedOff)
        {
            if (root != null)
            {
                root.SetActive(true);
            }
        }
        world.SwitchedOff.Clear();
        world.Showing = true;
        SceneManager.SetActiveScene(world.Scene);
        UseProbesOf(world.Scene);
        BasisScene.Instance = world.BasisScene;
        BasisSceneLoad.SetIfPlayerShouldSpawnOnSceneLoad(true);
        BasisSceneFactory.Initialize(world.BasisScene);
        BasisSceneFactory.DestroyBootPlaceholders();
        if (BasisLocalPlayer.Instance != null)
        {
            BasisSceneFactory.SpawnPlayer(BasisLocalPlayer.Instance);
        }
    }

    /// <summary>
    /// Unity keeps lighting from the probes of whichever world came first until told otherwise. Does nothing for a
    /// world without any.
    /// </summary>
    private static void UseProbesOf(Scene scene)
    {
        ProbeReferenceVolume.instance.SetActiveScene(scene);
    }

    /// <summary>
    /// The client's new objects land in the active scene, which is ours while the Loading world is shown. They are
    /// moved to the boot scene so they are not switched off or unloaded with it.
    /// </summary>
    private static void KeepClientObjects(Loaded world)
    {
        Scene boot = SceneManager.GetSceneByBuildIndex(0);
        // No record of what it came with: a world that failed its checks, unloaded before anything could use it.
        if (world.Own == null || !boot.isLoaded || boot == world.Scene)
        {
            return;
        }
        foreach (GameObject root in world.Scene.GetRootGameObjects())
        {
            if (!world.Own.Contains(root))
            {
                SceneManager.MoveGameObjectToScene(root, boot);
            }
        }
    }

    private static void Hide(Loaded world)
    {
        world.Showing = false;
        if (!world.Scene.isLoaded)
        {
            return;
        }
        // Probe volume data has to have been taken in before it is switched off, or Unity never lets go of it and
        // throws "same key has already been added" when the world is switched back on.
        ProbeReferenceVolume.instance.PerformPendingOperations();
        KeepClientObjects(world);
        foreach (GameObject root in world.Scene.GetRootGameObjects())
        {
            if (root.activeSelf)
            {
                world.SwitchedOff.Add(root);
                root.SetActive(false);
            }
        }
    }

    private static async Task UnloadNextFrame(Loaded world)
    {
        // A world may not be unloaded from inside another world's Awake.
        await Awaitable.NextFrameAsync();
        await Unload(world);
        BasisMemoryReclaim.Request("loading world unload");
    }

    private static async Task Unload(Loaded world)
    {
        world.Showing = false;
        if (world.Scene.IsValid() && world.Scene.isLoaded)
        {
            KeepClientObjects(world);
            AsyncOperation unload = SceneManager.UnloadSceneAsync(world.Scene);
            if (unload != null)
            {
                await unload;
            }
        }
        owned.Remove(world.Scene);
    }

    #endregion

    #region Weight

    /// <summary>Estimated from the assets themselves, as the profiler's figures are not there in release players.</summary>
    private static bool IsLightweight(Scene scene, long bundleBytes)
    {
        HashSet<Object> assets = new HashSet<Object>();
        List<int> textureIds = new List<int>();
        void AddMaterial(Material material)
        {
            if (material == null || !assets.Add(material))
            {
                return;
            }
            textureIds.Clear();
            material.GetTexturePropertyNameIDs(textureIds);
            foreach (int id in textureIds)
            {
                Texture texture = material.GetTexture(id);
                if (texture != null)
                {
                    assets.Add(texture);
                }
            }
        }
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    AddMaterial(material);
                }
                Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                    : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh != null)
                {
                    assets.Add(mesh);
                }
                if (renderer.lightmapIndex >= 0 && renderer.lightmapIndex < LightmapSettings.lightmaps.Length)
                {
                    LightmapData lightmap = LightmapSettings.lightmaps[renderer.lightmapIndex];
                    if (lightmap.lightmapColor != null) assets.Add(lightmap.lightmapColor);
                    if (lightmap.lightmapDir != null) assets.Add(lightmap.lightmapDir);
                    if (lightmap.shadowMask != null) assets.Add(lightmap.shadowMask);
                }
            }
            foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
            {
                if (collider.sharedMesh != null) assets.Add(collider.sharedMesh);
            }
            foreach (AudioSource source in root.GetComponentsInChildren<AudioSource>(true))
            {
                if (source.clip != null) assets.Add(source.clip);
            }
            foreach (ReflectionProbe probe in root.GetComponentsInChildren<ReflectionProbe>(true))
            {
                if (probe.bakedTexture != null) assets.Add(probe.bakedTexture);
            }
        }

        long video = 0;
        long memory = bundleBytes;
        foreach (Object asset in assets)
        {
            switch (asset)
            {
                case Texture texture:
                    video += TextureBytes(texture);
                    break;
                case Mesh mesh:
                    long bytes = MeshBytes(mesh);
                    video += bytes;
                    if (mesh.isReadable) memory += bytes;
                    break;
                case AudioClip clip:
                    if (clip.loadType != AudioClipLoadType.Streaming)
                    {
                        // Decompressed size is the upper bound.
                        memory += (long)clip.samples * clip.channels * 2;
                    }
                    break;
            }
        }
        bool light = video <= LightweightVideoBytes && memory <= LightweightMemoryBytes;
        BasisDebug.Log($"Loading world: about {video >> 20} MB video memory, {memory >> 20} MB memory, {(light ? "kept loaded" : "unloaded when not shown")}.", BasisDebug.LogTag.Scene);
        return light;
    }

    private static long TextureBytes(Texture texture)
    {
        int layers = texture switch
        {
            Cubemap => 6,
            Texture2DArray array => array.depth,
            CubemapArray cubes => cubes.cubemapCount * 6,
            Texture3D volume => volume.depth,
            _ => 1,
        };
        GraphicsFormat format = texture.graphicsFormat;
        if (format == GraphicsFormat.None)
        {
            return (long)texture.width * texture.height * 4 * layers;
        }
        long bytes = 0;
        int mips = Mathf.Max(1, texture.mipmapCount);
        for (int mip = 0; mip < mips; mip++)
        {
            bytes += GraphicsFormatUtility.ComputeMipmapSize(Mathf.Max(1, texture.width >> mip), Mathf.Max(1, texture.height >> mip), format);
        }
        return bytes * layers;
    }

    private static long MeshBytes(Mesh mesh)
    {
        long bytes = 0;
        for (int stream = 0; stream < mesh.vertexBufferCount; stream++)
        {
            bytes += (long)mesh.GetVertexBufferStride(stream) * mesh.vertexCount;
        }
        long indices = 0;
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            indices += mesh.GetIndexCount(sub);
        }
        return bytes + indices * (mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4);
    }

    #endregion
}
