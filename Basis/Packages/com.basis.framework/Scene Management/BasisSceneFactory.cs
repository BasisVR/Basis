using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[AutoStaticsCleanup]
public static partial class BasisSceneFactory
{
    public const string BasisLoadingSceneKey = "BasisLoadingScene";
    /// <summary>Clip planes of a scene that has no camera.</summary>
    public const float DefaultNearClip = 0.01f;
    public const float DefaultFarClip = 1000f;

    public static BasisScene BasisScene;
    private static float timeSinceLastCheck = 0f;
    public static float RespawnCheckTimer = 5f;
    public static float RespawnHeight = -100f;
    public static BasisLocalPlayer BasisLocalPlayer;
    private static bool _isLoadingLoadingScene = false;
    [NoAutoStaticsCleanup] private static AsyncOperationHandle<SceneInstance>? _loadingSceneHandle = null;
    private static readonly Dictionary<BasisScene, int> readyOrder = new Dictionary<BasisScene, int>();
    private static int readyCounter;
    private static BasisScene heldScene;
    private static Func<bool> heldValid;
    public static BasisScene HeldMainScene => HeldValid() ? heldScene : null;
    public static void Initialize()
    {
        BasisScene.Ready += OnSceneReady;
        BasisScene.Destroyed += BasisSceneDestroyed;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
    }
    public static void DeInitialize()
    {
        BasisScene.Ready -= OnSceneReady;
        BasisScene.Destroyed -= BasisSceneDestroyed;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        ClearHold();
        readyOrder.Clear();
        sceneCameras.Clear();
        ReleasePhysicsCatchUp();
    }
    private static int ReadyOrder(BasisScene scene)
    {
        if (!readyOrder.TryGetValue(scene, out int order))
        {
            order = ++readyCounter;
            readyOrder[scene] = order;
        }
        return order;
    }
    private static void OnSceneReady(BasisScene scene)
    {
        if (BasisLoadingWorld.Owns(scene.gameObject.scene))
        {
            // Loaded to be checked or kept: it takes spawn, camera and lighting only when BasisLoadingWorld shows it.
            SilenceCamera(scene.MainCamera);
            return;
        }
        ReadyOrder(scene);
        if (!IsPlaceholder(scene))
        {
            BasisLoadingWorld.OnWorldArrived(scene.gameObject.scene);
        }
        if (HeldValid() && scene != heldScene)
        {
            AttachSecondaryScene(scene);
            return;
        }
        Initialize(scene);
    }
    private static void AttachSecondaryScene(BasisScene scene)
    {
        BasisDebug.Log("Scene " + scene.gameObject.scene.name + " loaded while " + heldScene.gameObject.scene.name + " keeps the main scene, leaving spawn, camera and lighting alone.", BasisDebug.LogTag.Scene);
        if (scene.MainCamera != null)
        {
            sceneCameras[scene] = CaptureCamera(scene.MainCamera);
            GameObject.DestroyImmediate(scene.MainCamera.gameObject);
        }
        DestroyForeignMainCameras();
        AttachMixerToAllSceneAudioSources();
    }
    private static bool HeldValid()
    {
        if (heldScene == null)
        {
            return false;
        }
        if (heldScene != BasisScene || !heldScene.gameObject.scene.isLoaded || (heldValid != null && !heldValid()))
        {
            ClearHold();
            return false;
        }
        return true;
    }
    private static void ClearHold()
    {
        heldScene = null;
        heldValid = null;
    }
    private static void SilenceCamera(Camera camera)
    {
        if (camera == null)
        {
            return;
        }
        camera.enabled = false;
        if (camera.TryGetComponent(out AudioListener listener))
        {
            listener.enabled = false;
        }
    }
    /// <summary>The default loading scene or the floor the client boots on: nothing the user chose.</summary>
    public static bool IsPlaceholder(BasisScene scene) => scene != null && (IsDefaultLoadingScene(scene) || IsBootFloor(scene));
    public static bool IsDefaultLoadingScene(BasisScene scene)
    {
        return InLoadingScene(scene) || scene.gameObject.scene.path.EndsWith("com.basis.framework/Scenes/loading.unity", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Only reliable once the floor's objects have all been enabled, which is not yet so from its Awake.</summary>
    public static bool IsBootFloor(BasisScene scene)
    {
        Transform transform = scene.transform;
        int count = BasisOnSceneLoadCleanup.Live.Count;
        for (int index = 0; index < count; index++)
        {
            if (transform.IsChildOf(BasisOnSceneLoadCleanup.Live[index].transform))
            {
                return true;
            }
        }
        return false;
    }
    public static void DestroyBootPlaceholders()
    {
        int count = BasisOnSceneLoadCleanup.Live.Count;
        for (int index = 0; index < count; index++)
        {
            Object.Destroy(BasisOnSceneLoadCleanup.Live[index].gameObject);
        }
    }
    private static bool InLoadingScene(BasisScene scene)
    {
        return scene != null && _loadingSceneHandle != null && _loadingSceneHandle.Value.IsValid() && scene.gameObject.scene == _loadingSceneHandle.Value.Result.Scene;
    }
    public static bool CanHoldMainScene(BasisScene scene)
    {
        if (scene == null || !scene.IsReady || !scene.gameObject.scene.isLoaded || InLoadingScene(scene) || BasisLoadingWorld.Owns(scene.gameObject.scene))
        {
            return false;
        }
        if (BasisScene == null || BasisScene == scene || InLoadingScene(BasisScene) || BasisLoadingWorld.Owns(BasisScene.gameObject.scene))
        {
            return true;
        }
        return ReadyOrder(scene) < ReadyOrder(BasisScene);
    }
    public static bool HoldMainScene(BasisScene scene, Func<bool> stillValid, bool respawn)
    {
        if (!CanHoldMainScene(scene))
        {
            return false;
        }
        bool changed = BasisScene != scene;
        if (changed)
        {
            Initialize(scene);
        }
        heldScene = scene;
        heldValid = stillValid;
        MakeActive(scene);
        if (changed && respawn && BasisLocalPlayer.Instance != null)
        {
            RespawnPlayer(BasisLocalPlayer.Instance);
        }
        return true;
    }
    public static void ReleaseMainScene(BasisScene scene)
    {
        if (scene != null && heldScene == scene)
        {
            ClearHold();
        }
    }
    public static bool IsHeldElsewhere(Scene scene)
    {
        return HeldValid() && heldScene.gameObject.scene != scene;
    }
    private static void MakeActive(BasisScene scene)
    {
        if (scene == null)
        {
            return;
        }
        Scene unityScene = scene.gameObject.scene;
        if (unityScene.IsValid() && unityScene.isLoaded && SceneManager.GetActiveScene() != unityScene)
        {
            SceneManager.SetActiveScene(unityScene);
        }
    }
    private static void OnActiveSceneChanged(Scene previous, Scene next)
    {
        if (HeldValid() && next != heldScene.gameObject.scene)
        {
            MakeActive(heldScene);
        }
    }
    private static void OnSceneUnloaded(Scene unloadedScene)
    {
        // Check if any BasisScene still exists after the scene was unloaded
        BasisScene[] scenes = Object.FindObjectsByType<BasisScene>(FindObjectsInactive.Exclude);
        if (scenes.Length == 0)
        {
            // Everything that world owned is orphaned now, and a stall is invisible against the
            // loading screen that is about to come up. Players, avatars and their assets are
            // DontDestroyOnLoad, so they stay referenced through the pass.
            BasisMemoryReclaim.Request("world unload");
            if (!BasisLoadingWorld.OnNoWorld())
            {
                _ = LoadLoadingScene();
            }
            return;
        }
        if (BasisScene != null)
        {
            MakeActive(BasisScene);
        }
    }
    public static void BasisSceneDestroyed(BasisScene UnloadingScene)
    {
        readyOrder.Remove(UnloadingScene);
        sceneCameras.Remove(UnloadingScene);
        if (heldScene == UnloadingScene)
        {
            ClearHold();
        }
        if(UnloadingScene != BasisScene)
        {
            return;
        }
        BasisScene latest = null;
        int latestOrder = int.MinValue;
        BasisScene[] scenes = Object.FindObjectsByType<BasisScene>(FindObjectsInactive.Exclude);
        foreach(BasisScene potentialMainScene in scenes)
        {
            if (potentialMainScene == UnloadingScene || !potentialMainScene.gameObject.scene.isLoaded)
            {
                continue;
            }
            int order = ReadyOrder(potentialMainScene);
            if (order > latestOrder)
            {
                latest = potentialMainScene;
                latestOrder = order;
            }
        }
        if (latest != null)
        {
            Initialize(latest);
            MakeActive(latest);
        }
    }
    public static async Task LoadLoadingScene()
    {
        if (_isLoadingLoadingScene)
        {
            BasisDebug.Log("Loading scene load already in progress, skipping.", BasisDebug.LogTag.Scene);
            return;
        }
        _isLoadingLoadingScene = true;
        try
        {
            BasisDebug.Log("No BasisScene found after scene unload. Loading BasisLoadingScene.", BasisDebug.LogTag.Scene);
            BasisLocalPlayer.SpawnPlayerOnSceneLoad = true;
            AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(BasisLoadingSceneKey, LoadSceneMode.Additive, activateOnLoad: true);
            while (!handle.IsDone)
            {
                await Task.Yield();
            }
            await handle.Task;
            _loadingSceneHandle = handle;
            BasisDebug.Log("BasisLoadingScene loaded successfully.", BasisDebug.LogTag.Scene);
            // The Loading world may have come up while this was on its way.
            if (BasisLoadingWorld.IsShowing)
            {
                UnloadLoadingScene();
            }
        }
        catch (Exception ex)
        {
            BasisDebug.LogError($"Error loading BasisLoadingScene: {ex}", BasisDebug.LogTag.Scene);
        }
        finally
        {
            _isLoadingLoadingScene = false;
        }
    }
    private static async void UnloadLoadingScene()
    {
        if (_loadingSceneHandle == null)
        {
            return;
        }
        try
        {
            BasisDebug.Log("Unloading BasisLoadingScene.", BasisDebug.LogTag.Scene);
            AsyncOperationHandle<SceneInstance> handle = _loadingSceneHandle.Value;
            _loadingSceneHandle = null;
            await Addressables.UnloadSceneAsync(handle).Task;
            BasisDebug.Log("BasisLoadingScene unloaded successfully.", BasisDebug.LogTag.Scene);
        }
        catch (Exception ex)
        {
            BasisDebug.LogError($"Error unloading BasisLoadingScene: {ex}", BasisDebug.LogTag.Scene);
        }
    }
    public static void Initialize(BasisScene scene)
    {
        // If a loading scene is active and a different BasisScene is now ready, unload the loading scene
        if (_loadingSceneHandle != null && _loadingSceneHandle.Value.IsValid())
        {
            Scene loadingScene = _loadingSceneHandle.Value.Result.Scene;
            if (scene.gameObject.scene != loadingScene)
            {
                UnloadLoadingScene();
            }
        }
        BasisScene = scene;
        HoldPhysicsCatchUp();
        AttachMixerToAllSceneAudioSources();
        RespawnCheckTimer = BasisScene.RespawnCheckTimer;
        RespawnHeight = BasisScene.RespawnHeight;
        ApplySceneCamera(scene);
        DestroyForeignMainCameras();
        if (BasisLocalPlayer.Instance != null)
        {
            BasisLocalPlayer = BasisLocalPlayer.Instance;
        }
        else
        {
            BasisLocalPlayer = GameObject.FindAnyObjectByType<BasisLocalPlayer>(FindObjectsInactive.Exclude);
        }
        ForceLoadProbeVolumeData(scene.gameObject.scene);
    }
    /// <summary>Gives the local camera the settings of the scene's camera, or the default clip planes when the scene has none.</summary>
    public static void ApplySceneCamera(BasisScene scene)
    {
        if (scene.MainCamera != null)
        {
            BNL.Log("Loading Camera Properties From Camera " + scene.MainCamera.gameObject.name);
            SceneCameraSettings settings = CaptureCamera(scene.MainCamera);
            sceneCameras[scene] = settings;
            ApplyCameraSettings(settings);
            GameObject.DestroyImmediate(scene.MainCamera.gameObject);
            BasisDebug.Log("Destroying Main Camera Attached To Scene");
        }
        else if (sceneCameras.TryGetValue(scene, out SceneCameraSettings remembered))
        {
            ApplyCameraSettings(remembered);
        }
        else
        {
            BasisDebug.Log("No attached camera to scene script Found, using the default clip planes");
            // Without this, the clip planes of the scene before it would stay.
            if (BasisLocalCameraDriver.Instance != null)
            {
                BasisLocalCameraDriver.Instance.SetDesiredClipPlanes(DefaultFarClip, DefaultNearClip);
            }
        }
    }
    private static void DestroyForeignMainCameras()
    {
        List<GameObject> MainCameras = new List<GameObject>();
        GameObject.FindGameObjectsWithTag("MainCamera", MainCameras);
        int Count = MainCameras.Count;
        for (int Index = 0; Index < Count; Index++)
        {
            GameObject PC = MainCameras[Index];
            if (PC.TryGetComponent(out Camera camera))
            {
                if (camera != BasisLocalCameraDriver.Instance.Camera)
                {
                //    LoadCameraPropertys(camera);
                    GameObject.DestroyImmediate(camera.gameObject);
                }
                else
                {
                  //  BasisDebug.Log("No New main Camera Found");
                }
            }
        }
    }
    private const int PhysicsHoldFrames = 8;
    private static bool s_physicsHeld;
    private static float s_maximumDeltaTimeBefore;
    private static int s_physicsHoldVersion;

    /// <summary>
    /// The frames after a world activates run at most two physics steps each: the activation frame is long, and the fixed-step
    /// catch-up after it (up to maximumDeltaTime, 16 steps at 50 Hz) stacked another stall on the frames right after it.
    /// </summary>
    private static async void HoldPhysicsCatchUp()
    {
        if (!s_physicsHeld)
        {
            s_maximumDeltaTimeBefore = Time.maximumDeltaTime;
            s_physicsHeld = true;
        }
        Time.maximumDeltaTime = Mathf.Min(s_maximumDeltaTimeBefore, Time.fixedDeltaTime * 2f);
        int version = ++s_physicsHoldVersion;
        for (int Index = 0; Index < PhysicsHoldFrames; Index++)
        {
            await Awaitable.NextFrameAsync();
        }
        if (version == s_physicsHoldVersion)
        {
            ReleasePhysicsCatchUp();
        }
    }
    private static void ReleasePhysicsCatchUp()
    {
        if (!s_physicsHeld)
        {
            return;
        }
        Time.maximumDeltaTime = s_maximumDeltaTimeBefore;
        s_physicsHeld = false;
    }
    private static void ForceLoadProbeVolumeData(Scene scene)
    {
        if (!ProbeReferenceVolume.instance.isInitialized)
        {
            return;
        }
        // Find ProbeVolumePerSceneData directly in the scene hierarchy.
        // SetActiveScene uses a GUID-based lookup that can fail for bundle-loaded scenes
        // or if the component hasn't registered yet due to enable ordering.
        List<ProbeVolumePerSceneData> found = new List<ProbeVolumePerSceneData>();
        List<ProbeVolumePerSceneData> perRoot = new List<ProbeVolumePerSceneData>();
        GameObject[] rootObjects = scene.GetRootGameObjects();
        for (int i = 0; i < rootObjects.Length; i++)
        {
            rootObjects[i].GetComponentsInChildren(true, perRoot);
            found.AddRange(perRoot);
        }
        // Only a component that is active in the hierarchy is usable: the toggle below works through
        // OnDisable/OnEnable, and neither runs on an inactive GameObject, so picking one parented under
        // a disabled object makes this whole function a silent no-op.
        ProbeVolumePerSceneData perSceneData = null;
        int foundCount = found.Count;
        for (int i = 0; i < foundCount; i++)
        {
            if (found[i].gameObject.activeInHierarchy && found[i].bakingSet != null)
            {
                perSceneData = found[i];
                break;
            }
        }
        if (perSceneData == null)
        {
            if (foundCount != 0)
            {
                BasisDebug.LogWarning("Scene " + scene.name + " has " + foundCount + " ProbeVolumePerSceneData components but none of them is active with a baking set, so it has no adaptive probe volume lighting.", BasisDebug.LogTag.Scene);
            }
            return;
        }
        // Unity keeps exactly one of these per scene. Copies dragged in with pasted content share the
        // scene GUID, so they collide in the pending load/unload maps and any one of them disabling
        // cancels the cell load for the whole scene.
        if (foundCount > 1)
        {
            BasisDebug.LogWarning("Scene " + scene.name + " has " + foundCount + " ProbeVolumePerSceneData components, removing " + (foundCount - 1) + " duplicates.", BasisDebug.LogTag.Scene);
            for (int i = 0; i < foundCount; i++)
            {
                if (found[i] != perSceneData)
                {
                    Object.DestroyImmediate(found[i]);
                }
            }
        }
        // Switch baking set if it differs from the current one
        try
        {
            ProbeReferenceVolume.instance.SetActiveBakingSet(perSceneData.bakingSet);
            // Stream cells in first so the toggle's disable releases them; otherwise the re-enable re-initializes a dirty baking set and throws on a duplicate cell key.
            ProbeReferenceVolume.instance.PerformPendingOperations();
            // Re-trigger registration so this scene's cells are queued for loading.
            // Handles same-baking-set (where SetActiveBakingSet is a no-op)
            // and timing issues (where OnEnable ran before the baking set was correct).
            if (!HasOtherRegisteredPerSceneData(perSceneData))
            {
                perSceneData.enabled = false;
                perSceneData.enabled = true;
                ProbeReferenceVolume.instance.PerformPendingOperations();
            }
        }
        catch (Exception e)
        {
            BasisDebug.LogError("Adaptive probe volume load failed for scene: " + scene.name + " (" + e.Message + ")", BasisDebug.LogTag.Scene);
            return;
        }
        BasisDebug.Log("Forced adaptive probe volume baking set load for scene: " + scene.name, BasisDebug.LogTag.Scene);
#if BASIS_HAS_VOLUMETRIC_FOG && Basis_VOLUMETRIC_SUPPORTED
        // The world's APV is now registered, so ask the volumetric fog's baked APV mode to (re)bake its
        // static world-space in-scatter volume from it. No-op unless a fog volume is set to baked APV mode.
        VolumetricFogAPVBaker.RequestRebake();
#endif
    }
    private static bool HasOtherRegisteredPerSceneData(ProbeVolumePerSceneData perSceneData)
    {
        ProbeVolumePerSceneData[] registered = Object.FindObjectsByType<ProbeVolumePerSceneData>(FindObjectsInactive.Exclude);
        for (int i = 0; i < registered.Length; i++)
        {
            if (registered[i] != perSceneData && registered[i].isActiveAndEnabled)
            {
                return true;
            }
        }
        return false;
    }
    private struct SceneCameraSettings
    {
        public bool occlusion, physical, hasData, dithering;
        public Color background;
        public CameraClearFlags clearFlags;
        public float barrel, far, near;
        public Transform volumeTrigger;
    }
    private static readonly Dictionary<BasisScene, SceneCameraSettings> sceneCameras = new Dictionary<BasisScene, SceneCameraSettings>();
    private static SceneCameraSettings CaptureCamera(Camera Camera)
    {
        SceneCameraSettings settings = new SceneCameraSettings();
#pragma warning disable 618
        settings.occlusion = Camera.useOcclusionCulling;
#pragma warning restore 618
        settings.background = Camera.backgroundColor;
        settings.clearFlags = Camera.clearFlags;
        settings.barrel = Camera.barrelClipping;
        settings.physical = Camera.usePhysicalProperties;
        settings.far = Camera.farClipPlane;
        settings.near = Camera.nearClipPlane;
        if (Camera.TryGetComponent(out UniversalAdditionalCameraData AdditionalCameraData))
        {
            settings.hasData = true;
            settings.dithering = AdditionalCameraData.dithering;
            settings.volumeTrigger = AdditionalCameraData.volumeTrigger;
        }
        return settings;
    }
    public static void LoadCameraProperties(Camera Camera)
    {
        BNL.Log("Loading Camera Properties From Camera "+ Camera.gameObject.name);
        ApplyCameraSettings(CaptureCamera(Camera));
    }
    private static void ApplyCameraSettings(SceneCameraSettings settings)
    {
        // Configure the local player's camera mostly based on the scene's placeholder camera.
        Camera RealCamera = BasisLocalCameraDriver.Instance.Camera;
#pragma warning disable 618
        RealCamera.useOcclusionCulling = settings.occlusion;
#pragma warning restore 618
        RealCamera.backgroundColor = settings.background;
        RealCamera.clearFlags = settings.clearFlags;
        RealCamera.barrelClipping = settings.barrel;
        RealCamera.usePhysicalProperties = settings.physical;
        // Note that these are limited by the player's size in BasisLocalCameraDriver.UpdateCameraScale().
        BasisLocalCameraDriver.Instance.SetDesiredClipPlanes(settings.far, settings.near);
        // Set more camera data from the UniversalAdditionalCameraData component if it exists.
        if (settings.hasData)
        {
            UniversalAdditionalCameraData Data = BasisLocalCameraDriver.Instance.CameraData;

            Data.dithering = settings.dithering;

            Data.volumeTrigger = settings.volumeTrigger;
        }

        BasisLocalCameraDriver.RaiseRenderSettingsApplied();
    }
    public static void AttachMixerToAllSceneAudioSources()
    {
        // Check if mixerGroup is assigned
        BasisScene.Group = SMModuleAudio.Instance.WorldDefaultMixer;

        // Get all active and inactive AudioSources in the scene
        AudioSource[] sources = GameObject.FindObjectsByType<AudioSource>(FindObjectsInactive.Include);
        int AudioSourceCount = sources.Length;
        // Loop through each AudioSource and assign the mixer group if not already assigned
        for (int Index = 0; Index < AudioSourceCount; Index++)
        {
            AudioSource source = sources[Index];
            if (source != null && source.outputAudioMixerGroup == null)
            {
                source.outputAudioMixerGroup = BasisScene.Group;
            }
        }

        BasisDebug.Log("Mixer group assigned to all scene AudioSources.");
    }
    /// <summary>
    /// Fired after the player has been spawned into the scene.
    /// </summary>
    public static Action OnSpawnedEvent;
    /// <summary>
    /// Fired when the player asks to respawn from the menu, before the respawn runs.
    /// </summary>
    public static Action OnUserRespawn;
    public delegate bool SpawnResolver(BasisScene scene, bool respawn, out Vector3 position, out Quaternion rotation);
    [NoAutoStaticsCleanup] public static SpawnResolver ScriptedSpawn;
    public static void SpawnPlayer(BasisLocalPlayer localPlayer) => SpawnPlayer(localPlayer, false);
    public static void RespawnPlayer(BasisLocalPlayer localPlayer) => SpawnPlayer(localPlayer, true);
    public static void SpawnPlayer(BasisLocalPlayer localPlayer, bool respawn)
    {
        BasisDebug.Log(respawn ? "Respawning Player" : "Spawning Player");
        if (RequestSpawnPoint(respawn, out Vector3 position, out Quaternion rotation))
        {
            if (localPlayer != null)
            {
                localPlayer.Teleport(position, rotation, mode: BasisTeleportMode.WorldFeet);
            }
            else
            {
                BasisDebug.LogError("Missing Local Player!");
            }
            OnSpawnedEvent?.Invoke();
        }
        else
        {
            OnSpawnedEvent?.Invoke();
        }
    }
    public static void Simulate(float FixedDeltaTime)
    {
        timeSinceLastCheck += FixedDeltaTime;
        // Check only if enough time has passed
        if (timeSinceLastCheck > RespawnCheckTimer)
        {
            timeSinceLastCheck = 0f; // Reset timer
            if (BasisLocalPlayer == null)
            {
                BasisLocalPlayer = BasisLocalPlayer.Instance;
            }
            if (BasisLocalPlayer.PlayerSelf.position.y < RespawnHeight)
            {
                RespawnPlayer(BasisLocalPlayer);
            }
        }
    }
    public static bool RequestSpawnPoint(out Vector3 Position, out Quaternion Rotation) => RequestSpawnPoint(false, out Position, out Rotation);
    public static bool RequestSpawnPoint(bool respawn, out Vector3 Position, out Quaternion Rotation)
    {
        if (BasisScene != null)
        {
            if (BasisScene.SpawnMode == BasisSceneSpawnMode.CilboxCallback && ScriptedSpawn != null)
            {
                try
                {
                    if (ScriptedSpawn(BasisScene, respawn, out Position, out Rotation))
                    {
                        return true;
                    }
                }
                catch (Exception e)
                {
                    BasisDebug.LogError($"Scripted spawn failed, using the spawn point: {e}", BasisDebug.LogTag.Scene);
                }
            }
            if (BasisScene.SpawnPoint == null)
            {
                Position = Vector3.zero;
                Rotation = Quaternion.identity;
            }
            else
            {
                BasisScene.SpawnPoint.GetPositionAndRotation(out Position, out Rotation);
            }
            return true;
        }
        else
        {
            BasisDebug.LogError("Missing BasisScene!");
            Position = Vector3.zero;
            Rotation = Quaternion.identity;
            return false;
        }
    }
}
