using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Basis.BundleCheck
{
    /// <summary>What the walk asks about and tells to the check that owns it.</summary>
    internal interface IObjectRules
    {
        bool RemovesCall(ObjectFile file, int targetFile, long targetId, string method, string argument);
        bool RemovesComponent(ObjectFile file, long gameObject, int targetFile, long targetId);
        bool RemovesAnimationEvents(int count);
        bool RemovesManagedReference(string fullName);
        /// <summary>What to do with the texts of an event call that stays: its argument and the type name stored for its target.</summary>
        void CheckCallTexts(ObjectFile file, int targetFile, long targetId, string method, string argument, string targetType, out bool cutsArgument, out bool clearsTargetType);
        bool IsOwnData(string path, long offset, long size, out string renamed);
        void PathCut(BundleFinding finding);
    }

    /// <summary>
    /// Follows a type tree over one object, looks at the fields that matter and takes things out. Everything taken out makes the
    /// object shorter in its place, so nothing else in the file moves.
    /// </summary>
    internal sealed class ObjectWalker
    {
        private const int MaxText = 1 << 20, MaxDepth = 128, HeadSize = 16;
        private const long NullReference = -2;

        private readonly BundleArchive archive;
        private readonly IObjectRules rules;
        private readonly BundleWork work;
        private readonly List<(long At, long Length)> cuts = new List<(long, long)>();
        private readonly List<(long At, long Id)> references = new List<(long, long)>();
        private readonly HashSet<long> removedReferences = new HashSet<long>();
        public readonly List<(int File, long Id)> Pointers = new List<(int, long)>();
        public readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.Ordinal);
        private ObjectFile file;
        private long start, position, end, objectId;
        private int textLength;
        private bool registryRead, pointersOnly;

        public ObjectWalker(BundleArchive archive, IObjectRules rules, BundleWork work)
        {
            this.work = work;
            this.archive = archive;
            this.rules = rules;
        }

        /// <summary>Fills <see cref="Pointers"/> and changes nothing.</summary>
        public void ReadPointers(ObjectFile objectFile, in ObjectEntry entry, TypeNode root)
        {
            pointersOnly = true;
            Walk(objectFile, entry, root);
        }

        /// <summary>Walks an object and returns its new size.</summary>
        public uint Walk(ObjectFile objectFile, in ObjectEntry entry, TypeNode root)
        {
            file = objectFile;
            objectId = entry.Id;
            start = position = entry.Start;
            end = entry.Start + entry.Size;
            registryRead = false;
            cuts.Clear();
            references.Clear();
            removedReferences.Clear();
            Pointers.Clear();
            Texts.Clear();
            Visit(root, 0);
            if (position != end)
            {
                throw new BundleFormatException("an object of the bundle does not match its type");
            }
            foreach ((long at, long id) in references)
            {
                if (removedReferences.Contains(id))
                {
                    WriteInt64(at, NullReference);
                }
            }
            return Compact();
        }

        /// <summary>Closes the gaps of what was taken out so far and returns the new size.</summary>
        public uint Compact()
        {
            if (cuts.Count == 0)
            {
                return (uint)(end - start);
            }
            cuts.Sort((left, right) => left.At.CompareTo(right.At));
            byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
            long to = cuts[0].At;
            for (int index = 0; index < cuts.Count; index++)
            {
                long from = cuts[index].At + cuts[index].Length, until = index + 1 < cuts.Count ? cuts[index + 1].At : end;
                if (until < from)
                {
                    throw new BundleFormatException("an object of the bundle does not match its type");
                }
                while (from < until)
                {
                    Span<byte> part = buffer.AsSpan(0, (int)Math.Min(buffer.Length, until - from));
                    archive.Read(from, part);
                    archive.Overwrite(to, part);
                    from += part.Length;
                    to += part.Length;
                }
            }
            uint size = (uint)(to - start);
            Array.Clear(buffer, 0, (int)Math.Min(buffer.Length, end - to));
            while (to < end)
            {
                int count = (int)Math.Min(buffer.Length, end - to);
                archive.Overwrite(to, buffer.AsSpan(0, count));
                to += count;
            }
            ArrayPool<byte>.Shared.Return(buffer);
            return size;
        }

        // Only whole steps of four, so that what follows keeps its alignment.
        private long Cut(long at, long length)
        {
            if ((((at - start) | length) & 3) != 0)
            {
                throw new BundleFormatException("an object of the bundle is not aligned");
            }
            if (length > 0)
            {
                cuts.Add((at, length));
            }
            return length;
        }

        // ---- values

        private void Advance(long count)
        {
            if (count < 0 || count > end - position)
            {
                throw new BundleFormatException("an object of the bundle ends too early");
            }
            position += count;
        }

        private void Align()
        {
            long aligned = start + ((position - start + 3) & ~3L);
            if (aligned > end)
            {
                throw new BundleFormatException("an object of the bundle ends too early");
            }
            position = aligned;
        }

        private int ReadInt32()
        {
            long at = position;
            Advance(4);
            Span<byte> bytes = stackalloc byte[4];
            archive.Read(at, bytes);
            return BinaryPrimitives.ReadInt32LittleEndian(bytes);
        }

        private long ReadInt64()
        {
            long at = position;
            Advance(8);
            Span<byte> bytes = stackalloc byte[8];
            archive.Read(at, bytes);
            return BinaryPrimitives.ReadInt64LittleEndian(bytes);
        }

        private void WriteInt32(long at, int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            archive.Overwrite(at, bytes);
        }

        private void WriteInt64(long at, long value)
        {
            Span<byte> bytes = stackalloc byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
            archive.Overwrite(at, bytes);
        }

        private int ReadCount()
        {
            int count = ReadInt32();
            if (count < 0 || count > end - position)
            {
                throw new BundleFormatException("an object of the bundle states an impossible count");
            }
            return count;
        }

        // A length, that many bytes and the padding after them, as the engine stores every text.
        private string ReadText()
        {
            int length = ReadCount();
            if (length > MaxText)
            {
                throw new BundleFormatException("a text of the bundle is too long");
            }
            textLength = length;
            string text = string.Empty;
            if (length > 0)
            {
                byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
                archive.Read(position, buffer.AsSpan(0, length));
                text = Encoding.UTF8.GetString(buffer, 0, length);
                ArrayPool<byte>.Shared.Return(buffer);
            }
            Advance(length);
            Align();
            return text;
        }

        private string ReadText(TypeNode node)
        {
            if (!node.IsString || !(node.Aligns || node.Children[0].Aligns))
            {
                throw new BundleFormatException("a type of the bundle stores a text in an unknown way");
            }
            return ReadText();
        }

        // Empties the text that was just read.
        private void ClearText(long at, long textEnd)
        {
            if (((at - start) & 3) == 0)
            {
                WriteInt32(at, 0);
                Cut(at + 4, textEnd - at - 4);
                return;
            }
            // Out of step nothing can be taken out, so it becomes a name that no file has.
            Span<byte> marks = stackalloc byte[256];
            archive.Read(at, marks.Slice(0, 4));
            int length = BinaryPrimitives.ReadInt32LittleEndian(marks);
            marks.Fill((byte)'?');
            for (int done = 0; done < length; done += marks.Length)
            {
                archive.Overwrite(at + 4 + done, marks.Slice(0, Math.Min(marks.Length, length - done)));
            }
        }

        private void Step(int depth)
        {
            work.SpendStep();
            if (depth > MaxDepth)
            {
                throw new BundleFormatException("an object of the bundle is nested too deeply");
            }
        }

        private void Skip(TypeNode node, int depth)
        {
            Step(depth);
            if (node.FixedSize >= 0 && (!node.NeedsAlignedStart || ((position - start) & 3) == 0))
            {
                Advance(node.FixedSize);
                return;
            }
            if (node.IsArray)
            {
                int count = ReadCount();
                TypeNode element = node.Children[1];
                if (element.FixedSize >= 0 && (!element.NeedsAlignedStart || (((position - start) | (long)element.FixedSize) & 3) == 0))
                {
                    Advance((long)count * element.FixedSize);
                }
                else
                {
                    for (int index = 0; index < count; index++)
                    {
                        Skip(element, depth + 1);
                    }
                }
            }
            else
            {
                foreach (TypeNode child in node.Children)
                {
                    Skip(child, depth + 1);
                }
                if (node.Children.Length == 0)
                {
                    Advance(node.Size);
                }
            }
            if (node.Aligns)
            {
                Align();
            }
        }

        // ---- fields

        // Nesting counts the classes and structs on the way to a field; lists do not add to it.
        private void Visit(TypeNode node, int depth)
        {
            if (!node.Interesting || (pointersOnly && node.Use != FieldUse.None && node.Use != FieldUse.Pointer))
            {
                Skip(node, depth);
                return;
            }
            Step(depth);
            long at = position;
            switch (node.Use)
            {
                case FieldUse.Pointer:
                    Pointers.Add((ReadInt32(), ReadInt64()));
                    break;
                case FieldUse.EventCalls:
                    VisitCalls(node);
                    return;
                case FieldUse.AnimationEvents:
                    VisitAnimationEvents(node, depth);
                    return;
                case FieldUse.Components:
                    VisitComponents(node);
                    return;
                case FieldUse.StreamedData:
                    VisitStreamedData(node);
                    return;
                case FieldUse.Text:
                    if (!Texts.TryAdd(node.Name, ReadText(node)))
                    {
                        throw new BundleFormatException("an object of the bundle holds a field twice");
                    }
                    return;
                case FieldUse.OutsidePath:
                case FieldUse.ClearedPath:
                    string text = ReadText(node);
                    if (node.Use == FieldUse.ClearedPath ? text.Length > 0 : BundleCheckPolicy.LeadsOutside(text))
                    {
                        rules.PathCut(BundleFinding.TextPathCut);
                        ClearText(at, position);
                    }
                    return;
                case FieldUse.ManagedReference:
                    references.Add((at, ReadInt64()));
                    break;
                case FieldUse.Registry:
                    VisitRegistry2();
                    return;
                default:
                    if (node.IsArray)
                    {
                        int count = ReadCount();
                        for (int index = 0; index < count; index++)
                        {
                            Visit(node.Children[1], depth + 1);
                        }
                    }
                    else
                    {
                        foreach (TypeNode child in node.Children)
                        {
                            if ((child.Flags & TypeNode.RegistryBeforeFlag) != 0)
                            {
                                VisitRegistry3();
                            }
                            Visit(child, depth + 1);
                        }
                    }
                    break;
            }
            if (node.Aligns)
            {
                Align();
            }
        }

        internal enum CallPart
        {
            None,
            Target,
            Method,
            TargetType,
            Arguments,
            TextArgument,
        }

        /// <summary>What a field of a stored event call is, by its present or its former name.</summary>
        internal static CallPart PartOf(string field)
        {
            switch (field)
            {
                case "m_Target":
                case "instance":
                    return CallPart.Target;
                case "m_MethodName":
                case "methodName":
                    return CallPart.Method;
                case "m_TargetAssemblyTypeName":
                    return CallPart.TargetType;
                case "m_Arguments":
                case "arguments":
                    return CallPart.Arguments;
                case "m_StringArgument":
                case "stringArgument":
                    return CallPart.TextArgument;
                default:
                    return CallPart.None;
            }
        }

        // One stored call as it is read.
        private struct StoredCall
        {
            public int TargetFile;
            public long TargetId, TypeAt, TypeEnd, ArgumentAt, ArgumentEnd;
            public string Method, TargetType, Argument;
            // Which parts were there; one that comes twice or in another shape makes the call unreadable.
            public int Seen;
            public bool Unreadable;

            public bool Takes(CallPart part, bool rightShape)
            {
                int bit = 1 << (int)part;
                bool takes = rightShape && (Seen & bit) == 0;
                Seen |= bit;
                Unreadable |= !takes;
                return takes;
            }
        }

        private void VisitCalls(TypeNode node)
        {
            TypeNode element = node.Element;
            long countAt = position;
            int count = ReadCount(), removed = 0;
            for (int index = 0; index < count; index++)
            {
                long at = position;
                StoredCall call = new StoredCall { Method = string.Empty, TargetType = string.Empty, Argument = string.Empty };
                foreach (TypeNode field in element.Children)
                {
                    ReadCallPart(field, ref call, false);
                }
                if (element.Aligns)
                {
                    Align();
                }
                // No event class of the engine is written like that, so the call is no author's.
                string method = call.Unreadable ? string.Empty : call.Method;
                if (rules.RemovesCall(file, call.TargetFile, call.TargetId, method, call.Argument))
                {
                    Cut(at, position - at);
                    removed++;
                    continue;
                }
                rules.CheckCallTexts(file, call.TargetFile, call.TargetId, method, call.Argument, call.TargetType, out bool cutsArgument, out bool clearsTargetType);
                if (cutsArgument)
                {
                    ClearText(call.ArgumentAt, call.ArgumentEnd);
                }
                if (clearsTargetType)
                {
                    ClearText(call.TypeAt, call.TypeEnd);
                }
            }
            if (removed > 0)
            {
                WriteInt32(countAt, count - removed);
            }
            CloseList(node);
        }

        private void ReadCallPart(TypeNode field, ref StoredCall call, bool inArguments)
        {
            CallPart part = PartOf(field.Name);
            if (part == CallPart.None || (part == CallPart.TextArgument) != inArguments)
            {
                Skip(field, 0);
                return;
            }
            bool rightShape = part == CallPart.Target ? field.IsPointer && !field.Aligns : part == CallPart.Arguments ? !field.IsArray && field.Element == null && !field.IsManagedReference : field.IsString;
            if (!call.Takes(part, rightShape))
            {
                Skip(field, 0);
                return;
            }
            long at = position;
            switch (part)
            {
                case CallPart.Target:
                    call.TargetFile = ReadInt32();
                    call.TargetId = ReadInt64();
                    break;
                case CallPart.Method:
                    call.Method = ReadText(field);
                    break;
                case CallPart.TargetType:
                    call.TypeAt = at;
                    call.TargetType = ReadText(field);
                    call.TypeEnd = position;
                    break;
                case CallPart.TextArgument:
                    call.ArgumentAt = at;
                    call.Argument = ReadText(field);
                    call.ArgumentEnd = position;
                    break;
                default:
                    if (field.Children.Length == 0)
                    {
                        Skip(field, 0);
                        break;
                    }
                    foreach (TypeNode argument in field.Children)
                    {
                        ReadCallPart(argument, ref call, true);
                    }
                    if (field.Aligns)
                    {
                        Align();
                    }
                    break;
            }
        }

        // The padding after a list whose elements all end on a multiple of four.
        private void CloseList(TypeNode list)
        {
            if (((position - start) & 3) != 0)
            {
                throw new BundleFormatException("an object of the bundle does not match its type");
            }
        }

        private void VisitAnimationEvents(TypeNode node, int depth)
        {
            long countAt = position;
            int count = ReadCount();
            long at = position;
            for (int index = 0; index < count; index++)
            {
                Skip(node.Element, depth);
            }
            CloseList(node);
            if (count > 0 && rules.RemovesAnimationEvents(count))
            {
                Cut(at, position - at);
                WriteInt32(countAt, 0);
            }
        }

        private void VisitComponents(TypeNode node)
        {
            long countAt = position;
            int count = ReadCount(), removed = 0;
            for (int index = 0; index < count; index++)
            {
                long at = position;
                if (rules.RemovesComponent(file, objectId, ReadInt32(), ReadInt64()))
                {
                    Cut(at, position - at);
                    removed++;
                }
            }
            if (removed > 0)
            {
                WriteInt32(countAt, count - removed);
            }
        }

        private void VisitStreamedData(TypeNode node)
        {
            long textAt = 0, textEnd = 0, offsetAt = 0, sizeAt = 0, offset = 0, size = 0;
            int offsetLength = 0, sizeLength = 0, pathLength = 0;
            string path = string.Empty;
            foreach (TypeNode field in node.Children)
            {
                long at = position;
                if (field.IsString)
                {
                    path = ReadText(field);
                    pathLength = textLength;
                    textAt = at;
                    textEnd = position;
                    continue;
                }
                bool wide = field.FixedSize == 8;
                long value = wide ? ReadInt64() : (uint)ReadInt32();
                if (field.Name == "offset" || field.Name == "m_Offset")
                {
                    offsetAt = at;
                    offsetLength = field.FixedSize;
                    offset = value;
                }
                else
                {
                    sizeAt = at;
                    sizeLength = field.FixedSize;
                    size = value;
                }
            }
            CloseList(node);
            if (path.Length == 0)
            {
                return;
            }
            if (rules.IsOwnData(path, offset, size, out string renamed))
            {
                if (renamed != null)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(renamed);
                    if (bytes.Length != pathLength)
                    {
                        throw new BundleFormatException("a file name of the bundle is not readable");
                    }
                    archive.Overwrite(textAt + 4, bytes);
                }
                return;
            }
            rules.PathCut(BundleFinding.DataPathCut);
            Span<byte> zeros = stackalloc byte[8];
            zeros.Clear();
            archive.Overwrite(offsetAt, zeros.Slice(0, offsetLength));
            archive.Overwrite(sizeAt, zeros.Slice(0, sizeLength));
            ClearText(textAt, textEnd);
        }

        // ---- [SerializeReference]

        private TypeNode ReferencedRoot(string className, string namespaceName, string assembly)
        {
            ObjectType type = file.ReferenceType(className, namespaceName, assembly);
            if (type?.Root == null)
            {
                throw new BundleFormatException("a managed reference of the bundle has no type");
            }
            return type.Root;
        }

        private void OpenRegistry()
        {
            if (registryRead)
            {
                throw new BundleFormatException("an object of the bundle holds two reference lists");
            }
            registryRead = true;
        }

        // Up to file format 25, at the end of the object: every entry names its class.
        private void VisitRegistry2()
        {
            OpenRegistry();
            if (ReadInt32() != 2)
            {
                throw new BundleFormatException("a managed reference list of the bundle is of an unknown kind");
            }
            long countAt = position;
            int count = ReadCount(), removed = 0;
            for (int index = 0; index < count; index++)
            {
                long at = position;
                long id = ReadInt64();
                string className = ReadText(), namespaceName = ReadText(), assembly = ReadText();
                if (className.Length == 0)
                {
                    continue;
                }
                int known = cuts.Count;
                Visit(ReferencedRoot(className, namespaceName, assembly), 0);
                Align();
                if (rules.RemovesManagedReference(ScriptName.FullNameOf(className, namespaceName)))
                {
                    cuts.RemoveRange(known, cuts.Count - known);
                    Cut(at, position - at);
                    removedReferences.Add(id);
                    removed++;
                }
            }
            if (removed > 0)
            {
                WriteInt32(countAt, count - removed);
            }
        }

        // File format 26, after the base fields: the classes, then a head for every entry, then the data of
        // all entries in the same order.
        private void VisitRegistry3()
        {
            OpenRegistry();
            if (ReadInt32() != 3)
            {
                throw new BundleFormatException("a managed reference list of the bundle is of an unknown kind");
            }
            long sizeAt = position;
            int size = ReadCount();
            long listEnd = position + size, taken = 0;
            long typeCountAt = position;
            int typeCount = ReadCount(), typesKept = 0;
            (TypeNode Root, int Index)[] types = new (TypeNode, int)[Math.Min(typeCount, (int)Math.Min(int.MaxValue, (listEnd - position) / 12 + 1))];
            for (int index = 0; index < typeCount; index++)
            {
                long at = position;
                if (index >= types.Length)
                {
                    throw new BundleFormatException("a managed reference list of the bundle is damaged");
                }
                string className = ReadText(), namespaceName = ReadText(), assembly = ReadText();
                TypeNode root = className.Length == 0 ? null : ReferencedRoot(className, namespaceName, assembly);
                if (className.Length > 0 && rules.RemovesManagedReference(ScriptName.FullNameOf(className, namespaceName)))
                {
                    taken += Cut(at, position - at);
                    types[index] = (root, -1);
                }
                else
                {
                    types[index] = (root, typesKept++);
                }
            }
            long countAt = position;
            int count = ReadCount(), removed = 0;
            if (count > (listEnd - position) / HeadSize)
            {
                throw new BundleFormatException("a managed reference list of the bundle is damaged");
            }
            long headsAt = position;
            Advance((long)count * HeadSize);
            Span<byte> head = stackalloc byte[HeadSize];
            for (int index = 0; index < count; index++)
            {
                long headAt = headsAt + (long)index * HeadSize, dataAt = position;
                archive.Read(headAt, head);
                long id = BinaryPrimitives.ReadInt64LittleEndian(head);
                int type = BinaryPrimitives.ReadInt32LittleEndian(head.Slice(8)), dataSize = BinaryPrimitives.ReadInt32LittleEndian(head.Slice(12));
                if (type == -1 && dataSize == 0 && id < 0)
                {
                    continue;
                }
                if (type < 0 || type >= types.Length || dataSize < 0 || (types[type].Root == null && dataSize != 0))
                {
                    throw new BundleFormatException("a managed reference of the bundle has no type");
                }
                int known = cuts.Count;
                if (types[type].Root != null)
                {
                    Visit(types[type].Root, 0);
                }
                if (position != dataAt + dataSize)
                {
                    Align();
                    if (position != dataAt + dataSize)
                    {
                        throw new BundleFormatException("a managed reference of the bundle does not match its type");
                    }
                }
                if (types[type].Index < 0)
                {
                    cuts.RemoveRange(known, cuts.Count - known);
                    taken += Cut(headAt, HeadSize) + Cut(dataAt, position - dataAt);
                    removedReferences.Add(id);
                    removed++;
                    continue;
                }
                long inside = 0;
                for (int cut = known; cut < cuts.Count; cut++)
                {
                    inside += cuts[cut].Length;
                }
                if (inside > 0)
                {
                    taken += inside;
                    WriteInt32(headAt + 12, (int)(dataSize - inside));
                }
                WriteInt32(headAt + 8, types[type].Index);
            }
            if (position != listEnd)
            {
                throw new BundleFormatException("a managed reference list of the bundle is damaged");
            }
            if (taken > 0)
            {
                WriteInt32(typeCountAt, typesKept);
                WriteInt32(countAt, count - removed);
                WriteInt32(sizeAt, (int)(size - taken));
            }
        }
    }
}
