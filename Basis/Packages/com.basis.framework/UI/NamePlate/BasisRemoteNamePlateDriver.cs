using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Networking;
using System.Collections.Generic;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TextCore.LowLevel;

namespace Basis.Scripts.UI.NamePlate
{
    [AutoStaticsCleanup]
    public static partial class BasisRemoteNamePlateDriver
    {
        public const string CombinedNameplateMeshName = "CombinedNameplateMesh";

        public static Color FailedLoadColor = new Color(1f, 0.2f, 0.2f, 1f);
        public static Color IsTalkingColor = new Color(0.3529412f, 0.72156864f, 0.90588236f, 1f);

        // Per-talk-mode nameplate colors (resting + lighter "talking" variant).
        public static Color PrivateColor = new Color(0.6078432f, 0.1882353f, 1f, 1f);
        public static Color PrivateTalkColor = new Color(0.8156863f, 0.627451f, 1f, 1f);
        public static Color DirectColor = new Color(0.12156863f, 0.7490196f, 0.3529412f, 1f);
        public static Color DirectTalkColor = new Color(0.49803922f, 0.92156863f, 0.6509804f, 1f);
        public static Color ThisPersonColor = new Color(1f, 0.3098039f, 0.627451f, 1f);
        public static Color ThisPersonTalkColor = new Color(1f, 0.6588235f, 0.8156863f, 1f);
        public static Color AnnounceColor = new Color(1f, 0.5490196f, 0f, 1f);
        public static Color AnnounceTalkColor = new Color(1f, 0.7215686f, 0.3764706f, 1f);
        public static Color ShoutColor = new Color(1f, 0.8117647f, 0.1607843f, 1f);
        public static Color ShoutTalkColor = new Color(1f, 0.8901961f, 0.5254902f, 1f);
        public static Color NoOneColor = new Color(0.3921569f, 0.5882353f, 0.7843137f, 1f);
        public static Color NoOneTalkColor = new Color(0.6431373f, 0.7686275f, 0.8862745f, 1f);

        /// <summary>How much of a talk mode's colour the ring shows while nothing is said.</summary>
        private const float RestingRing = 0.7f;
        private const int ModeCount = (int)BasisTalkMode.Shout + 1;
        private static readonly float4[] restTints = new float4[ModeCount];
        private static readonly float3[] talkTints = new float3[ModeCount];
        private static float4 failedTint;

        private const float BrightestGround = 0.045f;

        private static readonly int GroundId = Shader.PropertyToID("_BasisNamePlateGround");
        private static readonly int FillStartId = Shader.PropertyToID("_BasisNamePlateFillStart");
        private static readonly int FillEndId = Shader.PropertyToID("_BasisNamePlateFillEnd");
        private static readonly int DriftId = Shader.PropertyToID("_BasisNamePlateDrift");

        // Lazy-created at runtime — replaces the prefab's TMP child used for baking.
        public static TextMeshPro Text;
        /// <summary>The font of everything on and around a plate. Made here, so the names people have never fill up the menu's.</summary>
        public static TMP_FontAsset NameFont;

        // Single-draw global nameplate rendering. When true, every plate's name (panel + text)
        // is drawn by BasisGlobalNamePlateRenderer's shared meshes and the per-plate
        // MeshRenderer is disabled, collapsing the lobby's name labels to ~2 draw calls.
        // Auto-disabled (falls back to per-plate rendering) if a nameplate shader can't be found.
        public static bool UseGlobalNamePlateMesh = true;
        private static Material sharedPanelMaterial;
        private const int NamePlateLayer = 5;

        private const string FontAddress = "Packages/com.basis.sdk/Fonts/Inter_24pt-SemiBold.ttf";

        public static bool NamePlateEnabled = true;
        public static bool NamePlateMenuOnly = false;
        public static bool NamePlateHoverMenuOnly = false;
        public static float NamePlateSize = 1f;
        public static float NamePlateTransparency = 0.45f;
        public static float NamePlateSelectDistance = 5f;
        public static float ChatSize = 1f;
        // The chat bubble stacks on top of the name panel, so its clearance IS the panel's half
        // height — same constant, not a second copy of the number.
        private const float ChatNameClearance = BasisNamePlateAnchorMath.PanelHalfHeightUnits;
        private const float ChatBubbleGap = 0.9f;
        private static bool lastMenuOpenState;
        private static bool _initialized;

        /// <summary>
        /// Nameplates are sized in metres, so they must track the VIEWER's avatar size or a small avatar
        /// sees adult-sized plates filling its view. Was AppliedUpScale, which is only the explicit scale
        /// MODIFICATION — 1.0 for a naturally-short avatar, so that viewer got no compensation at all —
        /// and was additionally gated to scale down but never up. Now the same size ratio every other UI
        /// system uses (BasisMenuMover, BasisUIRaycast, BasisDirectTouch, BasisOnScreenControls).
        /// </summary>
        public static float LocalViewerNamePlateScale()
        {
            float scale = BasisHeightDriver.AvatarToDefaultRatioScaledWithAvatarScale;
            return (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) ? 1f : scale;
        }

        /// <summary>A plate unit in metres, before distance has its say (<see cref="BasisNamePlateDistance"/>).</summary>
        public static float PlateWorldScale() => 0.02f * NamePlateSize * LocalViewerNamePlateScale();

        /// <summary>
        /// Idempotent. Triggered by <see cref="Basis.Scripts.Device_Management.BasisDeviceManagement"/>
        /// after device init completes; safe to call again after <see cref="Dispose"/>.
        /// Loads runtime-only assets (materials + TMP baking object) from Addressables on first call.
        /// </summary>
        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            EnsureAssetsLoaded();

            BasisNetworkModeration.OnGlobalSafeDisplayNamesForcedChanged -= OnSafeDisplayNamesForcedChanged;
            BasisNetworkModeration.OnGlobalSafeDisplayNamesForcedChanged += OnSafeDisplayNamesForcedChanged;

            UiLook.MotionChanged -= ApplyColors;
            UiLook.MotionChanged += ApplyColors;
            UiStyleSettings.Updated -= OnMenuColorsChanged;
            UiStyleSettings.Updated += OnMenuColorsChanged;

            NamePlateEnabled = BasisSettingsDefaults.NPEnabled.RawValue;
            NamePlateMenuOnly = BasisSettingsDefaults.NPMenuOnly.RawValue;
            NamePlateHoverMenuOnly = BasisSettingsDefaults.NPHoverMenuOnly.RawValue;
            NamePlateSize = BasisSettingsDefaults.NPSize.RawValue;
            NamePlateTransparency = BasisSettingsDefaults.NPTransparency.RawValue;
            NamePlateSelectDistance = BasisSettingsDefaults.NPSelectDistance.RawValue;
            ChatSize = BasisSettingsDefaults.ChatSize.RawValue;
            lastMenuOpenState = BasisMainMenu.Instance != null;

            ApplyColors();
        }

        /// <summary>
        /// One-time load of the font, and set-up of the materials, shared renderer and TMP baking object.
        /// Baker is parented under the BasisDeviceManagement root so it inherits the
        /// framework's lifetime instead of needing DontDestroyOnLoad.
        /// The single activate/deactivate pair at the end is the ONLY time the baker is ever
        /// activated: it runs TMP's Awake + OnEnable once, here, during device init. Bakes then
        /// run through ForceMeshUpdate(ignoreActiveState: true) on the permanently inactive
        /// object. Do not re-add a per-bake SetActive — GameObject.Activate takes the
        /// PersistentManager lock, and a bake landing during an async bundle load (i.e. every
        /// join, since the joining player's avatar is loading while their plate bakes) stalled
        /// the main thread ~120ms inside TextMeshPro.OnEnable waiting on it.
        /// </summary>
        private static void EnsureAssetsLoaded()
        {
            Shader panelShader = Shader.Find(BasisNamePlateDepthMaterials.PanelShaderName);
            BasisNamePlateDepthMaterials.Prepare(panelShader);
            if (panelShader == null)
            {
                UseGlobalNamePlateMesh = false;
                BasisDebug.LogWarning($"{nameof(BasisRemoteNamePlateDriver)}: shader '{BasisNamePlateDepthMaterials.PanelShaderName}' not found; nameplates will have no panel.");
            }
            else if (UseGlobalNamePlateMesh)
            {
                sharedPanelMaterial = BasisNamePlateDepthMaterials.CreatePanel(panelShader, BasisNamePlateDepthMaterials.GpuKeyword);
                UseGlobalNamePlateMesh = BasisGlobalNamePlateRenderer.EnsureInitialized(sharedPanelMaterial, NamePlateLayer);
            }

            if (Text == null)
            {
                NameFont = CreateNameFont(Addressables.LoadAssetAsync<Font>(FontAddress).WaitForCompletion());

                var bakingGO = new GameObject("BasisNameplateBaker");
                bakingGO.transform.SetParent(BasisDeviceManagement.Instance.transform, false);
                bakingGO.SetActive(false);

                Text = bakingGO.AddComponent<TextMeshPro>();
                Text.font = NameFont;
                Text.fontSize = BakeFontSize;
                Text.enableAutoSizing = false;
                Text.alignment = TextAlignmentOptions.Center;
                Text.color = Color.white;
                Text.enableVertexGradient = false;
                Text.textWrappingMode = TextWrappingModes.NoWrap;
                Text.overflowMode = TextOverflowModes.Overflow;

                bakingGO.SetActive(true);
                bakingGO.SetActive(false);
            }
        }

        private static TMP_FontAsset CreateNameFont(Font source)
        {
            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048);
            font.name = "NamePlate Font";
            // A soft dark edge, so names hold up when the capsule is set to be see-through.
            Material material = font.material;
            material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            material.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.7f));
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.1f);
            material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.1f);
            material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.5f);
            ShaderUtilities.UpdateShaderRatios(material);
            AddUnicodeFallbacks(font);
            return font;
        }

        /// <summary>
        /// Walks a per-script list of OS font candidates and adds the first installed
        /// match per script to the nameplate font's fallback list. This lets display
        /// names render glyphs the primary (Latin) font doesn't cover (Arabic, Thai,
        /// Hebrew, Devanagari) instead of silently dropping them. CJK is left to the
        /// global fallbacks, whose order follows the viewer's CJK glyph style, and
        /// <see cref="BasisTMPFontFallbacks.FontForText"/> picks Japanese or Korean forms
        /// per name. Scripts with no installed candidate degrade to "no glyph";
        /// no crash. Per-family dedupe avoids loading the same atlas twice when a
        /// font (e.g., Tahoma covers both Arabic and Hebrew) was added for an earlier
        /// script in the chain.
        /// </summary>
        private static void AddUnicodeFallbacks(TMP_FontAsset primary)
        {
            primary.fallbackFontAssetTable ??= new List<TMP_FontAsset>();

            var registered = new HashSet<string>();
            string[][] scriptCandidates =
            {
                // Arabic
                new[] { "Tahoma", "Segoe UI",
                        "Geeza Pro", "Damascus",
                        "Noto Sans Arabic", "Noto Naskh Arabic", "DejaVu Sans" },

                // Thai
                new[] { "Leelawadee UI", "Leelawadee",
                        "Thonburi", "Sukhumvit Set",
                        "Noto Sans Thai", "Loma" },

                // Hebrew
                new[] { "David CLM", "Arial Hebrew",
                        "Tahoma", "Segoe UI", "Lucida Grande",
                        "Noto Sans Hebrew", "DejaVu Sans" },

                // Devanagari — Hindi, Marathi, Sanskrit
                new[] { "Nirmala UI", "Mangal",
                        "Devanagari MT", "Kohinoor Devanagari",
                        "Noto Sans Devanagari", "Lohit Devanagari" },
            };

            for (int s = 0; s < scriptCandidates.Length; s++)
            {
                AddFirstAvailableFallback(primary, scriptCandidates[s], registered);
            }
        }

        private static void AddFirstAvailableFallback(TMP_FontAsset primary, string[] candidates, HashSet<string> registered)
        {
            foreach (string family in candidates)
            {
                // If a previous script already loaded this family, accept its glyph
                // coverage for the current script too — avoids double-allocating the
                // same atlas. Stop the search; we won't try worse candidates after a
                // hit on the user's preferred chain.
                if (registered.Contains(family)) return;

                // Prefilter against the installed font list. CreateFontAsset emits an
                // unconditional Debug.Log on miss, so on machines without (e.g.) the
                // Hebrew system fonts each script's chain spammed the log even though
                // the silent skip behavior was actually correct.
                if (!IsFontInstalled(family)) continue;

                TMP_FontAsset fallback = null;
                try { fallback = TMP_FontAsset.CreateFontAsset(family, "Regular"); }
                catch { continue; }
                if (fallback == null) continue;

                fallback.name = "NamePlate Fallback (" + family + ")";
                primary.fallbackFontAssetTable.Add(fallback);
                registered.Add(family);
                return;
            }
        }

        private static HashSet<string> _installedFontNamesLower;

        private static bool IsFontInstalled(string family)
        {
            if (_installedFontNamesLower == null)
            {
                HashSet<string> set = new HashSet<string>();
                try
                {
                    string[] names = Font.GetOSInstalledFontNames();
                    if (names != null)
                        foreach (string n in names)
                            if (!string.IsNullOrEmpty(n)) set.Add(n.ToLowerInvariant());
                }
                catch
                {
                    // Some platforms (mobile/console) don't enumerate system fonts —
                    // fall through to the empty set so we let TMP try anyway.
                }
                _installedFontNamesLower = set;
            }

            if (_installedFontNamesLower.Count == 0) return true;
            string f = family.ToLowerInvariant();
            if (_installedFontNamesLower.Contains(f)) return true;
            // Style suffixes ("Arial Bold", "David CLM Regular") are common — accept
            // any installed name that begins with the requested family.
            foreach (string n in _installedFontNamesLower)
                if (n.StartsWith(f)) return true;
            return false;
        }

        /// <summary>The menu's colours were set again.</summary>
        private static void OnMenuColorsChanged()
        {
            ApplyColors();
            RefreshAllStates();
        }

        private static void ApplyColors()
        {
            Color failed = FailedLoadColor.linear;
            failedTint = new float4(failed.r, failed.g, failed.b, RestingRing);
            for (int Index = 0; Index < ModeCount; Index++)
            {
                BasisTalkMode mode = (BasisTalkMode)Index;
                Color rest = GetModeRestingColor(mode).linear;
                Color talk = GetModeTalkColor(mode).linear;
                restTints[Index] = new float4(rest.r, rest.g, rest.b, mode == BasisTalkMode.Normal ? 0f : RestingRing);
                talkTints[Index] = new float3(talk.r, talk.g, talk.b);
            }

            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            Color ground = palette != null ? UiLook.PanelColor(palette).linear : new Color(0.012f, 0.014f, 0.018f);
            float bright = (ground.r * 0.2126f) + (ground.g * 0.7152f) + (ground.b * 0.0722f);
            if (bright > BrightestGround)
            {
                ground *= BrightestGround / bright;
            }
            ground.a = NamePlateTransparency;
            Shader.SetGlobalVector(GroundId, ground);
            Shader.SetGlobalVector(FillStartId, UiLook.FillStart.linear);
            Shader.SetGlobalVector(FillEndId, UiLook.FillEnd.linear);
            Shader.SetGlobalFloat(DriftId, UiLook.ReducedMotion ? 0f : 1f);
        }

        private static void RefreshAllStates()
        {
            for (int i = 0; i < count; i++)
            {
                plates[i].RefreshState();
            }
        }

        /// <summary>Fills in what a talk mode looks like: its colour at rest and in use. At rest, an avatar that failed to load comes first.</summary>
        internal static void ApplyMode(ref BasisNamePlateState state, BasisTalkMode mode, bool avatarFailed = false)
        {
            int index = (uint)mode < ModeCount ? (int)mode : 0;
            state.RestTint = avatarFailed ? failedTint : restTints[index];
            state.TalkTint = talkTints[index];
        }

        public static Color GetModeRestingColor(BasisTalkMode mode)
        {
            switch (mode)
            {
                case BasisTalkMode.Private: return UiColors.Or(UiColorSlot.Private, PrivateColor);
                case BasisTalkMode.Direct: return UiColors.Or(UiColorSlot.Direct, DirectColor);
                case BasisTalkMode.ThisPerson: return UiColors.Or(UiColorSlot.ThisPerson, ThisPersonColor);
                case BasisTalkMode.Announce: return UiColors.Or(UiColorSlot.Announce, AnnounceColor);
                case BasisTalkMode.Shout: return UiColors.Or(UiColorSlot.Shout, ShoutColor);
                case BasisTalkMode.NoOne: return UiColors.Or(UiColorSlot.NoOne, NoOneColor);
                default: return UiColors.Or(UiColorSlot.Speaking, IsTalkingColor);
            }
        }

        public static Color GetModeTalkColor(BasisTalkMode mode)
        {
            switch (mode)
            {
                case BasisTalkMode.Private: return BasisVoiceColors.Talking(UiColorSlot.Private, PrivateTalkColor);
                case BasisTalkMode.Direct: return BasisVoiceColors.Talking(UiColorSlot.Direct, DirectTalkColor);
                case BasisTalkMode.ThisPerson: return BasisVoiceColors.Talking(UiColorSlot.ThisPerson, ThisPersonTalkColor);
                case BasisTalkMode.Announce: return BasisVoiceColors.Talking(UiColorSlot.Announce, AnnounceTalkColor);
                case BasisTalkMode.Shout: return BasisVoiceColors.Talking(UiColorSlot.Shout, ShoutTalkColor);
                case BasisTalkMode.NoOne: return BasisVoiceColors.Talking(UiColorSlot.NoOne, NoOneTalkColor);
                default: return UiColors.Or(UiColorSlot.Speaking, IsTalkingColor);
            }
        }

        /// <summary>
        /// Returns whether a given plate should currently be active, considering distance and
        /// per-plate face visibility, then either its name (enabled toggle, menu-only mode) or a
        /// chat bubble it is showing.
        /// </summary>
        public static bool ShouldPlateBeActive(BasisRemoteNamePlate plate)
        {
            if (!plate.IsVisible) return false;
            if (plate.BasisRemotePlayer != null && plate.BasisRemotePlayer.IsEffectivelyBlocked) return false;
            if (plate.BasisRemotePlayer != null && !plate.BasisRemotePlayer.InNamePlateRange) return false;
            return NamesVisible() || plate.HasActiveChatOverlay;
        }

        /// <summary>
        /// Updates gameObject.SetActive on all plates based on current visibility state.
        /// Call only on state transitions, not every frame.
        /// </summary>
        private static void SetAllPlateVisibility()
        {
            var arr = plates;
            int n = count;
            for (int i = 0; i < n; i++)
            {
                var plate = arr[i];
                if (plate != null)
                    plate.RefreshActiveState();
            }
        }

        /// <summary>
        /// Called by SettingsProviderNamePlate when nameplate settings change.
        /// Re-reads settings and applies size and transparency to all active plates.
        /// </summary>
        public static void ApplyNamePlateSettingsFromUI()
        {
            bool enabled = BasisSettingsDefaults.NPEnabled.RawValue;
            bool menuOnly = BasisSettingsDefaults.NPMenuOnly.RawValue;
            bool hoverMenuOnly = BasisSettingsDefaults.NPHoverMenuOnly.RawValue;
            float newSize = BasisSettingsDefaults.NPSize.RawValue;
            float newTransparency = BasisSettingsDefaults.NPTransparency.RawValue;

            NamePlateEnabled = enabled;
            NamePlateMenuOnly = menuOnly;
            NamePlateHoverMenuOnly = hoverMenuOnly;
            NamePlateSize = newSize;
            NamePlateTransparency = newTransparency;
            NamePlateSelectDistance = BasisSettingsDefaults.NPSelectDistance.RawValue;
            ChatSize = BasisSettingsDefaults.ChatSize.RawValue;

            ApplyColors();
            BasisLocalNamePlate.RefreshChatSize();

            for (int i = 0; i < count; i++)
            {
                BasisRemoteNamePlate plate = plates[i];
                plate.InteractRange = NamePlateSelectDistance;
                plate.RefreshChatLayout();
            }

            SetAllPlateVisibility();
        }

        // ===========================
        // Text bake path
        // ===========================

        private struct BakeRequest
        {
            public BasisRemotePlayer player;
            public BasisRemoteNamePlate plate;
        }

        private static readonly Queue<BakeRequest> bakeQueue = new(64);
        public static int MaxBakesPerFrame = 2;
        public static float MaxNameHalfWidth = 36f;
        private const float BakeFontSize = 52f;

        private static readonly Matrix4x4 FlipX = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));

        public static void QueueTextBake(BasisRemotePlayer remotePlayer, BasisRemoteNamePlate namePlate)
        {
            if (remotePlayer == null || namePlate == null) return;
            bakeQueue.Enqueue(new BakeRequest { player = remotePlayer, plate = namePlate });
        }

        private static void ProcessBakeQueue()
        {
            if (Text == null) return;

            int budget = MaxBakesPerFrame;
            while (budget > 0 && bakeQueue.Count > 0)
            {
                BakeRequest req = bakeQueue.Dequeue();
                if (req.plate == null || req.player == null) continue;
                GenerateTextFactory(req.player, req.plate);
                budget--;
            }
        }

        private static void OnSafeDisplayNamesForcedChanged(bool forced) => RebakeAllNamePlates();

        /// <summary>Re-bakes every active plate so a policy change applies without a rejoin.</summary>
        public static void RebakeAllNamePlates()
        {
            var arr = plates;
            int n = count;
            for (int i = 0; i < n; i++)
            {
                BasisRemoteNamePlate plate = arr[i];
                if (plate == null) continue;
                QueueTextBake(plate.BasisRemotePlayer, plate);
            }
        }

        public static void RebakeNamePlate(BasisRemotePlayer remotePlayer)
        {
            if (remotePlayer == null) return;
            var arr = plates;
            int n = count;
            for (int i = 0; i < n; i++)
            {
                BasisRemoteNamePlate plate = arr[i];
                if (plate == null || plate.BasisRemotePlayer != remotePlayer) continue;
                QueueTextBake(remotePlayer, plate);
                return;
            }
        }

        public static void GenerateTextFactory(BasisRemotePlayer remotePlayer, BasisRemoteNamePlate namePlate)
        {
            // Both halves are required: stripping alone leaves TMP parsing what the strip missed,
            // disabling alone renders the raw tags as visible text.
            bool safeNames = BasisNetworkModeration.GlobalSafeDisplayNamesForced;
            if (Text != null) Text.richText = !safeNames;
            string displayName = safeNames ? remotePlayer.SafeDisplayName : remotePlayer.DisplayName;

            if (UseGlobalNamePlateMesh)
            {
                BakeNameMeshGlobal(displayName, namePlate);
            }
            else if (BakeNameMesh(displayName, namePlate.Filter, namePlate.Renderer, out float halfWidth))
            {
                namePlate.SetNameWidth(halfWidth);
            }
        }

        /// <summary>
        /// Shared baking front-half: pushes the name through the TMP baker and computes its
        /// half-width plus the text submesh transform (horizontal flip, with a uniform
        /// downscale folded in when the name exceeds MaxNameHalfWidth). The baker stays inactive
        /// throughout. TMP gates its Phase III vertex upload on IsActive(), so ForceMeshUpdate alone
        /// lays the text out into textInfo but leaves every meshInfo Mesh empty — UpdateVertexData
        /// performs that same upload unconditionally. Both calls are required; dropping the second
        /// bakes empty text meshes and the merge job dies on a missing vertex attribute.
        /// </summary>
        private static bool PrepareBakedText(string displayName, out float halfWidth, out Matrix4x4 textTransform)
        {
            halfWidth = 0f;
            textTransform = FlipX;
            if (Text == null) return false;

            Text.font = BasisTMPFontFallbacks.FontForText(NameFont, displayName);
            Text.fontSize = BakeFontSize;
            Text.text = displayName;
            Text.ForceMeshUpdate(true);
            Text.UpdateVertexData();

            float textWidth = Text.GetRenderedValues(true).x;
            halfWidth = textWidth * 0.5f;

            float textScale = 1f;
            if (halfWidth > MaxNameHalfWidth)
            {
                textScale = MaxNameHalfWidth / halfWidth;
                halfWidth = MaxNameHalfWidth;
            }

            textTransform = textScale == 1f
                ? FlipX
                : Matrix4x4.Scale(new Vector3(-textScale, textScale, 1f));
            return true;
        }

        /// <summary>Bake scratch — bakes run through a per-frame budgeted queue on the main thread.</summary>
        private static readonly List<Mesh> sBakeMeshScratch = new List<Mesh>();
        private static readonly List<Material> sBakeMaterialScratch = new List<Material>();
        private static readonly CombineInstance[] sBakeSingleScratch = new CombineInstance[1];

        /// <summary>
        /// Bakes a display name for the shared renderer: one clean single-submesh text mesh per font atlas, so
        /// multi-atlas names (e.g. CJK fallbacks) stay correct. Each is a transform-applied copy of the TMP
        /// atlas submesh, preserving every SDF vertex channel verbatim.
        /// </summary>
        public static bool BakeNameMeshGlobal(string displayName, BasisRemoteNamePlate plate)
        {
            if (Text == null || plate == null) return false;
            if (!PrepareBakedText(displayName, out float halfWidth, out Matrix4x4 textTransform)) return false;

            var textInfo = Text.textInfo;
            int subMeshLimit = 0;
            if (textInfo != null && textInfo.meshInfo != null)
            {
                subMeshLimit = math.min(textInfo.materialCount, textInfo.meshInfo.Length);
            }

            List<Mesh> textMeshes = sBakeMeshScratch;
            List<Material> textMaterials = sBakeMaterialScratch;
            textMeshes.Clear();
            textMaterials.Clear();
            for (int i = 0; i < subMeshLimit; i++)
            {
                var info = textInfo.meshInfo[i];
                if (info.vertexCount == 0 || info.mesh == null) continue;

                sBakeSingleScratch[0] = new CombineInstance { mesh = info.mesh, transform = textTransform };
                var textMesh = new Mesh { name = "NamePlate Text (global)" };
                textMesh.CombineMeshes(sBakeSingleScratch, true, true);
                textMeshes.Add(textMesh);
                textMaterials.Add(BasisGlobalNamePlateRenderer.TextMaterial(info.material));
            }

            plate.SetTextParts(textMeshes.ToArray(), textMaterials.ToArray());
            plate.SetNameWidth(halfWidth);
            textMeshes.Clear();
            textMaterials.Clear();
            BasisGlobalNamePlateRenderer.MarkDirty();
            return true;
        }

        /// <summary>
        /// Bakes a display name into one mesh with the plate's quads and gives it to the renderer, which then
        /// has to be shown through <see cref="BasisNamePlateSingle"/>. For a plate of its own: the player's, or
        /// one on a camera. Returns false if the baking assets aren't loaded yet so the caller can retry.
        /// </summary>
        public static bool BakeNameMesh(string displayName, MeshFilter filter, MeshRenderer renderer, out float halfWidth)
        {
            halfWidth = 0f;
            if (Text == null || filter == null || renderer == null) return false;
            if (!PrepareBakedText(displayName, out halfWidth, out Matrix4x4 textTransform)) return false;

            Mesh plateMesh = BasisNamePlateQuads.NewPlate();

            var textInfo = Text.textInfo;
            int subMeshLimit = 0;
            int textPartCount = 0;
            if (textInfo != null && textInfo.meshInfo != null)
            {
                subMeshLimit = math.min(textInfo.materialCount, textInfo.meshInfo.Length);
                for (int i = 0; i < subMeshLimit; i++)
                {
                    if (textInfo.meshInfo[i].vertexCount > 0)
                        textPartCount++;
                }
            }

            int totalParts = 1 + textPartCount;
            var combine = new CombineInstance[totalParts];
            var materials = new Material[totalParts];

            combine[0] = new CombineInstance { mesh = plateMesh, transform = Matrix4x4.identity };
            materials[0] = BasisNamePlateDepthMaterials.Panel;

            int writeIdx = 1;
            for (int i = 0; i < subMeshLimit; i++)
            {
                var info = textInfo.meshInfo[i];
                if (info.vertexCount == 0 || info.mesh == null) continue;

                combine[writeIdx] = new CombineInstance { mesh = info.mesh, transform = textTransform };
                materials[writeIdx] = BasisNamePlateDepthMaterials.Text(info.material);
                writeIdx++;
            }

            Mesh combinedMesh = new Mesh { name = CombinedNameplateMeshName };
            combinedMesh.CombineMeshes(combine, false);
            combinedMesh.bounds = BasisNamePlateQuads.SingleBounds;

            filter.sharedMesh = combinedMesh;
            renderer.sharedMaterials = materials;

            Object.Destroy(plateMesh);
            return true;
        }

        // ===========================
        // Chat bubbles
        // ===========================

        public static readonly Color BubbleTextColor = new Color(0.9f, 0.91f, 0.94f, 1f);
        // Before ChatSize, which is 1.5 unless changed: that makes the letters half the height of a name's.
        internal const float ChatFontSize = 17.5f;
        private const float ChatWidth = 36f, LongChatWidth = 50f, ChatMaxHeight = 21.5f;
        private const int LongChat = 100;
        private const float BubbleRadius = 2f, BubbleRise = 1.2f;
        internal const float ChatFadeIn = 0.18f, ChatFadeOut = 0.35f;
        private static readonly Vector2 TypingHalfSize = new Vector2(2.9f, 1.3f);
        private static MaterialPropertyBlock bubbleBlock;

        internal static void SetChatMessage(TextMeshPro label, string message)
        {
            TMP_FontAsset font = BasisTMPFontFallbacks.FontForText(NameFont, message);
            if (font != null)
            {
                if (label.font != font) label.font = font;
                Material material = BasisNamePlateDepthMaterials.Text(font.material);
                if (label.fontSharedMaterial != material) label.fontSharedMaterial = material;
            }
            label.rectTransform.sizeDelta = new Vector2(message.Length > LongChat ? LongChatWidth : ChatWidth, ChatMaxHeight);
            label.text = message;
        }

        /// <summary>Fits the bubble to its text, or to the dots of somebody typing. Half its height comes back for <see cref="PlaceChat"/>.</summary>
        internal static float FitChatBubble(TextMeshPro bubbleText, MeshRenderer bubbleRenderer, bool typing)
        {
            Vector2 halfSize = TypingHalfSize;
            if (!typing)
            {
                bubbleText.ForceMeshUpdate();
                Vector2 textSize = bubbleText.GetRenderedValues(true);
                halfSize = new Vector2((textSize.x * 0.5f) + 2.2f, (textSize.y * 0.5f) + 1f);
                halfSize.x = Mathf.Max(halfSize.x, halfSize.y);
            }
            bubbleBlock ??= new MaterialPropertyBlock();
            BasisNamePlateSingle.SetBubble(bubbleBlock, halfSize, BubbleRadius, typing);
            bubbleRenderer.SetPropertyBlock(bubbleBlock);
            return halfSize.y;
        }

        /// <summary>Puts a bubble over its plate, fading as it comes and goes. True once it is fully there.</summary>
        internal static bool PlaceChat(TextMeshPro chatText, MeshRenderer bubble, float halfHeight, bool nameHidden, double age, double left)
        {
            float come = Mathf.Clamp01((float)age / ChatFadeIn);
            float ease = 1f - ((1f - come) * (1f - come));
            float opacity = ease * Mathf.Clamp01((float)left / ChatFadeOut);
            float scale = NamePlateSize > 0.0001f ? ChatSize / NamePlateSize : ChatSize;
            float bottom = nameHidden ? -ChatNameClearance : ChatNameClearance + ChatBubbleGap;
            float rise = UiLook.ReducedMotion ? 0f : (1f - ease) * BubbleRise;
            Vector3 position = new Vector3(0f, bottom + (halfHeight * scale) - rise, 0f);
            Vector3 size = new Vector3(scale, scale, scale);
            bubble.transform.localPosition = position;
            bubble.transform.localScale = size;
            position.z = 0.3f;
            chatText.transform.localPosition = position;
            chatText.transform.localScale = size;

            bubble.GetPropertyBlock(bubbleBlock);
            BasisNamePlateSingle.SetOpacity(bubbleBlock, opacity);
            bubble.SetPropertyBlock(bubbleBlock);
            chatText.alpha = opacity;
            return come >= 1f;
        }

        // =========================================================
        // Plate registry + per-frame updates
        // =========================================================

        private static BasisRemoteNamePlate[] plates = new BasisRemoteNamePlate[256];
        private static readonly List<BasisRemoteNamePlate> chatPlates = new(64);
        /// <summary>Whoever was heard a moment ago. Only their voices are looked at.</summary>
        private static readonly List<BasisRemoteNamePlate> talkingPlates = new(32);

        public static int count;

        public static void Register(BasisRemoteNamePlate p)
        {
            if (p == null || p.RegistryIndex >= 0) return;
            if (count == plates.Length) System.Array.Resize(ref plates, count * 2);
            plates[count] = p;
            p.RegistryIndex = count++;
            if (UseGlobalNamePlateMesh) BasisGlobalNamePlateRenderer.Acquire(p);
        }

        public static void Unregister(BasisRemoteNamePlate p)
        {
            talkingPlates.Remove(p);
            p.IsTalking = false;
            if (p.Slot >= 0) BasisGlobalNamePlateRenderer.Release(p);

            int index = p.RegistryIndex;
            if (index < 0) return;
            BasisRemoteNamePlate last = plates[--count];
            plates[index] = last;
            last.RegistryIndex = index;
            plates[count] = null;
            p.RegistryIndex = -1;
        }

        internal static void SetTalking(BasisRemoteNamePlate p)
        {
            if (p.IsTalking) return;
            p.IsTalking = true;
            talkingPlates.Add(p);
        }

        internal static void SetChatPlateRegistered(BasisRemoteNamePlate p, bool registered)
        {
            int index = p.ChatRegistryIndex;
            if (registered)
            {
                if (index >= 0) return;
                p.ChatRegistryIndex = chatPlates.Count;
                chatPlates.Add(p);
                return;
            }
            if (index < 0) return;
            int last = chatPlates.Count - 1;
            BasisRemoteNamePlate moved = chatPlates[last];
            chatPlates[index] = moved;
            moved.ChatRegistryIndex = index;
            chatPlates.RemoveAt(last);
            p.ChatRegistryIndex = -1;
        }

        public static void Dispose()
        {
            BasisNetworkModeration.OnGlobalSafeDisplayNamesForcedChanged -= OnSafeDisplayNamesForcedChanged;
            UiLook.MotionChanged -= ApplyColors;
            UiStyleSettings.Updated -= OnMenuColorsChanged;

            for (int i = 0; i < count; i++)
            {
                if (plates[i] != null) plates[i].RegistryIndex = -1;
            }
            System.Array.Clear(plates, 0, count);
            for (int i = 0; i < talkingPlates.Count; i++)
            {
                if (talkingPlates[i] != null) talkingPlates[i].IsTalking = false;
            }
            talkingPlates.Clear();
            for (int i = 0; i < chatPlates.Count; i++)
            {
                if (chatPlates[i] != null) chatPlates[i].ChatRegistryIndex = -1;
            }
            chatPlates.Clear();
            bakeQueue.Clear();

            BasisGlobalNamePlateRenderer.Dispose();
            BasisNamePlateDepthMaterials.Dispose();
            if (sharedPanelMaterial != null)
            {
                Object.Destroy(sharedPanelMaterial);
                sharedPanelMaterial = null;
            }

            count = 0;
            _initialized = false;
        }

        /// <summary>Call in Update.</summary>
        public static void ScheduleSimulate(double now)
        {
            ProcessBakeQueue();
        }

        public static bool NamesVisible()
        {
            if (!NamePlateEnabled) return false;
            if (NamePlateMenuOnly && BasisMainMenu.Instance == null) return false;
            return true;
        }

        /// <summary>
        /// Call in LateUpdate (or end-of-frame), once the bone system is done with the plates' transforms.
        /// </summary>
        public static void CompleteNamePlates(double now)
        {
            // Detect menu open/close transitions for menu-only mode
            if (NamePlateMenuOnly && NamePlateEnabled)
            {
                bool menuOpen = BasisMainMenu.Instance != null;
                if (menuOpen != lastMenuOpenState)
                {
                    lastMenuOpenState = menuOpen;
                    SetAllPlateVisibility();
                }
            }

            BasisNamePlateDepthMaterials.UpdateDepthPull(PlateWorldScale());

            for (int i = talkingPlates.Count - 1; i >= 0; i--)
            {
                BasisRemoteNamePlate p = talkingPlates[i];
                if (p.UpdateVoice(now)) continue;
                p.IsTalking = false;
                talkingPlates.RemoveAt(i);
            }

            float deltaTime = Time.deltaTime;
            BasisNamePlateOverlayLimiter.BeginFrame();
            // Reverse: UpdateChatTimeout can unregister (swap-back) the current entry.
            for (int i = chatPlates.Count - 1; i >= 0; i--)
            {
                var p = chatPlates[i];
                p.UpdateChatTimeout(now);
                p.AnimateChat(now);
                BasisNamePlateOverlayLimiter.Consider(p);
            }
            BasisNamePlateOverlayLimiter.Apply(Basis.Scripts.Drivers.BasisLocalCameraDriver.Position);

            if (UseGlobalNamePlateMesh)
            {
                BasisGlobalNamePlateRenderer.Rebuild(now, deltaTime);
                return;
            }
            BasisNamePlateDistance distance = BasisNamePlateDistance.Current();
            Vector3 viewer = Basis.Scripts.Drivers.BasisLocalCameraDriver.Position;
            for (int i = 0; i < count; i++)
            {
                plates[i].PresentSingle(now, deltaTime, distance, viewer);
            }
        }
    }
}
