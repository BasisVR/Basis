using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Settings;
using TMPro;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// The local player's own nameplate, above their head and for them only: the name, the talk colour and the chat they
    /// send, drawn as others see it. Nothing points at it or presses it.
    /// </summary>
    public static class BasisLocalNamePlate
    {
        private static readonly int ColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LitId = Shader.PropertyToID("_Lit");

        private static GameObject root;
        private static Transform self;
        private static MeshFilter nameFilter;
        private static MeshRenderer nameRenderer;
        private static MaterialPropertyBlock block;
        private static TextMeshPro chatText;
        private static MeshFilter bubbleFilter;
        private static MeshRenderer bubbleRenderer;

        private static string bakedName;
        private static bool bakedSafe;
        private static Material bakedMaterial;
        private static Color shownColor;
        private static float shownLit;
        private static double lastTalk;
        private static double chatSetTime;
        private static bool hasChat;
        private static bool layoutNameHidden;
        private static float layoutChatScale;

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
            nameRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            nameRenderer.receiveShadows = false;
            nameRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            nameRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            nameRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            BasisNamePlateViews.Register(nameRenderer, self);
            block = new MaterialPropertyBlock();
            bakedName = null;
            bakedMaterial = null;
            lastTalk = double.NegativeInfinity;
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
                lastTalk = Time.timeAsDouble;
            }
        }

        private static void ShowChat(string message)
        {
            if (chatText == null)
            {
                BasisRemoteNamePlate.CreateChatDisplay(self, root.layer, BasisRemoteNamePlateDriver.Text != null ? BasisRemoteNamePlateDriver.Text.font : null,
                    out chatText, out bubbleFilter, out bubbleRenderer);
            }
            BasisTMPFontFallbacks.ApplyFontForText(chatText, message);
            chatText.text = message;
            chatSetTime = Time.timeAsDouble;
            hasChat = true;
            // The bubble is measured from the text, which lays itself out only while it is active.
            layoutChatScale = -1f;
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

            float scale = BasisRemoteNamePlateDriver.PlateWorldScale();
            Vector3 hipsPosition = hips.position;
            float height = heightAboveHips * BasisLocalAvatarDriver.Instance.CurrentApplyScale();
            Vector3 position = new Vector3(hipsPosition.x,
                BasisNamePlateAnchorMath.AnchorWorldY(hipsPosition.y, height, BasisRemoteNamePlateDriver.PanelHalfHeightWorld()), hipsPosition.z);
            Vector3 toViewer = BasisLocalCameraDriver.Position - position;
            float yaw = toViewer.x * toViewer.x + toViewer.z * toViewer.z > 1e-10f ? Mathf.Atan2(toViewer.x, toViewer.z) * Mathf.Rad2Deg : self.eulerAngles.y;
            self.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            self.localScale = new Vector3(scale, scale, scale);

            if (showName)
            {
                ApplyColor(now);
            }
            if (hasChat)
            {
                LayoutChat(!showName);
            }
        }

        private static bool EnsureName()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            bool safe = BasisNetworkModeration.GlobalSafeDisplayNamesForced;
            Material material = BasisRemoteNamePlateDriver.SelectedNamePlateMaterial;
            if (bakedMaterial != null && bakedMaterial == material && bakedSafe == safe && bakedName == player.DisplayName)
            {
                return true;
            }

            Mesh old = nameFilter.sharedMesh;
            string shown = safe ? BasisRemotePlayer.BuildSafeDisplayName(player.DisplayName) : player.DisplayName;
            if (material == null || !BasisRemoteNamePlateDriver.BakeNameMesh(shown ?? string.Empty, nameFilter, nameRenderer))
            {
                return false;
            }
            if (old != null)
            {
                Object.Destroy(old);
            }

            Material[] materials = nameRenderer.sharedMaterials;
            materials[0] = BasisNamePlateDepthMaterials.Surface(materials[0]);
            for (int Index = 1; Index < materials.Length; Index++)
            {
                materials[Index] = BasisNamePlateDepthMaterials.Text(materials[Index]);
            }
            nameRenderer.sharedMaterials = materials;

            bakedName = player.DisplayName;
            bakedSafe = safe;
            bakedMaterial = material;
            shownColor = default;
            return true;
        }

        private static void ApplyColor(double now)
        {
            BasisTalkMode mode = BasisTalkModeManager.CurrentMode;
            Color rest = BasisLocalMicrophoneDriver.isPaused ? BasisRemoteNamePlateDriver.StaticMutedColor : BasisRemoteNamePlateDriver.GetModeRestingColor(mode);
            float fade = Mathf.Clamp01((float)(now - lastTalk - BasisRemoteNamePlateDriver.returnDelay) / BasisRemoteNamePlateDriver.transitionDuration);
            Color color = Color.Lerp(BasisRemoteNamePlateDriver.GetModeTalkColor(mode), rest, fade);
            float lit = Basis.BasisUI.Styling.UiLook.IsNew ? 1f - fade : 0f;
            if (color == shownColor && lit == shownLit)
            {
                return;
            }
            shownColor = color;
            shownLit = lit;
            block.SetColor(ColorId, color);
            block.SetFloat(LitId, lit);
            nameRenderer.SetPropertyBlock(block, 0);
        }

        private static void LayoutChat(bool nameHidden)
        {
            float chatScale = BasisRemoteNamePlateDriver.ChatSize / Mathf.Max(BasisRemoteNamePlateDriver.NamePlateSize, 0.0001f);
            if (chatScale == layoutChatScale && nameHidden == layoutNameHidden)
            {
                return;
            }
            layoutChatScale = chatScale;
            layoutNameHidden = nameHidden;
            chatText.gameObject.SetActive(true);
            bubbleFilter.gameObject.SetActive(true);
            BasisRemoteNamePlateDriver.GenerateChatBubble(chatText, chatText.transform, bubbleFilter, bubbleRenderer, nameHidden);
        }
    }
}
