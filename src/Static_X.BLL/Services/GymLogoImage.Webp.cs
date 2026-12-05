using System.Buffers.Binary;

namespace BLL;

/// <summary>Checks WebP container and frame headers without decoding compressed pixels.</summary>
internal static partial class GymLogoImage
{
    /// <summary>Checks the RIFF size, supported chunks and still-frame dimensions.</summary>
    private static bool IsWebp(ReadOnlySpan<byte> image)
    {
        if (image.Length < 20 || !image[8..12].SequenceEqual("WEBP"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(image[4..]) != image.Length - 8) return false;
        var remaining = image[12..];
        if (!ReadWebpChunk(ref remaining, out var type, out var body)) return false;
        if (!type.SequenceEqual("VP8X"u8))
            return remaining.IsEmpty && WebpFrame(type, body, out _, out _, out _);

        if (body.Length != 10 || (body[0] & 0xc3) != 0 || body[1] != 0 || body[2] != 0 || body[3] != 0)
            return false;
        var flags = body[0];
        var canvasWidth = WebpUInt24(body[4..]) + 1;
        var canvasHeight = WebpUInt24(body[7..]) + 1;
        if (!Fits(canvasWidth, canvasHeight)) return false;

        var frame = false;
        var alphaChunk = false;
        var features = 0;
        while (!remaining.IsEmpty)
        {
            if (!ReadWebpChunk(ref remaining, out type, out body)) return false;
            if (type.SequenceEqual("ALPH"u8))
            {
                if (frame || alphaChunk || body.Length < 2 || (body[0] & 0xc3) > 1 || (body[0] & 0x30) > 0x10 ||
                    ((body[0] & 3) == 0 && body.Length - 1 != canvasWidth * canvasHeight)) return false;
                alphaChunk = true;
            }
            else if (type.SequenceEqual("VP8 "u8) || type.SequenceEqual("VP8L"u8))
            {
                if (frame || !WebpFrame(type, body, out var width, out var height, out var alpha) ||
                    width != canvasWidth || height != canvasHeight ||
                    (alphaChunk && !type.SequenceEqual("VP8 "u8))) return false;
                frame = true;
                if (alphaChunk || alpha) features |= 0x10;
            }
            else
            {
                var feature = type.SequenceEqual("ICCP"u8) && !frame && !alphaChunk ? 0x20 :
                    type.SequenceEqual("EXIF"u8) && frame ? 8 :
                    type.SequenceEqual("XMP "u8) && frame ? 4 : 0;
                if (feature == 0 || (features & feature) != 0 || body.IsEmpty) return false;
                features |= feature;
            }
        }
        return frame && flags == features;
    }

    /// <summary>Consumes exactly one RIFF chunk including its required zero padding.</summary>
    private static bool ReadWebpChunk(ref ReadOnlySpan<byte> remaining, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> body)
    {
        type = body = default;
        if (remaining.Length < 8) return false;
        var length = BinaryPrimitives.ReadUInt32LittleEndian(remaining[4..]);
        if (length > remaining.Length - 8) return false;
        var end = (int)length + 8;
        if ((length & 1) != 0 && (end == remaining.Length || remaining[end++] != 0)) return false;
        type = remaining[..4];
        body = remaining.Slice(8, (int)length);
        remaining = remaining[end..];
        return true;
    }

    /// <summary>Checks a VP8 or VP8L frame header and extracts its dimensions.</summary>
    private static bool WebpFrame(ReadOnlySpan<byte> type, ReadOnlySpan<byte> body, out uint width, out uint height, out bool alpha)
    {
        width = height = 0;
        alpha = false;
        if (type.SequenceEqual("VP8L"u8))
        {
            if (body.Length < 6 || body[0] != 0x2f) return false;
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(body[1..]);
            if ((bits >> 29) != 0) return false;
            width = (bits & 0x3fff) + 1;
            height = ((bits >> 14) & 0x3fff) + 1;
            alpha = (bits & (1u << 28)) != 0;
        }
        else if (type.SequenceEqual("VP8 "u8))
        {
            if (body.Length < 11 || body[3] != 0x9d || body[4] != 0x01 || body[5] != 0x2a) return false;
            var tag = WebpUInt24(body);
            var partition = tag >> 5;
            if ((tag & 0x11) != 0x10 || ((tag >> 1) & 7) > 3 || partition == 0 || partition > body.Length - 10) return false;
            width = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(body[6..]) & 0x3fff);
            height = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(body[8..]) & 0x3fff);
        }
        else return false;
        return Fits(width, height);
    }

    /// <summary>Reads an unsigned 24-bit little-endian WebP integer.</summary>
    private static uint WebpUInt24(ReadOnlySpan<byte> value) => (uint)(value[0] | (value[1] << 8) | (value[2] << 16));
}
