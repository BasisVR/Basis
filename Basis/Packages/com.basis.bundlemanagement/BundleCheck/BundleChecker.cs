using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Basis.BundleCheck
{
    /// <summary>
    /// Cleans an unpacked download before the engine opens it: what the policy does not allow is in no list of the bundle any
    /// more, so the engine never creates it. One layer of several; the look at the loaded content stays.
    /// </summary>
    public sealed class BundleChecker : IObjectRules
    {
        private const string ArchiveScheme = "archive:/", GeneratedName = "CAB-";
        private const int GameObjectClass = 1, AnimatorClass = 95, AnimationClass = 111, ClipClass = 74, ControllerClass = 91, OverrideControllerClass = 221, ScriptClass = 114, ScriptAssetClass = 115;

        // Classes that read their data from another file: textures of every kind, meshes, sounds, films and the film player.
        private static readonly HashSet<int> StreamingClasses = new HashSet<int> { 28, 43, 83, 89, 117, 152, 171, 187, 188, 328, 329 };
        // The fields of these classes the engine opens as files, by name: it finds a field by its name, whatever its type is called.
        private static readonly HashSet<string> StreamedFields = new HashSet<string>(StringComparer.Ordinal) { "m_StreamData", "m_Resource", "m_ExternalResources" };
        private static readonly HashSet<string> AddressFields = new HashSet<string>(StringComparer.Ordinal) { "m_Url", "m_OriginalPath" };
        // Their other texts, seen in honest bundles: names that may look like anything.
        private static readonly HashSet<string> PlainTexts = new HashSet<string>(StringComparer.Ordinal) { "m_Name", "name", "m_MipmapLimitGroupName", "m_TargetMaterialProperty", "m_AudioLanguage" };
        private static readonly HashSet<string> PlainBaseClasses = new HashSet<string>(StringComparer.Ordinal) { "UnityEngine.Component", "UnityEngine.Behaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Renderer", "UnityEngine.Collider" };
        // Audio mixers: the engine records another hash than that of their type tree.
        private static readonly HashSet<int> LooselyHashedClasses = new HashSet<int> { 241, 243, 245 };
        private static readonly HashSet<string> BuiltInFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Library/unity default resources", "Library/unity_builtin_extra", "Library/unity editor resources", "Resources/unity_builtin_extra",
        };

        // The names an event's data may have in a type tree: the engine still takes the former ones.
        private static readonly HashSet<string> CallGroups = new HashSet<string>(StringComparer.Ordinal) { "m_PersistentCalls", "m_PersistentListeners" };
        private static readonly HashSet<string> CallLists = new HashSet<string>(StringComparer.Ordinal) { "m_Calls", "m_Listeners" };
        private const long MaxComparedTotal = 4L << 30;

        private readonly BundleCheckPolicy policy;
        private readonly BundleCheckResult result = new BundleCheckResult();
        private readonly Dictionary<string, string> newNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ObjectFile> files = new List<ObjectFile>();
        private readonly Dictionary<string, ObjectFile> filesByName = new Dictionary<string, ObjectFile>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, BundleFile> allFiles = new Dictionary<string, BundleFile>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<(ObjectFile, int)> playedClips = new HashSet<(ObjectFile, int)>();
        private readonly HashSet<ObjectFile> changed = new HashSet<ObjectFile>();
        private readonly BundleWork work;
        private BundleArchive archive;
        private bool clipIsPlayed;

        private BundleChecker(BundleCheckPolicy policy, CancellationToken cancellation)
        {
            this.policy = policy;
            work = new BundleWork(cancellation);
        }

        /// <summary>
        /// Checks a bundle. <paramref name="crc"/> is the recorded checksum of its unpacked data, 0 for none. The input is used up:
        /// after a verdict other than <see cref="BundleVerdict.Clean"/> its bytes may have changed.
        /// </summary>
        public static BundleCheckResult Check(byte[] bundle, uint crc, BundleCheckPolicy policy) => Check(bundle, bundle?.Length ?? 0, crc, policy);

        /// <summary>
        /// Checks the bundle in the first <paramref name="length"/> bytes of an array. With room after it, see
        /// <see cref="RoomFor"/>, a changed bundle stays in that array instead of taking a second one.
        /// </summary>
        public static BundleCheckResult Check(byte[] bundle, int length, uint crc, BundleCheckPolicy policy, CancellationToken cancellation = default)
        {
            if (bundle == null)
            {
                throw new ArgumentNullException(nameof(bundle));
            }
            if (length < 0 || length > bundle.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }
            if (policy == null)
            {
                throw new ArgumentNullException(nameof(policy));
            }
            BundleChecker checker = new BundleChecker(policy, cancellation);
            BundleCheckResult result = checker.result;
            try
            {
                bool memory = true, tooMuch = false;
                try
                {
                    checker.Run(bundle, length, crc);
                }
                catch (Exception exception) when (IsDamage(exception))
                {
                    memory = !IsOutOfMemory(exception);
                    tooMuch = exception is BundleFormatException { IsTooMuchWork: true };
                    checker.Fail(!memory ? "there is not enough memory to check the bundle" : exception is BundleFormatException ? exception.Message : "the bundle is damaged");
                }
                result.AnotherCopyMayHelp = result.Verdict == BundleVerdict.Refused && memory && !(tooMuch && crc == 0) && !checker.HadChecksum(crc);
                result.WorkUsed = checker.work.Used;
            }
            finally
            {
                if (checker.archive != null)
                {
                    result.PeakWorkingBytes = checker.archive.PeakPageBytes;
                    checker.archive.Dispose();
                }
            }
            if (result.Verdict == BundleVerdict.Refused)
            {
                result.Bytes = null;
                result.Length = 0;
                result.Crc = 0;
            }
            return result;
        }

        // Whether the bundle came in with the data the checksum was recorded for. Not looked at in a very large one.
        private bool HadChecksum(uint crc)
        {
            if (archive == null || crc == 0)
            {
                return false;
            }
            try
            {
                return archive.Total > MaxComparedTotal || (archive.FullCrc() ^ archive.CrcChange) == crc;
            }
            catch (Exception exception) when (IsDamage(exception))
            {
                return false;
            }
        }

        private static bool IsOutOfMemory(Exception exception)
        {
            if (exception is AggregateException several)
            {
                foreach (Exception inner in several.InnerExceptions)
                {
                    if (IsOutOfMemory(inner))
                    {
                        return true;
                    }
                }
            }
            return exception is OutOfMemoryException;
        }

        internal static bool IsDamage(Exception exception) => exception is BundleFormatException || exception is IndexOutOfRangeException || exception is ArgumentException || exception is OverflowException || exception is OutOfMemoryException || (exception is AggregateException several && AllDamage(several));

        // From the threads that pack.
        private static bool AllDamage(AggregateException several)
        {
            foreach (Exception exception in several.InnerExceptions)
            {
                if (!IsDamage(exception))
                {
                    return false;
                }
            }
            return true;
        }

        private void Fail(string reason)
        {
            result.Reason = reason;
            result.Verdict = BundleVerdict.Refused;
        }

        /// <summary>
        /// Bytes to leave free after a bundle of this size. Enough for ordinary content: blocks that changed can come out slightly
        /// larger, and only files of objects change, never their pixels, vertices or sounds.
        /// </summary>
        public static int RoomFor(long length) => (int)Math.Min(1 << 24, (64 << 10) + length / 32);

        private void Run(byte[] bundle, int length, uint crc)
        {
            int format = BundleArchive.FormatOf(bundle.AsSpan(0, length));
            if (format < 6 || format > 9)
            {
                throw new BundleFormatException("the bundle has an unknown format");
            }
            archive = new BundleArchive(bundle, length, policy.Threads, work);
            if (policy.VerifyCrc && crc != 0 && archive.FullCrc() != crc)
            {
                throw new BundleFormatException("the bundle does not match its checksum");
            }
            List<(BundleFile File, int Format)> readable = new List<(BundleFile, int)>();
            foreach (BundleFile file in archive.Files)
            {
                allFiles[file.Name] = file;
                if (file.IsData)
                {
                    if ((file.Flags & BundleFile.ObjectsFlag) != 0 || ObjectFile.LooksLikeOne(archive, file))
                    {
                        throw new BundleFormatException("a file of the bundle is of an unknown kind");
                    }
                    continue;
                }
                int fileFormat = ObjectFile.FormatOf(archive, file);
                if (fileFormat < 0)
                {
                    throw new BundleFormatException("a file of the bundle is of an unknown kind");
                }
                if (fileFormat < ObjectFile.OldestFormat || fileFormat > ObjectFile.NewestFormat)
                {
                    throw new BundleFormatException("a file of the bundle has an unknown format");
                }
                readable.Add((file, fileFormat));
            }
            if (readable.Count == 0)
            {
                throw new BundleFormatException("the bundle holds no objects");
            }
            foreach ((BundleFile file, int fileFormat) in readable)
            {
                ObjectFile read = new ObjectFile(archive, file, fileFormat, work) { Index = files.Count };
                work.Allow(file.Size, read.Objects.Length);
                files.Add(read);
                filesByName[file.Name] = read;
                result.BuiltWith ??= PlainVersion(read.EngineVersion) + " " + read.Platform + " " + fileFormat;
            }
            foreach (ObjectFile file in files)
            {
                RequireTypeTrees(file);
                foreach (ObjectType type in file.Types)
                {
                    if (type.Root == null)
                    {
                        throw new BundleFormatException("a type of the bundle is missing");
                    }
                }
            }
            NameFiles();
            foreach (ObjectFile file in files)
            {
                LinkReferences(file);
            }
            foreach (ObjectFile file in files)
            {
                PrepareTypes(file);
            }
            foreach (ObjectFile file in files)
            {
                RemoveObjects(file);
            }
            FindPlayedClips();
            foreach (ObjectFile file in files)
            {
                CleanObjects(file);
            }
            foreach (ObjectFile file in changed)
            {
                file.Save();
            }
            foreach (BundleFile file in archive.Files)
            {
                string name = newNames[file.Name];
                if (name != file.Name)
                {
                    archive.Rename(file, name);
                }
            }
            bool changes = archive.Changed;
            result.Crc = crc == 0 ? 0 : crc ^ archive.CrcChange;
            // The engine takes 0 as "do not compare", so in that rare case the comparison happens here.
            if (crc != 0 && result.Crc == 0 && archive.FullCrc() != 0)
            {
                result.Verdict = BundleVerdict.Refused;
                result.Reason = "the bundle does not match its checksum";
                return;
            }
            byte[] output = archive.Write();
            result.Converted = archive.Converted;
            result.Verdict = changes ? BundleVerdict.Rewritten : BundleVerdict.Clean;
            result.Bytes = output ?? bundle;
            result.Length = output?.Length ?? length;
        }

        private static void RequireTypeTrees(ObjectFile file)
        {
            if (!file.HasTypeTrees)
            {
                throw new BundleFormatException("the bundle was built without type trees; build it again with the build option DisableWriteTypeTree turned off");
            }
        }

        private static string PlainVersion(string version)
        {
            StringBuilder text = new StringBuilder();
            foreach (char letter in version)
            {
                if (letter < ' ')
                {
                    break;
                }
                if (text.Length < 24 && (letter == '.' || (letter < 128 && char.IsLetterOrDigit(letter))))
                {
                    text.Append(letter);
                }
            }
            return text.ToString();
        }

        // ---- names

        private void NameFiles()
        {
            Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (BundleFile file in archive.Files)
            {
                string name = file.Name;
                if (policy.NewFileNames && IsGenerated(name))
                {
                    string id = name.Substring(0, GeneratedName.Length + 32);
                    if (!ids.TryGetValue(id, out string fresh))
                    {
                        fresh = GeneratedName + BundleArchive.RandomId();
                        ids.Add(id, fresh);
                    }
                    name = fresh + name.Substring(id.Length);
                }
                newNames[file.Name] = name;
            }
        }

        private static bool IsGenerated(string name)
        {
            if (name.Length < GeneratedName.Length + 32 || !name.StartsWith(GeneratedName, StringComparison.Ordinal))
            {
                return false;
            }
            for (int index = GeneratedName.Length; index < GeneratedName.Length + 32; index++)
            {
                if (!Uri.IsHexDigit(name[index]))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The file of this bundle a path of the form archive:/folder/file means, with its new path; null when it means anything else.</summary>
        private string OwnFile(string path, out string renamed)
        {
            renamed = null;
            if (!path.StartsWith(ArchiveScheme, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            int slash = path.IndexOf('/', ArchiveScheme.Length);
            if (slash < 0)
            {
                return null;
            }
            string folder = path.Substring(ArchiveScheme.Length, slash - ArchiveScheme.Length), name = path.Substring(slash + 1);
            if (!newNames.TryGetValue(folder, out string newFolder) || !newNames.TryGetValue(name, out string newName))
            {
                return null;
            }
            renamed = ArchiveScheme + newFolder + "/" + newName;
            return name;
        }

        private void LinkReferences(ObjectFile file)
        {
            foreach (FileReference reference in file.References)
            {
                if (reference.PathLength == 0 || BuiltInFiles.Contains(reference.Path))
                {
                    continue;
                }
                string name = OwnFile(reference.Path, out string renamed);
                if (name != null)
                {
                    filesByName.TryGetValue(name, out reference.Target);
                }
                byte[] path;
                if (reference.Target == null)
                {
                    result.Add(BundleFinding.FileReferenceCut);
                    // A name no file has: the engine finds nothing there.
                    StringBuilder text = new StringBuilder("?", reference.PathLength + 32);
                    while (text.Length < reference.PathLength)
                    {
                        text.Append(BundleArchive.RandomId());
                    }
                    path = Encoding.ASCII.GetBytes(text.ToString(0, reference.PathLength));
                }
                else if (renamed != reference.Path)
                {
                    path = Encoding.UTF8.GetBytes(renamed);
                    if (path.Length != reference.PathLength)
                    {
                        throw new BundleFormatException("a file name of the bundle is not readable");
                    }
                }
                else
                {
                    continue;
                }
                file.SetPath(reference, path);
                changed.Add(file);
            }
        }

        // ---- types

        private void PrepareTypes(ObjectFile file)
        {
            foreach (ObjectType type in file.Types)
            {
                if (type.ClassId == ScriptAssetClass && type.Root != null)
                {
                    CheckLayout(file, type, string.Empty);
                    RequireReferenceListsInPlace(type.Root, false, file.Format);
                    CheckNames(type.Root);
                    foreach (TypeNode field in type.Root.Children)
                    {
                        if (!field.IsString && (field.Name == "m_ClassName" || field.Name == "m_Namespace" || field.Name == "m_AssemblyName"))
                        {
                            ReportLayout();
                        }
                        if (field.IsString)
                        {
                            field.Use = FieldUse.Text;
                            field.Interesting = type.Root.Interesting = true;
                        }
                    }
                    type.Planned = true;
                }
            }
            foreach (ObjectType type in file.ReferenceTypes)
            {
                if (type.Root == null)
                {
                    throw new BundleFormatException("a managed reference of the bundle has no type");
                }
                if (!type.LayoutHash.IsZero)
                {
                    CheckLayout(file, type, type.Class + type.Namespace + type.Assembly);
                }
                PlanRoot(file, type, 0, null);
            }
        }

        private void CheckLayout(ObjectFile file, ObjectType type, string prefix)
        {
            Hash128 hash = TypeNode.HashOf(type.Fields, prefix);
            if (hash == type.LayoutHash)
            {
                return;
            }
            if (LooselyHashedClasses.Contains(type.ClassId))
            {
                result.Add(BundleFinding.LayoutHashReported);
                return;
            }
            // The engine loads by the type tree; with its own hash no other tree can stand in for it.
            file.SetLayoutHash(type, hash);
            changed.Add(file);
            result.Add(BundleFinding.LayoutHashCorrected);
        }

        private void PlanEngineType(ObjectFile file, ObjectType type)
        {
            if (type.Planned)
            {
                return;
            }
            type.Planned = true;
            CheckLayout(file, type, string.Empty);
            PlanRoot(file, type, type.ClassId, null);
        }

        /// <summary>
        /// Pickups exported from Godot between 2026-11-23 and 2026-12-26 end with their list of managed references, as their format
        /// has it, and carry the mark of format 26 as well. Without the mark every reader takes them the same way.
        /// </summary>
        private void ClearFormerMark(ObjectFile file, ObjectType type)
        {
            TypeNode[] fields = type.Root.Children;
            if (file.Format < 26 && fields.Length > 5 && (fields[4].Flags & TypeNode.RegistryBeforeFlag) != 0 && fields[fields.Length - 1].IsReferenceList && file.ClearFlag(type, fields[4], TypeNode.RegistryBeforeFlag))
            {
                changed.Add(file);
                result.Add(BundleFinding.ReferenceMarkCleared);
            }
        }

        private void PlanRoot(ObjectFile file, ObjectType type, int classId, string script)
        {
            RequireReferenceListsInPlace(type.Root, classId == ScriptClass, file.Format);
            type.Root.Interesting = Plan(type.Root, 0, classId, script);
        }

        /// <summary>
        /// A list of managed references is read by a layout of its own, not by its fields, so it is only taken where the engine
        /// writes one: in a script, up to format 25 as the last field, in format 26 marked at the first field after the four every script begins with.
        /// </summary>
        private void RequireReferenceListsInPlace(TypeNode root, bool isScript, int format)
        {
            for (int index = 0; index < root.Children.Length; index++)
            {
                TypeNode field = root.Children[index];
                bool marked = (field.Flags & TypeNode.RegistryBeforeFlag) != 0;
                if (marked && !(isScript && format == 26 && index == 4))
                {
                    ReportLayout();
                }
                bool isList = isScript && format < 26 && index == root.Children.Length - 1 && field.IsReferenceList;
                if (!isList && HasReferenceList(field, !marked))
                {
                    ReportLayout();
                }
            }
            if (root.IsRegistry || (root.Flags & TypeNode.RegistryBeforeFlag) != 0)
            {
                ReportLayout();
            }
        }

        private static bool HasReferenceList(TypeNode node, bool countsMark)
        {
            if (node.IsRegistry || (countsMark && (node.Flags & TypeNode.RegistryBeforeFlag) != 0))
            {
                return true;
            }
            foreach (TypeNode child in node.Children)
            {
                if (HasReferenceList(child, true))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Marks the fields the check looks at; true when there is one in <paramref name="node"/>.</summary>
        private bool Plan(TypeNode node, int depth, int classId, string script)
        {
            if (node.IsRegistry)
            {
                node.Use = FieldUse.Registry;
                return node.Interesting = true;
            }
            if (node.IsManagedReference)
            {
                if (node.FixedSize != 8 || node.Aligns)
                {
                    ReportLayout();
                    return node.Interesting = false;
                }
                node.Use = FieldUse.ManagedReference;
                return node.Interesting = true;
            }
            if (node.IsPointer && (classId == AnimatorClass || classId == AnimationClass || classId == ControllerClass || classId == OverrideControllerClass))
            {
                node.Use = FieldUse.Pointer;
                return node.Interesting = true;
            }
            // An author's class may hold a field twice, its own and one of a base class: each is looked at in its place.
            if (classId != ScriptClass && classId != 0)
            {
                CheckNames(node);
            }
            bool streams = StreamingClasses.Contains(classId);
            if (streams && AddressFields.Contains(node.Name))
            {
                node.Use = FieldUse.OutsidePath;
            }
            else if (script != null)
            {
                foreach (PathField field in policy.PathFields)
                {
                    if ((script.Length == 0 || field.TypeName == script) && field.FieldName == node.Name && node.Use != FieldUse.ClearedPath)
                    {
                        node.Use = field.Always ? FieldUse.ClearedPath : FieldUse.OutsidePath;
                    }
                }
            }
            if (node.Use == FieldUse.OutsidePath || node.Use == FieldUse.ClearedPath)
            {
                return node.IsString ? node.Interesting = true : throw WrongPathField();
            }
            if (node.IsString)
            {
                if (streams && StreamedFields.Contains(node.Name))
                {
                    throw WrongPathField();
                }
                if (streams && !PlainTexts.Contains(node.Name))
                {
                    result.Add(BundleFinding.UnknownTextFieldReported);
                }
                return node.Interesting = false;
            }
            if (CallGroups.Contains(node.Name))
            {
                foreach (TypeNode list in node.Children)
                {
                    if (!CallLists.Contains(list.Name))
                    {
                        continue;
                    }
                    if (!list.IsArray && list.Element is TypeNode call && HasMethod(call, false))
                    {
                        list.Use = FieldUse.EventCalls;
                    }
                    else if (HasMethod(list, true))
                    {
                        // Calls in a shape no build of the engine writes.
                        ReportLayout();
                    }
                }
            }
            if (node.Use == FieldUse.EventCalls)
            {
                return node.Interesting = true;
            }
            switch (node.Name)
            {
                case "m_Events" when classId == ClipClass && depth == 1:
                    if (node.Element?.Type != "AnimationEvent")
                    {
                        ReportLayout();
                        break;
                    }
                    node.Use = FieldUse.AnimationEvents;
                    return node.Interesting = true;
                case "m_Component" when classId == GameObjectClass && depth == 1:
                    if (node.Element == null || node.Element.FixedSize != 12 || node.Element.Children.Length != 1 || !node.Element.Children[0].IsPointer)
                    {
                        ReportLayout();
                        break;
                    }
                    node.Use = FieldUse.Components;
                    return node.Interesting = true;
            }
            // A script may call a class of its own like that; the engine opens nothing for it.
            if (classId != ScriptClass && classId != 0 && (StreamedFields.Contains(node.Name) || (node.Type == "StreamingInfo" || node.Type == "StreamedResource")))
            {
                if (IsStreamedData(node))
                {
                    node.Use = FieldUse.StreamedData;
                    return node.Interesting = true;
                }
                if (streams)
                {
                    throw WrongPathField();
                }
            }
            // The words of a list have no names of their own.
            if (streams && node.IsArray && node.Children[1].IsString)
            {
                return node.Interesting = false;
            }
            bool interesting = false;
            for (int index = node.IsArray ? 1 : 0; index < node.Children.Length; index++)
            {
                TypeNode child = node.Children[index];
                if ((child.Flags & TypeNode.RegistryBeforeFlag) != 0)
                {
                    interesting = true;
                }
                interesting |= Plan(child, depth + 1, classId, script);
            }
            return node.Interesting = interesting;
        }

        private static BundleFormatException WrongPathField() => new BundleFormatException("a field of the bundle that names a file has an unknown form");

        // No class of the engine holds a field twice, and nothing says which of the two would count.
        private void CheckNames(TypeNode node)
        {
            HashSet<string> seen = node.Children.Length > 16 ? new HashSet<string>(StringComparer.Ordinal) : null;
            for (int index = 0; index < node.Children.Length; index++)
            {
                string name = node.Children[index].Name;
                bool twice = false;
                if (seen != null)
                {
                    twice = !seen.Add(name);
                }
                else
                {
                    for (int before = 0; before < index; before++)
                    {
                        twice |= node.Children[before].Name == name;
                    }
                }
                if (twice)
                {
                    throw new BundleFormatException("a type of the bundle holds a field twice");
                }
            }
        }

        // A script's own class may use the names of the group and the list for something else.
        private static bool HasMethod(TypeNode node, bool anyDepth)
        {
            foreach (TypeNode field in node.Children)
            {
                if (ObjectWalker.PartOf(field.Name) == ObjectWalker.CallPart.Method || (anyDepth && HasMethod(field, true)))
                {
                    return true;
                }
            }
            return false;
        }

        private void ReportLayout() => throw new BundleFormatException("a type of the bundle is laid out in an unknown way");

        private static bool IsStreamedData(TypeNode node)
        {
            int texts = 0, offsets = 0, sizes = 0;
            foreach (TypeNode field in node.Children)
            {
                if (field.IsString && (field.Name == "path" || field.Name == "m_Source"))
                {
                    texts++;
                }
                else if ((field.FixedSize == 4 || field.FixedSize == 8) && !field.Aligns && (field.Name == "offset" || field.Name == "m_Offset"))
                {
                    offsets++;
                }
                else if ((field.FixedSize == 4 || field.FixedSize == 8) && !field.Aligns && (field.Name == "size" || field.Name == "m_Size"))
                {
                    sizes++;
                }
            }
            return texts == 1 && offsets == 1 && sizes == 1 && node.Children.Length == 3;
        }

        // ---- objects

        private void RemoveObjects(ObjectFile file)
        {
            Span<byte> head = stackalloc byte[12];
            foreach (int index in file.InOrder())
            {
                ref ObjectEntry entry = ref file.Objects[index];
                ObjectType type = file.Types[entry.Type];
                bool removed;
                if (type.ClassId == ScriptClass)
                {
                    removed = RemovesScript(file, type, ref entry);
                    // Only what stays has to be understood.
                    if (!removed && !type.Planned)
                    {
                        PlanScriptType(file, type);
                    }
                }
                else
                {
                    EngineClasses.Kind kind = EngineClasses.KindOf(type.ClassId);
                    if (kind == EngineClasses.Kind.Unknown || kind == EngineClasses.Kind.Manager)
                    {
                        // A component of a class this check does not know is on no list either.
                        removed = kind == EngineClasses.Kind.Manager || (type.Root != null && type.Root.Children.Length > 0 && type.Root.Children[0].Name == "m_GameObject");
                        result.Add(removed ? BundleFinding.UnknownObjectRemoved : BundleFinding.UnknownObjectReported, "class " + type.ClassId);
                    }
                    else
                    {
                        string name = EngineClasses.NameOf(type.ClassId);
                        removed = kind == EngineClasses.Kind.Component && !IsAllowedComponent(name) && RemovesUnlisted(name);
                        if (!removed && kind == EngineClasses.Kind.Component && entry.Size >= 12)
                        {
                            Span<byte> owner = head.Slice(0, 12);
                            archive.Read(entry.Start, owner);
                            NoteOwner(ref entry, owner);
                        }
                    }
                }
                if (removed)
                {
                    entry.Removed = true;
                    changed.Add(file);
                }
            }
        }

        private bool IsAllowedComponent(string name) => policy.Components.Contains(name) || policy.ConvertedComponents.Contains(name);

        private bool RemovesUnlisted(string component)
        {
            bool removes = policy.UnlistedComponents == CheckMode.Remove;
            result.Add(removes ? BundleFinding.ComponentRemoved : BundleFinding.ComponentReported, component);
            return removes;
        }

        // Read here, where the objects come in the order they are stored in; their owners come in another.
        private static void NoteOwner(ref ObjectEntry entry, ReadOnlySpan<byte> head)
        {
            entry.OwnerFile = BinaryPrimitives.ReadInt32LittleEndian(head);
            entry.OwnerId = BinaryPrimitives.ReadInt64LittleEndian(head.Slice(4));
        }

        private bool RemovesScript(ObjectFile file, ObjectType type, ref ObjectEntry entry)
        {
            if (!type.Named)
            {
                type.Named = true;
                ReadScriptName(file, type);
            }
            Span<byte> head = stackalloc byte[28];
            if (entry.Size < 32)
            {
                throw new BundleFormatException("an object of the bundle ends too early");
            }
            archive.Read(entry.Start, head);
            NoteOwner(ref entry, head);
            bool isComponent = entry.OwnerId != 0;
            int scriptFile = BinaryPrimitives.ReadInt32LittleEndian(head.Slice(16));
            long scriptId = BinaryPrimitives.ReadInt64LittleEndian(head.Slice(20));
            // Neither can be made to run something else: no script at all, and the few scripts the engine itself carries.
            if ((scriptFile == 0 && scriptId == 0) || (scriptFile > 0 && scriptFile <= file.References.Length && BuiltInFiles.Contains(file.References[scriptFile - 1].Path)))
            {
                result.Add(scriptId == 0 ? BundleFinding.MissingScriptReported : BundleFinding.BuiltInScriptReported);
                return false;
            }
            bool found = file.TryResolve(scriptFile, scriptId, out ObjectFile owner, out int script);
            if (type.Script == null || !found || owner.Index != type.ScriptFile || script != type.ScriptObject)
            {
                result.Add(BundleFinding.MissingScriptRemoved);
                return true;
            }
            string name = type.Script.FullName;
            if (policy.ClientHasScript != null && !policy.ClientHasScript(name, type.Script.Assembly))
            {
                result.Add(BundleFinding.MissingScriptRemoved, name);
                return true;
            }
            if (isComponent)
            {
                if (IsAllowedComponent(name))
                {
                    return false;
                }
                return RemovesUnlisted(name);
            }
            if (policy.AssetScripts.Contains(name))
            {
                return false;
            }
            if (policy.UnlistedAssetScripts == CheckMode.Report)
            {
                result.Add(BundleFinding.AssetScriptReported, name);
                return false;
            }
            result.Add(BundleFinding.AssetScriptRemoved, name);
            return true;
        }

        private void PlanScriptType(ObjectFile file, ObjectType type)
        {
            type.Planned = true;
            if (type.Script != null)
            {
                ClearFormerMark(file, type);
                CheckLayout(file, type, type.Script.Class + type.Script.Namespace + type.Script.Assembly);
            }
            // While the script is unknown, every script's path fields count.
            PlanRoot(file, type, ScriptClass, type.Script?.FullName ?? string.Empty);
        }

        private void ReadScriptName(ObjectFile file, ObjectType type)
        {
            // Of two fields with one name the engine takes the first, and these come first.
            TypeNode[] fields = type.Root.Children;
            if (fields.Length < 4 || fields[0].Name != "m_GameObject" || !fields[0].IsPointer || fields[1].Name != "m_Enabled" || fields[1].Size != 1 || !fields[1].Aligns || fields[2].Name != "m_Script" || !fields[2].IsPointer
                || fields[3].Name != "m_Name" || !fields[3].IsString)
            {
                ReportLayout();
                return;
            }
            if (type.ScriptIndex < 0 || type.ScriptIndex >= file.Scripts.Length || !file.TryResolve(file.Scripts[type.ScriptIndex].File, file.Scripts[type.ScriptIndex].Id, out ObjectFile owner, out int script))
            {
                return;
            }
            ObjectType scriptType = owner.Types[owner.Objects[script].Type];
            if (scriptType.ClassId != ScriptAssetClass || scriptType.Root == null)
            {
                return;
            }
            ObjectWalker walker = new ObjectWalker(archive, this, work);
            walker.Walk(owner, owner.Objects[script], scriptType.Root);
            if (!walker.Texts.TryGetValue("m_ClassName", out string className) || !walker.Texts.TryGetValue("m_Namespace", out string namespaceName) || !walker.Texts.TryGetValue("m_AssemblyName", out string assembly))
            {
                ReportLayout();
                return;
            }
            if (TypeNode.HashOfName(className, namespaceName, assembly) != type.ScriptId)
            {
                result.Add(BundleFinding.LayoutHashReported);
            }
            type.Script = new ScriptName { Class = className, Namespace = namespaceName, Assembly = assembly };
            type.ScriptFile = owner.Index;
            type.ScriptObject = script;
        }

        // The clips an Animator or Animation component leads to, through controllers and controllers that override others.
        private void FindPlayedClips()
        {
            bool any = false;
            foreach (ObjectFile file in files)
            {
                foreach (ObjectType type in file.Types)
                {
                    any |= type.ClassId == ClipClass;
                }
            }
            if (!any)
            {
                return;
            }
            Stack<(ObjectFile File, int Index)> open = new Stack<(ObjectFile, int)>();
            HashSet<(ObjectFile, int)> seen = new HashSet<(ObjectFile, int)>();
            foreach (ObjectFile file in files)
            {
                for (int index = 0; index < file.Objects.Length; index++)
                {
                    int classId = file.Types[file.Objects[index].Type].ClassId;
                    if (!file.Objects[index].Removed && (classId == AnimatorClass || classId == AnimationClass))
                    {
                        open.Push((file, index));
                    }
                }
            }
            ObjectWalker walker = new ObjectWalker(archive, this, work);
            while (open.Count > 0)
            {
                (ObjectFile file, int index) = open.Pop();
                ObjectType type = file.Types[file.Objects[index].Type];
                if (type.Root == null)
                {
                    continue;
                }
                PlanEngineType(file, type);
                walker.ReadPointers(file, file.Objects[index], type.Root);
                foreach ((int targetFile, long id) in walker.Pointers)
                {
                    if (!file.TryResolve(targetFile, id, out ObjectFile owner, out int target) || !seen.Add((owner, target)))
                    {
                        continue;
                    }
                    int classId = owner.Types[owner.Objects[target].Type].ClassId;
                    if (classId == ClipClass)
                    {
                        playedClips.Add((owner, target));
                    }
                    else if (classId == ControllerClass || classId == OverrideControllerClass)
                    {
                        open.Push((owner, target));
                    }
                }
            }
        }

        private void CleanObjects(ObjectFile file)
        {
            ObjectWalker walker = new ObjectWalker(archive, this, work);
            foreach (int index in file.InOrder())
            {
                ref ObjectEntry entry = ref file.Objects[index];
                if (entry.Removed)
                {
                    continue;
                }
                ObjectType type = file.Types[entry.Type];
                if (type.Root == null)
                {
                    continue;
                }
                switch (type.ClassId)
                {
                    case ScriptAssetClass:
                        continue;
                    case ScriptClass:
                        break;
                    default:
                        PlanEngineType(file, type);
                        break;
                }
                if (!type.Root.Interesting)
                {
                    continue;
                }
                clipIsPlayed = type.ClassId == ClipClass && playedClips.Contains((file, index));
                uint size = walker.Walk(file, entry, type.Root);
                if (size != entry.Size)
                {
                    entry.Size = size;
                    changed.Add(file);
                }
            }
        }

        // ---- rules

        bool IObjectRules.RemovesCall(ObjectFile file, int targetFile, long targetId, string method, string argument)
        {
            string name = null;
            bool harmful = true;
            if (file.TryResolve(targetFile, targetId, out ObjectFile owner, out int target))
            {
                ObjectType type = owner.Types[owner.Objects[target].Type];
                bool isScript = type.ClassId == ScriptClass;
                name = isScript ? type.Script?.FullName : EngineClasses.NameOf(type.ClassId);
                // With its target gone a call is no longer the one the author made.
                harmful = owner.Objects[target].Removed || name == null || method.Length == 0 || policy.BlocksMethod(method) || policy.BlockedTargets.Contains(name) || HasBlockedPrefix(name)
                    || (policy.MethodsByName.Contains(method) && policy.BlocksMethod(argument));
                if (!harmful && policy.Components.Contains(name))
                {
                    return false;
                }
            }
            if (harmful || policy.UnlistedEventTargets == CheckMode.Remove)
            {
                result.Add(BundleFinding.EventCallRemoved, name);
                return true;
            }
            result.Add(BundleFinding.EventCallReported, name);
            return false;
        }

        private bool HasBlockedPrefix(string name)
        {
            foreach (string prefix in policy.BlockedTargetPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        bool IObjectRules.RemovesComponent(ObjectFile file, long gameObject, int targetFile, long targetId)
        {
            if (!file.TryResolve(targetFile, targetId, out ObjectFile owner, out int target))
            {
                return false;
            }
            ref ObjectEntry entry = ref owner.Objects[target];
            if (entry.Removed)
            {
                return true;
            }
            // A component names its object too; whether a script is a component was decided by that.
            if (entry.OwnerId != 0 && owner.TryResolve(entry.OwnerFile, entry.OwnerId, out ObjectFile back, out int index) && back == file && back.Objects[index].Id == gameObject)
            {
                return false;
            }
            result.Add(BundleFinding.UnattachedComponentRemoved);
            return true;
        }

        bool IObjectRules.RemovesAnimationEvents(int count)
        {
            bool removes = clipIsPlayed || policy.UnplayedAnimationEvents == CheckMode.Remove;
            result.Add(removes ? BundleFinding.AnimationEventRemoved : BundleFinding.AnimationEventReported, null, count);
            return removes;
        }

        bool IObjectRules.RemovesManagedReference(string fullName)
        {
            if (policy.ManagedReferences.Contains(fullName))
            {
                return false;
            }
            bool removes = policy.UnlistedManagedReferences == CheckMode.Remove;
            result.Add(removes ? BundleFinding.ManagedReferenceRemoved : BundleFinding.ManagedReferenceReported, fullName);
            return removes;
        }

        bool IObjectRules.IsOwnData(string path, long offset, long size, out string renamed)
        {
            string name = OwnFile(path, out renamed);
            if (name == null)
            {
                return false;
            }
            if (renamed == path)
            {
                renamed = null;
            }
            if (allFiles.TryGetValue(name, out BundleFile file))
            {
                if (offset >= 0 && size >= 0 && offset <= file.Size && size <= file.Size - offset)
                {
                    return true;
                }
            }
            return false;
        }

        void IObjectRules.CheckCallTexts(ObjectFile file, int targetFile, long targetId, string method, string argument, string targetType, out bool cutsArgument, out bool clearsTargetType)
        {
            cutsArgument = false;
            if (argument.Length > 0 && BundleCheckPolicy.LeadsOutside(argument))
            {
                foreach (string part in policy.AddressMethodParts)
                {
                    cutsArgument |= method.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            string name = null;
            if (file.TryResolve(targetFile, targetId, out ObjectFile owner, out int target))
            {
                ObjectType type = owner.Types[owner.Objects[target].Type];
                name = type.ClassId == ScriptClass ? type.Script?.FullName : EngineClasses.NameOf(type.ClassId);
            }
            // An empty name the engine takes from the target. The author's may be that of a base class, which finds the same method.
            int end = targetType.IndexOf(',');
            string stored = (end < 0 ? targetType : targetType.Substring(0, end)).Trim();
            clearsTargetType = targetType.Length > 0 && stored != name && !PlainBaseClasses.Contains(stored);
            if (cutsArgument)
            {
                result.Add(BundleFinding.EventTextCut);
            }
            if (clearsTargetType)
            {
                result.Add(BundleFinding.EventTargetNameCleared);
            }
        }

        void IObjectRules.PathCut(BundleFinding finding) => result.Add(finding);
    }
}
