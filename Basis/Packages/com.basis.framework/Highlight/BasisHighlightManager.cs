using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using Basis.BasisUI;
using UnityEngine;
using UnityEngine.Rendering;

namespace Basis.Scripts.BasisSdk.Highlight
{
    /// <summary>
    /// State for the BasisHighlight render feature.
    ///
    /// Two independent collections:
    ///  - <see cref="Overrides"/> records *capability* (renderer => (mode, mask material)).
    ///    Authored by <see cref="BasisHighlightOverride"/>.
    ///  - <see cref="Active"/> records *state* (renderer is currently highlighted).
    ///    Driven by hover/interaction code via <see cref="Highlight(Renderer)"/> / <see cref="Unhighlight"/>.
    ///  - <see cref="ActiveColors"/> records an optional outline colour per active renderer,
    ///    set via <see cref="Highlight(Renderer, Color, float)"/>. Otherwise the kind of target
    ///    decides, unless the player has picked a colour. The pass draws once for each
    ///    <see cref="Style"/> on screen, which is once in all but rare moments.
    ///
    /// The static methods are thin facades that delegate to <see cref="Instance"/>. An
    /// implementing application can replace <see cref="Instance"/> with a subclass during
    /// bootstrap to override highlight behavior without touching the static call sites.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class BasisHighlightManager
    {
        protected readonly struct OverrideEntry
        {
            public readonly BasisHighlightOverrideType Type;
            public readonly Material Material;

            public OverrideEntry(BasisHighlightOverrideType type, Material material)
            {
                Type = type;
                Material = material;
            }
        }

        /// <summary>
        /// The active manager. Assign a subclass during bootstrap to override behavior.
        /// </summary>
        public static BasisHighlightManager Instance = new BasisHighlightManager();

        protected readonly Dictionary<Renderer, OverrideEntry> Overrides = new();

        // Renderer => cached submesh count, resolved once at Highlight() registration
        protected readonly Dictionary<Renderer, int> Active = new();

        // Renderer => outline colour and width scale requested by the caller (subset of Active)
        protected readonly Dictionary<Renderer, (Color color, float widthScale)> ActiveColors = new();

        /// <summary>One colour and width of outline. Everything that shares it is drawn together.</summary>
        public readonly struct Style
        {
            public readonly Color Color;
            public readonly float WidthScale;

            public Style(Color color, float widthScale)
            {
                Color = color;
                WidthScale = widthScale;
            }
        }

        /// <summary>
        /// When a renderer lit up, let go and pulsed, and where the hand is aiming at it. The mask pass
        /// turns this into the outline drawing itself in, fading out and flashing.
        /// </summary>
        private struct Look
        {
            public float LitTime;
            public float EndTime;
            public float PulseTime;
            public Vector3 LocalContact;
            public float Span;
            public bool HasContact;
            public BasisTargetKind Kind;
        }

        private const float RevealDuration = 0.24f;
        private const float RevealSoftness = 0.3f;
        private const float FadeInDuration = 0.08f;
        private const float FadeOutDuration = 0.14f;
        private const float PulseDuration = 0.32f;
        private const float RestLevel = 0.95f;
        private const float ContactLightSpan = 0.45f;

        private static readonly int PropContact = Shader.PropertyToID("_BasisHighlightContact");
        private static readonly int PropLook = Shader.PropertyToID("_BasisHighlightLook");

        private readonly Dictionary<Renderer, Look> _looks = new();
        private readonly HashSet<Renderer> _outlineOnly = new();

        private const int MaxStyles = 4;
        private readonly Dictionary<Renderer, int> _styleOf = new();

        // Scratch list reused across DrawAll calls to drop fake-null entries
        // without allocating each frame.
        private readonly List<Renderer> _pruneScratch = new();

        // -------- Static facade (call-site API) --------

        public static int ActiveCount => Instance.ActiveCountImpl;

        public static void RegisterOverride(Renderer r, BasisHighlightOverrideType type, Material maskMaterial)
            => Instance.RegisterOverrideImpl(r, type, maskMaterial);

        public static void UnregisterOverride(Renderer r) => Instance.UnregisterOverrideImpl(r);

        /// <summary>
        /// Keeps the light around the point aimed at and the grab flash off the surface of
        /// <paramref name="r"/>, for one that shows a picture. It still gets its outline.
        /// </summary>
        public static void SetOutlineOnly(Renderer r, bool outlineOnly) => Instance.SetOutlineOnlyImpl(r, outlineOnly);

        public static void Highlight(Renderer r) => Instance.HighlightImpl(r);

        /// <summary>Highlight <paramref name="r"/> in the colour that goes with what using it does.</summary>
        public static void Highlight(Renderer r, BasisTargetKind kind) => Instance.HighlightImpl(r, kind);

        /// <summary>
        /// Highlight <paramref name="r"/> with its own outline colour instead of the
        /// feature's configured one, and optionally a multiplier on the configured outline
        /// width (rounded to whole mask pixels, never below 1). Cleared by <see cref="Unhighlight"/>.
        /// </summary>
        public static void Highlight(Renderer r, Color color, float widthScale = 1f) => Instance.HighlightImpl(r, color, widthScale);

        public static void Unhighlight(Renderer r) => Instance.UnhighlightImpl(r);

        public static void SetHighlight(Renderer r, bool active) => Instance.SetHighlightImpl(r, active);

        /// <summary>
        /// Tells a highlighted renderer where the hand is aiming at it. The outline draws itself in from
        /// that point and the surface around it is faintly lit.
        /// </summary>
        /// <param name="span">Distance in metres from the point to the far side of the whole object.</param>
        public static void SetContact(Renderer r, Vector3 worldPoint, float span) => Instance.SetContactImpl(r, worldPoint, span);

        /// <summary>Distance in metres that is sure to cover a renderer when measured from a point on it.</summary>
        public static float SpanFrom(Renderer r, Vector3 worldPoint)
        {
            Bounds bounds = r.bounds;
            return Vector3.Distance(bounds.center, worldPoint) + bounds.extents.magnitude;
        }

        /// <summary>One short flash of the outline, for the moment an object is taken. Needs no highlight to be on.</summary>
        public static void Pulse(Renderer r) => Instance.PulseImpl(r);

        /// <summary>
        /// Sorts what is highlighted into the styles to draw it in. <paramref name="plain"/> is the
        /// colour of whatever did not ask for its own; without one the kind of target decides.
        /// </summary>
        internal static void CollectStyles(List<Style> styles, Color? plain) => Instance.CollectStylesImpl(styles, plain);

        internal static void DrawAll(RasterCommandBuffer cmd, Material fallback, int style)
            => Instance.DrawAllImpl(cmd, fallback, style);

        // -------- Overridable implementations --------

        protected virtual int ActiveCountImpl => Active.Count;

        // -------- Authoring API (BasisHighlightOverride) --------

        protected virtual void RegisterOverrideImpl(Renderer r, BasisHighlightOverrideType type, Material maskMaterial)
        {
            if (r == null)
            {
                return;
            }

            Overrides[r] = new OverrideEntry(type, maskMaterial);
        }

        protected virtual void UnregisterOverrideImpl(Renderer r)
        {
            if (r == null)
            {
                return;
            }

            Overrides.Remove(r);
            ActiveColors.Remove(r);
            _looks.Remove(r);
            // If the renderer was being highlighted at the moment of teardown,
            // drop it from Active too. The pass would lazy-prune it next frame
            // anyway, but this keeps state consistent for ActiveCount.
            Active.Remove(r);
        }

        protected virtual void SetOutlineOnlyImpl(Renderer r, bool outlineOnly)
        {
            if (r is null)
            {
                return;
            }

            if (outlineOnly)
            {
                _outlineOnly.Add(r);
            }
            else
            {
                _outlineOnly.Remove(r);
            }
        }

        // -------- Runtime API (hover / interaction) --------

        protected virtual void HighlightImpl(Renderer r)
        {
            if (r == null)
            {
                return;
            }

            PruneFaded();
            ActiveColors.Remove(r);
            Active[r] = ResolveSubmeshCount(r);
            if (!_looks.TryGetValue(r, out Look look) || !float.IsPositiveInfinity(look.EndTime))
            {
                _looks[r] = new Look { LitTime = Time.unscaledTime, EndTime = float.PositiveInfinity, PulseTime = float.NegativeInfinity };
            }
        }

        protected virtual void HighlightImpl(Renderer r, BasisTargetKind kind)
        {
            if (r == null)
            {
                return;
            }

            HighlightImpl(r);
            if (_looks.TryGetValue(r, out Look look))
            {
                look.Kind = kind;
                _looks[r] = look;
            }
        }

        protected virtual void SetContactImpl(Renderer r, Vector3 worldPoint, float span)
        {
            if (r == null || !_looks.TryGetValue(r, out Look look))
            {
                return;
            }

            look.LocalContact = r.transform.InverseTransformPoint(worldPoint);
            look.Span = span;
            look.HasContact = true;
            _looks[r] = look;
        }

        protected virtual void PulseImpl(Renderer r)
        {
            if (r == null || !BasisSettingsDefaults.InteractionMotion.RawValue)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (!_looks.TryGetValue(r, out Look look))
            {
                Active[r] = ResolveSubmeshCount(r);
                look = new Look { LitTime = float.NegativeInfinity, EndTime = float.NegativeInfinity };
            }
            look.PulseTime = now;
            _looks[r] = look;
        }

        private static bool HasFaded(in Look look, float now)
        {
            return now >= look.EndTime + FadeOutDuration && now >= look.PulseTime + PulseDuration;
        }

        private void PruneFaded()
        {
            float now = Time.unscaledTime;
            _pruneScratch.Clear();
            foreach (KeyValuePair<Renderer, Look> kv in _looks)
            {
                if (kv.Key == null || HasFaded(kv.Value, now))
                {
                    _pruneScratch.Add(kv.Key);
                }
            }
            DropPruned();
        }

        private void DropPruned()
        {
            for (int i = 0; i < _pruneScratch.Count; i++)
            {
                Active.Remove(_pruneScratch[i]);
                _looks.Remove(_pruneScratch[i]);
                ActiveColors.Remove(_pruneScratch[i]);
            }
            _pruneScratch.Clear();
        }

        protected virtual void HighlightImpl(Renderer r, Color color, float widthScale)
        {
            if (r == null)
            {
                return;
            }

            HighlightImpl(r);
            ActiveColors[r] = (color, widthScale);
        }

        // Resolve the draw-index bound (submesh count) once at registration
        private static int ResolveSubmeshCount(Renderer r)
        {
            if (r is SkinnedMeshRenderer smr)
            {
                return smr.sharedMesh != null ? Mathf.Max(1, smr.sharedMesh.subMeshCount) : 0;
            }

            if (!r.TryGetComponent(out MeshFilter mf))
            {
                return 0;
            }

            return mf.sharedMesh != null ? Mathf.Max(1, mf.sharedMesh.subMeshCount) : 0;
        }

        protected virtual void UnhighlightImpl(Renderer r)
        {
            // Reference check, not Unity's fake-null: a renderer destroyed while
            // highlighted must still leave Active/ActiveColors right away.
            if (ReferenceEquals(r, null))
            {
                return;
            }

            // Fades out first; the pass drops it once it has.
            if (r != null && BasisSettingsDefaults.InteractionMotion.RawValue
                && _looks.TryGetValue(r, out Look look))
            {
                if (float.IsPositiveInfinity(look.EndTime))
                {
                    look.EndTime = Time.unscaledTime;
                    _looks[r] = look;
                }
                return;
            }

            Active.Remove(r);
            _looks.Remove(r);
            ActiveColors.Remove(r);
        }

        protected virtual void SetHighlightImpl(Renderer r, bool active)
        {
            if (r == null)
            {
                return;
            }

            if (active)
            {
                HighlightImpl(r);
            }
            else
            {
                UnhighlightImpl(r);
            }
        }

        // -------- Used by the render pass --------

        protected virtual void CollectStylesImpl(List<Style> styles, Color? plain)
        {
            styles.Clear();
            _styleOf.Clear();
            foreach (KeyValuePair<Renderer, int> kv in Active)
            {
                Renderer r = kv.Key;
                Color color;
                float widthScale = 1f;
                if (ActiveColors.TryGetValue(r, out (Color color, float widthScale) own))
                {
                    color = own.color;
                    widthScale = own.widthScale;
                }
                else if (plain.HasValue)
                {
                    color = plain.Value;
                }
                else
                {
                    color = BasisHighlightAccent.For(_looks.TryGetValue(r, out Look look) ? look.Kind : BasisTargetKind.Take);
                }

                int count = styles.Count;
                int index = 0;
                while (index < count && (styles[index].Color != color || styles[index].WidthScale != widthScale))
                {
                    index++;
                }
                if (index == count)
                {
                    if (count < MaxStyles)
                    {
                        styles.Add(new Style(color, widthScale));
                    }
                    else
                    {
                        index = count - 1;
                    }
                }
                _styleOf[r] = index;
            }
        }

        /// <summary>
        /// Iterate the active set and draw each renderer of one style using its override
        /// material (or <paramref name="fallback"/> if none registered). Lazy-prunes
        /// destroyed renderers caught via Unity's fake-null check.
        /// </summary>
        protected virtual void DrawAllImpl(RasterCommandBuffer cmd, Material fallback, int style)
        {
            if (Active.Count == 0)
            {
                return;
            }

            float now = Time.unscaledTime;
            bool motion = BasisSettingsDefaults.InteractionMotion.RawValue;
            _pruneScratch.Clear();
            foreach (KeyValuePair<Renderer, int> kv in Active)
            {
                Renderer r = kv.Key;
                if (r == null)
                {
                    _pruneScratch.Add(r);
                    continue;
                }

                bool hasLook = _looks.TryGetValue(r, out Look look);
                if (hasLook && HasFaded(look, now))
                {
                    _pruneScratch.Add(r);
                    continue;
                }

                if (!_styleOf.TryGetValue(r, out int own) || own != style || !r.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Material mat = fallback;
                if (Overrides.TryGetValue(r, out OverrideEntry ov))
                {
                    switch (ov.Type)
                    {
                        case BasisHighlightOverrideType.Exclude: continue; // skip entirely
                        case BasisHighlightOverrideType.Material: mat = ov.Material != null ? ov.Material : fallback; break;
                        case BasisHighlightOverrideType.None:
                        default: mat = fallback; break; // None
                    }
                }

                if (mat == null)
                {
                    continue;
                }

                SetLook(cmd, r, hasLook, look, now, motion, _outlineOnly.Contains(r));
                DrawSubmeshes(cmd, r, mat, kv.Value, 0);
            }

            if (_pruneScratch.Count > 0)
            {
                DropPruned();
            }
        }

        // Look is (dim, pulse, contact light radius, reveal softness); contact is (world point, reveal
        // radius). All zero is a plain, fully lit silhouette.
        private static void SetLook(RasterCommandBuffer cmd, Renderer r, bool hasLook, in Look look, float now, bool motion, bool outlineOnly)
        {
            if (!hasLook)
            {
                cmd.SetGlobalVector(PropContact, Vector4.zero);
                cmd.SetGlobalVector(PropLook, Vector4.zero);
                return;
            }

            float level = RestLevel;
            float pulse = 0f;
            float softness = 0f;
            Vector4 contact = Vector4.zero;
            if (look.HasContact)
            {
                contact = r.transform.TransformPoint(look.LocalContact);
                contact.w = 0f;
            }

            if (motion)
            {
                float shown = now - look.LitTime;
                level *= Mathf.Clamp01(shown / FadeInDuration);
                if (look.HasContact && shown < RevealDuration)
                {
                    float left = 1f - shown / RevealDuration;
                    softness = look.Span * RevealSoftness;
                    contact.w = Mathf.Max((look.Span + softness) * (1f - left * left * left), 1e-4f);
                }
                if (now > look.EndTime)
                {
                    level *= 1f - Mathf.Clamp01((now - look.EndTime) / FadeOutDuration);
                }
                float flash = 1f - Mathf.Clamp01((now - look.PulseTime) / PulseDuration);
                pulse = flash * flash;
                level = Mathf.Max(level, pulse);
            }

            cmd.SetGlobalVector(PropContact, contact);
            cmd.SetGlobalVector(PropLook, new Vector4(1f - level, outlineOnly ? 0f : pulse, look.HasContact && !outlineOnly ? look.Span * ContactLightSpan : 0f, softness));
        }

        protected static void DrawSubmeshes(RasterCommandBuffer cmd, Renderer r, Material mat, int submeshCount, int shaderPass)
        {
            for (int i = 0; i < submeshCount; i++)
            {
                cmd.DrawRenderer(r, mat, i, shaderPass);
            }
        }
    }
}
