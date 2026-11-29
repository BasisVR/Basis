using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Basis.Editor.Localization;
using Basis.Scripts.BasisSdk;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

public sealed class BasisContentStats
{
    public enum ContentKind { Avatar, Prop, World }
    public enum Severity { Info, Warning, Error }
    public enum Platform { PC, Android }
    public enum Fix { None, TextureQuality, TextureReadable, RemoveMissingScripts, TrimMaterialSlots, ShowTextures, ShowMeshes, ShowMaterials }
    public struct Issue
    {
        public Severity Severity;
        public string Message;
        public UObject Context;
        public Fix Fix;
        public Platform Platform;
        public TextureInfo Texture;
        public MeshInfo Mesh;
    }
    public sealed class TextureInfo
    {
        public Texture Texture;
        public TextureImporter Importer;
        public string Path, Shape, CurrentFormat, PcFormat, AndroidFormat;
        public int Width, Height, PcWidth, PcHeight, AndroidWidth, AndroidHeight, Mips, MaterialUses, SourceWidth, SourceHeight, PcMaxSize, AndroidMaxSize;
        public TextureImporterFormat PcSetting, AndroidSetting, PcAutomatic, AndroidAutomatic;
        public long CurrentBytes, PcBytes, AndroidBytes;
        public bool Readable, Estimated, Mipmapped;
        public long BytesFor(Platform platform)
        {
            return platform == Platform.Android ? AndroidBytes : PcBytes;
        }
    }
    public sealed class MeshInfo
    {
        public Mesh Mesh;
        public Renderer Renderer;
        public bool Skinned, Active;
        public int Triangles, Vertices, SubMeshes, BlendShapes, Bones, MaterialSlots;
        public long Bytes;
    }
    public sealed class MaterialInfo
    {
        public Material Material;
        public string Shader;
        public int Uses, Textures;
        public long PcTextureBytes, AndroidTextureBytes;
        public long TextureBytesFor(Platform platform)
        {
            return platform == Platform.Android ? AndroidTextureBytes : PcTextureBytes;
        }
    }
    public sealed class Metric
    {
        public string Label;
        public double Value, AndroidValue, PcLimit, AndroidLimit;
        public bool Hard, HasLimit, Bytes, Decimal;
        public int Protected;
        public Fix Fix;
        public double ValueFor(Platform platform)
        {
            return platform == Platform.Android ? AndroidValue : Value;
        }
        public double LimitFor(Platform platform)
        {
            return platform == Platform.Android ? AndroidLimit : PcLimit;
        }
    }
    public ContentKind Kind;
    public string Name;
    public GameObject Root;
    public long Triangles, Vertices, ActiveTriangles, BeeTextureBytes, PcTextureBytes, AndroidTextureBytes, MeshBytes;
    public int SkinnedMeshes, BasicMeshes, MaterialSlots, UniqueMaterials, UniqueShaders, Bones, BlendShapes, Animators, Lights, RealtimeLights, ShadowLights, ParticleSystems, MaxParticles, TrailRenderers, LineRenderers, Cloth, Colliders, Rigidbodies, AudioSources, Cameras, ReflectionProbes, JiggleRigs, JiggleColliders, CilboxScripts, MissingScripts, PoliceRemoved, PoliceConverted, GameObjects, InactiveRenderers, EditorOnlyObjects;
    public float BoundsSize;
    public Vector3 BoundsExtents;
    public string GraphicsPipeline;
    public readonly List<TextureInfo> TextureList = new List<TextureInfo>();
    public readonly List<MeshInfo> MeshList = new List<MeshInfo>();
    public readonly List<MaterialInfo> MaterialList = new List<MaterialInfo>();
    public readonly List<KeyValuePair<string, int>> ComponentCounts = new List<KeyValuePair<string, int>>();
    public readonly List<Metric> Metrics = new List<Metric>();
    public readonly List<Issue> Issues = new List<Issue>();
    public readonly List<GameObject> Roots = new List<GameObject>();
    public double CollectMilliseconds;
    public static readonly int[] SizeChoices = { 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192 };
    public static readonly TextureImporterFormat[] PcFormatChoices = { TextureImporterFormat.Automatic, TextureImporterFormat.BC7, TextureImporterFormat.DXT5, TextureImporterFormat.DXT1, TextureImporterFormat.DXT5Crunched, TextureImporterFormat.DXT1Crunched, TextureImporterFormat.BC5, TextureImporterFormat.BC4 };
    public static readonly TextureImporterFormat[] AndroidFormatChoices = { TextureImporterFormat.Automatic, TextureImporterFormat.ASTC_4x4, TextureImporterFormat.ASTC_5x5, TextureImporterFormat.ASTC_6x6, TextureImporterFormat.ASTC_8x8, TextureImporterFormat.ASTC_10x10, TextureImporterFormat.ASTC_12x12, TextureImporterFormat.ETC2_RGBA8, TextureImporterFormat.ETC2_RGB4 };
    public const long TextureWarnBytes = 8L * 1024 * 1024, TextureBadBytes = 32L * 1024 * 1024;
    private static readonly string[] UnityColliderNames = { "MeshCollider", "BoxCollider", "SphereCollider", "CapsuleCollider", "TerrainCollider", "WheelCollider", "CharacterController" };
    private static readonly Regex AstcBlock = new Regex(@"ASTC_(?:HDR_)?(?:RGBA?_)?(\d+)x(\d+)", RegexOptions.Compiled);
    public const string PcPlatformName = "Standalone", AndroidPlatformName = "Android";
    public const int LargeTextureSize = 4096, LargeAndroidTextureSize = 2048;
    public long TextureBytesFor(Platform platform)
    {
        return platform == Platform.Android ? AndroidTextureBytes : PcTextureBytes;
    }
    public long VramFor(Platform platform)
    {
        return TextureBytesFor(platform) + MeshBytes;
    }
    public int Count(Severity severity)
    {
        int count = 0;
        for (int Index = 0; Index < Issues.Count; Index++)
        {
            if (Issues[Index].Severity == severity)
            {
                count++;
            }
        }
        return count;
    }
    public static ContentKind KindOf(BasisContentBase content)
    {
        if (content is BasisAvatar)
        {
            return ContentKind.Avatar;
        }
        if (content is BasisScene)
        {
            return ContentKind.World;
        }
        return ContentKind.Prop;
    }
    public static BasisContentStats Collect(BasisContentBase content)
    {
        BasisContentStats stats = new BasisContentStats();
        if (content == null)
        {
            return stats;
        }
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        stats.Kind = KindOf(content);
        stats.Root = content.gameObject;
        stats.Name = content.BasisBundleDescription != null && !string.IsNullOrEmpty(content.BasisBundleDescription.AssetBundleName) ? content.BasisBundleDescription.AssetBundleName : content.gameObject.name;
        stats.GraphicsPipeline = GraphicsSettings.currentRenderPipeline == null ? "Built-in" : GraphicsSettings.currentRenderPipeline.GetType().Name;
        List<GameObject> roots = stats.Roots;
        if (stats.Kind == ContentKind.World)
        {
            Scene scene = content.gameObject.scene;
            roots.AddRange(scene.GetRootGameObjects());
            Bounds bounds = BasisBundleBuild.CalculateSceneBounds(scene);
            stats.BoundsExtents = bounds.extents;
        }
        else
        {
            roots.Add(content.gameObject);
            Bounds bounds = BasisBundleBuild.CalculateLocalRenderBounds(content.gameObject);
            stats.BoundsExtents = bounds.extents;
        }
        stats.BoundsSize = (stats.BoundsExtents * 2f).magnitude;
        List<Component> components = new List<Component>();
        for (int Index = 0; Index < roots.Count; Index++)
        {
            Gather(roots[Index].transform, true, components, stats);
        }
        stats.Measure(components);
        BundledContentHolder.Selector selector = stats.Kind == ContentKind.Avatar ? BundledContentHolder.Selector.Avatar : stats.Kind == ContentKind.World ? BundledContentHolder.Selector.World : BundledContentHolder.Selector.Prop;
        for (int Index = 0; Index < roots.Count; Index++)
        {
            List<BasisContentPolicePreflight.Finding> findings = BasisContentPolicePreflight.Inspect(roots[Index], selector);
            for (int FindingIndex = 0; FindingIndex < findings.Count; FindingIndex++)
            {
                if (findings[FindingIndex].Converted)
                {
                    stats.PoliceConverted++;
                }
                else
                {
                    stats.PoliceRemoved++;
                }
            }
        }
        stats.BuildMetrics();
        stats.BuildIssues();
        watch.Stop();
        stats.CollectMilliseconds = watch.Elapsed.TotalMilliseconds;
        return stats;
    }
    private static void Gather(Transform transform, bool isRoot, List<Component> components, BasisContentStats stats)
    {
        if (!isRoot && transform.CompareTag("EditorOnly"))
        {
            stats.EditorOnlyObjects++;
            return;
        }
        stats.GameObjects++;
        stats.MissingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
        components.AddRange(transform.GetComponents<Component>());
        int childCount = transform.childCount;
        for (int Index = 0; Index < childCount; Index++)
        {
            Gather(transform.GetChild(Index), false, components, stats);
        }
    }
    private void Measure(List<Component> components)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>();
        HashSet<Transform> uniqueBones = new HashSet<Transform>();
        Dictionary<Material, MaterialInfo> materials = new Dictionary<Material, MaterialInfo>();
        HashSet<Shader> shaders = new HashSet<Shader>();
        Dictionary<Mesh, long> meshBytes = new Dictionary<Mesh, long>();
        for (int Index = 0; Index < components.Count; Index++)
        {
            Component component = components[Index];
            if (component == null)
            {
                continue;
            }
            Type type = component.GetType();
            string typeName = type.Name;
            counts.TryGetValue(typeName, out int existing);
            counts[typeName] = existing + 1;
            if (BasisCilboxTypeCheck.IsCilboxable(type) || typeName == "CilboxProxy")
            {
                CilboxScripts++;
            }
            switch (component)
            {
                case SkinnedMeshRenderer smr:
                {
                    SkinnedMeshes++;
                    MeshInfo info = AddMesh(smr.sharedMesh, smr, true, meshBytes);
                    if (smr.bones != null)
                    {
                        info.Bones = smr.bones.Length;
                        for (int BoneIndex = 0; BoneIndex < smr.bones.Length; BoneIndex++)
                        {
                            if (smr.bones[BoneIndex] != null)
                            {
                                uniqueBones.Add(smr.bones[BoneIndex]);
                            }
                        }
                    }
                    break;
                }
                case MeshFilter meshFilter:
                {
                    BasicMeshes++;
                    meshFilter.TryGetComponent(out Renderer renderer);
                    AddMesh(meshFilter.sharedMesh, renderer, false, meshBytes).Active = meshFilter.gameObject.activeInHierarchy && renderer != null && renderer.enabled;
                    break;
                }
                case Animator _:
                {
                    Animators++;
                    break;
                }
                case Light light:
                {
                    Lights++;
                    if (light.lightmapBakeType != LightmapBakeType.Baked)
                    {
                        RealtimeLights++;
                        if (light.shadows != LightShadows.None)
                        {
                            ShadowLights++;
                        }
                    }
                    break;
                }
                case ParticleSystem particleSystem:
                {
                    ParticleSystems++;
                    MaxParticles += particleSystem.main.maxParticles;
                    break;
                }
                case TrailRenderer _:
                {
                    TrailRenderers++;
                    break;
                }
                case LineRenderer _:
                {
                    LineRenderers++;
                    break;
                }
                case Cloth _:
                {
                    Cloth++;
                    break;
                }
                case Rigidbody _:
                {
                    Rigidbodies++;
                    break;
                }
                case AudioSource _:
                {
                    AudioSources++;
                    break;
                }
                case Camera _:
                {
                    Cameras++;
                    break;
                }
                case ReflectionProbe _:
                {
                    ReflectionProbes++;
                    break;
                }
            }
            if (component is Renderer anyRenderer)
            {
                if (!anyRenderer.gameObject.activeInHierarchy || !anyRenderer.enabled)
                {
                    InactiveRenderers++;
                }
                Material[] shared = anyRenderer.sharedMaterials;
                MaterialSlots += shared.Length;
                for (int MaterialIndex = 0; MaterialIndex < shared.Length; MaterialIndex++)
                {
                    Material material = shared[MaterialIndex];
                    if (material == null)
                    {
                        continue;
                    }
                    if (!materials.TryGetValue(material, out MaterialInfo materialInfo))
                    {
                        materialInfo = new MaterialInfo { Material = material, Shader = material.shader != null ? material.shader.name : "(none)" };
                        materials.Add(material, materialInfo);
                        if (material.shader != null)
                        {
                            shaders.Add(material.shader);
                        }
                    }
                    materialInfo.Uses++;
                }
            }
        }
        for (int Index = 0; Index < UnityColliderNames.Length; Index++)
        {
            if (counts.TryGetValue(UnityColliderNames[Index], out int colliderCount))
            {
                Colliders += colliderCount;
            }
        }
        counts.TryGetValue("JiggleRig", out JiggleRigs);
        counts.TryGetValue("JiggleColliderExample", out JiggleColliders);
        Bones = uniqueBones.Count;
        UniqueMaterials = materials.Count;
        UniqueShaders = shaders.Count;
        foreach (long bytes in meshBytes.Values)
        {
            MeshBytes += bytes;
        }
        Dictionary<Texture, TextureInfo> textures = new Dictionary<Texture, TextureInfo>();
        foreach (MaterialInfo materialInfo in materials.Values)
        {
            int[] ids = materialInfo.Material.GetTexturePropertyNameIDs();
            HashSet<Texture> seen = new HashSet<Texture>();
            for (int Index = 0; Index < ids.Length; Index++)
            {
                Texture texture = materialInfo.Material.GetTexture(ids[Index]);
                if (texture == null || !seen.Add(texture))
                {
                    continue;
                }
                if (!textures.TryGetValue(texture, out TextureInfo textureInfo))
                {
                    textureInfo = Describe(texture);
                    textures.Add(texture, textureInfo);
                    BeeTextureBytes += textureInfo.CurrentBytes;
                    PcTextureBytes += textureInfo.PcBytes;
                    AndroidTextureBytes += textureInfo.AndroidBytes;
                }
                textureInfo.MaterialUses++;
                materialInfo.Textures++;
                materialInfo.PcTextureBytes += textureInfo.PcBytes;
                materialInfo.AndroidTextureBytes += textureInfo.AndroidBytes;
            }
        }
        TextureList.AddRange(textures.Values.OrderByDescending(t => t.PcBytes));
        MeshList.Sort((a, b) => b.Triangles.CompareTo(a.Triangles));
        MaterialList.AddRange(materials.Values.OrderByDescending(m => m.PcTextureBytes));
        ComponentCounts.AddRange(counts.OrderByDescending(kvp => kvp.Value).ThenBy(kvp => kvp.Key));
    }
    private MeshInfo AddMesh(Mesh mesh, Renderer renderer, bool skinned, Dictionary<Mesh, long> meshBytes)
    {
        MeshInfo info = new MeshInfo { Mesh = mesh, Renderer = renderer, Skinned = skinned };
        info.Active = renderer != null && renderer.gameObject.activeInHierarchy && renderer.enabled;
        info.MaterialSlots = renderer != null ? renderer.sharedMaterials.Length : 0;
        if (mesh != null)
        {
            info.Vertices = mesh.vertexCount;
            info.SubMeshes = mesh.subMeshCount;
            info.BlendShapes = mesh.blendShapeCount;
            for (int Index = 0; Index < mesh.subMeshCount; Index++)
            {
                if (mesh.GetTopology(Index) == MeshTopology.Triangles)
                {
                    info.Triangles += (int)(mesh.GetIndexCount(Index) / 3);
                }
            }
            if (!meshBytes.TryGetValue(mesh, out long bytes))
            {
                bytes = MeshMemory(mesh);
                meshBytes.Add(mesh, bytes);
            }
            info.Bytes = bytes;
            Triangles += info.Triangles;
            Vertices += info.Vertices;
            BlendShapes += info.BlendShapes;
            if (info.Active)
            {
                ActiveTriangles += info.Triangles;
            }
        }
        MeshList.Add(info);
        return info;
    }
    private static long MeshMemory(Mesh mesh)
    {
        long bytes = 0;
        for (int Stream = 0; Stream < mesh.vertexBufferCount; Stream++)
        {
            bytes += (long)mesh.GetVertexBufferStride(Stream) * mesh.vertexCount;
        }
        long indices = 0;
        for (int Index = 0; Index < mesh.subMeshCount; Index++)
        {
            indices += (long)mesh.GetIndexCount(Index);
        }
        bytes += indices * (mesh.indexFormat == IndexFormat.UInt32 ? 4 : 2);
        return bytes;
    }
    private static TextureInfo Describe(Texture texture)
    {
        TextureInfo info = new TextureInfo { Texture = texture, Path = AssetDatabase.GetAssetPath(texture), Width = texture.width, Height = texture.height, Mips = texture.mipmapCount, Shape = texture.dimension.ToString() };
        info.CurrentFormat = texture.graphicsFormat.ToString();
        info.CurrentBytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
        info.Readable = texture.isReadable;
        TextureImporter importer = string.IsNullOrEmpty(info.Path) ? null : AssetImporter.GetAtPath(info.Path) as TextureImporter;
        if (importer == null || !Estimate(importer, texture, Platform.PC, info) || !Estimate(importer, texture, Platform.Android, info))
        {
            info.PcBytes = info.AndroidBytes = info.CurrentBytes;
            info.PcFormat = info.AndroidFormat = info.CurrentFormat;
            info.PcWidth = info.AndroidWidth = info.Width;
            info.PcHeight = info.AndroidHeight = info.Height;
            info.Estimated = false;
        }
        else
        {
            info.Estimated = true;
            info.Readable = importer.isReadable;
            info.Mipmapped = importer.mipmapEnabled;
            info.Importer = texture is Texture2D ? importer : null;
        }
        return info;
    }
    private static bool Estimate(TextureImporter importer, Texture texture, Platform platform, TextureInfo info)
    {
        int faces = 1;
        if (texture is Cubemap)
        {
            faces = 6;
        }
        else if (!(texture is Texture2D))
        {
            return false;
        }
        string platformName = PlatformName(platform);
        TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platformName);
        bool overridden = settings != null && settings.overridden;
        int maxSize = overridden ? settings.maxTextureSize : importer.maxTextureSize;
        TextureImporterFormat setting = overridden ? settings.format : TextureImporterFormat.Automatic;
        TextureImporterFormat automatic = importer.GetAutomaticFormat(platformName);
        TextureImporterFormat importerFormat = setting == TextureImporterFormat.Automatic ? automatic : setting;
        double bitsPerPixel = BitsPerPixel(importerFormat.ToString());
        if (bitsPerPixel <= 0)
        {
            return false;
        }
        int width = texture.width, height = texture.height;
        if (faces == 1)
        {
            importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
            if (sourceWidth > 0 && sourceHeight > 0)
            {
                width = sourceWidth;
                height = sourceHeight;
            }
            if (importer.npotScale != TextureImporterNPOTScale.None && importer.textureType != TextureImporterType.Sprite && importer.textureType != TextureImporterType.GUI)
            {
                width = Mathf.NextPowerOfTwo(width);
                height = Mathf.NextPowerOfTwo(height);
            }
            info.SourceWidth = width;
            info.SourceHeight = height;
            Fit(maxSize, ref width, ref height);
        }
        long bytes = TextureBytes(width, height, bitsPerPixel, importer.mipmapEnabled) * faces;
        if (platform == Platform.Android)
        {
            info.AndroidBytes = bytes;
            info.AndroidFormat = importerFormat.ToString();
            info.AndroidWidth = width;
            info.AndroidHeight = height;
            info.AndroidMaxSize = maxSize;
            info.AndroidSetting = setting;
            info.AndroidAutomatic = automatic;
        }
        else
        {
            info.PcBytes = bytes;
            info.PcFormat = importerFormat.ToString();
            info.PcWidth = width;
            info.PcHeight = height;
            info.PcMaxSize = maxSize;
            info.PcSetting = setting;
            info.PcAutomatic = automatic;
        }
        return true;
    }
    private static void Fit(int maxSize, ref int width, ref int height)
    {
        while (width > maxSize || height > maxSize)
        {
            width = Mathf.Max(1, width / 2);
            height = Mathf.Max(1, height / 2);
        }
    }
    private static long TextureBytes(int width, int height, double bitsPerPixel, bool mipmapped)
    {
        double total = width * (double)height * bitsPerPixel / 8.0;
        if (mipmapped)
        {
            total *= 4.0 / 3.0;
        }
        return (long)total;
    }
    public static string PlatformName(Platform platform)
    {
        return platform == Platform.Android ? AndroidPlatformName : PcPlatformName;
    }
    public static int MaxSizeFor(TextureInfo texture, Platform platform)
    {
        return platform == Platform.Android ? texture.AndroidMaxSize : texture.PcMaxSize;
    }
    public static TextureImporterFormat SettingFor(TextureInfo texture, Platform platform)
    {
        return platform == Platform.Android ? texture.AndroidSetting : texture.PcSetting;
    }
    public static TextureImporterFormat AutomaticFor(TextureInfo texture, Platform platform)
    {
        return platform == Platform.Android ? texture.AndroidAutomatic : texture.PcAutomatic;
    }
    public static int LargestSideFor(TextureInfo texture, Platform platform)
    {
        return platform == Platform.Android ? Mathf.Max(texture.AndroidWidth, texture.AndroidHeight) : Mathf.Max(texture.PcWidth, texture.PcHeight);
    }
    public static string FormatFor(TextureInfo texture, Platform platform)
    {
        return platform == Platform.Android ? texture.AndroidFormat : texture.PcFormat;
    }
    public static long ProjectBytes(TextureInfo texture, Platform platform, int maxSize, TextureImporterFormat setting)
    {
        TextureImporterFormat format = setting == TextureImporterFormat.Automatic ? AutomaticFor(texture, platform) : setting;
        double bitsPerPixel = BitsPerPixel(format.ToString());
        if (bitsPerPixel <= 0)
        {
            return -1;
        }
        int width = texture.SourceWidth, height = texture.SourceHeight;
        Fit(maxSize, ref width, ref height);
        return TextureBytes(width, height, bitsPerPixel, texture.Mipmapped);
    }
    private static void WriteOverride(TextureImporter importer, Platform platform, int maxSize, TextureImporterFormat format)
    {
        string platformName = PlatformName(platform);
        TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platformName);
        if (!settings.overridden)
        {
            importer.GetDefaultPlatformTextureSettings().CopyTo(settings);
            settings.name = platformName;
        }
        settings.overridden = true;
        settings.maxTextureSize = maxSize;
        settings.format = format;
        importer.SetPlatformTextureSettings(settings);
    }
    public static void ApplyTextureQuality(TextureInfo texture, Platform platform, int maxSize, TextureImporterFormat format)
    {
        if (texture.Importer == null)
        {
            return;
        }
        WriteOverride(texture.Importer, platform, maxSize, format);
        texture.Importer.SaveAndReimport();
    }
    public static void DisableReadWrite(TextureInfo texture)
    {
        TextureImporter importer = texture.Importer != null ? texture.Importer : AssetImporter.GetAtPath(texture.Path) as TextureImporter;
        if (importer == null)
        {
            return;
        }
        importer.isReadable = false;
        importer.SaveAndReimport();
    }
    public void RemoveMissingScripts()
    {
        for (int Index = 0; Index < Roots.Count; Index++)
        {
            if (Roots[Index] == null)
            {
                continue;
            }
            Transform[] transforms = Roots[Index].GetComponentsInChildren<Transform>(true);
            for (int TransformIndex = 0; TransformIndex < transforms.Length; TransformIndex++)
            {
                GameObject gameObject = transforms[TransformIndex].gameObject;
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(gameObject) > 0)
                {
                    Undo.RegisterCompleteObjectUndo(gameObject, "Remove Missing Scripts");
                    GameObjectUtility.RemoveMonoBehavioursWithMissingScript(gameObject);
                }
            }
        }
    }
    public static void TrimMaterialSlots(MeshInfo mesh)
    {
        if (mesh == null || mesh.Renderer == null || mesh.SubMeshes <= 0)
        {
            return;
        }
        Undo.RecordObject(mesh.Renderer, "Trim Material Slots");
        Material[] shared = mesh.Renderer.sharedMaterials;
        Array.Resize(ref shared, mesh.SubMeshes);
        mesh.Renderer.sharedMaterials = shared;
        PrefabUtility.RecordPrefabInstancePropertyModifications(mesh.Renderer);
    }
    private static double BitsPerPixel(string format)
    {
        Match astc = AstcBlock.Match(format);
        if (astc.Success)
        {
            return 128.0 / (int.Parse(astc.Groups[1].Value) * int.Parse(astc.Groups[2].Value));
        }
        switch (format)
        {
            case "DXT1":
            case "DXT1Crunched":
            case "BC4":
            case "ETC_RGB4":
            case "ETC_RGB4Crunched":
            case "ETC2_RGB4":
            case "ETC2_RGB4_PUNCHTHROUGH_ALPHA":
            case "EAC_R":
            case "EAC_R_SIGNED":
            case "PVRTC_RGB4":
            case "PVRTC_RGBA4":
                return 4;
            case "PVRTC_RGB2":
            case "PVRTC_RGBA2":
                return 2;
            case "DXT5":
            case "DXT5Crunched":
            case "BC5":
            case "BC6H":
            case "BC7":
            case "ETC2_RGBA8":
            case "ETC2_RGBA8Crunched":
            case "EAC_RG":
            case "EAC_RG_SIGNED":
            case "Alpha8":
            case "R8":
                return 8;
            case "R16":
            case "RG16":
            case "RGB16":
            case "RGBA16":
            case "ARGB16":
            case "RHalf":
                return 16;
            case "RGB24":
            case "RGBA32":
            case "ARGB32":
            case "BGRA32":
            case "RGHalf":
            case "RFloat":
            case "RGB9E5":
            case "RG32":
                return 32;
            case "RGB48":
            case "RGBA64":
            case "RGBAHalf":
            case "RGFloat":
                return 64;
            case "RGBAFloat":
                return 128;
        }
        return 0;
    }
    private Metric AddMetric(string key, double value, double pcLimit, double androidLimit, bool hard, bool hasLimit, int protectedCount = 0, bool bytes = false, bool isDecimal = false)
    {
        Metric metric = new Metric { Label = BasisEditorLocalization.Get(key), Value = value, AndroidValue = value, PcLimit = pcLimit, AndroidLimit = androidLimit, Hard = hard, HasLimit = hasLimit, Protected = protectedCount, Bytes = bytes, Decimal = isDecimal };
        Metrics.Add(metric);
        return metric;
    }
    private void BuildMetrics()
    {
        bool limited = Kind != ContentKind.World;
        AddMetric("sdk.stats.metric.triangles", Triangles, 2000000, 100000, true, limited).Fix = Fix.ShowMeshes;
        AddMetric("sdk.stats.metric.textureMemory", BeeTextureBytes, 512.0 * 1024 * 1024, 64.0 * 1024 * 1024, true, limited, bytes: true).Fix = Fix.ShowTextures;
        AddMetric("sdk.stats.metric.materials", UniqueMaterials, 256, 16, true, limited).Fix = Fix.ShowMaterials;
        AddMetric("sdk.stats.metric.skinnedMeshes", SkinnedMeshes, 64, 8, true, limited).Fix = Fix.ShowMeshes;
        AddMetric("sdk.stats.metric.basicMeshes", BasicMeshes, 128, 16, true, limited).Fix = Fix.ShowMeshes;
        AddMetric("sdk.stats.metric.bones", Bones, 16384, 16384, true, limited);
        AddMetric("sdk.stats.metric.bounds", BoundsSize, 50, 50, true, limited, isDecimal: true);
        AddMetric("sdk.stats.metric.animators", Animators, 1, 1, false, limited, Kind == ContentKind.Avatar ? 1 : 0);
        AddMetric("sdk.stats.metric.lights", Lights, 0, 0, false, limited);
        AddMetric("sdk.stats.metric.particleSystems", ParticleSystems, 4, 1, false, limited);
        AddMetric("sdk.stats.metric.trailRenderers", TrailRenderers, 4, 1, false, limited);
        AddMetric("sdk.stats.metric.lineRenderers", LineRenderers, 4, 1, false, limited);
        AddMetric("sdk.stats.metric.cloth", Cloth, 1, 0, false, limited);
        AddMetric("sdk.stats.metric.colliders", Colliders, 1, 1, false, limited);
        AddMetric("sdk.stats.metric.jiggleRigs", JiggleRigs, 128, 48, false, limited);
        AddMetric("sdk.stats.metric.jiggleColliders", JiggleColliders, 64, 16, false, limited);
        AddMetric("sdk.stats.metric.cilbox", CilboxScripts, 5, 2, false, limited);
    }
    public static string FormatValue(Metric metric, double value)
    {
        if (metric.Bytes)
        {
            return FormatBytes((long)value);
        }
        if (metric.Decimal)
        {
            return value.ToString("0.0") + " m";
        }
        return ((long)value).ToString("N0");
    }
    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
        {
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " GB";
        }
        if (bytes >= 1024L * 1024)
        {
            return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
        }
        if (bytes >= 1024)
        {
            return (bytes / 1024.0).ToString("0.0") + " KB";
        }
        return bytes + " B";
    }
    public static string PlatformLabel(Platform platform)
    {
        return BasisEditorLocalization.Get(platform == Platform.Android ? "sdk.stats.platform.android" : "sdk.stats.platform.pc");
    }
    public static BasisEditorUI.State StateFor(Metric metric, Platform platform)
    {
        if (!metric.HasLimit)
        {
            return BasisEditorUI.State.Neutral;
        }
        double limit = metric.LimitFor(platform) + metric.Protected, value = metric.ValueFor(platform);
        if (value > limit)
        {
            return metric.Hard ? BasisEditorUI.State.Bad : BasisEditorUI.State.Warn;
        }
        if (metric.Hard && limit > 0 && value >= limit * 0.75)
        {
            return BasisEditorUI.State.Warn;
        }
        return BasisEditorUI.State.Good;
    }
    private void Add(Severity severity, string message, UObject context = null, Fix fix = Fix.None, Platform platform = Platform.PC, TextureInfo texture = null, MeshInfo mesh = null)
    {
        Issues.Add(new Issue { Severity = severity, Message = message, Context = context, Fix = fix, Platform = platform, Texture = texture, Mesh = mesh });
    }
    private void BuildIssues()
    {
        string kindLabel = BasisEditorLocalization.Get(Kind == ContentKind.Avatar ? "sdk.stats.kind.avatar" : Kind == ContentKind.World ? "sdk.stats.kind.world" : "sdk.stats.kind.prop");
        for (int Index = 0; Index < Metrics.Count; Index++)
        {
            Metric metric = Metrics[Index];
            if (!metric.HasLimit)
            {
                continue;
            }
            for (int PlatformIndex = 0; PlatformIndex < 2; PlatformIndex++)
            {
                Platform platform = (Platform)PlatformIndex;
                double limit = metric.LimitFor(platform);
                double kept = limit + metric.Protected;
                string platformLabel = PlatformLabel(platform);
                double amount = metric.ValueFor(platform);
                string value = FormatValue(metric, amount), limitText = FormatValue(metric, limit);
                if (amount > kept)
                {
                    if (Kind != ContentKind.Avatar)
                    {
                        Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.overBudget", metric.Label, value, limitText, platformLabel), null, metric.Fix, platform);
                    }
                    else if (metric.Hard)
                    {
                        Add(Severity.Error, BasisEditorLocalization.Get("sdk.stats.issue.blocked", metric.Label, value, limitText, platformLabel), null, metric.Fix, platform);
                    }
                    else
                    {
                        Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.trimmed", (long)(amount - kept), metric.Label, platformLabel, (long)kept), null, metric.Fix, platform);
                    }
                }
                else if (metric.Hard && limit > 0 && amount >= limit * 0.75)
                {
                    Add(Severity.Info, BasisEditorLocalization.Get("sdk.stats.issue.nearLimit", metric.Label, value, limitText, platformLabel), null, metric.Fix, platform);
                }
            }
        }
        if (MissingScripts > 0)
        {
            Add(Severity.Error, BasisEditorLocalization.Get("sdk.stats.issue.missingScripts", MissingScripts), null, Fix.RemoveMissingScripts);
        }
        if (PoliceRemoved > 0)
        {
            Add(Severity.Error, BasisEditorLocalization.Get("sdk.stats.issue.policeRemoved", PoliceRemoved));
        }
        if (PoliceConverted > 0)
        {
            Add(Severity.Info, BasisEditorLocalization.Get("sdk.stats.issue.policeConverted", PoliceConverted));
        }
        if (Kind != ContentKind.World && Cameras > 0)
        {
            Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.cameras", Cameras, kindLabel));
        }
        if (Kind != ContentKind.World && ReflectionProbes > 0)
        {
            Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.reflectionProbes", ReflectionProbes, kindLabel));
        }
        if (Kind == ContentKind.World && ShadowLights > 4)
        {
            Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.shadowLights", ShadowLights));
        }
        for (int Index = 0; Index < TextureList.Count; Index++)
        {
            TextureInfo texture = TextureList[Index];
            if (texture.Readable)
            {
                Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.textureReadable", texture.Texture.name), texture.Texture, Fix.TextureReadable, Platform.PC, texture);
            }
            if (Mathf.Max(texture.PcWidth, texture.PcHeight) > LargeTextureSize)
            {
                Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.textureHuge", texture.Texture.name, texture.PcWidth, texture.PcHeight), texture.Texture, Fix.TextureQuality, Platform.PC, texture);
            }
            if (Mathf.Max(texture.AndroidWidth, texture.AndroidHeight) > LargeAndroidTextureSize)
            {
                Add(Severity.Info, BasisEditorLocalization.Get("sdk.stats.issue.textureAndroidLarge", texture.Texture.name, texture.AndroidWidth, texture.AndroidHeight), texture.Texture, Fix.TextureQuality, Platform.Android, texture);
            }
            if (texture.Estimated && IsUncompressed(texture.PcFormat))
            {
                Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.textureUncompressed", texture.Texture.name, texture.PcFormat, PlatformLabel(Platform.PC)), texture.Texture, Fix.TextureQuality, Platform.PC, texture);
            }
            if (texture.Estimated && IsUncompressed(texture.AndroidFormat))
            {
                Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.textureUncompressed", texture.Texture.name, texture.AndroidFormat, PlatformLabel(Platform.Android)), texture.Texture, Fix.TextureQuality, Platform.Android, texture);
            }
        }
        for (int Index = 0; Index < MeshList.Count; Index++)
        {
            MeshInfo mesh = MeshList[Index];
            if (mesh.Mesh == null)
            {
                Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.meshMissing", mesh.Renderer != null ? mesh.Renderer.name : "?"), mesh.Renderer);
                continue;
            }
            if (mesh.MaterialSlots > mesh.SubMeshes && mesh.SubMeshes > 0)
            {
                Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.extraMaterialSlots", mesh.Renderer.name, mesh.MaterialSlots, mesh.SubMeshes), mesh.Renderer, Fix.TrimMaterialSlots, Platform.PC, null, mesh);
            }
            if (mesh.Skinned && mesh.Bones == 0 && mesh.BlendShapes == 0)
            {
                Add(Severity.Info, BasisEditorLocalization.Get("sdk.stats.issue.skinnedNoBones", mesh.Renderer.name), mesh.Renderer);
            }
        }
        for (int Index = 0; Index < MeshList.Count; Index++)
        {
            if (MeshList[Index].Renderer != null)
            {
                Material[] shared = MeshList[Index].Renderer.sharedMaterials;
                for (int MaterialIndex = 0; MaterialIndex < shared.Length; MaterialIndex++)
                {
                    if (shared[MaterialIndex] == null)
                    {
                        Add(Severity.Warning, BasisEditorLocalization.Get("sdk.stats.issue.emptyMaterialSlot", MeshList[Index].Renderer.name), MeshList[Index].Renderer);
                        break;
                    }
                }
            }
        }
        if (InactiveRenderers > 0 && Kind == ContentKind.Avatar)
        {
            Add(Severity.Info, BasisEditorLocalization.Get("sdk.stats.issue.inactiveRenderers", InactiveRenderers));
        }
        Issues.Sort((a, b) => b.Severity.CompareTo(a.Severity));
    }
    private static bool IsUncompressed(string format)
    {
        if (string.IsNullOrEmpty(format))
        {
            return false;
        }
        return format == "RGBA32" || format == "ARGB32" || format == "RGB24" || format == "BGRA32" || format == "RGBAHalf" || format == "RGBAFloat" || format == "RGBA64" || format == "RGB48";
    }
}
