using Basis.BasisUI;
using Basis.Scripts.Networking;
using NUnit.Framework;
using System;
using System.Collections.Generic;

public class BasisModeratorGateTests
{
    private HashSet<string> _previous;

    [SetUp]
    public void SetUp()
    {
        _previous = BasisNetworkManagement.LocalPermissions;
    }

    [TearDown]
    public void TearDown()
    {
        BasisNetworkManagement.LocalPermissions = _previous;
    }

    private static void Grant(params string[] nodes)
    {
        BasisNetworkManagement.LocalPermissions = new HashSet<string>(nodes, StringComparer.OrdinalIgnoreCase);
    }

    [Test]
    public void SeededModeratorGroupWithoutTheUmbrellaNodeIsAModerator()
    {
        Grant("basis.moderation.kick", "basis.moderation.ban", "basis.moderation.mute", "basis.permissions.view");
        Assert.IsTrue(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void UmbrellaNodeAloneIsAModerator()
    {
        Grant("basis.moderation");
        Assert.IsTrue(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void WildcardAdminIsAModerator()
    {
        Grant("*");
        Assert.IsTrue(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void ModerationWildcardNodeIsAModerator()
    {
        Grant("basis.moderation.*");
        Assert.IsTrue(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void SingleActionNodeIsAModerator()
    {
        Grant("basis.moderation.message");
        Assert.IsTrue(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void NodeCaseIsIgnored()
    {
        Grant("Basis.Moderation.Kick");
        Assert.IsTrue(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void ViewOnlyIsNotAModerator()
    {
        Grant("basis.permissions.view", "basis.permissions.edit");
        Assert.IsFalse(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void SimilarPrefixWithoutTheDotIsNotAModerator()
    {
        Grant("basis.moderationx.kick", "basis.moderatio");
        Assert.IsFalse(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void EmptyOrMissingPermissionSetIsNotAModerator()
    {
        Grant();
        Assert.IsFalse(BasisNetworkModeration.LocalPlayerIsModerator());
        BasisNetworkManagement.LocalPermissions = null;
        Assert.IsFalse(BasisNetworkModeration.LocalPlayerIsModerator());
    }

    [Test]
    public void NobodyWithoutAModerationNodeGetsATool()
    {
        Grant("basis.permissions.view");
        Assert.IsFalse(PlayerModerationTools.CanActOnPlayers());
        Assert.IsFalse(PlayerModerationTools.CanActOnAbsentPlayers());
        Assert.IsFalse(PlayerModerationTools.CanActOnEveryone());
        Assert.IsFalse(PlayerModerationTools.CanEditPermissions());
    }

    [Test]
    public void EachPlaceNeedsANodeOfOneOfItsActions()
    {
        Grant("basis.moderation.unban");
        Assert.IsFalse(PlayerModerationTools.CanActOnPlayers(), "nobody who is here can be unbanned");
        Assert.IsTrue(PlayerModerationTools.CanActOnAbsentPlayers());
        Assert.IsFalse(PlayerModerationTools.CanActOnEveryone());
        Grant("basis.moderation.kick");
        Assert.IsTrue(PlayerModerationTools.CanActOnPlayers());
        Assert.IsFalse(PlayerModerationTools.CanActOnEveryone());
        Grant("*");
        Assert.IsTrue(PlayerModerationTools.CanActOnPlayers());
        Assert.IsTrue(PlayerModerationTools.CanActOnEveryone());
        Assert.IsTrue(PlayerModerationTools.CanEditPermissions());
    }

    [Test]
    public void EveryPermissionThatChangesTheRowsChangesTheAccessKey()
    {
        Grant();
        HashSet<string> seen = new HashSet<string> { PlayerModerationTools.AccessKey() };
        foreach (string node in new[]
        {
            "basis.moderation.teleport", "basis.moderation.kick", "basis.moderation.ban", "basis.moderation.ipban",
            "basis.moderation.message", "basis.moderation.announce", "basis.moderation.fullqualitybroadcast",
            "basis.moderation.mute", "basis.moderation.rename", "basis.moderation.opusbitrate",
            "basis.moderation.forceavatar", "basis.moderation.locomotion", "basis.moderation.unban",
            "basis.moderation.unbanip", "basis.moderation.messageall",
        })
        {
            Grant(node);
            Assert.IsTrue(seen.Add(PlayerModerationTools.AccessKey()), node);
        }
        Grant("basis.permissions.view", "basis.permissions.edit");
        Assert.IsTrue(seen.Add(PlayerModerationTools.AccessKey()));
    }
}
