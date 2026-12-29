using System;
using System.Globalization;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.Settings;
using Basis.Scripts.TransformBinders.BoneControl;

namespace Basis.BasisUI
{
    /// <summary>
    /// Smoothing used to have values for everything and for pairs of sides. Every body part and every device has its own now,
    /// so what a player had is copied to all it counted for, once. The old settings stay as they are for an older build.
    /// </summary>
    internal static class BasisSmoothingTakeover
    {
        internal delegate bool Reader(string key, out string value);
        internal delegate void Writer(string key, string value);

        internal const string LeftElbow = "fbikarmswivelsmoothtimeleft", RightElbow = "fbikarmswivelsmoothtimeright";
        private const string Elbow = "fbikarmswivelsmoothtime", Done = "smoothingtakenover", Shoulders = "shoulders", Hands = "hands";

        /// <summary>The body parts with a smoothing of their own, and what each belonged to.</summary>
        internal static readonly (BasisBoneTrackedRole Role, string Group)[] Parts =
        {
            (BasisBoneTrackedRole.LeftShoulder, Shoulders), (BasisBoneTrackedRole.RightShoulder, Shoulders), (BasisBoneTrackedRole.Chest, "chest"),
            (BasisBoneTrackedRole.LeftLowerArm, "elbows"), (BasisBoneTrackedRole.RightLowerArm, "elbows"), (BasisBoneTrackedRole.Hips, "hips"),
            (BasisBoneTrackedRole.LeftLowerLeg, "knees"), (BasisBoneTrackedRole.RightLowerLeg, "knees"), (BasisBoneTrackedRole.LeftFoot, "feet"),
            (BasisBoneTrackedRole.RightFoot, "feet"), (BasisBoneTrackedRole.LeftToes, "feet"), (BasisBoneTrackedRole.RightToes, "feet"),
        };

        // The name of a value in the old settings and in the new ones.
        private static readonly (string Old, string New)[] Values =
        {
            ("fbiksmoothpreset", "preset"), ("fbiksmoothstrength", "amount"), ("fbiksmoothmincutoff", "mincutoff"), ("fbiksmoothbeta", "beta"), ("fbiksmoothposhz", "poshz"), ("fbiksmoothrothz", "rothz"),
        };
        private static readonly string[] ForAll =
        {
            "bodysmoothingprofile", "fbiksmoothingstrength", "fbikmincutoff", "fbikbeta", "fbikderivativecutoff", "fbikpositionsmoothinghz", "fbikrotationsmoothinghz", "trackersmoothingpreset", "trackersmoothingamount",
        };

        internal static void Apply(Reader read, Writer write)
        {
            for (int Index = 0; Index < Parts.Length; Index++)
            {
                BasisBoneTrackedRole role = Parts[Index].Role;
                if (read(BasisSettingsDefaults.SmoothingKey("preset", role), out _))
                {
                    continue;
                }
                BasisDeviceSmoothing taken = ForPart(read, Parts[Index].Group);
                if (taken.IsDefault)
                {
                    continue;
                }
                Write("amount", taken.Values.Amount);
                Write("mincutoff", taken.Values.MinCutoff);
                Write("beta", taken.Values.Beta);
                Write("derivativecutoff", taken.Values.DerivativeCutoff);
                Write("poshz", taken.Values.PositionHz);
                Write("rothz", taken.Values.RotationHz);
                write(BasisSettingsDefaults.SmoothingKey("preset", role), taken.Preset);

                void Write(string name, float value) => write(BasisSettingsDefaults.SmoothingKey(name, role), value.ToString(CultureInfo.InvariantCulture));
            }
            if (read(Elbow, out string elbow))
            {
                if (!read(LeftElbow, out _))
                {
                    write(LeftElbow, elbow);
                }
                if (!read(RightElbow, out _))
                {
                    write(RightElbow, elbow);
                }
            }
        }

        /// <summary>What a body part had: its own choice, else the profile of the body.</summary>
        private static BasisDeviceSmoothing ForPart(Reader read, string group)
        {
            if (group == Shoulders && !read("fbiksmoothpreset" + Shoulders, out _))
            {
                // Before they had settings of their own the shoulders went with the hands.
                group = Hands;
            }
            string preset = Text(read, PresetKey(group), BasisSmoothingProfiles.PresetAuto);
            if (BasisSmoothingProfiles.IsAuto(preset))
            {
                // The profile's Custom meant the shared values, which is what Standard stood for.
                preset = Text(read, "bodysmoothingprofile", BasisSmoothingProfiles.PresetAuto);
                preset = BasisSmoothingProfiles.IsCustom(preset) ? BasisSmoothingProfiles.PresetStandard : preset;
            }
            return Choice(read, preset, group, Number(read, "fbiksmoothingstrength", BasisSmoothingValues.Default.Amount));
        }

        /// <summary>What a device had. Null when nothing was set that counted for it.</summary>
        internal static BasisDeviceSmoothing ForDevice(Reader read, BasisTrackingHardware hardware, bool hand, string own)
        {
            if (read(Done, out _))
            {
                return null;
            }
            string preset = own ?? (hand ? Text(read, PresetKey(Hands), BasisSmoothingProfiles.PresetAuto) : Text(read, "trackersmoothingpreset", BasisSmoothingProfiles.PresetOff));
            if (!hand && BasisSmoothingProfiles.IsAuto(preset) && own == null)
            {
                // Auto went by the kind of tracker. Now it leaves the model of a tracker alone.
                preset = BasisSmoothingProfiles.PresetForHardware(hardware);
            }
            if (!hand && BasisSmoothingProfiles.IsOff(preset))
            {
                return null;
            }
            BasisDeviceSmoothing taken = Choice(read, preset, Hands, Number(read, "trackersmoothingamount", Number(read, "fbiksmoothingstrength", BasisSmoothingValues.Default.Amount)));
            return taken.IsDefault || (taken.Preset == own && taken.Values.IsDefault) ? null : taken;
        }

        private static BasisDeviceSmoothing Choice(Reader read, string preset, string group, float amount)
        {
            BasisSmoothingValues values = BasisSmoothingValues.Default;
            values.Amount = amount;
            if (preset == BasisSmoothingProfiles.PresetStandard)
            {
                preset = BasisSmoothingProfiles.PresetCustom;
                values.MinCutoff = Number(read, "fbikmincutoff", values.MinCutoff);
                values.Beta = Number(read, "fbikbeta", values.Beta);
                values.DerivativeCutoff = Number(read, "fbikderivativecutoff", values.DerivativeCutoff);
                values.PositionHz = Number(read, "fbikpositionsmoothinghz", values.PositionHz);
                values.RotationHz = Number(read, "fbikrotationsmoothinghz", values.RotationHz);
            }
            else if (BasisSmoothingProfiles.IsCustom(preset))
            {
                values.Amount = Number(read, "fbiksmoothstrength" + group, BasisSmoothingValues.Default.Amount);
                values.MinCutoff = Number(read, "fbiksmoothmincutoff" + group, values.MinCutoff);
                values.Beta = Number(read, "fbiksmoothbeta" + group, values.Beta);
                values.DerivativeCutoff = Number(read, "fbikderivativecutoff", values.DerivativeCutoff);
                values.PositionHz = Number(read, "fbiksmoothposhz" + group, values.PositionHz);
                values.RotationHz = Number(read, "fbiksmoothrothz" + group, values.RotationHz);
            }
            return new BasisDeviceSmoothing(preset, values);
        }

        private static string PresetKey(string group) => "fbiksmoothpreset" + group + (group == Shoulders ? string.Empty : "_v2");
        private static string Text(Reader read, string key, string otherwise) => read(key, out string value) && !string.IsNullOrEmpty(value) ? value : otherwise;
        private static float Number(Reader read, string key, float otherwise) => read(key, out string value) && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : otherwise;

        /// <summary>A device seen for the first time since: copies what counted for all of its kind.</summary>
        internal static void ForDevice(BasisInput device)
        {
            BasisDeviceOverrides.TakeOver(device.OverrideKey, own => ForDevice(BasisSettingsSystem.TryLoadString, device.TrackingHardware, device.IsHandDevice, own));
        }

        /// <summary>
        /// A device could have a choice for the body part it drives. The part gets it as soon as the device drives one, unless the
        /// player set something for that part in the meantime.
        /// </summary>
        internal static void ForPart(string deviceKey, BasisBoneTrackedRole role)
        {
            if (!BasisSettingsDefaults.TryGetBodySmoothing(role, out BasisSettingsDefaults.BodySmoothingBindings part) || !BasisDeviceOverrides.TakeBodySmoothing(deviceKey, out string preset) || BasisSettingsSystem.TryLoadString(Done, out _))
            {
                return;
            }
            BasisDeviceSmoothing had = ForPart(BasisSettingsSystem.TryLoadString, Array.Find(Parts, known => known.Role == role).Group);
            if (part.Preset.RawValue == had.Preset && part.Amount.RawValue == had.Values.Amount)
            {
                part.Preset.SetValue(preset);
                part.Amount.SetValue(Number(BasisSettingsSystem.TryLoadString, "fbiksmoothingstrength", BasisSmoothingValues.Default.Amount));
            }
        }

        /// <summary>After a reset nothing old comes back with the next device.</summary>
        internal static void Forget() => BasisSettingsSystem.SaveStringQuiet(Done, "true");

        /// <summary>Where an old setting is now: the key of the left side's, empty for one that counted for everything, null for any other setting.</summary>
        internal static string NowAt(string key)
        {
            if (key == Elbow)
            {
                return LeftElbow;
            }
            if (Array.IndexOf(ForAll, key) >= 0)
            {
                return string.Empty;
            }
            for (int Index = 0; Index < Values.Length; Index++)
            {
                if (key.StartsWith(Values[Index].Old, StringComparison.Ordinal))
                {
                    string group = key.Substring(Values[Index].Old.Length).Replace("_v2", string.Empty);
                    int part = Array.FindIndex(Parts, known => known.Group == group);
                    return part >= 0 ? BasisSettingsDefaults.SmoothingKey(Values[Index].New, Parts[part].Role) : string.Empty;
                }
            }
            return null;
        }
    }
}
