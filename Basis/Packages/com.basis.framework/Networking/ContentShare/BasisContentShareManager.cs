using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Network.Core;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Windows;
using static SerializableBasis;

/// <summary>
/// Client-side manager for content share spheres.
/// Handles sending/receiving content share messages and managing sphere GameObjects.
/// Handles sending/receiving content share messages and managing sphere GameObjects.
/// </summary>
[AutoStaticsCleanup]
public static partial class BasisContentShareManager
{
    /// <summary>
    /// All active content share spheres keyed by SphereNetID.
    /// </summary>
    public static ConcurrentDictionary<string, BasisContentSphere> ActiveSpheres = new ConcurrentDictionary<string, BasisContentSphere>();

    /// <summary>
    /// Fired when a new content sphere is created (for UI hooks).
    /// </summary>
    public static Action<BasisContentSphere> OnSphereCreated;

    /// <summary>
    /// Fired when a content sphere is removed.
    /// </summary>
    public static Action<string> OnSphereRemoved;
    /// <summary>
    /// Shows what is shared: its picture, its text, its value, or the icon of its kind.
    /// </summary>
    public static string ShareCard = "Packages/com.basis.sdk/Prefabs/ShareCard.prefab";
    public static string PortalOrb = "Packages/com.basis.sdk/Prefabs/WorldOrb.prefab";
    private const float OrbRadius = 0.33f;
    private const float CardGap = 0.03f;
    /// <summary>Half the room of a card, which floats just high enough for what it does while it waits.</summary>
    private static readonly Vector3 CardRoom = new Vector3(0.26f, BasisShareCardMotion.ReachesDown + CardGap, 0.26f);
    /// <summary>
    /// Drops a content share sphere in front of the local player.
    /// </summary>
    public static async void DropContentSphere(string contentURL, string unlockPassword, ContentShareType contentType)
    {
        if (string.IsNullOrEmpty(contentURL) || string.IsNullOrEmpty(unlockPassword))
        {
            BasisDebug.LogError("Invalid content URL or password for content share.", BasisDebug.LogTag.Networking);
            return;
        }
        await PlaceAndDrop(contentURL, unlockPassword, contentType);
    }

    /// <summary>
    /// Drops a content share sphere using an existing BasisLoadableBundle.
    /// </summary>
    public static void DropContentSphere(BasisLoadableBundle bundle, ContentShareType contentType)
    {
        DropContentSphere(
            bundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation,
            bundle.UnlockPassword,
            contentType
        );
    }

    /// <summary>
    /// Drops a Server-typed share orb in front of the local player using the
    /// same placement flow as avatar/prop/world drops. The orb's ContentURL
    /// carries the connection string (<c>address[:port][#password]</c>);
    /// UnlockPassword is intentionally blank — the URL contains everything
    /// receivers need to add the entry to their saved server list.
    /// </summary>
    public static async void ShareServerConnection(string connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
        {
            BasisDebug.LogError("Cannot share an empty server connection string.", BasisDebug.LogTag.Networking);
            return;
        }
        await PlaceAndDrop(connectionString, string.Empty, ContentShareType.Server);
    }

    public static async void DropPortal(string connectionString, int lifetimeSeconds, ContentSharePortal.Style style = ContentSharePortal.Style.Orb)
    {
        if (string.IsNullOrWhiteSpace(connectionString) || connectionString.Length > ContentSharePayload.MaxTextLength)
        {
            BasisDebug.LogError("Cannot drop a portal without a destination.", BasisDebug.LogTag.Networking);
            return;
        }
        if (!BasisNetworkModeration.LocalPlayerHasNode(BasisPermissions.PermNodes.ContentSharePortal))
        {
            BasisDebug.LogWarning("Cannot drop a portal: missing the portal permission on this server.", BasisDebug.LogTag.Networking);
            return;
        }
        await PlaceAndDrop(connectionString, ContentSharePortal.WriteLifetime(lifetimeSeconds, style), ContentShareType.Portal);
    }

    /// <summary>
    /// Drops a share whose payload travels inside the message rather than being fetched: the
    /// caller hands over the content itself, already serialised. Refused when no package in this
    /// build owns the type, so a share cannot be dropped that nobody here could have made.
    /// </summary>
    public static async void ShareInlinePayload(string payload, ContentShareType contentType)
    {
        if (!ContentSharePayload.IsPayloadType(contentType))
        {
            BasisDebug.LogError($"Content share type {contentType} does not carry an inline payload.", BasisDebug.LogTag.Networking);
            return;
        }
        if (!BasisContentSharePayloadRegistry.IsHandled(contentType))
        {
            BasisDebug.LogError($"No handler is registered for content share type {contentType}.", BasisDebug.LogTag.Networking);
            return;
        }
        if (contentType == ContentShareType.Folder) payload = BasisContentShareFolder.ForShare(payload);
        if (string.IsNullOrEmpty(payload) || payload.Length > ContentSharePayload.MaxLengthFor(contentType))
        {
            BasisDebug.LogError($"Content share payload is {payload?.Length ?? -1} characters; the ceiling is {ContentSharePayload.MaxLengthFor(contentType)}.", BasisDebug.LogTag.Networking);
            return;
        }

        await PlaceAndDrop(payload, string.Empty, contentType);
    }

    /// <summary>
    /// The half every share has in common: let the player put the orb somewhere, then tell the
    /// server about it. A cancelled placement drops nothing.
    /// </summary>
    private static async Task PlaceAndDrop(string contentURL, string unlockPassword, ContentShareType contentType)
    {
        BasisDeviceManagement deviceInstance = BasisDeviceManagement.Instance;
        if (!deviceInstance.FindDevice(out BasisInput input, BasisDominantHand.DominantRole) &&
            !deviceInstance.FindDevice(out input, BasisDominantHand.NonDominantRole) &&
            !deviceInstance.FindDevice(out input, BasisBoneTrackedRole.CenterEye))
        {
            BasisDebug.LogError($"Content share ({contentType}) failed: no suitable device found (LeftHand/RightHand/CenterEye).");
            return;
        }
        BasisMainMenu.Close();

        (Vector3 spawnPos, Quaternion spawnRot, Vector3 spawnScale) placementResult;
        try
        {
            placementResult = await PlacementManager.BeginPlacement(input, contentType == ContentShareType.Portal ? Vector3.one * OrbRadius : CardRoom, Vector3.zero, false);
        }
        catch (TaskCanceledException)
        {
            BasisDebug.Log("Placement was cancelled by the user or UI.");
            return;
        }
        catch (Exception ex)
        {
            BasisDebug.LogError(ex);
            return;
        }
        Vector3 finalPos = contentType == ContentShareType.Portal ? placementResult.spawnPos : ClearOfGround(placementResult.spawnPos);

        ContentShareMessage msg = new ContentShareMessage
        {
            SphereNetID = BasisGenerateUniqueID.GenerateUniqueID(),
            ContentURL = contentURL,
            UnlockPassword = ContentShareFolder.IsItemType(contentType) ? BasisContentKeyClient.Share(contentURL, string.Empty, contentURL, unlockPassword) : unlockPassword,
            ContentType = contentType,
            PositionX = finalPos.x,
            PositionY = finalPos.y,
            PositionZ = finalPos.z,
        };

        NetDataWriter writer = new NetDataWriter();
        writer.Put(BasisNetworkCommons.ContentShareSub_Drop);
        msg.Serialize(writer);

        BasisDebug.Log($"Dropping content sphere: {msg.SphereNetID} type={contentType}", BasisDebug.LogTag.Networking);

        BasisNetworkConnection.LocalPlayerPeer?.Send(
            writer,
            BasisNetworkCommons.ContentShareChannel,
            DeliveryMethod.ReliableOrdered
        );
    }

    /// <summary>A card stands upright and turns to everyone, so on a slope it has to clear the ground all around it.</summary>
    private static Vector3 ClearOfGround(Vector3 placed)
    {
        const int around = 8;
        float height = placed.y;
        for (int i = 0; i < around; i++)
        {
            Vector3 side = Quaternion.Euler(0f, 360f * i / around, 0f) * Vector3.forward * BasisShareCardMotion.ReachesAside;
            if (Physics.Raycast(placed + side, Vector3.down, out RaycastHit ground, CardRoom.y, BasisPlayerInteract.Mask, QueryTriggerInteraction.Ignore)) height = Mathf.Max(height, ground.point.y + CardRoom.y);
        }
        return new Vector3(placed.x, height, placed.z);
    }

    /// <summary>
    /// Request removal of a content share sphere.
    /// </summary>
    public static void RequestRemoveSphere(string sphereNetID)
    {
        if (string.IsNullOrEmpty(sphereNetID))
        {
            BasisDebug.LogError("Invalid sphere ID for cleanup.", BasisDebug.LogTag.Networking);
            return;
        }

        ContentShareCleanupMessage msg = new ContentShareCleanupMessage
        {
            SphereNetID = sphereNetID
        };

        NetDataWriter writer = new NetDataWriter();
        writer.Put(BasisNetworkCommons.ContentShareSub_Cleanup);
        msg.Serialize(writer);

        if (BasisNetworkConnection.LocalPlayerPeer == null)
        {
            BasisDebug.LogWarning($"Content sphere removal requested while disconnected: {sphereNetID}", BasisDebug.LogTag.Networking);
            return;
        }
        BasisDebug.Log($"Requesting content sphere removal: {sphereNetID}", BasisDebug.LogTag.Networking);
        BasisNetworkConnection.LocalPlayerPeer.Send(
            writer,
            BasisNetworkCommons.ContentShareChannel,
            DeliveryMethod.ReliableOrdered
        );
    }

    /// <summary>
    /// Called when a content share message is received from the server.
    /// Creates the sphere locally.
    /// </summary>
    public static void HandleContentShareMessage(NetPacketReader reader)
    {
        ServerContentShareMessage serverMsg = new ServerContentShareMessage();
        serverMsg.Deserialize(reader);

        CreateSphere(serverMsg);
    }

    /// <summary>
    /// Called when a content share cleanup message is received from the server.
    /// Removes the sphere locally.
    /// </summary>
    public static void HandleContentShareCleanup(NetPacketReader reader)
    {
        ServerContentShareCleanupMessage serverMsg = new ServerContentShareCleanupMessage();
        serverMsg.Deserialize(reader);

        RemoveSphere(serverMsg.contentShareCleanupMessage.SphereNetID);
    }
    private static readonly HashSet<string> PendingSpheres = new HashSet<string>();

    /// <summary>
    /// Creates a content sphere GameObject in the world.
    /// </summary>
    private static async void CreateSphere(ServerContentShareMessage serverMsg)
    {
        ContentShareMessage msg = serverMsg.contentShareMessage;

        if (ActiveSpheres.ContainsKey(msg.SphereNetID) || !PendingSpheres.Add(msg.SphereNetID))
        {
            BasisDebug.LogWarning($"Content sphere already exists locally: {msg.SphereNetID}");
            return;
        }

        Vector3 position = new Vector3(msg.PositionX, msg.PositionY, msg.PositionZ);
        string orbKey = null;
        switch (serverMsg.contentShareMessage.ContentType)
        {
            case ContentShareType.Avatar:
            case ContentShareType.Prop:
            case ContentShareType.World:
            case ContentShareType.Server:
                orbKey = ShareCard;
                break;
            case ContentShareType.Portal:
                orbKey = PortalOrb;
                break;
            default:
                if (ContentSharePayload.IsPayloadType(serverMsg.contentShareMessage.ContentType))
                {
                    orbKey = ShareCard;
                }
                break;
        }
        if (string.IsNullOrEmpty(orbKey))
        {
            PendingSpheres.Remove(msg.SphereNetID);
            return;
        }
        GameObject InSceneOrb;
        try
        {
            InSceneOrb = await Addressables.InstantiateAsync(orbKey, position, Quaternion.identity, BasisDeviceManagement.Instance.transform).Task;
        }
        catch (System.Exception ex)
        {
            PendingSpheres.Remove(msg.SphereNetID);
            BasisDebug.LogError($"Content sphere instantiate failed: {msg.SphereNetID} {ex}");
            return;
        }
        if (!PendingSpheres.Remove(msg.SphereNetID))
        {
            if (InSceneOrb != null)
            {
                Addressables.ReleaseInstance(InSceneOrb);
            }
            return;
        }
        if (InSceneOrb == null)
        {
            return;
        }
        InSceneOrb.transform.position = position;
        // Add the content sphere component
        if (InSceneOrb.TryGetComponent<BasisContentSphere>(out BasisContentSphere Sphere))
        {
            Sphere.Initialize(
                msg.SphereNetID,
                msg.ContentType == ContentShareType.Folder ? BasisContentShareFolder.FromSharer(msg.ContentURL, serverMsg.playerIdMessage.playerID) : msg.ContentURL,
                ContentShareFolder.IsItemType(msg.ContentType) ? BasisContentKeyClient.Tagged(msg.UnlockPassword, serverMsg.playerIdMessage.playerID) : msg.UnlockPassword,
                msg.ContentType,
                serverMsg.playerIdMessage.playerID,
                serverMsg.SharerUUID,
                serverMsg.SharerDisplayName,
                serverMsg.SharerProtected
            );
            if (ActiveSpheres.TryAdd(msg.SphereNetID, Sphere))
            {
                BasisDebug.Log($"Content sphere created: {msg.SphereNetID} type={msg.ContentType}", BasisDebug.LogTag.Networking);
                OnSphereCreated?.Invoke(Sphere);

                string sphereId = msg.SphereNetID;
                string shareDetail = string.Empty;
                if ((msg.ContentType == ContentShareType.Server || msg.ContentType == ContentShareType.Portal) && !string.IsNullOrEmpty(msg.ContentURL))
                {
                    int passwordSeparator = msg.ContentURL.IndexOf('#');
                    shareDetail = passwordSeparator >= 0 ? msg.ContentURL.Substring(0, passwordSeparator) : msg.ContentURL;
                }
                else if (ContentSharePayload.IsPayloadType(msg.ContentType))
                {
                    shareDetail = BasisContentSharePayloadRegistry.Describe(msg.ContentType, msg.ContentURL) ?? string.Empty;
                }
                BasisShareableRegistry.Register(new BasisShareableEntry
                {
                    Id = sphereId,
                    Kind = ToShareableKind(msg.ContentType),
                    // From the sharer's client; the Library renders it as rich text.
                    Title = BasisContentShareText.Plain(shareDetail),
                    SharerName = Sphere.CreatorSafeDisplayName,
                    Protected = serverMsg.SharerProtected,
                    Actions = RemoveActions(sphereId, Sphere),
                });
                BasisNetworkModeration.OnGlobalContentRemovalLockedChanged -= RefreshRemoveActions;
                BasisNetworkModeration.OnGlobalContentRemovalLockedChanged += RefreshRemoveActions;
            }
        }
    }

    public static bool CanLocalPlayerRemove(ushort sharerId, bool sharerProtected)
    {
        if (BasisNetworkModeration.LocalPlayerHasNode(BasisPermissions.PermNodes.protection)) return true;
        if (BasisNetworkConnection.TryGetLocalPlayerID(out ushort localId) && localId == sharerId) return true;
        return !sharerProtected && !BasisNetworkModeration.GlobalContentRemovalLocked;
    }

    public static bool IsLocalSharer(ushort localId, string localUuid, ushort sharerId, string sharerUuid) => localId == sharerId && string.Equals(localUuid, sharerUuid, StringComparison.Ordinal);

    private static List<BasisShareableAction> RemoveActions(string sphereId, BasisContentSphere sphere)
    {
        List<BasisShareableAction> actions = new List<BasisShareableAction>();
        if (sphere != null && sphere.CanLocalPlayerRemove)
        {
            actions.Add(new BasisShareableAction
            {
                Style = BasisShareableActionStyle.Destructive,
                Invoke = () => RequestRemoveSphere(sphereId),
            });
        }
        return actions;
    }

    private static void RefreshRemoveActions(bool locked)
    {
        foreach (KeyValuePair<string, BasisContentSphere> kvp in ActiveSpheres)
        {
            BasisShareableRegistry.SetActions(kvp.Key, RemoveActions(kvp.Key, kvp.Value));
        }
    }

    /// <summary>
    /// Removes a content sphere from the world.
    /// </summary>
    private static void RemoveSphere(string sphereNetID)
    {
        PendingSpheres.Remove(sphereNetID);
        if (!ActiveSpheres.TryRemove(sphereNetID, out BasisContentSphere sphere))
        {
            BasisDebug.Log($"Content sphere cleanup for a sphere not present locally: {sphereNetID}", BasisDebug.LogTag.Networking);
            return;
        }
        if (sphere != null) sphere.Leave();
        BasisDebug.Log($"Content sphere removed: {sphereNetID}", BasisDebug.LogTag.Networking);
        OnSphereRemoved?.Invoke(sphereNetID);
        BasisShareableRegistry.Unregister(sphereNetID);
    }

    internal static void ReleaseOrb(BasisContentSphere sphere)
    {
        if (sphere == null || sphere.gameObject == null)
        {
            return;
        }
        GameObject orb = sphere.gameObject;
        if (!Addressables.ReleaseInstance(orb))
        {
            BasisDebug.LogWarning($"Content sphere {sphere.SphereNetID} was not an addressable instance; destroying it directly.", BasisDebug.LogTag.Networking);
            GameObject.Destroy(orb);
        }
    }

    /// <summary>
    /// Cleans up all spheres (called on disconnect).
    /// </summary>
    public static void Reset()
    {
        foreach (var kvp in ActiveSpheres)
        {
            ReleaseOrb(kvp.Value);
            BasisShareableRegistry.Unregister(kvp.Key);
        }
        ActiveSpheres.Clear();
        PendingSpheres.Clear();
    }

    internal static BasisShareableKind ToShareableKind(ContentShareType type)
    {
        switch (type)
        {
            case ContentShareType.Avatar: return BasisShareableKind.Avatar;
            case ContentShareType.Prop: return BasisShareableKind.Prop;
            case ContentShareType.World: return BasisShareableKind.World;
            case ContentShareType.Server:
            case ContentShareType.Portal: return BasisShareableKind.Server;
            default:
                return BasisContentSharePayloadRegistry.TryGet(type, out BasisContentSharePayloadKind kind)
                    ? kind.ShareableKind
                    : BasisShareableKind.Other;
        }
    }
}
