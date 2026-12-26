using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

public enum BasisTraceSurface
{
    Opaque,
    Cutout,
    Blend
}

// What a ray needs to test a cutout material on its own: the triangle corners' texture coordinates, the alpha of the base
// texture, and each instance's cutoff. One per ray tracing structure, keyed by the instance id the structure hands to the
// any hit test in BasisTraceCutouts.hlsl.
// TryAdd answers whether the instance has to be added as non opaque. Until its texture coordinates and its mask have
// arrived it counts as solid, which is also what it stays when they never do.
[NoAutoStaticsCleanup]
public sealed class BasisTraceCutouts : IDisposable
{
    public const int MaskSize = 512, MaxMasks = 256;
    private const int FirstMasks = 8, MasksPerUpload = 8, FirstInstances = 64, FirstCorners = 4096;
    private const uint ClampU = 1u << 30, ClampV = 1u << 31;
    private const string MaskShader = "BasisTraceCutoutMask";

    public static readonly int InstancesId = Shader.PropertyToID("_BasisTraceCutoutInstances"), UvsId = Shader.PropertyToID("_BasisTraceCutoutUvs");
    public static readonly int MasksId = Shader.PropertyToID("_BasisTraceCutoutMasks"), CountId = Shader.PropertyToID("_BasisTraceCutoutCount");
    private static readonly int SourceId = Shader.PropertyToID("_Source"), TargetId = Shader.PropertyToID("_Masks"), SliceId = Shader.PropertyToID("_Slice");
    private static readonly int CutoffId = Shader.PropertyToID("_Cutoff"), AlphaClipId = Shader.PropertyToID("_AlphaClip"), SurfaceId = Shader.PropertyToID("_Surface");
    private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend"), DstBlendId = Shader.PropertyToID("_DstBlend");
    private static readonly int ForceOpaqueId = Shader.PropertyToID("_AlphaForceOpaque"), AlphaMaskModeId = Shader.PropertyToID("_AlphaMaskMode");
    private static readonly int[] TextureIds = { Shader.PropertyToID("_BaseMap"), Shader.PropertyToID("_MainTex"), Shader.PropertyToID("_BaseColorMap") };
    private static readonly int[] ColorIds = { Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color") };

    [StructLayout(LayoutKind.Sequential)]
    private struct Instance
    {
        public uint firstCorner, triangles, slice;
        public float cutoff;
        public Vector4 scaleOffset;
    }

    private sealed class Record
    {
        public Corners corners;
        public Mask mask;
        public float cutoff;
        public Vector4 scaleOffset;
    }

    private sealed class Corners
    {
        public (EntityId, int) key;
        public int references, first, count;
        public Vector2 min, range;
        public bool ready;
    }

    private sealed class Mask
    {
        public EntityId key;
        public Texture2D texture;
        public int references, slice, bakedLevel;
        public uint clamp;
        public bool ready, queued;
    }

    private readonly Dictionary<int, Record> records = new Dictionary<int, Record>();
    private readonly Dictionary<(EntityId, int), Corners> corners = new Dictionary<(EntityId, int), Corners>();
    private readonly Dictionary<EntityId, Mask> masks = new Dictionary<EntityId, Mask>();
    private readonly List<Mask> queue = new List<Mask>(), blurred = new List<Mask>();
    private readonly List<int> freeSlices = new List<int>();
    private readonly List<(int first, int count)> freeCorners = new List<(int first, int count)>();
    private readonly List<Vector2> uvScratch = new List<Vector2>();
    private readonly List<int> indexScratch = new List<int>();
    private Instance[] instances = new Instance[FirstInstances];
    private uint[] uvs = new uint[FirstCorners];
    private int uvEnd, sliceEnd, blurredCursor;
    private int instanceDirtyStart = int.MaxValue, instanceDirtyEnd, uvDirtyStart = int.MaxValue, uvDirtyEnd;
    private GraphicsBuffer instanceBuffer, uvBuffer;
    private RenderTexture maskTexture;
    private Texture2DArray noMasks;
    private ComputeShader maskShader;
    private bool disposed;

    public int Count => records.Count;
    public GraphicsBuffer Instances => instanceBuffer;
    public GraphicsBuffer Uvs => uvBuffer;
    public Texture Masks => maskTexture != null ? maskTexture : noMasks;

    public static BasisTraceSurface Classify(Material material)
    {
        if (material == null)
        {
            return BasisTraceSurface.Opaque;
        }
        int queueValue = material.renderQueue;
        string renderType = material.GetTag("RenderType", false, string.Empty);
        if (Read(material, SurfaceId, 0f) > 0.5f || queueValue >= 3000 || renderType == "Transparent" || renderType == "Fade" || Blends(material))
        {
            return BasisTraceSurface.Blend;
        }
        if (Read(material, ForceOpaqueId, 0f) > 0.5f)
        {
            return BasisTraceSurface.Opaque;
        }
        bool clips = material.IsKeywordEnabled("_ALPHATEST_ON") || Read(material, AlphaClipId, 0f) > 0.5f || renderType == "TransparentCutout"
            || (queueValue >= 2450 && material.HasFloat(CutoffId));
        return clips ? BasisTraceSurface.Cutout : BasisTraceSurface.Opaque;
    }

    // Changes when a renderer's materials do, so a scan can tell an entry it already holds has to be added again.
    public static int Signature(List<Material> materials)
    {
        int hash = materials.Count;
        for (int Index = 0; Index < materials.Count; Index++)
        {
            Material material = materials[Index];
            hash = hash * 31 + (material == null ? 0 : material.GetEntityId().GetHashCode() * 31 + material.renderQueue);
        }
        return hash;
    }

    public static Material ForSubMesh(List<Material> materials, int subMesh)
    {
        return materials.Count == 0 ? null : materials[Mathf.Min(subMesh, materials.Count - 1)];
    }

    public bool TryAdd(int instanceId, Mesh mesh, int subMesh, Material material)
    {
        Remove(instanceId);
        if (disposed || instanceId < 0 || mesh == null || Classify(material) != BasisTraceSurface.Cutout || !Supported)
        {
            return false;
        }
        Vector4 scaleOffset = new Vector4(1f, 1f, 0f, 0f);
        Texture2D texture = BaseTexture(material, ref scaleOffset);
        // A second mask multiplied in is not known here, and half an answer would open holes the picture does not have.
        if (texture == null || !GraphicsFormatUtility.HasAlphaChannel(texture.graphicsFormat) || Read(material, AlphaMaskModeId, 0f) > 0.5f)
        {
            return false;
        }
        float alpha = BaseAlpha(material), cutoff = Read(material, CutoffId, 0.5f);
        if (cutoff <= 0f || alpha <= 0f)
        {
            return false;
        }
        Mask mask = AcquireMask(texture);
        if (mask == null)
        {
            return false;
        }
        Corners block = AcquireCorners(mesh, subMesh);
        if (block == null)
        {
            ReleaseMask(mask);
            return false;
        }
        records.Add(instanceId, new Record { corners = block, mask = mask, cutoff = cutoff / alpha, scaleOffset = scaleOffset });
        Write(instanceId);
        return true;
    }

    public void Remove(int instanceId)
    {
        if (!records.TryGetValue(instanceId, out Record record))
        {
            return;
        }
        records.Remove(instanceId);
        ReleaseCorners(record.corners);
        ReleaseMask(record.mask);
        instances[instanceId] = default;
        MarkInstance(instanceId);
    }

    public void Clear()
    {
        foreach (KeyValuePair<int, Record> pair in records)
        {
            instances[pair.Key] = default;
            MarkInstance(pair.Key);
        }
        records.Clear();
        corners.Clear();
        masks.Clear();
        queue.Clear();
        blurred.Clear();
        freeSlices.Clear();
        freeCorners.Clear();
        uvEnd = 0;
        sliceEnd = 0;
    }

    // Call once per trace before binding: it may replace the buffers and the texture.
    public void Upload(CommandBuffer cmd)
    {
        if (disposed)
        {
            return;
        }
        BakeMasks(cmd);
        if (instanceBuffer == null || instanceBuffer.count < instances.Length)
        {
            instanceBuffer?.Dispose();
            instanceBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, instances.Length, Marshal.SizeOf<Instance>()) { name = "BasisTraceCutoutInstances" };
            instanceDirtyStart = 0;
            instanceDirtyEnd = instances.Length;
        }
        if (instanceDirtyEnd > instanceDirtyStart)
        {
            instanceBuffer.SetData(instances, instanceDirtyStart, instanceDirtyStart, instanceDirtyEnd - instanceDirtyStart);
        }
        if (uvBuffer == null || uvBuffer.count < uvs.Length)
        {
            uvBuffer?.Dispose();
            uvBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, uvs.Length, sizeof(uint)) { name = "BasisTraceCutoutUvs" };
            uvDirtyStart = 0;
            uvDirtyEnd = uvEnd;
        }
        if (uvDirtyEnd > uvDirtyStart)
        {
            uvBuffer.SetData(uvs, uvDirtyStart, uvDirtyStart, uvDirtyEnd - uvDirtyStart);
        }
        instanceDirtyStart = uvDirtyStart = int.MaxValue;
        instanceDirtyEnd = uvDirtyEnd = 0;
        if (maskTexture == null && noMasks == null)
        {
            noMasks = new Texture2DArray(1, 1, 1, TextureFormat.R8, false, true) { name = "BasisTraceCutoutNoMasks", hideFlags = HideFlags.HideAndDontSave };
            noMasks.Apply(false, true);
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        Clear();
        disposed = true;
        instanceBuffer?.Dispose();
        uvBuffer?.Dispose();
        instanceBuffer = uvBuffer = null;
        if (maskTexture != null)
        {
            maskTexture.Release();
            DestroyObject(maskTexture);
            maskTexture = null;
        }
        DestroyObject(noMasks);
        noMasks = null;
    }

    private static void DestroyObject(UnityEngine.Object target)
    {
        if (target == null)
        {
            return;
        }
        if (Application.isPlaying)
        {
            UnityEngine.Object.Destroy(target);
        }
        else
        {
            UnityEngine.Object.DestroyImmediate(target);
        }
    }

    private static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.IsFormatSupported(GraphicsFormat.R8_UNorm, GraphicsFormatUsage.LoadStore);

    private static bool Clamps(TextureWrapMode mode) => mode == TextureWrapMode.Clamp || mode == TextureWrapMode.MirrorOnce;

    private static float Read(Material material, int id, float fallback) => material.HasFloat(id) ? material.GetFloat(id) : fallback;

    private static bool Blends(Material material)
    {
        if (!material.HasFloat(SrcBlendId) || !material.HasFloat(DstBlendId))
        {
            return false;
        }
        BlendMode source = (BlendMode)Mathf.RoundToInt(material.GetFloat(SrcBlendId));
        return (BlendMode)Mathf.RoundToInt(material.GetFloat(DstBlendId)) != BlendMode.Zero || source == BlendMode.DstColor || source == BlendMode.OneMinusDstColor;
    }

    private static Texture2D BaseTexture(Material material, ref Vector4 scaleOffset)
    {
        for (int Index = 0; Index < TextureIds.Length; Index++)
        {
            int id = TextureIds[Index];
            if (!material.HasTexture(id) || !(material.GetTexture(id) is Texture2D texture))
            {
                continue;
            }
            Vector2 scale = material.GetTextureScale(id), offset = material.GetTextureOffset(id);
            scaleOffset = new Vector4(scale.x, scale.y, offset.x, offset.y);
            return texture;
        }
        return null;
    }

    private static float BaseAlpha(Material material)
    {
        for (int Index = 0; Index < ColorIds.Length; Index++)
        {
            if (material.HasColor(ColorIds[Index]))
            {
                return material.GetColor(ColorIds[Index]).a;
            }
        }
        return 1f;
    }

    private void Write(int instanceId)
    {
        if (instanceId >= instances.Length)
        {
            Array.Resize(ref instances, Mathf.NextPowerOfTwo(instanceId + 1));
        }
        Record record = records[instanceId];
        Corners block = record.corners;
        Vector4 st = record.scaleOffset;
        instances[instanceId] = new Instance
        {
            firstCorner = (uint)block.first,
            triangles = (uint)(block.count / 3),
            slice = (uint)record.mask.slice | record.mask.clamp,
            cutoff = block.ready && record.mask.ready ? record.cutoff : 0f,
            scaleOffset = new Vector4(st.x * block.range.x, st.y * block.range.y, st.x * block.min.x + st.z, st.y * block.min.y + st.w)
        };
        MarkInstance(instanceId);
    }

    private void MarkInstance(int instanceId)
    {
        instanceDirtyStart = Mathf.Min(instanceDirtyStart, instanceId);
        instanceDirtyEnd = Mathf.Max(instanceDirtyEnd, instanceId + 1);
    }

    private Mask AcquireMask(Texture2D texture)
    {
        EntityId key = texture.GetEntityId();
        if (masks.TryGetValue(key, out Mask mask))
        {
            mask.references++;
            return mask;
        }
        int slice;
        if (freeSlices.Count > 0)
        {
            slice = freeSlices[freeSlices.Count - 1];
            freeSlices.RemoveAt(freeSlices.Count - 1);
        }
        else if (sliceEnd < MaxMasks)
        {
            slice = sliceEnd++;
        }
        else
        {
            return null;
        }
        mask = new Mask { key = key, texture = texture, references = 1, slice = slice, queued = true, clamp = (Clamps(texture.wrapModeU) ? ClampU : 0u) | (Clamps(texture.wrapModeV) ? ClampV : 0u) };
        masks.Add(key, mask);
        queue.Add(mask);
        return mask;
    }

    private void ReleaseMask(Mask mask)
    {
        if (--mask.references > 0)
        {
            return;
        }
        masks.Remove(mask.key);
        queue.Remove(mask);
        blurred.Remove(mask);
        freeSlices.Add(mask.slice);
    }

    private void BakeMasks(CommandBuffer cmd)
    {
        if (blurred.Count > 0)
        {
            blurredCursor = (blurredCursor + 1) % blurred.Count;
            Mask next = blurred[blurredCursor];
            if (next.texture != null && next.texture.loadedMipmapLevel < next.bakedLevel)
            {
                blurred.RemoveAt(blurredCursor);
                next.queued = true;
                queue.Add(next);
            }
        }
        bool lost = maskTexture != null && !maskTexture.IsCreated();
        if (queue.Count == 0 && !lost)
        {
            return;
        }
        if (maskShader == null)
        {
            maskShader = Resources.Load<ComputeShader>(MaskShader);
            if (maskShader == null)
            {
                queue.Clear();
                return;
            }
        }
        bool all = lost;
        if (maskTexture == null || maskTexture.volumeDepth < sliceEnd)
        {
            if (maskTexture != null)
            {
                maskTexture.Release();
                DestroyObject(maskTexture);
            }
            maskTexture = new RenderTexture(new RenderTextureDescriptor(MaskSize, MaskSize, GraphicsFormat.R8_UNorm, 0)
            {
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = Mathf.Min(MaxMasks, Mathf.Max(FirstMasks, Mathf.NextPowerOfTwo(sliceEnd))),
                enableRandomWrite = true,
                msaaSamples = 1
            }) { name = "BasisTraceCutoutMasks", hideFlags = HideFlags.HideAndDontSave };
            all = true;
        }
        if (!maskTexture.IsCreated())
        {
            maskTexture.Create();
        }
        if (all)
        {
            foreach (KeyValuePair<EntityId, Mask> pair in masks)
            {
                if (pair.Value.ready && !pair.Value.queued)
                {
                    Bake(cmd, pair.Value);
                }
            }
        }
        int count = Mathf.Min(queue.Count, MasksPerUpload);
        for (int Index = 0; Index < count; Index++)
        {
            queue[Index].queued = false;
            Bake(cmd, queue[Index]);
        }
        if (count == 0)
        {
            return;
        }
        queue.RemoveRange(0, count);
        foreach (KeyValuePair<int, Record> pair in records)
        {
            if (pair.Value.mask.ready && instances[pair.Key].cutoff <= 0f)
            {
                Write(pair.Key);
            }
        }
    }

    private void Bake(CommandBuffer cmd, Mask mask)
    {
        if (mask.texture == null)
        {
            return;
        }
        cmd.SetComputeTextureParam(maskShader, 0, SourceId, mask.texture);
        cmd.SetComputeTextureParam(maskShader, 0, TargetId, maskTexture);
        cmd.SetComputeIntParam(maskShader, SliceId, mask.slice);
        cmd.DispatchCompute(maskShader, 0, MaskSize / 8, MaskSize / 8, 1);
        mask.ready = true;
        // A streamed texture may still be a blurred stand in, and its mask is made again once a sharper level arrives.
        mask.bakedLevel = mask.texture.streamingMipmaps ? mask.texture.loadedMipmapLevel : 0;
        int wanted = Mathf.Max(0, Mathf.FloorToInt(Mathf.Log(Mathf.Max(mask.texture.width, mask.texture.height) / (float)MaskSize, 2f)));
        if (mask.bakedLevel > wanted && !blurred.Contains(mask))
        {
            blurred.Add(mask);
        }
    }

    private Corners AcquireCorners(Mesh mesh, int subMesh)
    {
        (EntityId, int) key = (mesh.GetEntityId(), subMesh);
        if (corners.TryGetValue(key, out Corners block))
        {
            block.references++;
            return block;
        }
        if (subMesh >= mesh.subMeshCount || mesh.GetTopology(subMesh) != MeshTopology.Triangles || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0))
        {
            return null;
        }
        SubMeshDescriptor range = mesh.GetSubMesh(subMesh);
        if (mesh.lodCount > 1)
        {
            MeshLodRange lod = mesh.GetLod(subMesh, 0);
            range.indexStart += (int)lod.indexStart;
            range.indexCount = (int)lod.indexCount;
        }
        int count = range.indexCount - range.indexCount % 3;
        if (count == 0 || range.vertexCount == 0)
        {
            return null;
        }
        block = new Corners { key = key, references = 1, count = count };
        if (mesh.isReadable)
        {
            mesh.GetUVs(0, uvScratch);
            mesh.GetIndices(indexScratch, subMesh, mesh.lodCount > 1 ? 0 : -1, true);
            if (uvScratch.Count != mesh.vertexCount || indexScratch.Count < count)
            {
                return null;
            }
            block.first = Allocate(count);
            Pack(block, uvScratch, indexScratch);
        }
        else if (!Request(mesh, range, block))
        {
            return null;
        }
        corners.Add(key, block);
        return block;
    }

    private void ReleaseCorners(Corners block)
    {
        if (--block.references > 0)
        {
            return;
        }
        corners.Remove(block.key);
        if (block.ready)
        {
            Free(block.first, block.count);
        }
    }

    // A mesh shipped without Read/Write keeps nothing on the CPU, but its buffers can still be copied back.
    private bool Request(Mesh mesh, SubMeshDescriptor range, Corners block)
    {
        VertexAttributeFormat format = mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord0);
        int stream = mesh.GetVertexAttributeStream(VertexAttribute.TexCoord0), offset = mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord0);
        if (!SystemInfo.supportsAsyncGPUReadback || stream < 0 || mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord0) < 2 || ComponentSize(format) == 0)
        {
            return false;
        }
        int stride = mesh.GetVertexBufferStride(stream), indexSize = mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4;
        byte[] vertexBytes = null;
        GraphicsBuffer vertices = null, indices = null;
        try
        {
            vertices = mesh.GetVertexBuffer(stream);
            indices = mesh.GetIndexBuffer();
            if (vertices == null || indices == null)
            {
                vertices?.Dispose();
                indices?.Dispose();
                return false;
            }
            int indexBytes = range.indexCount * indexSize, indexStart = range.indexStart * indexSize, padding = indexStart % 4;
            int indexEnd = Mathf.Min(indices.count * indices.stride, (indexStart + indexBytes + 3) & ~3);
            GraphicsBuffer vertexBuffer = vertices, indexBuffer = indices;
            AsyncGPUReadback.Request(vertexBuffer, range.vertexCount * stride, range.firstVertex * stride, request =>
            {
                vertexBytes = request.hasError ? null : request.GetData<byte>().ToArray();
                vertexBuffer.Dispose();
            });
            AsyncGPUReadback.Request(indexBuffer, indexEnd - indexStart + padding, indexStart - padding, request =>
            {
                if (!request.hasError && vertexBytes != null && !disposed && block.references > 0 && corners.TryGetValue(block.key, out Corners current) && ReferenceEquals(current, block))
                {
                    Decode(block, vertexBytes, stride, offset, format, request.GetData<byte>(), padding, indexSize, range.baseVertex - range.firstVertex);
                }
                indexBuffer.Dispose();
            });
            return true;
        }
        catch (Exception exception)
        {
            vertices?.Dispose();
            indices?.Dispose();
            BasisDebug.LogWarning($"Texture coordinates of {mesh.name} could not be read, its cutouts stay solid for traced rays. {exception.Message}", BasisDebug.LogTag.Rendering);
            return false;
        }
    }

    private void Decode(Corners block, byte[] vertexBytes, int stride, int offset, VertexAttributeFormat format, NativeArray<byte> indexBytes, int padding, int indexSize, int vertexShift)
    {
        int size = ComponentSize(format), vertexCount = vertexBytes.Length / stride;
        uvScratch.Clear();
        for (int Index = 0; Index < vertexCount; Index++)
        {
            int at = Index * stride + offset;
            uvScratch.Add(new Vector2(Component(vertexBytes, at, format), Component(vertexBytes, at + size, format)));
        }
        indexScratch.Clear();
        for (int Index = 0; Index < block.count; Index++)
        {
            int at = padding + Index * indexSize;
            int vertex = indexSize == 2 ? indexBytes[at] | (indexBytes[at + 1] << 8) : indexBytes[at] | (indexBytes[at + 1] << 8) | (indexBytes[at + 2] << 16) | (indexBytes[at + 3] << 24);
            vertex += vertexShift;
            if (vertex < 0 || vertex >= vertexCount)
            {
                return;
            }
            indexScratch.Add(vertex);
        }
        block.first = Allocate(block.count);
        Pack(block, uvScratch, indexScratch);
        foreach (KeyValuePair<int, Record> pair in records)
        {
            if (ReferenceEquals(pair.Value.corners, block))
            {
                Write(pair.Key);
            }
        }
    }

    private static int ComponentSize(VertexAttributeFormat format)
    {
        switch (format)
        {
            case VertexAttributeFormat.Float32: return 4;
            case VertexAttributeFormat.Float16:
            case VertexAttributeFormat.UNorm16:
            case VertexAttributeFormat.SNorm16: return 2;
            case VertexAttributeFormat.UNorm8:
            case VertexAttributeFormat.SNorm8: return 1;
            default: return 0;
        }
    }

    private static float Component(byte[] bytes, int at, VertexAttributeFormat format)
    {
        switch (format)
        {
            case VertexAttributeFormat.Float32: return BitConverter.ToSingle(bytes, at);
            case VertexAttributeFormat.Float16: return Mathf.HalfToFloat(BitConverter.ToUInt16(bytes, at));
            case VertexAttributeFormat.UNorm16: return BitConverter.ToUInt16(bytes, at) / 65535f;
            case VertexAttributeFormat.SNorm16: return Mathf.Max(-1f, BitConverter.ToInt16(bytes, at) / 32767f);
            case VertexAttributeFormat.UNorm8: return bytes[at] / 255f;
            default: return Mathf.Max(-1f, (sbyte)bytes[at] / 127f);
        }
    }

    // Two 16 bit steps across the span the triangles use. Halves would be too coarse on a texture that repeats many times.
    private void Pack(Corners block, List<Vector2> source, List<int> indices)
    {
        Vector2 min = source[indices[0]], max = min;
        for (int Index = 1; Index < block.count; Index++)
        {
            Vector2 uv = source[indices[Index]];
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }
        block.min = min;
        block.range = max - min;
        float scaleX = block.range.x > 0f ? 65535f / block.range.x : 0f, scaleY = block.range.y > 0f ? 65535f / block.range.y : 0f;
        for (int Index = 0; Index < block.count; Index++)
        {
            Vector2 uv = source[indices[Index]];
            uint x = (uint)Mathf.Clamp((int)((uv.x - min.x) * scaleX + 0.5f), 0, 65535), y = (uint)Mathf.Clamp((int)((uv.y - min.y) * scaleY + 0.5f), 0, 65535);
            uvs[block.first + Index] = x | (y << 16);
        }
        uvDirtyStart = Mathf.Min(uvDirtyStart, block.first);
        uvDirtyEnd = Mathf.Max(uvDirtyEnd, block.first + block.count);
        block.ready = true;
    }

    private int Allocate(int count)
    {
        for (int Index = 0; Index < freeCorners.Count; Index++)
        {
            (int first, int size) = freeCorners[Index];
            if (size < count)
            {
                continue;
            }
            if (size == count)
            {
                freeCorners.RemoveAt(Index);
            }
            else
            {
                freeCorners[Index] = (first + count, size - count);
            }
            return first;
        }
        int start = uvEnd;
        uvEnd += count;
        if (uvEnd > uvs.Length)
        {
            Array.Resize(ref uvs, Mathf.NextPowerOfTwo(uvEnd));
        }
        return start;
    }

    private void Free(int first, int count)
    {
        int at = 0;
        while (at < freeCorners.Count && freeCorners[at].first < first)
        {
            at++;
        }
        if (at < freeCorners.Count && first + count == freeCorners[at].first)
        {
            count += freeCorners[at].count;
            freeCorners.RemoveAt(at);
        }
        if (at > 0 && freeCorners[at - 1].first + freeCorners[at - 1].count == first)
        {
            at--;
            first = freeCorners[at].first;
            count += freeCorners[at].count;
            freeCorners.RemoveAt(at);
        }
        if (first + count == uvEnd)
        {
            uvEnd = first;
            return;
        }
        freeCorners.Insert(at, (first, count));
    }
}
