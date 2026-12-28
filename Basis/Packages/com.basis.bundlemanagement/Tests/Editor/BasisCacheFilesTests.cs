using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class BasisCacheFilesTests
{
    private const string Url = "https://content.example.test/a/avatar.bee";
    private const string Version = "11111111-2222-3333-4444-555555555555";
    private string previousPath, tempRoot, cacheFolder, elsewhere;
    private PropertyInfo persistentProperty;

    [SetUp]
    public void SetUp()
    {
        persistentProperty = typeof(BasisIOManagement).GetProperty(nameof(BasisIOManagement.PersistentDataPath), BindingFlags.Public | BindingFlags.Static);
        previousPath = BasisIOManagement.PersistentDataPath;
        tempRoot = Path.Combine(Path.GetTempPath(), "BasisCacheFilesTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        persistentProperty.SetValue(null, tempRoot);
        cacheFolder = BasisIOManagement.GenerateFolderPath(BasisBeeConstants.AssetBundlesFolder);
        elsewhere = Path.Combine(tempRoot, "marker.txt");
        File.WriteAllText(elsewhere, "marker");
        BasisLoadHandler.OnDiscData.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        BasisLoadHandler.OnDiscData.Clear();
        persistentProperty.SetValue(null, previousPath);
        try
        {
            Directory.Delete(tempRoot, true);
        }
        catch (Exception)
        {
        }
    }

    private static void CleanUp(string path)
    {
        MethodInfo method = typeof(BasisLoadHandler).GetMethod("CleanupFiles", BindingFlags.NonPublic | BindingFlags.Static);
        method.Invoke(null, new object[] { new BasisStoredEncryptedBundle { DownloadedBeeFileLocation = path } });
    }

    [Test]
    public void CleanUp_RemovesACacheFile()
    {
        string file = BasisIOManagement.GetBeeCacheFilePath(Url, Version, null);
        File.WriteAllText(file, "a");
        CleanUp(file);
        Assert.IsFalse(File.Exists(file));
    }

    [Test]
    public void CleanUp_OnlyTouchesFilesOfTheCache()
    {
        CleanUp(elsewhere);
        Assert.IsTrue(File.Exists(elsewhere));
        CleanUp(Path.Combine(cacheFolder, "..", "marker.txt"));
        Assert.IsTrue(File.Exists(elsewhere));
        CleanUp(cacheFolder + "/../marker.txt");
        Assert.IsTrue(File.Exists(elsewhere));
    }

    [Test]
    public void DeletingAnEntry_OnlyTouchesFilesOfTheCache()
    {
        string bee = BasisIOManagement.GetBeeCacheFilePath(Url, Version, null);
        File.WriteAllText(bee, "a");
        BasisLoadHandler.OnDiscData["k"] = new BasisBEEExtensionMeta
        {
            StoredRemote = new BasisRemoteEncyptedBundle { RemoteBeeFileLocation = Url },
            StoredLocal = new BasisStoredEncryptedBundle { DownloadedBeeFileLocation = bee, DownloadedConnectorFileLocation = elsewhere },
            UniqueVersion = Version,
            DownloadedPlatform = BasisIOManagement.GetCurrentCachePlatform(),
        };
        Assert.IsTrue(BasisStorageManagement.DeleteStoredFile(Url));
        Assert.IsFalse(File.Exists(bee));
        Assert.IsTrue(File.Exists(elsewhere));
    }

    [Test]
    public void RecordedPath_OfAMovedDataFolder_IsFoundByName()
    {
        string file = BasisIOManagement.GetBeeCacheFilePath(Url, Version, null);
        File.WriteAllText(file, "a");
        string recorded = Path.Combine(tempRoot, "old place", Path.GetFileName(file));
        Assert.IsTrue(BasisLoadHandler.TryResolveRecordedCachePath(recorded, out string found));
        Assert.AreEqual(Path.GetFullPath(file), Path.GetFullPath(found));
    }

    [TestCase("a.BEE", true)]
    [TestCase("a.b.StandaloneWindows64.BEE", true)]
    [TestCase("a.BEE.", false)]
    [TestCase("a.BEE ", false)]
    [TestCase("a.BEE:b", false)]
    [TestCase("..", false)]
    [TestCase("nul.BEE", false)]
    [TestCase("com1.BEE", false)]
    [TestCase("a/b.BEE", false)]
    [TestCase("a\\b.BEE", false)]
    public void PlainFileNames(string name, bool plain)
    {
        Assert.AreEqual(plain, BasisCacheFiles.IsPlainFileName(name, true));
    }

    [TestCase("v:1*2.BEE", true)]
    [TestCase("nul.BEE", true)]
    [TestCase("a/b.BEE", false)]
    [TestCase("..", false)]
    public void PlainFileNames_ElsewhereOnlyExcludeTheSeparator(string name, bool plain)
    {
        Assert.AreEqual(plain, BasisCacheFiles.IsPlainFileName(name, false));
    }

    [TestCase("nul")]
    [TestCase("v:1*2")]
    public void ACacheNameIsAlwaysAPlainFileName(string version)
    {
        string file = BasisIOManagement.GetBeeCacheFilePath(Url, version, null);
        Assert.IsTrue(BasisCacheFiles.TryGetEntryPath(cacheFolder, file, out _), file);
    }

    [TestCase(0x9000001Au, false)]
    [TestCase(0x80000013u, false)]
    [TestCase(0xA000000Cu, true)]
    [TestCase(0xA0000003u, true)]
    public void LinkTags(uint tag, bool link)
    {
        Assert.AreEqual(link, BasisCacheFiles.IsLinkTag(tag));
    }

#if UNITY_EDITOR_WIN
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern byte CreateSymbolicLinkW(string link, string target, uint flags);

    [Test]
    public void ALinkIsNotACacheFile()
    {
        string link = Path.Combine(cacheFolder, "a.BEE");
        if (CreateSymbolicLinkW(link, elsewhere, 2) == 0 || !File.Exists(link))
        {
            Assert.Ignore("This account may not create links.");
        }
        Assert.IsFalse(BasisCacheFiles.TryGetExisting(link, out _));
        CleanUp(link);
        Assert.IsTrue(File.Exists(link));
        Assert.IsTrue(File.Exists(elsewhere));
        File.Delete(link);
    }
#endif

    [TestCase("//host/share/a.bee", false)]
    [TestCase("\\\\host\\share\\a.bee", false)]
    [TestCase("/\\host/share/a.bee", false)]
    [TestCase("\\\\?\\UNC\\host\\share\\a.bee", false)]
    [TestCase("\\??\\UNC\\host\\share\\a.bee", false)]
    [TestCase("\\\\.\\a.bee", false)]
    [TestCase("  //host/share/a.bee", false)]
    [TestCase("", false)]
    public void ShareAndDeviceFormsAreNotLocal(string path, bool local)
    {
        Assert.AreEqual(local, BasisIOManagement.IsPathOnThisMachine(path));
    }

    [Test]
    public void AFileOfTheUserIsFoundByPathAndByAddress()
    {
        Assert.IsTrue(BasisIOManagement.TryResolveLocalBeePath(elsewhere, out string byPath));
        Assert.IsTrue(BasisIOManagement.TryResolveLocalBeePath(new Uri(elsewhere).AbsoluteUri, out string byAddress));
        Assert.AreEqual(Path.GetFullPath(byPath), Path.GetFullPath(byAddress));
    }

    [Test]
    public void ReadingTheConnector_OnlyOpensFilesOfTheCache()
    {
        string bee = BasisIOManagement.GetBeeCacheFilePath(Url, Version, null);
        File.WriteAllText(bee, "a");
        BasisBEEExtensionMeta meta = new BasisBEEExtensionMeta
        {
            StoredRemote = new BasisRemoteEncyptedBundle { RemoteBeeFileLocation = Url },
            StoredLocal = new BasisStoredEncryptedBundle { DownloadedBeeFileLocation = elsewhere, DownloadedConnectorFileLocation = bee },
            UniqueVersion = Version,
            DownloadedPlatform = BasisIOManagement.GetCurrentCachePlatform(),
        };
        BasisLoadHandler.OnDiscData[BasisLoadHandler.GetDiscInfoKey(Url, meta.DownloadedPlatform)] = meta;
        Assert.IsTrue(BasisLoadHandler.IsMetaDataOnDisc(Url, out BasisBEEExtensionMeta found));
        Assert.IsTrue(string.IsNullOrEmpty(found.StoredLocal.DownloadedBeeFileLocation));
        Assert.IsTrue(File.Exists(found.StoredLocal.DownloadedConnectorFileLocation));
    }

    [Test]
    public void EntryPath_AcceptsOnlyTheFolderItself()
    {
        Assert.IsTrue(BasisCacheFiles.TryGetEntryPath(cacheFolder, Path.Combine(cacheFolder, "a.BEE"), out _));
        Assert.IsTrue(BasisCacheFiles.TryGetEntryPath(cacheFolder, cacheFolder + "/./a.BEE", out _));
        Assert.IsFalse(BasisCacheFiles.TryGetEntryPath(cacheFolder, "a.BEE", out _));
        Assert.IsFalse(BasisCacheFiles.TryGetEntryPath(cacheFolder, Path.Combine(cacheFolder, "sub", "a.BEE"), out _));
        Assert.IsFalse(BasisCacheFiles.TryGetEntryPath(cacheFolder, cacheFolder + "2/a.BEE", out _));
        Assert.IsFalse(BasisCacheFiles.TryGetEntryPath(cacheFolder, "\\\\?\\" + Path.Combine(cacheFolder, "a.BEE"), out _));
        Assert.IsFalse(BasisCacheFiles.TryGetEntryPath(cacheFolder, "//host/share/a.BEE", out _));
    }

    [Test]
    public void LocalCopy_IsRunTimeState()
    {
        BasisLoadableBundle bundle = JsonUtility.FromJson<BasisLoadableBundle>("{\"UnlockPassword\":\"p\",\"BasisLocalEncryptedBundle\":{\"DownloadedBeeFileLocation\":\"x\",\"DownloadedConnectorFileLocation\":\"x\"}}");
        Assert.AreEqual("p", bundle.UnlockPassword);
        Assert.IsNotNull(bundle.BasisLocalEncryptedBundle);
        Assert.IsTrue(string.IsNullOrEmpty(bundle.BasisLocalEncryptedBundle.DownloadedBeeFileLocation));
        Assert.IsTrue(string.IsNullOrEmpty(bundle.BasisLocalEncryptedBundle.DownloadedConnectorFileLocation));
    }

    [Test]
    public void AListThatCannotBeReadIsNotReplaced()
    {
        string store = Path.Combine(tempRoot, "shares.txt");
        File.WriteAllText(store, "file://host.example.test/share/a.bee\n");
        BasisUserShares.UseStore(store);
        try
        {
            using (new FileStream(store, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("The list of shared files was not read"));
                BasisUserShares.Keep("file://host.example.test/share/b.bee");
                Assert.IsTrue(BasisUserShares.Contains("file://host.example.test/share/b.bee"));
            }
            Assert.AreEqual("file://host.example.test/share/a.bee\n", File.ReadAllText(store));
            Assert.IsTrue(BasisUserShares.Contains("file://host.example.test/share/a.bee"));
        }
        finally
        {
            BasisUserShares.UseStore(null);
        }
    }

    [Test]
    public void AShareIsOnlyOpenedForTheUserWhoEnteredIt()
    {
        string store = Path.Combine(tempRoot, "shares.txt");
        string named = "file://host.example.test/share/a.bee";
        BasisUserShares.UseStore(store);
        try
        {
            Assert.IsFalse(BasisUserShares.Contains(named));
            Assert.IsFalse(BasisIOManagement.TryResolveLocalBeePath(named, out _));
            Assert.IsTrue(BasisIOManagement.IsLocalBeeUrl(named));
            BasisUserShares.Try(named);
            Assert.IsTrue(BasisIOManagement.TryResolveLocalBeePath(named, out _));
            Assert.IsFalse(File.Exists(store));
            BasisUserShares.UseStore(store);
            Assert.IsFalse(BasisUserShares.Contains(named));
            BasisUserShares.Keep(named);
            BasisUserShares.Keep("https://host.example.test/a.bee");
            BasisUserShares.UseStore(store);
            Assert.IsTrue(BasisUserShares.Contains(named));
            Assert.IsFalse(BasisUserShares.Contains("file://host.example.test/share/b.bee"));
            Assert.AreEqual(1, File.ReadAllLines(store).Length);
            BasisUserShares.Remove(named);
            Assert.IsFalse(BasisUserShares.Contains(named));
            Assert.AreEqual(0, File.ReadAllLines(store).Length);
        }
        finally
        {
            BasisUserShares.UseStore(null);
        }
    }
}
