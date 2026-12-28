using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Basis.Scripts.Common;
using Basis.Scripts.Networking;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Video;

namespace Basis.Tests.Sync
{
    public sealed class BasisContentAddressTests
    {
        GameObject host;

        [SetUp]
        public void SetUp() => host = new GameObject("video");

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            UnityEngine.Object.DestroyImmediate(host);
        }

        // Addresses with numbers only, so no name has to be looked up.
        [TestCase("http://93.184.215.14/a.mp4", true)]
        [TestCase("file:///C:/marker.mp4", false)]
        [TestCase("C:/marker.mp4", false)]
        [TestCase("//host/share/marker.mp4", false)]
        [TestCase("http://192.168.0.10/a.mp4", false)]
        [TestCase("http://169.254.169.254/a.mp4", false)]
        public void ASavedVideoAddress_IsCheckedBeforeItIsUsed(string url, bool kept)
        {
            LogAssert.ignoreFailingMessages = true;
            VideoPlayer player = host.AddComponent<VideoPlayer>();
            player.enabled = false;
            player.source = VideoSource.Url;
            player.playOnAwake = true;
            player.url = url;
            BasisVideoAddress.CheckSaved(player);
            Assert.AreEqual(kept ? url : string.Empty, player.url);
            Assert.IsTrue(player.playOnAwake, "a later address still starts by itself");
            Assert.IsNull(BasisVideoAddress.Waiting(player));
        }

        [Test]
        public void ACopyMadeDuringTheCheck_GetsTheAddressToo()
        {
            // The name of this computer needs no network, and its check ends after this test at the earliest.
            const string Url = "http://localhost/a.mp4", Other = "http://localhost/b.mp4";
            LogAssert.ignoreFailingMessages = true;
            VideoPlayer player = host.AddComponent<VideoPlayer>();
            player.enabled = false;
            player.source = VideoSource.Url;
            player.playOnAwake = true;
            player.url = Url;
            BasisVideoAddress.CheckSaved(player);
            Assert.AreEqual(Url, BasisVideoAddress.Waiting(player));
            GameObject copy = UnityEngine.Object.Instantiate(host);
            try
            {
                BasisVideoAddress.Copied(host, copy);
                VideoPlayer copied = copy.GetComponent<VideoPlayer>();
                Assert.AreEqual(Url, BasisVideoAddress.Waiting(copied));
                Assert.IsTrue(copied.playOnAwake);
                BasisVideoAddress.Open(player, Other);
                Assert.AreEqual(Other, BasisVideoAddress.Waiting(player));
                Assert.IsTrue(player.playOnAwake);
                Assert.AreEqual(Url, BasisVideoAddress.Waiting(copied));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        [TestCase("file:///C:/marker", true)]
        [TestCase("C:\\marker", true)]
        [TestCase("\\\\host\\share", true)]
        [TestCase("//host/share", true)]
        [TestCase("/home/marker", true)]
        [TestCase("https://content.example.test/a", false)]
        [TestCase("a/b", false)]
        [TestCase("rtsp://content.example.test/a", false)]
        [TestCase("../marker", true)]
        [TestCase("a/../../marker", true)]
        [TestCase("C:marker", true)]
        [TestCase("jar:marker", true)]
        [TestCase("", false)]
        public void OnlyNetworkAddressesAndContentNames_StayInside(string text, bool local)
        {
            Assert.AreEqual(local, BasisEventCallRules.LeadsOutside(text));
        }

        [Test]
        public void APedestalLoadsTheBundleItAskedAbout()
        {
            BasisLoadableBundle shown = new BasisLoadableBundle { UnlockPassword = "a", BasisRemoteBundleEncrypted = new BasisRemoteEncyptedBundle { RemoteBeeFileLocation = "https://content.example.test/a.bee", IsNetworkSourced = true } };
            BasisLoadableBundle asked = BasisAvatarPedestal.CopyForLoad(shown);
            shown.UnlockPassword = "b";
            shown.BasisRemoteBundleEncrypted.RemoteBeeFileLocation = "https://content.example.test/b.bee";
            Assert.AreEqual("a", asked.UnlockPassword);
            Assert.AreEqual("https://content.example.test/a.bee", asked.BasisRemoteBundleEncrypted.RemoteBeeFileLocation);
            Assert.IsTrue(asked.BasisRemoteBundleEncrypted.IsNetworkSourced);
        }

        [Test]
        public void ACommandLineIsSplitIntoTheSameArguments()
        {
            string[][] cases =
            {
                new[] { "--force-Desktop", "-screen-width", "1280" },
                new[] { "--connection=host:4296#pass word", "--host-reconnect" },
                new[] { "--connection=host:4296#a\" --other \"b", "end" },
                new[] { "--connection=host:4296#a b\\", "end" },
                new[] { "--connection=host:4296#a\\\\\"b", "tab\there", "", "end\\" },
            };
            foreach (string[] arguments in cases)
            {
                string line = BasisAppRelaunch.CommandLine(arguments);
                CollectionAssert.AreEqual(arguments, Split(line), line);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CommandLineToArgvW(string line, out int count);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);

        static List<string> Split(string line)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
            {
                Assert.Ignore("Windows only");
            }
            IntPtr list = CommandLineToArgvW("program.exe " + line, out int count);
            List<string> result = new List<string>();
            for (int i = 1; i < count; i++)
            {
                result.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size)));
            }
            LocalFree(list);
            return result;
        }
    }
}
