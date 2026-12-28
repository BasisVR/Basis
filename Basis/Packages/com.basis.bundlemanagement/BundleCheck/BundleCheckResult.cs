using System.Collections.Generic;
using System.Text;

namespace Basis.BundleCheck
{
    public enum BundleVerdict
    {
        /// <summary>Nothing to do: the same contents and checksum, and the same bytes unless <see cref="BundleCheckResult.Converted"/>.</summary>
        Clean,
        Rewritten,
        /// <summary>It must not be loaded; <see cref="BundleCheckResult.Bytes"/> is null.</summary>
        Refused,
    }

    public enum BundleFinding
    {
        ComponentRemoved,
        ComponentReported,
        AssetScriptRemoved,
        AssetScriptReported,
        UnknownObjectRemoved,
        UnknownObjectReported,
        MissingScriptRemoved,
        MissingScriptReported,
        /// <summary>A script that lies in the resources of the engine; its name is not known here.</summary>
        BuiltInScriptReported,
        /// <summary>An entry in an object's component list whose target does not name that object as its own.</summary>
        UnattachedComponentRemoved,
        EventCallRemoved,
        EventCallReported,
        AnimationEventRemoved,
        AnimationEventReported,
        FileReferenceCut,
        DataPathCut,
        TextPathCut,
        ManagedReferenceRemoved,
        ManagedReferenceReported,
        LayoutHashReported,
        /// <summary>A type whose recorded hash was not that of its type tree.</summary>
        LayoutHashCorrected,
        /// <summary>A script type that named two places for its managed references, of which only the one at the end holds them.</summary>
        ReferenceMarkCleared,
        /// <summary>A text argument of an event call that leads out of the content, for a method that opens addresses.</summary>
        EventTextCut,
        /// <summary>The type name an event call carries for the time its target is gone, where it is not that of the target.</summary>
        EventTargetNameCleared,
        /// <summary>A text field of a class that opens files, which this version of the check does not know.</summary>
        UnknownTextFieldReported,
        Count,
    }

    public sealed class BundleCheckResult
    {
        private const int MaxNames = 64;
        private readonly int[] counts = new int[(int)BundleFinding.Count];

        public BundleVerdict Verdict { get; internal set; }
        public byte[] Bytes { get; internal set; }
        /// <summary>How many of <see cref="Bytes"/> are the bundle; what follows means nothing.</summary>
        public int Length { get; internal set; }
        /// <summary>The checksum <see cref="Bytes"/> must have when loaded: 0 only when none was given.</summary>
        public uint Crc { get; internal set; }
        /// <summary>Why the bundle was refused.</summary>
        public string Reason { get; internal set; }
        /// <summary>
        /// For a refused bundle: another copy of it may be good. False when the data is what the checksum was recorded for, or
        /// when the reason lies elsewhere.
        /// </summary>
        public bool AnotherCopyMayHelp { get; internal set; }
        /// <summary>The largest part used of the work this bundle may cause, from 0 to 1.</summary>
        public double WorkUsed { get; internal set; }
        /// <summary>Which engine version, platform number and file format the bundle states, in that order.</summary>
        public string BuiltWith { get; internal set; }
        /// <summary>LZMA blocks came out as LZ4 blocks, which spares the engine the unpacking.</summary>
        public bool Converted { get; internal set; }
        /// <summary>Unpacked bytes held at once, at most, apart from the input and the output.</summary>
        public long PeakWorkingBytes { get; internal set; }
        /// <summary>Type names behind the findings, each once, with what was found.</summary>
        public readonly SortedSet<string> TypeNames = new SortedSet<string>(System.StringComparer.Ordinal);

        public int this[BundleFinding finding] => counts[(int)finding];

        internal void Add(BundleFinding finding, string typeName = null, int count = 1)
        {
            counts[(int)finding] += count;
            if (typeName != null && TypeNames.Count < MaxNames)
            {
                TypeNames.Add(finding + ": " + (typeName.Length > 200 ? typeName.Substring(0, 200) : typeName));
            }
        }

        /// <summary>Kinds and counts, without any name from the content.</summary>
        public string Summary()
        {
            StringBuilder text = new StringBuilder(Verdict.ToString());
            if (Reason != null)
            {
                text.Append(": ").Append(Reason);
            }
            if (BuiltWith != null)
            {
                text.Append(", built with ").Append(BuiltWith);
            }
            for (int index = 0; index < counts.Length; index++)
            {
                if (counts[index] > 0)
                {
                    text.Append(", ").Append((BundleFinding)index).Append(' ').Append(counts[index]);
                }
            }
            return text.ToString();
        }
    }
}
