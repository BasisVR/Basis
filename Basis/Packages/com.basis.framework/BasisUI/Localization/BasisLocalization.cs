using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Basis.Localization;
using Basis.Scripts.Settings;

namespace Basis.BasisUI
{
    /// <summary>
    /// Lightweight key-value localization for Basis UI.
    ///
    /// Language JSON files are loaded via Addressables using the
    /// <see cref="LanguageLabel"/> label and use the same KeyValue list format
    /// as BasisSettingsSystem, so they round-trip through
    /// UnityEngine.JsonUtility without custom parsing. Going through Addressables
    /// (instead of File.IO against StreamingAssets) is required because on
    /// Android the APK packs StreamingAssets into a compressed archive and
    /// Directory.GetFiles silently returns nothing — language discovery was
    /// broken on mobile builds.
    ///
    /// Any package — not just com.basis.framework — can contribute strings:
    /// every JSON tagged with the <see cref="LanguageLabel"/> label is loaded,
    /// and files that share a <c>code</c> are merged by key into one table, so a
    /// package ships its own <c>{code}.json</c> with namespaced keys and
    /// <see cref="Get(string)"/> resolves them from the same flat namespace. No
    /// per-package API is needed; <see cref="Get(string)"/> is not specialized.
    ///
    /// Japanese (and other CJK languages) require a TMP font asset that includes
    /// the relevant glyph set. The default Basis TMP font only ships with Latin
    /// characters, so a CJK-capable fallback font must be assigned to
    /// TMP_Settings.fallbackFontAssets (or to the individual text labels) for
    /// translated strings to render correctly.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisLocalization
    {
        public const string DefaultLanguage = "en";
        public const string LanguageLabel = "language";

        private static readonly Dictionary<string, string> _fallback = new();
        private static readonly Dictionary<string, string> _current = new();
        private static readonly Dictionary<string, Dictionary<string, string>> _allTables = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<LanguageOption> _available = new();
        private static readonly HashSet<string> _missingKeys = new();

        private static bool _initialized;
        private static string _currentLanguage = DefaultLanguage;
        private static LanguageAssets _deferredTables;

        /// <summary>
        /// When enabled, every key that falls all the way through to the raw-key
        /// return path is recorded in <see cref="MissingKeys"/>. The editor
        /// window reads this to highlight unconfigured strings at runtime; no-op
        /// cost in release builds is one branch per Get call.
        /// </summary>
        public static bool TrackMissingKeys = true;

        /// <summary>
        /// Keys that were requested via <see cref="Get(string)"/> but had no
        /// value in either the active or fallback language. Populated only
        /// when <see cref="TrackMissingKeys"/> is true.
        /// </summary>
        public static IReadOnlyCollection<string> MissingKeys => _missingKeys;

        /// <summary>
        /// Clears the <see cref="MissingKeys"/> set. Useful after fixing a
        /// batch of translations so the next runtime pass starts clean.
        /// </summary>
        public static void ClearMissingKeys() => _missingKeys.Clear();

        /// <summary>
        /// Keys loaded from the active language table. Does not include
        /// fallback-only keys; use <see cref="GetFallbackKeys"/> for that.
        /// Intended for editor tooling.
        /// </summary>
        public static IReadOnlyCollection<string> GetActiveKeys() => _current.Keys;

        /// <summary>
        /// Keys loaded from the English fallback table. Intended for editor
        /// tooling that wants to compute "missing from translation" diffs.
        /// </summary>
        public static IReadOnlyCollection<string> GetFallbackKeys() => _fallback.Keys;

        /// <summary>
        /// Fires whenever the active language changes. UI code that caches
        /// resolved strings can re-resolve in response.
        /// </summary>
        public static event Action OnLanguageChanged;

        /// <summary>
        /// Current active language code (e.g. "en", "ja").
        /// </summary>
        public static string CurrentLanguage => _currentLanguage;

        /// <summary>
        /// Display metadata for a language that has a JSON file on disk.
        /// </summary>
        public readonly struct LanguageOption
        {
            public readonly string Code;
            public readonly string NativeName;

            public LanguageOption(string code, string nativeName)
            {
                Code = code;
                NativeName = nativeName;
            }
        }

        /// <summary>
        /// Languages discovered on disk. Always includes English as the first
        /// entry (from the embedded fallback) even if the file is missing.
        /// </summary>
        public static IReadOnlyList<LanguageOption> Available
        {
            get
            {
                EnsureDeferredTables();
                return _available;
            }
        }
        /// <summary>
        /// Loads the fallback (English) table and selects the active language.
        /// On first run (no persisted "language" key) the OS locale is probed
        /// via <see cref="Application.systemLanguage"/>; on subsequent runs the
        /// user's saved choice is honored even if it differs from the OS.
        /// Safe to call more than once — subsequent calls are no-ops.
        /// </summary>
        public static void Initialize()
        {
            if(BasisSettingsSystem.SettingsLoaded == false)
            {
                BasisSettingsSystem.LoadAllSettings();
            }
            BasisSettingsDefaults.Language.LoadBindingValue();
            string languageCode = BasisSettingsDefaults.Language.RawValue;

            if (_initialized)
            {
                return;
            }
            _initialized = true;
            if (!Basis.Scripts.Platform.BasisWebAddressables.IsReady)
            {
                InitializeWhenContentReady();
                return;
            }
            LoadAllTables(languageCode);
          //  BasisDebug.Log($"Loading Langauge {languageCode}", BasisDebug.LogTag.Language);
            if (string.IsNullOrEmpty(languageCode))
            {
                languageCode = DetectSystemLanguage();

                BasisDebug.Log($"Detecting Language as no Language Has Been Saved Setting to {languageCode}", BasisDebug.LogTag.Language);
                BasisSettingsDefaults.Language.SetValue(languageCode);
            }
            LoadLanguage(languageCode);
        }

        private static async void InitializeWhenContentReady()
        {
            await Basis.Scripts.Platform.BasisWebAddressables.WhenReady();
            _initialized = false;
            Initialize();
        }

        /// <summary>
        /// Maps <see cref="Application.systemLanguage"/> to one of the
        /// language codes found in the Addressable catalog. Unknown or
        /// unavailable system languages fall back to <see cref="DefaultLanguage"/>,
        /// so dropping a new language file into the Addressable Languages
        /// folder is enough to make auto-detection pick it up.
        /// </summary>
        private static string DetectSystemLanguage()
        {
            EnsureDeferredTables();
            int CodeCount = _available.Count;
            List<string> codes = new(CodeCount);
            for (int i = 0; i < CodeCount; i++)
            {
                codes.Add(_available[i].Code);
            }
            return BasisLocalizationCore.ResolveSystemLanguage(Application.systemLanguage, codes, DefaultLanguage);
        }

        /// <summary>
        /// Switches the active language, loads its table, persists the choice,
        /// and fires <see cref="OnLanguageChanged"/>.
        /// </summary>
        public static void LoadLanguage(string languageCode)
        {
            LoadLanguage(languageCode, notify: true);
        }

        private static void LoadLanguage(string languageCode, bool notify)
        {
            if (!_initialized)
            {
                Initialize();
            }

            if (string.IsNullOrEmpty(languageCode))
            {
                languageCode = DefaultLanguage;
                BasisDebug.Log($"Submitted Empty Language Code Falled Back to  {DefaultLanguage}", BasisDebug.LogTag.Language);
            }
            if (!_allTables.ContainsKey(languageCode))
            {
                EnsureDeferredTables();
            }
            _current.Clear();
            if (!string.Equals(languageCode, DefaultLanguage, StringComparison.OrdinalIgnoreCase))
            {
                if (_allTables.TryGetValue(languageCode, out Dictionary<string, string> table))
                {
                    foreach (KeyValuePair<string, string> kv in table)
                    {
                        _current[kv.Key] = kv.Value;
                    }
                }
                else
                {
                    BasisDebug.LogError($"Language table not loaded for code \"{languageCode}\" — falling back to English. Check that the JSON file is in an Addressable group with the \"{LanguageLabel}\" label and that the Addressables content has been built.", BasisDebug.LogTag.Language);
                    languageCode = DefaultLanguage;
                }
            }

            _currentLanguage = languageCode;
            BasisLoadStage.SetTranslations(key => TryGet(key, out string text) ? text : null);
            if (notify)
            {
                try
                {
                    OnLanguageChanged?.Invoke();
                }
                catch (Exception e)
                {
                    BasisDebug.LogError($"OnLanguageChanged handler threw: {e}", BasisDebug.LogTag.Language);
                }
            }
        }

        /// <summary>
        /// Resolves a key to the active language. Falls back to English, then
        /// to the key itself so missing translations are visible instead of
        /// silently blank.
        /// </summary>
        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            if (!_initialized)
            {
                Initialize();
            }

            if (_current.TryGetValue(key, out string translated) && !string.IsNullOrEmpty(translated))
            {
                return translated;
            }

            if (_fallback.TryGetValue(key, out string fallback) && !string.IsNullOrEmpty(fallback))
            {
                return fallback;
            }

            if (TrackMissingKeys)
            {
                _missingKeys.Add(key);
            }

            return key;
        }

        /// <summary>
        /// Resolves a key only if it actually exists, without the raw-key
        /// fallback and without recording a miss. For optional strings — a
        /// per-option dropdown tooltip, for instance — where "absent" is a
        /// normal answer rather than a broken translation.
        /// </summary>
        public static bool TryGet(string key, out string value)
        {
            value = null;

            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            if (!_initialized)
            {
                Initialize();
            }

            if (_current.TryGetValue(key, out string translated) && !string.IsNullOrEmpty(translated))
            {
                value = translated;
                return true;
            }

            if (_fallback.TryGetValue(key, out string fallback) && !string.IsNullOrEmpty(fallback))
            {
                value = fallback;
                return true;
            }

            return false;
        }

        public static bool TryFindKey(string text, out string key)
        {
            key = null;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            if (!_initialized)
            {
                Initialize();
            }

            string same = null;
            foreach (KeyValuePair<string, string> entry in _current)
            {
                if (ReferenceEquals(entry.Value, text))
                {
                    key = entry.Key;
                    return true;
                }
                if (string.Equals(entry.Value, text, StringComparison.Ordinal) && (same == null || string.CompareOrdinal(entry.Key, same) < 0)) same = entry.Key;
            }
            foreach (KeyValuePair<string, string> entry in _fallback)
            {
                if (ReferenceEquals(entry.Value, text))
                {
                    key = entry.Key;
                    return true;
                }
                if (!string.Equals(entry.Value, text, StringComparison.Ordinal) || (same != null && string.CompareOrdinal(entry.Key, same) >= 0)) continue;
                if (_current.TryGetValue(entry.Key, out string translated) && !string.IsNullOrEmpty(translated)) continue;
                same = entry.Key;
            }

            key = same;
            return key != null;
        }

        public static string GetLayerName(int layer)
        {
            string name = LayerMask.LayerToName(layer);
            if (string.IsNullOrEmpty(name)) return name;
            string compact = name.Replace(" ", string.Empty);
            string suffix = compact.ToUpperInvariant() == compact ? compact.ToLowerInvariant() : char.ToLowerInvariant(compact[0]) + compact.Substring(1);
            return TryGet("ui.layer." + suffix, out string label) ? label : name;
        }

        /// <summary>
        /// Formatted variant of <see cref="Get(string)"/>. Uses the
        /// invariant culture so numeric formatting stays consistent with the
        /// rest of BasisSettingsSystem.
        /// </summary>
        public static string Get(string key, params object[] args)
        {
            string template = Get(key);
            return BasisLocalizationCore.Format(template, args);
        }

        /// <summary>
        /// Loads every language TextAsset tagged with the
        /// <see cref="LanguageLabel"/> Addressable label, parses each, and
        /// caches the resulting tables plus the available-language dropdown.
        ///
        /// <para>Uses <c>WaitForCompletion</c> intentionally: language data is
        /// local, tiny, and must be ready before any UI renders. The content
        /// is copied into managed dictionaries so the Addressable handle is
        /// released immediately after parsing.</para>
        /// </summary>
        private static void LoadAllTables(string languageCode)
        {
            _allTables.Clear();
            _fallback.Clear();
            _available.Clear();
            _deferredTables = null;

            // English is always present even if its asset is missing, so
            // Get(key) falls back to the raw key instead of returning empty.
            _available.Add(new LanguageOption(DefaultLanguage, "English"));

            AsyncOperationHandle<IList<TextAsset>> handle = Application.platform == RuntimePlatform.WebGLPlayer
                ? Basis.Scripts.Platform.BasisWebAddressables.LoadPreloadedAssetsNow<TextAsset>(LanguageLabel)
                : Addressables.LoadAssetsAsync<TextAsset>(LanguageLabel, null);
            IList<TextAsset> assets;
            try
            {
                assets = handle.WaitForCompletion();
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"Failed to load language Addressables (label \"{LanguageLabel}\"): {e}", BasisDebug.LogTag.Language);
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
                return;
            }

            if (handle.Status != AsyncOperationStatus.Succeeded || assets == null || assets.Count == 0)
            {
                BasisDebug.LogError($"No assets found for Addressable label \"{LanguageLabel}\". Run \"Basis/Settings/Localization/Register Languages as Addressable\" and rebuild Addressables content.", BasisDebug.LogTag.Language);
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
                return;
            }

            // TextAsset.text re-decodes the whole byte blob on every access — read exactly once per file.
            int assetCount = assets.Count;
            var texts = new string[assetCount];
            var deferredTexts = new string[assetCount];
            var deferredBytes = new byte[assetCount][];
            var tables = new LanguageAssets(assetCount);
            for (int i = 0; i < assetCount; i++)
            {
                TextAsset asset = assets[i];
                if (asset == null)
                {
                    continue;
                }
                tables.Names[i] = asset.name;
                if (IsStartupLanguage(asset.name, languageCode))
                {
                    texts[i] = asset.text;
                    continue;
                }
                tables.Deferred[i] = true;
                byte[] bytes = asset.bytes;
                if (bytes.Length > 0 && bytes[0] == (byte)'{')
                {
                    deferredBytes[i] = bytes;
                }
                else
                {
                    deferredTexts[i] = asset.text;
                }
            }
            Addressables.Release(handle);

            BasisTasks.For(0, assetCount, i =>
            {
                if (!tables.Deferred[i])
                {
                    ParseTable(tables, i, texts[i]);
                }
            });

            if (!tables.CodesMatchNames(false))
            {
                ParseDeferred(tables, deferredTexts, deferredBytes);
                MergeTables(tables, false, true);
                RebuildAvailable(tables);
                return;
            }

            MergeTables(tables, false, false);
            tables.Pending = BasisTasks.Run(() => ParseDeferred(tables, deferredTexts, deferredBytes));
            _deferredTables = tables;
        }

        private sealed class LanguageAssets
        {
            public readonly string[] Names;
            public readonly bool[] Deferred;
            public readonly BasisLanguageTable[] Parsed;
            public readonly Dictionary<string, string>[] Built;
            public System.Threading.Tasks.Task Pending;

            public LanguageAssets(int count)
            {
                Names = new string[count];
                Deferred = new bool[count];
                Parsed = new BasisLanguageTable[count];
                Built = new Dictionary<string, string>[count];
            }

            public bool CodesMatchNames(bool deferred)
            {
                for (int i = 0; i < Names.Length; i++)
                {
                    if (Deferred[i] == deferred && Parsed[i] != null && !string.Equals(Parsed[i].code, Names[i], StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        private static bool IsStartupLanguage(string assetName, string languageCode)
        {
            return string.Equals(assetName, DefaultLanguage, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(languageCode) && string.Equals(assetName, languageCode, StringComparison.OrdinalIgnoreCase));
        }

        private static void ParseDeferred(LanguageAssets tables, string[] deferredTexts, byte[][] deferredBytes)
        {
            BasisTasks.For(0, tables.Names.Length, i =>
            {
                if (!tables.Deferred[i])
                {
                    return;
                }
                string text = deferredBytes[i] != null ? System.Text.Encoding.UTF8.GetString(deferredBytes[i]) : deferredTexts[i];
                deferredBytes[i] = null;
                deferredTexts[i] = null;
                ParseTable(tables, i, text);
            });
        }

        private static void ParseTable(LanguageAssets tables, int index, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            BasisLanguageTable parsed;
            try
            {
                parsed = JsonUtility.FromJson<BasisLanguageTable>(text);
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"Failed to parse language asset \"{tables.Names[index]}\": {e}", BasisDebug.LogTag.Language);
                return;
            }

            if (parsed == null || string.IsNullOrEmpty(parsed.code))
            {
                return;
            }

            Dictionary<string, string> table = new(parsed.entries?.Count ?? 0);
            if (parsed.entries != null)
            {
                for (int j = 0; j < parsed.entries.Count; j++)
                {
                    BasisLanguageEntry entry = parsed.entries[j];
                    if (entry == null || string.IsNullOrEmpty(entry.key))
                    {
                        continue;
                    }

                    table[entry.key] = entry.value ?? string.Empty;
                }
            }

            parsed.entries = null;
            tables.Parsed[index] = parsed;
            tables.Built[index] = table;
        }

        private static void MergeTables(LanguageAssets tables, bool deferred, bool all)
        {
            for (int Index = 0; Index < tables.Names.Length; Index++)
            {
                if (!all && tables.Deferred[Index] != deferred)
                {
                    continue;
                }

                BasisLanguageTable parsed = tables.Parsed[Index];
                Dictionary<string, string> table = tables.Built[Index];
                if (parsed == null || table == null)
                {
                    continue;
                }

                if (!_allTables.TryGetValue(parsed.code, out Dictionary<string, string> merged))
                {
                    merged = new Dictionary<string, string>(table.Count);
                    _allTables[parsed.code] = merged;
                }
                foreach (KeyValuePair<string, string> kv in table)
                {
                    merged[kv.Key] = kv.Value;
                }

                if (string.Equals(parsed.code, DefaultLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (KeyValuePair<string, string> kv in table)
                    {
                        _fallback[kv.Key] = kv.Value;
                    }
                }
            }
        }

        private static void RebuildAvailable(LanguageAssets tables)
        {
            _available.Clear();
            _available.Add(new LanguageOption(DefaultLanguage, "English"));
            for (int Index = 0; Index < tables.Names.Length; Index++)
            {
                BasisLanguageTable parsed = tables.Parsed[Index];
                if (parsed == null || string.Equals(parsed.code, DefaultLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool alreadyListed = false;
                for (int a = 0; a < _available.Count; a++)
                {
                    if (string.Equals(_available[a].Code, parsed.code, StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyListed = true;
                        break;
                    }
                }
                if (!alreadyListed)
                {
                    string nativeName = string.IsNullOrEmpty(parsed.nativeName) ? parsed.code : parsed.nativeName;
                    _available.Add(new LanguageOption(parsed.code, nativeName));
                }
            }
        }

        private static void EnsureDeferredTables()
        {
            LanguageAssets tables = _deferredTables;
            if (tables == null)
            {
                return;
            }
            _deferredTables = null;

            try
            {
                tables.Pending.Wait();
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"Failed to parse deferred language assets: {e}", BasisDebug.LogTag.Language);
                return;
            }

            if (tables.CodesMatchNames(true))
            {
                MergeTables(tables, true, false);
                RebuildAvailable(tables);
                return;
            }

            _allTables.Clear();
            _fallback.Clear();
            MergeTables(tables, false, true);
            RebuildAvailable(tables);
            LoadLanguage(_currentLanguage, notify: true);
        }
    }
}
