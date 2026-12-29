using System;
using System.Collections.Generic;

/// <summary>
/// Which calls stored in the events of content are carried out. The walk over the loaded objects asks here, and the check
/// of a bundle gets its lists from here.
/// </summary>
public static class BasisEventCallRules
{
    /// <summary>Full type names no stored call may lead to.</summary>
    public static readonly HashSet<string> BlockedTargets = new HashSet<string>(StringComparer.Ordinal)
    {
        "UnityEngine.Application",
        "UnityEngine.PlayerPrefs",
        "UnityEngine.SceneManagement.SceneManager",
        "UnityEngine.Resources",
        "UnityEngine.AssetBundle",
        "System.Environment",
        "System.AppDomain",
        "System.Activator",
        "System.Type",
        "System.Reflection.Assembly",
        "System.Reflection.MethodBase",
    };

    public static readonly string[] BlockedTargetPrefixes =
    {
        "System.IO.",
        "System.Diagnostics.",
        "System.Net.",
        "System.Reflection.",
        "System.Runtime.InteropServices.",
        "Microsoft.Win32.",
        "UnityEngine.Networking.",
    };

    /// <summary>Methods no stored call may reach, on whatever type. The list of approved types is the main gate.</summary>
    public static readonly HashSet<string> BlockedMethods = new HashSet<string>(StringComparer.Ordinal)
    {
        "OpenURL",
        "Quit",
        "LoadScene", "LoadSceneAsync",
        "WriteAllText", "WriteAllBytes", "WriteAllLines", "AppendAllText", "AppendAllLines",
        "LoadFrom", "LoadFile", "LoadAssembly",
        "SetEnvironmentVariable",
        "LoadLocalPath",
        // Runs after the viewer has been asked; Open and LoadUrl are the ways in.
        "OpenPreparedUrl",
    };

    /// <summary>Methods whose text names another method, which is judged like a direct call.</summary>
    public static readonly HashSet<string> MethodsByName = new HashSet<string>(StringComparer.Ordinal)
    {
        "SendMessage", "SendMessageUpwards", "BroadcastMessage", "StartCoroutine", "Invoke", "InvokeRepeating",
    };

    /// <summary>A method with one of these in its name takes its text for an address; every other text is only text.</summary>
    public static readonly string[] AddressMethodParts = { "url", "uri", "path", "file", "open", "load" };

    public static readonly HashSet<string> NetworkSchemes = new HashSet<string>(StringComparer.Ordinal)
    {
        "http", "https", "rtsp", "rtsps", "rtspt", "rtmp", "rtmps", "mms", "srt", "udp", "rist",
    };

    public static bool BlocksTarget(string typeName)
    {
        if (string.IsNullOrEmpty(typeName) || BlockedTargets.Contains(typeName))
        {
            return true;
        }
        foreach (string prefix in BlockedTargetPrefixes)
        {
            if (typeName.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <param name="text">The fixed text the call passes, or null when it passes none.</param>
    public static bool BlocksCall(string method, string text)
    {
        if (BlocksMethod(method))
        {
            return true;
        }
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        if (MethodsByName.Contains(method))
        {
            return BlocksMethod(text);
        }
        return TakesAnAddress(method) && LeadsOutside(text);
    }

    public static bool TakesAnAddress(string method)
    {
        foreach (string part in AddressMethodParts)
        {
            if (method.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    // The compiler gives the bodies it makes itself a name with '<'; no editor offers those.
    private static bool BlocksMethod(string method)
    {
        return string.IsNullOrEmpty(method) || BlockedMethods.Contains(method) || method.IndexOf('<') >= 0;
    }

    /// <summary>
    /// Whether a text leads out of the content when it is opened as a file: an absolute path, a share, a device, a step to
    /// a parent folder or a scheme that is not a network one.
    /// </summary>
    public static bool LeadsOutside(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        text = text.Trim().Replace('\\', '/');
        if (text.Length == 0)
        {
            return false;
        }
        if (text[0] == '/' || (text.Length > 1 && text[1] == ':'))
        {
            return true;
        }
        foreach (string part in text.Split('/'))
        {
            if (part.Trim() == "..")
            {
                return true;
            }
        }
        int scheme = text.IndexOf(':');
        int slash = text.IndexOf('/');
        if (scheme <= 0 || (slash >= 0 && slash < scheme))
        {
            return false;
        }
        return !NetworkSchemes.Contains(text.Substring(0, scheme).ToLowerInvariant());
    }
}
