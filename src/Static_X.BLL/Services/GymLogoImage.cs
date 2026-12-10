using System.Buffers.Binary;

namespace BLL;

/// <summary>Validates bounded still-image envelopes without decoding their compressed pixels.</summary>
internal static partial class GymLogoImage
{
    /// <summary>Identifies an allowed image and verifies its framing and dimensions.</summary>
    internal static string? DetectMediaType(ReadOnlySpan<byte> image)
    {
        if (image.Length >= 8 && image[0] == 0x89 && image[1..8].SequenceEqual("PNG\r\n\u001a\n"u8))
            return IsPng(image[8..]) ? "image/png" : null;
        if (image.Length >= 2 && image[0] == 0xff && image[1] == 0xd8)
            return IsJpeg(image[2..]) ? "image/jpeg" : null;
        if (image.StartsWith("RIFF"u8)) return IsWebp(image) ? "image/webp" : null;
        return null;
    }

    /// <summary>Checks both extracted dimensions independently.</summary>
    private static bool Fits(uint width, uint height) => width is >= 1 and <= 1024 && height is >= 1 and <= 1024;

    /// <summary>Checks PNG chunk bounds, CRCs, ordering, dimensions and terminal IEND.</summary>
    private static bool IsPng(ReadOnlySpan<byte> chunks)
    {
        if (chunks.Length < 25 || !chunks[4..8].SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadUInt32BigEndian(chunks) != 13) return false;
        var header = chunks[8..21];
        var depth = header[8];
        var color = header[9];
        if (!Fits(BinaryPrimitives.ReadUInt32BigEndian(header), BinaryPrimitives.ReadUInt32BigEndian(header[4..])) ||
            header[10] != 0 || header[11] != 0 || header[12] > 1 || !(color switch
            {
                0 => depth is 1 or 2 or 4 or 8 or 16,
                2 or 4 or 6 => depth is 8 or 16,
                3 => depth is 1 or 2 or 4 or 8,
                _ => false
            })) return false;

        var palette = false;
        var dataStarted = false;
        var dataEnded = false;
        var compressedLength = 0;
        var zlibHeader = 0;
        var first = true;
        while (chunks.Length >= 12)
        {
            var size = BinaryPrimitives.ReadUInt32BigEndian(chunks);
            if (size > chunks.Length - 12) return false;
            var length = (int)size;
            var type = chunks[4..8];
            var body = chunks.Slice(8, length);
            foreach (var letter in type)
                if (letter is not (>= (byte)'A' and <= (byte)'Z') and not (>= (byte)'a' and <= (byte)'z')) return false;
            if (type[2] >= 'a' || !HasPngCrc(chunks.Slice(4, length + 4), chunks.Slice(length + 8, 4))) return false;
            chunks = chunks[(length + 12)..];

            if (first) first = false;
            else if (type.SequenceEqual("IHDR"u8)) return false;
            else if (type.SequenceEqual("PLTE"u8))
            {
                if (palette || dataStarted || color is 0 or 4 || length is < 3 or > 768 || length % 3 != 0 ||
                    (color == 3 && length / 3 > 1 << depth)) return false;
                palette = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (dataEnded || (color == 3 && !palette)) return false;
                for (var i = 0; i < length && compressedLength + i < 2; i++) zlibHeader = (zlibHeader << 8) | body[i];
                dataStarted = true;
                compressedLength += length;
            }
            else if (type.SequenceEqual("IEND"u8))
                return length == 0 && chunks.IsEmpty && compressedLength >= 8 && (zlibHeader & 0x0f00) == 0x0800 &&
                    (zlibHeader >> 12) <= 7 && (zlibHeader & 0x20) == 0 && zlibHeader % 31 == 0;
            else
            {
                if (type[0] < 'a' || type.SequenceEqual("acTL"u8) || type.SequenceEqual("fcTL"u8) || type.SequenceEqual("fdAT"u8))
                    return false;
                dataEnded |= dataStarted;
            }
        }
        return false;
    }

    /// <summary>Verifies a PNG chunk checksum without allocating or decompressing.</summary>
    private static bool HasPngCrc(ReadOnlySpan<byte> data, ReadOnlySpan<byte> stored)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
        }
        return ~crc == BinaryPrimitives.ReadUInt32BigEndian(stored);
    }
}
