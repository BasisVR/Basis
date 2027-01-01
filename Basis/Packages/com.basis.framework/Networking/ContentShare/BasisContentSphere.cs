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
    [Tooltip("The label of a portal. Everything else is a card.")]
    public TextMeshPro Label;
    public BasisShareCard Card;
    public Renderer Renderer;
    public int MaterialIndex;
    public static float BobPhaseClock = 1.5f;
    public static float BobPhaseOffset = 0.05f;
    public static float RotationSpeed = 30f;
    public static int MaxTitleNameLength = 24;
    public static float SaveMessageSeconds = 2.5f;
    public static float PortalEnterRadius = 0.6f, PortalEnterBelow = 2.2f, PortalEnterAbove = 0.5f, RiftGroundClearance = 0.05f;
    private bool portalOccupied = true;
    private BasisContentSharePortalRift rift;
    public Texture2D texture;
    private string _contentName;
    private int _message;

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
        if (contentType == ContentShareType.Portal)
        {
            ApplyPortalLabel(ServerAddressLabel());
            if (ContentSharePortal.TryRead(unlockPassword, out _, out ContentSharePortal.Style style) && style == ContentSharePortal.Style.Rift) BuildRift();
        }
        else if (contentType == ContentShareType.Server)
        {
            ShowCard(ServerAddressLabel());
        }
        else if (ContentSharePayload.IsPayloadType(contentType))
        {
            ShowCard(CardName());
        }
        else
        {
            ShowCard(null);
            _ = LoadMetadataImageAsync(_metaLoadCts.Token);
        }

        if (Label != null) BasisContentSphereBillboardDriver.Register(Label.transform);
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

    private void ShowCard(string itemName)
    {
        if (Card == null) return;
        _metaLoadCts = new CancellationTokenSource();
        InteractableEnabled = false;
        Card.SetName(itemName);
        Card.Describe(ContentType, ContentURL, GetTypeColor(), GetContentTypeName, CreatorSafeDisplayName);
        Card.Appear(SphereNetID, () => InteractableEnabled = true);
        if (ContentType == ContentShareType.Folder) _ = ShowFolderAsync(_metaLoadCts.Token);
        else if (ContentType == ContentShareType.DollyTrack) Card.SetTrack(BasisContentSharePayloadRegistry.Track(ContentType, ContentURL));
    }

    private string CardName() => ContentType == ContentShareType.Link && BasisContentShareText.TryReadLink(ContentURL, out Uri link, out _)
        ? link.HostNameType == UriHostNameType.IPv6 ? link.Host : link.IdnHost
        : BasisContentSharePayloadRegistry.Describe(ContentType, ContentURL);

    private void ApplyPortalLabel(string detail)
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

    private string IconAddress() => ContentType switch
    {
        ContentShareType.Server => AddressableAssets.Sprites.Servers,
        _ => LibraryProvider.ShareableIcon(BasisContentShareManager.ToShareableKind(ContentType)),
    };

    internal void ShowSaving()
    {
        if (Card == null || Card.Leaving) return;
        _message++;
        Card.SetMessage(BasisLocalization.Get("content.share.saving"));
    }

    /// <summary>Puts how a save went where the name is, for this player only.</summary>
    private async void ShowResult(string title, string reason, bool worked)
    {
        if (Card == null || Card.Leaving) return;
        int message = ++_message;
        Card.SetMessage(title, reason, worked);
        await Task.Delay(TimeSpan.FromSeconds(SaveMessageSeconds));
        if (this == null || message != _message || Card.Leaving) return;
        Card.SetMessage(null);
    }

    /// <summary>A card shows itself out. A portal is gone at once.</summary>
    internal void Leave()
    {
        InteractableEnabled = false;
        if (Card == null) BasisContentShareManager.ReleaseOrb(this);
        else Card.Leave(() => BasisContentShareManager.ReleaseOrb(this));
    }

    private void Start()
    {
        _restPosition = transform.position;
        if (Card != null) return;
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
        Texture2D picture = await LoadPictureAsync(ToLoadableBundle(), bundleName =>
        {
            _contentName = LabelName(bundleName);
            Card.SetName(bundleName);
            BasisShareableRegistry.SetDetail(SphereNetID, _contentName);
        }, cancellationToken);
        if (picture != null) Card.SetPicture(picture);
    }

    private async Task ShowFolderAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Card.LoadFolder((item, cancel) => LoadPictureAsync(ToLoadableBundle(item.Url, item.Password), null, cancel), cancellationToken);
        }
        catch (Exception e)
        {
            BasisDebug.LogError($"Failed to show what is in shared folder {SphereNetID}: {e}", BasisDebug.LogTag.Networking);
        }
    }

    /// <summary>The name and picture content was uploaded with. Null when it has no picture or cannot be reached.</summary>
    private async Task<Texture2D> LoadPictureAsync(BasisLoadableBundle bundle, Action<string> named, CancellationToken cancellationToken)
    {
        try
        {
            BasisTrackedBundleWrapper wrapper = new BasisTrackedBundleWrapper
            {
                LoadableBundle = bundle
            };

            BasisProgressReport report = new BasisProgressReport();
            await BasisBeeManagement.HandleMetaOnlyLoad(wrapper, report, cancellationToken);

            if (cancellationToken.IsCancellationRequested || this == null) return null;

            string bundleName = wrapper.LoadableBundle.BasisBundleConnector.BasisBundleDescription?.AssetBundleName;
            if (!string.IsNullOrEmpty(bundleName)) named?.Invoke(bundleName);

            if (string.IsNullOrEmpty(wrapper.LoadableBundle.BasisBundleConnector.ImageBase64)) return null;
            Texture2D uploaded = await BasisTextureCompression.FromPngBytesAsync(wrapper.LoadableBundle.BasisBundleConnector.ImageBase64);
            if (!cancellationToken.IsCancellationRequested && this != null) return uploaded;
            Destroy(uploaded);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            BasisDebug.LogError($"Failed to load metadata image for content sphere {SphereNetID}: {e.Message}");
        }
        return null;
    }
    public override void OnDestroy()
    {
        BasisContentSphereBillboardDriver.UnregisterSphere(this);
        if (Label != null) BasisContentSphereBillboardDriver.Unregister(Label.transform);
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
    public BasisLoadableBundle ToLoadableBundle() => ToLoadableBundle(ContentURL, UnlockPassword);

    private static BasisLoadableBundle ToLoadableBundle(string url, string password)
    {
        return new BasisLoadableBundle
        {
            BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle
            {
                RemoteBeeFileLocation = url,
                IsNetworkSourced = true
            },
            UnlockPassword = password,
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
        try
        {
            await Save();
        }
        catch (Exception ex)
        {
            BasisDebug.LogError($"Shared {ContentType} could not be saved: {ex}", BasisDebug.LogTag.Networking);
            ReportFailed("content.share.failed.storage");
        }
    }

    private async Task Save()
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
                ReportFailed("content.share.failed.unreadable");
                return;
            }
            ReportSaved("content.share.saved", "content.share.saved.payload", BasisContentShareText.Plain(stored));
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
            ReportFailed("content.share.failed.address");
            return;
        }

        ShowSaving();
        string pass = await BasisContentKeyClient.ResolvePasswordAsync(ContentURL, string.Empty, UnlockPassword, CancellationToken.None);
        if (string.IsNullOrEmpty(pass))
        {
            ReportFailed("content.share.failed.keys");
            return;
        }
        BasisDataStoreItemKeys.ItemKey key = new BasisDataStoreItemKeys.ItemKey
        {
            Mode = mode,
            PlacementType = BundledContentHolder.PlacementType.SpawnAtRaycast,
            Url = ContentURL,
            Pass = pass,
        };

        string named = _contentName ?? GetContentTypeName();
        switch (await BasisDataStoreItemKeys.AddNewKey(key))
        {
            case BasisDataStoreItemKeys.AddResult.Added:
                ReportSaved("content.share.saved", "content.share.saved.library", named);
                await LibraryProvider.RefreshIfOpen();
                break;
            case BasisDataStoreItemKeys.AddResult.AlreadySaved:
                ReportSaved("content.share.already", "content.share.already.library", named);
                break;
            default:
                ReportFailed("content.share.failed.storage");
                break;
        }
    }

    private void SaveServerToSavedList()
    {
        if (!SavedServerStore.TryParseConnectionString(ContentURL, out string address, out ushort port, out bool _, out string password))
        {
            ReportFailed("content.share.failed.unreadable");
            return;
        }

        string named = LabelName($"{address}:{port}");
        List<SavedServerEntry> entries = SavedServerStore.Load();
        // Skip duplicates by (address, port) so re-tapping the same orb (or
        // accepting two overlapping shares) doesn't bloat the saved list.
        foreach (SavedServerEntry existing in entries)
        {
            if (string.Equals(existing.Address, address, StringComparison.OrdinalIgnoreCase)
                && existing.Port == port)
            {
                ReportSaved("content.share.already", "content.share.already.server", named);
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
        if (SavedServerStore.Save(entries)) ReportSaved("content.share.saved", "content.share.saved.server", named);
        else ReportFailed("content.share.failed.storage");
    }

    private void ReportSaved(string titleKey, string bodyKey, string named)
    {
        string title = BasisLocalization.Get(titleKey);
        Report(this, IconAddress(), title, BasisLocalization.Get(bodyKey, named), null, BasisNotificationStatus.Accepted);
    }

    private void ReportFailed(string reasonKey)
    {
        ReportFailed(this, IconAddress(), _contentName ?? GetContentTypeName(), reasonKey);
    }

    internal static void ReportFailed(BasisContentSphere sphere, string icon, string named, string reasonKey)
    {
        string title = BasisLocalization.Get("content.share.failed");
        string reason = BasisLocalization.Get(reasonKey);
        BasisDebug.LogWarning($"Shared content could not be saved: {reasonKey}", BasisDebug.LogTag.Networking);
        Report(sphere, icon, title, $"{named}\n{reason}", reason, BasisNotificationStatus.Denied);
    }

    /// <summary>Tells the player how a save went, on the orb while it is still there and in the notification list.</summary>
    internal static void Report(BasisContentSphere sphere, string icon, string title, string body, string reason, BasisNotificationStatus status)
    {
        BasisNotificationCenter.LogResolved(title, body, icon, status, BasisNotificationCategory.Content);
        if (sphere != null) sphere.ShowResult(title, reason, status == BasisNotificationStatus.Accepted);
    }

    public void RequestRemove()
    {
        BasisContentShareManager.RequestRemoveSphere(SphereNetID);
    }

    public Color GetTypeColor() => TypeColor(ContentType);

    internal static Color TypeColor(ContentShareType type)
    {
        switch (type)
        {
            case ContentShareType.Avatar: return new Color(0.25f, 0.5f, 1.0f, 1f);
            case ContentShareType.Prop: return new Color(0.25f, 1.0f, 0.55f, 1f);
            case ContentShareType.World: return new Color(1.0f, 0.55f, 0.2f, 1f);
            case ContentShareType.Server: return new Color(0.7f, 0.35f, 1.0f, 1f);
            case ContentShareType.Portal: return new Color(0.2f, 0.9f, 1.0f, 1f);
            default:
                return BasisContentSharePayloadRegistry.TryGet(type, out BasisContentSharePayloadKind colorKind)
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
        if (Card != null) Card.Pointed = true;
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
            if (Card != null) Card.Pointed = AnyOtherInputHovering(role);
        }
    }

    public override Basis.Scripts.BasisSdk.Highlight.BasisTargetKind Kind => WatchesPortalEntry
        ? Basis.Scripts.BasisSdk.Highlight.BasisTargetKind.Go
        : Basis.Scripts.BasisSdk.Highlight.BasisTargetKind.Press;

    protected override Renderer[] OutlineRenderers()
    {
        if (Card != null) return new Renderer[] { Card.Face };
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
