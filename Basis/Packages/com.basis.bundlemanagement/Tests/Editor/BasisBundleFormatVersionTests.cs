using System;
using System.Text;
using NUnit.Framework;

public class BasisBundleFormatVersionTests
{
    [Serializable]
    public class LegacySection
    {
        public string AssetMode;
        public string Platform;
        public long EndByte;
    }

    [Serializable]
    public class LegacyConnector
    {
        public string UniqueVersion;
        public LegacySection[] BasisBundleGenerated;
    }

    private static BasisBundleConnector NewConnector()
    {
        return new BasisBundleConnector
        {
            UniqueVersion = "0123456789abcdef0123456789abcdef",
            BasisBundleDescription = new BasisBundleDescription { AssetBundleName = "exampleName" },
            BasisBundleGenerated = new[] { new BasisBundleGenerated("hash", "GameObject", "example", 7, true, "password", "StandaloneWindows64", 10) },
        };
    }

    [Test]
    public void SectionBuiltBeforeVersioningReadsAsZero()
    {
        LegacyConnector legacy = new LegacyConnector { UniqueVersion = "legacy", BasisBundleGenerated = new[] { new LegacySection { AssetMode = "GameObject", Platform = "StandaloneWindows64", EndByte = 10 } } };
        byte[] bytes = BasisSerialization.SerializeValue(legacy);
        StringAssert.DoesNotContain("FormatVersion", Encoding.UTF8.GetString(bytes));

        BasisBundleConnector read = BasisSerialization.DeserializeValue<BasisBundleConnector>(bytes);

        Assert.That(read.BasisBundleGenerated, Has.Length.EqualTo(1));
        Assert.That(read.BasisBundleGenerated[0].FormatVersion, Is.EqualTo(0));
        Assert.That(read.BasisBundleGenerated[0].Platform, Is.EqualTo("StandaloneWindows64"));
        Assert.That(read.BasisBundleGenerated[0].EndByte, Is.EqualTo(10));
    }

    [Test]
    public void NewSectionCarriesCurrentVersion()
    {
        BasisBundleConnector read = BasisSerialization.DeserializeValue<BasisBundleConnector>(BasisSerialization.SerializeValue(NewConnector()));

        Assert.That(read.BasisBundleGenerated[0].FormatVersion, Is.EqualTo(BasisBundleGenerated.CurrentFormatVersion));
        Assert.That(read.BasisBundleGenerated[0].AssetBundleCRC, Is.EqualTo(7u));
    }

    [Test]
    public void ReaderThatPredatesVersioningStillLoadsNewConnector()
    {
        LegacyConnector read = BasisSerialization.DeserializeValue<LegacyConnector>(BasisSerialization.SerializeValue(NewConnector()));

        Assert.That(read, Is.Not.Null);
        Assert.That(read.UniqueVersion, Is.EqualTo("0123456789abcdef0123456789abcdef"));
        Assert.That(read.BasisBundleGenerated[0].Platform, Is.EqualTo("StandaloneWindows64"));
        Assert.That(read.BasisBundleGenerated[0].EndByte, Is.EqualTo(10));
    }
}
