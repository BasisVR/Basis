#nullable disable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Basis.BundleCheck.Tests
{
    /// <summary>A field of a made-up type tree.</summary>
    internal sealed class Field
    {
        public string Type, Name;
        public int Size, Flags, Version = 1;
        public uint Meta;
        public Field[] Children;

        public Field(string type, string name, int size, params Field[] children)
        {
            Type = type;
            Name = name;
            Size = size;
            Children = children;
        }

        public static Field Int(string name) => new Field("int", name, 4);
        public static Field Long(string name) => new Field("SInt64", name, 8);
        public static Field Bool(string name) => new Field("bool", name, 1) { Meta = 0x4000 };
        public static Field Pointer(string name, string type = "Object") => new Field("PPtr<" + type + ">", name, 12, Int("m_FileID"), Long("m_PathID"));
        public static Field Text(string name) => new Field("string", name, -1, new Field("Array", "Array", -1, Int("size"), new Field("char", "data", 1)) { Flags = 1, Meta = 0x4000 });
        public static Field List(string name, Field element) => new Field("vector", name, -1, new Field("Array", "Array", -1, Int("size"), element) { Flags = 1, Meta = 0x4000 });

        public static Field Calls(string name, string listName = "m_Calls", string methodName = "m_MethodName")
        {
            return new Field("PersistentCallGroup", name, -1, List(listName, new Field("PersistentCall", "data", -1, Pointer("m_Target"), Text("m_TargetAssemblyTypeName"), Text(methodName), Int("m_Mode"),
                new Field("ArgumentCache", "m_Arguments", -1, Pointer("m_ObjectArgument"), Text("m_StringArgument"), Bool("m_BoolArgument")), Int("m_CallState"))));
        }

        public static Field Event(string name) => new Field("UnityEvent", name, -1, Calls("m_PersistentCalls"));
        public static Field Stream(string name) => new Field("StreamingInfo", name, -1, Long("offset"), new Field("unsigned int", "size", 4), Text("path"));
        public static Field Reference(string name) => new Field("managedReference", name, 8, Long("rid")) { Flags = 2 };
    }

    /// <summary>The values of an object, in the order of its fields.</summary>
    internal sealed class Values
    {
        private readonly List<byte> bytes = new List<byte>();
        public int Length => bytes.Count;
        public byte[] ToArray() => bytes.ToArray();

        public Values Int(int value)
        {
            byte[] buffer = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
            bytes.AddRange(buffer);
            return this;
        }

        public Values Long(long value)
        {
            byte[] buffer = new byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
            bytes.AddRange(buffer);
            return this;
        }

        public Values Pointer(long id, int file = 0) => Int(file).Long(id);
        public Values Bool(bool value) => Raw(new[] { value ? (byte)1 : (byte)0 }).Align();

        public Values Text(string value)
        {
            byte[] text = Encoding.UTF8.GetBytes(value);
            return Int(text.Length).Raw(text).Align();
        }

        public Values Raw(byte[] value)
        {
            bytes.AddRange(value);
            return this;
        }

        public Values Align()
        {
            while (bytes.Count % 4 != 0)
            {
                bytes.Add(0);
            }
            return this;
        }

        public Values Call(long target, string method, string argument = "", int file = 0, string type = "") => Pointer(target, file).Text(type).Text(method).Int(1).Pointer(0).Text(argument).Bool(false).Int(2);
    }

    /// <summary>A file of objects with made-up types whose hashes are right unless a test breaks them.</summary>
    internal sealed class TestFile
    {
        internal sealed class TypeEntry
        {
            public int ClassId, ScriptIndex = -1;
            public Field Root;
            public string Prefix = string.Empty;
            public byte[] ScriptId, LayoutHash;
            public string Class, Namespace, Assembly;
        }

        internal sealed class ObjectData
        {
            public long Id;
            public int Type;
            public byte[] Data;
        }

        public string Name;
        public int Format = 26;
        public bool TypeTrees = true;
        public readonly List<TypeEntry> Types = new List<TypeEntry>(), ReferenceTypes = new List<TypeEntry>();
        public readonly List<ObjectData> Objects = new List<ObjectData>();
        public readonly List<(int File, long Id)> Scripts = new List<(int, long)>();
        public readonly List<string> References = new List<string>();
        private long nextId = 100;

        public TestFile(string name)
        {
            Name = name;
        }

        public TypeEntry Type(int classId, Field root)
        {
            TypeEntry type = new TypeEntry { ClassId = classId, Root = root };
            Types.Add(type);
            return type;
        }

        public long Add(TypeEntry type, Values values, long id = 0)
        {
            id = id != 0 ? id : nextId++;
            Objects.Add(new ObjectData { Id = id, Type = Types.IndexOf(type), Data = values.ToArray() });
            return id;
        }

        public long NewId() => nextId++;

        /// <summary>An engine component: a pointer to its owner and one number.</summary>
        public long AddComponent(int classId, long owner, string name = "Component")
        {
            TypeEntry type = Types.Find(entry => entry.ClassId == classId) ?? Type(classId, new Field(name, "Base", -1, Field.Pointer("m_GameObject", "GameObject"), Field.Int("m_Value")));
            return Add(type, new Values().Pointer(owner).Int(7));
        }

        public void AddGameObject(long id, params long[] components)
        {
            TypeEntry type = Types.Find(entry => entry.ClassId == 1) ?? Type(1, new Field("GameObject", "Base", -1, Field.List("m_Component", new Field("ComponentPair", "data", 12, Field.Pointer("component", "Component"))), Field.Int("m_Layer"), Field.Text("m_Name")));
            Values values = new Values().Int(components.Length);
            foreach (long component in components)
            {
                values.Pointer(component);
            }
            Add(type, values.Int(3).Text("thing"), id);
        }

        /// <summary>A script class and the type of its objects; <paramref name="fields"/> follow the fields every script has.</summary>
        public TypeEntry AddScript(string fullName, params Field[] fields)
        {
            int dot = fullName.LastIndexOf('.');
            string className = fullName.Substring(dot + 1), namespaceName = dot < 0 ? string.Empty : fullName.Substring(0, dot);
            TypeEntry script = Types.Find(entry => entry.ClassId == 115) ?? Type(115, new Field("MonoScript", "Base", -1, Field.Text("m_Name"), Field.Int("m_ExecutionOrder"), Field.Text("m_ClassName"), Field.Text("m_Namespace"), Field.Text("m_AssemblyName")));
            long id = Add(script, new Values().Text(className).Int(0).Text(className).Text(namespaceName).Text("Assembly-CSharp"));
            Scripts.Add((0, id));
            Field[] head = { Field.Pointer("m_GameObject", "GameObject"), new Field("UInt8", "m_Enabled", 1) { Meta = 0x4000 }, Field.Pointer("m_Script", "MonoScript"), Field.Text("m_Name") };
            TypeEntry type = Type(114, new Field("MonoBehaviour", "Base", -1, head.Concat(fields).ToArray()));
            type.ScriptIndex = Scripts.Count - 1;
            type.Prefix = className + namespaceName + "Assembly-CSharp";
            type.ScriptId = Digest(type.Prefix);
            return type;
        }

        public long ScriptObject(TypeEntry type) => Scripts[type.ScriptIndex].Id;
        public Values ScriptHead(TypeEntry type, long owner) => new Values().Pointer(owner).Bool(true).Pointer(ScriptObject(type)).Text(string.Empty);

        public void AddReferenceType(string fullName, params Field[] fields)
        {
            int dot = fullName.LastIndexOf('.');
            string className = fullName.Substring(dot + 1);
            ReferenceTypes.Add(new TypeEntry { ClassId = -1, ScriptIndex = 0, ScriptId = new byte[16], LayoutHash = new byte[16], Class = className, Namespace = fullName.Substring(0, dot), Assembly = "Assembly-CSharp", Root = new Field(className, "Base", -1, fields) });
        }

        private static byte[] Digest(string text)
        {
            Md4 hash = new Md4();
            hash.Append(Encoding.UTF8.GetBytes(text));
            return Bytes(hash.Finish());
        }

        private static byte[] Bytes(Hash128 hash)
        {
            return System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref hash, 1)).ToArray();
        }

        private static void Flatten(Field field, int level, List<(TypeNode, int)> output)
        {
            output.Add((new TypeNode { Type = field.Type, Name = field.Name, Size = field.Size, Flags = field.Flags, Meta = field.Meta, Version = field.Version }, level));
            foreach (Field child in field.Children)
            {
                Flatten(child, level + 1, output);
            }
        }

        private void WriteTree(BinaryWriter writer, List<(TypeNode Node, int Level)> fields)
        {
            MemoryStream tree = new MemoryStream(), names = new MemoryStream();
            BinaryWriter output = new BinaryWriter(tree);
            Dictionary<string, int> offsets = new Dictionary<string, int>();
            int Offset(string text)
            {
                if (!offsets.TryGetValue(text, out int offset))
                {
                    offsets.Add(text, offset = (int)names.Length);
                    names.Write(Encoding.UTF8.GetBytes(text + "\0"));
                }
                return offset;
            }
            foreach ((TypeNode node, int _) in fields)
            {
                Offset(node.Type);
                Offset(node.Name);
            }
            if (Format >= 23)
            {
                output.Write(0x7474686D);
                output.Write(0x21);
            }
            output.Write(fields.Count);
            output.Write((int)names.Length);
            for (int index = 0; index < fields.Count; index++)
            {
                (TypeNode node, int level) = fields[index];
                output.Write((ushort)node.Version);
                output.Write((byte)level);
                output.Write((byte)node.Flags);
                output.Write(Offset(node.Type));
                output.Write(Offset(node.Name));
                output.Write(node.Size);
                output.Write(index);
                output.Write(node.Meta);
                output.Write(0L);
            }
            output.Write(names.ToArray());
            if (Format >= 23)
            {
                output.Write(0);
            }
            byte[] bytes = tree.ToArray();
            if (Format >= 23)
            {
                writer.Write(Bytes(XxHash128.Compute(bytes)));
                writer.Write(bytes.Length);
            }
            writer.Write(bytes);
        }

        private void WriteType(BinaryWriter writer, TypeEntry type, bool reference)
        {
            List<(TypeNode, int)> fields = new List<(TypeNode, int)>();
            Flatten(type.Root, 0, fields);
            writer.Write(type.ClassId);
            writer.Write((byte)0);
            writer.Write((short)type.ScriptIndex);
            if (type.ClassId == 114 || (reference && type.ScriptIndex >= 0))
            {
                writer.Write(type.ScriptId);
            }
            writer.Write(type.LayoutHash ?? Bytes(TypeNode.HashOf(fields, type.Prefix)));
            if (!TypeTrees)
            {
                return;
            }
            WriteTree(writer, fields);
            if (reference)
            {
                WriteName(writer, type.Class);
                WriteName(writer, type.Namespace);
                WriteName(writer, type.Assembly);
            }
            else
            {
                writer.Write(0);
            }
        }

        private static void WriteName(BinaryWriter writer, string text) => writer.Write(Encoding.UTF8.GetBytes(text + "\0"));

        public byte[] Build()
        {
            MemoryStream metadata = new MemoryStream(), data = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(metadata);
            WriteName(writer, "6000.7.1f1");
            writer.Write(19);
            writer.Write(TypeTrees);
            writer.Write(Types.Count);
            foreach (TypeEntry type in Types)
            {
                WriteType(writer, type, false);
            }
            writer.Write(Objects.Count);
            foreach (ObjectData entry in Objects)
            {
                while (metadata.Length % 4 != 0)
                {
                    writer.Write((byte)0);
                }
                while (data.Length % 16 != 0)
                {
                    data.WriteByte(0);
                }
                writer.Write(entry.Id);
                writer.Write(data.Length);
                writer.Write(entry.Data.Length);
                writer.Write(entry.Type);
                data.Write(entry.Data);
            }
            writer.Write(Scripts.Count);
            foreach ((int file, long id) in Scripts)
            {
                writer.Write(file);
                while (metadata.Length % 4 != 0)
                {
                    writer.Write((byte)0);
                }
                writer.Write(id);
            }
            writer.Write(References.Count);
            foreach (string reference in References)
            {
                writer.Write((byte)0);
                writer.Write(new byte[20]);
                WriteName(writer, reference);
            }
            writer.Write(ReferenceTypes.Count);
            foreach (TypeEntry type in ReferenceTypes)
            {
                WriteType(writer, type, true);
            }
            if (Format >= 26)
            {
                writer.Write(0);
            }
            writer.Write((byte)0);
            int start = (int)((0x30 + metadata.Length + 15) & ~15);
            byte[] file26 = new byte[start + data.Length];
            BinaryPrimitives.WriteInt32BigEndian(file26.AsSpan(8), Format);
            BinaryPrimitives.WriteInt32BigEndian(file26.AsSpan(0x14), (int)metadata.Length);
            BinaryPrimitives.WriteInt64BigEndian(file26.AsSpan(0x18), file26.Length);
            BinaryPrimitives.WriteInt64BigEndian(file26.AsSpan(0x20), start);
            metadata.ToArray().CopyTo(file26, 0x30);
            data.ToArray().CopyTo(file26, start);
            return file26;
        }
    }

    /// <summary>Packs files into an archive.</summary>
    internal static class TestBundle
    {
        public const string Id = "CAB-0123456789abcdef0123456789abcdef";
        /// <summary>The sizes of the blocks to write, over and over again.</summary>
        [ThreadStatic]
        public static int[] BlockSizes;
        public static string DataPath => "archive:/" + Id + "/" + Id + ".resS";

        public static byte[] Pack(int version, bool lz4, bool infoAtEnd, params (string Name, byte[] Data)[] files) => Pack(version, lz4, infoAtEnd, false, files);

        public static byte[] Pack(int version, bool lz4, bool infoAtEnd, bool allObjects, params (string Name, byte[] Data)[] files)
        {
            byte[] all = files.SelectMany(file => file.Data.Concat(new byte[(16 - file.Data.Length % 16) % 16])).ToArray();
            List<(int Size, byte[] Packed, int Flags)> blocks = new List<(int, byte[], int)>();
            for (int at = 0, size; at < all.Length; at += size)
            {
                size = BlockSizes == null ? 4096 : BlockSizes[blocks.Count % BlockSizes.Length];
                byte[] part = all.AsSpan(at, Math.Min(size, all.Length - at)).ToArray(), packed = new byte[Lz4Block.MaxEncodedLength(size)];
                int length = lz4 ? Lz4Block.Encode(part, packed) : 0;
                blocks.Add(length > 0 && length < part.Length ? (part.Length, packed.AsSpan(0, length).ToArray(), 3) : (part.Length, part, 0));
            }
            ByteWriter info = new ByteWriter(256);
            info.Zeros(16);
            info.Int32(blocks.Count);
            long offset = 0;
            foreach ((int blockSize, byte[] packed, int flags) in blocks)
            {
                info.Int32(blockSize);
                info.Int32(packed.Length);
                info.UInt16((ushort)flags);
                if (version >= 9)
                {
                    offset = (offset + 15) & ~15L;
                    info.Int64(offset);
                    offset += packed.Length;
                }
            }
            info.Int32(files.Length);
            long start = 0;
            foreach ((string name, byte[] data) in files)
            {
                info.Int64(start);
                info.Int64(data.Length);
                info.UInt32(name.Contains(".res", StringComparison.Ordinal) && !allObjects ? 0u : BundleFile.ObjectsFlag);
                info.CString(name);
                start += (data.Length + 15) & ~15;
            }
            MemoryStream output = new MemoryStream();
            void Align()
            {
                while (output.Length % 16 != 0)
                {
                    output.WriteByte(0);
                }
            }
            output.Write(Encoding.ASCII.GetBytes("UnityFS\0"));
            output.Write(new byte[] { 0, 0, 0, (byte)version });
            output.Write(Encoding.ASCII.GetBytes("5.x.x\06000.7.1f1\0"));
            int head = (int)output.Length;
            output.Write(new byte[20]);
            if (version >= 7)
            {
                Align();
            }
            if (!infoAtEnd)
            {
                output.Write(info.Written);
            }
            if (version >= 7)
            {
                Align();
            }
            foreach ((int _, byte[] packed, int _) in blocks)
            {
                if (version >= 9)
                {
                    Align();
                }
                output.Write(packed);
            }
            if (infoAtEnd)
            {
                output.Write(info.Written);
            }
            byte[] bundle = output.ToArray();
            BinaryPrimitives.WriteInt64BigEndian(bundle.AsSpan(head), bundle.Length);
            BinaryPrimitives.WriteInt32BigEndian(bundle.AsSpan(head + 8), info.Length);
            BinaryPrimitives.WriteInt32BigEndian(bundle.AsSpan(head + 12), info.Length);
            BinaryPrimitives.WriteInt32BigEndian(bundle.AsSpan(head + 16), 0x40 | (infoAtEnd ? 0x80 : 0) | (version >= 7 ? 0x200 : 0));
            return bundle;
        }

        public static byte[] Pack(TestFile file, int version = 9, bool lz4 = true) => Pack(version, lz4, false, (file.Name, file.Build()), (Id + ".resS", new byte[4096]));

        /// <summary>A bundle of blocks full of zeros that states sizes of its own.</summary>
        public static byte[] Stating(int count, int size, int packed, int flags)
        {
            ByteWriter output = new ByteWriter(1 << 20), info = new ByteWriter(256);
            info.Zeros(16);
            info.Int32(count);
            for (int index = 0; index < count; index++)
            {
                info.Int32(size);
                info.Int32(packed);
                info.UInt16((ushort)flags);
            }
            info.Int32(1);
            info.Int64(0);
            info.Int64((long)count * size);
            info.UInt32(BundleFile.ObjectsFlag);
            info.CString(Id);
            output.CString("UnityFS");
            output.Int32(6);
            output.CString("5.x.x");
            output.CString("6000.7.1f1");
            output.Int64(output.Length + 20L + info.Length + (long)count * packed);
            output.Int32(info.Length);
            output.Int32(info.Length);
            output.UInt32(0x40);
            byte[] head = output.Written.ToArray(), list = info.Written.ToArray(), bundle = new byte[head.Length + list.Length + count * packed];
            head.CopyTo(bundle, 0);
            list.CopyTo(bundle, head.Length);
            return bundle;
        }

        /// <summary>Puts bytes that are no text where stored data has tildes.</summary>
        public static byte[] WithBadText(byte[] bundle)
        {
            for (int index = 0; index < bundle.Length; index++)
            {
                bundle[index] = bundle[index] == (byte)'~' ? (byte)255 : bundle[index];
            }
            return bundle;
        }

        public static uint CrcOf(byte[] bundle)
        {
            using BundleArchive archive = new BundleArchive((byte[])bundle.Clone(), bundle.Length, 1, new BundleWork());
            return archive.FullCrc();
        }
    }

    /// <summary>What is left in a bundle after a check.</summary>
    internal sealed class Reading : IDisposable
    {
        public readonly BundleArchive Archive;
        public readonly List<ObjectFile> Files = new List<ObjectFile>();

        public Reading(byte[] bundle)
        {
            Archive = new BundleArchive((byte[])bundle.Clone(), bundle.Length, 1, new BundleWork());
            foreach (BundleFile file in Archive.Files)
            {
                if (!file.IsData)
                {
                    Files.Add(new ObjectFile(Archive, file, ObjectFile.FormatOf(Archive, file), new BundleWork()));
                }
            }
        }

        public byte[] Object(long id, int file = 0)
        {
            int index = Files[file].IndexOf(id);
            if (index < 0)
            {
                return null;
            }
            byte[] data = new byte[Files[file].Objects[index].Size];
            Archive.Read(Files[file].Objects[index].Start, data);
            return data;
        }

        public bool Has(long id, int file = 0) => Files[file].IndexOf(id) >= 0;

        /// <summary>Whether a text is anywhere in the unpacked data.</summary>
        public bool Holds(string text)
        {
            byte[] all = new byte[Archive.Total];
            Archive.Read(0, all);
            return all.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;
        }

        public void Dispose() => Archive.Dispose();
    }
}
