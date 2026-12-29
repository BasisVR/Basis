using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking.NetworkedAvatar;
using UnityEngine;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// Displays join/leave notifications below the microphone icon on the player's HUD. BasisJoinLeaveLook draws them.
    /// Parented under BasisLocalCameraDriver.ParentOfUI for VR and desktop.
    ///
    /// Fully static – driven by BasisEventDriver.LateUpdate via Simulate().
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisJoinLeaveNotification
    {
        public static float MessageDuration = 5f;
        public static int MaxMessages = 5;
        public static Vector3 LocalPosition = new Vector3(0f, -4f, 0f);

        private static Transform root;
        private static BasisJoinLeaveLook look;
        private static bool initialized;
        private static int hudLayer;

        public static void Create()
        {
            if (initialized || !Basis.Scripts.Common.BasisAppConfig.Feature(Basis.Scripts.Common.BasisAppConfig.JoinLeaveMessages))
            {
                return;
            }

            hudLayer = Mathf.Max(0, LayerMask.NameToLayer("OverlayUI"));
            GameObject go = new GameObject("BasisJoinLeaveNotification");
            go.layer = hudLayer;
            Object.DontDestroyOnLoad(go);
            root = go.transform;
            initialized = true;

            BasisNetworkPlayer.OnRemotePlayerJoined += OnRemotePlayerJoined;
            BasisNetworkPlayer.OnRemotePlayerLeft += OnRemotePlayerLeft;

            if (BasisLocalCameraDriver.HasInstance)
            {
                AttachToCamera();
            }
            BasisLocalCameraDriver.InstanceExists += AttachToCamera;
        }

        public static void Shutdown()
        {
            if (!initialized)
            {
                return;
            }

            BasisNetworkPlayer.OnRemotePlayerJoined -= OnRemotePlayerJoined;
            BasisNetworkPlayer.OnRemotePlayerLeft -= OnRemotePlayerLeft;
            BasisLocalCameraDriver.InstanceExists -= AttachToCamera;

            look?.Release();
            look = null;

            if (root != null)
            {
                Object.Destroy(root.gameObject);
                root = null;
            }
            initialized = false;
        }

        /// <summary>
        /// Per-frame update driven by BasisEventDriver.LateUpdate.
        /// </summary>
        public static void Simulate(double now)
        {
            if (!initialized)
            {
                return;
            }
            look?.Simulate(now);
        }

        private static void AttachToCamera()
        {
            if (root == null || BasisLocalCameraDriver.Instance == null)
            {
                return;
            }

            root.SetParent(BasisLocalCameraDriver.Instance.ParentOfUI, false);
            root.SetLocalPositionAndRotation(LocalPosition, Quaternion.identity);
            root.localScale = Vector3.one;
        }

        private static void OnRemotePlayerJoined(BasisNetworkPlayer networkPlayer, BasisRemotePlayer remotePlayer)
        {
            if (!BasisSettingsDefaults.JoinNotifications.RawValue)
                return;

            Announce(networkPlayer, true);
        }

        private static void OnRemotePlayerLeft(BasisNetworkPlayer networkPlayer, BasisRemotePlayer remotePlayer)
        {
            if (!BasisSettingsDefaults.LeaveNotifications.RawValue)
                return;

            Announce(networkPlayer, false);
        }

        private static void Announce(BasisNetworkPlayer networkPlayer, bool joined)
        {
            if (!TryGetLook())
            {
                return;
            }

            string name = networkPlayer.SafeDisplayName;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = BasisLocalization.Get("ui.unknown");
            }
            look.Announce(joined, name, Time.timeAsDouble);
        }

        /// <summary>False before the start, and when the shader it is drawn with is missing.</summary>
        private static bool TryGetLook()
        {
            if (!initialized)
            {
                return false;
            }
            look ??= BasisJoinLeaveLook.Create(root, LocalPosition, hudLayer);
            return look != null;
        }

        public static void ShowNotification(string message, Color color)
        {
            if (TryGetLook())
            {
                look.Note(message, color, Time.timeAsDouble);
            }
        }
    }
}
