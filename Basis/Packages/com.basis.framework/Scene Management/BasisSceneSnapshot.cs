using System;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A picture of the world as the local player sees it, put in front of the view while worlds are swapped, then faded out.
/// <para>
/// One cubemap is taken at each eye (a single one on desktop) of everything but the Basis UI and the players. It is drawn at
/// the pose it was taken at in the player's local space: teleporting does not move it, the head still turns and moves in it.
/// If the head moves too far from where it was, the picture is dropped at once.
/// </para>
/// <para>
/// The UI and the players are not under it: while it is shown they are drawn by an overlay camera on top of the main
/// camera's view, picked by layer.
/// </para>
/// </summary>
[AutoStaticsCleanup]
public static partial class BasisSceneSnapshot
{
    public const float Seconds = 0.5f;

    /// <summary>A picture of the world that was held longer than this means whatever asked for it got stuck.</summary>
    private const float MaximumHeldSeconds = 30f;
    /// <summary>The fade out waits for this many frames in a row shorter than <see cref="CalmFrameSeconds"/>.</summary>
    private const int CalmFrames = 5;
    private const float CalmFrameSeconds = 0.1f;
    private const float MaximumSettleSeconds = 5f;
    /// <summary>No frame moves the fade further than this, so a hitch cannot swallow it.</summary>
    private const float LongestFadeStepSeconds = 1f / 30f;
    /// <summary>The head may be this far from where the picture was taken (in metres) before the picture is dropped.</summary>
    public const float StrayMeters = 0.5f;
    /// <summary>The picture is taken to be on a sphere this big around the eye, so that head movement shifts it a little.</summary>
    private const float SphereRadiusMeters = 10f;
    private const int FaceSize = 1024;
    private const int MobileFaceSize = 512;
    /// <summary>Taking the faces costs a render each, so they are spread over frames.</summary>
    private const int FacesPerFrame = 2;
    /// <summary>Half the width of a face at distance 1: the faces are 92 degrees wide so that seams are not sampled.</summary>
    private const float FaceHalfTan = 1.0355f;

    private const string ShaderAddress = "Packages/com.basis.framework/Rendering/BasisSceneSnapshot.shader";
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SnapshotId = Shader.PropertyToID("_Snapshot");
    private static readonly int PresentToCaptureId = Shader.PropertyToID("_PresentToCapture");
    private static readonly int EyeLeftId = Shader.PropertyToID("_EyeLeft");
    private static readonly int EyeRightId = Shader.PropertyToID("_EyeRight");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int StereoId = Shader.PropertyToID("_Stereo");
    private static readonly int FaceHalfTanId = Shader.PropertyToID("_FaceHalfTan");

    // Must be the same table as in the shader.
    [NoAutoStaticsCleanup] private static readonly Vector3[] FaceForward =
    {
        Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
    };
    [NoAutoStaticsCleanup] private static readonly Vector3[] FaceUp =
    {
        Vector3.up, Vector3.up, Vector3.back, Vector3.forward, Vector3.up, Vector3.up,
    };

    private static Material material;
    private static Mesh quad;
    private static bool preparing;

    /// <summary>A picture, and where it was taken.</summary>
    private sealed class Picture
    {
        public RenderTexture Texture;
        public bool Stereo;
        public int SliceCount;
        public Vector3 EyeLeft;
        public Vector3 EyeRight;
        public Vector3 RootPosition;
        public Quaternion RootRotation;
        /// <summary>
        /// The root's rotation now that stands for its rotation in the picture. Only teleports change it: any other turn of
        /// the root (snap turn, smooth turn) is the player looking around, and shows another part of the picture.
        /// </summary>
        public Quaternion AnchorRotation;
    }

    /// <summary>The one in front of the view.</summary>
    private static Picture shown;
    /// <summary>The one being taken, over a few frames. It replaces the one shown.</summary>
    private static Picture taking;
    private static int nextSlice;
    private static RenderTexture faceTarget;
    private static UniversalRenderPipeline.SingleCameraRequest faceRequest;
    private static GameObject captureObject;
    private static Camera captureCamera;

    // The root as last seen, to know what a teleport changed.
    private static Vector3 lastRootPosition;
    private static Quaternion lastRootRotation;
    private static int teleportFrame;
    // The head is not judged to have strayed while the camera catches up with a teleport.
    private const int TeleportGraceFrames = 3;

    // The fade.
    private static float alpha;
    private static bool fading;
    private static float duration = Seconds;
    private static float heldSince;
    private static int calmFrames;
    private static bool holding;
    private static float holdingSince;
    private static TaskCompletionSource<bool> taken;

    // Players and UI on top.
    private static GameObject overlayObject;
    private static Camera overlayCamera;
    private static UniversalAdditionalCameraData overlayData;
    private static bool overlayOn;
    private static Camera overlayMain;
    private static UniversalAdditionalCameraData overlayMainData;
    private static int mainMaskBefore;
    private static int mainMaskSet;
    private static bool warnedNoOverlay;

    /// <summary>True while a picture is being taken, or is in front of the view.</summary>
    public static bool Covering => shown != null || taking != null;

    /// <summary>What is in the picture's way: the Basis UI and the players, local and remote. Chosen by layer only.</summary>
    private static int OverlayMask()
    {
        int mask = 0;
        mask |= Bit(BasisLayerMapper.LocalAvatarLayer);
        mask |= Bit(BasisLayerMapper.RemoteAvatarLayer);
        mask |= Bit(BasisLayerMapper.HandHeldCameraUILayer);
        mask |= Bit(LayerMask.NameToLayer("UI"));
        mask |= Bit(LayerMask.NameToLayer("OverlayUI"));
        return mask;
    }

    private static int Bit(int layer) => layer >= 0 && layer < 32 ? 1 << layer : 0;

    /// <summary>
    /// Loads what the picture is drawn with. To be called at startup: a picture is often asked for while a scene is held
    /// back from activating, and nothing loads until it is let go.
    /// </summary>
    public static async void Prepare()
    {
        if (preparing || material != null)
        {
            return;
        }
        preparing = true;
        try
        {
            Shader shader = await Addressables.LoadAssetAsync<Shader>(ShaderAddress).Task;
            if (shader == null)
            {
                BasisDebug.LogError("BasisSceneSnapshot shader is missing.", BasisDebug.LogTag.Scene);
                return;
            }
            quad = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            quad.vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"BasisSceneSnapshot could not load its shader: {e}", BasisDebug.LogTag.Scene);
        }
        finally
        {
            preparing = false;
        }
    }

    /// <summary>
    /// Takes a picture of the world and puts it in front of the view. Completes once it is there, or at once when no picture
    /// can be taken: the world then changes without anything in front of it.
    /// <para>If a picture is fading out, the new one is taken of what is on the display: the world with the old one over it.</para>
    /// </summary>
    public static Task Cover()
    {
        if (!Application.isPlaying)
        {
            return Task.CompletedTask;
        }
        if (taking == null)
        {
            if (shown != null && alpha >= 1f)
            {
                // It still hides everything, so it will do.
                fading = false;
                heldSince = Time.unscaledTime;
                return Task.CompletedTask;
            }
            if (!BeginCapture())
            {
                return Task.CompletedTask;
            }
        }
        taken ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        return taken.Task;
    }

    /// <summary>Fades the picture out. Waits first for the frames to be smooth, so that a hitch does not hide it.</summary>
    public static void FadeOut(float seconds = Seconds)
    {
        if (taking != null)
        {
            // Not wanted any more. One that was fading out goes on doing so.
            StopTaking();
        }
        if (shown == null || fading)
        {
            return;
        }
        fading = true;
        duration = Mathf.Max(seconds, 0.01f);
        // What is behind it may still be hitching.
        holding = true;
        holdingSince = Time.unscaledTime;
        calmFrames = 0;
    }

    #region Taking the picture

    private static bool BeginCapture()
    {
        Camera main = BasisLocalCameraDriver.CameraInstance;
        BasisLocalPlayer player = BasisLocalPlayer.Instance;
        if (material == null || main == null || player == null || !BasisLocalCameraDriver.HasInstance || !CanStackOverlay())
        {
            return false;
        }
        try
        {
            bool stereo = main.stereoEnabled;
            Vector3 eyeLeft = BasisLocalCameraDriver.LeftEyeWorldPosition();
            RememberRoot();
            taking = new Picture
            {
                Stereo = stereo,
                SliceCount = stereo ? 12 : 6,
                EyeLeft = eyeLeft,
                EyeRight = stereo ? BasisLocalCameraDriver.RightEyeWorldPosition() : eyeLeft,
                RootPosition = lastRootPosition,
                RootRotation = lastRootRotation,
                AnchorRotation = lastRootRotation,
            };
            nextSlice = 0;
            BasisLocalPlayer.OnTeleportEvent -= OnTeleported;
            BasisLocalPlayer.OnTeleportEvent += OnTeleported;
            int size = Application.isMobilePlatform ? MobileFaceSize : FaceSize;
            taking.Texture = new RenderTexture(new RenderTextureDescriptor(size, size, GraphicsFormat.B10G11R11_UFloatPack32, 0)
            {
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = taking.SliceCount,
                useMipMap = false,
                autoGenerateMips = false,
            })
            { name = "BasisSceneSnapshot", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            taking.Texture.Create();
            faceTarget = new RenderTexture(new RenderTextureDescriptor(size, size, GraphicsFormat.B10G11R11_UFloatPack32, 24)
            {
                useMipMap = false,
                autoGenerateMips = false,
            })
            { name = "BasisSceneSnapshotFace", hideFlags = HideFlags.HideAndDontSave };
            faceTarget.Create();
            faceRequest = new UniversalRenderPipeline.SingleCameraRequest { destination = faceTarget };
            BuildCaptureCamera(main);
            BuildOverlayCamera();
            return true;
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"BasisSceneSnapshot could not start: {e}", BasisDebug.LogTag.Scene);
            StopTaking();
            return false;
        }
    }

    /// <summary>The players and the UI are put on top by an overlay camera, so the main camera's renderer must take one.</summary>
    private static bool CanStackOverlay()
    {
        UniversalAdditionalCameraData data = BasisLocalCameraDriver.Instance.CameraData;
        if (data != null && data.renderType == CameraRenderType.Base
            && data.scriptableRenderer != null
            && (data.scriptableRenderer.SupportedCameraStackingTypes() & 1 << (int)CameraRenderType.Overlay) != 0)
        {
            return true;
        }
        if (!warnedNoOverlay)
        {
            warnedNoOverlay = true;
            BasisDebug.LogWarning("The main camera cannot stack an overlay camera, so no picture is taken of the world.", BasisDebug.LogTag.Scene);
        }
        return false;
    }

    private static void BuildCaptureCamera(Camera main)
    {
        // Built bare, as the mirrors are: CopyFrom would hand over the XR settings of the main camera.
        captureObject = new GameObject("BasisSceneSnapshotCamera") { hideFlags = HideFlags.HideAndDontSave };
        captureCamera = captureObject.AddComponent<Camera>();
        captureCamera.enabled = false;
        captureCamera.stereoTargetEye = StereoTargetEyeMask.None;
        captureCamera.allowHDR = true;
        captureCamera.allowMSAA = false;
        captureCamera.aspect = 1f;
        captureCamera.fieldOfView = 2f * Mathf.Atan(FaceHalfTan) * Mathf.Rad2Deg;
        captureCamera.nearClipPlane = main.nearClipPlane;
        captureCamera.farClipPlane = main.farClipPlane;
        captureCamera.clearFlags = main.clearFlags;
        captureCamera.backgroundColor = main.backgroundColor;
        // Everything the main camera draws, but the UI and the players.
        captureCamera.cullingMask = main.cullingMask & ~(OverlayMask() | Bit(LayerMask.NameToLayer("Player")));
        UniversalAdditionalCameraData captureData = captureObject.AddComponent<UniversalAdditionalCameraData>();
        captureData.allowXRRendering = false;
        // Without post processing: the picture is drawn into the main camera's own, so it must not be graded twice.
        captureData.renderPostProcessing = false;
        captureData.antialiasing = AntialiasingMode.None;
        captureData.renderShadows = true;
        // As for the mirrors: asking for depth keeps the intermediate attachments, without which the target comes back empty.
        captureData.requiresDepthOption = CameraOverrideOption.On;
        UniversalAdditionalCameraData mainData = BasisLocalCameraDriver.Instance.CameraData;
        captureData.volumeLayerMask = mainData.volumeLayerMask;
        captureData.volumeTrigger = mainData.volumeTrigger != null ? mainData.volumeTrigger : main.transform;
    }

    /// <returns>False when the picture cannot be taken.</returns>
    private static bool StepCapture()
    {
        if (BasisLocalCameraDriver.CameraInstance == null || captureCamera == null || taking.Texture == null || faceTarget == null
            || !UniversalRenderPipeline.SupportsRenderRequest(captureCamera, faceRequest))
        {
            return false;
        }
        if (shown != null)
        {
            // The old one is on the display, so it belongs in the new one. Once a frame: it stays queued for all its faces.
            Draw(captureCamera);
        }
        Transform cameraTransform = captureCamera.transform;
        for (int count = 0; count < FacesPerFrame && nextSlice < taking.SliceCount; count++)
        {
            bool left = nextSlice < 6;
            int face = nextSlice % 6;
            Vector3 eye = left ? taking.EyeLeft : taking.EyeRight;
            cameraTransform.SetPositionAndRotation(eye, Quaternion.LookRotation(FaceForward[face], FaceUp[face]));
            if (shown != null)
            {
                // This camera is not a stereo one: the shader takes it for the left eye.
                material.SetVector(EyeLeftId, left ? shown.EyeLeft : shown.EyeRight);
                material.SetMatrix(PresentToCaptureId, PresentToCapture(shown, eye));
            }
            UniversalRenderPipeline.SubmitRenderRequest(captureCamera, faceRequest);
            Graphics.CopyTexture(faceTarget, 0, 0, taking.Texture, nextSlice, 0);
            nextSlice++;
        }
        if (nextSlice < taking.SliceCount)
        {
            return true;
        }
        // The whole picture at once: it looks like what it hides, so there is nothing to fade in.
        ReleaseTexture(shown);
        shown = taking;
        taking = null;
        alpha = 1f;
        fading = false;
        holding = false;
        heldSince = Time.unscaledTime;
        StopTaking();
        return true;
    }

    #endregion

    /// <summary>Moves the fade on and draws it. Called every frame by BasisEventDriver.</summary>
    public static void Simulate(float unscaledDeltaTime)
    {
        if (!Covering)
        {
            return;
        }
        RememberRoot();
        if (taking != null)
        {
            bool possible = false;
            try
            {
                possible = StepCapture();
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"The picture of the world failed: {e}", BasisDebug.LogTag.Scene);
            }
            if (!possible)
            {
                // Whoever waits for it is let go: the world changes without it.
                BasisDebug.LogWarning("No picture could be taken of the world.", BasisDebug.LogTag.Scene);
                Drop();
                return;
            }
        }
        if (shown == null)
        {
            return;
        }
        if (Strayed())
        {
            BasisDebug.Log("The head moved too far from where the picture of the old world was taken, so it is dropped.", BasisDebug.LogTag.Scene);
            DropShown();
            return;
        }
        if (!fading)
        {
            if (Time.unscaledTime - heldSince > MaximumHeldSeconds)
            {
                BasisDebug.LogWarning("The picture of the old world was held too long, fading it out.", BasisDebug.LogTag.Scene);
                FadeOut();
            }
        }
        else if (taking == null)
        {
            // While it is being taken into a new one it stays as it is, for all the faces to agree.
            if (holding)
            {
                calmFrames = unscaledDeltaTime < CalmFrameSeconds ? calmFrames + 1 : 0;
                holding = calmFrames < CalmFrames && Time.unscaledTime - holdingSince < MaximumSettleSeconds;
            }
            if (!holding)
            {
                alpha = Mathf.MoveTowards(alpha, 0f, Mathf.Min(unscaledDeltaTime, LongestFadeStepSeconds) / duration);
            }
            if (alpha <= 0f)
            {
                DropShown();
                return;
            }
        }
        if (UpdateOverlay())
        {
            Draw(overlayMain);
        }
    }

    /// <summary>
    /// The map from the world now to the world as it was when the picture was taken. A teleport does not turn the picture;
    /// looking around and turning do move the view within it. Walking does not move it.
    /// </summary>
    private static Matrix4x4 PresentToCapture(Picture picture, Vector3 cameraPosition)
    {
        Quaternion turn = picture.RootRotation * Quaternion.Inverse(picture.AnchorRotation);
        return Matrix4x4.TRS(HeadInCapture(picture, cameraPosition) - turn * cameraPosition, turn, Vector3.one);
    }

    /// <summary>Where the head is in the picture's world, going by the player's local space.</summary>
    private static Vector3 HeadInCapture(Picture picture, Vector3 cameraPosition)
    {
        if (!picture.Stereo)
        {
            // There is no head to track on desktop, and a third-person camera orbits: it stays in the middle of the picture.
            return picture.EyeLeft;
        }
        return picture.RootPosition + picture.RootRotation * (Quaternion.Inverse(lastRootRotation) * (cameraPosition - lastRootPosition));
    }

    private static bool Strayed()
    {
        Camera main = BasisLocalCameraDriver.CameraInstance;
        if (main == null || BasisLocalPlayer.Instance == null)
        {
            return true;
        }
        if (Time.frameCount - teleportFrame <= TeleportGraceFrames)
        {
            return false;
        }
        Vector3 head = HeadInCapture(shown, main.transform.position);
        return (head - (shown.EyeLeft + shown.EyeRight) * 0.5f).sqrMagnitude > StrayMeters * StrayMeters;
    }

    private static void RememberRoot()
    {
        BasisLocalPlayer player = BasisLocalPlayer.Instance;
        if (player != null)
        {
            player.transform.GetPositionAndRotation(out lastRootPosition, out lastRootRotation);
        }
    }

    /// <summary>Queues the picture for this camera. Its map is set when the camera renders.</summary>
    private static void Draw(Camera camera)
    {
        material.SetFloat(AlphaId, alpha);
        material.SetTexture(SnapshotId, shown.Texture);
        material.SetVector(EyeLeftId, shown.EyeLeft);
        material.SetVector(EyeRightId, shown.EyeRight);
        material.SetFloat(RadiusId, SphereRadiusMeters);
        material.SetFloat(StereoId, shown.Stereo ? 1f : 0f);
        material.SetFloat(FaceHalfTanId, FaceHalfTan);
        RenderParams parameters = new RenderParams(material)
        {
            camera = camera,
            worldBounds = new Bounds(camera.transform.position, Vector3.one * 1000f),
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
        };
        Graphics.RenderMesh(parameters, quad, 0, Matrix4x4.identity);
    }

    #region Players and UI on top

    private static void BuildOverlayCamera()
    {
        if (overlayCamera != null)
        {
            return;
        }
        overlayObject = new GameObject("BasisSceneSnapshotOverlayCamera") { hideFlags = HideFlags.HideAndDontSave };
        overlayCamera = overlayObject.AddComponent<Camera>();
        overlayCamera.enabled = false;
        overlayData = overlayObject.AddComponent<UniversalAdditionalCameraData>();
        overlayData.renderType = CameraRenderType.Overlay;
    }

    /// <summary>
    /// While the picture is up the main camera leaves out the players and the UI, and an overlay camera on top of it draws
    /// only those. Both are chosen by layer. Keeps that camera like the main one.
    /// </summary>
    /// <returns>False when there is no camera to draw with.</returns>
    private static bool UpdateOverlay()
    {
        Camera main = BasisLocalCameraDriver.CameraInstance;
        if (overlayOn && main != overlayMain)
        {
            RemoveOverlay();
        }
        if (main == null || overlayCamera == null || !BasisLocalCameraDriver.HasInstance)
        {
            return false;
        }
        if (!overlayOn)
        {
            overlayMain = main;
            overlayMainData = BasisLocalCameraDriver.Instance.CameraData;
            overlayObject.transform.SetParent(main.transform, false);
            overlayCamera.enabled = true;
            mainMaskBefore = main.cullingMask;
            overlayCamera.cullingMask = mainMaskBefore & OverlayMask();
            mainMaskSet = mainMaskBefore & ~OverlayMask();
            main.cullingMask = mainMaskSet;
            overlayMainData.cameraStack?.Add(overlayCamera);
            RenderPipelineManager.beginCameraRendering += OnCameraBegin;
            RenderPipelineManager.endCameraRendering += OnCameraEnd;
            overlayOn = true;
        }
        UniversalAdditionalCameraData mainData = overlayMainData;
        overlayCamera.stereoTargetEye = main.stereoTargetEye;
        overlayCamera.fieldOfView = main.fieldOfView;
        overlayCamera.nearClipPlane = main.nearClipPlane;
        overlayCamera.farClipPlane = main.farClipPlane;
        overlayCamera.aspect = main.aspect;
        overlayCamera.allowHDR = main.allowHDR;
        overlayCamera.allowMSAA = main.allowMSAA;
        overlayData.allowXRRendering = mainData.allowXRRendering;
        // Post processing of a stack is done by its last camera, with its settings.
        overlayData.renderPostProcessing = mainData.renderPostProcessing;
        overlayData.volumeLayerMask = mainData.volumeLayerMask;
        overlayData.volumeTrigger = mainData.volumeTrigger != null ? mainData.volumeTrigger : main.transform;
        overlayData.antialiasing = mainData.antialiasing;
        overlayData.antialiasingQuality = mainData.antialiasingQuality;
        return true;
    }

    private static void RemoveOverlay()
    {
        if (!overlayOn)
        {
            return;
        }
        overlayOn = false;
        RenderPipelineManager.beginCameraRendering -= OnCameraBegin;
        RenderPipelineManager.endCameraRendering -= OnCameraEnd;
        if (overlayMainData != null)
        {
            overlayMainData.cameraStack?.Remove(overlayCamera);
        }
        // Someone else changed it meanwhile: theirs stands.
        if (overlayMain != null && overlayMain.cullingMask == mainMaskSet)
        {
            overlayMain.cullingMask = mainMaskBefore;
        }
        if (overlayCamera != null)
        {
            overlayCamera.enabled = false;
        }
        overlayMain = null;
        overlayMainData = null;
    }

    /// <summary>
    /// Sets the picture's map from where the main camera really is, then shrinks the head for the overlay camera.
    /// In first person the head is shrunk only while the main camera renders, and put back when it is done, which is before the
    /// overlay camera renders. Left alone, the overlay would draw the whole head with the camera inside it, over everything.
    /// </summary>
    private static void OnCameraBegin(ScriptableRenderContext context, Camera rendering)
    {
        if (ReferenceEquals(rendering, overlayMain))
        {
            // The camera has moved since Simulate, and there may have been a teleport.
            if (shown != null)
            {
                RememberRoot();
                material.SetMatrix(PresentToCaptureId, PresentToCapture(shown, rendering.transform.position));
            }
            return;
        }
        if (!ReferenceEquals(rendering, overlayCamera) || !BasisLocalCameraDriver.HasInstance || BasisLocalCameraDriver.Instance.IsThirdPerson)
        {
            return;
        }
        if (BasisLocalAvatarDriver.Instance != null && BasisLocalAvatarDriver.Mapping.Hashead)
        {
            BasisLocalAvatarDriver.ScaleHeadToZero();
        }
    }

    private static void OnCameraEnd(ScriptableRenderContext context, Camera rendering)
    {
        if (ReferenceEquals(rendering, overlayCamera) && BasisLocalAvatarDriver.Instance != null && BasisLocalAvatarDriver.Mapping.Hashead)
        {
            BasisLocalAvatarDriver.ScaleHeadToNormal();
        }
    }

    #endregion

    #region Ending

    /// <summary>Ends everything at once, with no fade.</summary>
    private static void Drop()
    {
        StopTaking();
        DropShown();
    }

    /// <summary>Takes away the picture in front of the view. One being taken goes on.</summary>
    private static void DropShown()
    {
        RemoveOverlay();
        ReleaseTexture(shown);
        shown = null;
        alpha = 0f;
        fading = false;
        holding = false;
        EndIfIdle();
    }

    private static void OnTeleported()
    {
        BasisLocalPlayer player = BasisLocalPlayer.Instance;
        if (!Covering || player == null)
        {
            return;
        }
        Vector3 previousPosition = lastRootPosition;
        Quaternion previousRotation = lastRootRotation;
        RememberRoot();
        Quaternion turn = lastRootRotation * Quaternion.Inverse(previousRotation);
        if (shown != null)
        {
            shown.AnchorRotation = turn * shown.AnchorRotation;
        }
        if (taking != null)
        {
            taking.AnchorRotation = turn * taking.AnchorRotation;
        }
        teleportFrame = Time.frameCount;
        if (BasisLocalCameraDriver.HasInstance)
        {
            // Otherwise the third-person camera glides over and swings around by itself, and the picture with it.
            BasisLocalCameraDriver.Instance.CarryThirdPerson(previousPosition, lastRootPosition, turn);
        }
    }

    /// <summary>Puts away what a picture is taken with, and the picture if it is unfinished. Lets go of whoever waits for it.</summary>
    private static void StopTaking()
    {
        ReleaseTexture(taking);
        taking = null;
        faceRequest = null;
        if (faceTarget != null)
        {
            faceTarget.Release();
            UnityEngine.Object.Destroy(faceTarget);
            faceTarget = null;
        }
        if (captureObject != null)
        {
            UnityEngine.Object.Destroy(captureObject);
            captureObject = null;
            captureCamera = null;
        }
        taken?.TrySetResult(true);
        taken = null;
        EndIfIdle();
    }

    private static void EndIfIdle()
    {
        if (Covering)
        {
            return;
        }
        BasisLocalPlayer.OnTeleportEvent -= OnTeleported;
        if (overlayObject != null)
        {
            UnityEngine.Object.Destroy(overlayObject);
            overlayObject = null;
            overlayCamera = null;
            overlayData = null;
        }
    }

    private static void ReleaseTexture(Picture picture)
    {
        if (picture != null && picture.Texture != null)
        {
            picture.Texture.Release();
            UnityEngine.Object.Destroy(picture.Texture);
        }
    }

    #endregion
}
