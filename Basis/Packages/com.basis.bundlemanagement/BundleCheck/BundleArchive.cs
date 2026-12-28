using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Basis.BundleCheck
{
    /// <summary>A file of a bundle: a place in the unpacked data.</summary>
    internal sealed class BundleFile
    {
        public const uint ObjectsFlag = 4;
        public string Name;
        public long Offset, Size;
        public uint Flags;
        public long End => Offset + Size;
        /// <summary>Raw data that textures, meshes and sounds read, in contrast to a file of objects.</summary>
        public bool IsData => Name.EndsWith(".resS", StringComparison.Ordinal) || Name.EndsWith(".resource", StringComparison.Ordinal);
    }

    /// <summary>
    /// A UnityFS archive (formats 6 to 9) as one range of unpacked bytes that can be read anywhere and overwritten in place. Only
    /// the blocks that are touched get unpacked, and only those that changed are packed again by <see cref="Write"/>.
    /// </summary>
    internal sealed class BundleArchive : IDisposable
    {
        private const string Signature = "UnityFS";
        private const int CompressionMask = 0x3F, InfoAtEnd = 0x80, InfoWithDirectory = 0x40, DataAligned = 0x200, Encrypted = 0x100;
        private const int Stored = 0, Lzma = 1, Lz4 = 2, Lz4High = 3;
        private const int ChunkSize = 128 * 1024, MaxInfoSize = 32 << 20, MaxBlocks = 1 << 20, MaxPageSize = 16 << 20, CleanPageBudget = 32 << 20;
        // Far above what fits one download, far below what a few bytes can ask for.
        private const long MaxTotal = 32L << 30, MaxLzmaTotal = 4L << 30;

        private struct Block
        {
            public long Start;
            public int Size, Source, Packed;
            public ushort Flags;
            /// <summary>Where the packed bytes are: null for the archive itself.</summary>
            public byte[] Own;
            public byte[] Page;
            public bool Pooled, Changed;
            public int Kind => Flags & CompressionMask;
        }

        private readonly byte[] input;
        private readonly BundleWork work;
        private readonly int headerEnd;
        private Block[] blocks;
        private readonly List<int> cleanPages = new List<int>();
        private long cleanBytes, heldBytes;
        private int current;
        private bool namesChanged;

        public readonly uint Version;
        public readonly BundleFile[] Files;
        public readonly long Total;
        public readonly int Threads;
        /// <summary>What the changes so far add (XOR) to the checksum of the unpacked data.</summary>
        public uint CrcChange { get; private set; }
        public bool Changed { get; private set; }
        /// <summary>LZMA blocks became LZ4 blocks.</summary>
        public bool Converted { get; private set; }
        /// <summary>Unpacked bytes held at once, at most.</summary>
        public long PeakPageBytes { get; private set; }

        /// <summary>The archive's format, or -1 when the data is not of this kind.</summary>
        public static int FormatOf(ReadOnlySpan<byte> data)
        {
            for (int index = 0; index < Signature.Length; index++)
            {
                if (data.Length < 12 || data[index] != Signature[index])
                {
                    return -1;
                }
            }
            return data[Signature.Length] == 0 ? BinaryPrimitives.ReadInt32BigEndian(data.Slice(8)) : -1;
        }

        public BundleArchive(byte[] input, int length, int threads, BundleWork work)
        {
            this.input = input;
            this.work = work;
            Threads = Math.Max(1, threads);
            ByteReader header = new ByteReader(input, 0, length, true);
            header.Position = 8;
            Version = header.UInt32();
            header.CString();
            header.CString();
            long size = header.Int64();
            int packedInfo = header.Int32(), infoSize = header.Int32();
            uint flags = header.UInt32();
            headerEnd = header.Position;
            if (Version >= 7)
            {
                header.Align(16);
            }
            if (length > input.Length || size > length || size < header.Position || packedInfo < 0 || infoSize < 24 || infoSize > MaxInfoSize || (flags & Encrypted) != 0)
            {
                throw new BundleFormatException("the header of the bundle is wrong");
            }
            long infoAt = header.Position, dataAt = header.Position;
            if ((flags & InfoAtEnd) != 0)
            {
                infoAt = size - packedInfo;
            }
            else
            {
                dataAt += packedInfo;
            }
            if (infoAt < header.Position || infoAt + packedInfo > size)
            {
                throw new BundleFormatException("the header of the bundle is wrong");
            }
            if ((flags & DataAligned) != 0)
            {
                dataAt = (dataAt + 15) & ~15L;
            }
            byte[] info = new byte[CheckRatio(infoSize, packedInfo, (int)(flags & CompressionMask))];
            if ((flags & CompressionMask) == Lzma)
            {
                int filled = 0;
                if (!LzmaBlock.TryDecode(input, (int)infoAt, packedInfo, infoSize, ChunkSize, data =>
                {
                    data.CopyTo(info.AsSpan(filled));
                    filled += data.Length;
                }))
                {
                    throw Damaged();
                }
            }
            else
            {
                Unpack(input, (int)infoAt, packedInfo, (int)(flags & CompressionMask), info, infoSize);
            }
            ByteReader list = new ByteReader(info, 0, infoSize, true);
            list.Skip(16);
            blocks = new Block[list.Count(Version >= 9 ? 18 : 10)];
            if (blocks.Length > MaxBlocks)
            {
                throw new BundleFormatException("the bundle has too many blocks");
            }
            long packed = 0, total = 0, lzma = 0;
            for (int index = 0; index < blocks.Length; index++)
            {
                int unpackedSize = list.Int32(), packedSize = list.Int32();
                ushort blockFlags = list.UInt16();
                long source = Version >= 9 ? list.Int64() : packed;
                Block block = new Block { Start = total, Size = unpackedSize, Packed = packedSize, Flags = blockFlags };
                if (unpackedSize < 0 || packedSize < 0 || source < 0 || source > size || dataAt + source + packedSize > size || source < packed || (blockFlags & Encrypted) != 0
                    || (block.Kind == Stored && packedSize != unpackedSize) || block.Kind > Lz4High)
                {
                    throw new BundleFormatException("a block of the bundle lies outside it");
                }
                CheckRatio(unpackedSize, packedSize, block.Kind);
                block.Source = (int)(dataAt + source);
                blocks[index] = block;
                packed = source + packedSize;
                total += unpackedSize;
                lzma += block.Kind == Lzma ? unpackedSize : 0;
                if (total > MaxTotal || lzma > MaxLzmaTotal || (block.Kind >= Lz4 && unpackedSize > MaxPageSize))
                {
                    throw new BundleFormatException("the bundle states an impossible size");
                }
            }
            Total = total;
            Files = new BundleFile[list.Count(21)];
            work.SpendFiles(Files.Length);
            for (int index = 0; index < Files.Length; index++)
            {
                BundleFile file = new BundleFile { Offset = list.Int64(), Size = list.Int64(), Flags = list.UInt32(), Name = list.CString() };
                if (file.Offset < 0 || file.Size < 0 || file.Offset > total || file.Size > total - file.Offset)
                {
                    throw new BundleFormatException("a file lies outside the bundle");
                }
                // The files of a scene carry its name, in any script. A byte that is no text would not be written back as it was.
                foreach (char letter in file.Name)
                {
                    if (char.IsControl(letter) || letter == '\uFFFD')
                    {
                        throw new BundleFormatException("a file name of the bundle is not readable");
                    }
                }
                Files[index] = file;
            }
            if (list.Position != infoSize || Files.Length == 0)
            {
                throw new BundleFormatException("the file list of the bundle is damaged");
            }
            CheckFiles();
            RepackLzma();
        }

        // An LZMA block can be the whole bundle and only be read from its start, so it becomes many LZ4 blocks.
        private void RepackLzma()
        {
            if (Array.TrueForAll(blocks, block => block.Kind != Lzma))
            {
                return;
            }
            List<Block> repacked = new List<Block>();
            byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
            foreach (Block block in blocks)
            {
                if (block.Kind != Lzma)
                {
                    repacked.Add(block);
                    continue;
                }
                long start = block.Start;
                work.SpendBytes(0);
                bool good = LzmaBlock.TryDecode(input, block.Source, block.Packed, block.Size, ChunkSize, data =>
                {
                    work.SpendBytes(0);
                    int packed = Lz4Block.Encode(data, buffer.AsSpan(0, data.Length));
                    Block part = new Block { Start = start, Size = data.Length, Packed = packed == 0 ? data.Length : packed, Flags = packed == 0 ? (ushort)Stored : (ushort)Lz4High };
                    part.Own = packed == 0 ? data.ToArray() : buffer.AsSpan(0, packed).ToArray();
                    repacked.Add(part);
                    start += data.Length;
                });
                if (!good)
                {
                    throw Damaged();
                }
            }
            ArrayPool<byte>.Shared.Return(buffer);
            blocks = repacked.ToArray();
            Converted = true;
        }

        private static BundleFormatException Damaged() => new BundleFormatException("a block of the bundle is damaged");

        private void CheckFiles()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BundleFile[] sorted = (BundleFile[])Files.Clone();
            Array.Sort(sorted, (left, right) => left.Offset != right.Offset ? left.Offset.CompareTo(right.Offset) : left.Size.CompareTo(right.Size));
            for (int index = 0; index < sorted.Length; index++)
            {
                if (!names.Add(sorted[index].Name) || (index > 0 && sorted[index].Offset < sorted[index - 1].End))
                {
                    throw new BundleFormatException("two files of the bundle share a name or a place");
                }
            }
        }

        // The most each format can shrink data, so that a few bytes cannot ask for gigabytes.
        private static int CheckRatio(int size, int packed, int kind)
        {
            long most = kind == Stored ? packed : kind == Lzma ? packed * 8192L + 65536 : packed * 256L + 64;
            if (size < 0 || size > most)
            {
                throw new BundleFormatException("a block of the bundle states an impossible size");
            }
            return size;
        }

        private static void Unpack(byte[] source, int from, int packed, int kind, byte[] output, int size)
        {
            if (kind == Stored && packed == size)
            {
                Buffer.BlockCopy(source, from, output, 0, size);
            }
            else if (kind == Stored || !Lz4Block.TryDecode(source.AsSpan(from, packed), output.AsSpan(0, size)))
            {
                throw Damaged();
            }
        }

        private int Find(long position)
        {
            if (position >= blocks[current].Start && position < blocks[current].Start + blocks[current].Size)
            {
                return current;
            }
            int low = 0, high = blocks.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) >> 1;
                if (blocks[middle].Start <= position)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }
            current = low;
            return low;
        }

        /// <summary>The unpacked bytes from <paramref name="position"/> on, as many as lie together.</summary>
        public ReadOnlySpan<byte> Peek(long position)
        {
            if (position < 0 || position >= Total)
            {
                throw new BundleFormatException("the bundle ends too early");
            }
            int index = Find(position);
            return Bytes(index).Slice((int)(position - blocks[index].Start));
        }

        private Span<byte> Bytes(int index, bool counted = true)
        {
            ref Block block = ref blocks[index];
            if (block.Kind == Stored)
            {
                return (block.Own ?? input).AsSpan(block.Source, block.Size);
            }
            if (block.Page == null)
            {
                if (cleanBytes > CleanPageBudget)
                {
                    DropCleanPages();
                }
                work.SpendBytes(counted ? block.Size : 0);
                block.Pooled = block.Size <= 1 << 20;
                byte[] page = block.Pooled ? ArrayPool<byte>.Shared.Rent(block.Size) : new byte[block.Size];
                block.Page = page;
                Unpack(block.Own ?? input, block.Source, block.Packed, block.Kind, page, block.Size);
                cleanBytes += block.Size;
                heldBytes += block.Size;
                PeakPageBytes = Math.Max(PeakPageBytes, heldBytes);
                cleanPages.Add(index);
            }
            return block.Page.AsSpan(0, block.Size);
        }

        private void DropCleanPages()
        {
            // The last one stays: reading often goes back and forth between two places.
            int last = cleanPages.Count - 1;
            for (int page = 0; page < last; page++)
            {
                ref Block block = ref blocks[cleanPages[page]];
                if (!block.Changed)
                {
                    heldBytes -= block.Size;
                    Release(ref block);
                }
            }
            cleanPages.RemoveRange(0, last);
            cleanBytes = blocks[cleanPages[0]].Size;
        }

        private static void Release(ref Block block)
        {
            if (block.Page != null && block.Pooled)
            {
                ArrayPool<byte>.Shared.Return(block.Page);
            }
            block.Page = null;
        }

        public void Read(long position, Span<byte> output)
        {
            while (output.Length > 0)
            {
                ReadOnlySpan<byte> bytes = Peek(position);
                int count = Math.Min(bytes.Length, output.Length);
                bytes.Slice(0, count).CopyTo(output);
                output = output.Slice(count);
                position += count;
            }
        }

        public void Overwrite(long position, ReadOnlySpan<byte> data)
        {
            Span<byte> difference = stackalloc byte[256];
            while (data.Length > 0)
            {
                if (position < 0 || position >= Total)
                {
                    throw new BundleFormatException("the bundle ends too early");
                }
                int index = Find(position);
                Span<byte> bytes = Bytes(index).Slice((int)(position - blocks[index].Start));
                int count = Math.Min(Math.Min(bytes.Length, data.Length), difference.Length);
                int changed = 0;
                for (int at = 0; at < count; at++)
                {
                    int bits = bytes[at] ^ data[at];
                    difference[at] = (byte)bits;
                    changed |= bits;
                }
                if (changed != 0)
                {
                    CrcChange ^= Crc32.Change(difference.Slice(0, count), Total - position - count);
                    data.Slice(0, count).CopyTo(bytes);
                    blocks[index].Changed = true;
                    Changed = true;
                }
                data = data.Slice(count);
                position += count;
            }
        }

        public void Rename(BundleFile file, string name)
        {
            file.Name = name;
            namesChanged = true;
            Changed = true;
        }

        /// <summary>The checksum of all unpacked data as it is now.</summary>
        // Reads everything once whatever the bundle holds, so it does not count against the bundle.
        public uint FullCrc()
        {
            uint crc = 0;
            for (int index = 0; index < blocks.Length; index++)
            {
                if (blocks[index].Size > 0)
                {
                    crc = Crc32.Append(crc, Bytes(index, false));
                }
            }
            return crc;
        }

        private struct Part
        {
            public int Block, Offset, Size, Packed;
            public long To;
            public ushort Flags;
            public byte[] Bytes;
            public bool Pooled;
        }

        /// <summary>
        /// The changed archive: in the array it came in when that has room for it, otherwise in a new one. LZMA blocks come out as
        /// LZ4 blocks: the engine would convert them itself as it opens the bundle from memory.
        /// </summary>
        public byte[] Write()
        {
            if (!Changed && !namesChanged && !Converted)
            {
                return null;
            }
            List<Part> parts = new List<Part>(blocks.Length);
            List<int> packing = new List<int>();
            for (int index = 0; index < blocks.Length; index++)
            {
                ref Block block = ref blocks[index];
                if (block.Changed && block.Kind != Stored)
                {
                    Bytes(index);
                    for (int offset = 0; offset < block.Size; offset += ChunkSize)
                    {
                        packing.Add(parts.Count);
                        parts.Add(new Part { Block = index, Offset = offset, Size = Math.Min(ChunkSize, block.Size - offset) });
                    }
                    continue;
                }
                parts.Add(new Part { Block = index, Size = block.Size, Packed = block.Packed, Flags = block.Flags, Bytes = block.Own });
            }
            Part[] output = parts.ToArray();
            if (Threads == 1 || packing.Count < 8)
            {
                for (int index = 0; index < packing.Count; index++)
                {
                    Pack(ref output[packing[index]]);
                }
            }
            else
            {
                Parallel.For(0, packing.Count, new ParallelOptions { MaxDegreeOfParallelism = Threads }, index => Pack(ref output[packing[index]]));
            }
            return Assemble(output);
        }

        private void Pack(ref Part part)
        {
            ReadOnlySpan<byte> data = blocks[part.Block].Page.AsSpan(part.Offset, part.Size);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(Math.Max(16, part.Size));
            int packed = Lz4Block.Encode(data, buffer.AsSpan(0, part.Size));
            if (packed == 0)
            {
                data.CopyTo(buffer);
                packed = part.Size;
                part.Flags = Stored;
            }
            else
            {
                part.Flags = Lz4High;
            }
            part.Bytes = buffer;
            part.Pooled = true;
            part.Packed = packed;
        }

        private byte[] Assemble(Part[] parts)
        {
            ByteWriter info = new ByteWriter(64 + parts.Length * 18 + Files.Length * 80);
            info.Zeros(16);
            info.Int32(parts.Length);
            long at = 0;
            long[] offsets = new long[parts.Length];
            for (int index = 0; index < parts.Length; index++)
            {
                info.Int32(parts[index].Size);
                info.Int32(parts[index].Packed);
                info.UInt16(parts[index].Flags);
                if (Version >= 9)
                {
                    at = (at + 15) & ~15L;
                    info.Int64(at);
                }
                offsets[index] = at;
                at += parts[index].Packed;
            }
            long dataLength = at;
            info.Int32(Files.Length);
            foreach (BundleFile file in Files)
            {
                info.Int64(file.Offset);
                info.Int64(file.Size);
                info.UInt32(file.Flags);
                info.CString(file.Name);
            }
            byte[] packedInfo = new byte[Lz4Block.MaxEncodedLength(info.Length)];
            int packedInfoLength = Lz4Block.Encode(info.Written, packedInfo);
            uint flags = InfoWithDirectory | Lz4High | (Version >= 7 ? (uint)DataAligned : 0);
            int infoAt = Version >= 7 ? (headerEnd + 15) & ~15 : headerEnd;
            long dataAt = infoAt + packedInfoLength;
            if (Version >= 7)
            {
                dataAt = (dataAt + 15) & ~15L;
            }
            long length = dataAt + dataLength;
            if (length > 0x7FFFFFC7)
            {
                throw new BundleFormatException("the bundle is too large");
            }
            bool inPlace = length <= input.Length;
            byte[] output = inPlace ? input : new byte[length];
            for (int index = 0; index < parts.Length; index++)
            {
                parts[index].To = dataAt + offsets[index];
            }
            // Packed blocks keep their order, so in one array those that move to the back go last to first and the others first to
            // last, and none is overwritten before it has moved.
            for (int index = parts.Length - 1; index >= 0; index--)
            {
                if (parts[index].Bytes == null && parts[index].To > blocks[parts[index].Block].Source)
                {
                    Buffer.BlockCopy(input, blocks[parts[index].Block].Source, output, (int)parts[index].To, parts[index].Packed);
                }
            }
            for (int index = 0; index < parts.Length; index++)
            {
                if (parts[index].Bytes == null && parts[index].To <= blocks[parts[index].Block].Source)
                {
                    Buffer.BlockCopy(input, blocks[parts[index].Block].Source, output, (int)parts[index].To, parts[index].Packed);
                }
            }
            long end = dataAt;
            for (int index = 0; index < parts.Length; index++)
            {
                ref Part part = ref parts[index];
                output.AsSpan((int)end, (int)(part.To - end)).Clear();
                if (part.Bytes != null)
                {
                    Buffer.BlockCopy(part.Bytes, 0, output, (int)part.To, part.Packed);
                    if (part.Pooled)
                    {
                        ArrayPool<byte>.Shared.Return(part.Bytes);
                    }
                    part.Bytes = null;
                }
                end = part.To + part.Packed;
            }
            output.AsSpan((int)end).Clear();
            if (!inPlace)
            {
                Buffer.BlockCopy(input, 0, output, 0, headerEnd);
            }
            output.AsSpan(headerEnd, (int)dataAt - headerEnd).Clear();
            BinaryPrimitives.WriteInt64BigEndian(output.AsSpan(headerEnd - 20), output.Length);
            BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(headerEnd - 12), packedInfoLength);
            BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(headerEnd - 8), info.Length);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(headerEnd - 4), flags);
            Buffer.BlockCopy(packedInfo, 0, output, infoAt, packedInfoLength);
            return output;
        }

        public void Dispose()
        {
            for (int index = 0; index < blocks.Length; index++)
            {
                Release(ref blocks[index]);
            }
        }

        /// <summary>A new name of the same form: the bundle's 32 hex digits drawn anew.</summary>
        public static string RandomId()
        {
            byte[] bytes = new byte[16];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            {
                random.GetBytes(bytes);
            }
            StringBuilder text = new StringBuilder(32);
            foreach (byte value in bytes)
            {
                text.Append(value.ToString("x2"));
            }
            return text.ToString();
        }
    }
}
