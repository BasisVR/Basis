using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// Avatars that Unity shows fine, but which the export of the generic (glTF) section had trouble with.
public class BasisGenericAvatarExportTests
{
    private readonly List<Object> toDestroy = new List<Object>();
    private GameObject avatar;
    private Transform hips, chest;

    [SetUp]
    public void SetUp()
    {
        avatar = new GameObject("Avatar");
        toDestroy.Add(avatar);
        avatar.AddComponent<BasisAvatar>();
        hips = Child("Hips", avatar.transform, new Vector3(0f, 1f, 0f));
        chest = Child("Chest", hips, new Vector3(0f, 0.5f, 0f));
    }

    [TearDown]
    public void TearDown()
    {
        foreach (Object item in toDestroy)
        {
            if (item != null) Object.DestroyImmediate(item);
        }
        toDestroy.Clear();
    }

    /// The editor gives the vertices of unreadable meshes, but not within the player loop, which is where a build continues after an await.
    [UnityTest]
    public IEnumerator BlendshapesOfAnUnreadableMesh_AreBaked([Values] bool readable)
    {
        Mesh mesh = NewMesh(2, 0, 1, 1);
        mesh.AddBlendShapeFrame("Size", 100f, new[] { Vector3.up, Vector3.up, Vector3.up }, null, null);
        Vector3[] expected = mesh.vertices.Select(vertex => vertex + Vector3.up * 0.5f).ToArray();
        SkinnedMeshRenderer body = NewRenderer(mesh, hips, chest);
        body.SetBlendShapeWeight(0, 50f);
        if (!readable) mesh.UploadMeshData(true);
        Assert.AreEqual(readable, mesh.isReadable);
        yield return Finish(InPlayerLoop(() =>
        {
            List<Mesh> duplicates = new List<Mesh>();
            BasisGenericAvatarGlb.BakeAndCollectBlendshapes(avatar.GetComponent<BasisAvatar>(), duplicates);
            toDestroy.AddRange(duplicates);
        }));

        Assert.AreEqual(0f, body.GetBlendShapeWeight(0));
        CollectionAssert.AreEqual(expected, body.sharedMesh.vertices);
        Assert.AreEqual(readable, mesh.isReadable, "the asset is not changed");
    }

    private static async Task InPlayerLoop(System.Action action)
    {
        await Task.Yield();
        action();
    }

    private static IEnumerator Finish(Task task)
    {
        float deadline = Time.realtimeSinceStartup + 20f;
        while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(task.IsCompletedSuccessfully, task.Exception?.ToString() ?? "did not finish");
    }

    private Transform Child(string name, Transform parent, Vector3 position)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        child.localPosition = position;
        return child;
    }

    private SkinnedMeshRenderer NewRenderer(Mesh mesh, params Transform[] bones)
    {
        SkinnedMeshRenderer renderer = Child("Body", avatar.transform, Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        renderer.sharedMesh = mesh;
        renderer.bones = bones;
        return renderer;
    }

    /// One triangle, with the bone that each of its vertices follows.
    private Mesh NewMesh(int boneCount, params int[] boneOfVertex)
    {
        Mesh mesh = new Mesh
        {
            name = "Body",
            vertices = new[] { Vector3.zero, Vector3.right, Vector3.up },
            normals = new[] { Vector3.back, Vector3.back, Vector3.back },
            triangles = new[] { 0, 1, 2 },
            boneWeights = boneOfVertex.Select(bone => new BoneWeight { boneIndex0 = bone, weight0 = 1f }).ToArray(),
            bindposes = Enumerable.Range(0, boneCount).Select(i => Matrix4x4.Translate(new Vector3(i, 0f, 0f))).ToArray()
        };
        toDestroy.Add(mesh);
        return mesh;
    }
}
