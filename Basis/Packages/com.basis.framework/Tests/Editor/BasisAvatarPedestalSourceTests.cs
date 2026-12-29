using Basis.Scripts.BasisSdk.Players;
using NUnit.Framework;
using UnityEngine;

public class BasisAvatarPedestalSourceTests
{
    private GameObject host, copy;

    [TearDown]
    public void TearDown()
    {
        if (copy != null)
        {
            Object.DestroyImmediate(copy);
        }
        if (host != null)
        {
            Object.DestroyImmediate(host);
        }
    }

    private BasisAvatarPedestal Create(BasisLoadMode mode)
    {
        host = new GameObject("pedestal");
        host.SetActive(false);
        BasisAvatarPedestal pedestal = host.AddComponent<BasisAvatarPedestal>();
        pedestal.LoadMode = mode;
        pedestal.LoadableBundle = new BasisLoadableBundle
        {
            BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle { RemoteBeeFileLocation = "https://content.example.test/a.bee" },
        };
        return pedestal;
    }

    [Test]
    public void ASpawnedPedestalIsADownloadAddress()
    {
        BasisAvatarPedestal pedestal = Create(BasisLoadMode.Download);
        pedestal.MarkBundleSource();
        Assert.IsTrue(pedestal.LoadableBundle.BasisRemoteBundleEncrypted.IsNetworkSourced);
    }

    [Test]
    public void AClonedPedestalKeepsNoLocalCopyAndIsADownloadAddress()
    {
        BasisAvatarPedestal pedestal = Create(BasisLoadMode.Download);
        pedestal.LoadableBundle.BasisLocalEncryptedBundle.DownloadedBeeFileLocation = "recorded";
        copy = Object.Instantiate(host);
        BasisAvatarPedestal cloned = copy.GetComponent<BasisAvatarPedestal>();
        Assert.IsTrue(string.IsNullOrEmpty(cloned.LoadableBundle.BasisLocalEncryptedBundle?.DownloadedBeeFileLocation));
        cloned.MarkBundleSource();
        Assert.IsTrue(cloned.LoadableBundle.BasisRemoteBundleEncrypted.IsNetworkSourced);
        Assert.IsFalse(pedestal.LoadableBundle.BasisRemoteBundleEncrypted.IsNetworkSourced);
    }

    [Test]
    public void AReferencedAvatarIsLeftAlone()
    {
        BasisAvatarPedestal pedestal = Create(BasisLoadMode.ByGameobjectReference);
        pedestal.MarkBundleSource();
        Assert.IsFalse(pedestal.LoadableBundle.BasisRemoteBundleEncrypted.IsNetworkSourced);
    }

    [TestCase("https://content.example.test/a.bee", true, true)]
    [TestCase("file:///C:/a.bee", true, false)]
    [TestCase("file://host/share/a.bee", true, false)]
    [TestCase("C:/a.bee", true, false)]
    [TestCase("file:///C:/a.bee", false, true)]
    public void OnlyAWebAddressOfOthersIsRemembered(string address, bool networkSourced, bool remembered)
    {
        Assert.AreEqual(remembered, Basis.Scripts.BasisSdk.Players.BasisLocalPlayer.MayBeRemembered(new BasisRemoteEncyptedBundle { RemoteBeeFileLocation = address, IsNetworkSourced = networkSourced }));
    }

    [Test]
    public void ARecordingPathIsRunTimeState()
    {
        Assert.IsTrue(typeof(Basis.Scripts.Drivers.BasisDeviceStreamPlayer).GetField("RecordingPath").IsNotSerialized);
    }

    [TestCase("", "BasisFootIK.csv")]
    [TestCase("run1.csv", "run1.csv")]
    [TestCase("C:/elsewhere/run1.txt", "run1.csv")]
    [TestCase("..\\\\run1", "run1.csv")]
    [TestCase("..", "BasisFootIK.csv")]
    public void ALogStaysWithTheLogsOfTheClient(string requested, string file)
    {
        Assert.AreEqual(System.IO.Path.Combine(Application.persistentDataPath, file), BasisFootIKDiagnostics.LogPath(requested));
    }
}
