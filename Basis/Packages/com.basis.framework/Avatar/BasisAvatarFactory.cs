using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.Addressable_Driver.Resource;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using GatorDragonGames.JigglePhysics;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace Basis.Scripts.Avatar
{
    /// <summary>
    /// Factory class for creating, loading, and managing player avatars.
    /// Provides methods for local and remote avatar loading, fallback handling,
    /// initialization, and cleanup.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisAvatarFactory
    {
        // The main-thread half of every avatar swap — load, reload, far LOD, range re-entry. It
        // reported nothing at all before, so a load-in spike could only be attributed to whatever
        // outer marker happened to contain it (transmit tick, bundle continuation, join).

        /// <summary>
        /// Cached prefab for the loading/fallback avatar. Loaded once, instantiated many times.
        /// </summary>
        private static GameObject CachedLoadingAvatarPrefab;
        private static AsyncOperationHandle<GameObject> _loadingAvatarHandle;

        public static void Initialize()
        {
            if (_loadingAvatarHandle.IsValid())
            {
                return;
            }
            _loadingAvatarHandle = Addressables.LoadAssetAsync<GameObject>(LoadingAvatar.BasisLocalEncryptedBundle.DownloadedBeeFileLocation);
            CachedLoadingAvatarPrefab = _loadingAvatarHandle.WaitForCompletion();
        }

        public static void DeInitialize()
        {
            if (_loadingAvatarHandle.IsValid())
            {
                Addressables.Release(_loadingAvatarHandle);
                _loadingAvatarHandle = default;
            }
            CachedLoadingAvatarPrefab = null;
        }
        /// <summary>
        /// Default loading avatar used as a fallback when no valid avatar is available.
        /// </summary>
        public static BasisLoadableBundle LoadingAvatar = new BasisLoadableBundle()
        {
            BasisBundleConnector = new BasisBundleConnector()
            {
                BasisBundleDescription = new BasisBundleDescription()
                {
                    AssetBundleDescription = BasisBeeConstants.DefaultAvatar,
                    AssetBundleName = BasisBeeConstants.DefaultAvatar
                },
                BasisBundleGenerated = new BasisBundleGenerated[]
                 {
                    new BasisBundleGenerated("N/A","Gameobject",string.Empty,0,true,string.Empty,string.Empty,0)
                 },
            },
            UnlockPassword = "N/A",
            BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle()
            {
                RemoteBeeFileLocation = BasisBeeConstants.DefaultAvatar,
            },
            BasisLocalEncryptedBundle = new BasisStoredEncryptedBundle()
            {
                DownloadedBeeFileLocation = BasisBeeConstants.DefaultAvatar,
            },
        };

        /// <summary>
        /// Checks if a given bundle matches the default "loading avatar."
        /// </summary>
        public static bool IsLoadingAvatar(BasisLoadableBundle BasisLoadableBundle)
        {
            return BasisLoadableBundle.BasisLocalEncryptedBundle.DownloadedBeeFileLocation ==
                   BasisAvatarFactory.LoadingAvatar.BasisLocalEncryptedBundle.DownloadedBeeFileLocation;
        }

        /// <summary>
        /// Checks if a given bundle is faulty (missing or empty address).
        /// </summary>
        public static bool IsFaultyAvatar(BasisLoadableBundle BasisLoadableBundle)
        {
            return string.IsNullOrEmpty(BasisLoadableBundle.BasisLocalEncryptedBundle.DownloadedBeeFileLocation);
        }
        public static long MaxDownloadSizeInMBRemote = 4L * 1024 * 1024 * 1024;
        public static long RemoteDownloadLimit(BasisRemotePlayer Player)
        {
            return Player.AvatarAlwaysLoaded || BasisAvatarPerformanceLimits.BypassAllLimits ? 4L * 1024 * 1024 * 1024 : MaxDownloadSizeInMBRemote;
        }
        public static bool ClearDownloadLimitFailure(BasisRemotePlayer Player)
        {
            if (Player == null || !Player.HasFailedAvatarLoadGlobally)
            {
                return false;
            }
            long sectionBytes = DownloadSectionBytes(Player.AlwaysRequestedAvatar?.BasisBundleConnector);
            if (sectionBytes <= MaxDownloadSizeInMBRemote || sectionBytes > RemoteDownloadLimit(Player))
            {
                return false;
            }
            Player.HasFailedAvatarLoadGlobally = false;
            Player.AvatarLoadErrorMessage = null;
            Player.OnAvatarFailedStateChanged?.Invoke();
            return true;
        }
        public static bool RefusedByDownloadLimit(BasisRemotePlayer Player, BasisLoadableBundle Bundle)
        {
            return DownloadSectionBytes(Bundle?.BasisBundleConnector) > RemoteDownloadLimit(Player);
        }
        private static long DownloadSectionBytes(BasisBundleConnector Connector)
        {
            BasisBundleGenerated[] sections = Connector?.BasisBundleGenerated;
            if (sections == null)
            {
                return 0;
            }
            long platformBytes = -1, genericBytes = 0;
            for (int Index = 0; Index < sections.Length; Index++)
            {
                BasisBundleGenerated section = sections[Index];
                if (section == null || section.Platform == null)
                {
                    continue;
                }
                if (BasisBundleConnector.PlatformMatch(section.Platform))
                {
                    platformBytes = Math.Max(platformBytes, section.EndByte);
                }
                else if (genericBytes == 0 && BasisBundleConnector.IsGenericBundle(section))
                {
                    genericBytes = section.EndByte;
                }
            }
            return platformBytes >= 0 ? platformBytes : genericBytes;
        }
        /// <summary>
        /// Loads an avatar locally for a <see cref="BasisLocalPlayer"/>.
        /// Can handle download, addressable load, in-scene instantiation, or fallback.
        /// </summary>
        /// <param name="Player">The local player to assign the avatar to.</param>
        /// <param name="Mode">Load mode: 0=download, 1=addressable, 2=in-scene object.</param>
        /// <param name="BasisLoadableBundle">The bundle containing avatar metadata.</param>
        /// <param name="Position">Spawn position for the avatar.</param>
        /// <param name="Rotation">Spawn rotation for the avatar.</param>
        public static async Task<bool> LoadAvatarLocal(BasisLocalPlayer Player, byte Mode, BasisLoadableBundle BasisLoadableBundle, Vector3 Position, Quaternion Rotation)
        {
            if (Player == null)
            {
                return true;
            }

            var playerToken = ReplacePlayerLoadToken(Player);
            CancellationToken token = playerToken;

            if (string.IsNullOrEmpty(BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation))
            {
                BasisDebug.LogError("Avatar Address was empty or null! Falling back to loading avatar.");
                LoadAvatarAfterError(Player, Position, Rotation); // UNGATED
                ClearPlayerLoadToken(Player, playerToken);
                return true;
            }

            // The loading dummy only fronts a player wearing nothing at all — an avatar
            // switch keeps the current avatar up while the new one loads, one swap not two.
            if (Player.BasisAvatar == null)
            {
                RemoveOldAvatarAndLoadFallback(Player, Position, Rotation);
            }
            using CancellationTokenSource downloadCancel = Mode == 0 && !IsLoadingAvatar(BasisLoadableBundle) ? CancellationTokenSource.CreateLinkedTokenSource(playerToken) : null;
            BasisDownload download = null;
            if (downloadCancel != null)
            {
                download = BasisDownloadCenter.Begin(BasisDownloadKind.Avatar, BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation, BasisLoadableBundle, downloadCancel, Player.ProgressReportAvatarLoad, Player.DisplayName);
                token = downloadCancel.Token;
            }
            GameObject Output = null;
            try
            {
                // Local-only: harvested by ContentPolice during the load walk and consumed by
                // the local avatar driver during calibration. Keeping it on the stack means
                // it's GC'd as soon as the load returns; nothing persists on BasisAvatar.
                List<BasisHeadChop.HeadChopTarget> harvestedHeadChop = new List<BasisHeadChop.HeadChopTarget>();

                switch (Mode)
                {
                    case 2: // in-scene is instant, no gate needed
                        Output = BasisLoadableBundle.LoadableGameobject.InSceneItem;
                        Output.transform.SetPositionAndRotation(Position, Rotation);
                        // In-scene avatars never run through ContentPolice, so do a one-shot
                        // harvest+strip here — this is the only path where a dedicated walk
                        // is needed. The strip keeps BasisHeadChop from persisting at runtime.
                        HarvestAndStripHeadChop(Output, harvestedHeadChop);
                        ContentPoliceControl.SetRendererLayer(Output.GetComponentsInChildren<Renderer>(true), BasisLayerMapper.LocalAvatarLayer);
                        break;

                    case 0:
                    case 1:
                    default:
                        // Gate ONLY the actual load (download/addressables), NOT fallback.
                        // ResolveGate picks between download / disc-load / addressable so
                        // slow network downloads can't starve fast cached or in-memory loads.
                        SemaphoreSlim gate = await ResolveGate(Mode, BasisLoadableBundle);
                        await (BasisTasks.ThreadsAvailable ? gate.WaitAsync(token) : gate.WaitAsync());
                        try
                        {
                            token.ThrowIfCancellationRequested();

                            if (Mode == 0)
                            {
                                BasisDebug.Log($"Requested Avatar was a AssetBundle Avatar {BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation}", BasisDebug.LogTag.Avatar);
                                Output = await DownloadAndLoadAvatar(BasisLoadableBundle, Player, Position, Rotation, token, MaxDownloadSizeInMB: 4L * 1024 * 1024 * 1024, HarvestedHeadChop: harvestedHeadChop);
                            }
                            else
                            {
                                BasisDebug.Log($"Requested Avatar was an Addressable Avatar {BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation}", BasisDebug.LogTag.Avatar);
                                InstantiationParameters Para = InstantiationParameters(Player, Position, Rotation);
                                ChecksRequired Required = new ChecksRequired(true, false, false,true);

                                // If LoadAsGameObjectsAsync doesn't accept a token, we still check before/after.
                                Output = await AddressableResourceProcess.LoadAsGameObjectsAsync(BasisDeviceManagement.Instance.CreationGameobject,
                                    BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation, Para, Required, BundledContentHolder.Selector.Avatar, harvestedHeadChop, BasisLayerMapper.LocalAvatarLayer);

                                token.ThrowIfCancellationRequested();
                            }
                        }
                        finally
                        {
                            gate.Release();
                        }
                        break;
                }

                token.ThrowIfCancellationRequested();

                if (Mode == 0 && Output != null && !await BasisVrmLicenseNotice.ConfirmIfRestricted(BasisLoadableBundle, Output, token))
                {
                    GameObject.Destroy(Output);
                    _ = BasisLoadHandler.RequestDeIncrementOfBundle(BasisLoadableBundle);
                    if (Player.BasisAvatar == null) LoadAvatarAfterError(Player, Position, Rotation);
                    return false;
                }
                token.ThrowIfCancellationRequested();

                InitializePlayerAvatar(Player, Output, harvestedHeadChop);
                // DeleteLastAvatar (inside the swap above) reads AvatarMetaData/AvatarLoadMode
                // to de-increment the OUTGOING avatar's bundle — the incoming bundle must be
                // assigned only after the swap.
                Player.AvatarMetaData = BasisLoadableBundle;
                Player.AvatarLoadMode = Mode;
                Player.AvatarSwitched();
            }
            catch (OperationCanceledException)
            {
                // Replaced by a newer request: do NOT load fallback; the newer request will handle visuals.
                if (Output != null && Mode == 0)
                {
                    GameObject.Destroy(Output);
                    _ = BasisLoadHandler.RequestDeIncrementOfBundle(BasisLoadableBundle);
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"Loading avatar failed: {e}");
                DestroyFailedOutput(Output, Mode, BasisLoadableBundle);
                // Only fallback if this request is still the current one.
                if (!playerToken.IsCancellationRequested)
                    LoadAvatarAfterError(Player, Position, Rotation); // UNGATED
            }
            finally
            {
                BasisDownloadCenter.End(download);
                ClearPlayerLoadToken(Player, playerToken);
            }
            return download == null || !download.CancelRequested || playerToken.IsCancellationRequested;
        }


        /// <summary>
        /// Loads an avatar for a <see cref="BasisRemotePlayer"/> with similar logic to <see cref="LoadAvatarLocal"/>.
        /// </summary>
        public static async Task LoadAvatarRemote(BasisRemotePlayer Player, byte Mode, BasisLoadableBundle BasisLoadableBundle, Vector3 Position, Quaternion Rotation)
        {
            // Caller may have been destroyed between scheduling this load and us running
            // (e.g. disconnect during an earlier async step). The remote player is a plain
            // object now, so check the explicit IsDestroyed flag set by its teardown.
            if (Player == null || Player.IsDestroyed)
            {
                return;
            }

            var playerToken = ReplacePlayerLoadToken(Player);
            CancellationToken token = playerToken;

            if (string.IsNullOrEmpty(BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation))
            {
                Player.AvatarLoadErrorMessage = "Avatar address was empty or null";
                BasisDebug.LogError("Avatar Address was empty or null! Falling back to loading avatar.");
                MarkRemoteLoadFailed(Player);
                LoadAvatarAfterError(Player, Position, Rotation); // UNGATED
                ClearPlayerLoadToken(Player, playerToken);
                return;
            }

            // The loading dummy only fronts a player wearing nothing at all — an old avatar,
            // a far avatar, or the dummy itself stays up while the real avatar loads.
            if (Player.BasisAvatar == null)
            {
                RemoveOldAvatarAndLoadFallback(Player, Position, Rotation);
            }
            using CancellationTokenSource downloadCancel = Mode == 0 && !IsLoadingAvatar(BasisLoadableBundle) ? CancellationTokenSource.CreateLinkedTokenSource(playerToken) : null;
            BasisDownload download = null;
            if (downloadCancel != null)
            {
                download = BasisDownloadCenter.Begin(BasisDownloadKind.Avatar, BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation, BasisLoadableBundle, downloadCancel, Player.ProgressReportAvatarLoad, Player.DisplayName);
                token = downloadCancel.Token;
            }
            GameObject Output = null;
            try
            {
                switch (Mode)
                {
                    case 2:
                        Output = BasisLoadableBundle?.LoadableGameobject?.InSceneItem;
                        if (Output == null) throw new InvalidOperationException("In-scene avatar load carries no InSceneItem.");
                        ResolveRemoteSpawnPose(Player, ref Position, ref Rotation);
                        Output.transform.SetPositionAndRotation(Position, Rotation);
                        // In-scene path skips ContentPolice; strip BasisHeadChop so the
                        // authoring component never persists on a remote avatar. Pass null
                        // for the destination — remotes never harvest first-person targets.
                        HarvestAndStripHeadChop(Output, null);
                        ContentPoliceControl.SetRendererLayer(Output.GetComponentsInChildren<Renderer>(true), BasisLayerMapper.RemoteAvatarLayer);
                        break;

                    case 0:
                    case 1:
                    default:
                        SemaphoreSlim gate = await ResolveGate(Mode, BasisLoadableBundle);
                        await (BasisTasks.ThreadsAvailable ? gate.WaitAsync(token) : gate.WaitAsync());
                        try
                        {
                            token.ThrowIfCancellationRequested();

                            // Player may have been destroyed while we were queued on the gate.
                            // Treat that as a cancellation so the existing OCE branch handles
                            // cleanup instead of letting Player.Transform throw downstream.
                            if (Player == null || Player.IsDestroyed)
                            {
                                throw new OperationCanceledException(token);
                            }

                            // Re-read here rather than at the call site: the gate wait above can
                            // be seconds long on a busy instance, and the player kept walking.
                            ResolveRemoteSpawnPose(Player, ref Position, ref Rotation);

                            if (Mode == 0)
                            {
                                Output = await DownloadAndLoadAvatar(BasisLoadableBundle, Player, Position, Rotation, token, RemoteDownloadLimit(Player));
                            }
                            else
                            {
                                ChecksRequired Required = new ChecksRequired(false, false, false,true);
                                InstantiationParameters Para = InstantiationParameters(Player, Position, Rotation);

                                Output = await AddressableResourceProcess.LoadAsGameObjectsAsync(BasisDeviceManagement.Instance.CreationGameobject,
                                    BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation, Para, Required, BundledContentHolder.Selector.Avatar, null, BasisLayerMapper.RemoteAvatarLayer);

                                token.ThrowIfCancellationRequested();
                            }
                        }
                        finally
                        {
                            gate.Release();
                        }
                        break;
                }

                token.ThrowIfCancellationRequested();

                // Throttle the ungated main-thread setup tail (trim + calibration + bone registration).
                // The gate above only paced the bundle I/O and was released before this point; without
                // this a bulk in-range transition lands every completed load's calibration on one frame.
                await BasisAvatarSetupBudget.WaitForSetupSlot(token);

                // The slot wait can span several frames; the player may have disconnected meanwhile.
                if (Player == null || Player.IsDestroyed)
                {
                    throw new OperationCanceledException(token);
                }

                InitializePlayerAvatar(Player, Output, null);
                // DeleteLastAvatar (inside the swap above) reads AvatarMetaData/AvatarLoadMode
                // to de-increment the OUTGOING avatar's bundle — the incoming bundle must be
                // assigned only after the swap.
                Player.AvatarMetaData = BasisLoadableBundle;
                Player.AvatarLoadMode = Mode;
                Player.AvatarLoadErrorMessage = null;
                Player.AvatarSwitched();
            }
            catch (OperationCanceledException)
            {
                // Load was cancelled (e.g. player disconnected). Destroy any already-instantiated
                // avatar GameObject to prevent it from being orphaned at spawn.
                if (Output != null)
                {
                    GameObject.Destroy(Output);
                    if (Mode == 0)
                    {
                        _ = BasisLoadHandler.RequestDeIncrementOfBundle(BasisLoadableBundle);
                    }
                }
                if (download != null && download.CancelRequested && !playerToken.IsCancellationRequested && !Player.IsDestroyed)
                {
                    Player.AvatarLoadErrorMessage = "Download cancelled from Notifications";
                    FallBackAfterFailedRemoteLoad(Player, BasisLoadableBundle, Position, Rotation);
                }
            }
            catch (Exception e)
            {
                Player.AvatarLoadErrorMessage = $"Loading avatar failed: {e.Message}";
                BasisDebug.LogError($"Loading avatar failed: {e}");
                DestroyFailedOutput(Output, Mode, BasisLoadableBundle);
                if (!playerToken.IsCancellationRequested)
                {
                    FallBackAfterFailedRemoteLoad(Player, BasisLoadableBundle, Position, Rotation);
                    if (Mode == 0) BasisAvatarShareRequests.OnRemoteLoadFailed(Player, BasisLoadableBundle);
                }
            }
            finally
            {
                BasisDownloadCenter.End(download);
                ClearPlayerLoadToken(Player, playerToken);
            }
        }

        private static void DestroyFailedOutput(GameObject Output, byte Mode, BasisLoadableBundle BasisLoadableBundle)
        {
            if (Output == null || Mode == 2)
            {
                return;
            }
            GameObject.Destroy(Output);
            if (Mode == 0)
            {
                _ = BasisLoadHandler.RequestDeIncrementOfBundle(BasisLoadableBundle);
            }
        }

        private static void FallBackAfterFailedRemoteLoad(BasisRemotePlayer Player, BasisLoadableBundle BasisLoadableBundle, Vector3 Position, Quaternion Rotation)
        {
            MarkRemoteLoadFailed(Player);
            // The connector is platform-independent and usually already parsed even when
            // the load failed (e.g. the bee has no section for this platform). If it
            // carries a far LOD, the player renders as their real silhouette instead of
            // as the loading avatar. No install happens HERE — this catch runs on an
            // IO/task continuation; the transmit tick swaps at its safe point, so keep
            // whatever is worn as the host and only fall to the dummy when the player
            // wears nothing or has no far payload.
            BasisAvatarFarLOD.CaptureFarLodFallback(Player, BasisLoadableBundle);
            bool farPending = BasisAvatarFarLOD.Enabled && Player.HasFarLodPayload && Player.BasisAvatar != null;
            if (farPending)
            {
                BasisFarAvatarBuilder.PrewarmParse(Player);
            }
            else if (!Player.IsDestroyed)
            {
                LoadAvatarAfterError(Player, Position, Rotation); // UNGATED
            }
        }


        /// <summary>
        /// Downloads and instantiates an avatar from a bundle.
        /// </summary>
        /// <param name="BasisLoadableBundle">The bundle containing the avatar data.</param>
        /// <param name="BasisPlayer">The player to assign the avatar to.</param>
        /// <param name="Position">Spawn position for the avatar.</param>
        /// <param name="Rotation">Spawn rotation for the avatar.</param>
        public static async Task<GameObject> DownloadAndLoadAvatar(BasisLoadableBundle BasisLoadableBundle, IBasisPlayer BasisPlayer, Vector3 Position, Quaternion Rotation, CancellationToken Token, long MaxDownloadSizeInMB = 4L * 1024 * 1024 * 1024, List<BasisHeadChop.HeadChopTarget> HarvestedHeadChop = null)
        {
            string UniqueID = BasisGenerateUniqueID.GenerateUniqueID();
            GameObject Output = await BasisLoadHandler.LoadGameObjectBundle(BasisDeviceManagement.Instance.CreationGameobject,
                BasisLoadableBundle, true, BasisPlayer.ProgressReportAvatarLoad, Token,
                Position, Rotation, Vector3.one, false, BundledContentHolder.Selector.Avatar, BasisPlayer.AvatarParent, false, true, MaxDownloadSizeInMB, HarvestedHeadChop, AvatarLayer(BasisPlayer));

            BasisPlayer.ProgressReportAvatarLoad.ReportProgress(UniqueID, 100, "Avatar ready");
            return Output;
        }

        /// <summary>
        /// Overrides a remote install's spawn pose with that player's latest network pose.
        ///
        /// Every remote call site passes <see cref="Vector3.zero"/> because
        /// <see cref="BasisRemoteAvatarDriver.RemoteCalibration"/> snaps root and hips onto the
        /// network pose right after the install. That snap is too late for anything that seeds
        /// itself from world position during Instantiate: Awake/OnEnable run INSIDE the
        /// Instantiate call, so jiggle trees, colliders and constraints all come up believing the
        /// avatar lives at the world origin, and only a teleport-by-delta afterwards rescues them.
        /// Spawning at the right place removes the need for the rescue.
        ///
        /// Hips world is the closest pose available here — the root derivation calibration uses
        /// needs References/TPose, which are not read until the avatar exists. The remaining
        /// hips-vs-root offset is under a metre and calibration corrects it in the same frame.
        /// No-ops for the local player (parented under the player root, already in place) and for
        /// a remote with no receiver yet.
        /// </summary>
        private static void ResolveRemoteSpawnPose(IBasisPlayer Player, ref Vector3 Position, ref Quaternion Rotation)
        {
            if (Player is BasisRemotePlayer remotePlayer && remotePlayer.NetworkReceiver != null)
            {
                remotePlayer.NetworkReceiver.GetLatestNetworkPose(out var networkPosition, out var networkRotation, out _);
                Position = networkPosition;
                Rotation = networkRotation;
            }
        }

        public static int AvatarLayer(IBasisPlayer Player)
        {
            return Player.IsLocal ? BasisLayerMapper.LocalAvatarLayer : BasisLayerMapper.RemoteAvatarLayer;
        }
        /// <summary>
        /// Loads a fallback avatar if the requested one fails or is invalid.
        /// </summary>
        /// <param name="Player">The player to assign the fallback avatar to.</param>
        /// <param name="LoadingAvatarToUse">The address of the fallback avatar.</param>
        public static void RemoveOldAvatarAndLoadFallback(IBasisPlayer Player, Vector3 Position, Quaternion Rotation)
        {
            if (CachedLoadingAvatarPrefab == null)
            {
                BasisDebug.LogError("Cannot spawn fallback avatar: loading avatar prefab is null (factory not initialized, or de-initialized during teardown).");
                return;
            }
            ResolveRemoteSpawnPose(Player, ref Position, ref Rotation);
            var inSceneLoadingAvatar = GameObject.Instantiate(CachedLoadingAvatarPrefab, Position, Rotation, Player.AvatarParent);

            if (inSceneLoadingAvatar.TryGetComponent(out BasisAvatar avatar))
            {
                SetupPlayerAvatar(Player, avatar, isFallback: true, headChop: null);
                ContentPoliceControl.SetRendererLayer(avatar.Renders, AvatarLayer(Player));
            }
            else
            {
                BasisDebug.LogError("Missing Basis Avatar Component on Fallback Avatar");
            }
        }

        /// <summary>
        /// Initializes a player's avatar with the given prefab instance. For non-local
        /// avatars, runs the performance-limit trim pass before setup so excess
        /// components are gone before the avatar driver caches renderer/component
        /// references. The resulting trim counts are stashed on the remote player so
        /// the individual-player menu can show exactly what got removed.
        /// </summary>
        private static void InitializePlayerAvatar(IBasisPlayer Player, GameObject Output, List<BasisHeadChop.HeadChopTarget> headChop)
        {
            if (Output == null)
            {
                throw new InvalidOperationException("Avatar content load returned no GameObject.");
            }
            if (!Output.TryGetComponent(out BasisAvatar avatar))
            {
                throw new InvalidOperationException("Avatar has no BasisAvatar component on its root; it was likely built with an SDK whose avatar script is missing from this client.");
            }
            if (!Player.IsLocal)
            {
                var remote = (BasisRemotePlayer)Player;
                // Per-player session bypass short-circuits the trim entirely,
                // mirroring the Evaluate skip in BasisRemotePlayer.CreateAvatar.
                // Leaving LastPerformanceInfo at its freshly-reset default lets
                // the UI show a clean "no filter applied" state for this player.
                BasisAvatarPerformanceLimits.PerformanceInfo trimInfo;
                using (BasisAvatarMarkers.InstallPerfTrim.Auto())
                {
                    trimInfo = remote.BypassPerformanceLimits
                        ? default
                        : BasisAvatarPerformanceLimits.TrimExcessComponents(Output, avatar.EnsureHarvest().Components);
                }

                // Only the success path (non-blocked, non-fallback) reaches here,
                // so CreateAvatar's freshly-reset LastPerformanceInfo has Blocked
                // = false and all counts = 0. Overwrite with the trim result; the
                // jiggle rig count is written later by RemoteCalibration.
                remote.LastPerformanceInfo = trimInfo;
            }
            SetupPlayerAvatar(Player, avatar, isFallback: false, headChop: headChop);
        }

        /// <summary>Scratch for the harvest → JiggleRig filter; an avatar swap allocates no scan array.</summary>
        private static readonly List<JiggleRig> sJiggleRigScratch = new List<JiggleRig>();

        private static JiggleRig[] StoredJiggleRigsFor(IBasisPlayer Player)
        {
            switch (Player)
            {
                case BasisLocalPlayer:
                    return BasisLocalAvatarDriver.JiggleRigs;
                case BasisRemotePlayer remotePlayer when remotePlayer.RemoteAvatarDriver != null:
                    return remotePlayer.RemoteAvatarDriver.JiggleRigs;
                default:
                    return Array.Empty<JiggleRig>();
            }
        }

        /// <summary>
        /// Filters the harvest snapshot for JiggleRigs instead of running another
        /// GetComponentsInChildren walk — the content walk already visited every component once.
        /// The stored set is include-inactive, so consumers gate on activity where the old
        /// active-only scans did. Perf-limit trim runs DestroyImmediate before this, so trimmed
        /// rigs are already gone here, exactly as a fresh walk would have seen.
        /// </summary>
        private static void StoreJiggleRigs(IBasisPlayer Player, BasisContentHarvest harvest, BasisAvatar avatar)
        {
            sJiggleRigScratch.Clear();
            List<Component> components = harvest.Components;
            if (components != null)
            {
                int count = components.Count;
                for (int Index = 0; Index < count; Index++)
                {
                    if (components[Index] is JiggleRig rig && rig != null)
                    {
                        sJiggleRigScratch.Add(rig);
                    }
                }
            }
            else
            {
                avatar.GetComponentsInChildren(true, sJiggleRigScratch);
            }

#if UNITY_SERVER
            // Headless runs many clients per box and never renders, so jiggle is pure cost:
            // every rig registers a tree segment that grows the shared JiggleMemoryBus transform
            // capacity (ten persistent NativeArrays wide) and simulates every fixed step.
            // DestroyImmediate fires OnDisable -> OnRemove, which un-registers the segment cleanly
            // — the same teardown BasisAvatarPerformanceLimits.TrimComponents relies on.
            for (int Index = 0; Index < sJiggleRigScratch.Count; Index++)
            {
                JiggleRig headlessRig = sJiggleRigScratch[Index];
                if (headlessRig != null)
                {
                    UnityEngine.Object.DestroyImmediate(headlessRig);
                }
            }
            sJiggleRigScratch.Clear();
#endif

            int rigCount = sJiggleRigScratch.Count;
            switch (Player)
            {
                case BasisLocalPlayer:
                    if (BasisLocalAvatarDriver.JiggleRigs.Length != rigCount)
                    {
                        BasisLocalAvatarDriver.JiggleRigs = new JiggleRig[rigCount];
                    }
                    sJiggleRigScratch.CopyTo(BasisLocalAvatarDriver.JiggleRigs);
                    break;
                case BasisRemotePlayer remotePlayer when remotePlayer.RemoteAvatarDriver != null:
                    BasisRemoteAvatarDriver remoteDriver = remotePlayer.RemoteAvatarDriver;
                    if (remoteDriver.JiggleRigs.Length != rigCount)
                    {
                        remoteDriver.JiggleRigs = new JiggleRig[rigCount];
                    }
                    sJiggleRigScratch.CopyTo(remoteDriver.JiggleRigs);
                    break;
            }
            sJiggleRigScratch.Clear();
        }

        /// <summary>
        /// Configures a player with a specific avatar.
        /// Handles both local and remote player cases.
        /// </summary>
        public static Action<BasisAvatar, bool> OnAvatarPreCalibration;
        private static void SetupPlayerAvatar(IBasisPlayer Player, BasisAvatar avatar, bool isFallback, List<BasisHeadChop.HeadChopTarget> headChop)
        {
            // Explicitly unregister old JiggleRigs synchronously. DeleteLastAvatar is async void
            // and GameObject.Destroy only fires OnDisable at end-of-frame, which races with the
            // new avatar's JiggleRig registration below. Doing it here keeps tree state consistent.
            // The set was captured off the old avatar's harvest at its own load — no walk needed.
            using var _installScope = BasisAvatarMarkers.Install.Auto();
            if (Player.BasisAvatar != null)
            {
                using var _unregisterScope = BasisAvatarMarkers.InstallUnregisterOld.Auto();
                Basis.Scripts.BasisSdk.Interactions.BasisJiggleGrabDriver.DropGrabsForPlayer(Player);
                JiggleRig[] oldRigs = StoredJiggleRigsFor(Player);
                for (int i = 0; i < oldRigs.Length; i++)
                {
                    JiggleRig oldRig = oldRigs[i];
                    if (oldRig != null)
                    {
                        oldRig.OnRemove();
                    }
                }

                // Same constraint as the disconnect path (BasisRemotePlayer.OnDestroy): jiggle
                // colliders are keyed off their Transform, so they must be unregistered while
                // the old avatar's transforms are still alive. DeleteLastAvatar's Destroy lands
                // at end-of-frame — a still-registered collider transform dying there
                // auto-compacts the collider TransformAccessArray against a data array that
                // kept its rows, and every tree in range then reads shifted collider spheres.
                switch (Player)
                {
                    case BasisLocalPlayer localPlayer when localPlayer.LocalAvatarDriver != null:
                        localPlayer.LocalAvatarDriver.RemoveJiggleRigColliders();
                        break;
                    case BasisRemotePlayer remotePlayer when remotePlayer.RemoteAvatarDriver != null:
                        remotePlayer.RemoteAvatarDriver.RemoveJiggleRigColliders();
                        break;
                }
            }
            using (BasisAvatarMarkers.InstallDeleteLast.Auto())
            {
                DeleteLastAvatar(Player);
            }
            Player.IsConsideredFallBackAvatar = isFallback;
            Player.BasisAvatar = avatar;
            Player.AvatarTransform = avatar.transform;
            Player.AvatarAnimatorTransform = avatar.Animator.transform;
            using (BasisAvatarMarkers.InstallHarvest.Auto())
            {
                var loadHarvest = avatar.EnsureHarvest();
                Player.BasisAvatar.Renders = loadHarvest.Renderers != null
                    ? loadHarvest.Renderers.ToArray()
                    : avatar.GetComponentsInChildren<Renderer>(true);
                Player.BasisAvatar.SkinnedMeshRenderers = loadHarvest.SkinnedMeshRenderers?.ToArray();
                Player.BasisAvatar.AuthoredMotions = loadHarvest.AuthoredMotions != null
                    ? loadHarvest.AuthoredMotions.ToArray()
                    : avatar.GetComponentsInChildren<BasisAuthoredMotion>(true);
                StoreJiggleRigs(Player, loadHarvest, avatar);
#if UNITY_SERVER
                // Every avatar in the room, not just the local one — a load test's resident set is
                // dominated by remote avatar textures, and nothing rasterizes them here. Dropping
                // the material references makes them collectable by the strict cleanup pass below.
                BasisHeadlessManagement.StripTextureReferencesFromRenderers(Player.BasisAvatar.Renders);
                BasisHeadlessManagement.RequestStrictMemoryCleanup("avatar install");
#endif
                avatar.Harvest = null;
                loadHarvest.ReturnToPool();
            }
            Player.BasisAvatar.IsOwnedLocally = Player.IsLocal;
            if (Player.IsLocal && !avatar.IsFarLodAvatar)
            {
                BasisPerAvatarEyeOffset.ApplyOnLoad(avatar, isFallback);
                BasisPerAvatarCustomScale.ApplyOnLoad(avatar, isFallback);
            }
            if (OnAvatarPreCalibration != null && !avatar.IsFarLodAvatar)
            {
                try
                {
                    OnAvatarPreCalibration(avatar, Player.IsLocal);
                }
                catch (Exception e)
                {
                    BasisDebug.LogError($"Avatar pre-calibration hook failed: {e}", BasisDebug.LogTag.Avatar);
                }
            }

            switch (Player)
            {
                case BasisLocalPlayer localPlayer:
                    SetupLocalAvatar(localPlayer, headChop);
                    break;

                case BasisRemotePlayer remotePlayer:
                    SetupRemoteAvatar(remotePlayer);
                    break;
            }

            // The content loader atomically suppressed rendering while this avatar waited for its
            // setup slot. Release only after calibration, at the tail of LateUpdate, so the first
            // visible frame contains a solved pose. All geometry is released together.
            Basis.Scripts.Rendering.BasisAvatarPsoReveal.BeginStagedReveal(Player.BasisAvatar);
        }

        /// <summary>
        /// Marks a remote player as permanently failed for this session's avatar load,
        /// preventing range-change retries, and pushes the red failure color onto the nameplate.
        /// Cleared only via the Hide/Show Avatar toggle in the individual player menu.
        /// </summary>
        public static void MarkRemoteLoadFailed(BasisRemotePlayer Player)
        {
            if (Player == null) return;
            Player.HasFailedAvatarLoadGlobally = true;
            Player.OnAvatarFailedStateChanged?.Invoke();
        }

        /// <summary>
        /// Attempts to load the fallback avatar after a loading error.
        /// </summary>
        public static void LoadAvatarAfterError(IBasisPlayer Player, Vector3 Position, Quaternion Rotation)
        {
            // Error paths reach here after an await — the player may already be destroyed.
            // Accessing Player.Transform on a destroyed object would throw a second
            // MissingReferenceException while we're already handling the first one.
            if (Player == null || Player.IsDestroyed)
            {
                return;
            }

            if (CachedLoadingAvatarPrefab == null)
            {
                BasisDebug.LogError("Cannot recover with fallback avatar: loading avatar prefab is null (factory not initialized, or de-initialized during teardown).");
                return;
            }

            try
            {
                ResolveRemoteSpawnPose(Player, ref Position, ref Rotation);
                GameObject data = GameObject.Instantiate(CachedLoadingAvatarPrefab, Position, Rotation, Player.AvatarParent);

                InitializePlayerAvatar(Player, data, null);
                Player.AvatarMetaData = BasisAvatarFactory.LoadingAvatar;
                Player.AvatarLoadMode = 1;
                Player.AvatarSwitched();
            }
            catch (Exception Exception)
            {
                BasisDebug.LogError($"Fallback avatar loading failed: {Exception}");
            }
        }

        /// <summary>
        /// Creates instantiation parameters for spawning an avatar.
        /// </summary>
        public static InstantiationParameters InstantiationParameters(IBasisPlayer Player, Vector3 Position, Quaternion Rotation)
        {
            return new InstantiationParameters(Position, Rotation, Player.AvatarParent);
        }

        /// <summary>
        /// Deletes the player's previous avatar, releasing bundles or destroying objects as needed.
        /// </summary>
        /// <remarks>
        /// This method is async void: cleanup is triggered instantly, but actual unloading may be delayed.
        /// </remarks>
        public static async void DeleteLastAvatar(IBasisPlayer Player)
        {
            if (Player.BasisAvatar != null)
            {
                // Same constraint as the jiggle-collider unregister above: the Destroy below
                // lands at end-of-frame, inside the remote-face Simulate→Apply window, so the
                // eye pair must be dropped while its transforms are still alive or Unity
                // auto-compacts eyeTransforms under the in-flight eye write job.
                if (Player is BasisRemotePlayer remoteFacePlayer)
                {
                    BasisRemoteFaceManagement.RemovePlayer(remoteFacePlayer.RemoteFaceDriver);
                }
                if (Player.IsConsideredFallBackAvatar)
                {
                    GameObject.Destroy(Player.BasisAvatar.gameObject);
                }
                else
                {
                    GameObject.Destroy(Player.BasisAvatar.gameObject);
                    if (Player.AvatarLoadMode == 1 || Player.AvatarLoadMode == 0)
                    {
                        await BasisLoadHandler.RequestDeIncrementOfBundle(Player.AvatarMetaData);
                        // The de-increment can drop the last holder and Unload(true) the bundle,
                        // which destroys the Avatar assets its model cache entries describe. This
                        // is the only place in the client that knows a bundle may have just gone,
                        // so it is where the dead entries — and the native memory the shared
                        // hand-pose grid hangs off them — get released.
                        BasisAvatarModelCache.SweepDestroyed();
                    }
                    else
                    {
                        BasisDebug.Log("Skipping remove; DeIncrement not required for load mode " + Player.AvatarLoadMode);
                    }
                }
            }
        }

        /// <summary>
        /// Installs a runtime-built far avatar as the player's current avatar through the
        /// exact pipeline every other avatar uses (old avatar deleted, harvest, remote
        /// calibration, bone-job registration). Fallback-classed: the range system treats the
        /// player as not wearing their real avatar and reloads it on range entry.
        /// </summary>
        public static void SetupFarAvatar(BasisRemotePlayer Player, BasisAvatar avatar)
        {
            if (Player == null || Player.IsDestroyed || avatar == null)
            {
                return;
            }
            SetupPlayerAvatar(Player, avatar, isFallback: true, headChop: null);
        }

        /// <summary>Reentrancy guard for the calibration-failure recovery below.</summary>
        private static bool sRecoveringRemoteSetup;

        /// <summary>
        /// Configures remote player avatars after instantiation.
        /// </summary>
        public static void SetupRemoteAvatar(BasisRemotePlayer Player)
        {
            // Remote avatars are scene roots (no parent), so they must survive additive
            // scene switches on their own — the per-player root that used to do this is gone.
            if (Player.BasisAvatar != null)
            {
                UnityEngine.Object.DontDestroyOnLoad(Player.BasisAvatar.gameObject);
                Renderer[] firstPersonOnly = Player.BasisAvatar.FirstPersonOnlyRenderers;
                for (int Index = 0; firstPersonOnly != null && Index < firstPersonOnly.Length; Index++)
                {
                    if (firstPersonOnly[Index] != null)
                    {
                        firstPersonOnly[Index].enabled = false;
                    }
                }
            }
            try
            {
                using (BasisAvatarMarkers.Calibrate.Auto())
                {
                    Player.RemoteAvatarDriver.RemoteCalibration(Player);
                }
                Player.BasisAvatar.NotifyAvatarReady(false);
            }
            catch (Exception e)
            {
                // By this point the previous avatar is already deleted while the bone-job
                // registration still points at its dying transforms — an abort here would
                // crash the gather jobs at frame end (invalid TransformAccess). Unregister,
                // drop the half-configured avatar, and recover onto the fallback.
                BasisDebug.LogError($"Remote avatar setup failed for {Player.DisplayName}: {e}");
                Player.RemoveFromBoneDriver();
                if (Player.BasisAvatar != null)
                {
                    GameObject.Destroy(Player.BasisAvatar.gameObject);
                    Player.BasisAvatar = null;
                }
                if (!sRecoveringRemoteSetup)
                {
                    sRecoveringRemoteSetup = true;
                    try
                    {
                        RemoveOldAvatarAndLoadFallback(Player, Vector3.zero, Quaternion.identity);
                    }
                    finally
                    {
                        sRecoveringRemoteSetup = false;
                    }
                }
            }
        }

        /// <summary>
        /// Configures local player avatars after instantiation.
        /// </summary>
        public static void SetupLocalAvatar(BasisLocalPlayer Player, List<BasisHeadChop.HeadChopTarget> headChop)
        {
            Player.LocalAvatarDriver.InitialLocalCalibration(Player, headChop);
            Player.BasisAvatar.NotifyAvatarReady(true);
            BasisLocalAvatarDriver.CalibrationComplete?.Invoke();
            BasisFiniteWatchdog.Checkpoint("LocalCalibration/Complete");
        }

        /// <summary>
        /// Mode 2 (in-scene) avatar bypasses ContentPolice, so this is the only place the
        /// authoring <see cref="BasisHeadChop"/> components get processed for that path.
        /// When <paramref name="destination"/> is non-null (local load), targets are appended;
        /// the components themselves are always destroyed so BasisHeadChop never persists at
        /// runtime — including on remote in-scene avatars where <paramref name="destination"/>
        /// is null and only the strip happens.
        /// </summary>
        private static void HarvestAndStripHeadChop(GameObject root, List<BasisHeadChop.HeadChopTarget> destination)
        {
            if (root == null) return;
            BasisHeadChop[] components = root.GetComponentsInChildren<BasisHeadChop>(true);
            int length = components.Length;
            for (int Index = 0; Index < length; Index++)
            {
                BasisHeadChop component = components[Index];
                if (component == null) continue;
                if (destination != null)
                {
                    BasisHeadChop.HeadChopTarget[] targets = component.Targets;
                    if (targets != null && targets.Length > 0)
                    {
                        destination.AddRange(targets);
                    }
                }
                UnityEngine.Object.DestroyImmediate(component);
            }
        }

        // Avatar load concurrency gates. Three separate semaphores because each path has
        // a completely different bottleneck:
        //
        //   _downloadGate    — bundle downloads from the network. Bandwidth-bound. Small
        //                      default so each transfer runs at full speed instead of
        //                      splitting bandwidth across N simultaneous loads.
        //   _discGate        — bundle loads from the local disc cache. I/O + decryption +
        //                      AssetBundle decompression. No network, so the gate can be
        //                      wider, but not unlimited because the Unity AssetBundle API
        //                      serialises heavily under the hood.
        //   _addressableGate — built-in addressable instantiations. In-memory operations,
        //                      the widest of the three.
        //
        // Defaults live in BasisSettingsDefaults and are pushed in via
        // SMModuleAvatarLoadGates. Gates are field-swapped (not resized) when settings
        // change, so in-flight loads continue on whichever semaphore they captured.
        private static SemaphoreSlim _downloadGate = new(5, int.MaxValue);
        private static SemaphoreSlim _discGate = new(15, int.MaxValue);
        private static SemaphoreSlim _addressableGate = new(25, int.MaxValue);

        /// <summary>
        /// Replace the network-download gate with a new semaphore sized to
        /// <paramref name="capacity"/>. In-flight loads that already captured the previous
        /// semaphore will continue to use it and drain normally.
        /// </summary>
        public static void SetDownloadGateCapacity(int capacity)
        {
            if (capacity < 1) capacity = 1;
            _downloadGate = new SemaphoreSlim(capacity, int.MaxValue);
        }

        /// <summary>
        /// Replace the disc-load gate with a new semaphore sized to <paramref name="capacity"/>.
        /// </summary>
        public static void SetDiscGateCapacity(int capacity)
        {
            if (capacity < 1) capacity = 1;
            _discGate = new SemaphoreSlim(capacity, int.MaxValue);
        }

        /// <summary>
        /// Replace the addressable instantiation gate with a new semaphore sized to
        /// <paramref name="capacity"/>.
        /// </summary>
        public static void SetAddressableGateCapacity(int capacity)
        {
            if (capacity < 1) capacity = 1;
            _addressableGate = new SemaphoreSlim(capacity, int.MaxValue);
        }

        /// <summary>
        /// Picks the appropriate semaphore for a given load mode. For Mode 0 (asset bundle)
        /// we check <see cref="BasisLoadHandler.IsMetaDataOnDisc"/> so already-cached loads
        /// use the disc gate instead of sitting behind slow network downloads.
        /// </summary>
        private static async Task<SemaphoreSlim> ResolveGate(byte Mode, BasisLoadableBundle bundle)
        {
            if (Mode == 0)
            {
                var (cached, _) = await BasisLoadHandler.IsMetaDataOnDiscAsync(
                    bundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation);
                return cached ? _discGate : _downloadGate;
            }
            return _addressableGate;
        }

        // Tracks the latest in-flight request per player (local/remote share this).
        // Keyed by the player object itself (reference identity) — the remote player is no
        // longer a UnityEngine.Object, so the previous EntityId key is unavailable.
        private static readonly ConcurrentDictionary<IBasisPlayer, CancellationTokenSource> _playerLoadCts = new();

        private static CancellationToken ReplacePlayerLoadToken(IBasisPlayer player)
        {
            // Cancel & dispose previous request (if any)
            if (_playerLoadCts.TryRemove(player, out var old))
            {
                try { old.Cancel(); } catch { /* ignore */ }
                old.Dispose();
            }

            var cts = new CancellationTokenSource();
            _playerLoadCts[player] = cts;
            return cts.Token;
        }

        private static void ClearPlayerLoadToken(IBasisPlayer player, CancellationToken token)
        {
            if (_playerLoadCts.TryGetValue(player, out var cts) && cts.Token == token)
            {
                _playerLoadCts.TryRemove(player, out _);
                cts.Dispose();
            }
        }

        /// <summary>
        /// Cancels any in-flight avatar load for the given player.
        /// Call this before destroying a player to prevent orphaned avatar GameObjects.
        /// </summary>
        public static void CancelPlayerLoad(IBasisPlayer player)
        {
            if (player == null) return;
            if (_playerLoadCts.TryRemove(player, out var cts))
            {
                try { cts.Cancel(); } catch { /* ignore */ }
                cts.Dispose();
            }
        }
    }
}
