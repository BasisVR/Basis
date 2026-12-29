using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// The files on network shares that the user added to the library by hand. An address that content or
/// another player names is never on this list.
/// </summary>
public static class BasisUserShares
{
    private const string FileName = "UserShares.txt";
    private static readonly object gate = new object();
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] private static readonly HashSet<string> trying = new HashSet<string>(StringComparer.Ordinal);
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] private static HashSet<string> kept;
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] private static string testStore;

    /// <summary>Tests point this at a file of their own; null means the client's data folder.</summary>
    public static void UseStore(string path)
    {
        lock (gate)
        {
            testStore = path;
            kept = null;
            trying.Clear();
        }
    }

    /// <summary>Lets the entry the user just made be read, for this session only.</summary>
    public static void Try(string location)
    {
        if (IsShare(location, out string share))
        {
            lock (gate)
            {
                trying.Add(share);
            }
        }
    }

    /// <summary>Keeps the entry, once it is in the library.</summary>
    public static void Keep(string location)
    {
        if (IsShare(location, out string share))
        {
            lock (gate)
            {
                trying.Add(share);
                if (Load() && kept.Add(share))
                {
                    Save();
                }
            }
        }
    }

    /// <summary>Forgets the entry, with its library item.</summary>
    public static void Remove(string location)
    {
        if (IsShare(location, out string share))
        {
            lock (gate)
            {
                trying.Remove(share);
                if (Load() && kept.Remove(share))
                {
                    Save();
                }
            }
        }
    }

    public static bool Contains(string location)
    {
        if (!IsShare(location, out string share))
        {
            return false;
        }
        lock (gate)
        {
            return trying.Contains(share) || (Load() && kept.Contains(share));
        }
    }

    /// <summary>True for the address of a file on a share, by its text alone.</summary>
    public static bool IsShare(string location, out string share)
    {
        share = null;
        try
        {
            if (!Uri.TryCreate(location, UriKind.Absolute, out Uri uri) || !uri.IsFile || string.IsNullOrEmpty(uri.Host))
            {
                return false;
            }
            share = uri.AbsoluteUri;
            return true;
        }
        catch (Exception exception) when (exception is FormatException || exception is InvalidOperationException)
        {
            return false;
        }
    }

    private static string StorePath => testStore ?? (string.IsNullOrEmpty(BasisIOManagement.PersistentDataPath) ? null : Path.Combine(BasisIOManagement.PersistentDataPath, FileName));

    // False while the list cannot be read: it is tried again next time and nothing is written over it.
    private static bool Load()
    {
        if (kept != null)
        {
            return true;
        }
        string path = StorePath;
        if (path == null)
        {
            return false;
        }
        try
        {
            kept = new HashSet<string>(File.ReadAllLines(path), StringComparer.Ordinal);
            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
        {
            kept = new HashSet<string>(StringComparer.Ordinal);
            return true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            BasisDebug.LogError($"The list of shared files was not read: {exception.Message}");
            return false;
        }
    }

    private static void Save()
    {
        try
        {
            File.WriteAllLines(StorePath, kept);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            BasisDebug.LogError($"The list of shared files was not saved: {exception.Message}");
        }
    }
}
