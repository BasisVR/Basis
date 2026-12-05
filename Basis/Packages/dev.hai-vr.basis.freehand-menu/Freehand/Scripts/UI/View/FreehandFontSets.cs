using System;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace HVR.Freehand.Internal
{
    // The fonts of Japanese, Korean and Chinese are large (7 to 14 MB each) and are not part of the menu prefab: each of them is a prefab of its own in Addressables
    // (InternalPrefabs/FontSets/, made by FreehandMenuBuilder; group "HVR Freehand Menu Fonts"), loaded the first time a text needs it and released with the menu.
    // Its children are hidden texts that carry the font with its materials, in this order: the local text, the other players' text, the knock-out, the knock-out
    // of the other players' texts. Until a set has arrived, the menu's text objects of that set keep the English font they have in the menu prefab.
    // There are four sets of this kind and five fonts: the Traditional Chinese set is drawn with the Taiwan font, or with the Hong Kong font while the Basis
    // Framework's CJK glyph style is Hong Kong (UseHongKong).
    internal sealed class FreehandFontSets
    {
        private const int First = FreehandTranslations.SetJa;   // the sets loaded this way: Japanese, Korean, Traditional Chinese, Simplified Chinese
        private const int SetCount = 4;
        internal const int FontCount = 5;                        // one per set (in the order of the sets), then Hong Kong
        private const int HongKongFont = 4;
        private static readonly string[] Names = { "Ja", "Ko", "ZhTw", "ZhCn", "ZhHk" };

        internal static string Address(int font) => "HVR.Freehand/FontSet/" + Names[font];

        private static bool OnDemand(int set) => set >= First && set < First + SetCount;

        internal sealed class Set
        {
            internal TMP_FontAsset Font;
            internal Material Text, Ghost, Knock, KnockGhost;
        }

        private const byte NotAsked = 0, Loading = 1, Ready = 2, Failed = 3;

        private readonly byte[] _state = new byte[FontCount];
        private readonly Set[] _fonts = new Set[FontCount];                   // per font: what was loaded
        private readonly AsyncOperationHandle<GameObject>[] _handles = new AsyncOperationHandle<GameObject>[FontCount];
        private readonly bool[] _asked = new bool[SetCount];                  // per set: a text needed it
        private readonly Set[] _inUse = new Set[SetCount];                    // per set: what its texts are drawn with
        private readonly Action<int> _arrived;     // called with the set once it can be used or uses another font (or once it is known that it cannot)
        private bool _released;

        // The Traditional Chinese set is to be drawn with the Hong Kong font (set with UseHongKong).
        internal bool HongKong { get; private set; }

        internal FreehandFontSets(Action<int> arrived)
        {
            _arrived = arrived;
        }

        // The font of a set: the Hong Kong one for Traditional Chinese when that is wanted, unless it could not be loaded.
        private int FontOf(int set) => set == FreehandTranslations.SetZhTw && HongKong && _state[HongKongFont] != Failed ? HongKongFont : set - First;

        // The font and materials the set's texts use, null while there is none (not asked for, still loading, or it could not be loaded).
        internal Set Get(int set) => OnDemand(set) ? _inUse[set - First] : null;

        // What was loaded for a font (0 .. FontCount - 1), whether a set uses it now or not.
        internal Set Loaded(int font) => _fonts[font];

        // True while the texts of the set cannot be drawn yet. False for the sets of the menu prefab, and for a set that could not be loaded (its texts are then drawn as they can be).
        internal bool Waiting(int set) => OnDemand(set) && _inUse[set - First] == null && _state[FontOf(set)] < Ready;

        // Starts loading the set's font, once. Nothing for the sets of the menu prefab.
        internal void Request(int set)
        {
            if (_released || !OnDemand(set)) return;
            _asked[set - First] = true;
            int font = FontOf(set);
            if (_state[font] != NotAsked) return;
            _state[font] = Loading;
            try
            {
                AsyncOperationHandle<GameObject> handle = Addressables.LoadAssetAsync<GameObject>(Address(font));
                _handles[font] = handle;
                handle.Completed += done => OnLoaded(set, font, done);
            }
            catch (Exception e)
            {
                _state[font] = Failed;
                BasisDebug.LogWarning("[Freehand] The font set \"" + Address(font) + "\" could not be asked for: " + e.Message, BasisDebug.LogTag.Language);
                if (font == HongKongFont) Request(set);   // (the Taiwan font instead)
            }
        }

        // Chooses the Hong Kong or the Taiwan font for Traditional Chinese. A set that is needed takes the other font at once if it is loaded; otherwise it is
        // asked for, and the texts keep the font they have until it arrives. Returns false when nothing changed.
        internal bool UseHongKong(bool hongKong)
        {
            if (HongKong == hongKong) return false;
            HongKong = hongKong;
            const int set = FreehandTranslations.SetZhTw;
            if (_asked[set - First]) Apply(set);
            return true;
        }

        // Makes a needed set use the font it should have now, if that is there.
        private void Apply(int set)
        {
            if (_released) return;
            int font = FontOf(set);
            if (_state[font] == NotAsked) Request(set);
            if (_state[font] == Loading) return;
            if (_fonts[font] != null) _inUse[set - First] = _fonts[font];
            _arrived(set);
        }

        private void OnLoaded(int set, int font, AsyncOperationHandle<GameObject> handle)
        {
            if (_released) return;
            try
            {
                Set loaded = handle.Status == AsyncOperationStatus.Succeeded ? Read(handle.Result) : null;
                _fonts[font] = loaded;
                _state[font] = loaded != null ? Ready : Failed;
                if (loaded == null) BasisDebug.LogWarning("[Freehand] The font set \"" + Address(font) + "\" could not be loaded: its texts will miss characters. Build the Addressables content.", BasisDebug.LogTag.Language);
                Apply(set);   // (this font, or the one wanted meanwhile; the Taiwan font if the Hong Kong one failed)
            }
            catch (Exception e)
            {
                BasisDebug.LogError("[Freehand] The font set \"" + Address(font) + "\" arrived but could not be used: " + e, BasisDebug.LogTag.Language);
            }
        }

        private static Set Read(GameObject prefab)
        {
            if (prefab == null || prefab.transform.childCount < 4) return null;
            Transform root = prefab.transform;
            if (!root.GetChild(0).TryGetComponent(out TextMeshPro text) || !root.GetChild(1).TryGetComponent(out TextMeshPro ghost)
                || !root.GetChild(2).TryGetComponent(out TextMeshPro knock) || !root.GetChild(3).TryGetComponent(out TextMeshPro knockGhost)) return null;
            if (text.font == null) return null;
            return new Set { Font = text.font, Text = text.fontSharedMaterial, Ghost = ghost.fontSharedMaterial, Knock = knock.fontSharedMaterial, KnockGhost = knockGhost.fontSharedMaterial };
        }

        // The menu is destroyed: its texts no longer use these fonts (FreehandMenuView.Release sees to that first).
        internal void Release()
        {
            _released = true;
            for (int i = 0; i < SetCount; i++) _inUse[i] = null;
            for (int i = 0; i < FontCount; i++)
            {
                _fonts[i] = null;
                if (_handles[i].IsValid()) Addressables.Release(_handles[i]);
                _handles[i] = default;
            }
        }

        // ---- which sets draw a character the English font does not have ----

        private static readonly int[] Han = { FreehandTranslations.SetJa, FreehandTranslations.SetZhTw, FreehandTranslations.SetZhCn };
        private static readonly int[] HanHongKong = { FreehandTranslations.SetZhTw, FreehandTranslations.SetZhCn, FreehandTranslations.SetJa };
        private static readonly int[] Hangul = { FreehandTranslations.SetKo };
        private static readonly int[] Symbols = { FreehandTranslations.SetJa };

        // The sets to try, in order, for a character: null for a character none of them is there for (Latin, the scripts drawn with the Basis Framework's fonts, emoji).
        internal int[] SetsFor(char c)
        {
            if (c < 0x0370) return null;
            if (c < 0x0530) return Symbols;                                                       // Greek, Cyrillic (a text without a language tag)
            if (c < 0x1100) return null;
            if (c < 0x1200 || (c >= 0x3130 && c < 0x3190) || (c >= 0xA960 && c < 0xA980) || (c >= 0xAC00 && c < 0xD800) || (c >= 0xFFA0 && c < 0xFFE0)) return Hangul;
            if (c >= 0x2000 && c < 0x2C00) return Symbols;                                       // punctuation, arrows, shapes, stars
            if ((c >= 0x2E80 && c < 0xA4D0) || (c >= 0xF900 && c < 0xFB00) || (c >= 0xFE30 && c < 0xFE50) || (c >= 0xFF00 && c < 0xFFF0)) return HongKong ? HanHongKong : Han;   // kana, Chinese characters, full-width forms
            if (c >= 0xD840 && c < 0xD880) return HongKong ? HanHongKong : Han;                  // the rare Chinese characters beyond the first 65536
            return null;
        }
    }
}
