using Unity.Scripting.LifecycleManagement;
using System;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// The one check for reading, moving and deleting recorded cache files: a plain file that sits
/// directly in the cache folder.
/// </summary>
[AutoStaticsCleanup]
public static partial class BasisCacheFiles
{
    private static bool refusalLogged;

    public static string Folder => BasisIOManagement.GenerateFolderPath(BasisBeeConstants.AssetBundlesFolder);

    private static StringComparison PathComparison
    {
        get
        {
            return WindowsNames ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        }
    }

    private static bool WindowsNames => Path.DirectorySeparatorChar == '\\';

    /// <summary>
    /// True for a name that means exactly one file in its folder on this platform.
    /// </summary>
    public static bool IsPlainFileName(string name) => IsPlainFileName(name, WindowsNames);

    public static bool IsPlainFileName(string name, bool windowsNames)
    {
        if (string.IsNullOrWhiteSpace(name) || name == "." || name == "..")
        {
            return false;
        }
        if (!windowsNames)
        {
            return name.IndexOf('/') < 0 && name.IndexOf('\0') < 0;
        }
        char last = name[name.Length - 1];
        if (last == '.' || last == ' ')
        {
            return false;
        }
        for (int index = 0; index < name.Length; index++)
        {
            char c = name[index];
            if (c < ' ' || c == '/' || c == '\\' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|')
            {
                return false;
            }
        }
        int dot = name.IndexOf('.');
        string stem = (dot < 0 ? name : name.Substring(0, dot)).TrimEnd(' ').ToUpperInvariant();
        if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem == "CONIN$" || stem == "CONOUT$")
        {
            return false;
        }
        return !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && (char.IsDigit(stem[3]) || stem[3] == '\u00b9' || stem[3] == '\u00b2' || stem[3] == '\u00b3'));
    }

    /// <summary>
    /// The canonical path when <paramref name="path"/> names an entry directly in <paramref name="folder"/>.
    /// Only compares text, so a location elsewhere is never touched.
    /// </summary>
    public static bool TryGetEntryPath(string folder, string path, out string entryPath)
    {
        entryPath = null;
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        try
        {
            if (!Path.IsPathRooted(path))
            {
                return false;
            }
            string fullFolder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normalized = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            string name = normalized.Substring(normalized.LastIndexOf(Path.DirectorySeparatorChar) + 1);
            if (!IsPlainFileName(name))
            {
                return false;
            }
            string full = Path.GetFullPath(normalized);
            if (!string.Equals(Path.GetDirectoryName(full), fullFolder, PathComparison))
            {
                return false;
            }
            entryPath = Path.Combine(fullFolder, name);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// True when <paramref name="path"/> is an existing plain file (no folder, no link) of the cache.
    /// </summary>
    public static bool TryGetExisting(string path, out string cacheFile)
    {
        cacheFile = null;
        if (!TryGetEntryPath(Folder, path, out string entry))
        {
            return false;
        }
        try
        {
            if (!File.Exists(entry))
            {
                return false;
            }
            FileAttributes attributes = File.GetAttributes(entry);
            if ((attributes & (FileAttributes.Directory | FileAttributes.Device)) != 0 || ((attributes & FileAttributes.ReparsePoint) != 0 && IsLink(entry)))
            {
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }
        cacheFile = entry;
        return true;
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FindData
    {
        public uint Attributes;
        public uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh, SizeHigh, SizeLow;
        public uint ReparseTag;
        public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindFirstFileW")]
    private static extern IntPtr FindFirstFile(string path, out FindData data);
    [DllImport("kernel32.dll")]
    private static extern bool FindClose(IntPtr handle);

    /// <summary>
    /// Synced and deduplicated folders mark plain files with a reparse tag too; only a tag that
    /// stands for another name is a link.
    /// </summary>
    private static bool IsLink(string path)
    {
        IntPtr handle = FindFirstFile(path, out FindData data);
        if (handle == new IntPtr(-1))
        {
            return true;
        }
        FindClose(handle);
        return IsLinkTag(data.ReparseTag);
    }
#else
    private static bool IsLink(string path)
    {
        return true;
    }
#endif

    public static bool IsLinkTag(uint reparseTag)
    {
        return (reparseTag & 0x20000000u) != 0;
    }

    /// <summary>
    /// Deletes a file of the cache. Anything else is left alone.
    /// </summary>
    public static bool Delete(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        if (TryGetExisting(path, out string cacheFile))
        {
            File.Delete(cacheFile);
            return true;
        }
        if (!TryGetEntryPath(Folder, path, out _) && !refusalLogged)
        {
            refusalLogged = true;
            BasisDebug.LogWarning("Cache clean-up skipped a file that is not part of the cache.", BasisDebug.LogTag.Event);
        }
        return false;
    }
}
