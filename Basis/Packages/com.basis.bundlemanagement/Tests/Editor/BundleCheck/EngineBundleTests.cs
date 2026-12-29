#nullable disable
using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Basis.BundleCheck.Tests
{
    /// <summary>The check on bundles the engine built (editor 6000.7.1f1, generated content only).</summary>
    public sealed class EngineBundleTests
    {
        private const string Allowed = "Probe.ProbeAllowed", Blocked = "Probe.ProbeBlocked";

        private static readonly (string Name, uint Crc)[] Bundles = { ("lz4_prefab", 3443226168u), ("lzma_prefab", 3443226168u), ("notree_prefab", 711410670u), ("lzma_scene", 3946255399u) };

        private static byte[] Load(string name, [CallerFilePath] string here = null) => File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(here), "Fixtures", name + ".bundle"));

        private static BundleCheckPolicy Policy()
        {
            BundleCheckPolicy policy = new BundleCheckPolicy(new[]
            {
                Allowed, "UnityEngine.Transform", "UnityEngine.MeshFilter", "UnityEngine.MeshRenderer", "UnityEngine.Camera", "UnityEngine.BoxCollider", "UnityEngine.Animator", "UnityEngine.AudioSource",
            });
            policy.AssetScripts.Add("Probe.ProbeAsset");
            policy.ManagedReferences.Add("Probe.PartA");
            return policy;
        }

        private static BundleCheckPolicy Everything()
        {
            BundleCheckPolicy policy = Policy();
            policy.Components.Add(Blocked);
            policy.UnlistedAssetScripts = policy.UnlistedManagedReferences = policy.UnlistedEventTargets = policy.UnplayedAnimationEvents = CheckMode.Report;
            policy.NewFileNames = false;
            policy.VerifyCrc = true;
            return policy;
        }

        [Test]
        public void RecordedChecksums_AreThoseOfTheUnpackedData()
        {
            foreach ((string name, uint crc) in Bundles)
            {
                Expect.Equal(crc, TestBundle.CrcOf(Load(name)), name);
            }
        }

        [Test]
        public void Lz4AndLzma_HoldTheSameData()
        {
            using Reading lz4 = new Reading(Load("lz4_prefab")), lzma = new Reading(Load("lzma_prefab"));
            byte[] left = new byte[lz4.Archive.Total], right = new byte[lzma.Archive.Total];
            lz4.Archive.Read(0, left);
            lzma.Archive.Read(0, right);
            Expect.True(left.AsSpan().SequenceEqual(right), "the same bytes");
        }

        [Test]
        public void Types_MatchTheirHashes()
        {
            foreach (string name in new[] { "lz4_prefab", "lzma_scene" })
            {
                using Reading reading = new Reading(Load(name));
                int scripts = 0;
                foreach (ObjectFile file in reading.Files)
                {
                    foreach (ObjectType type in file.Types)
                    {
                        if (type.ClassId == 114)
                        {
                            scripts++;
                            continue;
                        }
                        Expect.Equal(type.LayoutHash, TypeNode.HashOf(type.Fields, string.Empty), name + " class " + type.ClassId);
                    }
                }
                Expect.True(scripts > 0, "scripts are checked by the runs below");
            }
        }

        [Test]
        public void EverythingUnwanted_IsGone()
        {
            foreach ((string name, uint crc) in Bundles)
            {
                if (name == "notree_prefab")
                {
                    continue;
                }
                BundleCheckResult result = BundleChecker.Check(Load(name), crc, Policy());
                Expect.Equal(BundleVerdict.Rewritten, result.Verdict, name + " " + result.Summary());
                Expect.Equal(TestBundle.CrcOf(result.Bytes), result.Crc, name);
                Expect.Equal(1, result[BundleFinding.ComponentRemoved], name);
                Expect.Equal(2, result[BundleFinding.AssetScriptRemoved], name);
                Expect.Equal(5, result[BundleFinding.EventCallRemoved], name);
                Expect.Equal(2, result[BundleFinding.AnimationEventRemoved], name);
                Expect.Equal(1, result[BundleFinding.ManagedReferenceRemoved], name);
                using Reading reading = new Reading(result.Bytes);
                Expect.True(!reading.Holds("OpenURL"), name);
                BundleCheckPolicy again = Policy();
                again.NewFileNames = false;
                Expect.Equal(BundleVerdict.Clean, BundleChecker.Check(result.Bytes, result.Crc, again).Verdict, name);
            }
        }

        [Test]
        public void AllowedContent_OnlyLosesItsAnimationEvents()
        {
            foreach ((string name, uint crc) in Bundles)
            {
                if (name == "notree_prefab")
                {
                    continue;
                }
                BundleCheckPolicy policy = Everything();
                policy.BlockedMethods.Remove("OpenURL");
                BundleCheckResult result = BundleChecker.Check(Load(name), crc, policy);
                Expect.Equal(2, result[BundleFinding.AnimationEventRemoved], name);
                Expect.Equal(0, result[BundleFinding.EventCallRemoved] + result[BundleFinding.ComponentRemoved] + result[BundleFinding.DataPathCut] + result[BundleFinding.FileReferenceCut] + result[BundleFinding.LayoutHashReported], name + " " + result.Summary());
            }
        }

        [Test]
        public void WithoutTypeTrees_ItIsRefused()
        {
            BundleCheckPolicy policy = Policy();
            byte[] bundle = Load("notree_prefab");
            Expect.Equal(BundleVerdict.Refused, BundleChecker.Check(bundle, 1, policy).Verdict);
        }

        [Test]
        public void Lzma_ComesBackUnpacked()
        {
            foreach (int index in new[] { 1, 3 })
            {
                byte[] bundle = Load(Bundles[index].Name);
                using (BundleArchive archive = new BundleArchive((byte[])bundle.Clone(), bundle.Length, 2, new BundleWork()))
                {
                    byte[] unpacked = archive.Write();
                    Expect.True(archive.Converted && !archive.Changed && TestBundle.CrcOf(unpacked) == Bundles[index].Crc, "with nothing to change too");
                }
                BundleCheckResult result = BundleChecker.Check(bundle, Bundles[index].Crc, Everything());
                Expect.True(result.Converted && result.Crc == TestBundle.CrcOf(result.Bytes), result.Summary());
                BundleCheckResult again = BundleChecker.Check(result.Bytes, result.Crc, Everything());
                Expect.True(again.Verdict == BundleVerdict.Clean && !again.Converted && ReferenceEquals(again.Bytes, result.Bytes), again.Summary());
            }
        }

        [Test]
        public void DamagedLzma_IsRefused()
        {
            Random random = new Random(6);
            for (int run = 0; run < 60; run++)
            {
                byte[] bundle = Load("lzma_prefab");
                bundle[random.Next(200, bundle.Length)] ^= (byte)random.Next(1, 256);
                BundleCheckResult result = BundleChecker.Check(bundle, Bundles[1].Crc, Everything());
                Expect.Equal(BundleVerdict.Refused, result.Verdict, "run " + run);
            }
        }
    }
}
