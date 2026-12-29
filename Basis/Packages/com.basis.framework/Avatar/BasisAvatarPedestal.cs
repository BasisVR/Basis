using Basis.BasisUI;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Threading;
using UnityEngine;

/// <summary>
/// Basis Avatar Pedestal for showing off and allowing loading of an avatar.
/// Provides interaction logic, avatar loading, collider creation, and UI handling.
/// </summary>
public class BasisAvatarPedestal : BasisInteractableObject
{
    /// <summary>
    /// Defines how the avatar is loaded (by reference, bundle, etc.).
    /// </summary>
    public BasisLoadMode LoadMode;

    /// <summary>
    /// Reference to the avatar displayed or instantiated on the pedestal.
    /// </summary>
    public BasisAvatar Avatar;

    /// <summary>
    /// Unique identifier for this pedestal instance.
    /// </summary>
    [HideInInspector]
    public string UniqueID;

    public ShowAvatarOnPedestal ShowAvatarMode = ShowAvatarOnPedestal.uploadedImage;
    /// <summary>
    /// Determines if the avatar should be shown visibly on the pedestal.
    /// </summary>
    public enum ShowAvatarOnPedestal
    {
        RealAvatar,
        uploadedImage,
        None
    }

    /// <summary>
    /// Flag to prevent multiple press interactions being triggered in quick succession.
    /// </summary>
    [HideInInspector]
    public bool WasJustPressed = false;

    /// <summary>
    /// Bundle definition used for loading an avatar when not using direct references.
    /// </summary>
    public BasisLoadableBundle LoadableBundle;

    /// <summary>
    /// Progress report object for monitoring loading operations.
    /// </summary>
    [System.NonSerialized] public BasisProgressReport BasisProgressReport;

    /// <summary>
    /// Cancellation token for aborting async avatar loading operations.
    /// </summary>
    [System.NonSerialized] public CancellationToken cancellationToken;

    /// <summary>
    /// Animator controller applied to pedestal avatars.
    /// </summary>
    public RuntimeAnimatorController PedestalAnimatorController;

    /// <summary>
    /// Unity Start callback. Initializes the progress report and begins setup.
    /// </summary>
    public void Start()
    {
        BasisProgressReport = new BasisProgressReport();
        Initialize();
    }
    /// <summary>
    /// if we successfully load a image of the avatar it will be referencable here.
    /// </summary>
    public Texture2D LoadedImage;
    /// <summary>
    /// Fallback image if we fail to load a image
    /// </summary>
    public Texture2D FallBackImage;
    /// <summary>
    /// renderer being used to show loaded image
    /// </summary>
    public Renderer Renderer;
    /// <summary>
    /// material gets duplicated before adding image.
    /// </summary>
    public bool MaterialGetsCopied = true;
    /// <summary>
    /// Initializes the pedestal by loading or showing the avatar, 
    /// and creating its collider for interaction.
    /// </summary>
    public async void Initialize()
    {
        MarkBundleSource();
        switch (LoadMode)
        {
            case BasisLoadMode.ByGameobjectReference:
                if (ShowAvatarMode == ShowAvatarOnPedestal.RealAvatar)
                {
                    Avatar.gameObject.SetActive(true);
                }
                else
                {
                    Avatar.gameObject.SetActive(false);
                }
                Avatar.Animator.runtimeAnimatorController = PedestalAnimatorController;
                break;
            default:
                {
                    switch (ShowAvatarMode)
                    {
                        case ShowAvatarOnPedestal.RealAvatar:
                            {
                                transform.GetPositionAndRotation(out Vector3 Position, out Quaternion Rotation);
                                GameObject CreatedCopy = await BasisLoadHandler.LoadGameObjectBundle(BasisDeviceManagement.Instance.CreationGameobject,
                                    LoadableBundle, true, BasisProgressReport, cancellationToken,
                                    Position, Rotation, Vector3.one, false, BundledContentHolder.Selector.Prop, transform,true);

                                if (CreatedCopy.TryGetComponent(out Avatar))
                                {
                                    Avatar.Animator.runtimeAnimatorController = PedestalAnimatorController;
                                }

                                break;
                            }

                        case ShowAvatarOnPedestal.uploadedImage:
                            BasisTrackedBundleWrapper wrapper = new BasisTrackedBundleWrapper
                            {
                                LoadableBundle = LoadableBundle
                            };
                            try
                            {
                                if (LoadableBundle.UnlockPassword == BasisBeeConstants.DefaultAvatar)
                                {
                                    LoadedImage = FallBackImage;
                                }
                                else
                                {
                                    await BasisBeeManagement.HandleMetaOnlyLoad(wrapper, BasisProgressReport, cancellationToken);
                                    if (wrapper.LoadableBundle.BasisBundleConnector.ImageBase64 != null)
                                    {
                                        Texture2D uploaded = await BasisTextureCompression.FromPngBytesAsync(wrapper.LoadableBundle.BasisBundleConnector.ImageBase64);
                                        if (this == null)
                                        {
                                            Texture.Destroy(uploaded);
                                            return;
                                        }
                                        LoadedImage = uploaded;
                                    }
                                    else
                                    {
                                        LoadedImage = FallBackImage;
                                    }
                                }
                                if (Renderer != null && Renderer.sharedMaterial != null)
                                {
                                    if (MaterialGetsCopied)
                                    {
                                        Renderer.material.mainTexture = LoadedImage;
                                    }
                                    else
                                    {
                                        Renderer.sharedMaterial.mainTexture = LoadedImage;
                                    }
                                }
                            }
                            catch (Exception E)
                            {
                                BasisDebug.LogError(E);
                                BasisLoadHandler.RemoveDiscInfo(LoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation);
                                return;
                            }
                            break;
                    }
                    break;
                }
        }
        CreateCollider(1.5f);
    }
    public override void OnDestroy()
    {
        if(LoadedImage != null && LoadedImage != FallBackImage)
        {
           Texture.Destroy(LoadedImage);
        }
        base.OnDestroy();
    }
    /// <summary>
    /// Creates or updates a capsule collider for interaction detection.
    /// </summary>
    /// <param name="Height">Height of the capsule collider.</param>
    public void CreateCollider(float Height = 1.6f)
    {
        if (!TryGetComponent<CapsuleCollider>(out CapsuleCollider capsule))
        {
            capsule = gameObject.AddComponent<CapsuleCollider>();
        }

        capsule.center = new Vector3(0, 1f, 0);
        capsule.height = Height;
        capsule.radius = 0.25f;
        capsule.direction = 1; // Y axis

        BasisDebug.Log($"CapsuleCollider added: Height={Height}, Center={capsule.center}");
        UniqueID = BasisGenerateUniqueID.GenerateUniqueID();
    }

    /// <summary>
    /// Handles the press interaction to trigger avatar swapping logic.
    /// </summary>
    public void WasPressed()
    {
        if(Avatar == null && ShowAvatarMode == ShowAvatarOnPedestal.RealAvatar)
        {
            BasisDebug.LogError("Avatar Was null!");
            return;
        }
        if (UniqueID != BasisLocalPlayer.Instance.AvatarMetaData.BasisRemoteBundleEncrypted.RemoteBeeFileLocation)
        {
            LocalAvatarLoad();
        }
    }

    /// <summary>
    /// The bundle address of a pedestal is content, so it is a download address. Only an address
    /// saved in the creator's own open scene may name a file of the creator.
    /// </summary>
    public void MarkBundleSource()
    {
        if (LoadMode == BasisLoadMode.ByGameobjectReference || LoadableBundle?.BasisRemoteBundleEncrypted == null || IsSavedInProjectScene())
        {
            return;
        }
        LoadableBundle.BasisRemoteBundleEncrypted.IsNetworkSourced = true;
    }

    private bool IsSavedInProjectScene()
    {
#if UNITY_EDITOR
        string path = gameObject.scene.path;
        string address = LoadableBundle.BasisRemoteBundleEncrypted.RemoteBeeFileLocation;
        if (!BasisIOManagement.IsLocalBeeUrl(address) || BasisWorldSceneGate.IsClaimed(gameObject.scene) || string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            return false;
        }
        string escaped = address.Replace("\\", "\\\\");
        foreach (string line in System.IO.File.ReadLines(path))
        {
            if (line.IndexOf(address, StringComparison.Ordinal) >= 0 || line.IndexOf(escaped, StringComparison.Ordinal) >= 0)
            {
                return true;
            }
        }
        return false;
#else
        return false;
#endif
    }

    private bool asking;

    /// <summary>
    /// Asks the user, then loads the avatar the question was about.
    /// </summary>
    public void LocalAvatarLoad()
    {
        if (asking || WasJustPressed)
        {
            return;
        }
        BasisMainMenu.Open();
        if (!BasisMainMenu.Instance || (BasisMainMenu.Instance.Dialogue && !BasisMainMenu.Instance.Dialogue.IsReleased))
        {
            return;
        }
        MarkBundleSource();
        BasisLoadMode mode = LoadMode;
        BasisAvatar avatar = Avatar;
        BasisLoadableBundle bundle = mode == BasisLoadMode.ByGameobjectReference ? null : CopyForLoad(LoadableBundle);
        asking = true;
        WasJustPressed = true;
        BasisMainMenu.Instance.OpenDialogue(BasisLocalization.Get("avatarPedestal.title"), "Do You Want To Swap Into This Avatar?", "yes", "no", value => Answered(value, mode, avatar, bundle), category: BasisNotificationCategory.Avatar);
    }

    /// <summary>
    /// The bundle as it is now. Later changes to the pedestal do not reach it.
    /// </summary>
    public static BasisLoadableBundle CopyForLoad(BasisLoadableBundle source)
    {
        return new BasisLoadableBundle
        {
            UnlockPassword = source.UnlockPassword,
            BasisRemoteBundleEncrypted = source.BasisRemoteBundleEncrypted?.Clone(),
            BasisBundleConnector = source.BasisBundleConnector,
        };
    }

    private async void Answered(bool accepted, BasisLoadMode mode, BasisAvatar avatar, BasisLoadableBundle bundle)
    {
        if (!asking)
        {
            return;
        }
        asking = false;
        try
        {
            if (!accepted)
            {
                return;
            }
            if (mode == BasisLoadMode.ByGameobjectReference)
            {
                bundle = CopyAvatar(avatar);
            }
            await BasisLocalPlayer.Instance.CreateAvatarFromMode(mode, bundle);
        }
        catch (Exception e)
        {
            BasisDebug.LogError(e);
        }
        finally
        {
            WasJustPressed = false;
        }
    }

    private BasisLoadableBundle CopyAvatar(BasisAvatar avatar)
    {
        RuntimeAnimatorController copy = avatar.Animator.runtimeAnimatorController;
        avatar.Animator.runtimeAnimatorController = null;
        BasisLoadableBundle bundle = new BasisLoadableBundle
        {
            LoadableGameobject = new BasisLoadableGameobject() { InSceneItem = GameObject.Instantiate(avatar.gameObject) },
            BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle { RemoteBeeFileLocation = UniqueID },
        };
        bundle.LoadableGameobject.InSceneItem.transform.parent = null;
        avatar.Animator.runtimeAnimatorController = copy;
        LoadableBundle = bundle;
        return bundle;
    }

    /// <inheritdoc/>
    public override bool CanHover(BasisInput input)
    {
        return InteractableEnabled &&
            Inputs.IsInputAdded(input) &&
            input.TryGetRole(out BasisBoneTrackedRole role) &&
            Inputs.TryGetByRole(role, out BasisInputWrapper found) &&
            found.GetState() == BasisInteractInputState.Ignored &&
            IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange);
    }

    /// <inheritdoc/>
    public override bool CanInteract(BasisInput input)
    {
        return InteractableEnabled &&
            Inputs.IsInputAdded(input) &&
            input.TryGetRole(out BasisBoneTrackedRole role) &&
            Inputs.TryGetByRole(role, out BasisInputWrapper found) &&
            found.GetState() == BasisInteractInputState.Hovering &&
            IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange);
    }

    /// <inheritdoc/>
    public override void OnHoverStart(BasisInput input)
    {
        var found = Inputs.FindExcludeExtras(input);
        if (found != null && found.Value.GetState() != BasisInteractInputState.Ignored)
            BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " input state is not ignored OnHoverStart, this shouldn't happen");
        var added = Inputs.ChangeStateByRole(found.Value.Role, BasisInteractInputState.Hovering);
        if (!added)
            BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " did not find role for input on hover");

        OnHoverStartEvent?.Invoke(input);
        ShowOutline();
        HighlightObject(true);
    }

    /// <inheritdoc/>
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
            HideOutline(role);
            HighlightObject(false);
        }
    }

    /// <inheritdoc/>
    public override void OnInteractStart(BasisInput input)
    {
        if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
        {
            if (wrapper.GetState() == BasisInteractInputState.Hovering)
            {
                WasPressed();
                OnInteractStartEvent?.Invoke(input);
            }
            else
            {
                Debug.LogWarning("Input source interacted with ReparentInteractable without highlighting first.");
            }
        }
        else
        {
            BasisDebug.LogWarning(nameof(BasisPickupInteractable) + " did not find role for input on Interact start");
        }
    }

    /// <inheritdoc/>
    public override void OnInteractEnd(BasisInput input)
    {
        if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
        {
            if (wrapper.GetState() == BasisInteractInputState.Interacting)
            {
                Inputs.ChangeStateByRole(wrapper.Role, BasisInteractInputState.Ignored);
                WasPressed();
                OnInteractEndEvent?.Invoke(input);
            }
        }
    }

    /// <inheritdoc/>
    protected override Renderer[] OutlineRenderers()
    {
        if (ShowAvatarMode == ShowAvatarOnPedestal.RealAvatar)
        {
            return Avatar != null ? Avatar.GetComponentsInChildren<Renderer>() : null;
        }
        return Renderer != null ? new[] { Renderer } : null;
    }

    /// <summary>
    /// Highlights or unhighlights the pedestal object.
    /// Override to implement visuals (currently empty).
    /// </summary>
    /// <param name="IsHighlighted">Whether the object should be highlighted.</param>
    public void HighlightObject(bool IsHighlighted)
    {
    }

    /// <inheritdoc/>
    public override bool IsInteractingWith(BasisInput input)
    {
        var found = Inputs.FindExcludeExtras(input);
        return found.HasValue && found.Value.GetState() == BasisInteractInputState.Interacting;
    }

    /// <inheritdoc/>
    public override bool IsHoveredBy(BasisInput input)
    {
        var found = Inputs.FindExcludeExtras(input);
        return found.HasValue && found.Value.GetState() == BasisInteractInputState.Hovering;
    }

    /// <inheritdoc/>
    public override void InputUpdate()
    {
    }

    /// <inheritdoc/>
    public override bool IsInteractTriggered(BasisInput input)
    {
        return HasState(input.CurrentInputState, InputKey);
    }
}
