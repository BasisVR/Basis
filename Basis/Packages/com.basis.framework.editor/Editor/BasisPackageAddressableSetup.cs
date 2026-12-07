using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Basis.Editor
{
    /// <summary>
    /// Registers the Addressables a package declares in a <c>BasisAddressables.json</c> next to its package.json.
    ///
    /// <para>Addressable entries live in the project's AddressableAssetsData, not in the package, so a package that is
    /// removed and added again (or installed into a new project) would otherwise lose its addresses. Each entry names an
    /// asset path relative to the file, the address to give it, the group it goes in and its labels. Entries that already
    /// exist are left where they are, so moving one to another group by hand sticks.</para>
    ///
    /// <code>
    /// { "entries": [ { "path": "Prefabs/ScreenShare.prefab", "address": "Screen Share", "group": "Basis Foundation Assets", "labels": [] } ] }
    /// </code>
    ///
    /// <para>Runs once per editor session and whenever a <c>BasisAddressables.json</c> is imported.</para>
    /// </summary>
    public sealed class BasisPackageAddressableSetup : AssetPostprocessor
    {
        public const string FileName = "BasisAddressables.json";
        private const string SessionKey = "Basis.PackageAddressables.Registered";
        private const string DefaultGroup = "Basis Foundation Assets";

        [Serializable]
        private sealed class Manifest
        {
            public Entry[] entries;
        }

        [Serializable]
        private sealed class Entry
        {
            public string path;
            public string address;
            public string group;
            public string[] labels;
        }

        [InitializeOnLoadMethod]
        private static void RegisterOncePerSession()
        {
            if (SessionState.GetBool(SessionKey, false))
            {
                return;
            }
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    return;
                }
                SessionState.SetBool(SessionKey, true);
                Register(logEach: false);
            };
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            for (int i = 0; i < imported.Length; i++)
            {
                if (IsManifest(imported[i]))
                {
                    EditorApplication.delayCall += () => Register(logEach: false);
                    return;
                }
            }
            for (int i = 0; i < moved.Length; i++)
            {
                if (IsManifest(moved[i]))
                {
                    EditorApplication.delayCall += () => Register(logEach: false);
                    return;
                }
            }
        }

        [MenuItem("Basis/Settings/Addressables/Register Package Addressables", false, 442)]
        public static void RegisterMenu()
        {
            int count = Register(logEach: true);
            Debug.Log($"[BasisAddressables] Registered {count} package Addressable entr{(count == 1 ? "y" : "ies")}.");
        }

        private static bool IsManifest(string path)
        {
            return string.Equals(Path.GetFileName(path), FileName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Adds every missing entry the project's BasisAddressables.json files declare. Returns how many it added.</summary>
        public static int Register(bool logEach)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null)
            {
                return 0;
            }

            int added = 0;
            string[] found = AssetDatabase.FindAssets("BasisAddressables t:TextAsset");
            for (int i = 0; i < found.Length; i++)
            {
                string manifestPath = AssetDatabase.GUIDToAssetPath(found[i]);
                if (!IsManifest(manifestPath))
                {
                    continue;
                }
                added += RegisterManifest(settings, manifestPath, logEach);
            }

            if (added > 0)
            {
                settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, postEvent: true, settingsModified: true);
                AssetDatabase.SaveAssets();
            }
            return added;
        }

        private static int RegisterManifest(AddressableAssetSettings settings, string manifestPath, bool logEach)
        {
            Manifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            }
            catch (Exception ex)
            {
                Debug.LogError($"[BasisAddressables] {manifestPath} could not be read: {ex.Message}");
                return 0;
            }
            if (manifest?.entries == null)
            {
                return 0;
            }

            string folder = Path.GetDirectoryName(manifestPath).Replace('\\', '/');
            int added = 0;
            for (int i = 0; i < manifest.entries.Length; i++)
            {
                Entry entry = manifest.entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.path) || string.IsNullOrEmpty(entry.address))
                {
                    continue;
                }
                string assetPath = folder + "/" + entry.path.Replace('\\', '/').TrimStart('/');
                string guid = AssetDatabase.AssetPathToGUID(assetPath);
                if (string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)))
                {
                    Debug.LogWarning($"[BasisAddressables] {manifestPath} lists {entry.path}, which isn't in the project.");
                    continue;
                }
                if (settings.FindAssetEntry(guid) != null)
                {
                    continue;
                }

                string groupName = string.IsNullOrEmpty(entry.group) ? DefaultGroup : entry.group;
                AddressableAssetGroup group = settings.FindGroup(groupName)
                    ?? BasisAddressableGroups.GetOrCreate(settings, groupName, BundledAssetGroupSchema.BundlePackingMode.PackTogether);
                if (group == null)
                {
                    Debug.LogError($"[BasisAddressables] Could not create Addressable group \"{groupName}\" for {assetPath}.");
                    continue;
                }

                AddressableAssetEntry created = settings.CreateOrMoveEntry(guid, group, readOnly: false, postEvent: false);
                if (created == null)
                {
                    continue;
                }
                created.SetAddress(entry.address, postEvent: false);
                if (entry.labels != null)
                {
                    for (int l = 0; l < entry.labels.Length; l++)
                    {
                        if (!string.IsNullOrEmpty(entry.labels[l]))
                        {
                            created.SetLabel(entry.labels[l], enable: true, force: true, postEvent: false);
                        }
                    }
                }
                added++;
                if (logEach)
                {
                    Debug.Log($"[BasisAddressables] Registered {assetPath} as \"{entry.address}\" in {groupName}.");
                }
            }
            return added;
        }
    }
}
