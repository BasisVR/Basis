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

    public static BasisScene BasisScene;
    private static float timeSinceLastCheck = 0f;
    public static float RespawnCheckTimer = 5f;
    public static float RespawnHeight = -100f;
    public static BasisLocalPlayer BasisLocalPlayer;
    private static bool _isLoadingLoadingScene = false;
    [NoAutoStaticsCleanup] private static AsyncOperationHandle<SceneInstance>? _loadingSceneHandle = null;

    public static void Initialize()
    {
        BasisScene.Ready += Initialize;
        BasisScene.Destroyed += BasisSceneDestroyed;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;

    }
    public static void DeInitialize()
    {
        BasisScene.Ready -= Initialize;
        BasisScene.Destroyed -= BasisSceneDestroyed;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        ReleasePhysicsCatchUp();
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
            LoadLoadingScene();
        }
    }
    public static void BasisSceneDestroyed(BasisScene UnloadingScene)
    {
        if(UnloadingScene != BasisScene)
        {
            return;
        }

        BasisScene[] scenes = Object.FindObjectsByType<BasisScene>(FindObjectsInactive.Exclude);
        foreach(BasisScene potentialMainScene in scenes)
        {
            if (potentialMainScene == UnloadingScene)
            {
                continue;
            }

            Initialize(potentialMainScene);
            return;
        }
    }
    private static async void LoadLoadingScene()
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
        if (scene.MainCamera != null)
        {
            LoadCameraProperties(scene.MainCamera);
            GameObject.DestroyImmediate(scene.MainCamera.gameObject);
            BasisDebug.Log("Destroying Main Camera Attached To Scene");
        }
        else
        {
            BasisDebug.Log("No attached camera to scene script Found");
        }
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
            perSceneData.enabled = false;
            perSceneData.enabled = true;
            ProbeReferenceVolume.instance.PerformPendingOperations();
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
    public static void LoadCameraProperties(Camera Camera)
    {
        BNL.Log("Loading Camera Properties From Camera "+ Camera.gameObject.name);
        // Configure the local player's camera mostly based on the scene's placeholder camera.
        Camera RealCamera = BasisLocalCameraDriver.Instance.Camera;
#pragma warning disable 618
        RealCamera.useOcclusionCulling = Camera.useOcclusionCulling;
#pragma warning restore 618
        RealCamera.backgroundColor = Camera.backgroundColor;
        RealCamera.clearFlags = Camera.clearFlags;
        RealCamera.barrelClipping = Camera.barrelClipping;
        RealCamera.usePhysicalProperties = Camera.usePhysicalProperties;
        // Note that these are limited by the player's size in BasisLocalCameraDriver.UpdateCameraScale().
        BasisLocalCameraDriver.Instance.SetDesiredClipPlanes(Camera.farClipPlane, Camera.nearClipPlane);
        // Set more camera data from the UniversalAdditionalCameraData component if it exists.
        if (Camera.TryGetComponent(out UniversalAdditionalCameraData AdditionalCameraData))
        {
            UniversalAdditionalCameraData Data = BasisLocalCameraDriver.Instance.CameraData;

            Data.dithering = AdditionalCameraData.dithering;

            Data.volumeTrigger = AdditionalCameraData.volumeTrigger;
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
