using Basis.Scripts.Networking;
using BasisPermissions;
using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>A switch that forbids something while it is on. The server answers with the state it is then in.</summary>
    internal sealed class AdminLock
    {
        public string Name;
        public string TitleKey;
        /// <summary>The name the switch had before, which the search still finds.</summary>
        public string OldTitleKey;
        public string Node = PermNodes.ModerationGlobalLock;
        /// <summary>The permission that lifts it for its holder. Null when whoever may lock is exempt.</summary>
        public string BypassNode;
        public bool ForEverybody;
        public Func<bool> Get;
        public Action<bool> Send;

        public string Title => BasisLocalization.Get(TitleKey);

        /// <summary>What happens while it is on, then whom it leaves alone.</summary>
        public string Tooltip
        {
            get
            {
                string exempt = ForEverybody ? BasisLocalization.Get("settings.admin.lock.everybody")
                    : BypassNode != null ? BasisLocalization.Get("settings.admin.lock.bypass", BypassNode)
                    : BasisLocalization.Get("settings.admin.lock.admins");
                return BasisLocalization.Get("settings.admin.lock.on", BasisLocalization.Get("settings.admin.lock." + Name + ".on"), exempt);
            }
        }
    }

    /// <summary>Every lock the server knows, in the groups the page shows them in.</summary>
    [AutoStaticsCleanup]
    internal static partial class AdminLocks
    {
        public const string Media = "media";

        [NoAutoStaticsCleanup]
        public static readonly (string Name, AdminLock[] Locks)[] Groups =
        {
            ("joining", new[]
            {
                Of("lockServerSharing", () => BasisNetworkModeration.GlobalServersLocked, BasisNetworkModeration.GlobalToggleServers, PermNodes.ResourceLockBypassServer),
                Of("lockHeadlessAudio", () => BasisNetworkModeration.GlobalHeadlessAudioOff, BasisNetworkModeration.SetGlobalHeadlessAudio, "headlessAudioOff", PermNodes.ModerationHeadlessAudio),
                Of("lockHeadlessPlayers", () => BasisNetworkModeration.GlobalHeadlessDisallowed, BasisNetworkModeration.SetGlobalHeadlessDisallow, "disallowHeadless", PermNodes.ModerationGlobalLock),
                Of("lockDirectConnect", () => BasisNetworkModeration.GlobalDirectConnectLocked, BasisNetworkModeration.GlobalToggleDirectConnect),
            }),
            ("avatars", new[]
            {
                Of("lockAvatars", () => BasisNetworkModeration.GlobalAvatarsLocked, BasisNetworkModeration.GlobalToggleAvatars, PermNodes.ResourceLockBypassAvatar),
                ForAll(Of("lockCilbox", () => BasisNetworkModeration.GlobalCilboxLocked, BasisNetworkModeration.GlobalToggleCilbox)),
                Of("lockAvatarHosting", () => BasisNetworkModeration.GlobalAvatarHostingLocked, BasisNetworkModeration.GlobalToggleAvatarHosting),
                Of("lockAvatarShareRequests", () => BasisNetworkModeration.GlobalAvatarShareRequestsLocked, BasisNetworkModeration.GlobalToggleAvatarShareRequests),
                ForAll(Of("lockExtraAvatarData", () => BasisNetworkModeration.GlobalAdditionalAvatarDataLock, BasisNetworkModeration.GlobalToggleAdditionalAvatarDataLock), "stripAdditionalAvatarData"),
            }),
            ("props", new[]
            {
                Of("lockProps", () => BasisNetworkModeration.GlobalPropsLocked, BasisNetworkModeration.GlobalToggleProps, PermNodes.ResourceLockBypassProp),
                Of("lockWorlds", () => BasisNetworkModeration.GlobalWorldsLocked, BasisNetworkModeration.GlobalToggleWorlds, PermNodes.ResourceLockBypassWorld),
                Of("lockPropGrabbing", () => BasisNetworkModeration.GlobalPropGrabbingLocked, BasisNetworkModeration.GlobalTogglePropGrabbing),
                Of("lockContentRemoval", () => BasisNetworkModeration.GlobalContentRemovalLocked, BasisNetworkModeration.GlobalToggleContentRemoval),
            }),
            (Media, new[]
            {
                Of("lockSharedImages", () => BasisNetworkModeration.GlobalImagesLocked, BasisNetworkModeration.GlobalToggleImages),
                Of("lockGifs", () => BasisNetworkModeration.GlobalGifsLocked, BasisNetworkModeration.GlobalToggleGifs),
                Of("lockMediaPlayer", () => BasisNetworkModeration.GlobalMediaPlayerLocked, BasisNetworkModeration.GlobalToggleMediaPlayer),
                Of("lockVideoClips", () => BasisNetworkModeration.GlobalVideoClipsLocked, BasisNetworkModeration.GlobalToggleVideoClips),
                Of("lockExternalLinks", () => BasisNetworkModeration.GlobalExternalLinksLocked, BasisNetworkModeration.GlobalToggleExternalLinks),
            }),
            ("chat", new[]
            {
                Of("lockTextChat", () => BasisNetworkModeration.GlobalTextChatLocked, BasisNetworkModeration.GlobalToggleTextChat, PermNodes.ChatLockBypass),
                Of("lockVoiceChat", () => BasisNetworkModeration.GlobalVoiceChatLocked, BasisNetworkModeration.GlobalToggleVoiceChat, PermNodes.VoiceLockBypass),
                ForAll(Of("lockStyledNames", () => BasisNetworkModeration.GlobalSafeDisplayNamesForced, BasisNetworkModeration.GlobalToggleSafeDisplayNames), "safeDisplayNames"),
            }),
            ("movement", new[]
            {
                Of("lockPlayspaceMover", () => BasisNetworkModeration.GlobalPlayspaceMoverLocked, BasisNetworkModeration.GlobalTogglePlayspaceMover),
                ForAll(Of("lockThirdPersonCamera", () => BasisNetworkModeration.GlobalThirdPersonDisabled, BasisNetworkModeration.GlobalToggleThirdPerson), "disableThirdPersonCamera"),
                Of("lockCameraCapture", () => BasisNetworkModeration.GlobalCameraCaptureLocked, BasisNetworkModeration.GlobalToggleCameraCapture),
            }),
            ("photos", new[]
            {
                Photo("lockPhotoTags", BasisNetworkModeration.CameraPolicy_TagPeople, "disallowTaggingPeople"),
                Photo("lockPhotoPeople", BasisNetworkModeration.CameraPolicy_PersonDetails, "disallowPerPersonDetails"),
                Photo("lockPhotoCamera", BasisNetworkModeration.CameraPolicy_CameraExif, "disallowCameraSettingsExif"),
                Photo("lockPhotoCapture", BasisNetworkModeration.CameraPolicy_CaptureInfo, "disallowCaptureInfo"),
                Photo("lockPhotoPhotographer", BasisNetworkModeration.CameraPolicy_Photographer, "disallowPhotographer"),
                Photo("lockPhotoWorld", BasisNetworkModeration.CameraPolicy_World, "disallowWorldViewpoint"),
            }),
        };

        private const float AnswerSeconds = 1f;
        private static float Now => Time.realtimeSinceStartup;

        /// <summary>A lock the server flips whenever it is asked to.</summary>
        private static AdminLock Of(string name, Func<bool> get, Action flip, string bypassNode = null)
        {
            bool asked = false;
            float askedAt = float.NegativeInfinity;
            return new AdminLock
            {
                Name = name,
                TitleKey = "settings.admin.title." + name,
                BypassNode = bypassNode,
                Get = get,
                Send = on =>
                {
                    // The switch only moves with the answer. Pressed again before that, it would flip back.
                    if (on == get() || (on == asked && Now - askedAt < AnswerSeconds))
                    {
                        return;
                    }
                    asked = on;
                    askedAt = Now;
                    flip();
                },
            };
        }

        private static AdminLock Of(string name, Func<bool> get, Action<bool> set, string oldName, string node)
        {
            return new AdminLock
            {
                Name = name,
                TitleKey = "settings.admin.title." + name,
                OldTitleKey = "settings.admin.title." + oldName,
                Node = node,
                ForEverybody = true,
                Get = get,
                Send = set,
            };
        }

        private static AdminLock ForAll(AdminLock given, string oldName = null)
        {
            given.ForEverybody = true;
            given.OldTitleKey = oldName != null ? "settings.admin.title." + oldName : null;
            return given;
        }

        private static byte s_photosSent;
        private static float s_photosSentAt = float.NegativeInfinity;

        private static AdminLock Photo(string name, byte bit, string oldName)
        {
            return Of(name, () => (BasisNetworkModeration.GlobalCameraDisallowMask & bit) != 0, on =>
            {
                // All six travel in one value: a second one pressed before the answer builds on what the first one sent.
                int mask = Now - s_photosSentAt < AnswerSeconds ? s_photosSent : BasisNetworkModeration.GlobalCameraDisallowMask;
                s_photosSent = (byte)(on ? mask | bit : mask & ~bit);
                s_photosSentAt = Now;
                BasisNetworkModeration.SetGlobalCameraPolicy(s_photosSent);
            }, oldName, PermNodes.ModerationGlobalLock);
        }

        public static int CountOn(IReadOnlyList<AdminLock> locks)
        {
            int count = 0;
            for (int index = 0; index < locks.Count; index++)
            {
                if (locks[index].Get())
                {
                    count++;
                }
            }
            return count;
        }
    }
}
