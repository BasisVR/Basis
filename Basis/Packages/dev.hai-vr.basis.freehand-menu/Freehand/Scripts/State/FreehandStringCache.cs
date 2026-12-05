using System;
using System.Collections.Generic;

namespace HVR.Freehand.Internal
{
    // The menu builds the text of every shown item every frame, mostly from the same parts (a translation and an icon, a radio mark and a choice, a value and the
    // sub-menu arrow). Joining them with + would make a new string each frame for the garbage collector. Here a join of the same parts is made once and found again
    // afterwards, and numbers get their text once. The result is always the same text as the + join (the parts are compared by value).
    internal sealed class FreehandStringCache
    {
        private const int MaxJoins = 1024;   // then everything is forgotten once (e.g. after dragging a slider through many values); the menu shows far fewer at a time
        private const int MaxInt = 1000;     // the numbers 0..MaxInt keep their text

        private readonly Dictionary<Parts, string> _joins = new Dictionary<Parts, string>(256);
        private readonly string[] _ints = new string[MaxInt + 1];
        private readonly string[] _percents = new string[MaxInt + 1];

        internal string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(b)) return a ?? "";
            if (string.IsNullOrEmpty(a)) return b;
            return Find(new Parts(a, b, null));
        }

        internal string Join(string a, string b, string c)
        {
            if (string.IsNullOrEmpty(c)) return Join(a, b);
            if (string.IsNullOrEmpty(a)) return Join(b, c);
            if (string.IsNullOrEmpty(b)) return Join(a, c);
            return Find(new Parts(a, b, c));
        }

        internal string Int(int v)
        {
            if (v < 0 || v > MaxInt) return v.ToString();
            return _ints[v] ?? (_ints[v] = v.ToString());
        }

        // "50%"
        internal string Percent(int v)
        {
            if (v < 0 || v > MaxInt) return v + "%";
            return _percents[v] ?? (_percents[v] = v + "%");
        }

        private string Find(Parts p)
        {
            if (_joins.TryGetValue(p, out string s)) return s;
            if (_joins.Count >= MaxJoins) _joins.Clear();
            s = p.C == null ? string.Concat(p.A, p.B) : string.Concat(p.A, p.B, p.C);
            _joins[p] = s;
            return s;
        }

        private readonly struct Parts : IEquatable<Parts>
        {
            internal readonly string A, B, C;
            internal Parts(string a, string b, string c) { A = a; B = b; C = c; }
            public bool Equals(Parts o) { return string.Equals(A, o.A) && string.Equals(B, o.B) && string.Equals(C, o.C); }
            public override bool Equals(object o) { return o is Parts p && Equals(p); }
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = A.GetHashCode();
                    hash = hash * 31 + B.GetHashCode();
                    return C == null ? hash : hash * 31 + C.GetHashCode();
                }
            }
        }
    }
}
