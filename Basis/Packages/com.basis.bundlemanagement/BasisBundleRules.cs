using System;
using System.Collections.Generic;
using Basis.BundleCheck;

/// <summary>
/// What a decrypted bundle may hold when the engine gets it. Its kind is not known for certain at that point, so the lists of
/// all kinds apply together; Content Police holds the loaded content against the list of its own kind.
/// </summary>
public static class BasisBundleRules
{
    private static readonly BundledContentHolder.Selector[] Kinds = { BundledContentHolder.Selector.Avatar, BundledContentHolder.Selector.Prop, BundledContentHolder.Selector.World, BundledContentHolder.Selector.System };

    /// <summary>
    /// The components BasisConstraintConversion replaces after the load. This assembly does not reference all of theirs, so they
    /// are listed by name.
    /// </summary>
    public static readonly IReadOnlyList<string> ConvertedComponents = new[]
    {
        "UnityEngine.Animations.ParentConstraint", "UnityEngine.Animations.PositionConstraint", "UnityEngine.Animations.RotationConstraint",
        "UnityEngine.Animations.ScaleConstraint", "UnityEngine.Animations.AimConstraint", "UnityEngine.Animations.LookAtConstraint",
        "UnityEngine.Animations.Rigging.RigBuilder", "UnityEngine.Animations.Rigging.Rig", "UnityEngine.Animations.Rigging.RigTransform",
        "UnityEngine.Animations.Rigging.BoneRenderer", "UnityEngine.Animations.Rigging.MultiParentConstraint", "UnityEngine.Animations.Rigging.MultiPositionConstraint",
        "UnityEngine.Animations.Rigging.MultiRotationConstraint", "UnityEngine.Animations.Rigging.MultiAimConstraint", "UnityEngine.Animations.Rigging.MultiReferentialConstraint",
        "UnityEngine.Animations.Rigging.TwoBoneIKConstraint", "UnityEngine.Animations.Rigging.ChainIKConstraint", "UnityEngine.Animations.Rigging.DampedTransform",
        "UnityEngine.Animations.Rigging.TwistCorrection", "UnityEngine.Animations.Rigging.BlendConstraint", "UnityEngine.Animations.Rigging.OverrideTransform",
        "UnityEngine.Animations.Rigging.TwistChainConstraint",
    };

    /// <summary>The rules for the next load. Main thread only.</summary>
    public static BundleCheckPolicy Current()
    {
        HashSet<string> components = new HashSet<string>(StringComparer.Ordinal) { "UnityEngine.Transform", "UnityEngine.RectTransform" };
        BundledContentHolder holder = BundledContentHolder.Instance;
        if (holder == null)
        {
            throw new InvalidOperationException("Content cannot be loaded before the lists of approved components.");
        }
        foreach (BundledContentHolder.Selector kind in Kinds)
        {
            if (holder.GetSelector(kind, out ContentPoliceSelector selector) && selector != null)
            {
                components.UnionWith(selector.ApprovedTypeNames);
            }
        }
        return Create(components);
    }

    public static BundleCheckPolicy Create(IEnumerable<string> components)
    {
        BundleCheckPolicy policy = new BundleCheckPolicy(components)
        {
            // Two loads of one bundle are told apart by the names of its files.
            NewFileNames = false,
            UnlistedAssetScripts = CheckMode.Report,
            UnlistedManagedReferences = CheckMode.Report,
            UnlistedEventTargets = CheckMode.Report,
            UnplayedAnimationEvents = CheckMode.Report,
        };
        policy.ConvertedComponents.UnionWith(ConvertedComponents);
        // The list the loaded content is held against as well.
        Take(policy.BlockedTargets, BasisEventCallRules.BlockedTargets);
        Take(policy.BlockedTargetPrefixes, BasisEventCallRules.BlockedTargetPrefixes);
        Take(policy.BlockedMethods, BasisEventCallRules.BlockedMethods);
        Take(policy.MethodsByName, BasisEventCallRules.MethodsByName);
        Take(policy.AddressMethodParts, BasisEventCallRules.AddressMethodParts);
        return policy;
    }

    private static void Take(ICollection<string> names, IEnumerable<string> shared)
    {
        names.Clear();
        foreach (string name in shared)
        {
            names.Add(name);
        }
    }

    public static void Log(BundleCheckResult check)
    {
        string text = "Bundle check: " + check.Summary();
        if (check.Verdict == BundleVerdict.Refused)
        {
            BasisDebug.LogError(text);
        }
        else
        {
            BasisDebug.Log(text, BasisDebug.LogTag.Event);
        }
    }
}
