using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Basis.BasisUI
{
    [AutoStaticsCleanup]
    public static partial class BasisTrustedUrls
    {
        internal const string DefaultsAddress = "BasisDefaultTrustedUrls";
        [NoAutoStaticsCleanup] private static readonly string[] BuiltInSchemes = { "https://", "rtsp://", "rtspt://", "rtmp://" };

        private const string FileName = "trustedUrls.json";
        private const string LegacyFileName = "trustedVideoUrls.json";
        private static readonly string FilePath = Path.Combine(Application.persistentDataPath, FileName);
        private static readonly string LegacyFilePath = Path.Combine(Application.persistentDataPath, LegacyFileName);

        private static HashSet<string> _builtInUrls;
        private static HashSet<string> _userUrls;
        private static readonly Dictionary<string, UrlPattern> _patterns = new Dictionary<string, UrlPattern>(StringComparer.Ordinal);

        public static event Action OnListChanged;

        [Serializable]
        private class TrustedUrlData
        {
            public List<string> urls = new List<string>();
        }

        private static void EnsureCache()
        {
            if (_userUrls != null) return;

            _builtInUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            LoadBuiltIns();

            _userUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!File.Exists(FilePath) && File.Exists(LegacyFilePath))
            {
                try { File.Move(LegacyFilePath, FilePath); }
                catch (Exception e) { BasisDebug.LogError($"[BasisTrustedUrls] Failed to migrate {LegacyFilePath} to {FilePath}: {e}"); }
            }

            if (!File.Exists(FilePath)) return;

            bool rewrite = false;
            try
            {
                string json = File.ReadAllText(FilePath);
                TrustedUrlData data = JsonUtility.FromJson<TrustedUrlData>(json);
                if (data?.urls != null)
                {
                    for (int i = 0; i < data.urls.Count; i++)
                    {
                        string url = data.urls[i];
                        if (string.IsNullOrEmpty(url)) continue;
                        if (!url.StartsWith("https://")) continue;
                        // Older builds baked the built-in defaults into this file. Drop any
                        // entry already covered by a built-in so it isn't shown as user-added,
                        // and rewrite the file once to clean it up.
                        if (_builtInUrls.Contains(url)) { rewrite = true; continue; }
                        if (!_userUrls.Add(url)) rewrite = true;
                    }
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"[BasisTrustedUrls] Failed to load {FilePath}: {e}");
            }

            if (rewrite && _builtInUrls.Count > 0) Save();
        }

        private static void LoadBuiltIns()
        {
            BasisDefaultTrustedUrlsAsset defaults = LoadDefaults();
            if (defaults == null || defaults.Urls == null) return;
            foreach (string url in defaults.Urls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                if (!Array.Exists(BuiltInSchemes, s => url.StartsWith(s, StringComparison.Ordinal))) continue;
                _builtInUrls.Add(url);
            }
        }

        private static void Save()
        {
            try
            {
                TrustedUrlData data = new TrustedUrlData();
                data.urls.AddRange(_userUrls);
                string json = JsonUtility.ToJson(data, true);
                Basis.Scripts.Common.BasisDataStore.WriteAllTextAtomic(FilePath, json);
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"[BasisTrustedUrls] Failed to save {FilePath}: {e}");
            }
            OnListChanged?.Invoke();
        }

        public static bool IsTrusted(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            EnsureCache();
            return Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && (AnyMatches(uri, _builtInUrls) || AnyMatches(uri, _userUrls));
        }

        private static bool AnyMatches(Uri uri, HashSet<string> trustedUrls)
        {
            foreach (string trustedUrl in trustedUrls)
            {
                if (!_patterns.TryGetValue(trustedUrl, out UrlPattern pattern))
                {
                    pattern = UrlPattern.Parse(trustedUrl);
                    _patterns[trustedUrl] = pattern;
                }
                if (pattern != null && pattern.Matches(uri))
                {
                    return true;
                }
            }
            return false;
        }

        // Matched per URL component, never against the raw string: a single regex over the whole
        // URL lets '*' swallow the '/', '?' and '#' delimiters.
        private sealed class UrlPattern
        {
            private string scheme, host, path;
            private Regex hostMatch, pathMatch;

            public static UrlPattern Parse(string pattern)
            {
                int schemeEnd = pattern.IndexOf("://", StringComparison.Ordinal);
                if (schemeEnd <= 0)
                {
                    return null;
                }
                int hostStart = schemeEnd + 3;
                int hostEnd = pattern.IndexOf('/', hostStart);
                string host = hostEnd < 0 ? pattern.Substring(hostStart) : pattern.Substring(hostStart, hostEnd - hostStart);
                if (host.Length == 0)
                {
                    return null;
                }
                return new UrlPattern { scheme = pattern.Substring(0, schemeEnd), host = host, path = hostEnd < 0 ? string.Empty : pattern.Substring(hostEnd) };
            }

            public bool Matches(Uri uri)
            {
                if (!string.Equals(uri.Scheme, scheme, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                hostMatch ??= Component(host, "[^/?#]*");
                if (!hostMatch.IsMatch(uri.Host))
                {
                    return false;
                }
                if (path.Length == 0)
                {
                    return true;
                }
                pathMatch ??= Component(path, "[\\s\\S]*");
                return pathMatch.IsMatch(uri.PathAndQuery + uri.Fragment);
            }

            private static Regex Component(string pattern, string wildcard) => new Regex("^" + Regex.Escape(pattern).Replace("\\*", wildcard) + "$", RegexOptions.IgnoreCase);
        }

        public static void Add(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (!url.StartsWith("https://")) return;
            EnsureCache();
            if (_builtInUrls.Contains(url)) return;
            if (_userUrls.Add(url))
                Save();
        }

        public static void AddDomain(Uri uri)
        {
            if (uri == null || string.IsNullOrEmpty(uri.Host)) return;
            string host = uri.Host;
            if (uri.HostNameType != UriHostNameType.Dns)
            {
                Add(uri.Scheme + "://" + host + "/*");
                return;
            }
            string[] parts = host.Split('.');
            int keep = parts.Length >= 3 && parts[parts.Length - 1].Length == 2 && parts[parts.Length - 2].Length <= 3 ? 3 : Math.Min(2, parts.Length);
            string domain = string.Join(".", parts, parts.Length - keep, keep);
            Add(uri.Scheme + "://" + domain + "/*");
            Add(uri.Scheme + "://*." + domain + "/*");
        }

        public static void Remove(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            EnsureCache();
            if (_userUrls.Remove(url))
            {
                _patterns.Clear();
                Save();
            }
        }

        public static List<string> GetAll()
        {
            EnsureCache();
            List<string> all = new List<string>(_builtInUrls.Count + _userUrls.Count);
            all.AddRange(_builtInUrls);
            all.AddRange(_userUrls);
            return all;
        }

        public static List<string> GetBuiltIn()
        {
            EnsureCache();
            return new List<string>(_builtInUrls);
        }

        public static List<string> GetUserAdded()
        {
            EnsureCache();
            return new List<string>(_userUrls);
        }

        public static void ClearAll()
        {
            EnsureCache();
            if (_userUrls.Count == 0) return;
            _userUrls.Clear();
            _patterns.Clear();
            Save();
        }

        public static void Reset()
        {
            ClearAll();
        }

        private static BasisDefaultTrustedUrlsAsset LoadDefaults()
        {
            AsyncOperationHandle<BasisDefaultTrustedUrlsAsset> handle =
                Addressables.LoadAssetAsync<BasisDefaultTrustedUrlsAsset>(DefaultsAddress);
            BasisDefaultTrustedUrlsAsset asset = handle.WaitForCompletion();
            if (asset == null)
            {
                BasisDebug.LogError($"[BasisTrustedUrls] Could not load defaults asset at address \"{DefaultsAddress}\".");
            }
            return asset;
        }

        public static void InvalidateCache()
        {
            _builtInUrls = null;
            _userUrls = null;
            _patterns.Clear();
        }
    }
}
