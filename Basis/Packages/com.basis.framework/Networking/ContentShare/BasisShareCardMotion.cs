using UnityEngine;

/// <summary>How a share card appears, waits and leaves, each as a plain function of time.</summary>
public static class BasisShareCardMotion
{
    public enum Spawn { Pop, Stretch, Flip, Bubble, Drop, Gather, PopUp }
    public enum Despawn { Poof, Shrink, Zip, Bubble, Crumble, Twinkle, Inhale }
    public enum Idle { Moments, Calm, Bouncy, Orbit, Curious, Pulse }

    public const float Wide = 0.48f, Tall = 0.62f, Corner = 0.042f, SpawnSeconds = 1.25f, DespawnSeconds = 1.1f;
    private const float WaveReach = 0.13f, Bob = 0.011f, SlowBob = 0.005f;
    /// <summary>How far a waiting card reaches from its middle. The wave of Pulse goes the farthest, as rounded as the card.</summary>
    public const float ReachesDown = Tall * 0.5f - Corner + WaveReach + Bob + SlowBob, ReachesAside = Wide * 0.5f - Corner + WaveReach;

    public struct Pose
    {
        public Vector3 At, Turn, Size;
        public Vector2 Open;
        public float Flash, Shine, Window, Icon, Letters;
        public Vector4 Move, From, Ring, Lift, Bubble;
        public Set Shapes;
        public static Pose Rest => new Pose { Size = Vector3.one, Open = Vector2.one, Window = 1f, Icon = 1f, Letters = 1f };
    }

    // Which little shapes are thrown. Each is one mesh.
    public enum Set { Burst, Fine, Skim, Beads, Three, Crumbs }
    private enum Bits { Thrown, Winding, Trail, Crumbs, Dust, Orbit, Splash, Twinkle }

    private static float Part(float t, float from, float to) => Mathf.Clamp01((t - from) / (to - from));
    private static float Smooth(float x) => x * x * (3f - 2f * x);
    private static float Out(float x) => 1f - (1f - x) * (1f - x) * (1f - x);
    private static float Pulled(float x) => x * x * (2.7f * x - 1.7f);
    private static float Popped(float x) => 1f - Pulled(1f - x);
    private static float Bump(float t, float from, float to) => Mathf.Sin(Mathf.PI * Part(t, from, to));
    private static float Spring(float t, float beats = 3.4f, float calm = 11f) => t <= 0f ? 0f : 1f - Mathf.Exp(-calm * t) * Mathf.Cos(2f * Mathf.PI * beats * t);
    private static float Ringing(float t, float beats, float calm) => t <= 0f ? 0f : Mathf.Exp(-calm * t) * Mathf.Sin(2f * Mathf.PI * beats * t);
    private static Vector3 Both(float x, float y) => new Vector3(x, y, x);
    private static Vector3 Evenly(float s) => new Vector3(s, s, s);

    private static void Contents(ref Pose p, float t)
    {
        p.Window = Mathf.Max(Spring(t, 3.2f, 13f), 0f);
        p.Icon = Mathf.Max(Spring(t - 0.07f, 3.2f, 12f), 0f);
        p.Letters = Part(t, 0.09f, 0.50f);
    }

    private static void Throw(ref Pose p, Bits kind, float t, float size, float last, Vector4 from, Set shapes, float height = 0f)
    {
        if (t <= 0f || t >= last) return;
        p.Move = new Vector4((float)kind, t, size, last);
        p.From = from;
        p.Shapes = shapes;
        p.Lift.y = height;
    }

    // Runs outwards and gets thinner until it is gone.
    private static void Ring(ref Pose p, float t, float open, float from, float to, float width, float last, float height = 0f)
    {
        if (t <= 0f || t >= last) return;
        float u = Out(t / last);
        p.Ring = new Vector4(open, open, Mathf.Lerp(from, to, u), width * Mathf.Pow(1f - t / last, 1.4f));
        p.Lift.x = height;
    }

    // Stands on its lower edge while it is squeezed.
    private static void OnItsEdge(ref Pose p) => p.At.y -= (1f - p.Size.y) * Tall * 0.5f;

    // The same share gets the same picks for everyone, without sending anything.
    private static int Pick(int share, int what, int count)
    {
        unchecked
        {
            uint h = (uint)share * 0x9E3779B1u ^ (uint)what * 0x85EBCA6Bu;
            h = (h ^ h >> 15) * 0x2C1B3C6Du;
            h = (h ^ h >> 12) * 0x297A2D39u;
            return (int)((h ^ h >> 15) % (uint)count);
        }
    }

    /// <summary>A number for a share that is the same on every machine.</summary>
    public static int ShareOf(string id)
    {
        unchecked
        {
            uint h = 2166136261u;
            for (int i = 0; id != null && i < id.Length; i++) h = (h ^ id[i]) * 16777619u;
            return (int)h;
        }
    }

    public static Spawn SpawnOf(int share) => (Spawn)Pick(share, -1, 7);
    public static Despawn DespawnOf(int share) => (Despawn)Pick(share, -2, 7);

    // All six in a random order, then all six in another, and never one twice in a row.
    public static Idle IdleOf(int share, int turn)
    {
        int round = turn / 6, order = Order(share, round);
        if (round > 0 && (order & 15) == (Order(share, round - 1) >> 20 & 15)) order = order & ~255 | (order & 15) << 4 | order >> 4 & 15;
        return (Idle)(order >> turn % 6 * 4 & 15);
    }

    private static int Order(int share, int round)
    {
        int order = 0x543210;
        for (int k = 5; k > 1; k--) order = Swapped(order, k, Pick(share, round * 8 + k, k + 1));
        return Swapped(order, 1, Pick(share, round * 8 + 1, 2));
    }

    private static int Swapped(int order, int a, int b)
    {
        int both = (order >> a * 4 ^ order >> b * 4) & 15;
        return a == b ? order : order ^ both << a * 4 ^ both << b * 4;
    }

    public const float IdleSeconds = 7f, IdleBlend = 0.7f;

    // Time: since the share is there. One idle hands over to the next. Calmed goes to 1 while someone looks at the card.
    public static Pose Rotate(int share, float time, float seed, float calmed = 0f)
    {
        int turn = Mathf.Max((int)(time / IdleSeconds), 0);
        float since = time - turn * IdleSeconds, s = time + seed * 7.3f, over = Smooth(Mathf.Clamp01(since / IdleBlend));
        Pose next = Moment(share, turn, since, s, calmed);
        return turn == 0 || over >= 1f ? next : Blend(Moment(share, turn - 1, since + IdleSeconds, s, calmed), next, over);
    }

    private static Pose Moment(int share, int turn, float since, float s, float calmed)
    {
        Idle kind = IdleOf(share, turn);
        // Nothing happens during the handover. Moments does one of its three things.
        float t = Mathf.Max(since - IdleBlend, 0f) + (kind == Idle.Moments ? 5.5f * Pick(share, 1000 + turn, 3) : 0f);
        return Idling(kind, s, t, calmed);
    }

    private static Pose Blend(Pose a, Pose b, float u)
    {
        Pose p = b;
        p.At = Vector3.Lerp(a.At, b.At, u);
        p.Turn = Vector3.Lerp(a.Turn, b.Turn, u);
        p.Size = Vector3.Lerp(a.Size, b.Size, u);
        p.Shine = Mathf.Max(a.Shine, b.Shine);
        Extras(ref p, a, 1f - u, b, u);
        return p;
    }

    // Only one of the two ever has shapes or a ring at the same time, as nothing starts during a handover.
    private static void Extras(ref Pose p, Pose a, float ofA, Pose b, float ofB)
    {
        Pose shapes = a.Move.z > 0f ? a : b, ring = a.Ring.w > 0f ? a : b;
        p.Move = shapes.Move;
        p.From = shapes.From;
        p.Shapes = shapes.Shapes;
        p.Ring = ring.Ring;
        p.Lift = new Vector4(ring.Lift.x, shapes.Lift.y, 0f, 0f);
        p.Move.z *= a.Move.z > 0f ? ofA : ofB;
        p.Ring.w *= a.Ring.w > 0f ? ofA : ofB;
    }

    // Lays waiting over a way to appear or to leave.
    public static Pose Over(Pose p, Pose rest, float much)
    {
        p.At += rest.At * much;
        p.Turn += rest.Turn * much;
        p.Size = Vector3.Scale(p.Size, Vector3.Lerp(Vector3.one, rest.Size, much));
        if (p.Shine <= 0f) p.Shine = rest.Shine;
        Extras(ref p, p, 1f, rest, much);
        return p;
    }

    public static Pose Appear(Spawn kind, float t)
    {
        Pose p = Pose.Rest;
        switch (kind)
        {
            // A dot squashes down, then springs open.
            case Spawn.Pop:
            {
                float go = t - 0.21f, squash = Bump(t, 0.09f, 0.21f) * 0.38f, dot = Popped(Part(t, 0f, 0.11f)) * Mathf.Lerp(1.9f, 1f, Part(go, 0f, 0.10f));
                p.Size = Both(dot * (1f + squash), dot * (1f - squash));
                p.Open = new Vector2(Mathf.Max(Spring(go), 0f), Mathf.Max(Spring(go - 0.035f), 0f));
                p.At.y = -0.05f * squash + 0.16f * Ringing(go, 1.5f, 7f) - 0.06f * (1f - Out(Part(t, 0f, 0.1f)));
                p.Turn.z = 11f * Ringing(go, 2.4f, 7f);
                p.Flash = 1f - Smooth(Part(go, 0.06f, 0.20f));
                Contents(ref p, go - 0.09f);
                Ring(ref p, go - 0.04f, Mathf.Clamp01(p.Open.y), 0.02f, 0.21f, 0.045f, 0.42f);
                Throw(ref p, Bits.Thrown, go - 0.05f, 0.040f, 0.85f, new Vector4(0.15f, 0.20f, 2.3f, 0.75f), Set.Burst);
                break;
            }
            // A dot runs out into a bar, and the bar opens up.
            case Spawn.Stretch:
            {
                float go = t - 0.10f;
                p.Size = Evenly(Popped(Part(t, 0f, 0.12f)) * Mathf.Lerp(1.25f, 1f, Part(go, 0.16f, 0.30f)));
                p.Open = new Vector2(Mathf.Max(Spring(go, 2.9f, 13f), 0f), Mathf.Max(Spring(go - 0.17f, 2.9f, 12f), 0f));
                p.Flash = 1f - Smooth(Part(go, 0.19f, 0.34f));
                Contents(ref p, go - 0.25f);
                p.Shine = Part(go, 0.34f, 0.85f) % 1f;
                Ring(ref p, go - 0.24f, Mathf.Clamp01(p.Open.y), 0.03f, 0.13f, 0.018f, 0.45f);
                break;
            }
            // Dealt from below, turning twice.
            case Spawn.Flip:
            {
                float up = Part(t, 0f, 0.44f), land = t - 0.42f, ring = Ringing(land, 2.6f, 8f);
                p.At.y = Mathf.Lerp(-0.62f, 0f, 1f - Mathf.Pow(1f - up, 2.6f)) + 0.12f * Bump(t, 0.10f, 0.52f);
                p.Turn = new Vector3(-9f * ring, 720f * (1f - Mathf.Pow(1f - Part(t, 0f, 0.56f), 2.2f)) - 720f, 14f * (1f - Out(Part(t, 0.1f, 0.5f))));
                float stretch = 0.22f * Bump(t, 0f, 0.34f), size = Popped(Part(t, 0f, 0.30f));
                p.Size = Both(size * (1f - stretch * 0.6f + 0.13f * ring), size * (1f + stretch - 0.16f * ring));
                p.Letters = Part(t, 0.34f, 0.72f);
                p.Shine = Part(t, 0.52f, 0.98f) % 1f;
                Throw(ref p, Bits.Thrown, land, 0.048f, 0.62f, new Vector4(0.22f, 0.28f, 1.3f, -0.15f), Set.Fine);
                break;
            }
            // Blown up inside a bubble that pops.
            case Spawn.Bubble:
            {
                const float pop = 0.52f;
                float go = t - pop, blown = Spring(t, 1.5f, 5f);
                float size = go < 0f ? 0.34f * Popped(Part(t, 0.06f, 0.34f)) : Mathf.LerpUnclamped(0.34f, 1f, Spring(go, 3.1f, 9f));
                p.Size = Evenly(size);
                p.At.y = 0.03f * Mathf.Sin(t * 7f) * (1f - Part(go, 0f, 0.3f)) - 0.10f * (1f - Out(Part(t, 0f, 0.4f)));
                p.Turn = new Vector3(0f, -28f * Mathf.Sin(t * 5f) * (1f - Smooth(Part(go, 0f, 0.35f))), 9f * Mathf.Sin(t * 8f) * (1f - Smooth(Part(go, 0f, 0.35f))) + 7f * Ringing(go, 2.6f, 7f));
                if (go < 0.06f) p.Bubble = new Vector4(0.30f * blown * (1f + 0.14f * Part(go, -0.06f, 0.06f)), 1f, Part(go, 0f, 0.06f) * 1.01f, p.At.y);
                p.Shine = Part(go, 0.14f, 0.60f) % 1f;
                Ring(ref p, go, 0f, 0.28f, 0.47f, 0.022f, 0.34f);
                Throw(ref p, Bits.Splash, go, 0.046f, 0.75f, new Vector4(0.28f, 0f, 1.5f, 2.2f), Set.Beads);
                break;
            }
            // Falls, lands on its edge and jiggles.
            case Spawn.Drop:
            {
                const float hit = 0.25f;
                float go = t - hit, fall = Part(t, 0f, hit), jiggle = Ringing(go, 3.0f, 7.5f), hop = Bump(t, hit + 0.10f, hit + 0.38f);
                p.At.y = 0.62f * (1f - fall * fall) + 0.075f * hop;
                float appear = Popped(Part(t, 0f, 0.12f)), stretch = 0.24f * fall * (go < 0f ? 1f : 0f);
                p.Size = Both(appear * (1f - stretch * 0.7f + 0.27f * jiggle), appear * (1f + stretch - 0.36f * jiggle));
                p.Turn.z = 7f * Ringing(go - 0.05f, 2.0f, 6f);
                OnItsEdge(ref p);
                p.Letters = Part(t, 0.22f, 0.62f);
                Throw(ref p, Bits.Dust, go, 0.044f, 0.62f, new Vector4(0.20f, -Tall * 0.5f, 1.1f, 0f), Set.Skim);
                break;
            }
            // Little shapes wind in, and the card springs out of the middle.
            case Spawn.Gather:
            {
                const float full = 0.44f;
                float go = t - full, dot = Popped(Part(t, 0.16f, 0.32f)) * Mathf.Lerp(1.1f, 2.1f, Part(t, 0.2f, full)) * (1f + 0.08f * Mathf.Sin(t * 60f) * Part(t, 0.25f, full));
                p.Size = Evenly(go < 0f ? dot : Mathf.Lerp(2.1f, 1f, Part(go, 0f, 0.10f)));
                float open = Mathf.Max(Spring(go, 3.2f, 11f), 0f);
                p.Open = new Vector2(open, open);
                p.Turn.z = 11f * Ringing(go, 2.2f, 7f);
                p.Flash = 1f - Smooth(Part(go, 0.06f, 0.22f));
                Contents(ref p, go - 0.09f);
                if (go < 0f) Throw(ref p, Bits.Winding, t, 0.036f, full, new Vector4(0.48f, 0.48f, 0f, 0f), Set.Burst);
                else Throw(ref p, Bits.Thrown, go, 0.034f, 0.55f, new Vector4(0.17f, 0.23f, 1.6f, 0f), Set.Burst);
                Ring(ref p, go - 0.03f, Mathf.Clamp01(open), 0.02f, 0.20f, 0.036f, 0.42f);
                break;
            }
            // Folds up from lying flat, like a page of a pop-up book.
            case Spawn.PopUp:
            {
                float go = t - 0.12f, flat = Popped(Part(t, 0f, 0.16f));
                float tip = 88f * (1f - Spring(go, 2.1f, 6.5f));
                p.Size = Evenly(Mathf.Lerp(0.55f, 1f, Out(Part(t, 0f, 0.3f))) * flat);
                p.Turn.x = tip;
                p.At = new Vector3(0f, -Tall * 0.5f, 0f) + Quaternion.Euler(tip, 0f, 0f) * new Vector3(0f, Tall * 0.5f * p.Size.y, 0f);
                Contents(ref p, go - 0.12f);
                Throw(ref p, Bits.Thrown, go - 0.06f, 0.040f, 0.80f, new Vector4(0.14f, 0.14f, 2.0f, 0.9f), Set.Fine, 0.04f);
                break;
            }
        }
        return p;
    }

    public static Pose Leave(Despawn kind, float t)
    {
        Pose p = Pose.Rest;
        switch (kind)
        {
            // A breath in, a squeeze, and a soft pop.
            case Despawn.Poof:
            {
                float breath = Bump(t, 0f, 0.14f), shut = Pulled(Part(t, 0.09f, 0.25f)), go = t - 0.245f;
                Empty(ref p, t, 0.05f);
                p.Open = Vector2.one * (1f + 0.07f * breath - Mathf.Max(shut, -0.06f));
                p.Flash = Smooth(Part(t, 0.10f, 0.19f));
                float dot = Mathf.Lerp(1f, 1.9f, Part(t, 0.20f, 0.245f)) * (1f - Part(go, 0f, 0.05f));
                p.Size = Evenly(dot * (1f + 0.03f * breath));
                p.Turn.z = -8f * shut;
                Ring(ref p, go, 0f, 0.06f, 0.30f, 0.055f, 0.38f);
                Throw(ref p, Bits.Thrown, go, 0.037f, 0.78f, new Vector4(0.05f, 0.05f, 2.1f, -0.55f), Set.Burst);
                break;
            }
            // Folds to a bar, then to a dot, and blinks out.
            case Despawn.Shrink:
            {
                Empty(ref p, t, 0f);
                p.Open = new Vector2(1f - Mathf.Max(Pulled(Part(t, 0.15f, 0.29f)), -0.05f), 1f - Mathf.Max(Pulled(Part(t, 0.04f, 0.20f)), -0.05f));
                p.Flash = Smooth(Part(t, 0.08f, 0.18f));
                float go = t - 0.29f;
                p.Size = Evenly(Mathf.Lerp(1f, 1.25f, Part(t, 0.12f, 0.22f)) * (1f - Pulled(Part(go, 0f, 0.10f))));
                Ring(ref p, go - 0.06f, 0f, 0.03f, 0.13f, 0.016f, 0.28f);
                break;
            }
            // Ducks, then shoots up.
            case Despawn.Zip:
            {
                float duck = Bump(t, 0f, 0.20f), up = Part(t, 0.13f, 0.34f), rush = up * up;
                p.Size = Both((1f + 0.20f * duck) * (1f - 0.72f * rush), (1f - 0.24f * duck) * (1f + 0.75f * rush) * (1f - Part(t, 0.28f, 0.34f)));
                OnItsEdge(ref p);
                p.At.y += 1.15f * rush - 0.03f * duck;
                p.Flash = 0.8f * up;
                Throw(ref p, Bits.Trail, t - 0.17f, 0.038f, 0.72f, new Vector4(0.34f, 1.05f, 0f, 0.1f), Set.Burst, -0.10f);
                break;
            }
            // Caught in a bubble that floats up and pops.
            case Despawn.Bubble:
            {
                const float pop = 0.60f;
                float go = t - pop, caught = Smooth(Part(t, 0.02f, 0.26f));
                p.Size = Evenly(Mathf.Lerp(1f, 0.34f, caught) * (1f - Part(go, -0.02f, 0.04f)));
                p.At.y = 0.20f * Smooth(Part(t, 0.16f, pop));
                p.Turn = new Vector3(0f, 32f * Mathf.Sin((t - 0.02f) * 6f) * caught, 10f * Mathf.Sin(t * 9f) * caught);
                if (go < 0.06f) p.Bubble = new Vector4(Mathf.Lerp(0.52f, 0.29f, Popped(Part(t, 0f, 0.28f))) * Popped(Part(t, 0f, 0.10f)) * (1f + 0.14f * Part(go, -0.05f, 0.06f)), 1f, Part(go, 0f, 0.06f) * 1.01f, p.At.y);
                Ring(ref p, go, 0f, 0.28f, 0.44f, 0.020f, 0.30f, 0.20f);
                Throw(ref p, Bits.Splash, go, 0.046f, 0.48f, new Vector4(0.27f, 0f, 1.3f, 2.0f), Set.Beads, 0.20f);
                break;
            }
            // Falls into little tiles that drift up.
            case Despawn.Crumble:
            {
                float go = t - 0.10f;
                p.Flash = 0.75f * Smooth(Part(t, 0f, 0.09f));
                p.Size = Evenly(1f + 0.04f * Bump(t, 0f, 0.14f));
                p.Letters = 1f - Part(t, 0f, 0.09f);
                if (go >= 0f) p.Size = Vector3.zero;
                Throw(ref p, Bits.Crumbs, go, 0.0305f, 0.62f, Vector4.zero, Set.Crumbs);
                p.Move.w = Mathf.Min(p.Move.w, 0.5f);
                break;
            }
            // Spins itself small and ends in a twinkle.
            case Despawn.Twinkle:
            {
                float wind = Bump(t, 0f, 0.16f), away = Part(t, 0.08f, 0.38f), spin = away * away, size = 1f - Pulled(away);
                p.Turn = new Vector3(0f, -24f * wind + 900f * spin, 6f * wind);
                p.Size = Evenly(Mathf.Max(size, 0f));
                p.At.y = 0.07f * Smooth(away);
                p.Flash = Smooth(Part(t, 0.24f, 0.36f));
                p.Letters = 1f - Part(t, 0.10f, 0.30f);
                Throw(ref p, Bits.Twinkle, t - 0.335f, 0.045f, 0.46f, new Vector4(0f, 0f, 1.0f, 0f), Set.Fine, 0.07f);
                break;
            }
            // Pulls everything around it in, and is gone.
            case Despawn.Inhale:
            {
                float shut = Part(t, 0.14f, 0.34f), go = t - 0.34f;
                Empty(ref p, t, 0.10f);
                p.Open = Vector2.one * (1f + 0.10f * Bump(t, 0f, 0.20f) - Smooth(shut));
                p.Turn.z = 160f * shut * shut * shut;
                p.Flash = Smooth(Part(t, 0.14f, 0.26f));
                p.Size = Evenly(Mathf.Lerp(1f, 1.7f, shut) * (1f - Pulled(Part(go, 0f, 0.11f))));
                float ring = Part(t, 0.02f, 0.30f);
                if (ring > 0f && ring < 1f) p.Ring = new Vector4(1f - shut, 1f - shut, Mathf.Lerp(0.26f, 0.05f, ring * ring), 0.022f * Mathf.Sin(Mathf.PI * ring));
                Throw(ref p, Bits.Winding, t, 0.034f, 0.38f, new Vector4(0.46f, 0.50f, 0f, 0f), Set.Burst);
                break;
            }
        }
        return p;
    }

    private static void Empty(ref Pose p, float t, float from)
    {
        p.Letters = 1f - Part(t, from, from + 0.10f);
        p.Icon = 1f - Pulled(Part(t, from + 0.01f, from + 0.11f));
        p.Window = 1f - Pulled(Part(t, from + 0.03f, from + 0.14f));
    }

    // Floats keeps going through every idle. S is the idle's own time.
    private static Pose Idling(Idle kind, float floats, float s, float calmed)
    {
        Pose p = Pose.Rest;
        float lively = 1f - 0.65f * calmed;
        // Three slow waves that never line up, so it does not look like a loop.
        p.At.y = Bob * Mathf.Sin(floats * 1.5f) + SlowBob * Mathf.Sin(floats * 0.83f + 1f);
        p.Turn = new Vector3(2.2f * Mathf.Sin(floats * 0.97f + 2f), 11f * Mathf.Sin(floats * 0.71f), 1.6f * Mathf.Sin(floats * 1.13f)) * lively;
        switch (kind)
        {
            case Idle.Moments:
            {
                const float every = 5.5f;
                float turn = Mathf.Floor(s / every), t = s - turn * every - 1.5f;
                int pick = (int)Mathf.Repeat(turn, 3f);
                if (pick == 0)
                {
                    float duck = Bump(t, 0f, 0.20f), hop = Bump(t, 0.16f, 0.56f), land = Ringing(t - 0.54f, 2.8f, 8f);
                    p.Size = Both(1f + 0.07f * duck - 0.035f * hop + 0.06f * land, 1f - 0.10f * duck + 0.05f * hop - 0.08f * land);
                    OnItsEdge(ref p);
                    p.At.y += 0.075f * hop;
                }
                else if (pick == 1) p.Turn.z += 11f * Mathf.Sin(t * 19f) * Bump(t, 0f, 0.75f);
                else p.Size = Evenly(1f + 0.045f * Bump(t, 0f, 0.7f));
                p.Shine = Part(t, 0.12f, 0.85f) % 1f;
                break;
            }
            case Idle.Calm:
                p.Shine = Part(Mathf.Repeat(s, 9f), 0f, 1.3f) % 1f;
                break;
            case Idle.Bouncy:
            {
                float beat = Mathf.Repeat(s / 0.95f, 1f), air = Mathf.Sin(Mathf.PI * Part(beat, 0.16f, 0.92f)), press = Mathf.Cos(Mathf.PI * Mathf.Clamp(Mathf.Repeat(beat + 0.42f, 1f) - 0.5f, -0.24f, 0.24f) / 0.48f);
                p.At.y = 0.055f * air - 0.01f;
                p.Size = Both(1f + 0.055f * press - 0.02f * air, 1f - 0.08f * press + 0.03f * air);
                OnItsEdge(ref p);
                p.Turn.z = 4.5f * Mathf.Sin(Mathf.PI * s / 0.95f) * lively;
                break;
            }
            case Idle.Orbit:
                p.Move = new Vector4((float)Bits.Orbit, 1f, 0.034f, 1f);
                p.Shapes = Set.Three;
                break;
            case Idle.Curious:
            {
                // Looks one way, the other, then tilts its head.
                float t = Mathf.Repeat(s, 7f);
                float look = Glance(t, 0.3f, 1.9f) - Glance(t, 2.1f, 3.6f), tilt = Glance(t, 4.2f, 6.1f);
                p.Turn.y = 27f * look * lively + p.Turn.y * 0.35f;
                p.Turn.z = (-4f * look + 13f * tilt) * lively;
                p.Turn.x += (5f * Mathf.Abs(look) - 5f * tilt) * lively;
                p.At.y += 0.02f * tilt;
                break;
            }
            case Idle.Pulse:
            {
                float t = Mathf.Repeat(s, 3.4f), beat = Bump(t, 0f, 0.22f) + 0.7f * Bump(t, 0.26f, 0.50f);
                p.Size = Evenly(1f + 0.032f * beat);
                Ring(ref p, t - 0.10f, 1f, 0.03f, WaveReach, 0.011f, 0.9f, p.At.y);
                break;
            }
        }
        return p;
    }

    private static float Glance(float t, float from, float to) => Spring(t - from, 1.5f, 7f) - Spring(t - to, 1.5f, 7f);
}
