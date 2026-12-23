using Unity.Scripting.LifecycleManagement;
#if UNITY_EDITOR
using System.Collections.Generic;

namespace Basis.Shims.Editor
{
    /// <summary>A member the sandbox has to allow for a catalog entry to be usable.</summary>
    internal readonly struct CilboxApiRequirement
    {
        public readonly string TypeName;

        /// <summary>The method the example calls, or null when holding the type is enough.</summary>
        public readonly string MemberName;

        public CilboxApiRequirement(string typeName, string memberName = null)
        {
            TypeName = typeName;
            MemberName = memberName;
        }
    }

    /// <summary>One documented capability: what it is, what it needs, and how it is written.</summary>
    internal sealed class CilboxApiEntry
    {
        public string GroupKey;
        public string TitleKey;
        public string SummaryKey;

        /// <summary>C# source. Never localized — translating an identifier would break the example.</summary>
        public string Example;

        public CilboxApiRequirement[] Requires = new CilboxApiRequirement[0];

        /// <summary>Availability, answered by the sandboxes themselves rather than declared here.</summary>
        public bool AvailableIn(CilboxBoxInfo box)
        {
            if (box == null) return false;
            foreach (CilboxApiRequirement requirement in Requires)
            {
                if (!BasisCilboxPermissionModel.IsMemberAllowed(box, requirement.TypeName, requirement.MemberName))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>A rule about cilboxed scripts that costs an afternoon to rediscover.</summary>
    internal sealed class CilboxApiNote
    {
        public string TitleKey;
        public string BodyKey;
        public string Example;
    }

    /// <summary>
    /// The Cilbox API Reference section of the Creator Guide window: what a cilboxed script can actually do, in the order
    /// someone writing one needs it.
    ///
    /// <para>Only the prose is written here. Whether an entry is available in a given box is asked
    /// of that box at draw time through <see cref="CilboxApiEntry.AvailableIn"/>, so an entry cannot
    /// keep claiming a capability after the whitelist behind it is edited away.</para>
    /// </summary>
    [NoAutoStaticsCleanup]
    internal static class BasisCilboxApiCatalog
    {
        public const string GroupLifecycle = "sdk.cilbox.group.lifecycle";
        public const string GroupPlayers = "sdk.cilbox.group.players";
        public const string GroupAvatar = "sdk.cilbox.group.avatar";
        public const string GroupNetworking = "sdk.cilbox.group.networking";
        public const string GroupObjects = "sdk.cilbox.group.objects";
        public const string GroupPhysics = "sdk.cilbox.group.physics";
        public const string GroupRendering = "sdk.cilbox.group.rendering";
        public const string GroupAudio = "sdk.cilbox.group.audio";
        public const string GroupInteraction = "sdk.cilbox.group.interaction";
        public const string GroupData = "sdk.cilbox.group.data";
        public const string GroupMedia = "sdk.cilbox.group.media";

        public static readonly string[] GroupOrder =
        {
            GroupLifecycle,
            GroupPlayers,
            GroupAvatar,
            GroupNetworking,
            GroupObjects,
            GroupPhysics,
            GroupRendering,
            GroupAudio,
            GroupInteraction,
            GroupData,
            GroupMedia,
        };

        public static readonly List<CilboxApiEntry> Entries = new List<CilboxApiEntry>
        {
            // ---------------------------------------------------------- lifecycle
            new CilboxApiEntry
            {
                GroupKey = GroupLifecycle,
                TitleKey = "sdk.cilbox.api.cilboxable.title",
                SummaryKey = "sdk.cilbox.api.cilboxable.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.MonoBehaviour") },
                Example =
@"using UnityEngine;
using Cilbox;

[Cilboxable]
public class MySpinner : MonoBehaviour
{
    public float degreesPerSecond = 90f;

    void Update()
    {
        transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f);
    }
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupLifecycle,
                TitleKey = "sdk.cilbox.api.lifecycle.title",
                SummaryKey = "sdk.cilbox.api.lifecycle.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.MonoBehaviour") },
                Example =
@"// Forwarded to a cilboxed script by CilboxProxy:
void Awake() { }
void Start() { }            // do one-time setup here, not in OnEnable
void Update() { }
void FixedUpdate() { }
void OnEnable() { }         // the FIRST OnEnable never arrives
void OnDisable() { }
void OnDestroy() { }        // do teardown here
void OnTriggerEnter(Collider other) { }
void OnTriggerStay(Collider other) { }
void OnTriggerExit(Collider other) { }
void OnCollisionEnter(Collision c) { }
void OnCollisionStay(Collision c) { }
void OnCollisionExit(Collision c) { }

// NOT forwarded: LateUpdate, OnGUI, OnAnimatorIK, OnParticleCollision, coroutines.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupLifecycle,
                TitleKey = "sdk.cilbox.api.time.title",
                SummaryKey = "sdk.cilbox.api.time.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Time") },
                Example =
@"float dt = Time.deltaTime;
float fixedDt = Time.fixedDeltaTime;
float now = Time.time;
int frame = Time.frameCount;",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupLifecycle,
                TitleKey = "sdk.cilbox.api.debug.title",
                SummaryKey = "sdk.cilbox.api.debug.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Debug") },
                Example =
@"// UnityEngine.Debug is swapped for Basis.Shims.BasisDebugPropsShim, which tags
// the message with the content it came from. Write it as plain Debug.
Debug.Log(""door opened"");
Debug.LogWarning($""no anchor on {name}"");",
            },

            // ---------------------------------------------------------- players
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.playersRoster.title",
                SummaryKey = "sdk.cilbox.api.playersRoster.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisPlayersShim", "GetById") },
                Example =
@"using Basis.Shims;
using Basis.Scripts.BasisSdk.Players;

int count = BasisPlayersShim.Count;

IBasisPlayer nearest = BasisPlayersShim.Nearest(transform.position);
if (nearest != null)
{
    Debug.Log($""{nearest.DisplayName} at {nearest.DistanceTo(transform.position):F1}m"");
}

foreach (IBasisPlayer player in BasisPlayersShim.Within(transform.position, 5f))
{
    Vector3 head = player.GetBonePosition(HumanBodyBones.Head);
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.playerReads.title",
                SummaryKey = "sdk.cilbox.api.playerReads.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Scripts.BasisSdk.Players.IBasisPlayer", "get_DisplayName") },
                Example =
@"// Allowed on IBasisPlayer: reads only.
bool isLocal = player.IsLocal;
string name = player.DisplayName;
string safe = player.SafeDisplayName;
string uuid = player.UUID; // the same on every visit and server
bool fallback = player.IsConsideredFallBackAvatar;
IBasisPlayer again = BasisPlayersShim.GetByUUID(uuid);

// Blocked on purpose: get_AvatarTransform, get_GameObject and every setter.
// A Transform is an unrestricted write handle once handed over.
// Poses come from BasisPlayersShim as copied vectors instead.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.localPlayer.title",
                SummaryKey = "sdk.cilbox.api.localPlayer.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Scripts.BasisSdk.Players.BasisLocalPlayer", "Teleport") },
                Example =
@"using Basis.Scripts.BasisSdk.Players;

BasisLocalPlayer local = BasisLocalPlayer.Instance;
local.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
local.Teleport(spawnPoint.position, spawnPoint.rotation, BasisTeleportMode.Instant);

local.SetDefaultMovementSpeed(3.5f);
local.SetJumpHeight(1.2f);
local.Immobilize(true);

// Overrides layer over those baselines under your own key, so removing the key
// restores whatever was underneath instead of guessing at the original value.
// Mode: 0 = Walk, 1 = Fly, 2 = NoClip.
local.SetWalkSpeedOverride(""LowGravityZone"", 1.2f);
local.SetJumpHeightOverride(""LowGravityZone"", 2.5f);
local.SetMovementModeOverride(""LowGravityZone"", 1);
local.ClearLocomotionOverride(""LowGravityZone"");",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.velocity.title",
                SummaryKey = "sdk.cilbox.api.velocity.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisVelocityShim", "SetVelocity") },
                Example =
@"using Basis.Shims;

// Worlds only. World space metres per second, on top of the player's own
// movement. Gravity takes the vertical part; the rest carries through the air
// and fades out once they are on the ground. Capped at 100 m/s.
BasisVelocityShim.SetVelocity(transform.up * 12f);

// Adds to what they already have, for boosts and knockback.
BasisVelocityShim.AddVelocity(transform.forward * 6f);

// How fast they are actually moving. Props can read this too.
Vector3 velocity = BasisVelocityShim.Velocity;

// A trampoline: keep the run, replace the fall.
BasisVelocityShim.SetVelocity(new Vector3(velocity.x, 9f, velocity.z));

// Teleporting, sitting down or changing movement mode clears it.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.poseOverride.title",
                SummaryKey = "sdk.cilbox.api.poseOverride.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisPoseOverrideShim", "Claim"), new CilboxApiRequirement("Basis.Shims.BasisPoseOverrideShim", "TryGetUnoverridden") },
                Example =
@"using Basis.Shims;

// Worlds, the local player's own avatar, and props the local player spawned.
// Poses the local player's body on top of their tracking. Only the hips take a
// position; every other bone takes a rotation.
public Transform grip;
float blend;
bool holding;

public void Grab()
{
    holding = BasisPoseOverrideShim.Claim(this, HumanBodyBones.RightHand);
}

void Update()
{
    if (!BasisPoseOverrideShim.IsClaimed(this, HumanBodyBones.RightHand)) return;
    BasisPoseOverrideShim.SetRotation(this, HumanBodyBones.RightHand, grip.rotation);

    // What their tracking would have done without the override, last frame.
    if (holding && BasisPoseOverrideShim.TryGetUnoverridden(this, HumanBodyBones.RightHand, out Vector3 wrist, out Quaternion realHand)
        && Quaternion.Angle(realHand, grip.rotation) > 45f) holding = false;

    blend = Mathf.MoveTowards(blend, holding ? 1f : 0f, Time.deltaTime * 5f);
    BasisPoseOverrideShim.SetBlend(this, HumanBodyBones.RightHand, blend);
    if (!holding && blend == 0f) BasisPoseOverrideShim.Release(this, HumanBodyBones.RightHand);
}

// To move a hand or foot instead, claim it as an effector. IK bends the whole
// arm to reach it in place of the controller, desktop included.
public Transform handle;

void Start() { BasisPoseOverrideShim.ClaimEffector(this, HumanBodyBones.LeftHand); }

void LateUpdate()
{
    BasisPoseOverrideShim.SetEffector(this, HumanBodyBones.LeftHand, handle.position, handle.rotation);
    // Where the real controller is, to let go when they pull away.
    if (BasisPoseOverrideShim.TryGetTracked(this, HumanBodyBones.LeftHand, out Vector3 controller, out _)
        && Vector3.Distance(controller, handle.position) > 0.4f)
        BasisPoseOverrideShim.ReleaseEffector(this, HumanBodyBones.LeftHand);
}

void OnDestroy() { BasisPoseOverrideShim.ReleaseAll(this); }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.remotePose.title",
                SummaryKey = "sdk.cilbox.api.remotePose.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisRemotePoseShim", "SolveLimb") },
                Example =
@"using Basis.Shims;

// Your own IK on other players, on this client only. It runs every frame
// right after their networked pose lands. An avatar poses the player wearing
// it and a prop poses the player who spawned it, both without tracking.
// Worlds pose whoever they track.
BasisRemotePoseShim pose;
public Transform rail;

void Start()
{
    pose = GetComponent<BasisRemotePoseShim>();
    pose.TrackAll(true);
}

void OnRemotePose(int playerId)
{
    if (!pose.TryGetBone(playerId, HumanBodyBones.RightHand, out Vector3 hand, out Quaternion handRotation)) return;
    if (!pose.TryGetBone(playerId, HumanBodyBones.RightLowerArm, out Vector3 elbow, out _)) return;
    Vector3 onRail = rail.position + Vector3.Project(hand - rail.position, rail.forward);
    float weight = Mathf.InverseLerp(0.3f, 0.1f, Vector3.Distance(hand, onRail));
    pose.SolveLimb(playerId, HumanBodyBones.RightHand, onRail, handRotation, elbow + Vector3.down * 0.2f, weight);

    // Single bones too. World rotation, or local with SetBoneLocalRotation.
    if (pose.TryGetBone(playerId, HumanBodyBones.Head, out _, out Quaternion head))
        pose.SetBoneRotation(playerId, HumanBodyBones.Head, Quaternion.Slerp(head, rail.rotation, 0.2f));
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.playspaceInput.title",
                SummaryKey = "sdk.cilbox.api.playspaceInput.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisPlayspaceInputShim", "SetLocomotion") },
                Example =
@"using Basis.Shims;

// Avatar box only. Drives the wearer's own locomotion; blend decides how it mixes
// with their real input.
BasisPlayspaceInputShim input = avatar.PlayspaceInput;
input.SetLocomotion(BasisPlayerInputBlend.Additive,
    movement: new Vector2(0f, 1f), turn: 0f, jump: false, crouchDelta: 0f);

input.SetVerticalDelta(BasisPlayerInputBlend.Additive, 0.25f);
input.Clear();",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.platform.title",
                SummaryKey = "sdk.cilbox.api.platform.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisPlatformShim", "IsDetected"), new CilboxApiRequirement("Basis.Shims.BasisPlatformEventShim", "Rebind"), new CilboxApiRequirement("BasisPlatformSwitch", "Apply") },
                Example =
@"using Basis.Shims;
using Basis.Scripts.Device_Management;

bool vr = BasisPlatformShim.IsVR;
bool mobile = BasisPlatformShim.IsMobileGpu;
bool quest = vr && BasisPlatformShim.IsDetected(""Android"");
string mode = BasisPlatformShim.CurrentMode;

// BasisPlatformSwitch (com.basis.examples) does the same without code: each rule
// names a condition and the objects and components to enable or disable while it
// holds. A script can read or rewrite the rules and re-apply them.
public BasisPlatformSwitch platformSwitch;

// Adding the event component is the opt-in. The callback is found by name on
// your own script, fires once on opt-in and again whenever the player swaps
// between VR and desktop or takes the headset off.
void Start()
{
    BasisPlatformSwitchRule rule = platformSwitch.Rules[0];
    rule.When = BasisPlatformCondition.VR;
    platformSwitch.Apply();
    GetComponent<BasisPlatformEventShim>();
}

void OnPlatformChanged(string mode, bool vr, bool headsetWorn)
{
    vrOnlyControls.SetActive(vr);
    desktopHud.SetActive(!vr);
}",
            },

            // ---------------------------------------------------------- avatar
            new CilboxApiEntry
            {
                GroupKey = GroupAvatar,
                TitleKey = "sdk.cilbox.api.avatarShim.title",
                SummaryKey = "sdk.cilbox.api.avatarShim.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisAvatarShim") },
                Example =
@"using Basis.Scripts.BasisSdk;

// In the avatar box the name BasisAvatar resolves to BasisAvatarShim, so write
// BasisAvatar and let the box do the swap.
BasisAvatar avatar = BasisAvatar.GetGameObject(this).GetComponent<BasisAvatar>();

if (avatar != null && avatar.IsOwnedLocally)
{
    Animator animator = avatar.Animator;
    SkinnedMeshRenderer face = avatar.FaceVisemeMesh;
    float scale = avatar.HumanScale;
}

if (avatar.TryGetLinkedPlayer(out ushort playerId)) { }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAvatar,
                TitleKey = "sdk.cilbox.api.vixxy.title",
                SummaryKey = "sdk.cilbox.api.vixxy.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisVixxyShim", "HasControl") },
                Example =
@"using Basis.Shims;
using HVR.Vixxy;

// item is a serialized field on the script.
if (BasisVixxyShim.HasControl(item))
{
    float min = BasisVixxyShim.MinValue(item);
    float max = BasisVixxyShim.MaxValue(item);
    string title = BasisVixxyShim.Title(item);

    item.ApplyValue(Mathf.Lerp(min, max, 0.5f));
    float current = item.GetValue();
}

// GetValue() is meaningful only on the wearer's client. On a remote avatar the
// control never resolves and it returns 0. Gate on avatar.IsOwnedLocally.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAvatar,
                TitleKey = "sdk.cilbox.api.blendShapeSync.title",
                SummaryKey = "sdk.cilbox.api.blendShapeSync.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisBlendShapeSyncShim") },
                Example =
@"using Basis.Shims;

// Bulk blendshape read/write, cheaper than one interpreted call per shape.
var sync = GetComponent<BasisBlendShapeSyncShim>();
sync.Epsilon = 0.01f;
sync.Enabled = true;",
            },

            // ---------------------------------------------------------- networking
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.makeNetworkable.title",
                SummaryKey = "sdk.cilbox.api.makeNetworkable.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.SafeUtil") },
                Example =
@"using Basis;
using Basis.Network.Core;
using UnityEngine;
using Cilbox;

[Cilboxable]
public class Door : MonoBehaviour
{
    BasisNetworkShim net;

    void Start()
    {
        // A cilboxed script CANNOT derive from BasisNetworkBehaviour — the proxy
        // that replaces it is not one, so the overrides would never fire. Get the
        // shim instead; cilbox adds the component on GetComponent.
        net = gameObject.GetComponent<BasisNetworkShim>();

        // SafeUtil.MakeNetworkable(this) does the same thing and returns the shim.

        net.NetworkReady += OnReady;
        net.NetworkMessageReceived += OnMessage;
    }

    void OnDestroy()
    {
        if (net == null) return;
        net.NetworkReady -= OnReady;
        net.NetworkMessageReceived -= OnMessage;
    }

    void OnReady() { }

    void OnMessage(ushort sender, byte[] buffer, DeliveryMethod method)
    {
        if (buffer != null && buffer.Length > 0) open = buffer[0] != 0;
    }

    void Broadcast(bool value)
    {
        net.SendCustomNetworkEvent(new byte[] { value ? (byte)1 : (byte)0 },
            DeliveryMethod.ReliableSequenced);
    }
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.directMessages.title",
                SummaryKey = "sdk.cilbox.api.directMessages.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.BasisNetworkBehaviour") },
                Example =
@"// Frequent, short-lived updates such as a held object's aim or a scoreboard tick.
// Players with a direct connection get it peer to peer, everyone else through the
// server. It arrives in the same NetworkMessageReceived handler as other messages.
net.SendCustomNetworkEventDirect(state, DeliveryMethod.Sequenced);

// Keep messages that late joiners or ownership depend on on SendCustomNetworkEvent.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.ownership.title",
                SummaryKey = "sdk.cilbox.api.ownership.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.BasisNetworkBehaviour") },
                Example =
@"if (net.HasNetworkID && net.IsOwnedLocallyOnServer)
{
    // Only the owner should be writing authoritative state.
}

net.RequestOwnershipIfNone();
net.OwnershipTransfer += newOwner => Debug.Log($""owner {newOwner.playerId}"");",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.delayedEvents.title",
                SummaryKey = "sdk.cilbox.api.delayedEvents.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.BasisNetworkBehaviour") },
                Example =
@"// Cilboxed scripts have no coroutines. Delayed callbacks replace them.
net.SendCustomEventDelayedSeconds(Close, 3f);
net.SendCustomEventDelayedFrames(Rebuild, 2);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.transformSync.title",
                SummaryKey = "sdk.cilbox.api.transformSync.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisTransformSyncShim") },
                Example =
@"using Basis.Shims;

var sync = GetComponent<BasisTransformSyncShim>();
sync.Channels = BasisTransformSyncShim.ChannelPose;
sync.Space = BasisTransformSyncShim.SpaceWorld;
sync.Enabled = true;",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.compression.title",
                SummaryKey = "sdk.cilbox.api.compression.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisCompressionShim", "Compress"), new CilboxApiRequirement("Basis.Shims.BasisCompressionShim", "Decompress") },
                Example =
@"using Basis.Shims;

// LZ4 on the host. Data that does not shrink is sent as is, plus one byte.
net.SendCustomNetworkEvent(BasisCompressionShim.Compress(state), DeliveryMethod.ReliableOrdered);

void OnMessage(ushort sender, byte[] buffer, DeliveryMethod method)
{
    // Anything malformed, or bigger than MaxLength (1 MB) once unpacked, is null.
    byte[] state = BasisCompressionShim.Decompress(buffer);
    if (state == null) return;
}",
            },

            // ---------------------------------------------------------- objects
            new CilboxApiEntry
            {
                GroupKey = GroupObjects,
                TitleKey = "sdk.cilbox.api.transform.title",
                SummaryKey = "sdk.cilbox.api.transform.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Transform") },
                Example =
@"transform.position = target.position;
transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
transform.localScale = Vector3.one * 0.5f;
transform.SetParent(anchor, worldPositionStays: true);

Transform child = transform.Find(""Handle"");
int count = transform.childCount;",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupObjects,
                TitleKey = "sdk.cilbox.api.getComponent.title",
                SummaryKey = "sdk.cilbox.api.getComponent.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Component") },
                Example =
@"// this.GetComponent* is unrestricted — the declaring type is Component.
var body = GetComponent<Rigidbody>();
var lamps = GetComponentsInChildren<Light>();

// gameObject.GetComponent* is a different declaring type and IS gated per box.
// The avatar and scene boxes allow the walk methods; the prop box allows only
// GetComponent. When in doubt use the this.* spelling, which always works.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupObjects,
                TitleKey = "sdk.cilbox.api.gameObject.title",
                SummaryKey = "sdk.cilbox.api.gameObject.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.GameObject", "SetActive") },
                Example =
@"gameObject.SetActive(false);
bool on = gameObject.activeSelf;
int layer = gameObject.layer;

// Always blocked: AddComponent, SendMessage, SendMessageUpwards, BroadcastMessage.
// Those reach behaviours by name and would step around the sandbox entirely.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupObjects,
                TitleKey = "sdk.cilbox.api.instantiate.title",
                SummaryKey = "sdk.cilbox.api.instantiate.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Object") },
                Example =
@"// Every Instantiate overload is redirected to a sanitizing shim: the copy is
// built under a disabled parent, components the box disallows are destroyed and
// persistent UnityEvent listeners are stripped before it goes live.
GameObject copy = Instantiate(prefab, transform.position, Quaternion.identity);

// Prefer pooling — SetActive(false) and reuse — over Instantiate per shot.",
            },

            // ---------------------------------------------------------- physics
            new CilboxApiEntry
            {
                GroupKey = GroupPhysics,
                TitleKey = "sdk.cilbox.api.rigidbody.title",
                SummaryKey = "sdk.cilbox.api.rigidbody.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Rigidbody") },
                Example =
@"var body = GetComponent<Rigidbody>();
body.AddForce(Vector3.up * 5f, ForceMode.Impulse);
body.linearVelocity = Vector3.zero;
body.isKinematic = true;",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPhysics,
                TitleKey = "sdk.cilbox.api.raycast.title",
                SummaryKey = "sdk.cilbox.api.raycast.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Physics", "Raycast") },
                Example =
@"if (Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, 20f))
{
    Debug.Log($""hit {hit.collider.name} at {hit.distance:F2}m"");
}

Collider[] near = Physics.OverlapSphere(transform.position, 3f);

// Read-only statics such as Physics.gravity are allowed; the simulation-control
// entry points are not.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPhysics,
                TitleKey = "sdk.cilbox.api.triggers.title",
                SummaryKey = "sdk.cilbox.api.triggers.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Collider") },
                Example =
@"void OnTriggerEnter(Collider other)
{
    if (other.CompareTag(""Player"")) open = true;
}

void OnCollisionEnter(Collision collision)
{
    Vector3 point = collision.contacts[0].point;
}",
            },

            // ---------------------------------------------------------- rendering
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.models.title",
                SummaryKey = "sdk.cilbox.api.models.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisModelShim", "Load") },
                Example =
@"using Basis.Shims;

// GLB, glTF, OBJ, STL or PLY, read from the file's contents. Worlds and props only.
// A glTF must embed its buffers and images: nothing is fetched on its behalf.
BasisWebRequestShim.Get(this, ""https://example.com/chair.glb"", (web, status, bytes) =>
{
    if (web != BasisWebResult.Ok) return;
    BasisModelShim.Load(this, bytes, transform, (result, model) =>
    {
        if (result == BasisModelResult.Ok) chair = model;
    });
});

// Just the Mesh, for your own MeshFilter or MeshCollider. OBJ, STL and PLY.
BasisModelShim.LoadMesh(this, objBytes, (result, mesh) => filter.sharedMesh = mesh);

// Models stay until you unload them, destroy them or the content unloads.
BasisModelShim.Unload(this, chair);
long left = BasisModelShim.RemainingTriangles(this);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.material.title",
                SummaryKey = "sdk.cilbox.api.material.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Material") },
                Example =
@"var renderer = GetComponent<MeshRenderer>();
renderer.material.color = Color.red;
renderer.material.SetFloat(""_Metallic"", 0.3f);

// A MaterialPropertyBlock avoids instancing a material per object.
var block = new MaterialPropertyBlock();
renderer.GetPropertyBlock(block);
block.SetColor(""_BaseColor"", Color.cyan);
renderer.SetPropertyBlock(block);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.blit.title",
                SummaryKey = "sdk.cilbox.api.blit.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Graphics", "Blit") },
                Example =
@"// Graphics.Blit is the only Graphics entry point available, and there is no GL
// immediate mode at all. Anything drawn per frame goes through a blit + shader.
Graphics.Blit(source, destination, blitMaterial);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.gpuReadback.title",
                SummaryKey = "sdk.cilbox.api.gpuReadback.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Rendering.AsyncGPUReadback", "Request") },
                Example =
@"using UnityEngine.Rendering;
using Unity.Collections;

AsyncGPUReadback.Request(renderTexture, 0, request =>
{
    if (request.hasError) return;
    NativeArray<Color32> pixels = request.GetData<Color32>();
});",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.compute.title",
                SummaryKey = "sdk.cilbox.api.compute.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.ComputeShader", "Dispatch"), new CilboxApiRequirement("UnityEngine.ComputeBuffer", ".ctor") },
                Example =
@"using Basis.Shims;

public ComputeShader shader;
ComputeBuffer heights;
int kernel;

void Start()
{
    if (!BasisComputeShim.IsSupported) return;
    kernel = shader.FindKernel(""Step"");
    heights = new ComputeBuffer(256 * 256, 4);
    shader.SetBuffer(kernel, ""Heights"", heights);
    material.SetBuffer(""Heights"", heights);
}

void Update()
{
    shader.SetFloat(""Time"", Time.time);
    shader.Dispatch(kernel, 256 / 8, 256 / 8, 1); // [numthreads(8,8,1)]
}

// Each world, prop and avatar has a memory and a per-frame thread budget:
// BasisComputeShim.RemainingBytes(this) and RemainingThreads(this). A buffer over
// the memory budget throws; a Dispatch over this frame's budget is skipped with a
// warning. Basis frees every buffer when the content unloads.
// To read results back, poll BasisComputeShim.TryGetDataAsync(heights, values): it returns
// true when newer data was copied into values and never waits. buffer.GetData stops the
// whole game until the GPU catches up, so avoid it in anything that runs every frame.
// Not available: DispatchIndirect, SetTextureFromGlobal, Shader.SetGlobalBuffer.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.light.title",
                SummaryKey = "sdk.cilbox.api.light.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Light", "set_intensity") },
                Example =
@"var lamp = GetComponent<Light>();
lamp.intensity = 2f;
lamp.color = Color.white;
lamp.range = 12f;
lamp.shadows = LightShadows.Soft;

// Command-buffer attachment is blocked: it hides GPU work outside the sandbox.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.camera.title",
                SummaryKey = "sdk.cilbox.api.camera.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Camera", "WorldToScreenPoint") },
                Example =
@"Camera main = Camera.main;
Vector3 screen = main.WorldToScreenPoint(transform.position);
Ray ray = main.ScreenPointToRay(screen);
float fov = main.fieldOfView;

// Queries and property accessors only. Render(), CopyFrom(), SetTargetBuffers()
// and the command-buffer methods are blocked.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.graphicssettings.title",
                SummaryKey = "sdk.cilbox.api.graphicssettings.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisGraphicsSettingsShim", "Get") },
                Example =
@"using Basis.Shims;

// Tiers are ordinals over BasisGraphicsSettingsShim.Tiers, cheapest first, so a
// world compares numbers instead of spelling ""Very Low"" correctly.
bool cheap = BasisGraphicsSettingsShim.QualityTier <= BasisGraphicsSettingsShim.TierLow;
backgroundDonut.SetActive(!cheap);
RenderSettings.skybox = cheap ? flatSky : cloudSky;

// Anything else on ReadableKeys, by key.
float scale = BasisGraphicsSettingsShim.RenderResolution;
bool gi = BasisGraphicsSettingsShim.GetFlag(""useglobalillumination"", false);

// Adding the event component is the opt-in. The callback is found by name on
// your own script, fires once on opt-in as well as on every later change, and
// is coalesced to one call per frame so a Performance Mode batch is one event.
void Start() { GetComponent<BasisGraphicsSettingsEventShim>(); }

void OnGraphicsSettingsChanged(string qualityLevel, int qualityTier) { }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.stats.title",
                SummaryKey = "sdk.cilbox.api.stats.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisStatsShim", "get_FramesPerSecond") },
                Example =
@"using Basis.Shims;

// The frame rate the player's own menu shows. Basis measures only while a
// script keeps reading, and stops a few seconds after the last read, so poll
// it from Update or a timer rather than once in Start.
float fps = BasisStatsShim.FramesPerSecond;
float ms = BasisStatsShim.FrameTimeMs;

// The refresh rate or frame cap the client is paced to, 0 when uncapped.
float target = BasisStatsShim.TargetFramesPerSecond;
bool struggling = target > 0f && fps < target * 0.8f;

// Which side is holding the frame back, so a world cuts the right thing.
int bottleneck = BasisStatsShim.Bottleneck;
if (bottleneck == BasisStatsShim.BottleneckGpu) mirror.SetActive(false);
if (bottleneck == BasisStatsShim.BottleneckCpu) crowd.SetActive(false);
float cpuMs = BasisStatsShim.CpuFrameTimeMs;
float gpuMs = BasisStatsShim.GpuFrameTimeMs;

// The connection. Round trip and packet age are -1 while not connected,
// the player limit is 0 when the server sets none.
bool online = BasisStatsShim.IsConnected;
int rtt = BasisStatsShim.RoundTripTimeMs;
bool stalled = BasisStatsShim.SecondsSinceLastPacket > 2f;
int limit = BasisStatsShim.PlayerLimit;",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupRendering,
                TitleKey = "sdk.cilbox.api.particles.title",
                SummaryKey = "sdk.cilbox.api.particles.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.ParticleSystem") },
                Example =
@"var particles = GetComponent<ParticleSystem>();
particles.Play();
particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

ParticleSystem.MainModule main = particles.main;
main.startColor = Color.green;",
            },

            // ---------------------------------------------------------- audio
            new CilboxApiEntry
            {
                GroupKey = GroupPhysics,
                TitleKey = "sdk.cilbox.api.weather.title",
                SummaryKey = "sdk.cilbox.api.weather.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisWeatherShim", "SetWeather") },
                Example =
@"using Basis.Shims;

// Worlds only, and only while you keep calling it: call it every frame from
// Update. Stop calling (or leave the world) and the weather clears after 1.5 s.
// Direction is world space, speed is metres per second (capped at 40),
// gust and rain are 0..1.
void Update()
{
    Vector3 direction = Quaternion.Euler(0f, 45f, 0f) * Vector3.forward;
    BasisWeatherShim.SetWeather(direction, 10f, 0.5f, 1f);
}

// Clear it straight away, for example when a storm trigger turns off.
BasisWeatherShim.ClearWeather();

// Props can read it, to point a weather vane or spin a windmill.
float speed = BasisWeatherShim.WindSpeed;
Vector3 heading = BasisWeatherShim.WindDirection;
float rain = BasisWeatherShim.Rain;

// Per player: give each player their own weather. It replaces the world weather
// and the automatic roof check for that player. Keep calling it every frame too;
// it lapses 1.5 s after the last call.
foreach (IBasisPlayer player in BasisPlayersShim.All)
{
    bool indoors = myIndoorZone.bounds.Contains(player.GetPosition());
    BasisWeatherShim.SetPlayerWeather(player, direction, indoors ? 0.5f : 10f, indoors ? 0f : 0.5f, indoors ? 0f : 1f);
}

// What one player is getting right now, from your override or the world weather.
float localWind = BasisWeatherShim.GetPlayerWindSpeed(BasisPlayersShim.Local);

// Rain does not change how anything looks yet; it is there for scripts to read.
// Players under a roof only get a light breeze, and players can turn wind on
// jiggle off in their settings.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAudio,
                TitleKey = "sdk.cilbox.api.audioSource.title",
                SummaryKey = "sdk.cilbox.api.audioSource.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.AudioSource") },
                Example =
@"var source = GetComponent<AudioSource>();
source.clip = clip;
source.volume = 0.8f;
source.spatialBlend = 1f;
source.Play();
source.PlayOneShot(otherClip);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAudio,
                TitleKey = "sdk.cilbox.api.voiceRouting.title",
                SummaryKey = "sdk.cilbox.api.voiceRouting.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisVoiceRoutingShim", "RouteVoiceToObject") },
                Example =
@"using Basis.Shims;

// Consent is checked before a route is opened, and the check is not optional.
if (BasisVoiceRoutingShim.HasConsent(player))
{
    int route = BasisVoiceRoutingShim.RouteVoiceToObject(player, speakerAnchor, 1f, 25f);
    // later
    BasisVoiceRoutingShim.StopVoiceRoute(route);
}",
            },

            // ---------------------------------------------------------- interaction
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.interactable.title",
                SummaryKey = "sdk.cilbox.api.interactable.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Scripts.BasisSdk.Interactions.BasisInteractableObject") },
                Example =
@"using Basis.Scripts.BasisSdk.Interactions;

// Only the event fields are reachable; the component's methods are all blocked.
void Start()
{
    interactable.OnInteractStartEvent += WhenGrabbed;
    interactable.OnInteractEndEvent += WhenReleased;
}

void OnDestroy()
{
    interactable.OnInteractStartEvent -= WhenGrabbed;
    interactable.OnInteractEndEvent -= WhenReleased;
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.seat.title",
                SummaryKey = "sdk.cilbox.api.seat.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Scripts.BasisSdk.Interactions.BasisSeat", "TrySeatLocalPlayer") },
                Example =
@"using Basis.Scripts.BasisSdk.Interactions;

if (seat.IsAvailable) seat.TrySeatLocalPlayer();
if (seat.IsLocalPlayerSeated) seat.SetOccupantYaw(90f);
seat.HipsLock = BasisSeatLockMode.UnlessTracked;
seat.LeftFootLock = BasisSeatLockMode.UnlessTracked;
seat.RightFootLock = BasisSeatLockMode.Free;
seat.OccupantOffsetLimit = 0.5f;
seat.SetOccupantOffset(new Vector3(0f, 0.1f, 0f));
seat.Pose = BasisSeatPose.KneesApart;
seat.SetHandTargets(leftGrip, rightGrip);
seat.LeftHandLock = BasisSeatLockMode.Locked;
seat.SetFootTargets(leftPedal, rightPedal);
seat.ClearLimbTargets();
seat.EjectLocalPlayer();",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.haptics.title",
                SummaryKey = "sdk.cilbox.api.haptics.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisHapticsShim", "Play") },
                Example =
@"using Basis.Shims;

// Buzzes the local player's controllers only. Strength 0..1, at most 1 s,
// 10 pulses a second per content. Avatars only reach the player wearing them.
// Returns false when nothing played, including when the player has UI Haptics off.
BasisHapticsShim.Play(this, BasisHapticHand.Right);
BasisHapticsShim.Play(this, BasisHapticHand.Both, 0.8f, 0.2f);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.controllerInput.title",
                SummaryKey = "sdk.cilbox.api.controllerInput.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisControllerInputShim", "GetButtonDown") },
                Example =
@"using Basis.Shims;

// Worlds only. Reads the same hand state that drives the player, so device overrides
// apply. Everything reads released while the menu is open or a pointer is over UI.
void Update()
{
    if (!BasisControllerInputShim.IsAvailable(BasisControllerHand.Right)) return; // desktop

    if (BasisControllerInputShim.GetButtonDown(BasisControllerHand.Right, BasisControllerButton.Trigger))
        Fire();

    float squeeze = BasisControllerInputShim.GetTrigger(BasisControllerHand.Left);
    Vector2 stick = BasisControllerInputShim.GetStick(BasisControllerHand.Left);
    bool gripping = BasisControllerInputShim.GetButton(BasisControllerHand.Left, BasisControllerButton.Grip);

    // The runtime's name for the button on the controller in use (""A Button"", ""Trigger"", ""Menu"").
    string fireLabel = BasisControllerInputShim.GetButtonName(BasisControllerHand.Right, BasisControllerButton.Trigger);
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.localInput.title",
                SummaryKey = "sdk.cilbox.api.localInput.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisLocalInputShim", "GetButtonDown") },
                Example =
@"using Basis.Shims;

// Props and avatars. Pass this: only the player who spawned the prop or wears the avatar
// is read, every other copy reads nothing. Same reads as the world controller and desktop
// shims, released while the menu is open or a pointer is over UI.
void Update()
{
    bool fire = BasisLocalInputShim.IsAvailable(this, BasisControllerHand.Right)
        ? BasisLocalInputShim.GetButtonDown(this, BasisControllerHand.Right, BasisControllerButton.Trigger)
        : BasisLocalInputShim.GetMouseButtonDown(this, 0);
    if (fire) Fire();

    Vector2 stick = BasisLocalInputShim.GetStick(this, BasisControllerHand.Left);
    Vector2 look = BasisLocalInputShim.GetMouseDelta(this);
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.inputRequest.title",
                SummaryKey = "sdk.cilbox.api.inputRequest.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisInputShim", "Request"), new CilboxApiRequirement("Basis.Shims.BasisInputRequest", "Target") },
                Example =
@"using Basis.Shims;
using UnityEngine.InputSystem;

// Ask once for the inputs you need. Basis polls each one once a frame for every script
// and only calls this script when one of them changed, so no Update is needed. In props
// and avatars only the player who spawned the prop or wears the avatar is read; everyone
// else gets a request that reads nothing.
BasisInputRequest input;
float[] values = new float[BasisInputShim.MaxSlots];
int jump, fire, stickX, stickY;

void Start()
{
    input = BasisInputShim.Request(this);
    jump = input.AddKey(Key.Space);
    fire = input.AddController(BasisControllerHand.Right, BasisControllerButton.Trigger);
    stickX = input.AddGamepad(BasisInputGamepadControl.LeftStickX);
    stickY = input.AddGamepad(BasisInputGamepadControl.LeftStickY);
    input.Target(values);
}

void OnInputChanged(int down, int up)
{
    if ((down & (1 << jump)) != 0) Jump();
    if ((down & (1 << fire)) != 0) Fire();
    Steer(values[stickX], values[stickY]);
}

void OnDestroy() { input.Release(); }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.settingsTab.title",
                SummaryKey = "sdk.cilbox.api.settingsTab.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisMenuShim", "AddSettingsTab"), new CilboxApiRequirement("Basis.Shims.BasisMenuPage", "AddToggle") },
                Example =
@"using Basis.Shims;

// Worlds, props the local player spawned, and the local player's own avatar.
// Null when refused. Removed with the script; keep values with BasisSaveShim.
// On an avatar, call it from BasisAvatarShim.OnAvatarReady when isOwner is true.
BasisMenuPage page;
BasisMenuItem laps;

void Start()
{
    page = BasisMenuShim.AddSettingsTab(this, ""Race Track"");
    if (page == null) return;
    page.AddHeader(""Race"");
    page.AddToggle(""Ghost car"", true, OnGhost);
    laps = page.AddSlider(""Laps"", 1, 10, 3, true, OnLaps);
    page.AddDropdown(""Weather"", new[] { ""Sun"", ""Rain"" }, 0, OnWeather);
    page.AddButton(""Reset race"", OnReset);
}

void OnGhost(bool on) { }
void OnLaps(float value) { }
void OnWeather(int index) { }
void OnReset() { laps.SetValue(3); }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.menuPanel.title",
                SummaryKey = "sdk.cilbox.api.menuPanel.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisMenuShim", "AddPanel"), new CilboxApiRequirement("Basis.Shims.BasisMenuPage", "AddTab") },
                Example =
@"using Basis.Shims;

// One menu button per content; AddTab adds another tab to the same panel.
// Open() only works within 5 s of the player pressing something in this content.
BasisMenuPage game;
BasisMenuItem score;

void Start()
{
    game = BasisMenuShim.AddPanel(this, ""Arcade"");
    if (game == null) return;
    score = game.AddLabel(""Score: 0"");
    game.AddButton(""New game"", OnNewGame);
    BasisMenuPage rules = game.AddTab(""Rules"");
    rules.AddLabel(""Hit every target before the timer runs out."");
}

void OnNewGame() { score.SetText(""Score: 0""); }
public void OnKioskPressed() { game.Open(); }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.scriptBus.title",
                SummaryKey = "sdk.cilbox.api.scriptBus.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisScriptBus", "Send"), new CilboxApiRequirement("Basis.Shims.BasisScriptBus", "Listen"), new CilboxApiRequirement("Basis.Shims.BasisScriptBus", "Tag"), new CilboxApiRequirement("Basis.Shims.BasisScriptTarget", "HasTag") },
                Example =
@"using Basis.Shims;

// Everything stays on this machine and arrives next frame. Sender is filled in
// by Basis, so it cannot be faked. Use BasisNetworkShim to reach other players.

// World: tags itself so props can tell what game it runs.
int blue;

void Start()
{
    BasisScriptBus.Tag(this, ""sport.football"");
    BasisScriptBus.Describe(this, ""goal"", ""Props send this when they score. Text is the team."");
    BasisScriptBus.Listen(this, ""goal"", BasisScriptBus.FromProps, OnGoal);
}

void OnGoal(BasisScriptMessage message)
{
    if (!message.Sender.HasTag(""ball"")) return;
    if (message.Text == ""blue"") blue++;
    Vector3 where = message.GetVector3(Vector3.zero);
    message.Reply(""counted"");
}

// Ball prop: values can be numbers, bools, vectors, colours, byte[] and arrays.
void Start()
{
    BasisScriptBus.Tag(this, ""ball"");
    BasisScriptBus.Describe(this, ""A football. Kick it into a goal."");
    BasisScriptBus.Publish(this, ""trail"", new byte[] { 1, 2, 3 });
    BasisScriptBus.Listen(this, ""goal"", BasisScriptBus.FromWorld, OnAnswer);
}

void Score(Vector3 where)
{
    BasisScriptTarget world = BasisScriptBus.World;
    if (world != null && world.HasTag(""sport.football"")) BasisScriptBus.Send(this, world, ""goal"", ""blue"", where);
}

void OnAnswer(BasisScriptMessage message) { }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAudio,
                TitleKey = "sdk.cilbox.api.audioRouting.title",
                SummaryKey = "sdk.cilbox.api.audioRouting.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisAudioRoutingShim", "Route") },
                Example =
@"using Basis.Shims;

// Sources present at load are already routed. Call this for ones you add or
// instantiate later, so the player's World / Props / Avatars volume applies.
AudioSource source = gameObject.AddComponent<AudioSource>();
BasisAudioRoutingShim.Route(this, source);

// Or route every source in this content at once.
int routed = BasisAudioRoutingShim.RouteAll(this);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAudio,
                TitleKey = "sdk.cilbox.api.steamAudio.title",
                SummaryKey = "sdk.cilbox.api.steamAudio.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisSteamAudioShim", "SetOcclusion") },
                Example =
@"using Basis.Shims;

// Works on audio sources in this content. Add spatializes one that has no Steam Audio yet.
AudioSource source = GetComponent<AudioSource>();
BasisSteamAudioShim.Add(this, source);
BasisSteamAudioShim.SetHrtf(this, source, true, true);
BasisSteamAudioShim.SetAirAbsorption(this, source, true);

// Occlusion and reflections need geometry. Worlds add it from readable meshes.
BasisSteamAudioShim.AddGeometry(this, wallMesh, 0.1f, 0.2f, 0.3f, 0.5f, 0.05f, 0.04f, 0.03f);
BasisSteamAudioShim.SetOcclusion(this, source, true);
BasisSteamAudioShim.SetTransmission(this, source, true, true, 2);

// False when this content has used its reflection sources.
BasisSteamAudioShim.SetReflections(this, source, true, 1f, false);

// 1 is clear, 0 is fully blocked.
float clear = BasisSteamAudioShim.GetOcclusion(this, source);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupAudio,
                TitleKey = "sdk.cilbox.api.remotePlayerAudio.title",
                SummaryKey = "sdk.cilbox.api.remotePlayerAudio.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisRemotePlayerAudioShim", "SetOcclusion") },
                Example =
@"using Basis.Shims;

// World scripts only. Changes how this client hears that player. Volume and mutes stay with the listener.
BasisRemotePlayerAudioShim.SetOcclusion(this, player, false);
BasisRemotePlayerAudioShim.SetReflections(this, player, true, 0.5f);

// Back to this listener's own Remote Audio settings. Also happens when the world unloads.
BasisRemotePlayerAudioShim.Clear(this, player);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupPlayers,
                TitleKey = "sdk.cilbox.api.languageEvent.title",
                SummaryKey = "sdk.cilbox.api.languageEvent.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisLanguageEventShim", "Rebind") },
                Example =
@"using Basis.Shims;

// Adding the event component is the opt-in. The callback is found by name on your
// own script, fires once on opt-in and again whenever the player changes language.
void Start()
{
    GetComponent<BasisLanguageEventShim>();
}

void OnLanguageChanged(string code)
{
    sign.text = code == ""ja"" ? ""ようこそ"" : ""Welcome"";
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.sharedRandom.title",
                SummaryKey = "sdk.cilbox.api.sharedRandom.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisSharedRandomShim", "Value") },
                Example =
@"using Basis.Shims;

// Same seed and index give the same number on every client, no message needed.
float roll = BasisSharedRandomShim.Value(42, round);
int card = BasisSharedRandomShim.RangeInt(42, round, 0, 52);

// Or let the server clock pick the index: everyone gets the same weather
// for each 5 minute window.
int weather = BasisSharedRandomShim.NowRangeInt(7, 300d, 0, 4);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.externalLink.title",
                SummaryKey = "sdk.cilbox.api.externalLink.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisExternalLinkShim", "Open") },
                Example =
@"using Basis.Shims;

// Call it from the player's own press, grab or click on this world or prop.
void OnWebsiteButtonPressed()
{
    BasisExternalLinkShim.Open(this, ""https://example.com/community"", result =>
    {
        if (result != BasisExternalLinkResult.Opened) addressLabel.text = ""example.com/community"";
    });
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupNetworking,
                TitleKey = "sdk.cilbox.api.connection.title",
                SummaryKey = "sdk.cilbox.api.connection.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisConnectionShim", "RequestConnect") },
                Example =
@"using Basis.Shims;

// Call these from the player's own press, grab or click on this world or prop.
// The player sees the request, and the address when moving, and has to accept.
void OnPortalPressed()
{
    BasisConnectionShim.RequestConnect(this, ""play.example.com"", 4296, null, result =>
    {
        if (result == BasisConnectionResult.Declined) sign.text = ""Maybe next time"";
    });
}

void OnLeavePressed()
{
    BasisConnectionShim.RequestDisconnect(this);
}

// Reading the connection needs no request: BasisStatsShim.IsConnected, or
// BasisNetworkConnection.LocalPlayerIsConnected and TryGetLocalPlayerID.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.permissionevents.title",
                SummaryKey = "sdk.cilbox.api.permissionevents.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisPermissionEventShim", "Rebind") },
                Example =
@"using Basis.Shims;

// Adding the component is the opt-in. The callback is found by name on your own
// script, and fires once on opt-in as well as on every later change, so there is
// nothing to subscribe to and nothing to poll.
void Start() { GetComponent<BasisPermissionEventShim>(); }

void OnLocalPermissionsChanged(bool isAdmin, bool isModerator)
{
    staffDoor.SetActive(isAdmin || isModerator);
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.jiggle.title",
                SummaryKey = "sdk.cilbox.api.jiggle.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisJiggleEventShim", "FindJiggleRig") },
                Example =
@"using Basis.Shims;

// Adding the component is the opt-in. The callbacks are found by name on your
// own script, so there is nothing to subscribe to.
void Start()
{
    var jiggle = GetComponent<BasisJiggleEventShim>();
    int rig = jiggle.FindJiggleRig(""Tail"");
}

void OnJiggleGrabStart(int rigIndex) { }
void OnJiggleGrabEnd(int rigIndex) { }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.contacts.title",
                SummaryKey = "sdk.cilbox.api.contacts.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisContactEventShim", "FindReceiver") },
                Example =
@"using Basis.Shims;

// Put Basis Contact Receivers on this object or its children. Adding the
// component is the opt-in; the callbacks are found by name on your script.
int boop;

void Start()
{
    var contacts = GetComponent<BasisContactEventShim>();
    boop = contacts.FindReceiver(""Nose"");
}

void OnContactEnter(int receiverIndex, int playerId) { }
void OnContactExit(int receiverIndex, int playerId) { }",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupInteraction,
                TitleKey = "sdk.cilbox.api.ui.title",
                SummaryKey = "sdk.cilbox.api.ui.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.UI.Button") },
                Example =
@"using UnityEngine.UI;
using TMPro;

void Start()
{
    button.onClick.AddListener(OnClick);
    label.text = ""Ready"";
}

void OnDestroy() { button.onClick.RemoveAllListeners(); }

void OnClick() { }",
            },

            // ---------------------------------------------------------- data
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.collections.title",
                SummaryKey = "sdk.cilbox.api.collections.summary",
                Requires = new[] { new CilboxApiRequirement("System.Collections.Generic.List`1") },
                Example =
@"using System.Collections.Generic;

var open = new List<int>();
var byName = new Dictionary<string, Transform>();
var seen = new HashSet<ushort>();

open.Add(3);
byName[""Door""] = doorTransform;",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.math.title",
                SummaryKey = "sdk.cilbox.api.math.summary",
                Requires = new[] { new CilboxApiRequirement("UnityEngine.Mathf") },
                Example =
@"float t = Mathf.Clamp01(elapsed / duration);
float eased = Mathf.SmoothStep(0f, 1f, t);
Vector3 point = Vector3.Lerp(a, b, eased);
Quaternion turn = Quaternion.Slerp(from, to, eased);
float angle = Vector3.Angle(transform.forward, toTarget);",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.binary.title",
                SummaryKey = "sdk.cilbox.api.binary.summary",
                Requires = new[] { new CilboxApiRequirement("System.IO.BinaryWriter") },
                Example =
@"using System.IO;

byte[] Pack(int id, float value)
{
    using (var stream = new MemoryStream())
    using (var writer = new BinaryWriter(stream))
    {
        writer.Write(id);
        writer.Write(value);
        return stream.ToArray();
    }
}

// BitConverter and Convert are also available, pinned to their conversion methods.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.download.title",
                SummaryKey = "sdk.cilbox.api.download.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.BasisImageDownloader") },
                Example =
@"using Basis;

// The URL is checked before any request goes out: scheme and literal-address
// gate, then a DNS check so a name pointing at a private address is caught, and
// redirects are refused so a later 302 cannot reach a host that never passed.
var downloader = new BasisImageDownloader();
downloader.DownloadImage(""https://example.com/sign.png"", result =>
{
    if (result.Success) material.mainTexture = result.Result;
    else Debug.LogWarning(result.Error);
});",
            },

            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.stringDownload.title",
                SummaryKey = "sdk.cilbox.api.stringDownload.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.BasisStringDownloader", "DownloadString") },
                Example =
@"using Basis;

// Same address checks as the image downloader, plus the URL trust prompt for
// hosts the player has not approved yet (declined => Error is ""User declined URL"").
var downloader = new BasisStringDownloader();
downloader.DownloadString(""https://example.github.io/questions.json"", result =>
{
    if (result.Success) LoadQuestions(result.Result);
    else Debug.LogWarning(result.Error);
});",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.webRequests.title",
                SummaryKey = "sdk.cilbox.api.webRequests.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisWebRequestShim", "Get"), new CilboxApiRequirement("Basis.Shims.BasisWebRequestShim", "Post") },
                Example =
@"using Basis.Shims;

// Pass this so Basis knows which content is asking. The player approves the
// script, then each site on first contact; until then you get NotAllowed or
// Declined and the rest of the script runs. Worlds and props only.
BasisWebRequestShim.GetText(this, ""https://api.example.com/scores"", (result, status, text) =>
{
    if (result == BasisWebResult.Ok) ShowScores(text);
});

string json = ""{\""score\"":42}"";
BasisWebRequestShim.PostText(this, ""https://api.example.com/scores"", json, BasisWebRequestShim.Json, (result, status, reply) => { });

// https on the default port, host names only, nothing on the local network.
// Redirects may only stay on the same host. 256 KB up, 4 MB down, 15 s,
// 4 at a time and 30 a minute per content. No cookies are kept.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.json.title",
                SummaryKey = "sdk.cilbox.api.json.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisJson", "Parse") },
                Example =
@"using Basis.Shims;

// Parsed on the host; the script only ever sees nodes and primitives.
BasisJsonNode root = BasisJson.Parse(text);
if (root == null) return;
string title = root.GetString(""title"", ""Untitled"");
BasisJsonNode questions = root.Get(""questions"");
int count = questions != null ? questions.Count : 0;
for (int i = 0; i < count; i++)
{
    BasisJsonNode question = questions.Get(i);
    string prompt = question.GetString(""q"", """");
    string[] answers = question.GetStringArray(""a"");
    int correct = question.GetInt(""correct"", 0);
}",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.saves.title",
                SummaryKey = "sdk.cilbox.api.saves.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisSaveShim", "Save"), new CilboxApiRequirement("Basis.Shims.BasisSaveShim", "Load") },
                Example =
@"using Basis.Shims;

// Pass this so Basis knows which content is asking. Until the player agrees,
// Save returns false and Load returns null, and the rest of the script runs.
bool saved = BasisSaveShim.Save(this, ""progress"", bytes);
byte[] loaded = BasisSaveShim.Load(this, ""progress"");
BasisSaveShim.Delete(this, ""progress"");

// Saves are filed under the Content ID. Name a store to share them, for
// example between a world and its props.
BasisSaveShim.Save(this, ""my-game"", ""progress"", bytes);

// 256 KB per slot, 32 slots and 1 MB per store, 8 writes a second.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupData,
                TitleKey = "sdk.cilbox.api.saveScopes.title",
                SummaryKey = "sdk.cilbox.api.saveScopes.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.BasisSaveShim", "Save"), new CilboxApiRequirement("Basis.Shims.BasisSaveShim", "LoadReadOnly"), new CilboxApiRequirement("Basis.Shims.BasisSaveScope") },
                Example =
@"using Basis.Shims;

// Protected: only this content can read or change it. A null store is the
// default store that BasisSaveShim.Save(this, slot, bytes) uses.
BasisSaveShim.Save(this, BasisSaveScope.Protected, ""settings"", ""volume"", bytes);
byte[] volume = BasisSaveShim.Load(this, BasisSaveScope.Protected, ""settings"", ""volume"");

// ReadOnly: any content can read it, only this content can change it.
BasisSaveShim.Save(this, BasisSaveScope.ReadOnly, null, ""badge"", bytes);

// Other content reads it with the Content ID you publish.
byte[] badge = BasisSaveShim.LoadReadOnly(this, partnerContentId, null, ""badge"");

// Shared: any content that names the store can read and change it.
BasisSaveShim.Save(this, BasisSaveScope.Shared, ""my-game"", ""progress"", bytes);

// Same limits as above. Reading another content's ReadOnly data does not
// count against this script's 4 stores; it may read 16 of them.",
            },
            // ---------------------------------------------------------- media
            new CilboxApiEntry
            {
                GroupKey = GroupMedia,
                TitleKey = "sdk.cilbox.api.mediaPlayer.title",
                SummaryKey = "sdk.cilbox.api.mediaPlayer.summary",
                Requires = new[] { new CilboxApiRequirement("BasisMediaPlayer", "get_OutputTexture") },
                Example =
@"// Read-only. There is no event, so poll it.
void Update()
{
    Texture frame = mediaPlayer.OutputTexture;
    if (frame != null && frame != lastFrame)
    {
        lastFrame = frame;
        Graphics.Blit(frame, target, cropMaterial);
    }
}

// Open, LoadUrl, Play, Pause, Seek and Stop are blocked, so a scene cannot
// step around the video URL trust prompt.",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupMedia,
                TitleKey = "sdk.cilbox.api.videoPlayer.title",
                SummaryKey = "sdk.cilbox.api.videoPlayer.summary",
                Requires = new[] { new CilboxApiRequirement("Basis.Shims.VideoPlayerShim") },
                Example =
@"using UnityEngine.Video;

// UnityEngine.Video.VideoPlayer is swapped for VideoPlayerShim, which adds the
// URL trust prompt. Write it as VideoPlayer.
var player = GetComponent<VideoPlayer>();
player.url = ""https://example.com/clip.mp4"";
player.Play();",
            },
            new CilboxApiEntry
            {
                GroupKey = GroupMedia,
                TitleKey = "sdk.cilbox.api.osc.title",
                SummaryKey = "sdk.cilbox.api.osc.summary",
                Requires = new[] { new CilboxApiRequirement("HVR.Basis.Comms.OSC.OscMessage") },
                Example =
@"using Basis.Shims;
using HVR.Basis.Comms.OSC;

// Needs a BasisOsc component on the same object.
const string Address = ""/avatar/parameters/test"";
BasisOsc osc;

void Start()
{
    osc = GetComponent<BasisOsc>();
    if (osc == null) return;

    // A bare name is resolved to the avatar parameter path; the out parameter
    // reports what it became.
    osc.Subscribe(Address, OnOsc, out string resolved);
}

void OnDestroy()
{
    if (osc != null) osc.Unsubscribe(Address, OnOsc);
}

void OnOsc(OscMessage message, OscData[] arguments)
{
    if (arguments.Length > 0 && arguments[0].Kind == OscDataKind.Float32)
    {
        float value = arguments[0].FloatValue;
    }
}",
            },
        };

        /// <summary>The rules that are not discoverable from a whitelist, and cost the most to learn.</summary>
        public static readonly List<CilboxApiNote> Notes = new List<CilboxApiNote>
        {
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.noLateUpdate.title",
                BodyKey = "sdk.cilbox.note.noLateUpdate.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.firstOnEnable.title",
                BodyKey = "sdk.cilbox.note.firstOnEnable.body",
                Example =
@"// Wrong — the first OnEnable fires before Start marks the proxy set up, so it
// is dropped and this subscription never happens on the first activation.
void OnEnable() { manager.Register(this); }

// Right.
void Start() { manager.Register(this); }
void OnDestroy() { manager.Unregister(this); }",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.noNetworkBehaviour.title",
                BodyKey = "sdk.cilbox.note.noNetworkBehaviour.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.delegateUnsubscribe.title",
                BodyKey = "sdk.cilbox.note.delegateUnsubscribe.body",
                Example =
@"// Every method-as-delegate makes a fresh host wrapper, so -= cannot find the
// one that was added. For a publisher that outlives the script, poll instead.
void Update()
{
    if (source.Value != lastValue)
    {
        lastValue = source.Value;
        OnValueChanged(lastValue);
    }
}",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.defaultAllow.title",
                BodyKey = "sdk.cilbox.note.defaultAllow.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.paramTypes.title",
                BodyKey = "sdk.cilbox.note.paramTypes.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.getComponentSpelling.title",
                BodyKey = "sdk.cilbox.note.getComponentSpelling.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.contentPolice.title",
                BodyKey = "sdk.cilbox.note.contentPolice.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.constFields.title",
                BodyKey = "sdk.cilbox.note.constFields.body",
            },
            new CilboxApiNote
            {
                TitleKey = "sdk.cilbox.note.remoteTick.title",
                BodyKey = "sdk.cilbox.note.remoteTick.body",
            },
        };
    }
}
#endif
