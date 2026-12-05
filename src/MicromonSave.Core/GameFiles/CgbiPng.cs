using System.Buffers.Binary;
using System.IO.Compression;

namespace MicromonSave.Core.GameFiles;

/// <summary>
/// Converts the iOS build's "CgBI" PNGs (Xcode's crushed format: raw deflate, BGRA byte order, premultiplied
/// alpha) into ordinary PNGs. Other PNGs are returned as they are.
/// </summary>
public static class CgbiPng
{
    static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool IsCgbi(ReadOnlySpan<byte> png) =>
        png.Length > 16 && png[..8].SequenceEqual(Signature) && png.Slice(12, 4).SequenceEqual("CgBI"u8);

    public static byte[] ToStandardPng(byte[] png, bool trim = false)
    {
        bool cgbi = IsCgbi(png);
        if (!cgbi && !trim)
            return png;
        int pos = 8;
        byte[]? ihdr = null;
        using var idat = new MemoryStream();
        while (pos + 8 <= png.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            var type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.AsSpan(pos + 8, len);
            if (type == "IHDR")
                ihdr = data.ToArray();
            else if (type == "IDAT")
                idat.Write(data);
            else if (type == "IEND")
                break;
            pos += 12 + len;
        }
        if (ihdr is null)
            throw new InvalidDataException("CgBI PNG without IHDR.");
        int w = BinaryPrimitives.ReadInt32BigEndian(ihdr);
        int h = BinaryPrimitives.ReadInt32BigEndian(ihdr.AsSpan(4));
        byte depth = ihdr[8], colorType = ihdr[9], interlace = ihdr[12];
        if (depth != 8 || interlace != 0 || (colorType != 6 && colorType != 2))
        {
            if (!cgbi)
                return png;
            throw new InvalidDataException($"Unsupported CgBI layout (depth {depth}, type {colorType}).");
        }
        int bpp = colorType == 6 ? 4 : 3;
        int stride = w * bpp;

        idat.Position = 0;
        using Stream inflater = cgbi
            ? new DeflateStream(idat, CompressionMode.Decompress)
            : new ZLibStream(idat, CompressionMode.Decompress);
        var raw = new byte[(stride + 1) * h];
        inflater.ReadExactly(raw);

        var pixels = Unfilter(raw, w, h, bpp);
        for (int i = 0; cgbi && i < pixels.Length; i += bpp)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            if (bpp == 4)
            {
                int a = pixels[i + 3];
                if (a != 0 && a != 255)
                    for (int c = 0; c < 3; c++)
                        pixels[i + c] = (byte)Math.Min(255, (pixels[i + c] * 255 + a / 2) / a);
            }
        }
        if (trim && bpp == 4)
            (pixels, w, h) = Trim(pixels, w, h);
        return Encode(w, h, colorType, pixels, bpp);
    }

    /// <summary>Crops fully transparent borders (the game's battle sprites sit in a 960x640 canvas).</summary>
    static (byte[] Pixels, int W, int H) Trim(byte[] p, int w, int h)
    {
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (p[(y * w + x) * 4 + 3] != 0)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
        if (maxX < 0)
            return (p, w, h);
        int nw = maxX - minX + 1, nh = maxY - minY + 1;
        var o = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
            Array.Copy(p, ((minY + y) * w + minX) * 4, o, y * nw * 4, nw * 4);
        return (o, nw, nh);
    }

    static byte[] Unfilter(byte[] raw, int w, int h, int bpp)
    {
        int stride = w * bpp;
        var outp = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            int filter = raw[y * (stride + 1)];
            int src = y * (stride + 1) + 1;
            int dst = y * stride;
            for (int x = 0; x < stride; x++)
            {
                int a = x >= bpp ? outp[dst + x - bpp] : 0;
                int b = y > 0 ? outp[dst - stride + x] : 0;
                int c = x >= bpp && y > 0 ? outp[dst - stride + x - bpp] : 0;
                int v = raw[src + x];
                v += filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException($"Bad PNG filter {filter}."),
                };
                outp[dst + x] = (byte)v;
            }
        }
        return outp;
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    static byte[] Encode(int w, int h, byte colorType, byte[] pixels, int bpp)
    {
        int stride = w * bpp;
        using var body = new MemoryStream();
        using (var z = new ZLibStream(body, CompressionLevel.Fastest, leaveOpen: true))
            for (int y = 0; y < h; y++)
            {
                z.WriteByte(0);
                z.Write(pixels, y * stride, stride);
            }
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8;
        ihdr[9] = colorType;
        using var png = new MemoryStream();
        png.Write(Signature);
        WriteChunk(png, "IHDR", ihdr);
        WriteChunk(png, "IDAT", body.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buf, data.Length);
        s.Write(buf);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        uint crc = Crc32(Crc32(0xFFFFFFFF, typeBytes), data) ^ 0xFFFFFFFF;
        BinaryPrimitives.WriteUInt32BigEndian(buf, crc);
        s.Write(buf);
    }

    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++)
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static uint Crc32(uint crc, byte[] data)
    {
        foreach (var b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
