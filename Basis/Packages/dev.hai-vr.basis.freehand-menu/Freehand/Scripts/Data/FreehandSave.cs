using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // The menu's own small file store (replaces BasisSaveShim): persistentDataPath/HVR.Freehand/<store>/<slot>.bin. A slot is written to a temporary file first and then moved over
    // the old one, so a crash never leaves half a file. Names are limited to letters, digits, '-' and '_'; anything else is replaced by '_'.
    internal static class FreehandSave
    {
        private const string RootFolder = "HVR.Freehand";
        private const string Extension = ".bin";
        internal const int MaxSlotBytes = 256 * 1024;

        internal static bool Save(string store, string slot, byte[] data)
        {
            string file = SlotFile(store, slot);
            if (file == null || data == null || data.Length > MaxSlotBytes) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string temp = file + ".tmp";
                File.WriteAllBytes(temp, data);
                if (File.Exists(file)) File.Delete(file);
                File.Move(temp, file);
                return true;
            }
            catch (Exception e)
            {
                BasisDebug.LogWarning("[Freehand] Could not save " + slot + ": " + e.Message, BasisDebug.LogTag.Core);
                return false;
            }
        }

        /// <summary>The bytes of the slot, or null when it does not exist or cannot be read.</summary>
        internal static byte[] Load(string store, string slot)
        {
            string file = SlotFile(store, slot);
            if (file == null || !File.Exists(file)) return null;
            try
            {
                return File.ReadAllBytes(file);
            }
            catch (Exception e)
            {
                BasisDebug.LogWarning("[Freehand] Could not load " + slot + ": " + e.Message, BasisDebug.LogTag.Core);
                return null;
            }
        }

        private static string SlotFile(string store, string slot)
        {
            if (string.IsNullOrEmpty(store) || string.IsNullOrEmpty(slot)) return null;
            return Path.Combine(RootOverride ?? Path.Combine(Application.persistentDataPath, RootFolder), Clean(store), Clean(slot) + Extension);
        }

        // Tests only: the folder that holds the stores instead of persistentDataPath/HVR.Freehand.
        internal static string RootOverride;

        private static string Clean(string name)
        {
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length && i < 64; i++)
            {
                char c = name[i];
                sb.Append(char.IsLetterOrDigit(c) && c < 128 || c == '-' || c == '_' ? c : '_');
            }
            return sb.ToString();
        }
    }
}
