using System;
using System.Collections.Generic;

namespace Basis.Scripts.Drivers
{
    public enum BasisContentScriptKind { World, Prop, Avatar }

    // What each loaded content's scripts cost a frame. Copies of one prop or avatar count together.
    public sealed class BasisContentScriptTimes
    {
        public const int ShortCount = 5;
        public const float ShortMinimumMs = 0.05f;

        public sealed class Entry
        {
            public BasisContentScriptKind Kind;
            public string Name;
            public int Copies;
            public float SmoothedMs;
            internal double FrameMs;
        }

        private readonly Dictionary<(BasisContentScriptKind, string), Entry> entries = new Dictionary<(BasisContentScriptKind, string), Entry>();
        private readonly List<(BasisContentScriptKind, string)> gone = new List<(BasisContentScriptKind, string)>();

        public int Count => entries.Count;

        public void BeginFrame()
        {
            foreach (Entry entry in entries.Values)
            {
                entry.Copies = 0;
                entry.FrameMs = 0d;
            }
        }

        public void Add(BasisContentScriptKind kind, string name, double ms)
        {
            if (!entries.TryGetValue((kind, name), out Entry entry))
            {
                entry = new Entry { Kind = kind, Name = name };
                entries.Add((kind, name), entry);
            }
            entry.Copies++;
            entry.FrameMs += ms;
        }

        public void EndFrame(float smoothing)
        {
            gone.Clear();
            foreach (KeyValuePair<(BasisContentScriptKind, string), Entry> pair in entries)
            {
                if (pair.Value.Copies == 0)
                {
                    gone.Add(pair.Key);
                }
                else
                {
                    pair.Value.SmoothedMs += ((float)pair.Value.FrameMs - pair.Value.SmoothedMs) * smoothing;
                }
            }
            for (int i = 0; i < gone.Count; i++)
            {
                entries.Remove(gone[i]);
            }
        }

        public void Clear() => entries.Clear();

        public void Costliest(bool all, List<Entry> into)
        {
            into.Clear();
            foreach (Entry entry in entries.Values)
            {
                if (all || entry.SmoothedMs >= ShortMinimumMs)
                {
                    into.Add(entry);
                }
            }
            into.Sort(ByCost);
            if (!all && into.Count > ShortCount)
            {
                into.RemoveRange(ShortCount, into.Count - ShortCount);
            }
        }

        private static int ByCost(Entry a, Entry b)
        {
            int compare = b.SmoothedMs.CompareTo(a.SmoothedMs);
            return compare != 0 ? compare : string.CompareOrdinal(a.Name, b.Name);
        }
    }
}
