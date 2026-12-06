using System.Buffers.Binary;

namespace BLL;

/// <summary>Checks JPEG marker framing without decoding the entropy stream.</summary>
internal static partial class GymLogoImage
{
    /// <summary>Checks an 8-bit Huffman JPEG frame, its scans, and its terminal marker.</summary>
    private static bool IsJpeg(ReadOnlySpan<byte> segments)
    {
        Span<byte> frameComponents = stackalloc byte[4];
        Span<byte> quantizationSelectors = stackalloc byte[4];
        var components = 0;
        var seenScan = false;
        var quantizationTables = 0;
        var huffmanTables = 0;
        var progressive = false;
        while (!segments.IsEmpty)
        {
            if (segments[0] != 0xff) return false;
            var markerStart = 1;
            while (markerStart < segments.Length && segments[markerStart] == 0xff) markerStart++;
            if (markerStart == segments.Length) return false;
            var marker = segments[markerStart];
            segments = segments[(markerStart + 1)..];
            if (marker == 0xd9) return seenScan && segments.IsEmpty;
            if (segments.Length < 2) return false;
            var length = BinaryPrimitives.ReadUInt16BigEndian(segments);
            if (length < 2 || length > segments.Length) return false;
            var body = segments[2..length];
            segments = segments[length..];
            switch (marker)
            {
                case 0xc0 or 0xc1 or 0xc2:
                    if (components != 0 || body.Length < 6 || body[0] != 8 ||
                        !Fits(BinaryPrimitives.ReadUInt16BigEndian(body[3..]), BinaryPrimitives.ReadUInt16BigEndian(body[1..])))
                        return false;
                    components = body[5];
                    if (components is < 1 or > 4 || body.Length != 6 + 3 * components) return false;
                    for (var i = 0; i < components; i++)
                    {
                        var offset = 6 + 3 * i;
                        var id = body[offset];
                        var sampling = body[offset + 1];
                        if (frameComponents[..i].Contains(id) || (sampling >> 4) is < 1 or > 4 ||
                            (sampling & 15) is < 1 or > 4 || body[offset + 2] > 3) return false;
                        frameComponents[i] = id;
                        quantizationSelectors[i] = body[offset + 2];
                    }
                    progressive = marker == 0xc2;
                    break;
                case 0xdb:
                    if (!ValidJpegTables(body, huffman: false, ref quantizationTables)) return false;
                    break;
                case 0xc4:
                    if (!ValidJpegTables(body, huffman: true, ref huffmanTables)) return false;
                    break;
                case 0xdd:
                    if (body.Length != 2) return false;
                    break;
                case 0xda:
                    if (huffmanTables == 0 || components == 0 ||
                        !ValidJpegScan(body, frameComponents[..components], quantizationSelectors[..components],
                            quantizationTables, huffmanTables, progressive) ||
                        !SkipJpegEntropy(ref segments)) return false;
                    seenScan = true;
                    break;
                case >= 0xe0 and <= 0xef or 0xfe:
                    break;
                default:
                    return false;
            }
        }
        return false;
    }

    /// <summary>Validates JPEG table records and records their class and ID.</summary>
    private static bool ValidJpegTables(ReadOnlySpan<byte> tables, bool huffman, ref int definedTables)
    {
        if (tables.IsEmpty) return false;
        while (!tables.IsEmpty)
        {
            var control = tables[0];
            if ((control & 15) > 3 || (control >> 4) > 1) return false;
            var count = (control >> 4) == 0 ? 65 : 129;
            if (huffman)
            {
                if (tables.Length < 17) return false;
                var symbols = 0;
                var capacity = 1;
                foreach (var depth in tables[1..17])
                {
                    capacity = capacity * 2 - depth;
                    if (capacity <= 0) return false;
                    symbols += depth;
                }
                if (symbols is < 1 or > 256) return false;
                count = 17 + symbols;
            }
            if (count > tables.Length) return false;
            // Huffman DC IDs occupy bits 0–3 and AC IDs occupy bits 4–7.
            var tableIndex = (control & 15) + (huffman ? (control >> 4) * 4 : 0);
            definedTables |= 1 << tableIndex;
            tables = tables[count..];
        }
        return true;
    }

    /// <summary>Checks scan components, required table references and scan control bytes.</summary>
    private static bool ValidJpegScan(ReadOnlySpan<byte> body, ReadOnlySpan<byte> components, ReadOnlySpan<byte> quantizationSelectors,
        int quantizationTables, int huffmanTables, bool progressive)
    {
        if (body.IsEmpty || body[0] < 1 || body[0] > components.Length || body.Length != 4 + body[0] * 2)
            return false;
        // Progressive DC refinement reads raw bits; progressive AC scans use only AC Huffman tables.
        var usesDc = !progressive || (body[^3] == 0 && (body[^1] >> 4) == 0);
        var usesAc = !progressive || body[^3] != 0;
        var seen = 0;
        for (var i = 1; i < body.Length - 3; i += 2)
        {
            var id = components.IndexOf(body[i]);
            var dc = body[i + 1] >> 4;
            var ac = body[i + 1] & 15;
            if (id < 0 || (seen & (1 << id)) != 0 || dc > 3 || ac > 3 ||
                (quantizationTables & (1 << quantizationSelectors[id])) == 0 ||
                (usesDc && (huffmanTables & (1 << dc)) == 0) ||
                (usesAc && (huffmanTables & (1 << (4 + ac))) == 0))
                return false;
            seen |= 1 << id;
        }
        if (!progressive) return body[^3] == 0 && body[^2] == 63 && body[^1] == 0;
        return body[^2] <= 63 && (body[^3] == 0 ? body[^2] == 0 : body[0] == 1 && body[^3] <= body[^2]) &&
            (body[^1] >> 4) <= 13 && (body[^1] & 15) <= 13 &&
            ((body[^1] >> 4) == 0 || (body[^1] >> 4) == (body[^1] & 15) + 1);
    }

    /// <summary>Walks stuffed scan bytes and restart markers up to the next structural marker.</summary>
    private static bool SkipJpegEntropy(ref ReadOnlySpan<byte> scan)
    {
        var hasData = false;
        while (!scan.IsEmpty)
        {
            var marker = scan.IndexOf((byte)0xff);
            if (marker < 0) return false;
            hasData |= marker > 0;
            scan = scan[marker..];
            var i = 1;
            while (i < scan.Length && scan[i] == 0xff) i++;
            if (i == scan.Length) return false;
            if (scan[i] == 0)
            {
                if (i != 1) return false;
                hasData = true;
            }
            else if (scan[i] is not (>= 0xd0 and <= 0xd7)) return hasData;
            scan = scan[(i + 1)..];
        }
        return false;
    }
}
