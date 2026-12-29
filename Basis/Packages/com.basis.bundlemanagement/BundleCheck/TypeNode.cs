using System;
using System.Collections.Generic;
using System.Text;

namespace Basis.BundleCheck
{
    internal enum FieldUse
    {
        None,
        Pointer,
        EventCalls,
        AnimationEvents,
        Components,
        StreamedData,
        Text,
        OutsidePath,
        ClearedPath,
        ManagedReference,
        Registry,
    }

    /// <summary>One field of a type tree with its children.</summary>
    internal sealed class TypeNode
    {
        public const int ArrayFlag = 1, ManagedReferenceFlag = 2, RegistryFlag = 4, RegistryBeforeFlag = 0x10, SharedFlag = 0x20;
        private const uint AlignMeta = 0x4000;

        public string Type, Name;
        public int Size, Version, Flags;
        public uint Meta;
        public TypeNode[] Children = Array.Empty<TypeNode>();
        /// <summary>Bytes the field always takes, or -1. With <see cref="NeedsAlignedStart"/> only from a position that divides by four.</summary>
        public int FixedSize;
        public bool NeedsAlignedStart;
        /// <summary>What the check does with the field, and whether there is anything to do in it at all.</summary>
        public FieldUse Use;
        public bool Interesting;

        public bool IsArray => (Flags & ArrayFlag) != 0;
        public bool Aligns => (Meta & AlignMeta) != 0;
        public bool IsPointer => Type.StartsWith("PPtr<", StringComparison.Ordinal) && Children.Length == 2 && Children[0].Size == 4 && Children[1].Size == 8;
        public bool IsManagedReference => (Flags & ManagedReferenceFlag) != 0;
        public bool IsRegistry => (Flags & RegistryFlag) != 0 || Type == "ManagedReferencesRegistry";
        public bool IsString => Type == "string" && Children.Length == 1 && Children[0].IsArray && Children[0].Children[1].FixedSize == 1;

        /// <summary>The list of managed references as the engine writes it up to format 25, field by field.</summary>
        public bool IsReferenceList
        {
            get
            {
                if ((Flags & RegistryFlag) == 0 || Type != "ManagedReferencesRegistry" || Aligns || Children.Length != 2 || !Children[0].Is("version", 4) || Children[1].Name != "RefIds" || Children[1].IsArray || Children[1].Aligns || Children[1].Children.Length != 1 || !Children[1].Children[0].IsArray)
                {
                    return false;
                }
                TypeNode[] entry = Children[1].Element.Children;
                return !Children[1].Element.IsArray && !Children[1].Element.Aligns && entry.Length == 3 && entry[0].Is("rid", 8)
                    && entry[1].Name == "type" && !entry[1].IsArray && !entry[1].Aligns && entry[1].Children.Length == 3 && entry[1].Children[0].IsTextNamed("class") && entry[1].Children[1].IsTextNamed("ns") && entry[1].Children[2].IsTextNamed("asm")
                    && entry[2].Is("data", 0) && entry[2].Type == "ReferencedObjectData";
            }
        }

        private bool Is(string name, int size) => Name == name && FixedSize == size && Children.Length == 0 && !IsArray && !Aligns;

        private bool IsTextNamed(string name) => Name == name && IsString && (Aligns || Children[0].Aligns);

        public TypeNode Child(string name)
        {
            foreach (TypeNode child in Children)
            {
                if (child.Name == name)
                {
                    return child;
                }
            }
            return null;
        }

        /// <summary>The element of a vector, map or other list: a field whose only child is the array.</summary>
        public TypeNode Element => IsArray ? Children[1] : Children.Length == 1 && Children[0].IsArray ? Children[0].Children[1] : null;

        private void Measure()
        {
            if (IsArray)
            {
                if (Children.Length != 2 || Children[0].FixedSize != 4)
                {
                    throw new BundleFormatException("a type of the bundle has a list without a count");
                }
                FixedSize = -1;
                return;
            }
            if (IsRegistry)
            {
                FixedSize = -1;
                return;
            }
            if (Children.Length == 0)
            {
                if (Size < 0 || Size > 1 << 20)
                {
                    throw new BundleFormatException("a type of the bundle has a field without a size");
                }
                FixedSize = Size;
            }
            else
            {
                int size = 0;
                foreach (TypeNode child in Children)
                {
                    if (child.FixedSize < 0 || (child.Flags & RegistryBeforeFlag) != 0 || size > 1 << 24)
                    {
                        FixedSize = -1;
                        return;
                    }
                    if (child.NeedsAlignedStart && (size & 3) != 0)
                    {
                        FixedSize = -1;
                        return;
                    }
                    NeedsAlignedStart |= child.NeedsAlignedStart;
                    size += child.FixedSize;
                }
                FixedSize = size;
            }
            if (Aligns)
            {
                NeedsAlignedStart |= true;
                FixedSize = (FixedSize + 3) & ~3;
            }
        }

        /// <summary>Builds the tree from its fields in stored order.</summary>
        public static TypeNode Build(List<(TypeNode Node, int Level)> fields)
        {
            if (fields.Count == 0 || fields[0].Level != 0)
            {
                throw new BundleFormatException("a type of the bundle has no root");
            }
            int next = 0;
            TypeNode root = Build(fields, ref next, 0);
            if (next != fields.Count)
            {
                throw new BundleFormatException("a type of the bundle has two roots");
            }
            return root;
        }

        private static TypeNode Build(List<(TypeNode Node, int Level)> fields, ref int next, int level)
        {
            TypeNode node = fields[next++].Node;
            List<TypeNode> children = null;
            while (next < fields.Count && fields[next].Level > level)
            {
                if (fields[next].Level != level + 1 || level > 60)
                {
                    throw new BundleFormatException("a type of the bundle is nested wrongly");
                }
                children ??= new List<TypeNode>();
                children.Add(Build(fields, ref next, level + 1));
            }
            if (children != null)
            {
                node.Children = children.ToArray();
            }
            node.Measure();
            return node;
        }

        /// <summary>
        /// The engine's hash of a layout. A script's starts with its class, namespace and assembly, which ties the layout to one
        /// script: the engine compares it with its own to decide whether to follow the stored tree at all.
        /// </summary>
        public static Hash128 HashOf(List<(TypeNode Node, int Level)> fields, string prefix)
        {
            Md4 hash = new Md4();
            Span<byte> buffer = stackalloc byte[512];
            Append(hash, prefix, buffer);
            foreach ((TypeNode node, int _) in fields)
            {
                Append(hash, node.Type, buffer);
                Append(hash, node.Name, buffer);
                hash.Append(node.Size);
                hash.Append(node.Flags & 0x1F);
                hash.Append(node.Version);
                hash.Append((int)(node.Meta & AlignMeta));
            }
            return hash.Finish();
        }

        private static void Append(Md4 hash, string text, Span<byte> buffer)
        {
            if (text.Length <= buffer.Length / 3)
            {
                hash.Append(buffer.Slice(0, Encoding.UTF8.GetBytes(text, buffer)));
            }
            else
            {
                hash.Append(Encoding.UTF8.GetBytes(text));
            }
        }

        public static Hash128 HashOfName(string className, string namespaceName, string assembly)
        {
            Md4 hash = new Md4();
            hash.Append(Encoding.UTF8.GetBytes(className + namespaceName + assembly));
            return hash.Finish();
        }
    }
}
