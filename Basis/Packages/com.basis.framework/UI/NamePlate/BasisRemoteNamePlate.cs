using Basis.BasisUI;
using Basis.Scripts.Addressable_Driver.Resource;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.Receivers;
using Basis.Scripts.TransformBinders.BoneControl;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    public class BasisRemoteNamePlate : BasisInteractableObject
    {
        public MeshFilter Filter;
        [System.NonSerialized] public BasisRemotePlayer BasisRemotePlayer;
        public bool HasRendererCheckWiredUp = false;

        private int _isVisible = 1; // 1 = true, 0 = false
        public bool IsVisible
        {
            get => Volatile.Read(ref _isVisible) == 1;
            private set => Volatile.Write(ref _isVisible, value ? 1 : 0);
        }
        /// <summary>Place in BasisRemoteNamePlateDriver's plates array; -1 until registered.</summary>
        internal int RegistryIndex = -1;
        internal int ChatRegistryIndex = -1;
        /// <summary>Whether the driver is following this player's voice.</summary>
        internal bool IsTalking;

        /// <summary>Cached gameObject-active state for the global merge gather, so it never calls the
        /// (managed→native) isActiveAndEnabled per plate per frame. Maintained by
        /// <see cref="Initialize"/> and <see cref="RefreshActiveState"/>.</summary>
        internal bool RenderActive;
        internal bool NameHidden;
        /// <summary>Slot in BasisGlobalNamePlateRenderer's shared meshes; -1 without one.</summary>
        internal int Slot = -1;
        /// <summary>Whether the shared text meshes have this plate's name in them yet.</summary>
        internal bool InSharedText;

        /// <summary>Everything the plate shows. <see cref="PushState"/> after changing it.</summary>
        internal BasisNamePlateState State = NewState();
        /// <summary>What an avatar load last said it was doing.</summary>
        internal string LoadingInfo;
        private BasisNamePlateSingle single;

        public bool HasProgressBarVisible = false;
        public MeshRenderer Renderer;
        public Transform Self;

        // This name's glyphs in plate-local space, one mesh per font atlas, for BasisGlobalNamePlateRenderer to
        // merge. The per-plate MeshRenderer above is disabled while it does the drawing.
        internal Mesh[] TextMeshes;
        internal Material[] TextMaterials;

        // --------- Chat text display above nameplate ---------
        /// <summary>
        /// TextMeshPro component for displaying chat messages above the nameplate.
        /// Created dynamically at runtime positioned above the name mesh.
        /// </summary>
        public TextMeshPro ChatText;

        /// <summary>
        /// The MeshFilter for the chat text bubble background.
        /// </summary>
        public MeshFilter ChatBubbleFilter;

        /// <summary>
        /// The MeshRenderer for the chat text bubble.
        /// </summary>
        public MeshRenderer ChatBubbleRenderer;

        /// <summary>
        /// Time when the current chat message was set, for auto-clear.
        /// </summary>
        private double chatMessageSetTime;

        /// <summary>
        /// Whether there is an active chat message being displayed.
        /// </summary>
        private bool hasChatMessage;
        private bool wantsTypingIndicator;

        // ---- Overlay limiter state (see BasisNamePlateOverlayLimiter) ----
        // Culled overlays keep their message/progress state but deactivate their objects and
        // skip every text/mesh write until the nearest-K ranking readmits them.
        private bool chatOverlayCulled;
        private double chatDisplayLastActiveTime;
        private double chatShownTime;
        private float chatHalfHeight;
        private bool chatSettled;
        private bool ShowsTypingOnly => wantsTypingIndicator && !hasChatMessage;

        /// <summary>True while a chat message or typing indicator wants to display.</summary>
        internal bool HasActiveChatOverlay => HasBubbleText() && ChatText != null;

        internal void SetChatOverlayCulled(bool culled)
        {
            if (chatOverlayCulled == culled)
            {
                return;
            }
            chatOverlayCulled = culled;
            RefreshChatLayout();
        }

        private static int showings;

        private static BasisNamePlateState NewState() => new BasisNamePlateState
        {
            TalkTime = double.NegativeInfinity,
            Progress = -1f,
        };

        /// <summary>
        /// can only be called once after that the text is nuked and a mesh render is just used with a filter
        /// </summary>
        public void Initialize(BasisRemotePlayer RemotePlayer)
        {
            BasisRemotePlayer = RemotePlayer;
            BasisRemotePlayer.ProgressReportAvatarLoad.OnProgressReport += ProgressReport;
            BasisRemotePlayer.AudioReceived += OnAudioReceived;
            BasisRemotePlayer.OnAvatarSwitched += RebuildRenderCheck;

            BasisRemotePlayer.OnAvatarFailedStateChanged += RefreshState;
            BasisRemotePlayer.OnChatMessageReceived += SetChatText;
            BasisRemotePlayer.OnChatTypingStateChanged += SetTypingIndicatorVisible;
            BasisRemotePlayer.OnNamePlateActiveStateShouldRefresh += RefreshActiveState;
            BasisRemotePlayer.OnRemotePlayerDestroying += HandlePlayerDestroying;
            BasisRemotePlayer.OnTalkModeChanged += RefreshState;
            BasisRemotePlayer.NamePlateTransformProvider = GetSelfTransform;

            Self = this.transform;
            Self.localScale = Vector3.one * BasisRemoteNamePlateDriver.PlateWorldScale();
            InteractRange = BasisRemoteNamePlateDriver.NamePlateSelectDistance;

            // The shared mesh draws the name; the per-plate renderer stays off (the BoxCollider still
            // drives interaction independently).
            Renderer.enabled = !BasisRemoteNamePlateDriver.UseGlobalNamePlateMesh;

            BasisRemoteNamePlateDriver.QueueTextBake(BasisRemotePlayer, this);
            BasisRemoteNamePlateDriver.Register(this);
            RefreshState();
            RefreshActiveState();
            SetTypingIndicatorVisible(BasisRemotePlayer.IsChatTyping);

            _ = LoadBlockStateAsync();
        }

        private Transform GetSelfTransform() => Self;

        /// <summary>Stores a freshly baked name for the shared renderer, releasing any previous one.</summary>
        internal void SetTextParts(Mesh[] textMeshes, Material[] textMaterials)
        {
            DestroyTextParts();
            TextMeshes = textMeshes;
            TextMaterials = textMaterials;
        }

        private void DestroyTextParts()
        {
            if (TextMeshes != null)
            {
                for (int i = 0; i < TextMeshes.Length; i++)
                {
                    if (TextMeshes[i] != null) Destroy(TextMeshes[i]);
                }
            }
            TextMeshes = null;
            TextMaterials = null;
        }

        internal void SetNameWidth(float halfWidth)
        {
            State.NameHalfWidth = halfWidth;
            FitCollider();
            PushState();
        }

        private void PushState() => BasisGlobalNamePlateRenderer.Push(this);

        /// <summary>Takes in what the player is like now: talk mode, or an avatar that failed to load.</summary>
        public void RefreshState()
        {
            BasisRemotePlayer player = BasisRemotePlayer;
            if (this == null || player == null) return;
            BasisRemoteNamePlateDriver.ApplyMode(ref State, player.TalkMode, player.HasFailedAvatarLoadGlobally);
            FitCollider();
            PushState();
        }

        /// <summary>What can be pointed at is what can be seen.</summary>
        private void FitCollider()
        {
            float width = 2f * BasisNamePlateLayout.HalfWidth(State);
            Collider[] colliders = GetColliders();
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] is BoxCollider box && Mathf.Abs(box.size.x - width) > 0.5f)
                {
                    box.size = new Vector3(width, box.size.y, box.size.z);
                    BasisPhysicsSyncGate.MarkColliderMoved();
                }
            }
        }

        /// <summary>Draws this plate with its own renderer, where the shared mesh cannot be used.</summary>
        internal void PresentSingle(double now, float deltaTime, in BasisNamePlateDistance distance, Vector3 viewer)
        {
            if (!RenderActive || NameHidden || Self == null) return;
            single ??= new BasisNamePlateSingle();
            single.State = State;
            float away = Vector3.Distance(Self.position, viewer);
            float talking = State.Chatting != 0 || now - State.TalkTime < BasisNamePlateMotion.TalkTail ? 1f : 0f;
            single.Present(Renderer, now, deltaTime, distance.OpacityAt(away, talking), 1f);
        }

        private void HandlePlayerDestroying()
        {
            if (this == null)
            {
                BasisDebug.LogErrorOnce("Nameplate was already destroyed when its player tore down (expected during app/scene shutdown).");
                return;
            }
            DeInitialize();
            AddressableResourceProcess.ReleaseGameobject(gameObject);
        }

        /// <summary>
        /// Re-evaluates and applies this nameplate's active state via
        /// <see cref="BasisRemoteNamePlateDriver.ShouldPlateBeActive"/>.
        /// </summary>
        public void RefreshActiveState()
        {
            // The avatar's renderer-visibility callback can fire mid-teardown; bail if this
            // plate has already been destroyed rather than touching its gameObject.
            if (this == null) return;
            bool wasActive = RenderActive;
            bool wasNameHidden = NameHidden;
            RenderActive = BasisRemoteNamePlateDriver.ShouldPlateBeActive(this);
            NameHidden = !(RenderActive && BasisRemoteNamePlateDriver.NamesVisible());
            if (RenderActive && !NameHidden && (!wasActive || wasNameHidden)) State.Showing = ++showings;
            if (!RenderActive || NameHidden) PointAt(false);
            PushState();
            gameObject.SetActive(RenderActive);
            PushPoseGate(RenderActive);

            if (NameHidden != wasNameHidden)
            {
                Collider[] colliders = GetColliders();
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i] != null) colliders[i].enabled = !NameHidden;
                }
                if (!BasisRemoteNamePlateDriver.UseGlobalNamePlateMesh && Renderer != null)
                {
                    Renderer.enabled = !NameHidden;
                }
            }

            if (RenderActive && (!wasActive || NameHidden != wasNameHidden))
            {
                RefreshChatLayout();
            }
        }

        private void RefreshChatPresence()
        {
            BasisRemoteNamePlateDriver.SetChatPlateRegistered(this, hasChatMessage || wantsTypingIndicator || ChatText != null);
            State.Chatting = HasBubbleText() ? (byte)1 : (byte)0;
            PushState();
            if (BasisRemoteNamePlateDriver.ShouldPlateBeActive(this) != RenderActive)
            {
                RefreshActiveState();
            }
            else
            {
                RefreshChatLayout();
            }
        }

        /// <summary>
        /// Tells the bone system whether this plate still needs its transform posed each frame.
        /// While it is off, <c>MappedNameplateApplyJob</c> skips the plate's slot entirely — the
        /// merged name mesh is built from the network pose rather than this transform, so the only
        /// things it drives are the child chat bubble and the interaction collider, both
        /// of which are deactivated along with the plate.
        /// </summary>
        private void PushPoseGate(bool active)
        {
            BasisNetworkReceiver receiver = BasisRemotePlayer != null ? BasisRemotePlayer.NetworkReceiver : null;
            if (receiver == null) return;
            RemoteBoneJobSystem.SetNamePlateActive(receiver.playerId, active);
        }

        /// <summary>
        /// Reads the persisted block state for this player and refreshes the
        /// nameplate's active state. Fire-and-forget from <see cref="Initialize"/>.
        /// </summary>
        private async Task LoadBlockStateAsync()
        {
            if (BasisRemotePlayer == null || string.IsNullOrEmpty(BasisRemotePlayer.UUID)) return;

            var settings = await BasisPlayerSettingsManager.RequestPlayerSettings(BasisRemotePlayer.UUID);
            if (this == null || BasisRemotePlayer == null) return;

            if (BasisRemotePlayer.IsBlocked != settings.IsBlocked)
            {
                BasisRemotePlayer.IsBlocked = settings.IsBlocked;
                BasisRemotePlayer.RaiseBlockedChanged();
            }
            BasisRemotePlayer.AlwaysShowAvatar = settings.AlwaysShowAvatar;
            RefreshActiveState();
        }

        private void EnsureChatDisplayCreated()
        {
            if (ChatText == null)
            {
                CreateChatTextDisplay();
            }
        }

        private void CreateChatTextDisplay()
        {
            CreateChatDisplay(Self, gameObject.layer, out ChatText, out ChatBubbleFilter, out ChatBubbleRenderer);
            chatDisplayLastActiveTime = Time.timeAsDouble;
            chatOverlayCulled = false;
        }

        /// <summary>The bubble and its text over a plate, both hidden, for a remote's plate and for the local player's own.</summary>
        internal static void CreateChatDisplay(Transform plate, int layer, out TextMeshPro chatText, out MeshFilter bubbleFilter, out MeshRenderer bubbleRenderer)
        {
            // Create the chat bubble background object
            GameObject chatBubbleObj = new GameObject("ChatBubble");
            chatBubbleObj.transform.SetParent(plate, false);
            chatBubbleObj.transform.SetLocalPositionAndRotation(new Vector3(0, 12f, 0), Quaternion.identity);
            chatBubbleObj.transform.localScale = Vector3.one;
            chatBubbleObj.layer = layer;

            bubbleFilter = chatBubbleObj.AddComponent<MeshFilter>();
            bubbleFilter.sharedMesh = BasisNamePlateQuads.NewBox();
            bubbleRenderer = chatBubbleObj.AddComponent<MeshRenderer>();

            bubbleRenderer.sharedMaterial = BasisNamePlateDepthMaterials.Panel;
            BasisNamePlateSingle.QuietRenderer(bubbleRenderer);
            chatBubbleObj.SetActive(false);
            BasisNamePlateViews.Register(bubbleRenderer, plate, true);

            // Create the chat text TMP object
            GameObject chatTextObj = new GameObject("ChatText");
            chatTextObj.transform.SetParent(plate, false);
            // Position above the nameplate (nameplate is at y=0, half height ~4.5 units)
            chatTextObj.transform.SetLocalPositionAndRotation(new Vector3(0, 12f, 1f), Quaternion.Euler(0, 180, 0));
            chatTextObj.transform.localScale = Vector3.one;
            chatTextObj.layer = layer;

            chatText = chatTextObj.AddComponent<TextMeshPro>();
            chatText.alignment = TextAlignmentOptions.Center;
            chatText.fontSize = BasisRemoteNamePlateDriver.ChatFontSize;
            chatText.color = BasisRemoteNamePlateDriver.BubbleTextColor;
            chatText.textWrappingMode = TextWrappingModes.Normal;
            chatText.overflowMode = TextOverflowModes.Ellipsis;
            // Sanitized on send only, so the received text is whatever the sender transmitted.
            chatText.richText = false;

            if (chatTextObj.TryGetComponent(out MeshRenderer chatTextRenderer))
            {
                BasisNamePlateSingle.QuietRenderer(chatTextRenderer);
                BasisNamePlateViews.Register(chatTextRenderer, plate, true);
            }

            chatTextObj.SetActive(false);
        }

        public void DeInitialize()
        {
            BasisRemoteNamePlateDriver.Unregister(this);
            RenderActive = false;
            PushPoseGate(false);
            BasisRemoteNamePlateDriver.SetChatPlateRegistered(this, false);
            if (BasisRemotePlayer != null)
            {
                // Unsubscribe all events we hooked up
                BasisRemotePlayer.ProgressReportAvatarLoad.OnProgressReport -= ProgressReport;
                BasisRemotePlayer.AudioReceived -= OnAudioReceived;
                BasisRemotePlayer.OnAvatarSwitched -= RebuildRenderCheck;

                BasisRemotePlayer.OnAvatarFailedStateChanged -= RefreshState;
                BasisRemotePlayer.OnChatMessageReceived -= SetChatText;
                BasisRemotePlayer.OnChatTypingStateChanged -= SetTypingIndicatorVisible;
                BasisRemotePlayer.OnNamePlateActiveStateShouldRefresh -= RefreshActiveState;
                BasisRemotePlayer.OnRemotePlayerDestroying -= HandlePlayerDestroying;
                BasisRemotePlayer.OnTalkModeChanged -= RefreshState;
                if (BasisRemotePlayer.NamePlateTransformProvider == GetSelfTransform)
                {
                    BasisRemotePlayer.NamePlateTransformProvider = null;
                }
            }

            // Clean up chat display
            if (ChatBubbleFilter != null && ChatBubbleFilter.sharedMesh != null) Destroy(ChatBubbleFilter.sharedMesh);
            if (ChatText != null) Destroy(ChatText.gameObject);
            if (ChatBubbleFilter != null) Destroy(ChatBubbleFilter.gameObject);
            if (Filter != null && Filter.sharedMesh != null && Filter.sharedMesh.name == BasisRemoteNamePlateDriver.CombinedNameplateMeshName) Destroy(Filter.sharedMesh);
            DestroyTextParts();
            hasChatMessage = false;
            wantsTypingIndicator = false;

            // Clean up rendering resources
            DeInitializeCallToRender();
        }

        public void RebuildRenderCheck()
        {
            if (HasRendererCheckWiredUp)
            {
                DeInitializeCallToRender();
            }

            HasRendererCheckWiredUp = false;
            RefreshState();

            if (BasisRemotePlayer != null && BasisRemotePlayer.FaceRenderer != null)
            {
                BasisRemotePlayer.FaceRenderer.Check += UpdateFaceVisibility;
                BasisRemotePlayer.FaceRenderer.DestroyCalled += AvatarUnloaded;

                UpdateFaceVisibility(BasisRemotePlayer.FaceIsVisible);
                HasRendererCheckWiredUp = true;
            }
        }

        private void AvatarUnloaded()
        {
            UpdateFaceVisibility(true);
        }

        private void UpdateFaceVisibility(bool visible)
        {
            IsVisible = visible;
            RefreshActiveState();
        }

        /// <summary>
        /// Returns true when audio from this player is currently audible to the local
        /// user. Main-thread only — touches Unity components (audio source volume).
        /// </summary>
        /// <remarks>
        /// Covers every state that should keep a plate from lighting up:
        /// face-visibility, block state (local or remote temp),
        /// audio receiver presence, out-of-range (signalled by <c>HasAudioSource==false</c>,
        /// since <see cref="Basis.Scripts.Networking.Receivers.BasisAudioReceiver.StopAudio"/>
        /// fires on the out-of-range transition), and individual-player mute
        /// (<c>audioSource.volume==0</c>, set by <c>ChangeRemotePlayersVolumeSettings</c>).
        /// Continuous audio streams from speakers the user can't hear will repeatedly
        /// fail this check and so never light it.
        /// </remarks>
        public bool CanCurrentlyBeHeard()
        {
            if (!IsVisible) return false;

            var player = BasisRemotePlayer;
            if (player == null) return false;
            if (player.IsEffectivelyBlocked) return false;

            var receiver = player.NetworkReceiver;
            if (receiver == null) return false;

            var audio = receiver.AudioReceiverModule;
            if (audio == null || !audio.HasAudioSource) return false;

            var src = audio.audioSource;
            if (src == null || src.volume <= 0f) return false;

            return true;
        }

        public void OnAudioReceived()
        {
            // ── Network-thread fast path ──
            // Fires at audio packet rate (~50Hz per speaker). Bail using only
            // thread-safe reads — Unity component access (audioSource.volume) is
            // deferred to the enqueued main-thread lambda below.
            if (!IsVisible) return;

            var player = BasisRemotePlayer;
            if (player == null) return;
            if (player.IsEffectivelyBlocked) return;

            var receiver = player.NetworkReceiver;
            if (receiver == null) return;
            var audio = receiver.AudioReceiverModule;
            // HasAudioSource is volatile — false while out of range, not yet loaded, or unloaded.
            if (audio == null || !audio.HasAudioSource) return;

            if (System.Threading.Interlocked.Exchange(ref audioPulsePending, 1) == 1) return;
            BasisDeviceManagement.EnqueueOnMainThread(audioPulseOnMain ??= AudioPulseOnMain);
        }
        private int audioPulsePending;
        private System.Action audioPulseOnMain;
        private void AudioPulseOnMain()
        {
            System.Threading.Volatile.Write(ref audioPulsePending, 0);
            if (this == null || !isActiveAndEnabled || NameHidden) return;

            // Re-check on the main thread: state may have changed during the
            // enqueue + drain window, and this covers the volume check that
            // can't be done safely off the main thread.
            if (!CanCurrentlyBeHeard()) return;

            State.TalkTime = Time.timeAsDouble;
            PushState();
            BasisRemoteNamePlateDriver.SetTalking(this);
        }

        /// <summary>Follows the voice while it is heard. False once the plate has come to rest.</summary>
        internal bool UpdateVoice(double now)
        {
            // Out of range, muted here or blocked in the middle of a word: no waiting for the rest of it.
            if (!CanCurrentlyBeHeard())
            {
                State.TalkTime = double.NegativeInfinity;
                State.VoiceLevel = 0f;
                PushState();
                return false;
            }
            State.VoiceLevel = BasisRemotePlayer.NetworkReceiver.AudioReceiverModule.VoiceLevel01;
            PushState();
            return now - State.TalkTime < BasisNamePlateMotion.TalkTail;
        }

        /// <summary>
        /// Sets the chat text to display above the nameplate.
        /// Empty or null clears the chat text.
        /// </summary>
        public void SetChatText(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                if (ChatText == null) return;

                hasChatMessage = false;
                RefreshChatPresence();
                return;
            }

            EnsureChatDisplayCreated();
            BasisRemoteNamePlateDriver.SetChatMessage(ChatText, message);

            if (!HasBubbleText()) chatShownTime = Time.timeAsDouble;
            chatMessageSetTime = Time.timeAsDouble;
            chatDisplayLastActiveTime = chatMessageSetTime;
            hasChatMessage = true;
            RefreshChatPresence();
        }

        /// <summary>
        /// Called each frame to auto-clear an expired chat message, and to give an idle
        /// display's TMP + bubble objects back once nothing has shown for a while (they
        /// lazily re-create on the next message). Takes the frame time so the driver's
        /// per-plate loop reads Time.timeAsDouble once, not once per plate.
        /// </summary>
        public void UpdateChatTimeout(double now)
        {
            if (hasChatMessage && now - chatMessageSetTime >= BasisNetworkHandleChat.MessageDisplayDuration)
            {
                SetChatText(null);
            }

            if (BasisNamePlateOverlayCore.ShouldReleaseChatDisplay(ChatText != null, HasBubbleText(), now, chatDisplayLastActiveTime, BasisNamePlateOverlayLimiter.ChatDisplayIdleReleaseSeconds))
            {
                ReleaseChatDisplay();
            }
        }

        /// <summary>
        /// Destroys the lazily-created chat objects (mesh, TMP, bubble). Safe to call any
        /// time — the next message re-creates them through EnsureChatDisplayCreated.
        /// </summary>
        private void ReleaseChatDisplay()
        {
            if (ChatBubbleFilter != null && ChatBubbleFilter.sharedMesh != null) Destroy(ChatBubbleFilter.sharedMesh);
            if (ChatText != null) Destroy(ChatText.gameObject);
            if (ChatBubbleFilter != null) Destroy(ChatBubbleFilter.gameObject);
            ChatText = null;
            ChatBubbleFilter = null;
            ChatBubbleRenderer = null;
            chatOverlayCulled = false;
            BasisRemoteNamePlateDriver.SetChatPlateRegistered(this, hasChatMessage || wantsTypingIndicator);
        }

        public void SetTypingIndicatorVisible(bool visible)
        {
            if (visible)
            {
                EnsureChatDisplayCreated();
            }
            if (ChatText != null)
            {
                chatDisplayLastActiveTime = Time.timeAsDouble;
            }

            if (visible && !HasBubbleText()) chatShownTime = Time.timeAsDouble;
            wantsTypingIndicator = visible;
            RefreshChatPresence();
        }

        private void UpdateChatTextVisual()
        {
            if (ChatText != null) ChatText.gameObject.SetActive(hasChatMessage && !chatOverlayCulled);
        }

        private bool HasBubbleText()
        {
            if (hasChatMessage)
            {
                return true;
            }

            return wantsTypingIndicator;
        }

        private void UpdateBubbleVisual()
        {
            if (ChatBubbleFilter == null)
            {
                return;
            }

            if (!HasBubbleText() || chatOverlayCulled)
            {
                ChatBubbleFilter.gameObject.SetActive(false);
                return;
            }

            chatHalfHeight = BasisRemoteNamePlateDriver.FitChatBubble(ChatText, ChatBubbleRenderer, ShowsTypingOnly);
            chatSettled = false;
            AnimateChat(Time.timeAsDouble);
            ChatBubbleFilter.gameObject.SetActive(true);
        }

        internal void AnimateChat(double now)
        {
            if (ChatText == null) return;
            double left = hasChatMessage && !wantsTypingIndicator ? chatMessageSetTime + BasisNetworkHandleChat.MessageDisplayDuration - now : double.PositiveInfinity;
            if (chatSettled && left > BasisRemoteNamePlateDriver.ChatFadeOut) return;
            chatSettled = BasisRemoteNamePlateDriver.PlaceChat(ChatText, ChatBubbleRenderer, chatHalfHeight, NameHidden, now - chatShownTime, left);
        }

        internal void RefreshChatLayout()
        {
            UpdateChatTextVisual();
            UpdateBubbleVisual();
        }

        public void DeInitializeCallToRender()
        {
            if (HasRendererCheckWiredUp && BasisRemotePlayer != null && BasisRemotePlayer.FaceRenderer != null)
            {
                BasisRemotePlayer.FaceRenderer.Check -= UpdateFaceVisibility;
                BasisRemotePlayer.FaceRenderer.DestroyCalled -= AvatarUnloaded;
            }
        }
        public void ProgressReport(string UniqueID, float progress, string info)
        {
            BasisDeviceManagement.EnqueueOnMainThread(() =>
            {
                if (this == null) return;
                HasProgressBarVisible = !BasisNamePlateOverlayCore.IsLoadingComplete(progress);
                State.Progress = HasProgressBarVisible ? Mathf.Clamp01(progress * 0.01f) : -1f;
                LoadingInfo = HasProgressBarVisible ? info : null;
                PushState();
            });
        }
        public override bool PointerClaimedByUI(BasisInput input)
        {
            BasisUIRaycast raycast = input.BasisUIRaycast;
            return raycast != null && (raycast.HadRaycastUITarget || raycast.HadUISurface);
        }
        public override float RayReach(float defaultReach)
        {
            return BasisPlayerInteract.AvatarScaledRange(InteractRange);
        }
        public override bool IsWithinRange(Vector3 source, float interactRange)
        {
            return base.IsWithinRange(source, BasisPlayerInteract.AvatarScaledRange(interactRange));
        }
        public override bool CanHover(BasisInput input)
        {
            if (BasisRemoteNamePlateDriver.NamePlateHoverMenuOnly && BasisMainMenu.Instance == null)
            {
                return false;
            }

            return InteractableEnabled &&
                !PointerClaimedByUI(input) &&
                Inputs.IsInputAdded(input) &&
                input.TryGetRole(out BasisBoneTrackedRole role) &&
                Inputs.TryGetByRole(role, out BasisInputWrapper found) &&
                found.GetState() == BasisInteractInputState.Ignored &&
                IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange);
        }
        public override bool CanInteract(BasisInput input)
        {
            return InteractableEnabled &&
                !PointerClaimedByUI(input) &&
                Inputs.IsInputAdded(input) &&
                input.TryGetRole(out BasisBoneTrackedRole role) &&
                Inputs.TryGetByRole(role, out BasisInputWrapper found) &&
                found.GetState() == BasisInteractInputState.Hovering &&
                IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange);
        }
        public override void OnHoverStart(BasisInput input)
        {
            var found = Inputs.FindExcludeExtras(input);
            if (found != null && found.Value.GetState() != BasisInteractInputState.Ignored)
                BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " input state is not ignored OnHoverStart, this shouldn't happen");

            var added = Inputs.ChangeStateByRole(found.Value.Role, BasisInteractInputState.Hovering);
            if (!added)
                BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " did not find role for input on hover");

            OnHoverStartEvent?.Invoke(input);
            PointAt(true);
        }
        public override void OnHoverEnd(BasisInput input, bool willInteract)
        {
            if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out _))
            {
                if (!willInteract)
                {
                    if (!Inputs.ChangeStateByRole(role, BasisInteractInputState.Ignored))
                    {
                        BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " found input by role but could not remove by it, this is a bug.");
                    }
                }
                OnHoverEndEvent?.Invoke(input, willInteract);
                PointAt(Inputs.AnyInfluencing());
            }
        }
        public override void OnInteractStart(BasisInput input)
        {
            if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
            {
                // same input that was highlighting previously
                if (wrapper.GetState() == BasisInteractInputState.Hovering)
                {
                    WasPressed(input);
                    OnInteractStartEvent?.Invoke(input);
                }
                else
                {
                    BasisDebug.LogWarning(nameof(BasisRemoteNamePlate) + " input source interacted without highlighting first.", BasisDebug.LogTag.Input);
                }
            }
            else
            {
                BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " did not find role for input on Interact start");
            }
        }
        public override void OnInteractEnd(BasisInput input)
        {
            if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
            {
                if (wrapper.GetState() == BasisInteractInputState.Interacting)
                {
                    Inputs.ChangeStateByRole(wrapper.Role, BasisInteractInputState.Ignored);
                    OnInteractEndEvent?.Invoke(input);
                }
            }
        }
        private void PointAt(bool pointedAt)
        {
            byte value = pointedAt ? (byte)1 : (byte)0;
            if (State.PointedAt == value) return;
            State.PointedAt = value;
            PushState();
        }
        public void WasPressed(BasisInput input)
        {
            if (BasisRemotePlayer != null && UserListProvider.ChosenPlayer != BasisRemotePlayer)
            {
                input.PlaySoundEffect("hover", SMModuleAudio.ActiveMenusVolume);
                UserListProvider.OpenPlayer(BasisRemotePlayer);
            }
        }
        public override bool IsInteractingWith(BasisInput input)
        {
            var found = Inputs.FindExcludeExtras(input);
            return found.HasValue && found.Value.GetState() == BasisInteractInputState.Interacting;
        }
        public override bool IsHoveredBy(BasisInput input)
        {
            var found = Inputs.FindExcludeExtras(input);
            return found.HasValue && found.Value.GetState() == BasisInteractInputState.Hovering;
        }
        public override void InputUpdate()
        {
        }
        public override bool IsInteractTriggered(BasisInput input)
        {
            // click or mostly triggered
            return HasState(input.CurrentInputState, InputKey);
        }
    }
}
