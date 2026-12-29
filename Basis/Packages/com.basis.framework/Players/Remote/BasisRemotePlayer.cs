using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.Addressable_Driver.Resource;
using Basis.Scripts.Avatar;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.Receivers;
using Basis.Scripts.UI.NamePlate;
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using static SerializableBasis;

namespace Basis.Scripts.BasisSdk.Players
{
    /// <summary>
    /// Remote (non-local) player representation used by the Basis SDK.
    /// Handles avatar creation/loading, remote eye/bone driving, network pose consumption,
    /// mesh LOD adjustments, and remote name plate lifecycle.
    /// </summary>
    /// <remarks>
    /// Unlike the local player, this is a plain managed object (not a <see cref="MonoBehaviour"/>)
    /// with no dedicated root GameObject. The avatar, nameplate, and mouth marker are each
    /// independent scene roots positioned by the bone job system, so their transform writes
    /// spread across worker threads. Because it is not a UnityEngine.Object, lifecycle is
    /// explicit: the disconnect path calls <see cref="OnDestroy"/> to release the nameplate and
    /// mouth (the avatar is unloaded separately by the avatar factory).
    /// </remarks>
    [AutoStaticsCleanup]
    public partial class BasisRemotePlayer : IBasisPlayer
    {
        #region IBasisPlayer shared state

        public bool IsLocal { get; set; }
        public string PlayerPlatform { get; set; }
        public string DisplayName { get; set; }
        public string UUID { get; set; }
        public string SafeDisplayName { get; set; }

        public BasisAvatar BasisAvatar { get; set; }
        public Transform AvatarTransform { get; set; }
        public Transform AvatarAnimatorTransform { get; set; }
        public Transform PlayerSelf { get; set; }

        public BasisProgressReport ProgressReportAvatarLoad { get; } = new BasisProgressReport();
        public BasisProgressReport AvatarProgress { get; } = new BasisProgressReport();
        public Action AudioReceived { get; set; }

        private bool _faceIsVisible;
        /// <summary>Cached once the receiver is linked; -1 until then. Player IDs are stable for
        /// the player's lifetime, so this never needs invalidating.</summary>
        private int _faceVisibilityKey = -1;

        /// <summary>
        /// Mirrored into <see cref="RemoteBoneJobSystem.SetFaceVisible"/> on every write so Burst
        /// selection passes (gaze) can filter on visibility themselves rather than the main thread
        /// marshalling one managed bool per player. Flips are rare — a face mesh entering or
        /// leaving view — so the extra store is free next to the reads it removes.
        ///
        /// A write that lands before the receiver is linked can't resolve a key and is dropped;
        /// that is safe because the native default is 0 (hidden) and avatar setup unconditionally
        /// writes <c>false</c> once the receiver exists, so the mirror re-seeds on every avatar
        /// swap and can only ever fail closed (skip a player), never open.
        /// </summary>
        public bool FaceIsVisible
        {
            get => _faceIsVisible;
            set
            {
                _faceIsVisible = value;
                if (_faceVisibilityKey < 0)
                {
                    BasisNetworkReceiver receiver = NetworkReceiver;
                    if (receiver == null) return;
                    _faceVisibilityKey = receiver.playerId;
                }
                RemoteBoneJobSystem.SetFaceVisible(_faceVisibilityKey, value);
            }
        }
        public BasisMeshRendererCheck FaceRenderer { get; set; }

        public bool IsConsideredFallBackAvatar { get; set; } = true;
        public byte AvatarLoadMode { get; set; }
        public BasisLoadableBundle AvatarMetaData { get; set; }

        // 0 = unknown, 1 = present, -1 = absent or failed to build (don't retry every tick).
        private sbyte _farLodPayloadState;

        /// <summary>
        /// Far avatar payload cached off the ORIGINAL bundle's connector — needed because
        /// AvatarMetaData points at the loading-avatar bundle whenever the real avatar isn't
        /// loaded (out of range, downloading, platform missing, failed).
        /// </summary>
        public string FarLodOverridePayload;
        public string FarLodOverrideVersion;
        /// <summary>Bee URL the override payload was captured from — detects avatar changes.</summary>
        public string FarLodOverrideSource;
        public bool FarLodConnectorFetchInFlight;
        /// <summary>
        /// True once the transmit tick has run the join-time representation pass for this
        /// player. Out-of-range joiners get no range edge, so the tick fires one CreateAvatar
        /// evaluation for them when this is still false.
        /// </summary>
        public bool FarLodInitialEvaluated;
        /// <summary>Earliest time the transmit tick may retry a failed connector fetch.</summary>
        public float FarLodNextFetchRetryTime;

        /// <summary>
        /// Drops the cached far avatar payload, e.g. when the player's avatar record changed
        /// to a different bundle or the user hid this player.
        /// </summary>
        public void ClearFarLodStandIn()
        {
            FarLodOverridePayload = null;
            FarLodOverrideVersion = null;
            FarLodOverrideSource = null;
            _farLodPayloadState = 0;
        }

        /// <summary>True while the player's CURRENT avatar is the runtime-built far avatar.</summary>
        public bool IsFarLodActive => BasisAvatar != null && BasisAvatar.IsFarLodAvatar;

        /// <summary>True when a far avatar payload is available for this player.</summary>
        public bool HasFarLodPayload
        {
            get
            {
                if (!string.IsNullOrEmpty(FarLodOverridePayload))
                {
                    // -1 = the payload was tried and refused to build (corrupt/old bake)
                    // — the player stays on their current avatar; don't re-parse every tick.
                    return _farLodPayloadState != -1;
                }
                if (_farLodPayloadState == 0)
                {
                    string payload = AvatarMetaData?.BasisBundleConnector?.FarLodBase64;
                    _farLodPayloadState = string.IsNullOrEmpty(payload) ? (sbyte)-1 : (sbyte)1;
                }
                return _farLodPayloadState == 1;
            }
        }

        /// <summary>Latches the cached payload as unusable so builds aren't retried every tick.</summary>
        public void MarkFarLodPayloadUnusable()
        {
            _farLodPayloadState = -1;
        }

        /// <summary>
        /// Re-evaluates payload availability after a calibration — a recalibration may have
        /// changed the avatar version the payload belongs to.
        /// </summary>
        public void ResetFarLodForNewAvatar()
        {
            _farLodPayloadState = 0;
        }

        /// <summary>
        /// The remote player has no dedicated root object. The "Mouth" marker is a stable
        /// per-player transform (job-positioned, alive for the player's whole lifetime), so it
        /// doubles as the anchor for <see cref="Transform"/>/<see cref="GameObject"/>.
        /// </summary>
        public GameObject GameObject => MouthTransform != null ? MouthTransform.gameObject : null;
        public Transform Transform => MouthTransform;

        /// <summary>Remote avatars are scene roots (no parent) so the bone jobs parallelize.</summary>
        public Transform AvatarParent => null;

        /// <summary>True once <see cref="OnDestroy"/> has run. Used in place of Unity's <c>this == null</c>.</summary>
        public bool IsDestroyed { get; private set; }

        public event Action OnAvatarSwitched;

        public void SetSafeDisplayname()
        {
            SafeDisplayName = BuildSafeDisplayName(DisplayName);
        }

        /// <summary>
        /// Strips rich-text tags out of a display name. Static and Unity-free so the avatar load
        /// thread can run it during join decode instead of the main thread — the regex is the most
        /// allocating step of <see cref="RemoteInitialize"/>.
        /// </summary>
        public static string BuildSafeDisplayName(string displayName)
        {
            return displayName == null
                ? null
                : System.Text.RegularExpressions.Regex.Replace(displayName, "<.*?>", string.Empty);
        }

        public void UpdateFaceVisibility(bool State)
        {
            FaceIsVisible = State;
        }

        public void AvatarSwitched()
        {
            OnAvatarSwitched?.Invoke();
        }

        #endregion

        #region Drivers & Receivers
        /// <summary>
        /// Driver responsible for avatar-specific remote updates (e.g., bone jobs hookup).
        /// </summary>
        public BasisRemoteAvatarDriver RemoteAvatarDriver = new BasisRemoteAvatarDriver();

        /// <summary>
        /// Network receiver that provides pose/animation buffers and messages for this player.
        /// </summary>
        public BasisNetworkReceiver NetworkReceiver;

        /// <summary>
        /// Network Face Driver that provides eye and blink support
        /// </summary>
        public BasisRemoteFaceDriver RemoteFaceDriver = new BasisRemoteFaceDriver();
        [NonSerialized] public BasisIdleExpressionDriver IdleExpressionDriver = new BasisIdleExpressionDriver();
        #endregion

        #region UI / Name Plate

        /// <summary>
        /// Fired when this player's failed-avatar-load state may have changed.
        /// Listeners (e.g. the nameplate) refresh their visual to reflect the flag.
        /// </summary>
        public Action OnAvatarFailedStateChanged;

        /// <summary>
        /// Fired to display a chat message for this player. Empty string clears the message.
        /// </summary>
        public Action<string> OnChatMessageReceived;

        public readonly BasisChatHistory ChatHistory = new BasisChatHistory();

        /// <summary>
        /// Fired when this player's transient chat typing state changes.
        /// </summary>
        public Action<bool> OnChatTypingStateChanged;

        /// <summary>
        /// Fired when something that affects nameplate active-state has changed
        /// (block, range, visibility settings).
        /// </summary>
        public Action OnNamePlateActiveStateShouldRefresh;

        /// <summary>
        /// This player's current outgoing talk mode, used to color their nameplate.
        /// Driven from the network by <see cref="BasisTalkModeManager"/>.
        /// </summary>
        public BasisTalkMode TalkMode = BasisTalkMode.Normal;

        /// <summary>
        /// Fired when <see cref="TalkMode"/> changes so the nameplate can recolor.
        /// </summary>
        public Action OnTalkModeChanged;

        public void SetTalkMode(BasisTalkMode mode)
        {
            if (TalkMode == mode) return;
            TalkMode = mode;
            OnTalkModeChanged?.Invoke();
        }

        public bool AdminShoutHeld;

        public bool IsShouting => TalkMode == BasisTalkMode.Shout || AdminShoutHeld;

        public void SetAdminShoutHeld(bool held)
        {
            AdminShoutHeld = held;
            if (held)
            {
                if (TalkMode != BasisTalkMode.Announce) SetTalkMode(BasisTalkMode.Shout);
            }
            else if (TalkMode == BasisTalkMode.Shout)
            {
                SetTalkMode(BasisTalkMode.Normal);
            }
        }

        /// <summary>
        /// Whether this player has muted their own microphone. Driven from the network
        /// by <see cref="BasisTalkModeManager"/> and shown on the nameplate.
        /// </summary>
        public bool IsSelfMuted;

        public void SetSelfMuted(bool muted)
        {
            if (IsSelfMuted == muted) return;
            IsSelfMuted = muted;
            OnTalkModeChanged?.Invoke();
        }

        /// <summary>
        /// Fired during <see cref="OnDestroy"/> so attached subsystems can tear themselves
        /// down without the player holding direct references to them.
        /// </summary>
        public Action OnRemotePlayerDestroying;

        /// <summary>
        /// Provider for the nameplate's world transform. The nameplate registers itself
        /// here in its Initialize and clears it in DeInitialize. Callers must null-check.
        /// </summary>
        public Func<Transform> NamePlateTransformProvider;

        /// <summary>
        /// A cached prefab instance for name plates loaded via Addressables.
        /// </summary>
        /// <remarks>
        /// This static cache is never unloaded in the current implementation (intentional memoization),
        /// which means memory is retained for the lifetime of the process.
        /// </remarks>
        public static GameObject NamePlate;

        #endregion

        #region State / Data

        /// <summary>
        /// Whether this remote player is currently considered out of interaction range
        /// from the local player (used by higher-level systems to gate updates or rendering).
        /// </summary>
        public bool OutOfRangeFromLocal = false;

        /// <summary>
        /// The most recent avatar change message received for this player.
        /// </summary>
        public ClientAvatarChangeMessage CACM;

        /// <summary>
        /// Whether the remote player is within the range where avatar rendering is allowed.
        /// </summary>
        public bool InAvatarRange = true;

        /// <summary>
        /// Whether the remote player is close enough for their nameplate to be shown.
        /// Updated by BasisTransmissionResults: false once the avatar has been distance-swapped
        /// to the far LOD or the out-of-range fallback (the plate is too far to read and is
        /// deactivated with it). Stand-in far LODs and nearby loading avatars keep the plate.
        /// </summary>
        public bool InNamePlateRange = true;

        /// <summary>
        /// Debounce state for avatar range transitions. View-cone and avatar-cap checks
        /// can flip <c>pAvatarRange[i]</c> rapidly when the local player rotates or
        /// crowds shift, which would otherwise trigger a burst of ReloadAvatar calls and
        /// flash every affected player to the loading avatar. We require the new value to
        /// remain stable for <see cref="AvatarRangeDebounceSeconds"/> before committing.
        /// </summary>
        public bool PendingRangeActive;
        public bool PendingRangeTarget;
        public float PendingRangeCommitTime;
        public const float AvatarRangeDebounceSeconds = 0.5f;

        /// <summary>
        /// Current pose LOD level (0 = closest, 3 = furthest). Set by BasisTransmissionResults.
        /// Used to control pose update frequency — distant players update less often.
        /// </summary>
        public short CurrentLodLevel;
        public short CurrentMeshLodLevel;

        /// <summary>
        /// Frame counter for LOD-based pose skip. When > 0, SetHumanPose and muscle
        /// interpolation are skipped this frame. Decremented each frame.
        /// </summary>
        public byte PoseSkipCounter;

        /// <summary>
        /// The shadow-casting mode each entry of <c>BasisAvatar.Renders</c> shipped with, captured
        /// at avatar load by BasisAvatarShadowLOD. Parallel to Renders; the restore values when a
        /// distance-reduced avatar comes back into range.
        /// </summary>
        public UnityEngine.Rendering.ShadowCastingMode[] AuthoredShadowCasting;

        /// <summary>
        /// Slot this avatar occupies in <c>BasisVisibilityDatabase</c>, or -1 when unregistered.
        /// </summary>
        public int VisibilityHandle = -1;

        /// <summary>
        /// The "always-requested" load mode for the avatar.
        /// <list type="bullet">
        /// <item><description><c>0</c> – Downloading/remote mode</description></item>
        /// <item><description><c>1</c> – Local mode</description></item>
        /// </list>
        /// </summary>
        public byte AlwaysRequestedMode; // 0 downloading, 1 local

        /// <summary>
        /// The last bundle requested for this player (used by <see cref="ReloadAvatar"/>).
        /// </summary>
        public BasisLoadableBundle AlwaysRequestedAvatar;

        /// <summary>
        /// Index into a remote player data array managed elsewhere (for external systems).
        /// </summary>
        public int RemotePlayerDataIndex;

        /// <summary>
        /// Optional transform indicating the mouth position, used by lip sync or VFX.
        /// </summary>
        public Transform MouthTransform;

        /// <summary>
        /// Stores the error message when the avatar fails to load or is not found.
        /// Reset to null when a real avatar is successfully loaded.
        /// </summary>
        public string AvatarLoadErrorMessage;

        /// <summary>
        /// Terminal "give up" flag for avatar loading. Set when <see cref="BasisAvatarFactory.LoadAvatarRemote"/>
        /// fails so we stop re-attempting on every range change. Cleared only when the
        /// local user manually toggles Hide/Show Avatar for this player.
        /// </summary>
        public bool HasFailedAvatarLoadGlobally;

        /// <summary>
        /// Runtime cache of the per-player block state, mirrored from
        /// <see cref="BasisPlayerSettingsData.IsBlocked"/>. When true, this player's
        /// audio, avatar, and nameplate are hidden on the local client.
        /// Refreshed during avatar load and toggled by the user settings UI.
        /// </summary>
        public bool IsBlocked;

        /// <summary>
        /// Transient networked chat typing state for this remote player.
        /// </summary>
        public bool IsChatTyping;

        /// <summary>
        /// Session-scoped "temp block" set when the remote side (this player) has blocked
        /// the local player, delivered via EventType_PlayerTempBlock. Not persisted.
        /// Combined with <see cref="IsBlocked"/> to determine effective visibility —
        /// whichever side of the pair blocked first wins on both ends.
        /// </summary>
        public bool TempBlocked;

        /// <summary>
        /// Client-side performance gate: set when the avatar's metadata header tripped
        /// one of the user's configured performance limits in
        /// <see cref="Basis.Scripts.Avatar.BasisAvatarPerformanceLimits"/>. Unlike
        /// <see cref="IsBlocked"/> this is automatically cleared when the user relaxes
        /// the relevant limit (the settings bridge reloads the avatar). Not persisted.
        /// </summary>
        public bool IsBlockedByPerformance;

        /// <summary>
        /// Human-readable reason string for the current performance block
        /// (e.g. "Exceeds triangles limit (250k > 200k)"). Null when not blocked.
        /// Drives nameplate / info panel messaging.
        /// </summary>
        public string PerformanceBlockReason;

        /// <summary>
        /// Full per-player result of the last avatar performance pass — hard-block
        /// status plus counts of components destroyed by each trim category. Filled
        /// in after every successful load by <see cref="Basis.Scripts.Avatar.BasisAvatarFactory"/>
        /// (trim categories) and <see cref="Basis.Scripts.Drivers.BasisRemoteAvatarDriver"/>
        /// (jiggle rig ingestion). Read by the individual player menu so the local
        /// user can see exactly what the filter did to this specific remote avatar.
        /// </summary>
        public Basis.Scripts.Avatar.BasisAvatarPerformanceLimits.PerformanceInfo LastPerformanceInfo;

        public bool RequiresPerformanceReval;

        /// <summary>
        /// Per-player override that tells the avatar performance filter to treat this
        /// remote as if no limits were enabled. Set from the individual-player menu
        /// so the local user can look at a specific avatar at full fidelity without
        /// touching their global caps or the session-wide
        /// <see cref="Basis.Scripts.Avatar.BasisAvatarPerformanceLimits.BypassAllLimits"/>
        /// toggle. Resets to false every launch, every reconnect, and every fresh
        /// player join, so there's no accidental "I forgot I disabled the filter for Alice".
        /// Implies <see cref="AvatarAlwaysLoaded"/>: turning the filter off for one player
        /// is a request to see that avatar, so it also exempts them from spatial culling.
        /// </summary>
        public bool BypassPerformanceLimits
        {
            get => _bypassPerformanceLimits;
            set
            {
                if (_bypassPerformanceLimits == value)
                {
                    return;
                }
                _bypassPerformanceLimits = value;
                Basis.Scripts.Rendering.BasisAvatarVisibility.OnAvatarAlwaysLoadedChanged(this);
            }
        }
        private bool _bypassPerformanceLimits;

        /// <summary>
        /// Per-player override mirrored from <see cref="BasisPlayerSettingsData.AlwaysShowAvatar"/>.
        /// When true, this player's real avatar is loaded regardless of distance range,
        /// the max-visible-avatar cap, or the view-cone filter. Blocking, the performance
        /// filter, and a failed/hidden avatar still take precedence. Persisted per UUID.
        /// </summary>
        public bool AlwaysShowAvatar
        {
            get => _alwaysShowAvatar;
            set
            {
                if (_alwaysShowAvatar == value)
                {
                    return;
                }
                _alwaysShowAvatar = value;
                Basis.Scripts.Rendering.BasisAvatarVisibility.OnAvatarAlwaysLoadedChanged(this);
            }
        }
        private bool _alwaysShowAvatar;

        /// <summary>
        /// This player's real avatar is loaded no matter what the spatial optimizations say —
        /// distance range, the max-visible-avatar cap, the view-cone filter and the shadow-LOD
        /// cull all skip them, and nothing <see cref="Basis.Scripts.Avatar.BasisAvatarPerformanceLimits.Evaluate"/>
        /// checks can push them to the fallback. Blocking, a failed load and an explicit Hide
        /// still take precedence.
        /// </summary>
        public bool AvatarAlwaysLoaded => AlwaysShowAvatar || BypassPerformanceLimits;

        /// <summary>
        /// Per-player override mirrored from <see cref="BasisPlayerSettingsData.AvatarInteraction"/>.
        /// Master gate for this player's avatar interacting with ours (jiggle colliders and grabs).
        /// </summary>
        public bool AvatarInteractionAllowed = true;

        /// <summary>
        /// Per-player override mirrored from <see cref="BasisPlayerSettingsData.JiggleGrabAllowed"/>.
        /// When false this player cannot grab our jiggle and we will not grab theirs.
        /// </summary>
        public bool JiggleGrabAllowed = true;

        /// <summary>
        /// Effective block state: local persisted block OR remote session temp block.
        /// Performance blocks are deliberately not folded in here because they don't
        /// hide the player entirely — only swap the avatar mesh for the fallback.
        /// </summary>
        public bool IsEffectivelyBlocked => IsBlocked || TempBlocked;

        /// <summary>Raised on the main thread when a player is blocked or unblocked, from either side, or their saved block is read.</summary>
        public static event Action<BasisRemotePlayer> OnBlockedChanged;

        public void RaiseBlockedChanged() => OnBlockedChanged?.Invoke(this);

        #endregion

        #region Initialization / Addressables

        public const string NamePlateAddress = "Assets/UI/Prefabs/NamePlate.prefab";
        /// <summary>
        /// Loads (and caches) a name plate prefab from Addressables and returns the cached instance.
        /// </summary>
        /// <param name="LoadableNamePlatename">The Addressables key or path for the name plate prefab.</param>
        /// <returns>The cached name plate <see cref="GameObject"/> instance.</returns>
        /// <remarks>
        /// This method uses a static cache and does not release the loaded asset.
        /// As noted in the code comment, this currently leaks memory for the lifetime of the process.
        /// </remarks>
        public static GameObject LoadFromHandle(string LoadableNamePlatename)
        {
            if (NamePlate == null)
            {
                UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<GameObject> op =
                    Addressables.LoadAssetAsync<GameObject>(LoadableNamePlatename);
                NamePlate = op.WaitForCompletion();
            }
            return NamePlate;
        }

        /// <summary>
        /// Initializes this remote player with network-transported identity and UI state,
        /// creating and attaching a name plate instance.
        /// </summary>
        /// <param name="cACM">Initial avatar change message for this player.</param>
        /// <param name="PlayerMetaDataMessage">Player metadata containing display name and UUID.</param>
        /// <param name="LoadableNamePlatename">
        /// Optional Addressables key/path for the name plate prefab.
        /// Defaults to <c>"Assets/UI/Prefabs/NamePlate.prefab"</c>.
        /// </param>
        public void RemoteInitialize(
            ClientAvatarChangeMessage cACM,
            ClientMetaDataMessage PlayerMetaDataMessage,
            string LoadableNamePlatename = NamePlateAddress,
            string PreparedSafeDisplayName = null)
        {
            CACM = cACM;
            DisplayName = PlayerMetaDataMessage.playerDisplayName;
            PlayerPlatform = PlayerMetaDataMessage.playerPlatform;
            // Non-null when the avatar load thread already stripped the tags off-thread.
            SafeDisplayName = PreparedSafeDisplayName ?? BuildSafeDisplayName(DisplayName);
            UUID = PlayerMetaDataMessage.playerUUID;
            IsLocal = false;

            // Mouth marker: a standalone scene root positioned by the bone job. It also
            // serves as this player's transform anchor (see Transform/GameObject).
            GameObject mouth = new GameObject("Mouth");
            UnityEngine.Object.DontDestroyOnLoad(mouth);
            MouthTransform = mouth.transform;

            // Nameplate: a standalone scene root, also positioned by the bone job.
            if (!Basis.Scripts.Common.BasisAppConfig.Feature(Basis.Scripts.Common.BasisAppConfig.Nameplates))
            {
                return;
            }
            GameObject data = UnityEngine.Object.Instantiate(LoadFromHandle(LoadableNamePlatename));
            UnityEngine.Object.DontDestroyOnLoad(data);
            if (data.TryGetComponent(out BasisRemoteNamePlate plate))
            {
                if (IsDestroyed)
                {
                    AddressableResourceProcess.ReleaseGameobject(data);
                    return;
                }
                plate.Initialize(this);
            }
        }

        #endregion

        #region Avatar Loading

        /// <summary>
        /// Loads the avatar from an initial <see cref="ClientAvatarChangeMessage"/> if no avatar exists yet.
        /// </summary>
        /// <param name="CACM">The message containing the initial avatar payload/bytes.</param>
        /// <remarks>
        /// This is an async-void method intended to be fire-and-forget on the main thread.
        /// Prefer <see cref="CreateAvatar(byte, BasisLoadableBundle)"/> for awaited flows.
        /// </remarks>
        public void LoadAvatarFromInitial(ClientAvatarChangeMessage CACM, BasisLoadableBundle PreparedBundle = null)
        {
            if (BasisAvatar == null)
            {
                this.CACM = CACM;
                // The avatar load thread normally decodes this ahead of us — the blob is a
                // DeflateStream + BinaryReader round trip per joiner, which is the single most
                // allocating step left on the spawn path. Fall back for callers that have none.
                BasisLoadableBundle BasisLoadedBundle = PreparedBundle
                    ?? (NetworkReceiver != null ? BasisBundleConversionNetwork.ConvertNetworkBytesToBasisLoadableBundle(CACM.byteArray, NetworkReceiver.playerId) : BasisBundleConversionNetwork.ConvertNetworkBytesToBasisLoadableBundle(CACM.byteArray));

                InAvatarRange = false;

                if (BasisLoadedBundle != null)
                {
                    AlwaysRequestedAvatar = BasisLoadedBundle;
                    AlwaysRequestedMode = CACM.loadMode;

                    BasisAvatarFactory.RemoveOldAvatarAndLoadFallback(this, Vector3.zero, Quaternion.identity);

                    // The transmit tick re-evaluates once the job's distance is in: in range
                    // the range edge loads the full avatar; out of range it runs one
                    // CreateAvatar pass that starts the far avatar (or keeps the fallback).
                    FarLodInitialEvaluated = false;
                }
                else
                {
                    AvatarLoadErrorMessage = "Invalid initial avatar data: failed to convert network bytes to loadable bundle";
                    BasisDebug.LogError("Invalid Initial Data");
                }
            }
        }

        /// <summary>
        /// Re-creates the avatar using the last requested mode and bundle,
        /// if available (used after settings or visibility changes).
        /// </summary>
        /// <remarks>
        /// This is an async-void method intended for fire-and-forget usage.
        /// </remarks>
        public async void ReloadAvatar()
        {
            if (IsDestroyed)
            {
                return;
            }
            if (AlwaysRequestedAvatar != null)
            {
                await CreateAvatar(AlwaysRequestedMode, AlwaysRequestedAvatar);
            }
        }
        public bool IsLoadingAnAvatar = false;
        private bool _reloadQueuedDuringLoad = false;
        private BasisAvatarPerformanceLimits.Result EvaluatePerformanceGate(BasisLoadableBundle Bundle)
        {
            if (BasisAvatarFactory.IsLoadingAvatar(Bundle))
            {
                return BasisAvatarPerformanceLimits.Result.Pass;
            }
            return BasisAvatarPerformanceLimits.EvaluateForPlayer(Bundle.BasisBundleConnector, AvatarAlwaysLoaded);
        }

        /// <summary>
        /// Creates or replaces the current avatar using the provided load mode and bundle.
        /// Applies user visibility settings and distance gating before loading,
        /// and falls back to the loading avatar if not visible/in range.
        /// </summary>
        /// <param name="Mode">Avatar load mode (e.g., 0 = remote/downloading, 1 = local).</param>
        /// <param name="BasisLoadableBundle">The bundle describing the avatar to load.</param>
        /// <returns>A task that completes when the avatar is loaded or a fallback is applied.</returns>
        public async Task CreateAvatar(byte Mode, BasisLoadableBundle BasisLoadableBundle)
        {
            if (BasisLoadableBundle == null || string.IsNullOrEmpty(BasisLoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation))
            {
                AvatarLoadErrorMessage = "Avatar bundle was empty or null";
                BasisDebug.LogError("trying to create Avatar with empty Bundle", BasisDebug.LogTag.Remote);
                BasisLoadableBundle = BasisAvatarFactory.LoadingAvatar;
                Mode = 0;
            }

            // Remember last requested avatar and mode for potential reloads.
            AlwaysRequestedAvatar = BasisLoadableBundle;
            AlwaysRequestedMode = Mode;

            if (IsLoadingAnAvatar)
            {
                _reloadQueuedDuringLoad = true;
                return;
            }
            IsLoadingAnAvatar = true;
            BasisPlayerSettingsData BasisPlayerSettingsData = default;
            bool farInstallPending = false;
            // Queued reruns drain in a loop, NOT via `await CreateAvatar(...)` — the recursive
            // tail linked every rerun queued during a load into one await tower, and when a
            // churn window ended (range flap / avatar-change messages landing during slow
            // loads, worst on DX12 where PSO creation stretches the load) the tower unwound as
            // a single inline continuation cascade: ~1100 levels overflowed the main-thread
            // stack (the 2026-08-31 player crash dumps).
            while (true)
            {
            farInstallPending = false;
            try
            {
                // Fetch per-player visibility settings. The cached probe is synchronous and is the
                // normal case — the join decode thread warms this UUID before the player exists,
                // and three separate steps of the spawn ask for it. Awaiting anyway allocated a
                // Task<BasisPlayerSettingsData> plus a state machine on every range commit, and
                // this method is called once per player per range crossing.
                if (!BasisPlayerSettingsManager.TryGetCached(UUID, out BasisPlayerSettingsData))
                {
                    BasisPlayerSettingsData = await BasisPlayerSettingsManager.RequestPlayerSettings(UUID);

                    // The await above is file I/O — the player can disconnect and be destroyed
                    // mid-await. BasisAvatarFactory.CancelPlayerLoad can't help here because the
                    // per-player cancellation token is created inside LoadAvatarRemote, after
                    // this point. Bail before touching any owned members.
                    if (IsDestroyed)
                    {
                        return;
                    }
                }

                if (IsBlocked != BasisPlayerSettingsData.IsBlocked)
                {
                    IsBlocked = BasisPlayerSettingsData.IsBlocked;
                    RaiseBlockedChanged();
                }
                AlwaysShowAvatar = BasisPlayerSettingsData.AlwaysShowAvatar;
                AvatarInteractionAllowed = BasisPlayerSettingsData.AvatarInteraction;
                JiggleGrabAllowed = BasisPlayerSettingsData.JiggleGrabAllowed;

                bool effectivelyBlocked = IsEffectivelyBlocked;

                // Pre-load performance gate. Inspect the metadata header and refuse to
                // download/instantiate avatars that exceed any enabled limit. Skipped
                // for the fallback/loading avatar itself — otherwise a silly MaxBones=0
                // setting would block the fallback and leave the player headless.
                // Also skipped when this player has the per-player session bypass or
                // Always Show Avatar enabled from the individual-player menu.
                BasisAvatarPerformanceLimits.Result perfResult = EvaluatePerformanceGate(BasisLoadableBundle);
                IsBlockedByPerformance = perfResult.Blocked;
                PerformanceBlockReason = perfResult.Blocked ? perfResult.Reason : null;

                // Reset the per-player performance report for this load. Trim counts
                // and jiggle ingestion stats are filled in later by BasisAvatarFactory
                // and BasisRemoteAvatarDriver respectively. We record the hard-block
                // result here so the individual-player menu has something to show even
                // if the avatar never makes it past the Evaluate gate.
                LastPerformanceInfo = new BasisAvatarPerformanceLimits.PerformanceInfo
                {
                    Blocked = perfResult.Blocked,
                    BlockReason = perfResult.Reason,
                };

                if (BasisPlayerSettingsData.AvatarVisible && !effectivelyBlocked && !IsBlockedByPerformance && (InAvatarRange || AvatarAlwaysLoaded) && !HasFailedAvatarLoadGlobally)
                {
                    await BasisAvatarFactory.LoadAvatarRemote(this, Mode, BasisLoadableBundle, Vector3.zero, Quaternion.identity);

                    if (!IsDestroyed && !HasFailedAvatarLoadGlobally)
                    {
                        BasisAvatarPerformanceLimits.Result postLoadResult = EvaluatePerformanceGate(BasisLoadableBundle);
                        if (postLoadResult.Blocked)
                        {
                            IsBlockedByPerformance = true;
                            PerformanceBlockReason = postLoadResult.Reason;
                            LastPerformanceInfo.Blocked = true;
                            LastPerformanceInfo.BlockReason = postLoadResult.Reason;
                            if (BasisAvatarFarLOD.HasRealConnector(BasisLoadableBundle))
                            {
                                BasisAvatarFarLOD.CaptureFarLodFallback(this, BasisLoadableBundle);
                            }
                            BasisAvatarFactory.RemoveOldAvatarAndLoadFallback(this, Vector3.zero, Quaternion.identity);
                            BasisDebug.LogWarning($"{DisplayName} avatar blocked once its metadata arrived: {postLoadResult.Reason}", BasisDebug.LogTag.Avatar);
                        }
                    }
                }
                else
                {
                    if (BasisPlayerSettingsData.AvatarVisible && !effectivelyBlocked)
                    {
                        // Real avatar won't be loaded (out of range, over the visible cap, or
                        // performance-blocked) — stand in with the far LOD instead of the
                        // loading dummy. The payload is a fixed small cost regardless of how
                        // heavy the real avatar is, and for players whose bundle was never
                        // downloaded only the connector is fetched — never the bundle.
                        string source = BasisLoadableBundle?.BasisRemoteBundleEncrypted.RemoteBeeFileLocation;
                        if (!string.IsNullOrEmpty(FarLodOverridePayload) && FarLodOverrideSource != source)
                        {
                            ClearFarLodStandIn();
                        }
                        if (BasisAvatarFarLOD.HasRealConnector(BasisLoadableBundle))
                        {
                            BasisAvatarFarLOD.CaptureFarLodFallback(this, BasisLoadableBundle);
                        }
                        else
                        {
                            // Network-converted bundles carry an EMPTY connector husk — a
                            // null check would skip the fetch for every fresh joiner.
                            BasisAvatarFarLOD.RequestFarLodPayload(this, BasisLoadableBundle);
                        }

                        // Never install from here: CreateAvatar runs on IO/task
                        // continuations, where the remote-bone/jiggle pipelines can have
                        // in-flight jobs — an install would mutate their transform arrays
                        // mid-flight. Warm the payload parse on a worker and keep the
                        // current avatar worn; the transmit tick swaps at its safe point,
                        // normally the next pass. The loading dummy never appears.
                        if (BasisAvatarFarLOD.WantsFarAvatarAfterLoad(this))
                        {
                            BasisFarAvatarBuilder.PrewarmParse(this);
                            farInstallPending = true;
                        }
                    }
                    else
                    {
                        // Hidden or blocked — never represent this player with a far LOD.
                        ClearFarLodStandIn();
                    }
                    // The desired far avatar stays put (it is fallback-classed); a real
                    // avatar, a player wearing nothing at all, or a far avatar that is no
                    // longer wanted (hidden, blocked, far system disabled, payload refused,
                    // or a version swap that failed to build — any of these left worn makes
                    // the tick's !wantsFar-while-wearing reload churn forever) drops to the
                    // dummy. When a newer request queued behind this one, leave the worn
                    // avatar alone — the rerun re-decides, and flashing the dummy in between
                    // is the hop this skips.
                    bool farStillWanted = BasisPlayerSettingsData.AvatarVisible && !effectivelyBlocked &&
                        BasisAvatarFarLOD.WantsFarAvatarAfterLoad(this);
                    bool wearingUnwantedFarAvatar = BasisAvatar != null && BasisAvatar.IsFarLodAvatar && !farStillWanted;
                    bool dropToDummy = !IsConsideredFallBackAvatar || BasisAvatar == null || wearingUnwantedFarAvatar;
                    if ((farInstallPending && BasisAvatar != null) || (_reloadQueuedDuringLoad && BasisAvatar != null))
                    {
                        dropToDummy = false;
                    }
                    if (dropToDummy)
                    {
                        BasisAvatarFactory.RemoveOldAvatarAndLoadFallback(this,Vector3.zero, Quaternion.identity);
                    }
                }

                if (BasisAvatar != null)
                {
                    // Avatar GameObjects are never toggled for the far avatar swap — while a
                    // stand-in fronts this player, the fallback stays ACTIVE with its renderers
                    // Active state only tracks blocking — representation swaps replace the avatar.
                    bool shouldBeActive = !effectivelyBlocked;
                    if (BasisAvatar.gameObject.activeSelf != shouldBeActive)
                    {
                        BasisAvatar.gameObject.SetActive(shouldBeActive);
                    }
                }
            }
            finally
            {
                // Always release the guard, even if RequestPlayerSettings / LoadAvatarRemote
                // throws — otherwise this player is permanently stuck and can never reload.
                IsLoadingAnAvatar = false;
            }

            if (_reloadQueuedDuringLoad)
            {
                // Latest-wins: the queuing caller already ran the empty-bundle fixup and
                // recorded its request into AlwaysRequested* before hitting the guard above.
                _reloadQueuedDuringLoad = false;
                Mode = AlwaysRequestedMode;
                BasisLoadableBundle = AlwaysRequestedAvatar;
                IsLoadingAnAvatar = true;
                continue;
            }
            break;
            }

            // Any terminal "pin to fallback" state must skip the range-based re-evaluation
            // below — otherwise the mismatch check fires every iteration (fallback is the
            // correct state for these, but the check reads it as drift) and ReloadAvatar
            // recurses forever, hanging Unity. Applies to: block, global load failure,
            // performance block, and the user hiding the avatar via the per-player menu.
            // Destroyed is terminal too: a disconnect mid-download cancels the load
            // (swallowed as an OCE, so no failure latch) and every later LoadAvatarRemote
            // early-outs synchronously — the mismatch tail then mutually recursed with
            // ReloadAvatar with no yield until the stack overflowed (2026-09-02 dump).
            if (IsDestroyed || IsEffectivelyBlocked || HasFailedAvatarLoadGlobally || IsBlockedByPerformance || !BasisPlayerSettingsData.AvatarVisible)
            {
                return;
            }

            // If state drifted during the load, re-evaluate immediately.
            // Otherwise set cooldown to prevent oscillation. A pending far install keeps the
            // real avatar up on purpose — the transmit tick owns that swap; re-running here
            // would churn CreateAvatar every pass until the tick wins.
            bool effectiveInRange = InAvatarRange || AvatarAlwaysLoaded;
            bool stateMismatch = (effectiveInRange && IsConsideredFallBackAvatar) || (!effectiveInRange && !IsConsideredFallBackAvatar);
            if (stateMismatch && !farInstallPending)
            {
                ReloadAvatar();
            }
        }

        #endregion

        #region Teardown

        /// <summary>
        /// Disposes owned drivers and releases addressable instances (name plate, bone jobs).
        /// No longer a Unity message — the disconnect path calls this explicitly before
        /// destroying the owned root GameObject.
        /// </summary>
        public void OnDestroy()
        {
            if (IsDestroyed)
            {
                return;
            }
            IsDestroyed = true;

            Basis.Scripts.Rendering.BasisAvatarVisibility.Unregister(this);

            // Unregister from the job system before any of this player's transforms are
            // destroyed — the job holds the nameplate and mouth transforms.
            RemoveFromBoneDriver();

            // Same constraint: JigglePhysics keys scene colliders off their Transform, so this
            // has to run while those transforms are still alive.
            RemoteAvatarDriver?.RemoveJiggleRigColliders();

            if (RemoteFaceDriver != null)
            {
                RemoteFaceDriver.OnDestroy();
            }
            IdleExpressionDriver?.Clear();

            // Nothing dropped this before, so every disconnect leaked whatever the grid held —
            // a 207 KB Persistent NativeArray per player back when each one allocated its own.
            // Owned-only: the usual case is a view of the per-model shared cells, which this must
            // neither free nor null out while the parallel finger expansion may be sampling it.
            RemoteAvatarDriver?.HandGrid.DisposeOwnedOnly();

            // The nameplate self-releases on this event; then drop the mouth marker.
            OnRemotePlayerDestroying?.Invoke();

            if (MouthTransform != null)
            {
                UnityEngine.Object.Destroy(MouthTransform.gameObject);
                MouthTransform = null;
            }
        }

        /// <summary>
        /// Unregisters this player from the bone job system. Must run while the avatar
        /// transforms are still alive (before any destroy) or the parallel SoA desyncs.
        /// Idempotent via the InBoneDriver guard.
        /// </summary>
        public void RemoveFromBoneDriver()
        {
            if (RemoteAvatarDriver.InBoneDriver)
            {
                RemoteBoneJobSystem.RemoveRemotePlayer(NetworkReceiver.playerId);
                RemoteAvatarDriver.InBoneDriver = false;
            }
        }

        #endregion

        #region LOD

        /// <summary>
        /// Computes and applies a mesh LOD level for all avatar renderers based on the
        /// distance to the local player and a reduction multiplier.
        /// </summary>
        /// Multiplier applied to the distance before mapping to LOD levels.
        /// Higher values cause LODs to drop off sooner.
        /// </param>
        public void ChangeMeshLOD(short grid)
        {
            CurrentMeshLodLevel = grid;
            ForceMeshLod(grid);
            BasisAvatarSkinLOD.Apply(this, grid);
            BasisAvatarShadowLOD.Apply(this, grid);
        }
        public void ForceMeshLod(short grid)
        {
            if (BasisAvatar != null && BasisAvatar.Renders != null)
            {
                int length = BasisAvatar.Renders.Length;
                for (int Index = 0; Index < length; Index++)
                {
                    Renderer renderer = BasisAvatar.Renders[Index];
                    if (renderer != null)
                    {
                        renderer.forceMeshLod = grid;
                    }
                }
            }
        }

        #endregion
    }
}
