using Basis.BasisUI;
using Basis.Scripts.Audio;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Settings;
using TMPro;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// The local player's own nameplate, above their head and for them only: the name, how they are talking and the chat
    /// they send, drawn as others see it. Nothing points at it or presses it.
    /// </summary>
    public static class BasisLocalNamePlate
    {
        private static GameObject root;
        private static Transform self;
        private static MeshFilter nameFilter;
        private static MeshRenderer nameRenderer;
        private static BasisNamePlateSingle plate;
        private static TextMeshPro chatText;
        private static MeshFilter bubbleFilter;
        private static MeshRenderer bubbleRenderer;

        private static string bakedName;
        private static bool bakedSafe;
        private static Material bakedMaterial;
        private static double chatSetTime;
        private static bool hasChat;
        private static bool chatFitted;
        private static bool chatSettled;
        private static bool layoutNameHidden;
        private static float chatHalfHeight;

        /// <summary>Hips to the plate's bottom edge in the T-pose, at avatar scale 1.</summary>
        private static float heightAboveHips = BasisNamePlateAnchorMath.LegacyHeightAboveHips;

        [RuntimeInitializeOnLoadMethod]
        private static void Init()
        {
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplySetting;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplySetting;
        }

        private static void ApplySetting()
        {
            bool show = BasisSettingsDefaults.NPShowOwn.RawValue;
            if (show == (root != null))
            {
                return;
            }
            if (show)
            {
                Create();
            }
            else
            {
                Release();
            }
        }

        private static void Create()
        {
            root = new GameObject("OwnNamePlate");
            Object.DontDestroyOnLoad(root);
            int layer = LayerMask.NameToLayer("UI");
            if (layer >= 0)
            {
                root.layer = layer;
            }
            self = root.transform;

            GameObject nameObject = new GameObject("Name");
            nameObject.layer = root.layer;
            nameObject.transform.SetParent(self, false);
            nameFilter = nameObject.AddComponent<MeshFilter>();
            nameRenderer = nameObject.AddComponent<MeshRenderer>();
            BasisNamePlateSingle.QuietRenderer(nameRenderer);
            BasisNamePlateViews.Register(nameRenderer, self, true);
            plate = new BasisNamePlateSingle();
            bakedName = null;
            bakedMaterial = null;
            root.SetActive(false);

            BasisLocalCameraDriver.BeforeRender += Present;
            BasisLocalMicrophoneDriver.MainThreadOnHasAudio += OnTalk;
            BasisNetworkHandleChat.OnLocalChatMessageSent += ShowChat;
        }

        private static void Release()
        {
            BasisLocalCameraDriver.BeforeRender -= Present;
            BasisLocalMicrophoneDriver.MainThreadOnHasAudio -= OnTalk;
            BasisNetworkHandleChat.OnLocalChatMessageSent -= ShowChat;
            if (nameFilter != null && nameFilter.sharedMesh != null)
            {
                Object.Destroy(nameFilter.sharedMesh);
            }
            if (bubbleFilter != null && bubbleFilter.sharedMesh != null)
            {
                Object.Destroy(bubbleFilter.sharedMesh);
            }
            Object.Destroy(root);
            root = null;
            self = null;
            nameFilter = null;
            nameRenderer = null;
            plate = null;
            chatText = null;
            bubbleFilter = null;
            bubbleRenderer = null;
            hasChat = false;
        }

        /// <summary>
        /// Measures where the plate goes while the avatar stands in its T-pose, as a remote's is
        /// (<see cref="BasisNamePlateAnchorMath"/>).
        /// </summary>
        public static void MeasureTpose(BasisLocalPlayer player, Animator animator, float applyScale)
        {
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (hips == null || head == null || player.AvatarTransform == null)
            {
                heightAboveHips = BasisNamePlateAnchorMath.LegacyHeightAboveHips;
                return;
            }

            float ground = player.AvatarTransform.position.y;
            float top = float.NegativeInfinity;
            Renderer[] renderers = player.BasisAvatar.Renders;
            int count = renderers != null ? renderers.Length : 0;
            for (int Index = 0; Index < count; Index++)
            {
                Renderer renderer = renderers[Index];
                if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
                {
                    top = Mathf.Max(top, renderer.bounds.max.y);
                }
            }
            bool hasBounds = !float.IsInfinity(top) && !float.IsNaN(top);
            heightAboveHips = BasisNamePlateAnchorMath.MeasureHeightAboveHipsModelUnits(
                hipsAboveRoot: (hips.position.y - ground) / applyScale,
                headAboveRoot: (head.position.y - ground) / applyScale,
                eyeAboveRoot: player.BasisAvatar.AvatarEyePosition.x,
                boundsTopAboveRoot: hasBounds ? (top - ground) / applyScale : 0f,
                hasBounds: hasBounds,
                rootScaleY: 1f);
        }

        private static void OnTalk()
        {
            if (!BasisLocalMicrophoneDriver.isPaused)
            {
                plate.State.TalkTime = Time.timeAsDouble;
            }
        }

        private static void ShowChat(string message)
        {
            if (chatText == null)
            {
                BasisRemoteNamePlate.CreateChatDisplay(self, root.layer, out chatText, out bubbleFilter, out bubbleRenderer);
            }
            BasisRemoteNamePlateDriver.SetChatMessage(chatText, message);
            chatSetTime = Time.timeAsDouble;
            hasChat = true;
            chatFitted = false;
        }

        private static void Present()
        {
            double now = Time.timeAsDouble;
            if (hasChat && (BasisSettingsDefaults.ChatDisabled.RawValue || now - chatSetTime >= BasisNetworkHandleChat.MessageDisplayDuration))
            {
                hasChat = false;
                chatText.gameObject.SetActive(false);
                bubbleFilter.gameObject.SetActive(false);
            }

            Transform hips = BasisLocalAvatarDriver.Mapping != null ? BasisLocalAvatarDriver.Mapping.Hips : null;
            bool present = BasisLocalPlayer.PlayerReady && hips != null && BasisNetworkConnection.LocalPlayerIsConnected;
            bool showName = present && BasisRemoteNamePlateDriver.NamesVisible() && EnsureName();
            bool show = showName || (present && hasChat);
            if (root.activeSelf != show)
            {
                root.SetActive(show);
            }
            if (!show)
            {
                return;
            }
            if (nameRenderer.enabled != showName)
            {
                nameRenderer.enabled = showName;
            }

            BasisNamePlateDistance distance = BasisNamePlateDistance.Current();
            Vector3 viewer = BasisLocalCameraDriver.Position;
            Vector3 hipsPosition = hips.position;
            float height = heightAboveHips * BasisLocalAvatarDriver.Instance.CurrentApplyScale();
            Vector3 position = distance.Place(new Vector3(hipsPosition.x, hipsPosition.y + height, hipsPosition.z), viewer, out float scale, out _);
            self.SetPositionAndRotation(position, Quaternion.Euler(0f, BasisNamePlateDistance.Yaw(position, viewer) * Mathf.Rad2Deg, 0f));
            self.localScale = new Vector3(scale, scale, scale);

            if (showName)
            {
                Present(now);
            }
            if (hasChat)
            {
                LayoutChat(!showName, now);
            }
        }

        private static bool EnsureName()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            bool safe = BasisNetworkModeration.GlobalSafeDisplayNamesForced;
            Material material = BasisNamePlateDepthMaterials.Panel;
            if (bakedMaterial != null && bakedMaterial == material && bakedSafe == safe && bakedName == player.DisplayName)
            {
                return true;
            }

            Mesh old = nameFilter.sharedMesh;
            string shown = safe ? BasisRemotePlayer.BuildSafeDisplayName(player.DisplayName) : player.DisplayName;
            if (material == null || !BasisRemoteNamePlateDriver.BakeNameMesh(shown ?? string.Empty, nameFilter, nameRenderer, out plate.State.NameHalfWidth))
            {
                return false;
            }
            if (old != null)
            {
                Object.Destroy(old);
            }

            bakedName = player.DisplayName;
            bakedSafe = safe;
            bakedMaterial = material;
            return true;
        }

        private static void Present(double now)
        {
            BasisRemoteNamePlateDriver.ApplyMode(ref plate.State, BasisTalkModeManager.CurrentMode);
            plate.State.VoiceLevel = BasisLocalMicrophoneDriver.isPaused ? 0f : BasisVoiceLevel.RmsToUnit(BasisVoiceLevel.LocalVoiceRms);
            plate.Present(nameRenderer, now, Time.deltaTime, 1f, 1f);
        }

        private static void LayoutChat(bool nameHidden, double now)
        {
            if (!chatFitted || nameHidden != layoutNameHidden)
            {
                chatFitted = true;
                chatSettled = false;
                layoutNameHidden = nameHidden;
                // The bubble is measured from the text, which lays itself out only while it is active.
                chatText.gameObject.SetActive(true);
                bubbleFilter.gameObject.SetActive(true);
                chatHalfHeight = BasisRemoteNamePlateDriver.FitChatBubble(chatText, bubbleRenderer, false);
            }
            double left = chatSetTime + BasisNetworkHandleChat.MessageDisplayDuration - now;
            if (!chatSettled || left <= BasisRemoteNamePlateDriver.ChatFadeOut)
            {
                chatSettled = BasisRemoteNamePlateDriver.PlaceChat(chatText, bubbleRenderer, chatHalfHeight, nameHidden, now - chatSetTime, left);
            }
        }

        /// <summary>The nameplate settings changed, and the chat's size is one of them.</summary>
        internal static void RefreshChatSize() => chatSettled = false;
    }
}
