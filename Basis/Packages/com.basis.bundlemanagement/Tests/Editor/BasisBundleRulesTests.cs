using System;
using System.Collections.Generic;
using System.Linq;
using Basis.BundleCheck;
using Basis.Scripts.BasisSdk.Constraints;
using NUnit.Framework;
using UnityEngine;

public class BasisBundleRulesTests
{
    [Test]
    public void EveryComponentThatIsReplacedAfterTheLoad_IsListed()
    {
        HashSet<string> listed = new HashSet<string>(BasisBundleRules.ConvertedComponents, StringComparer.Ordinal);
        List<string> missing = new List<string>();
        foreach (Type type in UnityEditor.TypeCache.GetTypesDerivedFrom<Component>())
        {
            if (type.IsAbstract || type.IsGenericType || type.Namespace == null || !type.Namespace.StartsWith("UnityEngine.Animations", StringComparison.Ordinal) || type.FullName.Contains("Test") || listed.Contains(type.FullName))
            {
                continue;
            }
            GameObject host = new GameObject("host");
            try
            {
                BasisConstraintConversion.Report report = default;
                Component component = host.AddComponent(type);
                if (component != null && BasisConstraintConversion.TryConvert(component, ref report))
                {
                    missing.Add(type.FullName);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
        Assert.IsEmpty(missing, string.Join(", ", missing));
        foreach (string name in listed)
        {
            Assert.IsTrue(UnityEditor.TypeCache.GetTypesDerivedFrom<Component>().Any(type => type.FullName == name), name);
        }
    }

    [Test]
    public void OnlyUnlistedComponentsAndHarmfulCallsAreTakenOut()
    {
        BundleCheckPolicy rules = BasisBundleRules.Create(new[] { "UnityEngine.Transform" });
        Assert.IsFalse(rules.NewFileNames);
        Assert.AreEqual(CheckMode.Report, rules.UnlistedAssetScripts);
        Assert.AreEqual(CheckMode.Report, rules.UnlistedManagedReferences);
        Assert.AreEqual(CheckMode.Report, rules.UnlistedEventTargets);
        Assert.AreEqual(CheckMode.Report, rules.UnplayedAnimationEvents);
    }

    [Test]
    public void EventCallRules_AreTheSharedOnes()
    {
        BundleCheckPolicy rules = BasisBundleRules.Create(new[] { "UnityEngine.Transform" }), own = new BundleCheckPolicy(new[] { "UnityEngine.Transform" });
        CollectionAssert.AreEquivalent(BasisEventCallRules.BlockedTargets, rules.BlockedTargets);
        CollectionAssert.AreEquivalent(BasisEventCallRules.BlockedMethods, rules.BlockedMethods);
        // Without the client the check falls back to names of its own.
        CollectionAssert.AreEquivalent(own.BlockedTargets, rules.BlockedTargets);
        CollectionAssert.AreEquivalent(own.BlockedTargetPrefixes, rules.BlockedTargetPrefixes);
        CollectionAssert.AreEquivalent(own.BlockedMethods, rules.BlockedMethods);
        CollectionAssert.AreEquivalent(own.MethodsByName, rules.MethodsByName);
        CollectionAssert.AreEquivalent(own.AddressMethodParts, rules.AddressMethodParts);
        foreach (string text in new[]
        {
            null, "", " ", "a/b", "a", "../a", "a/../../b", "a/ .. /b", "a..b/c", "C:a", "C:/a", "c:\\a", "/a", "\\\\host\\share", "//host/share", " /a ", "~/a", "file:a", "file:///a", "jar:a", "a/b:c",
            "http://host/a", "HTTPS://host/a", "rtsp://host/a", "rtspt://host/a", "srt://host/a", "udp://@:1", "ftp://host/a", "https://host/../a", "/// text ///", ":a",
        })
        {
            Assert.AreEqual(BundleCheckPolicy.LeadsOutside(text), BasisEventCallRules.LeadsOutside(text), text);
        }
    }

    [Test]
    public void EngineClasses_AreTheOnesOfThisEditor()
    {
        Type unityType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.UnityType");
        Assert.IsNotNull(unityType);
        List<string> wrong = new List<string>();
        foreach (object type in (System.Collections.IEnumerable)unityType.GetMethod("GetTypes").Invoke(null, null))
        {
            object Property(string name) => unityType.GetProperty(name).GetValue(type);
            if ((bool)Property("isAbstract") || (bool)Property("isEditorOnly"))
            {
                continue;
            }
            bool component = false;
            for (object parent = type; parent != null; parent = unityType.GetProperty("baseClass").GetValue(parent))
            {
                component |= (string)unityType.GetProperty("name").GetValue(parent) == "Component";
            }
            EngineClasses.Kind kind = EngineClasses.KindOf((int)Property("persistentTypeID"));
            if (component != (kind == EngineClasses.Kind.Component))
            {
                wrong.Add(Property("name") + " " + kind);
            }
        }
        Assert.IsEmpty(wrong, "the check does not know these classes of the engine: " + string.Join(", ", wrong));
    }
}
