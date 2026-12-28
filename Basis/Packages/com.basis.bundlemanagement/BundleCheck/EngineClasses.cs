using System;
using System.Collections.Generic;
using System.Globalization;

namespace Basis.BundleCheck
{
    /// <summary>
    /// The engine's own classes by the number files name them with, taken from editor 6000.7.1f1: C is a component, M a project-wide
    /// manager (which no content brings), A everything else. BundleCheckEngineClassesTests holds the table against the editor in use.
    /// </summary>
    public static class EngineClasses
    {
        public enum Kind
        {
            Unknown,
            Asset,
            Component,
            Manager,
        }

        public const string Table = "1AUnityEngine.GameObject;2CUnityEngine.Component;3ALevelGameManager;4CUnityEngine.Transform;5MTimeManager;6MGlobalGameManager;"
            + "8CUnityEngine.Behaviour;9MGameManager;11MAudioManager;13MInputManager;18AEditorExtension;19MPhysics2DSettings;"
            + "20CUnityEngine.Camera;21AUnityEngine.Material;23CUnityEngine.MeshRenderer;25CUnityEngine.Renderer;27AUnityEngine.Texture;28AUnityEngine.Texture2D;"
            + "29AOcclusionCullingSettings;30MUnityEngine.Rendering.GraphicsSettings;33CUnityEngine.MeshFilter;41CUnityEngine.OcclusionPortal;43AUnityEngine.Mesh;45CUnityEngine.Skybox;"
            + "47MUnityEngine.QualitySettings;48AUnityEngine.Shader;49AUnityEngine.TextAsset;50CUnityEngine.Rigidbody2D;53CUnityEngine.Collider2D;54CUnityEngine.Rigidbody;"
            + "55MPhysicsManager;56CUnityEngine.Collider;57CUnityEngine.Joint;58CUnityEngine.CircleCollider2D;59CUnityEngine.HingeJoint;60CUnityEngine.PolygonCollider2D;"
            + "61CUnityEngine.BoxCollider2D;62AUnityEngine.PhysicsMaterial2D;64CUnityEngine.MeshCollider;65CUnityEngine.BoxCollider;66CUnityEngine.CompositeCollider2D;68CUnityEngine.EdgeCollider2D;"
            + "70CUnityEngine.CapsuleCollider2D;72AUnityEngine.ComputeShader;74AUnityEngine.AnimationClip;75CUnityEngine.ConstantForce;78MTagManager;81CUnityEngine.AudioListener;"
            + "82CUnityEngine.AudioSource;83AUnityEngine.AudioClip;84AUnityEngine.RenderTexture;86AUnityEngine.CustomRenderTexture;89AUnityEngine.Cubemap;90AUnityEngine.Avatar;"
            + "91AAnimatorController;93AUnityEngine.RuntimeAnimatorController;94MShaderNameRegistry;95CUnityEngine.Animator;96CUnityEngine.TrailRenderer;98MDelayedCallManager;"
            + "102CUnityEngine.TextMesh;104AUnityEngine.RenderSettings;108CUnityEngine.Light;109AShaderInclude;110ABaseAnimationTrack;111CUnityEngine.Animation;"
            + "114CMonoBehaviour;115AMonoScript;116MMonoManager;117AUnityEngine.Texture3D;118ANewAnimationTrack;119CUnityEngine.Projector;"
            + "120CUnityEngine.LineRenderer;121AUnityEngine.Flare;122CUnityEngine.Halo;123CUnityEngine.LensFlare;124CUnityEngine.FlareLayer;126MNavMeshProjectSettings;"
            + "128AUnityEngine.Font;129MPlayerSettings;130ANamedObject;134AUnityEngine.PhysicsMaterial;135CUnityEngine.SphereCollider;136CUnityEngine.CapsuleCollider;"
            + "137CUnityEngine.SkinnedMeshRenderer;138CUnityEngine.FixedJoint;141MBuildSettings;142AUnityEngine.AssetBundle;143CUnityEngine.CharacterController;144CUnityEngine.CharacterJoint;"
            + "145CUnityEngine.SpringJoint;146CUnityEngine.WheelCollider;147MResourceManager;150AUnityEngine.PreloadData;153CUnityEngine.ConfigurableJoint;154CUnityEngine.TerrainCollider;"
            + "156AUnityEngine.TerrainData;157AUnityEngine.LightmapSettings;158AUnityEngine.WebCamTexture;159AEditorSettings;162AEditorUserSettings;164CUnityEngine.AudioReverbFilter;"
            + "165CUnityEngine.AudioHighPassFilter;166CUnityEngine.AudioChorusFilter;167CUnityEngine.AudioReverbZone;168CUnityEngine.AudioEchoFilter;169CUnityEngine.AudioLowPassFilter;170CUnityEngine.AudioDistortionFilter;"
            + "171AUnityEngine.SparseTexture;180CUnityEngine.AudioBehaviour;181CAudioFilter;182CUnityEngine.WindZone;183CUnityEngine.Cloth;187AUnityEngine.Texture2DArray;"
            + "188AUnityEngine.CubemapArray;191CUnityEngine.AI.OffMeshLink;192CUnityEngine.OcclusionArea;193CUnityEngine.Tree;195CUnityEngine.AI.NavMeshAgent;196ANavMeshSettings;"
            + "198CUnityEngine.ParticleSystem;199CUnityEngine.ParticleSystemRenderer;200AUnityEngine.ShaderVariantCollection;205CUnityEngine.LODGroup;206ABlendTree;207AUnityEngine.Motion;"
            + "208CUnityEngine.AI.NavMeshObstacle;210CUnityEngine.Rendering.SortingGroup;212CUnityEngine.SpriteRenderer;213AUnityEngine.Sprite;214ACachedSpriteAtlas;215CUnityEngine.ReflectionProbe;"
            + "218CUnityEngine.Terrain;220CUnityEngine.LightProbeGroup;221AUnityEngine.AnimatorOverrideController;222CUnityEngine.CanvasRenderer;223CUnityEngine.Canvas;224CUnityEngine.RectTransform;"
            + "225CUnityEngine.CanvasGroup;226AUnityEngine.BillboardAsset;227CUnityEngine.BillboardRenderer;228AUnityEngine.SpeedTreeWindAsset;229CUnityEngine.AnchoredJoint2D;230CUnityEngine.Joint2D;"
            + "231CUnityEngine.SpringJoint2D;232CUnityEngine.DistanceJoint2D;233CUnityEngine.HingeJoint2D;234CUnityEngine.SliderJoint2D;235CUnityEngine.WheelJoint2D;236MClusterInputManager;"
            + "237ABaseVideoTexture;238AUnityEngine.AI.NavMeshData;240AUnityEngine.Audio.AudioMixer;241AAudioMixerController;243AAudioMixerGroupController;244AAudioMixerEffectController;"
            + "245AAudioMixerSnapshotController;246CUnityEngine.PhysicsUpdateBehaviour2D;247CUnityEngine.ConstantForce2D;248CUnityEngine.Effector2D;249CUnityEngine.AreaEffector2D;250CUnityEngine.PointEffector2D;"
            + "251CUnityEngine.PlatformEffector2D;252CUnityEngine.SurfaceEffector2D;253CUnityEngine.BuoyancyEffector2D;254CUnityEngine.RelativeJoint2D;255CUnityEngine.FixedJoint2D;256CUnityEngine.FrictionJoint2D;"
            + "257CUnityEngine.TargetJoint2D;258AUnityEngine.LightProbes;259CUnityEngine.LightProbeProxyVolume;271ASampleClip;272AUnityEngine.Audio.AudioMixerSnapshot;273AUnityEngine.Audio.AudioMixerGroup;"
            + "290AUnityEngine.AssetBundleManifest;300MRuntimeInitializeOnLoadManager;310MUnityEngine.Connect.UnityConnectSettings;319AUnityEngine.AvatarMask;320CUnityEngine.Playables.PlayableDirector;328CUnityEngine.Video.VideoPlayer;"
            + "329AUnityEngine.Video.VideoClip;330CUnityEngine.ParticleSystemForceField;331CUnityEngine.SpriteMask;363AOcclusionCullingData;900AUnityEngine.MarshallingTestObject;1001APrefabInstance;"
            + "1002AEditorExtensionImpl;1003AAssetImporter;1005AMesh3DSImporter;1006ATextureImporter;1007AShaderImporter;1008AComputeShaderImporter;"
            + "1020AAudioImporter;1026AHierarchyState;1028AAssetMetaData;1029ADefaultAsset;1030ADefaultImporter;1031ATextScriptImporter;"
            + "1032ASceneAsset;1034ANativeFormatImporter;1035AMonoImporter;1038ALibraryAssetImporter;1040AModelImporter;1041AFBXImporter;"
            + "1042ATrueTypeFontImporter;1045AEditorBuildSettings;1048AInspectorExpandedState;1049AAnnotationManager;1050APluginImporter;1051AEditorUserBuildSettings;"
            + "1055AIHVImageFormatImporter;1101AAnimatorStateTransition;1102AAnimatorState;1105AHumanTemplate;1107AAnimatorStateMachine;1108APreviewAnimationClip;"
            + "1109AAnimatorTransition;1110ASpeedTreeImporter;1111AAnimatorTransitionBase;1113ALightmapParameters;1120ALightingDataAsset;1124ASketchUpImporter;"
            + "1125ABuildReport;1126APackedAssets;1127AVideoClipImporter;19719996CUnityEngine.Tilemaps.TilemapCollider2D;41386430AImportLog;55640938AUnityEngine.Rendering.GraphicsStateCollection;"
            + "73398921CUnityEngine.VFX.VFXRenderer;156049354CUnityEngine.Grid;156483287AScenesUsingAssets;171741748CUnityEngine.ArticulationBody;176606843MPhysicsCoreProjectSettings2D;181963792APreset;"
            + "209234237AShaderIncludeReflection;285090594CIConstraint;294290339AAssemblyDefinitionReferenceImporter;330615474AContentSummary;355983997AUnityEngine.Audio.AudioResource;369655926AAssetImportInProgressProxy;"
            + "382020655APluginBuildInfo;382093023AUnityEngine.UIElements.UIAnimationBinder;387306366AMemorySettings;392092235AUnityEngine.UIElements.UIAnimationClip;403037118ASinglePassBuildImporter;403037119ASinglePassShaderImporter;"
            + "426301858AEditorProjectAccess;468431735APrefabImporter;475525288AUnityEngine.WebGPUDeviceFilterLists;483693784CUnityEngine.Tilemaps.TilemapRenderer;612988286ASpriteAtlasAsset;638013454ASpriteAtlasDatabase;"
            + "641289076AAudioBuildInfo;644342135ACachedSpriteAtlasRuntimeData;655991488MMultiplayerManager;662584278AAssemblyDefinitionReferenceAsset;668709126ABuiltAssetBundleInfoSet;687078895AUnityEngine.U2D.SpriteAtlas;"
            + "687930938AUnityEngine.BlobObject;702665669AUnityEngine.DifferentMarshallingTestObject;747330370ARayTracingShaderImporter;815301076APreviewImporter;825902497AUnityEngine.Rendering.RayTracingShader;850595691AUnityEngine.LightingSettings;"
            + "877146078APlatformModuleSetup;890905787AVersionControlSettings;893571522CUnityEngine.CustomCollider2D;895512359CUnityEngine.Animations.AimConstraint;937362698MVFXManager;947337230ARoslynAnalyzerConfigAsset;"
            + "954905827ARuleSetFileAsset;994735392AVisualEffectSubgraph;994735403AVisualEffectSubgraphOperator;994735404AVisualEffectSubgraphBlock;1001480554APrefab;1027052791ALocalizationImporter;"
            + "1120581460CUnityEngine.RenderAs2D;1138963649ABuildProfilePlayerSettings;1152215463AAssemblyDefinitionAsset;1154873562ASceneVisibilityState;1183024399CUnityEngine.Animations.LookAtConstraint;1210832254ASpriteAtlasImporter;"
            + "1223240404AMultiArtifactTestImporter;1233149941AUnityEngine.Audio.AudioContainerElement;1268269756AGameObjectRecorder;1307931743AUnityEngine.Audio.AudioRandomContainer;1325145578ALightingDataAssetParent;1386491679APresetManager;"
            + "1403656975MStreamingManager;1480428607AUnityEngine.LowerResBlitTexture;1521398425AVideoBuildInfo;1542919678CUnityEngine.StreamingController;1597193336ARoslynAdditionalFileAsset;1642787288ARoslynAdditionalFileImporter;"
            + "1652712579CUnityEngine.MultiplayerRolesData;1660057539ASceneRoots;1731078267ABrokenPrefabAsset;1733314517AShaderInterfaceReflection;1736697216AAndroidAssetPackImporter;1740304944AUnityEngine.VulkanDeviceFilterLists;"
            + "1742807556CUnityEngine.GridLayout;1766753193AAssemblyDefinitionImporter;1773428102CUnityEngine.Animations.ParentConstraint;1777034230ARuleSetFileImporter;1798438448AUnityEngine.D3D12DeviceFilterLists;1818360608CUnityEngine.Animations.PositionConstraint;"
            + "1818360609CUnityEngine.Animations.RotationConstraint;1818360610CUnityEngine.Animations.ScaleConstraint;1839735485CUnityEngine.Tilemaps.Tilemap;1896753125APackageManifest;1896753126APackageManifestImporter;1903396204ARoslynAnalyzerConfigImporter;"
            + "1931382933CUnityEngine.UIElements.UIRenderer;1931382934CUnityEngine.UIElements.PanelRenderer;1953259897AUnityEngine.TerrainLayer;1971053207CUnityEngine.U2D.SpriteShapeRenderer;2058629509AUnityEngine.VFX.VisualEffectAsset;2058629510AVisualEffectImporter;"
            + "2058629511AVisualEffectResource;2059678085AUnityEngine.VFX.VisualEffectObject;2083052967CUnityEngine.VFX.VisualEffect;2083778819AUnityEngine.LocalizationAsset;2089858483AScriptedImporter;2103361453AShaderIncludeImporter;";

        private static readonly Dictionary<int, (Kind Kind, string Name)> ById = Parse();

        private static Dictionary<int, (Kind, string)> Parse()
        {
            Dictionary<int, (Kind, string)> classes = new Dictionary<int, (Kind, string)>();
            foreach (string entry in Table.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int digits = 0;
                while (char.IsDigit(entry[digits]))
                {
                    digits++;
                }
                Kind kind = entry[digits] == 'C' ? Kind.Component : entry[digits] == 'M' ? Kind.Manager : Kind.Asset;
                classes.Add(int.Parse(entry.Substring(0, digits), CultureInfo.InvariantCulture), (kind, entry.Substring(digits + 1)));
            }
            return classes;
        }

        public static Kind KindOf(int classId) => ById.TryGetValue(classId, out (Kind Kind, string Name) entry) ? entry.Kind : Kind.Unknown;

        /// <summary>The full name of the class as scripts see it, or null.</summary>
        public static string NameOf(int classId) => ById.TryGetValue(classId, out (Kind Kind, string Name) entry) ? entry.Name : null;
    }
}
