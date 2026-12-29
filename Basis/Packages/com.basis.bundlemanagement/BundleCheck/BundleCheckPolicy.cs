using System;
using System.Collections.Generic;

namespace Basis.BundleCheck
{
    /// <summary>What to do with something the caller may not want to lose yet.</summary>
    public enum CheckMode
    {
        /// <summary>Leave it and count it.</summary>
        Report,
        Remove,
    }

    /// <summary>A text field of a script that the client opens as a file.</summary>
    public readonly struct PathField
    {
        public readonly string TypeName, FieldName;
        public readonly bool Always;

        /// <param name="typeName">Full name of the script.</param>
        /// <param name="fieldName">Serialized name of the field, at any depth in the script.</param>
        /// <param name="always">Clear any text; otherwise only a path that leads out of the content.</param>
        public PathField(string typeName, string fieldName, bool always)
        {
            TypeName = typeName;
            FieldName = fieldName;
            Always = always;
        }
    }

    /// <summary>The rules for one kind of content. Unchanging after it is handed to a check, so checks may share it.</summary>
    public sealed class BundleCheckPolicy
    {
        /// <summary>Full names of the components content may bring, engine classes and scripts alike.</summary>
        public readonly HashSet<string> Components;
        /// <summary>Report is for a caller that builds the components itself from what the bundle holds.</summary>
        public CheckMode UnlistedComponents = CheckMode.Remove;
        /// <summary>Components the caller replaces after the load. They stay, but events may not call them.</summary>
        public readonly HashSet<string> ConvertedComponents = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Full names of the ScriptableObjects and StateMachineBehaviours content may bring.</summary>
        public readonly HashSet<string> AssetScripts = new HashSet<string>(StringComparer.Ordinal);
        public CheckMode UnlistedAssetScripts = CheckMode.Remove;
        /// <summary>Full names of the classes [SerializeReference] fields may hold.</summary>
        public readonly HashSet<string> ManagedReferences = new HashSet<string>(StringComparer.Ordinal);
        public CheckMode UnlistedManagedReferences = CheckMode.Remove;
        /// <summary>Optional: whether the client has a script (full name, assembly).</summary>
        public Func<string, string, bool> ClientHasScript;

        /// <summary>For event calls to targets that are neither listed nor blocked.</summary>
        public CheckMode UnlistedEventTargets = CheckMode.Remove;
        /// <summary>For animation events of clips that no Animator or Animation component of the bundle leads to.</summary>
        public CheckMode UnplayedAnimationEvents = CheckMode.Remove;

        public readonly HashSet<string> BlockedMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "OpenURL", "Quit", "LoadScene", "LoadSceneAsync", "WriteAllText", "WriteAllBytes", "WriteAllLines", "AppendAllText", "AppendAllLines",
            "LoadFrom", "LoadFile", "LoadAssembly", "SetEnvironmentVariable", "LoadLocalPath", "OpenPreparedUrl",
        };
        /// <summary>Methods that call another one by the name in their text argument, which is judged like the method of a call.</summary>
        public readonly HashSet<string> MethodsByName = new HashSet<string>(StringComparer.Ordinal) { "SendMessage", "SendMessageUpwards", "BroadcastMessage", "StartCoroutine", "Invoke", "InvokeRepeating" };
        /// <summary>Parts of the names of methods that take an address, in any case: an outside path in their text argument is emptied.</summary>
        public readonly HashSet<string> AddressMethodParts = new HashSet<string>(StringComparer.Ordinal) { "url", "uri", "path", "file", "open", "load" };
        public readonly HashSet<string> BlockedTargets = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Application", "UnityEngine.PlayerPrefs", "UnityEngine.SceneManagement.SceneManager", "UnityEngine.Resources", "UnityEngine.AssetBundle",
            "System.Environment", "System.AppDomain", "System.Activator", "System.Type", "System.Reflection.Assembly", "System.Reflection.MethodBase",
        };
        public readonly List<string> BlockedTargetPrefixes = new List<string>
        {
            "System.IO.", "System.Diagnostics.", "System.Net.", "System.Reflection.", "System.Runtime.InteropServices.", "Microsoft.Win32.", "UnityEngine.Networking.",
        };

        public readonly List<PathField> PathFields = new List<PathField>
        {
            new PathField("TMPro.TMP_FontAsset", "m_SourceFontFilePath", true),
            new PathField("UnityEngine.TextCore.Text.FontAsset", "m_SourceFontFilePath", true),
            new PathField("UnityEngine.Rendering.ProbeVolumeBakingSet", "m_StreamableAssetPath", false),
            // Its former name.
            new PathField("UnityEngine.Rendering.ProbeVolumeBakingSet", "streamableAssetPath", false),
        };

        /// <summary>Give the files of the bundle new names at every run, so that nothing else can name them.</summary>
        public bool NewFileNames = true;
        /// <summary>Compare the unpacked data with the recorded checksum here too. The engine does so in any case, against the returned one.</summary>
        public bool VerifyCrc;
        /// <summary>Most threads for packing changed blocks.</summary>
        public int Threads = Math.Max(1, Environment.ProcessorCount / 2);

        /// <summary>Whether no event may call a method of this name. An event finds private methods too, also those only a compiler names.</summary>
        public bool BlocksMethod(string name) => BlockedMethods.Contains(name) || name.IndexOf('<') >= 0;

        public BundleCheckPolicy(IEnumerable<string> components)
        {
            Components = new HashSet<string>(components ?? throw new ArgumentNullException(nameof(components)), StringComparer.Ordinal);
            if (Components.Count == 0)
            {
                throw new ArgumentException("the list of allowed components is empty", nameof(components));
            }
        }

        /// <summary>Whether a text leads out of the content when it is opened as a file: an absolute path, a share, a device, a step to a parent folder or a scheme that is not a network one.</summary>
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
            if (scheme <= 0 || text.IndexOf('/') is int slash && slash >= 0 && slash < scheme)
            {
                return false;
            }
            string name = text.Substring(0, scheme).ToLowerInvariant();
            return name != "http" && name != "https" && name != "rtsp" && name != "rtsps" && name != "rtspt" && name != "rtmp" && name != "rtmps" && name != "mms" && name != "srt" && name != "udp" && name != "rist";
        }
    }
}
