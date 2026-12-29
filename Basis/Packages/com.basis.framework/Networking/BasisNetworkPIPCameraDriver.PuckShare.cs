using Basis.Network.Core;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Networking;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Camera follow-puck sharing. The owner opts in (Local / Shared on the camera panel); remote copies of a
/// shared puck get a pickup, and while one is held the grabber streams its pose to the owner, whose camera
/// follows it as if the owner held the puck. The owner keeps streaming its own pose, so everyone else sees it move.
/// </summary>
public static partial class BasisNetworkPIPCameraDriver
{
    /// <summary>A remote grab lapses when no Move has arrived for this long.</summary>
    public const float RemoteGrabTimeout = 0.5f;
    private const float PuckMoveInterval = 1f / 30f;

    // Owner side.
    private static bool localPuckShared, localPuckSharedSent, hasRemoteGrab;
    private static ushort remoteGrabberId;
    private static Vector3 remoteGrabPosition;
    private static Quaternion remoteGrabRotation = Quaternion.identity;
    private static float remoteGrabLastTime;
    private static NetDataWriter puckWriter;

    // Grabber side.
    private static readonly HashSet<ushort> sharedPuckOwners = new();
    private static readonly Dictionary<ushort, BasisPickupInteractable> sharedPuckPickups = new();
    private static readonly Dictionary<ushort, float> lastPuckMoveSendTime = new();

    /// <summary>Whether the local camera currently lets others grab its puck.</summary>
    public static bool LocalPuckShared => localPuckShared;

    /// <summary>True when the remote player's camera puck is shared with us.</summary>
    public static bool IsRemotePuckShared(ushort playerId) => sharedPuckOwners.Contains(playerId);

    /// <summary>
    /// Sets whether the local camera's puck can be grabbed by others. Pass true only while the puck exists,
    /// so a remote player never holds a puck that drives nothing. Sends only on change unless <paramref name="force"/>.
    /// </summary>
    public static void SetLocalPuckShared(bool shared, bool force = false)
    {
        if (!shared)
        {
            hasRemoteGrab = false;
        }
        if (localPuckShared == shared && localPuckSharedSent && !force)
        {
            return;
        }
        localPuckShared = shared;
        if (!CanSend())
        {
            localPuckSharedSent = false;
            return;
        }
        localPuckSharedSent = true;
        NetDataWriter writer = puckWriter ??= new NetDataWriter(true, 40);
        writer.Reset();
        writer.Put(BasisNetworkCommons.EventType_CameraPuckShare);
        writer.Put(BasisNetworkCommons.CameraPuckShareOp_Shared);
        writer.Put(shared ? (byte)1 : (byte)0);
        BasisNetworkConnection.LocalPlayerPeer.Send(writer, BasisNetworkCommons.EventsChannel, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>The pose a remote player is holding the local puck at, while a grab is live.</summary>
    public static bool TryGetRemotePuckGrab(out Vector3 position, out Quaternion rotation, out ushort grabberId)
    {
        if (hasRemoteGrab && (!localPuckShared || Time.unscaledTime - remoteGrabLastTime > RemoteGrabTimeout))
        {
            hasRemoteGrab = false;
        }
        position = remoteGrabPosition;
        rotation = remoteGrabRotation;
        grabberId = remoteGrabberId;
        return hasRemoteGrab;
    }

    /// <summary>Drops any remote grab of the local puck, e.g. when the owner takes hold of it.</summary>
    public static void ClearRemotePuckGrab() => hasRemoteGrab = false;

    /// <summary>Main-thread entry for a received EventType_CameraPuckShare message.</summary>
    public static void OnRemotePuckShare(byte op, ushort senderId, Vector3 position, Quaternion rotation, bool shared)
    {
        switch (op)
        {
            case BasisNetworkCommons.CameraPuckShareOp_Shared:
                if (shared)
                {
                    sharedPuckOwners.Add(senderId);
                }
                else
                {
                    sharedPuckOwners.Remove(senderId);
                }
                if (initialized)
                {
                    pipHandle.Complete();
                    RefreshSharedPuck(senderId);
                }
                break;
            case BasisNetworkCommons.CameraPuckShareOp_Move:
                if (!localPuckShared || !IsFinite(position) || !IsFinite(rotation))
                {
                    return;
                }
                if (TryGetRemotePuckGrab(out _, out _, out ushort current) && current != senderId)
                {
                    return;
                }
                hasRemoteGrab = true;
                remoteGrabberId = senderId;
                remoteGrabPosition = position;
                remoteGrabRotation = Quaternion.Normalize(rotation);
                remoteGrabLastTime = Time.unscaledTime;
                break;
            case BasisNetworkCommons.CameraPuckShareOp_Release:
                if (hasRemoteGrab && remoteGrabberId == senderId)
                {
                    hasRemoteGrab = false;
                }
                break;
        }
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    private static bool IsFinite(Quaternion q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w) && (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w) > 1e-6f;

    /// <summary>Adds or removes the pickup on a remote puck to match its owner's sharing. Jobs must be complete.</summary>
    private static void RefreshSharedPuck(ushort playerId)
    {
        if (!pipInstances.TryGetValue(playerId, out GameObject instance) || instance == null)
        {
            return;
        }
        bool want = sharedPuckOwners.Contains(playerId);
        bool has = sharedPuckPickups.TryGetValue(playerId, out BasisPickupInteractable pickup) && pickup != null;
        if (want == has)
        {
            return;
        }
        if (want)
        {
            BoxCollider box = instance.AddComponent<BoxCollider>();
            if (TryGetLocalBounds(instance, out Bounds local))
            {
                box.center = local.center;
                box.size = Vector3.Max(local.size, Vector3.one * 0.05f);
            }
            BasisRemoteCameraPuckPickup puck = instance.AddComponent<BasisRemoteCameraPuckPickup>();
            pickup = puck;
            pickup.KinematicWhileInteracting = false;
            pickup.enableScaleWithGesture = false;
            pickup.OnInteractStartEvent.AddListener(_ =>
            {
                puck.RestartSmoothing();
                SetPuckHeld(playerId, true);
            });
            pickup.OnInteractEndEvent.AddListener(_ => SetPuckHeld(playerId, false));
            sharedPuckPickups[playerId] = pickup;
            return;
        }
        RemoveSharedPuckPickup(playerId);
    }

    private static void RemoveSharedPuckPickup(ushort playerId)
    {
        if (sharedPuckPickups.Remove(playerId, out BasisPickupInteractable pickup) && pickup != null)
        {
            pickup.Drop();
            if (pickup.TryGetComponent(out BoxCollider box))
            {
                Object.Destroy(box);
            }
            Object.Destroy(pickup);
        }
        SetPuckHeld(playerId, false);
    }

    private static void SetPuckHeld(ushort playerId, bool held)
    {
        if (!initialized || !playerIdToIndex.TryGetValue(playerId, out int index))
        {
            if (!held)
            {
                lastPuckMoveSendTime.Remove(playerId);
            }
            return;
        }
        pipHandle.Complete();
        if (heldFlags[index] == held)
        {
            return;
        }
        heldFlags[index] = held;
        if (held)
        {
            lastPuckMoveSendTime[playerId] = float.NegativeInfinity;
            return;
        }
        lastPuckMoveSendTime.Remove(playerId);
        if (pipInstances.TryGetValue(playerId, out GameObject instance) && instance != null)
        {
            instance.transform.GetPositionAndRotation(out Vector3 pos, out Quaternion rot);
            currentPositions[index] = pos;
            currentRotations[index] = rot;
        }
        SendPuckRelease(playerId);
    }

    /// <summary>
    /// Runs in Simulate with jobs complete: held pucks are left where the hand put them (the apply job skips
    /// them), their nameplate follows, and their pose goes to the owner.
    /// </summary>
    private static void TickHeldPucks()
    {
        if (lastPuckMoveSendTime.Count == 0)
        {
            return;
        }
        float now = Time.unscaledTime;
        for (int i = 0; i < denseToPlayerId.Count; i++)
        {
            if (!heldFlags[i])
            {
                continue;
            }
            ushort playerId = denseToPlayerId[i];
            if (!pipInstances.TryGetValue(playerId, out GameObject instance) || instance == null)
            {
                continue;
            }
            instance.transform.GetPositionAndRotation(out Vector3 pos, out Quaternion rot);
            currentPositions[i] = pos;
            currentRotations[i] = rot;
            if (lastPuckMoveSendTime.TryGetValue(playerId, out float last) && now - last < PuckMoveInterval)
            {
                continue;
            }
            lastPuckMoveSendTime[playerId] = now;
            SendPuckMove(playerId, pos, rot);
        }
    }

    private static void SendPuckMove(ushort ownerId, Vector3 pos, Quaternion rot)
    {
        if (!CanSend())
        {
            return;
        }
        NetDataWriter writer = puckWriter ??= new NetDataWriter(true, 40);
        writer.Reset();
        writer.Put(BasisNetworkCommons.EventType_CameraPuckShare);
        writer.Put(BasisNetworkCommons.CameraPuckShareOp_Move);
        writer.Put(ownerId);
        writer.Put(pos.x);
        writer.Put(pos.y);
        writer.Put(pos.z);
        writer.Put(rot.x);
        writer.Put(rot.y);
        writer.Put(rot.z);
        writer.Put(rot.w);
        BasisNetworkConnection.LocalPlayerPeer.Send(writer, BasisNetworkCommons.EventsChannel, DeliveryMethod.Sequenced);
    }

    private static void SendPuckRelease(ushort ownerId)
    {
        if (!CanSend())
        {
            return;
        }
        NetDataWriter writer = puckWriter ??= new NetDataWriter(true, 40);
        writer.Reset();
        writer.Put(BasisNetworkCommons.EventType_CameraPuckShare);
        writer.Put(BasisNetworkCommons.CameraPuckShareOp_Release);
        writer.Put(ownerId);
        BasisNetworkConnection.LocalPlayerPeer.Send(writer, BasisNetworkCommons.EventsChannel, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Called as a remote PIP goes away; keeps the owner's sharing flag unless <paramref name="forgetShared"/>.</summary>
    private static void ForgetSharedPuck(ushort playerId, bool forgetShared)
    {
        sharedPuckPickups.Remove(playerId);
        lastPuckMoveSendTime.Remove(playerId);
        if (forgetShared)
        {
            sharedPuckOwners.Remove(playerId);
        }
        if (hasRemoteGrab && remoteGrabberId == playerId && forgetShared)
        {
            hasRemoteGrab = false;
        }
    }

    private static void ResetPuckShare()
    {
        sharedPuckOwners.Clear();
        sharedPuckPickups.Clear();
        lastPuckMoveSendTime.Clear();
        hasRemoteGrab = false;
        localPuckSharedSent = false;
    }

    private static bool TryGetLocalBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        Matrix4x4 toLocal = root.transform.worldToLocalMatrix;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null)
            {
                continue;
            }
            Bounds mesh = filter.sharedMesh.bounds;
            Matrix4x4 m = toLocal * filter.transform.localToWorldMatrix;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any)
                {
                    bounds = new Bounds(p, Vector3.zero);
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(p);
                }
            }
        }
        return any;
    }
}
