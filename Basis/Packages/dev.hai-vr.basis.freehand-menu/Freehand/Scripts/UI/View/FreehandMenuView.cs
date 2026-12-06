// The Unity objects the menu is drawn with, and the operations that move them. It knows nothing about pages, items or settings: the menu decides what is drawn
// where, in which colour and size, and calls this.
//  - The local texts (menuTextRoot): ((set * 2 + hand) * 3 + kind) * 64 + slot. Kind: 0 centred label, 1 left-aligned value, 2 right-aligned label. The prefab has the 64 slots of
//    FreehandNetSlots; the text of an item row beyond them is copied from the first item's when it is first needed, and destroyed with the menu.
//  - The line capsules (menuLinesRoot): two bones each, the capsule between them stretches (see ShowCap).
//  - The cursors of the hands (menuDotsRoot): one object per hand (FreehandMenuDot.shader on a small grid, lying on the sphere of the menu), also the desktop pointer.
//  - The rectangles behind the texts (menuBackRoot, Text background opacity): owners 0-1 the hands, 2-5 the ghosts, 64 slots each; and the measures of texts.
//  - The plates of a knocked-out bookmark and the knock-out materials (menuPlateRoot); the shadow of the font materials is changed at run time.
//  - The fonts of Japanese, Korean and Chinese, loaded through Addressables the first time a text needs them (FreehandFontSets).
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandMenuView
    {
        internal const int Slots = FreehandSlots.Slots;                // the slots of the menu of a hand
        private const int PrefabSlots = FreehandNetSlots.Slots;      // the slots the prefab has objects for (and the slots of the other players' menus)
        private const float PlatePad = 0.024f;                        // the padding of the plate of a knocked-out bookmark: left and right, above and below (text units, as the rectangles)
        private const float PlatePadV = 0.006f;
        internal const int Sets = 9;                                   // font sets: 0 Latin, 1 Japanese, 2 Korean, 3 Traditional Chinese (Taiwan), 4 Simplified Chinese, then the scripts drawn with the Basis Framework's font: 5 Cyrillic, 6 Arabic, 7 Devanagari, 8 Bengali (see FreehandTranslations.Set*)
        internal const int Ghosts = 4;                                 // the other players' menus drawn at the same time
        internal const int TextCount = Sets * 2 * 3 * Slots;
        internal const int GhostTextBase = TextCount;                  // Place indices: the local texts (TextIndex), then the other players' texts (GhostTextBase + their index)
        private const int Caps = 20;
        internal const int GhostMeasureBase = 2 * Slots * 2;           // Measure's cache places: the hands' (slot * 2 + part), then the other players'


        private readonly Func<float> _brightFactor;                  // Text brightness: what every text colour is multiplied by
        private readonly Func<string, float> _estimateWidth;         // the width of a text (text units) when TextMeshPro cannot measure it

        // ---- texts ----
        private readonly TextMeshPro[] _texts;
        private readonly int[] _activeMask;                                 // hand * Slots + slot: bit (kind * Sets + set) set while that text object is active
        private readonly Transform _textRoot;
        private readonly Transform[] _placedTransform = new Transform[TextCount + Ghosts * Slots * 2];   // per Place index: the text's transform and what Place last wrote to it,
        private readonly Vector3[] _placedPos = new Vector3[TextCount + Ghosts * Slots * 2];             // so that a text that did not move is not written again
        private readonly Quaternion[] _placedRot = new Quaternion[TextCount + Ghosts * Slots * 2];
        private readonly Vector3[] _placedScale = new Vector3[TextCount + Ghosts * Slots * 2];
        private Vector3 _rootPos;                                           // where the menu object was when the texts were placed (if it moves, every text is written again)
        private Quaternion _rootRot;

        // ---- line capsules ----
        private readonly GameObject[] _capsule;
        private readonly Transform[] _capsuleBoneA;
        private readonly Transform[] _capsuleBoneB;

        // ---- dots ----
        private readonly Transform[] _dot = new Transform[2];
        private const int CursorCells = 8;                       // per side of the grid the cursor is drawn on
        private Mesh _cursorMesh;
        private readonly float[] _dotScale = new float[2];
        private readonly MeshRenderer[] _dotRenderer = new MeshRenderer[2];
        private readonly MaterialPropertyBlock _cursorBlock = new MaterialPropertyBlock();

        // ---- rectangles and measures ----
        private readonly Transform _backRoot;
        private TextMeshPro[] _back;
        private byte[] _backWant;
        private byte _measure;                                       // 0 not tried yet, 1 TextMeshPro's measures work, 2 they do not (the widths are estimated)
        private string[] _measuredText;                              // per pool place and part: the text last measured, and its width and height
        private float[] _measuredWidth;
        private float[] _measuredHeight;

        // ---- knock-out and plates ----
        private readonly Transform _plateRoot;
        private TextMeshPro[] _plate;                                // 0-1: the plate of each hand, 2 + g: the plate of ghost g
        private byte[] _plateWant;                                   // 1 when the plate was asked for in this frame
        private Material[] _knockMat;                                // per font set: the local text material with the knock-out shader
        private Material[] _knockGhostMat;
        private Material[] _normalMat;                               // per font set: the usual local text material (to put back)
        private byte[] _knocked;                                     // per local text: 1 while it has the knock material

        // ---- shadow ----
        private Material[] _shLocal;                                 // per font set: the local text material with the shadow strength (a copy made at run time, see EnsureShadow)
        private Material[] _shGhost;                                 // per font set: the same for the other players' texts (depth-tested)
        private int _shApplied = -1;
        private Material[] _shOrig;                                  // per font set: the prefab's local material the texts had before ApplyShadow replaced it (put back by ReleaseShadow)
        private Material[] _shGhostSrc;                              // per font set: the material the ghost shadow copy was made from

        // The world radius of the sphere of the text being placed (FreehandMenuText.shader bends the glyphs onto it); 0 = flat. Set before Place.
        internal float CurveRadius;

        internal FreehandMenuView(Transform textRoot, Transform linesRoot, Transform dotsRoot, Transform backRoot, Transform plateRoot,
            Shader glowShader, Func<float> brightFactor, Func<string, float> estimateWidth)
        {
            _glowShader = glowShader;
            _fontSets = new FreehandFontSets(UseFontSet);
            _brightFactor = brightFactor;
            _estimateWidth = estimateWidth;
            _backRoot = backRoot;
            _plateRoot = plateRoot;
            _textRoot = textRoot;
            _rootPos = textRoot.position;
            _rootRot = textRoot.rotation;
            _texts = new TextMeshPro[TextCount];
            for (int i = 0; i < TextCount; i++)
            {
                int prefab = PrefabIndex(i);
                if (prefab >= 0) textRoot.GetChild(prefab).TryGetComponent(out _texts[i]);
            }
            _latinFont = _texts[0].font;
            _latinText = _texts[0].fontSharedMaterial;
            _activeMask = new int[2 * Slots];
            _capsule = new GameObject[Caps];
            _capsuleBoneA = new Transform[Caps];
            _capsuleBoneB = new Transform[Caps];
            for (int i = 0; i < Caps; i++)
            {
                Transform c = linesRoot.GetChild(i);
                _capsule[i] = c.gameObject;
                _capsuleBoneA[i] = c.GetChild(0);
                _capsuleBoneB[i] = c.GetChild(1);
            }
            if (dotsRoot != null)
            {
                _glowParent = dotsRoot.parent;
                for (int i = 0; i < 2 && i < dotsRoot.childCount; i++)
                {
                    _dot[i] = dotsRoot.GetChild(i);
                    _dot[i].TryGetComponent(out _dotRenderer[i]);
                    if (!_dot[i].TryGetComponent(out MeshFilter filter)) continue;
                    if (_cursorMesh == null) _cursorMesh = MakeGridMesh(CursorCells, "FreehandMenuCursor", new Bounds(Vector3.zero, new Vector3(1.5f, 1.5f, 1f)));
                    filter.sharedMesh = _cursorMesh;   // (a grid instead of the prefab's quad: the shader bends it onto the sphere)
                }
            }
        }

        // ================================================================== texts

        // The font material of the text on a template object (the prefab keeps materials on hidden texts), null when it has none.
        private static Material FontMaterial(Transform t)
        {
            return t.TryGetComponent(out TextMeshPro tm) ? tm.fontSharedMaterial : null;
        }

        internal static int TextIndex(int set, int hand, int kind, int slot)
        {
            return ((set * 2 + hand) * 3 + kind) * Slots + slot;
        }

        // The prefab's object for a text index, -1 for an item row the prefab has none for.
        private static int PrefabIndex(int index)
        {
            int slot = FreehandNetSlots.Of(index % Slots);
            return slot < 0 ? -1 : index / Slots * PrefabSlots + slot;
        }

        private readonly System.Collections.Generic.List<GameObject> _made = new System.Collections.Generic.List<GameObject>();   // the copies made here

        // A copy of a prefab object under `root`, switched off.
        private TextMeshPro Copy(TextMeshPro template, Transform root, string name)
        {
            if (template == null) return null;
            GameObject go = UnityEngine.Object.Instantiate(template.gameObject, root, false);
            go.name = name;
            go.SetActive(false);
            _made.Add(go);
            go.TryGetComponent(out TextMeshPro copy);
            return copy;
        }

        internal TextMeshPro TextAt(int index)
        {
            if (_texts[index] == null && PrefabIndex(index) < 0)
            {
                int first = index - index % Slots;   // the same font set, hand and kind, item 0
                TextMeshPro copy = Copy(_texts[first], _textRoot, "MenuTextRow" + index);
                if (copy != null && _normalMat != null) copy.fontSharedMaterial = _normalMat[index / (2 * 3 * Slots)];
                _texts[index] = copy;
            }
            return _texts[index];
        }

        // ---- the Basis Framework's fonts ----
        // The sets of the scripts our own fonts do not have (Cyrillic, Arabic, Devanagari, Bengali) are made in the prefab from the English font file, with their own material (a copy of the English font's);
        // what the English font has no glyph for is drawn with the font the Basis Framework uses for that script (its TMP fallback font, see FreehandFrameworkFonts), which is added to the set's fallbacks here
        // as soon as the framework has made it (it installs them when its content is ready: this is tried again whenever the language changes).
        private readonly bool[] _frameworkFont = new bool[Sets];

        internal void EnsureFrameworkFonts()
        {
            for (int s = FreehandTranslations.OwnFontSets; s < Sets; s++)
            {
                if (_frameworkFont[s]) continue;
                TMP_FontAsset framework = FreehandFrameworkFonts.Find(s);
                TextMeshPro first = _texts[TextIndex(s, 0, 0, 0)];
                TMP_FontAsset own = first != null ? first.font : null;
                if (framework == null || own == null) continue;
                if (own.fallbackFontAssetTable == null) own.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
                if (!own.fallbackFontAssetTable.Contains(framework)) own.fallbackFontAssetTable.Insert(0, framework);
                _frameworkFont[s] = true;
            }
        }

        // ---- the fonts loaded on demand (FreehandFontSets: Japanese, Korean, Chinese) ----
        private readonly FreehandFontSets _fontSets;
        private readonly TMP_FontAsset _latinFont;                   // the English set's font and local material, as in the prefab
        private readonly Material _latinText;
        private static readonly int[] FallbackOrder = { FreehandTranslations.SetJa, FreehandTranslations.SetZhTw, FreehandTranslations.SetZhCn, FreehandTranslations.SetKo };
        private static readonly int[] FallbackOrderHongKong = { FreehandTranslations.SetZhTw, FreehandTranslations.SetZhCn, FreehandTranslations.SetJa, FreehandTranslations.SetKo };   // (SetZhTw: the Hong Kong font then)
        private readonly List<TMP_FontAsset> _fallbacksAdded = new List<TMP_FontAsset>();   // the fonts added to the English font's fallbacks
        private readonly List<TextMeshPro> _uncovered = new List<TextMeshPro>();            // English texts with characters whose font is on its way
        private readonly List<TextMeshPro> _uncoveredNow = new List<TextMeshPro>();

        // Called after a font set arrived and the local texts use it (also when it turned out that it cannot be loaded).
        internal Action<int> FontSetArrived;

        // The font set of the other players' text about to be placed (Place tells the local texts' sets from their index). Set before Place.
        internal int GhostSet;

        // Starts loading the font of a set that is not in the prefab, once (nothing for the others).
        internal void NeedFontSet(int set) => _fontSets.Request(set);

        internal FreehandFontSets.Set FontSet(int set) => _fontSets.Get(set);

        // Draws Traditional Chinese (and, in English texts, Han characters first) with the Hong Kong font, or with the Taiwan font. Returns false when nothing changed;
        // after a change, the English texts that are shown must be made again (RedrawEnglishTexts, and the other players' by FreehandGhostView).
        internal bool UseHongKongForms(bool hongKong)
        {
            if (!_fontSets.UseHongKong(hongKong)) return false;
            if (_fallbacksAdded.Count > 0) AddFallbacks();   // (in the other order)
            if (_measuredText != null) Array.Clear(_measuredText, 0, _measuredText.Length);
            return true;
        }

        internal void RedrawEnglishTexts()
        {
            for (int i = 0, iEnd = 2 * 3 * Slots; i < iEnd; i++)   // the English set's local texts are the first ones
            {
                if (_texts[i] != null) RedrawEnglishText(_texts[i]);
            }
        }

        // A text that is shown asks for the font its characters should now come from and is made again; a hidden one is emptied, so that the next Place does both.
        internal void RedrawEnglishText(TextMeshPro textMesh)
        {
            if (!textMesh.gameObject.activeInHierarchy) { textMesh.text = string.Empty; return; }
            Cover(textMesh, textMesh.text);
            textMesh.ForceMeshUpdate(false, true);
        }

        // A text of the English set was given `text`: what the English font cannot draw (a prop's or an avatar's text in Japanese, a star...) asks for the font that can.
        private void Cover(TextMeshPro textMesh, string text)
        {
            bool waiting = false;
            for (int i = 0, n = text.Length; i < n; i++)
            {
                char c = text[i];
                int[] sets = _fontSets.SetsFor(c);
                if (sets == null || _latinFont.HasCharacter(c, false, true)) continue;
                for (int k = 0, kEnd = sets.Length; k < kEnd; k++)
                {
                    FreehandFontSets.Set set = _fontSets.Get(sets[k]);
                    if (set == null)
                    {
                        _fontSets.Request(sets[k]);
                        if (!_fontSets.Waiting(sets[k])) continue;   // it cannot be loaded: the next one
                        waiting = true;
                        break;
                    }
                    if (char.IsSurrogate(c) || set.Font.HasCharacter(c, false, true)) break;
                }
            }
            if (waiting && !_uncovered.Contains(textMesh)) _uncovered.Add(textMesh);
        }

        private void UseFontSet(int set)
        {
            FreehandFontSets.Set loaded = _fontSets.Get(set);
            if (loaded != null)
            {
                EnsureKnock();
                Material oldShadow = null;
                if (_shLocal != null)
                {
                    oldShadow = _shLocal[set];
                    _shLocal[set] = new Material(loaded.Text) { name = "MenuShadowLocal" + set };
                    SetShadowStrength(_shLocal[set], _shApplied);
                    _shOrig[set] = loaded.Text;
                    _normalMat[set] = _shLocal[set];
                }
                else _normalMat[set] = loaded.Text;
                _knockMat[set] = loaded.Knock;
                _knockGhostMat[set] = loaded.KnockGhost;
                for (int i = set * 2 * 3 * Slots, iEnd = i + 2 * 3 * Slots; i < iEnd; i++)
                {
                    TextMeshPro text = _texts[i];
                    if (text == null) continue;
                    text.font = loaded.Font;
                    text.fontSharedMaterial = _knocked[i] == 1 ? _knockMat[set] : _normalMat[set];
                }
                if (oldShadow != null) UnityEngine.Object.Destroy(oldShadow);
                AddFallbacks();
            }
            // the English texts that waited: drawn again with the fonts that are there now, or asking for the next one
            _uncoveredNow.Clear();
            _uncoveredNow.AddRange(_uncovered);
            _uncovered.Clear();
            for (int i = 0, iEnd = _uncoveredNow.Count; i < iEnd; i++)
            {
                TextMeshPro text = _uncoveredNow[i];
                if (text == null) continue;
                if (!text.gameObject.activeInHierarchy) { text.text = string.Empty; continue; }   // (the next Place gives it its text again)
                Cover(text, text.text);
                text.ForceMeshUpdate(false, true);
            }
            if (_measuredText != null) Array.Clear(_measuredText, 0, _measuredText.Length);
            FontSetArrived?.Invoke(set);
        }

        // The loaded fonts also draw what the English font has no glyph for: they follow the icons in its fallbacks, always in the same order.
        private void AddFallbacks()
        {
            if (_latinFont.fallbackFontAssetTable == null) _latinFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
            RemoveFallbacks();
            int[] order = _fontSets.HongKong ? FallbackOrderHongKong : FallbackOrder;
            for (int k = 0, kEnd = order.Length; k < kEnd; k++)
            {
                FreehandFontSets.Set set = _fontSets.Get(order[k]);
                if (set == null) continue;
                _latinFont.fallbackFontAssetTable.Add(set.Font);
                _fallbacksAdded.Add(set.Font);
            }
            // TextMeshPro remembers where it found each character: what it took from the framework's fallback fonts meanwhile must now come from ours, which are first
            _latinFont.ReadFontAssetDefinition();
        }

        private void RemoveFallbacks()
        {
            for (int i = 0, iEnd = _fallbacksAdded.Count; i < iEnd; i++) _latinFont.fallbackFontAssetTable.Remove(_fallbacksAdded[i]);
            _fallbacksAdded.Clear();
        }

        // The menu is destroyed (call after ReleaseShadow): the texts that use a loaded font get the prefab's English font and materials back (they are the prefab's
        // objects, which may outlive the menu), the English font loses the fallbacks that were added, and the fonts are released.
        internal void ReleaseFonts(Transform textRoot, Transform ghostRoot, Transform plateRoot)
        {
            if (_fallbacksAdded.Count > 0 && _latinFont != null)
            {
                Transform template = ghostRoot != null ? ghostRoot.GetChild(Ghosts * PrefabSlots * 2) : null;   // the other players' text of the English set
                Material ghost = template != null ? FontMaterial(template) : _latinText;
                Material knock = plateRoot != null ? FontMaterial(plateRoot.GetChild(6)) : _latinText;
                Material knockGhost = plateRoot != null ? FontMaterial(plateRoot.GetChild(6 + Sets)) : _latinText;
                PutBackFonts(textRoot, ghost, knock, knockGhost);
                PutBackFonts(ghostRoot, ghost, knock, knockGhost);
                PutBackFonts(plateRoot, ghost, knock, knockGhost);
                RemoveFallbacks();
                _latinFont.ReadFontAssetDefinition();   // (forgets the characters it found in them)
            }
            _uncovered.Clear();
            _fontSets.Release();
        }

        private void PutBackFonts(Transform root, Material ghost, Material knock, Material knockGhost)
        {
            if (root == null) return;
            foreach (TextMeshPro text in root.GetComponentsInChildren<TextMeshPro>(true))
            {
                for (int f = 0; f < FreehandFontSets.FontCount; f++)
                {
                    FreehandFontSets.Set set = _fontSets.Loaded(f);
                    if (set == null || text.font != set.Font) continue;
                    Material m = text.fontSharedMaterial;
                    Material back = m == set.Ghost ? ghost : m == set.Knock ? knock : m == set.KnockGhost ? knockGhost : _latinText;
                    text.font = _latinFont;
                    text.fontSharedMaterial = back;
                    break;
                }
            }
        }

        // Shows exactly the text objects in `want` (bit kind * Sets + set) for the slot.
        internal void ApplyMask(int hand, int slot, int want)
        {
            int slotIndex = hand * Slots + slot;
            int cur = _activeMask[slotIndex];
            if (cur == want) return;
            for (int b = 0; b < 3 * Sets; b++)
            {
                bool c = ((cur >> b) & 1) == 1;
                bool w = ((want >> b) & 1) == 1;
                if (c == w) continue;
                int index = TextIndex(b % Sets, hand, b / Sets, slot);
                if (w) _fontSets.Request(b % Sets);
                TextMeshPro text = w ? TextAt(index) : _texts[index];
                if (text != null) text.gameObject.SetActive(w);
            }
            _activeMask[slotIndex] = want;
        }

        // Puts a text: its string, colour (times the Text brightness), scale, place (lifted towards the viewer by `lift`) and rotation. The sphere is CurveRadius.
        // `index` is the text object's own (TextIndex, or GhostTextBase + the ghost text's index): its transform is only written when the values differ from the last ones written.
        internal void Place(int index, TextMeshPro textMesh, string text, Color col, float scale, Vector3 pos, Quaternion rot, float lift)
        {
            int set = index < TextCount ? index / (2 * 3 * Slots) : GhostSet;
            if (_fontSets.Waiting(set)) text = string.Empty;   // (nothing rather than boxes for the moment its font takes to arrive)
            if (textMesh.text != text)
            {
                textMesh.text = text;
                if (set == FreehandTranslations.SetLatin) Cover(textMesh, text);
            }
            float bf = _brightFactor();
            Color shown = bf < 0.999f ? new Color(col.r * bf, col.g * bf, col.b * bf, col.a) : col;
            if (_knocked != null && index < _knocked.Length && _knocked[index] == 1) SetShaderFade(textMesh.renderer, Fade);   // (the knock-out shader tells its quads apart by the vertex alpha: it stays)
            else shown.a *= Fade;
            textMesh.color = shown;
            Vector3 p = pos + (rot * Vector3.back) * lift;
            Vector3 s = new Vector3(scale, scale, CurveRadius > 0f ? CurveRadius : scale);   // z scale = the radius of the sphere the text lies on: FreehandMenuText.shader bends the glyphs onto it
            Transform t = _placedTransform[index];
            if (t == null)
            {
                t = textMesh.transform;
                _placedTransform[index] = t;
                t.SetPositionAndRotation(p, rot);
                t.localScale = s;
            }
            else
            {
                if (!Same(_placedPos[index], p) || !Same(_placedRot[index], rot)) t.SetPositionAndRotation(p, rot);
                if (!Same(_placedScale[index], s)) t.localScale = s;
            }
            _placedPos[index] = p;
            _placedRot[index] = rot;
            _placedScale[index] = s;
        }

        // Once per frame: if the menu object moved, the world places remembered by Place no longer hold, so every text is written again.
        internal void CheckRootMoved()
        {
            _textRoot.GetPositionAndRotation(out Vector3 pos, out Quaternion rot);
            if (Same(pos, _rootPos) && Same(rot, _rootRot)) return;
            _rootPos = pos;
            _rootRot = rot;
            Array.Clear(_placedTransform, 0, _placedTransform.Length);
        }

        // Exact comparisons (Unity's == on vectors and quaternions is approximate).
        private static bool Same(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        private static bool Same(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;

        // ================================================================== fading in and out

        // The opacity (0 .. 1) of the menu being drawn: Place, PlaceRect, ShowPlate and ShowGlow multiply theirs by it. 1 except while a local menu fades in.
        internal float Fade = 1f;
        private static readonly int FadeProperty = Shader.PropertyToID("_Fade");   // FreehandMenuKnock.shader and FreehandMenuPlateRect.shader, whose vertex alpha means something else
        private MaterialPropertyBlock _fadeBlock;
        private readonly System.Collections.Generic.List<TextMeshPro>[] _fading = { new System.Collections.Generic.List<TextMeshPro>(), new System.Collections.Generic.List<TextMeshPro>() };
        private readonly System.Collections.Generic.List<float>[] _fadingAlpha = { new System.Collections.Generic.List<float>(), new System.Collections.Generic.List<float>() };
        private readonly System.Collections.Generic.List<Renderer>[] _fadingShader = { new System.Collections.Generic.List<Renderer>(), new System.Collections.Generic.List<Renderer>() };
        private readonly float[] _glowStrength = new float[2];
        private readonly float[] _fadeFrom = new float[2];

        private void SetShaderFade(Renderer renderer, float fade)
        {
            if (renderer == null) return;
            if (_fadeBlock == null) _fadeBlock = new MaterialPropertyBlock();
            _fadeBlock.SetFloat(FadeProperty, fade);
            renderer.SetPropertyBlock(_fadeBlock);
        }

        // A menu that closes keeps what it showed and fades it out: this remembers its texts, rectangles and plate with their opacity (`from`: the Fade it was last drawn with),
        // for FadeOut.
        internal void BeginFadeOut(int hand, float from)
        {
            _fading[hand].Clear();
            _fadingAlpha[hand].Clear();
            _fadingShader[hand].Clear();
            _fadeFrom[hand] = from;
            for (int slot = 0; slot < Slots; slot++)
            {
                int mask = _activeMask[hand * Slots + slot];
                for (int b = 0; mask != 0 && b < 3 * Sets; b++)
                {
                    if (((mask >> b) & 1) == 0) continue;
                    int index = TextIndex(b % Sets, hand, b / Sets, slot);
                    TextMeshPro text = _texts[index];
                    if (text == null) continue;
                    if (_knocked != null && _knocked[index] == 1) _fadingShader[hand].Add(text.renderer);
                    else Remember(hand, text);
                }
            }
            for (int i = hand * Slots; _back != null && i < (hand + 1) * Slots; i++)
                if (_back[i] != null && _back[i].gameObject.activeSelf) Remember(hand, _back[i]);
            if (_plate != null && _plate[hand] != null && _plate[hand].gameObject.activeSelf) _fadingShader[hand].Add(_plate[hand].renderer);
        }

        private void Remember(int hand, TextMeshPro text)
        {
            _fading[hand].Add(text);
            _fadingAlpha[hand].Add(text.color.a);
        }

        // What BeginFadeOut remembered, and the faint background, at `left` (1 .. 0) of the opacity it had.
        internal void FadeOut(int hand, float left)
        {
            for (int i = 0, iEnd = _fading[hand].Count; i < iEnd; i++)
            {
                TextMeshPro text = _fading[hand][i];
                if (text == null) continue;
                Color c = text.color;
                c.a = _fadingAlpha[hand][i] * left;
                text.color = c;
            }
            for (int i = 0, iEnd = _fadingShader[hand].Count; i < iEnd; i++) SetShaderFade(_fadingShader[hand][i], _fadeFrom[hand] * left);
            if (_glow[hand] != null && _glow[hand].activeSelf)
            {
                _glowRenderer[hand].GetPropertyBlock(_glowBlock);
                _glowBlock.SetFloat(GlowStrengthProperty, _glowStrength[hand] * left);
                _glowRenderer[hand].SetPropertyBlock(_glowBlock);
            }
        }

        // ================================================================== line capsules

        // A line capsule: its two bones go to the two ends, turned so that +Y points along the line; the capsule between them stretches, so its thickness never changes.
        internal void ShowCap(int i, bool on, Vector3 a, Vector3 b)
        {
            GameObject cap = _capsule[i];
            if (cap == null) return;
            if (!on)
            {
                if (cap.activeSelf) cap.SetActive(false);
                return;
            }
            if (!cap.activeSelf) cap.SetActive(true);
            // The capsule object goes to the start of the line and the two bones are placed with SMALL local offsets. Writing both bones' world positions would store them as float32 local positions
            // relative to the prop, which is wherever it was spawned: far from the origin (a prop at y = 9998 has steps of 1 mm there) they snap to a grid and the moving end of the line
            // jumps. The object itself snaps once (it does not move while the line is drawn from the same anchor), and the offset of the end keeps full precision.
            Transform ct = cap.transform;
            ct.position = a;
            ct.GetPositionAndRotation(out Vector3 a0, out Quaternion capRotation);   // where it really is (the same as a within the grid of the prop's position)
            Vector3 dir = b - a0;
            Quaternion q = dir.sqrMagnitude > 0.0000001f ? Quaternion.FromToRotation(Vector3.up, dir.normalized) : Quaternion.identity;
            Quaternion lq = Quaternion.Inverse(capRotation) * q;   // the bones are the capsule object's direct children: the same world rotation, in its frame
            _capsuleBoneA[i].SetLocalPositionAndRotation(Vector3.zero, lq);
            _capsuleBoneB[i].SetLocalPositionAndRotation(ct.InverseTransformVector(dir), lq);   // (a small offset in the capsule object's frame; it only has the prop's own rotation and scale)
        }

        // ================================================================== dots

        internal const float CursorRadius = 0.009f;       // the radius of the cursor's ring (the middle of its outline), metres at scale 1
        private const float CursorReach = 0.007f;         // how far its outline and shadow go beyond that radius
        private static readonly int CursorProperty = Shader.PropertyToID("_Cursor");

        // The cursor of the hand at p, lying on the sphere of the menu around `centre` (`up` rolls it, like the texts); `trail` goes from p to the trailing ring (world).
        // FreehandMenuDot.shader bends a grid onto that sphere: the object's scale is (width, width, distance to the centre) in metres, wide enough for both rings wherever the
        // trailing one is, and _Cursor gives the shader the trail (on the unrolled sphere) and the ring's radius, in metres.
        internal void ShowDot(int hand, bool on, Vector3 p, Vector3 centre, Vector3 up, float scale, Vector3 trail)
        {
            Transform dot = _dot[hand];
            if (dot == null) return;
            _dotOn[hand] = on;
            _dotAt[hand] = p;
            _dotScale[hand] = scale;
            PlaceCursor(dot, _dotRenderer[hand], on, p, centre, up, scale, trail);
        }

        // Where the cursor of the hand is shown and its scale, false while it has none.
        internal bool Cursor(int hand, out Vector3 p, out float scale)
        {
            p = _dotAt[hand];
            scale = _dotScale[hand];
            return _dotOn[hand] && _dot[hand] != null;
        }

        private readonly Transform[] _ghostDot = new Transform[Ghosts];
        private readonly MeshRenderer[] _ghostDotRenderer = new MeshRenderer[Ghosts];
        private Material _ghostDotMaterial;
        private static readonly int ZTestProperty = Shader.PropertyToID("_ZTest");

        // The cursor of another player's menu: a copy of the cursor made when first needed, whose material is hidden by what is in front of it (like that menu's texts).
        internal void ShowGhostCursor(int ghost, bool on, Vector3 p, Vector3 centre, Vector3 up, float scale, Vector3 trail)
        {
            if (_ghostDot[ghost] == null)
            {
                if (!on || _dot[0] == null || _dotRenderer[0] == null || _glowParent == null) return;
                GameObject go = UnityEngine.Object.Instantiate(_dot[0].gameObject, _glowParent, false);
                go.name = "MenuGhostDot" + ghost;
                go.SetActive(false);
                _made.Add(go);
                _ghostDot[ghost] = go.transform;
                go.TryGetComponent(out _ghostDotRenderer[ghost]);
                if (_ghostDotMaterial == null)
                {
                    _ghostDotMaterial = new Material(_dotRenderer[0].sharedMaterial) { name = "FreehandGhostDot" };
                    _ghostDotMaterial.SetFloat(ZTestProperty, (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                }
                _ghostDotRenderer[ghost].sharedMaterial = _ghostDotMaterial;
            }
            PlaceCursor(_ghostDot[ghost], _ghostDotRenderer[ghost], on, p, centre, up, scale, trail);
        }

        private void PlaceCursor(Transform dot, MeshRenderer renderer, bool on, Vector3 p, Vector3 centre, Vector3 up, float scale, Vector3 trail)
        {
            GameObject go = dot.gameObject;
            if (!on)
            {
                if (go.activeSelf) go.SetActive(false);
                return;
            }
            if (!go.activeSelf) go.SetActive(true);
            // on the sphere through p around the centre, facing away from it (like the texts, whose sphere this is, except that a pointer lifted toward the eye lies on a slightly smaller one)
            Vector3 away = p - centre;
            float radius = Mathf.Max(away.magnitude, 0.0001f);
            Quaternion rot = away.sqrMagnitude > 0.00000001f ? Quaternion.LookRotation(away, up) : Quaternion.identity;
            dot.SetPositionAndRotation(p, rot);
            Vector2 tail = Unrolled(Quaternion.Inverse(rot) * trail, radius);
            float width = 2f * ((CursorRadius + CursorReach) * scale + tail.magnitude);
            var size = new Vector3(width, width, radius);
            if (dot.localScale != size) dot.localScale = size;
            if (renderer != null)
            {
                _cursorBlock.SetVector(CursorProperty, new Vector4(tail.x, tail.y, CursorRadius * scale, 0f));
                renderer.SetPropertyBlock(_cursorBlock);
            }
        }

        // A point q relative to a place on a sphere, in the frame of that place (+z away from the centre): where it is on the unrolled sphere (the arc length from the place, seen from
        // the centre of the sphere).
        private static Vector2 Unrolled(Vector3 q, float radius)
        {
            float side = Mathf.Sqrt(q.x * q.x + q.y * q.y);
            float arc = side > 0.000001f ? Mathf.Atan2(side, q.z + radius) * radius / side : 0f;
            return new Vector2(q.x * arc, q.y * arc);
        }

        // ================================================================== the faint background

        private readonly GameObject[] _glow = new GameObject[2];
        private Mesh _glowMesh;
        private Material _glowMaterial;
        private readonly Shader _glowShader;                   // referenced by the prefab (FreehandMenu.menuGlowShader)
        private Transform _glowParent;
        private readonly Renderer[] _glowRenderer = new Renderer[2];
        private MaterialPropertyBlock _glowBlock;
        private static readonly int GlowCursorProperty = Shader.PropertyToID("_Cursor");
        private static readonly int GlowStrengthProperty = Shader.PropertyToID("_Strength");
        private readonly bool[] _dotOn = new bool[2];          // where ShowDot last put the cursor of each hand
        private readonly Vector3[] _dotAt = new Vector3[2];

        private const int GlowCells = 24;   // per side of the grid that is bent onto the sphere

        // The background of the menu of the hand: a square grid centred at p, `width` metres wide, that FreehandMenuGlow.shader bends onto the sphere of the menu (like the rectangles
        // behind the texts: the object's scale is (width, width, sphere radius), -z points at the player) and fills with a radial gradient. The objects are made here when they are first
        // needed (the prefab has none), next to the cursors. A smaller shade of radius `cursorRadius` metres follows the cursor of the hand while it is shown (ShowDot). `strength` (0 .. 1) multiplies the opacity of both.
        internal void ShowGlow(int hand, bool on, Vector3 p, Quaternion rot, float width, float radius, float cursorRadius, float strength)
        {
            if (!on)
            {
                if (_glow[hand] != null && _glow[hand].activeSelf) _glow[hand].SetActive(false);
                return;
            }
            if (_glow[hand] == null && !MakeGlow(hand)) return;
            GameObject go = _glow[hand];
            if (!go.activeSelf) go.SetActive(true);
            Transform t = go.transform;
            t.SetPositionAndRotation(p, rot);
            var scale = new Vector3(width, width, radius);
            if (t.localScale != scale) t.localScale = scale;

            // the cursor as the shader wants it: its place on the unrolled sphere (arc length from the centre of the background, seen from the centre of the sphere) and the radius of
            // its shade, both in widths of the background; radius 0: no cursor
            Vector4 cursor = Vector4.zero;
            if (_dotOn[hand] && width > 0f)
            {
                Vector2 at = Unrolled(Quaternion.Inverse(rot) * (_dotAt[hand] - p), radius);
                cursor = new Vector4(at.x / width, at.y / width, cursorRadius / width, 0f);
            }
            _glowBlock.SetVector(GlowCursorProperty, cursor);
            _glowStrength[hand] = strength * Fade;
            _glowBlock.SetFloat(GlowStrengthProperty, _glowStrength[hand]);
            _glowRenderer[hand].SetPropertyBlock(_glowBlock);
        }

        private bool MakeGlow(int hand)
        {
            if (_glowParent == null) return false;
            if (_glowMaterial == null)
            {
                if (_glowShader == null) return false;
                _glowMaterial = new Material(_glowShader) { name = "FreehandMenuGlow" };
                // the shader stretches it to reach the cursor, and bends it towards -z (the scale of z is the sphere radius): the bounds have that room
                _glowMesh = MakeGridMesh(GlowCells, "FreehandMenuGlow", new Bounds(new Vector3(0f, 0f, -1f), new Vector3(8f, 8f, 2f)));
                _glowBlock = new MaterialPropertyBlock();
            }
            var go = new GameObject("MenuGlow" + hand);
            if (_dot[hand] != null) go.layer = _dot[hand].gameObject.layer;   // the layer of the rest of the menu
            go.transform.SetParent(_glowParent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _glowMesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _glow[hand] = go;
            _glowRenderer[hand] = renderer;
            return true;
        }

        // A flat unit square (-0.5 .. 0.5) cut into cells x cells cells, for a shader that bends it onto a sphere (so the bounds are given).
        private static Mesh MakeGridMesh(int cells, string name, Bounds bounds)
        {
            int side = cells + 1;
            var vertices = new Vector3[side * side];
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++) vertices[y * side + x] = new Vector3((float)x / cells - 0.5f, (float)y / cells - 0.5f, 0f);
            var triangles = new int[cells * cells * 6];
            int n = 0;
            for (int y = 0; y < cells; y++)
                for (int x = 0; x < cells; x++)
                {
                    int a = y * side + x;
                    triangles[n++] = a; triangles[n++] = a + side; triangles[n++] = a + side + 1;
                    triangles[n++] = a; triangles[n++] = a + side + 1; triangles[n++] = a + 1;
                }
            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            mesh.bounds = bounds;
            return mesh;
        }

        internal void ReleaseGlow()
        {
            for (int i = 0; i < 2; i++)
            {
                if (_glow[i] != null) UnityEngine.Object.Destroy(_glow[i]);
                _glow[i] = null;
            }
            if (_glowMaterial != null) UnityEngine.Object.Destroy(_glowMaterial);
            if (_glowMesh != null) UnityEngine.Object.Destroy(_glowMesh);
            if (_cursorMesh != null) UnityEngine.Object.Destroy(_cursorMesh);
            _cursorMesh = null;
            _glowMaterial = null;
            _glowMesh = null;
        }

        // ================================================================== rectangles (Text background opacity) and measures

        private void EnsureBack()
        {
            if (_back != null) return;
            int n = 6 * Slots;
            _back = new TextMeshPro[n];
            _backWant = new byte[n];
            _measuredText = new string[n * 2];
            _measuredWidth = new float[n * 2];
            _measuredHeight = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                int slot = FreehandNetSlots.Of(i % Slots);   // (the prefab: 6 owners of PrefabSlots rectangles)
                if (slot >= 0) _backRoot.GetChild(i / Slots * PrefabSlots + slot).TryGetComponent(out _back[i]);
            }
        }

        private void BeginBack(int owner)
        {
            if (_back == null) return;
            for (int i = owner * Slots; i < (owner + 1) * Slots; i++) _backWant[i] = 0;
        }

        private void EndBack(int owner)
        {
            if (_back == null) return;
            for (int i = owner * Slots; i < (owner + 1) * Slots; i++)
            {
                if (_backWant[i] == 0 && _back[i] != null && _back[i].gameObject.activeSelf) _back[i].gameObject.SetActive(false);
            }
        }

        // The width and height (text units, 1 unit = the scale of the object in metres) of the text just placed in t, remembered per cache place. If TextMeshPro refuses
        // (an exception), the width is estimated from the characters and the height is a line.
        internal void Measure(TextMeshPro textMesh, int cache, string label, out float w, out float hgt)
        {
            EnsureBack();
            if (_measuredText[cache] == textMesh.text && _measuredText[cache] != null)
            {
                w = _measuredWidth[cache];
                hgt = _measuredHeight[cache];
                return;
            }
            w = _estimateWidth(label);
            hgt = 0.05f;
            if (_measure != 2)
            {
                try
                {
                    w = textMesh.preferredWidth;
                    hgt = textMesh.preferredHeight;
                    _measure = 1;
                }
                catch (Exception)
                {
                    _measure = 2;
                    w = _estimateWidth(label);
                    hgt = 0.05f;
                }
            }
            _measuredText[cache] = textMesh.text;
            _measuredWidth[cache] = w;
            _measuredHeight[cache] = hgt;
        }

        // Puts the rectangle of this place (owner: 0-1 a hand, 2 + g a ghost): centre q on the sphere, facing rot, wM x hM metres, opacity alpha (0-1). sc is the text scale (the corner radius is 0.2 em).
        internal void PlaceRect(int owner, int slot, Vector3 q, Quaternion rot, float width, float height, float scale, float lift, float radius, float alpha)
        {
            EnsureBack();
            int idx = owner * Slots + slot;
            if (_back[idx] == null) _back[idx] = Copy(_back[idx - idx % Slots], _backRoot, "MenuBackRow" + idx);
            TextMeshPro p = _back[idx];
            if (p == null) return;
            if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
            _backWant[idx] = 1;
            float rf = height > 0.0001f ? Mathf.Min(0.5f, 0.008f * scale / height) : 0f;
            p.color = new Color(rf, 0f, 0f, alpha * Fade);
            p.transform.SetPositionAndRotation(q + (rot * Vector3.back) * lift, rot);
            p.transform.localScale = new Vector3(width, height, radius);
        }

        // ================================================================== knock-out (the current bookmark) and plates

        private void EnsureKnock()
        {
            if (_plate != null) return;
            _plate = new TextMeshPro[2 + Ghosts];
            _plateWant = new byte[2 + Ghosts];
            for (int i = 0; i < 2 + Ghosts; i++)
            {
                _plateRoot.GetChild(i).TryGetComponent(out _plate[i]);
            }
            _knockMat = new Material[Sets];
            _knockGhostMat = new Material[Sets];
            _normalMat = new Material[Sets];
            for (int s = 0; s < Sets; s++)
            {
                _knockMat[s] = FontMaterial(_plateRoot.GetChild(6 + s));
                _knockGhostMat[s] = FontMaterial(_plateRoot.GetChild(6 + Sets + s));
                _normalMat[s] = _texts[TextIndex(s, 0, 0, 0)].fontSharedMaterial;
            }
            _knocked = new byte[_texts.Length];
        }

        // The label of a local bookmark takes (on) or loses (off) the knock-out material.
        internal void SetKnock(int idx, TextMeshPro text, int set, bool on)
        {
            EnsureKnock();
            if ((_knocked[idx] == 1) == on) return;
            _knocked[idx] = on ? (byte)1 : (byte)0;
            text.fontSharedMaterial = on ? _knockMat[set] : _normalMat[set];
        }

        // The knock-out material of a ghost text in this font set.
        internal Material KnockGhostMaterial(int set)
        {
            EnsureKnock();
            return _knockGhostMat[set];
        }

        internal static string Hex2(float v)
        {
            int b = Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);
            return "" + "0123456789abcdef"[b / 16] + "0123456789abcdef"[b % 16];
        }

        // The plate behind a knocked-out label: a rounded rectangle of the label's colour (FreehandMenuPlateRect*.shader, a text of 24 dots bent onto the sphere like the rectangles of the
        // Text background opacity), as big as the label with the padding of those rectangles, at the label's place. idx = hand, or 2 + ghost; cache = where Measure remembers the label's size.
        internal void ShowPlate(int idx, TextMeshPro like, int cache, string label, Color col, float scale, Vector3 pos, Quaternion rot, float lift, float radius)
        {
            EnsureKnock();
            TextMeshPro p = _plate[idx];
            if (p == null) return;
            if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
            float labelWidth, labelHeight;
            Measure(like, cache, label, out labelWidth, out labelHeight);
            float width = (labelWidth + 2f * PlatePad) * scale;
            float height = (labelHeight + 2f * PlatePadV) * scale;
            float bf = _brightFactor();
            float rf = height > 0.0001f ? Mathf.Min(0.5f, 0.008f * scale / height) : 0f;   // the corner radius, as a fraction of the height: 0.2 em
            p.color = new Color(col.r * bf, col.g * bf, col.b * bf, rf);
            p.transform.SetPositionAndRotation(pos + (rot * Vector3.back) * lift, rot);
            p.transform.localScale = new Vector3(width, height, radius);
            _plateWant[idx] = 1;
            if (idx < 2) SetShaderFade(p.renderer, Fade);
        }

        // Before drawing the menu of owner idx (hand, or 2 + ghost): its rectangles and plate are not wanted yet.
        internal void BeginPlate(int idx)
        {
            BeginBack(idx);
            if (_plate != null) _plateWant[idx] = 0;
        }

        // After drawing it: a rectangle or plate nobody asked for is hidden.
        internal void EndPlate(int idx)
        {
            EndBack(idx);
            if (_plate == null || _plateWant[idx] == 1) return;
            if (_plate[idx] != null && _plate[idx].gameObject.activeSelf) _plate[idx].gameObject.SetActive(false);
        }

        // ================================================================== Text shadow

        // The shadow of the font materials is the TextMeshPro underlay. Its values are material properties, so there is one copy of each font material (per font set, local and depth-tested)
        // whose underlay is set when the Text shadow option changes: 0 % = the usual shadow, 100 % = a thick, dark one that looks like an outline. The copies keep the prefab's materials untouched.
        private void EnsureShadow()
        {
            if (_shLocal != null) return;
            EnsureKnock();
            _shLocal = new Material[Sets];
            for (int s = 0; s < Sets; s++) _shLocal[s] = new Material(_normalMat[s]) { name = "MenuShadowLocal" + s };
        }

        // The underlay of a font material for a shadow strength (step 0-20, 5 % each).
        private static void SetShadowStrength(Material m, int step)
        {
            float f = step / 20f;
            m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.6f + 0.4f * f));
            m.SetFloat("_UnderlayOffsetX", 0.5f * (1f - f));
            m.SetFloat("_UnderlayOffsetY", -0.5f * (1f - f));
            m.SetFloat("_UnderlayDilate", 0.1f + 0.45f * f);
            m.SetFloat("_UnderlaySoftness", 0.35f - 0.2f * f);
        }

        // The material the other players' texts of a set loaded from Addressables take from now on: its shadow copy when the shadows are in use (`shadow`).
        internal Material GhostMaterialArrived(int set, Material source, bool shadow)
        {
            if (!shadow) return source;
            if (_shGhost != null && _shGhost[set] != null)
            {
                UnityEngine.Object.Destroy(_shGhost[set]);   // (made from the prefab's stand-in)
                _shGhost[set] = null;
            }
            return GhostShadowMaterial(set, source);
        }

        // The shadow material of the other players' texts for a font set, made from `source` the first time (null before).
        internal Material GhostShadowMaterial(int set, Material source)
        {
            if (_shGhost == null) { _shGhost = new Material[Sets]; _shGhostSrc = new Material[Sets]; }
            if (_shGhost[set] == null && source != null) { _shGhostSrc[set] = source; _shGhost[set] = new Material(source) { name = "MenuShadowGhost" + set }; if (_shApplied >= 0) SetShadowStrength(_shGhost[set], _shApplied); }
            return _shGhost[set];
        }

        // Sets the strength of the other players' shadow materials that exist (the ones made later start with the current strength).
        private void SetGhostShadowStrength(int step)
        {
            if (_shGhost == null) return;
            for (int s = 0; s < Sets; s++) if (_shGhost[s] != null) SetShadowStrength(_shGhost[s], step);
        }

        // Every local text takes the shadow material, at strength `step` (the bookmark that is knocked out keeps its own). False when that step is already applied.
        internal bool ApplyShadow(int step)
        {
            if (_shApplied == step) return false;
            bool first = _shApplied < 0;
            EnsureShadow();
            _shApplied = step;
            for (int s = 0; s < Sets; s++) SetShadowStrength(_shLocal[s], step);
            SetGhostShadowStrength(step);
            if (!first) return true;   // the texts have the materials already: only the values changed
            _shOrig = (Material[])_normalMat.Clone();
            for (int s = 0; s < Sets; s++) _normalMat[s] = _shLocal[s];
            for (int i = 0, iEnd = _texts.Length; i < iEnd; i++)
            {
                if (_texts[i] == null || _knocked[i] == 1) continue;
                int set = i / (2 * 3 * Slots);
                _texts[i].fontSharedMaterial = _shLocal[set];
            }
            return true;
        }

        // Destroys the copies (the menu is destroyed). The texts are children of the prefab, which may outlive the menu: they get the prefab's
        // materials back first, otherwise they would keep pointing at destroyed materials (drawn pink).
        internal void ReleaseShadow(params Transform[] textRoots)
        {
            // the copies for long pages go with this menu: the next one makes its own
            for (int i = 0; i < _made.Count; i++) if (_made[i] != null) { _made[i].SetActive(false); UnityEngine.Object.Destroy(_made[i]); }
            _made.Clear();
            if (_ghostDotMaterial != null) UnityEngine.Object.Destroy(_ghostDotMaterial);
            _ghostDotMaterial = null;
            for (int r = 0; textRoots != null && r < textRoots.Length; r++)
            {
                if (textRoots[r] == null) continue;
                foreach (TextMeshPro t in textRoots[r].GetComponentsInChildren<TextMeshPro>(true))
                {
                    Material m = t.fontSharedMaterial;
                    for (int s = 0; s < Sets; s++)
                    {
                        if (_shLocal != null && m == _shLocal[s] && _shOrig != null) { t.fontSharedMaterial = _shOrig[s]; break; }
                        if (_shGhost != null && m == _shGhost[s] && _shGhostSrc != null) { t.fontSharedMaterial = _shGhostSrc[s]; break; }
                    }
                }
            }
            for (int s = 0; _shLocal != null && s < _shLocal.Length; s++) if (_shLocal[s] != null) UnityEngine.Object.Destroy(_shLocal[s]);
            for (int s = 0; _shGhost != null && s < _shGhost.Length; s++) if (_shGhost[s] != null) UnityEngine.Object.Destroy(_shGhost[s]);
            _shLocal = null;
            _shGhost = null;
        }
    }
}
