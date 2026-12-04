using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk;
using GLTFast;
using GLTFast.Export;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the platform-agnostic "Generic" bee section for avatars: the avatar exported as a
/// glTF 2.0 binary (.glb, an open standard glTFast can import at runtime on any platform),
/// encrypted with the same bundle password as the AssetBundle sections. Clients that have no
/// AssetBundle section for their platform fall back to this section instead of failing the
/// load. The humanoid rig and BasisAvatar wiring that glTF cannot express travel as
/// <see cref="BasisGenericAvatarData"/> JSON on the generated section entry.
/// </summary>
public static class BasisGenericAvatarExporter
{
    /// <summary>
    /// Returns the section entry plus the encrypted payload path (staged next to the
    /// per-platform bundles, consumed by the bee combine step). Returns (null, null) when the
    /// avatar cannot be represented (no humanoid animator) — the caller builds without the
    /// generic section, which is exactly the pre-feature behavior.
    /// </summary>
    public static async Task<(BasisBundleGenerated Generated, string EncryptedPath)> ExportEncryptedGlb(BasisAvatar sourceAvatar, BasisAssetBundleObject settings, string password, string stagingDirectory)
    {
        GameObject clone = Object.Instantiate(sourceAvatar.gameObject);
        List<Mesh> duplicatedMeshes = new List<Mesh>();
        List<Material> temporaryMaterials = new List<Material>();
        List<Texture2D> temporaryTextures = new List<Texture2D>();
        try
        {
            clone.name = sourceAvatar.gameObject.name;
            BasisAssetBundlePipeline.DestroyEditorOnlyInAvatar(clone);
            BasisAssetBundlePipeline.OnBeforeBuildPrefab?.Invoke(clone, settings);
            BasisAssetBundlePipeline.PostProcessAvatar(clone);
            // Skeleton rebuild and mesh lookup on the importing client are name-based, and
            // glTF nodes have no other stable identity — names must be unique before capture.
            BasisGenericAvatarGlb.EnsureUniqueTransformNames(clone.transform);
            clone.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            if (!clone.TryGetComponent(out BasisAvatar cloneAvatar))
            {
                BasisDebug.LogError("Generic avatar export skipped: clone lost its BasisAvatar component.");
                return (null, null);
            }

            var (sectionPayload, glbBytes, avatarData) = await BasisGenericAvatarGlb.BuildSectionPayload(clone, cloneAvatar, duplicatedMeshes, temporaryMaterials, temporaryTextures);
            if (sectionPayload == null)
            {
                return (null, null);
            }

            string uniqueId = BasisGenerateUniqueID.GenerateUniqueID();
            var basisPassword = new BasisEncryptionWrapper.BasisPassword { VP = password };
            BasisProgressReport report = new BasisProgressReport();
            byte[] encrypted = await BasisEncryptionWrapper.EncryptToBytesAsync(uniqueId, basisPassword, sectionPayload, report);
            if (encrypted == null || encrypted.Length == 0)
            {
                BasisDebug.LogError("Generic avatar export failed to encrypt the glb payload.");
                return (null, null);
            }

            Directory.CreateDirectory(stagingDirectory);
            string encryptedPath = Path.Combine(stagingDirectory, $"{uniqueId}{settings.BasisBundleEncryptedExtension}");
            await File.WriteAllBytesAsync(encryptedPath, encrypted);

            BasisBundleGenerated generated = new BasisBundleGenerated(
                Hash128.Compute(sectionPayload).ToString(),
                BasisBundleConnector.GltfAssetMode,
                clone.name + ".glb",
                0,
                true,
                string.Empty,
                BasisBundleConnector.GenericPlatform,
                encrypted.LongLength)
            {
                GenericAvatarDataJson = avatarData.ToJson(),
            };

            BasisDebug.Log($"Generic (glTF) avatar section: glb {glbBytes.LongLength} bytes, section {sectionPayload.LongLength} bytes, encrypted {encrypted.LongLength} bytes.");
            return (generated, encryptedPath);
        }
        finally
        {
            if (clone != null)
            {
                Object.DestroyImmediate(clone);
            }
            for (int Index = 0; Index < duplicatedMeshes.Count; Index++)
            {
                if (duplicatedMeshes[Index] != null)
                {
                    Object.DestroyImmediate(duplicatedMeshes[Index]);
                }
            }
            for (int Index = 0; Index < temporaryMaterials.Count; Index++)
            {
                if (temporaryMaterials[Index] != null)
                {
                    Object.DestroyImmediate(temporaryMaterials[Index]);
                }
            }
            for (int Index = 0; Index < temporaryTextures.Count; Index++)
            {
                if (temporaryTextures[Index] != null)
                {
                    Object.DestroyImmediate(temporaryTextures[Index]);
                }
            }
        }
    }
}
