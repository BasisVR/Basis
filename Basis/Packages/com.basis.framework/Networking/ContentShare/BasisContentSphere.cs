using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Networking;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI.UI_Panels;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using static SerializableBasis;

/// <summary>
/// Interactable content share sphere that can be picked up to load content.
/// Follows the BasisAvatarPedestal pattern for interaction and dialogue.
/// </summary>
[AutoStaticsCleanup]
public partial class BasisContentSphere : BasisInteractableObject
{
    public string SphereNetID { get; private set; }
    public string ContentURL { get; private set; }
    public string UnlockPassword { get; private set; }
    public ContentShareType ContentType { get; private set; }
    public ushort CreatorPlayerID { get; private set; }
    public string CreatorUUID { get; private set; }
    public string CreatorDisplayName { get; private set; }
    public bool SharerProtected { get; private set; }
    public bool CanLocalPlayerRemove => BasisContentShareManager.CanLocalPlayerRemove(CreatorPlayerID, SharerProtected);
    public string CreatorSafeDisplayName
    {
        get
        {
            if (BasisNetworkPlayers.GetPlayerById(CreatorPlayerID, out var player) && player?.Player != null && player.Player.UUID == CreatorUUID && !string.IsNullOrEmpty(player.SafeDisplayName))
            {
                return player.SafeDisplayName;
            }
            return BasisRemotePlayer.BuildSafeDisplayName(CreatorDisplayName);
        }
    }

    /// <summary>
    /// Fired when any content sphere is interacted with.
    /// </summary>
    public static Action<BasisContentSphere> OnSphereInteracted;

    private float _bobPhase;
    private Vector3 _restPosition;
    private CancellationTokenSource _metaLoadCts;
    public TextMeshPro Label;
    public Renderer Renderer;
    public int MaterialIndex;
    public static float BobPhaseClock = 1.5f;
    public static float BobPhaseOffset = 0.05f;
    public static float RotationSpeed = 30f;
    public static int MaxTitleNameLength = 24;
    public static float PortalEnterRadius = 0.6f, PortalEnterBelow = 2.2f, PortalEnterAbove = 0.5f, RiftGroundClearance = 0.05f;
    private bool portalOccupied = true;
    private BasisContentSharePortalRift rift;
    public Texture2D texture;
    public void Initialize(string sphereNetID, string contentURL, string unlockPassword, ContentShareType contentType, ushort creatorPlayerID, string creatorUUID, string creatorDisplayName, bool sharerProtected)
    {
        SphereNetID = sphereNetID;
        ContentURL = contentURL;
        UnlockPassword = unlockPassword;
        ContentType = contentType;
        CreatorPlayerID = creatorPlayerID;
        CreatorUUID = creatorUUID;
        CreatorDisplayName = creatorDisplayName;
        SharerProtected = sharerProtected;
        InteractRange = 2f;
        _restPosition = transform.position;

        // Server shares carry a connection string in ContentURL — there's no
        // bundle to introspect, so skip the metadata fetch and just show the
        // address as the label. Inline payloads carry the content itself and
        // have nothing to fetch either.
        if (contentType == ContentShareType.Server || contentType == ContentShareType.Portal)
        {
            ApplyLocalLabel(ServerAddressLabel());
            if (contentType == ContentShareType.Portal && ContentSharePortal.TryRead(unlockPassword, out _, out ContentSharePortal.Style style) && style == ContentSharePortal.Style.Rift) BuildRift();
        }
        else if (ContentSharePayload.IsPayloadType(contentType))
        {
            ApplyLocalLabel(BasisContentSharePayloadRegistry.Describe(contentType, ContentURL));
        }
        else
        {
            _metaLoadCts = new CancellationTokenSource();
            _ = LoadMetadataImageAsync(_metaLoadCts.Token);
            Label.text = GetContentTypeName();
        }

        if (Label != null)
        {
            BasisContentSphereBillboardDriver.Register(Label.transform);
        }
    }

    private void BuildRift()
    {
        Material source = Renderer != null ? Renderer.sharedMaterials[Mathf.Clamp(MaterialIndex, 0, Renderer.sharedMaterials.Length - 1)] : null;
        if (source == null) return;
        Renderer labelRenderer = Label != null ? Label.GetComponent<Renderer>() : null;
        foreach (Renderer child in GetComponentsInChildren<Renderer>(true))
        {
            if (child != labelRenderer) child.enabled = false;
        }
        foreach (Collider child in GetComponentsInChildren<Collider>(true)) child.enabled = false;
        transform.rotation = Quaternion.identity;
        rift = BasisContentSharePortalRift.Create(transform, source);
        float extent = (BasisContentSharePortalRift.Radius + BasisContentSharePortalRift.RimWidth + BasisContentSharePortalRift.RimJitter) * transform.lossyScale.y;
        float groundY = Physics.Raycast(_restPosition + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : _restPosition.y - 0.25f;
        Vector3 center = new Vector3(_restPosition.x, Mathf.Max(_restPosition.y, groundY + extent + RiftGroundClearance), _restPosition.z);
        rift.transform.position = center;
        RefreshColliders();
        if (Label != null) Label.transform.position = center + Vector3.up * (extent + 0.2f);
    }
    private string ServerAddressLabel()
    {
        string display = ContentURL ?? string.Empty;
        if (SavedServerStore.TryParseConnectionString(display, out string addr, out ushort port, out bool _, out string _))
        {
            display = $"{addr}:{port}";
        }
        return display;
    }

    /// <summary>
    /// Labels and colours a sphere whose content never leaves the message, so there is no bundle
    /// metadata to wait on. A detail of null leaves just the type name.
    /// </summary>
    private void ApplyLocalLabel(string detail)
    {
        if (Label != null)
        {
            Label.text = string.IsNullOrEmpty(detail)
                ? GetContentTypeName()
                : $"{GetContentTypeName()}\n{LabelName(detail)}";
        }

        if (Renderer != null)
        {
            // Solid type color, no atlas texture lookup needed.
            texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, GetTypeColor());
            texture.Apply();
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            Renderer.GetPropertyBlock(block, MaterialIndex);
            block.SetTexture("_MainTex", texture);
            block.SetTexture("_EmissionMap", texture);
            Renderer.SetPropertyBlock(block, MaterialIndex);
        }
    }

    private void Start()
    {
        _restPosition = transform.position;
        _bobPhase = UnityEngine.Random.value * Mathf.PI * 2f;
        BasisContentSphereBillboardDriver.RegisterSphere(this);
    }
    internal bool Bobs => rift == null;
    internal bool WatchesPortalEntry => rift != null || ContentType == ContentShareType.Portal;
    internal Vector3 RestPosition => _restPosition;
    internal float BobPhase { get => _bobPhase; set => _bobPhase = value; }
    internal void UpdatePortalEntry()
    {
        BasisLocalPlayer local = BasisLocalPlayer.Instance;
        if (local == null) return;
        Vector3 offset = local.transform.position - _restPosition;
        bool inside = offset.x * offset.x + offset.z * offset.z <= PortalEnterRadius * PortalEnterRadius && offset.y >= -PortalEnterBelow && offset.y <= PortalEnterAbove;
        if (inside && !portalOccupied) WasPressed();
        portalOccupied = inside;
    }
    private async Task LoadMetadataImageAsync(CancellationToken cancellationToken)
    {
        try
        {
            BasisTrackedBundleWrapper wrapper = new BasisTrackedBundleWrapper
            {
                LoadableBundle = ToLoadableBundle()
            };

            BasisProgressReport report = new BasisProgressReport();
            await BasisBeeManagement.HandleMetaOnlyLoad(wrapper, report, cancellationToken);

            if (cancellationToken.IsCancellationRequested || this == null) return;

            Color typeColor = GetTypeColor();
            if (wrapper.LoadableBundle.BasisBundleConnector.ImageBase64 != null)
            {
                Texture2D uploaded = await BasisTextureCompression.FromPngBytesAsync(wrapper.LoadableBundle.BasisBundleConnector.ImageBase64);
                if (cancellationToken.IsCancellationRequested || this == null)
                {
                    Destroy(uploaded);
                    return;
                }
                texture = uploaded;

                // Blend 50% type color with 50% texture
                Color[] pixels = texture.GetPixels();
                await BasisTasks.Run(() =>
                {
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = Color.Lerp(typeColor, pixels[i], 0.5f);
                    }
                });
                if (cancellationToken.IsCancellationRequested || this == null || texture == null) return;
                texture.SetPixels(pixels);
                texture.Apply();

                // Update label with bundle name if available
                string bundleName = wrapper.LoadableBundle.BasisBundleConnector.BasisBundleDescription?.AssetBundleName;
                if (!string.IsNullOrEmpty(bundleName) && Label != null)
                {
                    Label.text = $"{GetContentTypeName()}\n{LabelName(bundleName)}";
                }
            }
            else
            {
                texture = new Texture2D(1, 1);
                texture.SetPixel(0, 0, typeColor);
                texture.Apply();
            }
            if (Renderer != null)
            {
                MaterialPropertyBlock block = new MaterialPropertyBlock();
                Renderer.GetPropertyBlock(block, MaterialIndex);
                block.SetTexture("_MainTex", texture);
                block.SetTexture("_EmissionMap", texture);
                Renderer.SetPropertyBlock(block, MaterialIndex);
            }

            string sharedName = wrapper.LoadableBundle.BasisBundleConnector.BasisBundleDescription?.AssetBundleName;
            if (!string.IsNullOrEmpty(sharedName))
            {
                BasisShareableRegistry.SetDetail(SphereNetID, LabelName(sharedName));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            BasisDebug.LogError($"Failed to load metadata image for content sphere {SphereNetID}: {e.Message}");
        }
    }
    public override void OnDestroy()
    {
        BasisContentSphereBillboardDriver.UnregisterSphere(this);
        if (Label != null)
        {
            BasisContentSphereBillboardDriver.Unregister(Label.transform);
        }
        GameObject.Destroy(texture);
        _metaLoadCts?.Cancel();
        _metaLoadCts?.Dispose();
        base.OnDestroy();

    }

    private static string ClampName(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= MaxTitleNameLength)
        {
            return value;
        }
        return value.Substring(0, MaxTitleNameLength).TrimEnd() + "...";
    }

    /// <summary>
    /// A name another client supplied (a payload label, a bundle name, a server address), clamped
    /// and escaped for a label that renders rich text.
    /// </summary>
    private static string LabelName(string value) => BasisContentShareText.Plain(ClampName(value));
    /// <summary>
    /// Constructs a BasisLoadableBundle from this sphere's metadata.
    /// </summary>
    public BasisLoadableBundle ToLoadableBundle()
    {
        return new BasisLoadableBundle
        {
            BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle
            {
                RemoteBeeFileLocation = ContentURL,
                IsNetworkSourced = true
            },
            UnlockPassword = UnlockPassword,
            BasisBundleConnector = new BasisBundleConnector(),
            BasisLocalEncryptedBundle = new BasisStoredEncryptedBundle()
        };
    }

    /// <summary>
    /// Called when the sphere is interacted with. Opens dialogue with load options.
    /// </summary>
    public void WasPressed()
    {
        OnSphereInteracted?.Invoke(this);

        string typeName = GetContentTypeName();
        string title = BasisLocalization.Get(ShareableTitleKey());

        string sharerLine;
        string safeName = CreatorSafeDisplayName;
        bool hasName = !string.IsNullOrEmpty(safeName);
        bool hasUUID = !string.IsNullOrEmpty(CreatorUUID);
        // The DID is whatever the sharer's client sent, so it is escaped before going into
        // markup: otherwise it could restyle the dialog or fake a "verified" line.
        string safeUUID = BasisContentShareText.Plain(CreatorUUID);
        // Render the UUID/DID at half size via TMP rich text — the full DID is
        // long enough to wrap and dominate the dialog when shown at body size.
        if (hasName && hasUUID)
        {
            sharerLine = BasisLocalization.Get("library.shareable.sharedBy", $"{safeName} <size=50%>({safeUUID})</size>");
        }
        else if (hasName)
        {
            sharerLine = BasisLocalization.Get("library.shareable.sharedBy", safeName);
        }
        else if (hasUUID)
        {
            sharerLine = BasisLocalization.Get("library.shareable.sharedBy", $"<size=50%>{safeUUID}</size>");
        }
        else
        {
            sharerLine = BasisLocalization.Get("content.share.sharedByUnknown");
        }

        if (ContentSharePayload.IsTextType(ContentType))
        {
            BasisContentShareText.Present(this, title, sharerLine);
            return;
        }
        if (ContentType == ContentShareType.Folder)
        {
            BasisContentShareFolder.Present(this, title, sharerLine);
            return;
        }
        if (ContentType == ContentShareType.Setting)
        {
            BasisContentShareSetting.Present(this, title, sharerLine);
            return;
        }
        if (ContentType == ContentShareType.Portal)
        {
            BasisContentSharePortal.Present(this, title, sharerLine);
            return;
        }

        string description;
        if (ContentType == ContentShareType.Server)
        {
            string addrLine = ContentURL ?? string.Empty;
            if (SavedServerStore.TryParseConnectionString(addrLine, out string a, out ushort p, out bool _, out string _))
                addrLine = $"{a}:{p}";
            description = $"{sharerLine}\n\n{BasisLocalization.Get("content.share.addServer", BasisContentShareText.Plain(addrLine))}";
        }
        else if (ContentSharePayload.IsPayloadType(ContentType))
        {
            string detail = BasisContentSharePayloadRegistry.Describe(ContentType, ContentURL);
            string named = string.IsNullOrEmpty(detail) ? typeName : $"\"{LabelName(detail)}\"";
            string question = ContentType != ContentShareType.DollyTrack
                ? BasisLocalization.Get("content.share.save.payload", named, typeName)
                : string.IsNullOrEmpty(detail)
                    ? BasisLocalization.Get("content.share.save.dollyTrack.unnamed")
                    : BasisLocalization.Get("content.share.save.dollyTrack", named);
            description = $"{sharerLine}\n\n{question}";
        }
        else
        {
            string saveKey = ContentType switch
            {
                ContentShareType.Avatar => "content.share.save.avatar",
                ContentShareType.Prop => "content.share.save.prop",
                ContentShareType.World => "content.share.save.world",
                _ => "content.share.save.item",
            };
            description = $"{sharerLine}\n\n{BasisLocalization.Get(saveKey, typeName)}";
        }

        BasisMainMenu.Open();
        BasisMenuBase<BasisMainMenu> menu = BasisMainMenu.Instance;
        if (menu == null || menu.Dialogue != null) return;
        if (CanLocalPlayerRemove)
        {
            menu.OpenDialogue(title, description, BasisLocalization.Get("ui.save"), BasisLocalization.Get("library.delete"), value =>
            {
                if (value)
                {
                    SaveToLibrary();
                }
                else
                {
                    RequestRemove();
                }
            }, category: BasisNotificationCategory.Content);
        }
        else
        {
            menu.OpenDialogue(title, description, BasisLocalization.Get("ui.save"), value =>
            {
                if (value) SaveToLibrary();
            }, category: BasisNotificationCategory.Content);
        }
        if (menu.Dialogue != null) menu.Dialogue.CaptureOnClose = false;
    }

    private async void SaveToLibrary()
    {
        if (ContentType == ContentShareType.Server)
        {
            SaveServerToSavedList();
            return;
        }

        if (ContentSharePayload.IsPayloadType(ContentType))
        {
            string stored = BasisContentSharePayloadRegistry.Accept(ContentType, ContentURL);
            if (stored == null)
            {
                BasisDebug.LogWarning($"Shared {GetContentTypeName()} could not be saved.", BasisDebug.LogTag.Networking);
                return;
            }
            BasisDebug.Log($"Saved shared {GetContentTypeName()} as '{stored}'.", BasisDebug.LogTag.Networking);
            return;
        }

        BundledContentHolder.Mode mode;
        switch (ContentType)
        {
            case ContentShareType.Avatar:
                mode = BundledContentHolder.Mode.Avatar;
                break;
            case ContentShareType.Prop:
                mode = BundledContentHolder.Mode.Prop;
                break;
            case ContentShareType.World:
                mode = BundledContentHolder.Mode.World;
                break;
            default:
                return;
        }

        if (!ContentShareFolder.IsShareableUrl(ContentURL) && !BasisServerHostedBee.IsHostedUrl(ContentURL))
        {
            BasisDebug.LogWarning($"Shared {GetContentTypeName()} could not be saved: its address is not a web address.", BasisDebug.LogTag.Networking);
            return;
        }

        string pass = await BasisContentKeyClient.ResolvePasswordAsync(ContentURL, string.Empty, UnlockPassword, CancellationToken.None);
        if (string.IsNullOrEmpty(pass))
        {
            BasisDebug.LogWarning($"Shared {GetContentTypeName()} could not be saved: nobody still here could share its keys.", BasisDebug.LogTag.Networking);
            return;
        }
        BasisDataStoreItemKeys.ItemKey key = new BasisDataStoreItemKeys.ItemKey
        {
            Mode = mode,
            PlacementType = BundledContentHolder.PlacementType.SpawnAtRaycast,
            Url = ContentURL,
            Pass = pass,
        };

        await BasisDataStoreItemKeys.AddNewKey(key);
        BasisDebug.Log($"Saved content sphere to library: {ContentURL} as {mode}", BasisDebug.LogTag.Networking);
    }

    private void SaveServerToSavedList()
    {
        if (!SavedServerStore.TryParseConnectionString(ContentURL, out string address, out ushort port, out bool _, out string password))
        {
            BasisDebug.LogWarning($"Server share had unparseable connection string: {ContentURL}");
            return;
        }

        List<SavedServerEntry> entries = SavedServerStore.Load();
        // Skip duplicates by (address, port) so re-tapping the same orb (or
        // accepting two overlapping shares) doesn't bloat the saved list.
        foreach (SavedServerEntry existing in entries)
        {
            if (string.Equals(existing.Address, address, StringComparison.OrdinalIgnoreCase)
                && existing.Port == port)
            {
                BasisDebug.Log($"Server share '{address}:{port}' already in saved list — skipping.");
                return;
            }
        }

        string sharerName = CreatorSafeDisplayName;
        entries.Add(new SavedServerEntry
        {
            DisplayName = string.IsNullOrEmpty(sharerName) ? string.Empty : $"Shared by {sharerName}",
            Address = address,
            Port = port,
            HasPassword = !string.IsNullOrEmpty(password),
            Password = password ?? string.Empty,
        });
        SavedServerStore.Save(entries);
        BasisDebug.Log($"Saved server share '{address}:{port}' from {CreatorDisplayName}.", BasisDebug.LogTag.Networking);
    }
    public void RequestRemove()
    {
        BasisContentShareManager.RequestRemoveSphere(SphereNetID);
    }

    public Color GetTypeColor()
    {
        switch (ContentType)
        {
            case ContentShareType.Avatar: return new Color(0.3f, 0.5f, 1.0f, 1f);
            case ContentShareType.Prop: return new Color(0.3f, 1.0f, 0.5f, 1f);
            case ContentShareType.World: return new Color(1.0f, 0.6f, 0.2f, 1f);
            case ContentShareType.Server: return new Color(0.8f, 0.4f, 1.0f, 1f);
            case ContentShareType.Portal: return new Color(0.2f, 0.9f, 1.0f, 1f);
            default:
                return BasisContentSharePayloadRegistry.TryGet(ContentType, out BasisContentSharePayloadKind colorKind)
                    ? colorKind.Color
                    : Color.white;
        }
    }

    private string ShareableTitleKey() => ContentType switch
    {
        ContentShareType.Avatar => "library.shareable.avatar",
        ContentShareType.Prop => "library.shareable.prop",
        ContentShareType.World => "library.shareable.world",
        ContentShareType.Server => "library.shareable.server",
        ContentShareType.DollyTrack => "library.shareable.dollyTrack",
        ContentShareType.CameraPreset => "library.shareable.cameraPreset",
        ContentShareType.Link => "library.shareable.link",
        ContentShareType.Text => "library.shareable.text",
        ContentShareType.Folder => "library.shareable.folder",
        ContentShareType.Setting => "library.shareable.setting",
        ContentShareType.Portal => "library.shareable.portal",
        _ => "library.shareable.other",
    };

    public string GetContentTypeName()
    {
        switch (ContentType)
        {
            case ContentShareType.Avatar: return BasisLocalization.Get("content.share.type.avatar");
            case ContentShareType.Prop: return BasisLocalization.Get("content.share.type.prop");
            case ContentShareType.World: return BasisLocalization.Get("content.share.type.world");
            case ContentShareType.Server: return BasisLocalization.Get("content.share.type.server");
            case ContentShareType.Portal: return BasisLocalization.Get("content.share.type.portal");
            default:
                return BasisContentSharePayloadRegistry.TryGet(ContentType, out BasisContentSharePayloadKind nameKind)
                    ? (string.IsNullOrEmpty(nameKind.NameKey) ? nameKind.Name : BasisLocalization.Get(nameKind.NameKey))
                    : BasisLocalization.Get("content.share.type.unknown");
        }
    }

    #region BasisInteractableObject Implementation

    public override bool CanHover(BasisInput input)
    {
        return InteractableEnabled &&
            Inputs.IsInputAdded(input) &&
            input.TryGetRole(out BasisBoneTrackedRole role) &&
            Inputs.TryGetByRole(role, out BasisInputWrapper found) &&
            found.GetState() == BasisInteractInputState.Ignored &&
            IsWithinRange(found.BoneControl.InteractionWorldData.position, InteractRange);
    }

    public override bool CanInteract(BasisInput input)
    {
        return InteractableEnabled &&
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
            BasisDebug.LogWarning("BasisContentSphere input state is not ignored OnHoverStart");
        Inputs.ChangeStateByRole(found.Value.Role, BasisInteractInputState.Hovering);
        OnHoverStartEvent?.Invoke(input);
        ShowOutline();
    }

    public override void OnHoverEnd(BasisInput input, bool willInteract)
    {
        if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out _))
        {
            if (!willInteract)
            {
                Inputs.ChangeStateByRole(role, BasisInteractInputState.Ignored);
            }
            OnHoverEndEvent?.Invoke(input, willInteract);
            HideOutline(role);
        }
    }

    public override Basis.Scripts.BasisSdk.Highlight.BasisTargetKind Kind => WatchesPortalEntry
        ? Basis.Scripts.BasisSdk.Highlight.BasisTargetKind.Go
        : Basis.Scripts.BasisSdk.Highlight.BasisTargetKind.Press;

    protected override Renderer[] OutlineRenderers()
    {
        return Renderer != null && rift == null ? new[] { Renderer } : null;
    }

    public override void OnInteractStart(BasisInput input)
    {
        if (input.TryGetRole(out BasisBoneTrackedRole role) && Inputs.TryGetByRole(role, out BasisInputWrapper wrapper))
        {
            if (wrapper.GetState() == BasisInteractInputState.Hovering)
            {
                Inputs.ChangeStateByRole(wrapper.Role, BasisInteractInputState.Interacting);
                WasPressed();
                OnInteractStartEvent?.Invoke(input);
            }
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

    public override void InputUpdate() { }

    public override bool IsInteractTriggered(BasisInput input)
    {
        return HasState(input.CurrentInputState, InputKey);
    }

    #endregion
}
