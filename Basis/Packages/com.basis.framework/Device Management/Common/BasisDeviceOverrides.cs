using Unity.Scripting.LifecycleManagement;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Basis.Scripts.Device_Management
{
    [Flags]
    public enum BasisDeviceIgnore
    {
        None = 0,
        Pose = 1,
        Buttons = 2,
        Sticks = 4,
        Fingers = 8,
        Pointer = 16,
        Device = 32,
    }
    /// <summary>What a player chose for the layer in front of the body of one device.</summary>
    public sealed class BasisDeviceSmoothing
    {
        [NoAutoStaticsCleanup] public static readonly BasisDeviceSmoothing Auto = new BasisDeviceSmoothing(BasisSmoothingProfiles.PresetAuto, BasisSmoothingValues.Default);
        public readonly string Preset;
        public readonly BasisSmoothingValues Values;
        public BasisDeviceSmoothing(string preset, in BasisSmoothingValues values)
        {
            Preset = Array.IndexOf(BasisSmoothingProfiles.PresetOrder, preset) >= 0 ? preset : BasisSmoothingProfiles.PresetAuto;
            Values = values;
        }
        public bool IsDefault => BasisSmoothingProfiles.IsAuto(Preset) && Values.IsDefault;
    }
    [AutoStaticsCleanup]
    public static partial class BasisDeviceOverrides
    {
        private const string FileName = "deviceOverrides.json";
        private static string filePath;
        private static string FilePath => filePath ??= Path.Combine(Application.persistentDataPath, FileName);
        private sealed class Entry
        {
            public bool HasHand;
            public BasisBoneTrackedRole Hand;
            public BasisDeviceIgnore Ignore;
            public BasisDeviceSmoothing Smoothing;
            // From when a device could have a choice for the body part it drives. It waits here until the part is known.
            public string BodySmoothing;
            // What used to count for all devices was copied to this one.
            public bool TakenOver;
            public bool IsEmpty => !HasHand && Ignore == BasisDeviceIgnore.None && Smoothing == null && BodySmoothing == null && !TakenOver;
        }
        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private static bool loaded;
        public static event Action OnChanged;
        /// <summary>True while any device has a smoothing of its own, so the rig driver has something to look for.</summary>
        public static bool AnySmoothing { get; private set; }
        public static string KeyFor(BasisInput input)
        {
            if (input == null || string.IsNullOrEmpty(input.UniqueDeviceIdentifier))
            {
                return null;
            }
            string identity = string.IsNullOrEmpty(input.DeviceSerial) ? input.UniqueDeviceIdentifier : input.DeviceSerial;
            return input.SubSystemIdentifier + "|" + identity;
        }
        public static bool IsHandRole(BasisBoneTrackedRole role)
        {
            return role == BasisBoneTrackedRole.LeftHand || role == BasisBoneTrackedRole.RightHand;
        }
        public static bool TryGetHand(string key, out BasisBoneTrackedRole role)
        {
            EnsureLoaded();
            if (!string.IsNullOrEmpty(key) && entries.TryGetValue(key, out Entry entry) && entry.HasHand)
            {
                role = entry.Hand;
                return true;
            }
            role = BasisBoneTrackedRole.CenterEye;
            return false;
        }
        public static void SetHand(string key, BasisBoneTrackedRole role)
        {
            if (string.IsNullOrEmpty(key) || !IsHandRole(role))
            {
                return;
            }
            EnsureLoaded();
            Entry entry = GetOrCreate(key);
            if (entry.HasHand && entry.Hand == role)
            {
                return;
            }
            entry.HasHand = true;
            entry.Hand = role;
            Changed();
        }
        public static void ClearHand(string key)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(key) || !entries.TryGetValue(key, out Entry entry) || !entry.HasHand)
            {
                return;
            }
            entry.HasHand = false;
            Prune(key, entry);
            Changed();
        }
        public static BasisDeviceIgnore GetIgnore(string key)
        {
            EnsureLoaded();
            return !string.IsNullOrEmpty(key) && entries.TryGetValue(key, out Entry entry) ? entry.Ignore : BasisDeviceIgnore.None;
        }
        public static void SetIgnore(string key, BasisDeviceIgnore ignore)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }
            EnsureLoaded();
            if (GetIgnore(key) == ignore)
            {
                return;
            }
            Entry entry = GetOrCreate(key);
            entry.Ignore = ignore;
            Prune(key, entry);
            Changed();
        }
        public static void SetIgnorePart(string key, BasisDeviceIgnore part, bool ignored)
        {
            BasisDeviceIgnore current = GetIgnore(key);
            SetIgnore(key, ignored ? current | part : current & ~part);
        }
        /// <summary>A device's own smoothing, null while everything about it is automatic.</summary>
        public static BasisDeviceSmoothing GetSmoothing(string key)
        {
            EnsureLoaded();
            return !string.IsNullOrEmpty(key) && entries.TryGetValue(key, out Entry entry) ? entry.Smoothing : null;
        }
        public static void SetSmoothing(string key, BasisDeviceSmoothing smoothing)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }
            EnsureLoaded();
            Entry entry = GetOrCreate(key);
            entry.Smoothing = smoothing == null || smoothing.IsDefault ? null : smoothing;
            // The player decided, so nothing from the old settings may replace it.
            entry.TakenOver = true;
            Prune(key, entry);
            Changed();
        }
        /// <summary>Copies what used to count for all devices to one that was not there yet. False when that was done before.</summary>
        internal static bool TakeOver(string key, Func<string, BasisDeviceSmoothing> choose)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(key) || (entries.TryGetValue(key, out Entry entry) && entry.TakenOver))
            {
                return false;
            }
            BasisDeviceSmoothing taken = choose(entry?.Smoothing?.Preset);
            if (taken == null || taken.IsDefault)
            {
                return false;
            }
            entry = GetOrCreate(key);
            entry.Smoothing = taken;
            entry.TakenOver = true;
            FindSmoothing();
            Save();
            return true;
        }
        /// <summary>Takes an old choice for the body part out of the device's entry.</summary>
        internal static bool TakeBodySmoothing(string key, out string preset)
        {
            EnsureLoaded();
            preset = !string.IsNullOrEmpty(key) && entries.TryGetValue(key, out Entry entry) ? entry.BodySmoothing : null;
            if (preset == null)
            {
                return false;
            }
            entry = entries[key];
            entry.BodySmoothing = null;
            Prune(key, entry);
            Save();
            return true;
        }
        private static string PresetOrNull(string preset) => BasisSmoothingProfiles.IsOff(preset) || BasisSmoothingProfiles.TryGetPreset(preset, out _) ? preset : null;
        // An older build saved the choice alone, without values.
        private static BasisDeviceSmoothing ReadSmoothing(OverrideEntry stored)
        {
            BasisSmoothingValues values = BasisSmoothingValues.Default;
            if (stored.smoothingValues != null && stored.smoothingValues.Length == 6)
            {
                values = new BasisSmoothingValues { Amount = stored.smoothingValues[0], MinCutoff = stored.smoothingValues[1], Beta = stored.smoothingValues[2], DerivativeCutoff = stored.smoothingValues[3], PositionHz = stored.smoothingValues[4], RotationHz = stored.smoothingValues[5] };
            }
            BasisDeviceSmoothing smoothing = new BasisDeviceSmoothing(stored.trackerSmoothing, values);
            return smoothing.IsDefault ? null : smoothing;
        }
        private static float[] WriteValues(BasisDeviceSmoothing smoothing)
        {
            if (smoothing == null || smoothing.Values.IsDefault)
            {
                return null;
            }
            BasisSmoothingValues values = smoothing.Values;
            return new[] { values.Amount, values.MinCutoff, values.Beta, values.DerivativeCutoff, values.PositionHz, values.RotationHz };
        }
        private static void FindSmoothing()
        {
            AnySmoothing = false;
            foreach (Entry entry in entries.Values)
            {
                AnySmoothing |= entry.Smoothing != null;
            }
        }
        public static void ClearAll()
        {
            EnsureLoaded();
            if (entries.Count == 0)
            {
                return;
            }
            entries.Clear();
            Changed();
        }
        internal static void SetStoragePath(string path)
        {
            filePath = path;
            loaded = false;
            entries.Clear();
            AnySmoothing = false;
        }
        private static Entry GetOrCreate(string key)
        {
            if (!entries.TryGetValue(key, out Entry entry))
            {
                entry = new Entry();
                entries[key] = entry;
            }
            return entry;
        }
        private static void Prune(string key, Entry entry)
        {
            if (entry.IsEmpty)
            {
                entries.Remove(key);
            }
        }
        private static void Changed()
        {
            FindSmoothing();
            Save();
            PushToDevices();
            OnChanged?.Invoke();
        }
        private static void PushToDevices()
        {
            BasisDeviceManagement management = BasisDeviceManagement.Instance;
            if (management == null)
            {
                return;
            }
            var devices = management.AllInputDevices;
            int count = devices.Count;
            for (int index = 0; index < count; index++)
            {
                BasisInput input = devices[index];
                if (input != null && !string.IsNullOrEmpty(input.OverrideKey))
                {
                    input.RefreshOverrides();
                }
            }
        }
        [Serializable]
        private class OverrideEntry
        {
            public string key;
            public int hand = -1;
            public int ignore;
            public string trackerSmoothing;
            public float[] smoothingValues;
            public bool smoothingTakenOver;
            public string bodySmoothing;
        }
        [Serializable]
        private class OverridesFile
        {
            public List<OverrideEntry> entries = new List<OverrideEntry>();
        }
        private static void EnsureLoaded()
        {
            if (loaded)
            {
                return;
            }
            loaded = true;
            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }
                string json = File.ReadAllText(FilePath);
                if (string.IsNullOrEmpty(json))
                {
                    return;
                }
                OverridesFile data = JsonUtility.FromJson<OverridesFile>(json);
                if (data?.entries == null)
                {
                    return;
                }
                for (int index = 0; index < data.entries.Count; index++)
                {
                    OverrideEntry stored = data.entries[index];
                    if (stored == null || string.IsNullOrEmpty(stored.key))
                    {
                        continue;
                    }
                    Entry entry = new Entry { Ignore = (BasisDeviceIgnore)stored.ignore, Smoothing = ReadSmoothing(stored), TakenOver = stored.smoothingTakenOver, BodySmoothing = PresetOrNull(stored.bodySmoothing) };
                    if (stored.hand >= 0 && Enum.IsDefined(typeof(BasisBoneTrackedRole), stored.hand) && IsHandRole((BasisBoneTrackedRole)stored.hand))
                    {
                        entry.HasHand = true;
                        entry.Hand = (BasisBoneTrackedRole)stored.hand;
                    }
                    if (!entry.IsEmpty)
                    {
                        entries[stored.key] = entry;
                    }
                }
                FindSmoothing();
            }
            catch (Exception exception)
            {
                BasisDebug.LogError($"[BasisDeviceOverrides] Failed to load {FilePath}: {exception}");
            }
        }
        private static void Save()
        {
            try
            {
                OverridesFile data = new OverridesFile();
                foreach (KeyValuePair<string, Entry> pair in entries)
                {
                    data.entries.Add(new OverrideEntry { key = pair.Key, hand = pair.Value.HasHand ? (int)pair.Value.Hand : -1, ignore = (int)pair.Value.Ignore, trackerSmoothing = pair.Value.Smoothing?.Preset, smoothingValues = WriteValues(pair.Value.Smoothing), smoothingTakenOver = pair.Value.TakenOver, bodySmoothing = pair.Value.BodySmoothing });
                }
                Basis.Scripts.Common.BasisDataStore.WriteAllTextAtomic(FilePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception exception)
            {
                BasisDebug.LogError($"[BasisDeviceOverrides] Failed to save {FilePath}: {exception}");
            }
        }
    }
}
