using System;
using System.IO;
using System.IO.Compression;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// Decodes the plain 8 bit RGB and RGBA files that encoders normally write, bottom row first and
/// without touching a Texture2D, so it can run on a worker. Returns false for anything else,
/// including damaged files; the caller then lets Unity decide.
/// </summary>
public static class BasisPngPixels
{
    private const uint ChunkHeader = 0x49484452;
    private const uint ChunkData = 0x49444154;
    private const uint ChunkEnd = 0x49454E44;
    private const uint ChunkGamma = 0x67414D41;
    private const uint ChunkSrgb = 0x73524742;
    private const uint ChunkDensity = 0x70485973;
    private const uint ChunkTime = 0x74494D45;
    private const uint ChunkText = 0x74455874;
    private const uint ChunkCompressedText = 0x7A545874;
    private const uint ChunkUnicodeText = 0x69545874;
    private const long MaxPixels = 4096L * 4096;

    public static bool TryReadSize(byte[] png, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (png == null || png.Length < 33 || ReadUInt32(png, 0) != 0x89504E47 || ReadUInt32(png, 4) != 0x0D0A1A0A || ReadUInt32(png, 12) != ChunkHeader) return false;
        width = (int)ReadUInt32(png, 16);
        height = (int)ReadUInt32(png, 20);
        return width > 0 && height > 0 && (long)width * height <= MaxPixels;
    }

    public static bool TryDecode(byte[] png, out int width, out int height, out NativeArray<Color32> pixels)
    {
        pixels = default;
        return TryReadSize(png, out width, out height) && TryDecode(png, width, height, out pixels);
    }

    /// <summary>For callers that have checked the size against their own limits. False when the file has another size.</summary>
    public static bool TryDecode(byte[] png, int width, int height, out NativeArray<Color32> pixels)
    {
        pixels = default;
        if (!TryReadPlainLayout(png, width, height, out int bytesPerPixel)) return false;
        int stride = width * bytesPerPixel;
        byte[] current = new byte[stride + 1];
        byte[] previous = new byte[stride + 1];
        Color32[] line = new Color32[width];
        NativeArray<Color32> decoded = new NativeArray<Color32>(width * height, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        bool complete = false;
        try
        {
            using ImageDataStream source = new ImageDataStream(png);
            if (!IsZlibHeader(source.ReadByte(), source.ReadByte())) return false;
            using DeflateStream inflate = new DeflateStream(source, CompressionMode.Decompress);
            for (int y = 0; y < height; y++)
            {
                int read = 0;
                while (read < current.Length)
                {
                    int count = inflate.Read(current, read, current.Length - read);
                    if (count <= 0) return false;
                    read += count;
                }
                if (!Unfilter(current, previous, bytesPerPixel)) return false;
                if (bytesPerPixel == 4)
                {
                    for (int x = 0, at = 1; x < line.Length; x++, at += 4)
                    {
                        line[x] = new Color32(current[at], current[at + 1], current[at + 2], current[at + 3]);
                    }
                }
                else
                {
                    for (int x = 0, at = 1; x < line.Length; x++, at += 3)
                    {
                        line[x] = new Color32(current[at], current[at + 1], current[at + 2], 255);
                    }
                }
                NativeArray<Color32>.Copy(line, 0, decoded, (height - 1 - y) * width, width);
                (current, previous) = (previous, current);
            }
            complete = true;
        }
        catch (Exception e) when (e is InvalidDataException || e is IOException)
        {
            return false;
        }
        finally
        {
            if (complete) pixels = decoded;
            else decoded.Dispose();
        }
        return true;
    }

    private static bool IsZlibHeader(int method, int flags) => method >= 0 && flags >= 0 && (method & 15) == 8 && (method >> 4) <= 7 && (flags & 32) == 0 && ((method << 8) | flags) % 31 == 0;

    private static bool Unfilter(byte[] current, byte[] previous, int bytesPerPixel)
    {
        int first = 1 + bytesPerPixel;
        switch (current[0])
        {
            case 0:
                return true;
            case 1:
                for (int x = first; x < current.Length; x++)
                {
                    current[x] = (byte)(current[x] + current[x - bytesPerPixel]);
                }
                return true;
            case 2:
                for (int x = 1; x < current.Length; x++)
                {
                    current[x] = (byte)(current[x] + previous[x]);
                }
                return true;
            case 3:
                for (int x = 1; x < first; x++)
                {
                    current[x] = (byte)(current[x] + (previous[x] >> 1));
                }
                for (int x = first; x < current.Length; x++)
                {
                    current[x] = (byte)(current[x] + ((current[x - bytesPerPixel] + previous[x]) >> 1));
                }
                return true;
            case 4:
                for (int x = 1; x < first; x++)
                {
                    current[x] = (byte)(current[x] + previous[x]);
                }
                for (int x = first; x < current.Length; x++)
                {
                    current[x] = (byte)(current[x] + Paeth(current[x - bytesPerPixel], previous[x], previous[x - bytesPerPixel]));
                }
                return true;
            default:
                return false;
        }
    }

    private static bool TryReadPlainLayout(byte[] png, int width, int height, out int bytesPerPixel)
    {
        bytesPerPixel = 0;
        if (png == null || width <= 0 || height <= 0 || (long)width * height > int.MaxValue / 4) return false;
        uint[] table = BuildCrcTable();
        bool hasData = false, dataEnded = false;
        long offset = 8;
        while (offset + 12 <= png.Length)
        {
            long length = ReadUInt32(png, (int)offset);
            if (offset + 12 + length > png.Length) return false;
            uint type = ReadUInt32(png, (int)offset + 4);
            int data = (int)offset + 8;
            if (Crc(table, png, (int)offset + 4, (int)length + 4) != ReadUInt32(png, data + (int)length)) return false;
            if ((offset == 8) != (type == ChunkHeader)) return false;
            switch (type)
            {
                case ChunkHeader:
                    if (length != 13 || ReadUInt32(png, data) != width || ReadUInt32(png, data + 4) != height) return false;
                    if (png[data + 8] != 8 || png[data + 10] != 0 || png[data + 11] != 0 || png[data + 12] != 0) return false;
                    bytesPerPixel = png[data + 9] == 2 ? 3 : png[data + 9] == 6 ? 4 : 0;
                    if (bytesPerPixel == 0) return false;
                    break;
                case ChunkData:
                    if (dataEnded) return false;
                    hasData = true;
                    break;
                case ChunkEnd:
                    return hasData;
                case ChunkGamma:
                    if (length != 4 || ReadUInt32(png, data) != 45455) return false;
                    break;
                case ChunkSrgb:
                case ChunkDensity:
                case ChunkTime:
                case ChunkText:
                case ChunkCompressedText:
                case ChunkUnicodeText:
                    break;
                default:
                    return false;
            }
            if (hasData && type != ChunkData) dataEnded = true;
            offset += 12 + length;
        }
        return false;
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }

    private static uint Crc(uint[] table, byte[] data, int offset, int count)
    {
        uint crc = uint.MaxValue;
        for (int end = offset + count; offset < end; offset++)
        {
            crc = table[(byte)(crc ^ data[offset])] ^ (crc >> 8);
        }
        return ~crc;
    }

    /// <summary>The IDAT payloads of an already checked PNG as one stream, without copying them together.</summary>
    private sealed class ImageDataStream : Stream
    {
        private readonly byte[] png;
        private int next = 8;
        private int position;
        private int remaining;

        public ImageDataStream(byte[] source)
        {
            png = source;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            while (remaining == 0)
            {
                if (next + 12 > png.Length) return 0;
                int length = (int)ReadUInt32(png, next);
                uint type = ReadUInt32(png, next + 4);
                if (type == ChunkEnd) return 0;
                if (type == ChunkData)
                {
                    position = next + 8;
                    remaining = length;
                }
                next += 12 + length;
            }
            int take = Math.Min(count, remaining);
            Buffer.BlockCopy(png, position, buffer, offset, take);
            position += take;
            remaining -= take;
            return take;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = p > a ? p - a : a - p;
        int pb = p > b ? p - b : b - p;
        int pc = p > c ? p - c : c - p;
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static uint ReadUInt32(byte[] data, int offset) =>
        (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);
}
