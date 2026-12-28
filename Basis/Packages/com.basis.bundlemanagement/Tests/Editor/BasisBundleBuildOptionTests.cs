using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class BasisBundleBuildOptionTests
{
    [Test]
    public void ABuildAlwaysWritesTypeTrees()
    {
        BasisAssetBundleObject settings = ScriptableObject.CreateInstance<BasisAssetBundleObject>();
        try
        {
            settings.BuildAssetBundleOptions = BuildAssetBundleOptions.DisableWriteTypeTree | BuildAssetBundleOptions.ChunkBasedCompression;
            Assert.AreEqual(BuildAssetBundleOptions.ChunkBasedCompression, settings.OptionsForBuild);
            Assert.IsFalse(BasisAssetBundleObject.IsOffered(BuildAssetBundleOptions.DisableWriteTypeTree));
            Assert.IsTrue(BasisAssetBundleObject.IsOffered(BuildAssetBundleOptions.ChunkBasedCompression));
        }
        finally
        {
            Object.DestroyImmediate(settings);
        }
    }
}
