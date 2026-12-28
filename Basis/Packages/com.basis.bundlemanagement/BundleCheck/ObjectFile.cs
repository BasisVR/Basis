using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Basis.BundleCheck
{
    internal sealed class ScriptName
    {
        public string Class, Namespace, Assembly;
        public string FullName => FullNameOf(Class, Namespace);

        public static string FullNameOf(string className, string namespaceName)
        {
            string name = namespaceName.Length == 0 ? className : namespaceName + "." + className;
            return name.IndexOf('/') < 0 ? name : name.Replace('/', '+');
        }
    }

    internal sealed class ObjectType
    {
        public int ClassId, ScriptIndex;
        public Hash128 ScriptId, LayoutHash;
        public int LayoutHashAt;
        /// <summary>Where the type tree is stored; the hash and the range it covers only from format 23.</summary>
        public int FieldsAt, StoredFields, TreeHashAt, TreeAt, TreeSize;
        public TypeNode Root;
        public List<(TypeNode Node, int Level)> Fields;
        // Reference types only.
        public string Class, Namespace, Assembly;
        public ScriptName Script;
        public bool Named, Planned;
        public int ScriptFile = -1, ScriptObject = -1;
    }

    internal struct ObjectEntry
    {
        public long Id, Start;
        public uint Size;
        public int Type;
        public bool Removed;
        /// <summary>For a component: the object it names as its own.</summary>
        public int OwnerFile;
        public long OwnerId;
    }

    /// <summary>A file reference: the place its path is stored at, and the file of the bundle it means (or none).</summary>
    internal sealed class FileReference
    {
        public string Path;
        public int PathAt, PathLength;
        public ObjectFile Target;
    }

    /// <summary>A file of objects (serialized file, formats 22 to 26, little-endian).</summary>
    internal sealed class ObjectFile
    {
        public const int OldestFormat = 22, NewestFormat = 26;
        private const int HeaderSize = 0x30, SharedTreesFormat = 26, TreeHashFormat = 23, MaxFields = 200000, MaxMetadata = 128 << 20, MaxName = 1024, MaxNames = 32 << 20;
        private const uint TreeMagic = 0x7474686D;

        private sealed class StoredTree
        {
            public List<(TypeNode Node, int Level)> Fields;
            public List<int> References;
            public Hash128[] Shared = Array.Empty<Hash128>();
            public bool Expanding;
        }

        private readonly BundleArchive archive;
        private readonly BundleWork work;
        private readonly byte[] metadata;
        private readonly int objectsAt, objectsEnd;
        public readonly BundleFile File;
        /// <summary>Its place in the check's list of files.</summary>
        public int Index;
        /// <summary>Engine version and platform it states to be built with.</summary>
        public readonly string EngineVersion;
        public readonly int Platform;
        public readonly int Format;
        public readonly long DataStart;
        public readonly bool HasTypeTrees;
        public readonly ObjectType[] Types, ReferenceTypes;
        public readonly ObjectEntry[] Objects;
        public readonly (int File, long Id)[] Scripts;
        public readonly FileReference[] References;
        private readonly Dictionary<long, int> byId;
        private readonly Dictionary<(string, string, string), ObjectType> referenceTypes = new Dictionary<(string, string, string), ObjectType>();
        // The names of the type tree being read, by their place.
        private readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        private int namesRead;
        private int[] order;

        /// <summary>The format of a file of objects, or -1 when the file is none.</summary>
        public static int FormatOf(BundleArchive archive, BundleFile file)
        {
            if (file.Size < HeaderSize)
            {
                return -1;
            }
            Span<byte> header = stackalloc byte[16];
            archive.Read(file.Offset, header);
            int format = BinaryPrimitives.ReadInt32BigEndian(header.Slice(8));
            return format >= 5 && format < 200 ? format : -1;
        }

        public ObjectFile(BundleArchive archive, BundleFile file, int format, BundleWork work)
        {
            this.archive = archive;
            this.work = work;
            File = file;
            Format = format;
            Span<byte> header = stackalloc byte[HeaderSize];
            archive.Read(file.Offset, header);
            uint size = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(0x14));
            long length = BinaryPrimitives.ReadInt64BigEndian(header.Slice(0x18)), dataOffset = BinaryPrimitives.ReadInt64BigEndian(header.Slice(0x20));
            if (header[0x10] != 0 || length > file.Size || size > file.Size - HeaderSize || dataOffset < HeaderSize + size || dataOffset > file.Size)
            {
                throw new BundleFormatException("a file of the bundle has a wrong header");
            }
            if (size > MaxMetadata)
            {
                throw BundleWork.TooMuch();
            }
            DataStart = file.Offset + dataOffset;
            metadata = new byte[size];
            archive.Read(file.Offset + HeaderSize, metadata);
            ByteReader reader = new ByteReader(metadata, 0, metadata.Length, false);
            EngineVersion = Encoding.ASCII.GetString(reader.CStringBytes());
            Platform = reader.Int32();
            HasTypeTrees = reader.Byte() != 0;
            Types = new ObjectType[reader.Count(23)];
            List<StoredTree> trees = new List<StoredTree>();
            for (int index = 0; index < Types.Length; index++)
            {
                Types[index] = ReadType(reader, false, trees);
            }
            objectsAt = reader.Position;
            Objects = new ObjectEntry[reader.Count(24)];
            byId = new Dictionary<long, int>(Objects.Length);
            for (int index = 0; index < Objects.Length; index++)
            {
                reader.Align(4);
                ObjectEntry entry = new ObjectEntry { Id = reader.Int64(), Start = reader.Int64(), Size = reader.UInt32(), Type = reader.Int32() };
                if (entry.Start < 0 || entry.Start > file.Size - dataOffset || entry.Size > file.Size - dataOffset - entry.Start || entry.Type < 0 || entry.Type >= Types.Length)
                {
                    throw new BundleFormatException("an object of the bundle lies outside its file");
                }
                if ((entry.Start & 3) != 0 || entry.Id == 0 || !byId.TryAdd(entry.Id, index))
                {
                    throw new BundleFormatException("an object of the bundle has no place or number of its own");
                }
                entry.Start += DataStart;
                Objects[index] = entry;
            }
            objectsEnd = reader.Position;
            CheckObjects();
            Scripts = new (int, long)[reader.Count(12)];
            for (int index = 0; index < Scripts.Length; index++)
            {
                int owner = reader.Int32();
                reader.Align(4);
                Scripts[index] = (owner, reader.Int64());
            }
            References = new FileReference[reader.Count(22)];
            work.SpendReferences(References.Length);
            for (int index = 0; index < References.Length; index++)
            {
                reader.CStringBytes();
                reader.Skip(20);
                int at = reader.Position;
                string path = reader.CString();
                References[index] = new FileReference { Path = path, PathAt = at, PathLength = reader.Position - at - 1 };
            }
            ReferenceTypes = new ObjectType[reader.Count(23)];
            for (int index = 0; index < ReferenceTypes.Length; index++)
            {
                ObjectType type = ReferenceTypes[index] = ReadType(reader, true, trees);
                if (type.Class != null && !referenceTypes.TryAdd((type.Class, type.Namespace, type.Assembly), type))
                {
                    throw new BundleFormatException("a type of the bundle is stored twice");
                }
            }
            Dictionary<Hash128, StoredTree> shared = new Dictionary<Hash128, StoredTree>();
            if (format >= SharedTreesFormat)
            {
                int count = reader.Count(20);
                for (int index = 0; index < count; index++)
                {
                    StoredTree tree = ReadTree(reader, out Hash128 hash);
                    if (tree != null && !shared.TryAdd(hash, tree))
                    {
                        throw new BundleFormatException("a type of the bundle is stored twice");
                    }
                }
            }
            reader.CStringBytes();
            if (reader.Left != 0)
            {
                throw new BundleFormatException("the object list of the bundle is damaged");
            }
            for (int index = 0; index < trees.Count; index++)
            {
                ObjectType type = index < Types.Length ? Types[index] : ReferenceTypes[index - Types.Length];
                if (trees[index] == null)
                {
                    continue;
                }
                List<(TypeNode, int)> fields = new List<(TypeNode, int)>();
                Expand(trees[index], shared, fields, 0, false);
                type.Root = TypeNode.Build(fields);
                type.Fields = fields;
            }
        }

        /// <summary>The objects by their place, so that every block is unpacked once.</summary>
        public int[] InOrder()
        {
            if (order == null)
            {
                order = new int[Objects.Length];
                long[] starts = new long[Objects.Length];
                bool sorted = true;
                for (int index = 0; index < order.Length; index++)
                {
                    order[index] = index;
                    starts[index] = Objects[index].Start;
                    sorted &= index == 0 || starts[index] >= starts[index - 1];
                }
                if (!sorted)
                {
                    Array.Sort(starts, order);
                }
            }
            return order;
        }

        /// <summary>Whether a file that is named as raw data starts with the header of a file of objects.</summary>
        public static bool LooksLikeOne(BundleArchive archive, BundleFile file)
        {
            if (file.Size < HeaderSize)
            {
                return false;
            }
            Span<byte> header = stackalloc byte[HeaderSize];
            archive.Read(file.Offset, header);
            int format = BinaryPrimitives.ReadInt32BigEndian(header.Slice(8));
            long length = BinaryPrimitives.ReadInt64BigEndian(header.Slice(0x18)), dataOffset = BinaryPrimitives.ReadInt64BigEndian(header.Slice(0x20));
            return format >= 5 && format < 200 && header[0x10] <= 1 && length > 0 && length <= file.Size && dataOffset >= HeaderSize && dataOffset <= length;
        }

        private void CheckObjects()
        {
            ObjectEntry[] sorted = (ObjectEntry[])Objects.Clone();
            Array.Sort(sorted, (left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : left.Size.CompareTo(right.Size));
            for (int index = 1; index < sorted.Length; index++)
            {
                if (sorted[index].Start < sorted[index - 1].Start + sorted[index - 1].Size)
                {
                    throw new BundleFormatException("two objects of the bundle share a place");
                }
            }
        }

        private ObjectType ReadType(ByteReader reader, bool reference, List<StoredTree> trees)
        {
            ObjectType type = new ObjectType { ClassId = reader.Int32() };
            reader.Skip(1);
            type.ScriptIndex = reader.Int16();
            if ((reference && type.ScriptIndex >= 0) || type.ClassId == 114)
            {
                type.ScriptId = new Hash128(reader.Bytes(16));
            }
            type.LayoutHashAt = reader.Position;
            type.LayoutHash = new Hash128(reader.Bytes(16));
            StoredTree tree = null;
            if (HasTypeTrees)
            {
                tree = ReadTree(reader, out _, type);
                if (reference)
                {
                    type.Class = reader.CString();
                    type.Namespace = reader.CString();
                    type.Assembly = reader.CString();
                }
                else
                {
                    reader.Skip(4 * reader.Count(4));
                }
            }
            trees.Add(tree);
            return type;
        }

        private StoredTree ReadTree(ByteReader reader, out Hash128 hash, ObjectType type = null)
        {
            hash = default;
            int end = -1, hashAt = reader.Position, treeAt = 0;
            if (Format >= TreeHashFormat)
            {
                hash = new Hash128(reader.Bytes(16));
                int size = reader.Count(1);
                if (size == 0)
                {
                    return null;
                }
                int start = treeAt = reader.Position;
                end = start + size;
                if (XxHash128.Compute(reader.Bytes(size)) != hash)
                {
                    throw new BundleFormatException("a type of the bundle does not match its hash");
                }
                reader.Position = start;
                if (reader.UInt32() != TreeMagic)
                {
                    throw new BundleFormatException("a type of the bundle is not readable");
                }
                reader.Int32();
            }
            int count = reader.Int32(), textLength = reader.Int32();
            if (count <= 0 || count > MaxFields || count > reader.Left / 32)
            {
                throw new BundleFormatException("a type of the bundle is not readable");
            }
            int fieldsAt = reader.Position;
            if (type != null)
            {
                type.FieldsAt = fieldsAt;
                type.StoredFields = count;
                type.TreeHashAt = hashAt;
                type.TreeAt = treeAt;
                type.TreeSize = end - treeAt;
            }
            reader.Skip(count * 32);
            ReadOnlySpan<byte> text = reader.Bytes(textLength);
            int after = reader.Position;
            StoredTree tree = new StoredTree { Fields = new List<(TypeNode, int)>(count) };
            reader.Position = fieldsAt;
            names.Clear();
            for (int index = 0; index < count; index++)
            {
                TypeNode node = new TypeNode { Version = reader.UInt16() };
                int level = reader.Byte();
                node.Flags = reader.Byte();
                node.Type = Text(text, reader.UInt32());
                node.Name = Text(text, reader.UInt32());
                node.Size = reader.Int32();
                reader.Skip(4);
                node.Meta = reader.UInt32();
                long reference = reader.Int64();
                if ((node.Flags & TypeNode.SharedFlag) != 0)
                {
                    tree.References ??= new List<int>();
                    while (tree.References.Count < index)
                    {
                        tree.References.Add(-1);
                    }
                    tree.References.Add(reference >= 0 && reference < int.MaxValue ? (int)reference : int.MaxValue);
                }
                tree.Fields.Add((node, level));
            }
            reader.Position = after;
            if (end >= 0)
            {
                if (reader.Position < end)
                {
                    tree.Shared = new Hash128[reader.Count(16)];
                    for (int index = 0; index < tree.Shared.Length; index++)
                    {
                        tree.Shared[index] = new Hash128(reader.Bytes(16));
                    }
                }
                if (reader.Position != end)
                {
                    throw new BundleFormatException("a type of the bundle has a wrong size");
                }
            }
            return tree;
        }

        private string Text(ReadOnlySpan<byte> text, uint offset)
        {
            if (names.TryGetValue(offset, out string known))
            {
                return known;
            }
            if ((offset & 0x80000000) != 0)
            {
                return names[offset] = CommonStrings.At(offset & 0x7FFFFFFF) ?? throw new BundleFormatException("a type of the bundle uses an unknown name");
            }
            if (offset >= text.Length)
            {
                throw new BundleFormatException("a type of the bundle uses an unknown name");
            }
            text = text.Slice((int)offset);
            int length = text.IndexOf((byte)0);
            length = length < 0 ? text.Length : length;
            namesRead += Math.Min(length, MaxName + 1);
            if (length > MaxName || namesRead > MaxNames)
            {
                throw new BundleFormatException("the names in the types of the bundle are too long");
            }
            return names[offset] = Encoding.UTF8.GetString(text.Slice(0, length));
        }

        // Format 26 stores common parts (strings, lists, pointers) once and names them by hash.
        private void Expand(StoredTree tree, Dictionary<Hash128, StoredTree> shared, List<(TypeNode, int)> output, int level, bool childrenOnly)
        {
            if (tree.Expanding || level > 60)
            {
                throw new BundleFormatException("a type of the bundle contains itself");
            }
            tree.Expanding = true;
            try
            {
                ExpandFields(tree, shared, output, level, childrenOnly);
            }
            finally
            {
                tree.Expanding = false;
            }
        }

        private void ExpandFields(StoredTree tree, Dictionary<Hash128, StoredTree> shared, List<(TypeNode, int)> output, int level, bool childrenOnly)
        {
            for (int index = 0; index < tree.Fields.Count; index++)
            {
                (TypeNode source, int depth) = tree.Fields[index];
                work.SpendField();
                if (childrenOnly && index == 0)
                {
                    continue;
                }
                output.Add((new TypeNode { Type = source.Type, Name = source.Name, Size = source.Size, Version = source.Version, Flags = source.Flags & ~TypeNode.SharedFlag, Meta = source.Meta }, level + depth));
                if ((source.Flags & TypeNode.SharedFlag) == 0)
                {
                    continue;
                }
                int reference = tree.References[index];
                if (reference >= tree.Shared.Length || !shared.TryGetValue(tree.Shared[reference], out StoredTree part) || (index + 1 < tree.Fields.Count && tree.Fields[index + 1].Level > depth))
                {
                    throw new BundleFormatException("a type of the bundle is not complete");
                }
                Expand(part, shared, output, level + depth, true);
            }
        }

        public int IndexOf(long id) => byId.TryGetValue(id, out int index) ? index : -1;

        /// <summary>The object a pointer means, or false when it leads out of the bundle or to nothing.</summary>
        public bool TryResolve(int fileIndex, long id, out ObjectFile file, out int index)
        {
            file = fileIndex == 0 ? this : fileIndex > 0 && fileIndex <= References.Length ? References[fileIndex - 1].Target : null;
            index = file == null || id == 0 ? -1 : file.IndexOf(id);
            return index >= 0;
        }

        public ObjectType ReferenceType(string className, string namespaceName, string assembly)
        {
            referenceTypes.TryGetValue((className, namespaceName, assembly), out ObjectType found);
            return found;
        }

        /// <summary>Overwrites a reference's path with one of the same length.</summary>
        public void SetPath(FileReference reference, ReadOnlySpan<byte> path)
        {
            path.CopyTo(metadata.AsSpan(reference.PathAt, reference.PathLength));
        }

        /// <summary>Takes a flag off a field of a type whose tree is stored whole, as up to format 25.</summary>
        public bool ClearFlag(ObjectType type, TypeNode node, int flag)
        {
            int index = type.Fields.FindIndex(field => ReferenceEquals(field.Node, node));
            if (index < 0 || type.StoredFields != type.Fields.Count || Format >= SharedTreesFormat)
            {
                return false;
            }
            node.Flags &= ~flag;
            metadata[type.FieldsAt + index * 32 + 3] = (byte)(metadata[type.FieldsAt + index * 32 + 3] & ~flag);
            if (Format >= TreeHashFormat)
            {
                XxHash128.Compute(metadata.AsSpan(type.TreeAt, type.TreeSize)).CopyTo(metadata.AsSpan(type.TreeHashAt));
            }
            return true;
        }

        public void SetLayoutHash(ObjectType type, Hash128 hash)
        {
            hash.CopyTo(metadata.AsSpan(type.LayoutHashAt));
            type.LayoutHash = hash;
        }

        /// <summary>Stores the object list without the removed ones, with the new sizes, and the changed paths.</summary>
        public void Save()
        {
            byte[] changed = new byte[metadata.Length];
            Buffer.BlockCopy(metadata, 0, changed, 0, objectsAt);
            int to = objectsAt + 4, kept = 0;
            foreach (ObjectEntry entry in Objects)
            {
                if (entry.Removed)
                {
                    continue;
                }
                kept++;
                to = (to + 3) & ~3;
                BinaryPrimitives.WriteInt64LittleEndian(changed.AsSpan(to), entry.Id);
                BinaryPrimitives.WriteInt64LittleEndian(changed.AsSpan(to + 8), entry.Start - DataStart);
                BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(to + 16), entry.Size);
                BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(to + 20), entry.Type);
                to += 24;
            }
            BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(objectsAt), kept);
            if (kept == 0)
            {
                throw new BundleFormatException("nothing of the bundle is allowed");
            }
            Buffer.BlockCopy(metadata, objectsEnd, changed, to, metadata.Length - objectsEnd);
            to += metadata.Length - objectsEnd;
            archive.Overwrite(File.Offset + HeaderSize, changed);
            if (to != metadata.Length)
            {
                Span<byte> size = stackalloc byte[4];
                BinaryPrimitives.WriteInt32BigEndian(size, to);
                archive.Overwrite(File.Offset + 0x14, size);
            }
        }
    }
}
