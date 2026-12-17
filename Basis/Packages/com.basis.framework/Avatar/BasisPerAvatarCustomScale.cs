using Unity.Scripting.LifecycleManagement;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Settings;
using UnityEngine;
[AutoStaticsCleanup]
public static partial class BasisPerAvatarCustomScale
{
    const string MigratedKey = "avatarcustomscale::migrated";
    static bool subscribed;
    static bool applying;
    static string appliedTo;
    static bool legacyEnabled;
    static float legacyHeight;
    static string KeyFor(string avatarId, string part)
    {
        uint hash = 2166136261u;
        for (int i = 0; i < avatarId.Length; i++)
        {
            hash ^= avatarId[i];
            hash *= 16777619u;
        }
        return $"avatarcustomscale{part}::{hash:X8}";
    }
    static void Subscribe()
    {
        if (subscribed)
        {
            return;
        }
        subscribed = true;
        legacyEnabled = BasisSettingsDefaults.CustomScale.RawValue;
        legacyHeight = BasisSettingsDefaults.SelectedScale.RawValue;
        BasisSettingsDefaults.CustomScale.OnChanged += OnEnabledChanged;
        BasisSettingsDefaults.SelectedScale.OnChanged += OnHeightChanged;
    }
    static bool Editable(out string avatarId)
    {
        avatarId = appliedTo;
        return !applying && !string.IsNullOrEmpty(avatarId) && avatarId == BasisLocalPlayer.CurrentAvatarUniqueID;
    }
    static void OnEnabledChanged(bool enabled)
    {
        if (!Editable(out string avatarId))
        {
            return;
        }
        BasisSettingsSystem.SaveBool(KeyFor(avatarId, "on"), enabled);
        string heightKey = KeyFor(avatarId, "height");
        if (!BasisSettingsSystem.HasSaveData(heightKey))
        {
            BasisSettingsSystem.SaveFloat(heightKey, BasisSettingsDefaults.SelectedScale.RawValue);
        }
    }
    static void OnHeightChanged(float height)
    {
        if (!Editable(out string avatarId))
        {
            return;
        }
        BasisSettingsSystem.SaveFloat(KeyFor(avatarId, "height"), height);
        string enabledKey = KeyFor(avatarId, "on");
        if (!BasisSettingsSystem.HasSaveData(enabledKey))
        {
            BasisSettingsSystem.SaveBool(enabledKey, BasisSettingsDefaults.CustomScale.RawValue);
        }
    }
    public static void ApplyOnLoad(BasisAvatar avatar, bool isFallback)
    {
        Subscribe();
        appliedTo = null;
        string avatarId = BasisLocalPlayer.CurrentAvatarUniqueID;
        if (avatar == null || isFallback || string.IsNullOrEmpty(avatarId))
        {
            return;
        }
        bool enabled = false;
        bool hasHeight = false;
        float height = 0f;
        string enabledKey = KeyFor(avatarId, "on");
        string heightKey = KeyFor(avatarId, "height");
        if (BasisSettingsSystem.HasSaveData(enabledKey))
        {
            enabled = BasisSettingsSystem.LoadBool(enabledKey, false);
            hasHeight = BasisSettingsSystem.HasSaveData(heightKey);
            height = hasHeight ? BasisSettingsSystem.LoadFloat(heightKey, BasisSettingsDefaults.SelectedScale.RawValue) : 0f;
        }
        else if (!BasisSettingsSystem.HasSaveData(MigratedKey))
        {
            enabled = legacyEnabled;
            hasHeight = true;
            height = legacyHeight;
            BasisSettingsSystem.SaveBool(MigratedKey, true);
            BasisSettingsSystem.SaveBool(enabledKey, enabled);
            BasisSettingsSystem.SaveFloat(heightKey, height);
        }
        if (hasHeight && (float.IsNaN(height) || float.IsInfinity(height) || height <= 0f))
        {
            hasHeight = false;
        }
        applying = true;
        try
        {
            if (hasHeight && !Mathf.Approximately(BasisSettingsDefaults.SelectedScale.RawValue, height))
            {
                BasisSettingsDefaults.SelectedScale.SetValue(height);
            }
            if (BasisSettingsDefaults.CustomScale.RawValue != enabled)
            {
                BasisSettingsDefaults.CustomScale.SetValue(enabled);
            }
        }
        finally
        {
            applying = false;
        }
        appliedTo = avatarId;
        if (enabled)
        {
            BasisDebug.Log($"Per-avatar custom scale: {BasisSettingsDefaults.SelectedScale.RawValue:F2} m", BasisDebug.LogTag.Avatar);
        }
    }
}
