// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;

namespace VellumPdf.Images;

/// <summary>
/// Reads a JBIG2 file that has the file header of ITU-T T.88 Annex D, in the sequential (D.1) or the random-access
/// (D.2) organisation, and returns its segments in the order PDF embeds them: each header followed by its data.
/// </summary>
/// <remarks>
/// A file is accepted only when it keeps the rules checked here: the list is in the remarks on
/// <see cref="Jbig2ImageLoader"/>, with what is left unchecked. They are read from the file header, the segment
/// headers, the region information fields, the generic region flags and the page information and end-of-stripe
/// data. The coded data of the segments is not decoded. Where T.88 can be read two ways, the laxer reading is used.
/// </remarks>
internal static class Jbig2AnnexD
{
    private const int IdLength = 8;

    private const int ColourPalette = 54;
    private const int PageInformation = 48;
    private const int EndOfPage = 49;
    private const int EndOfStripe = 50;
    private const int EndOfFile = 51;
    private const int Profiles = 52;
    private const int Extension = 62;

    private sealed class Segment
    {
        public uint Number;
        public int Type;
        public bool Deferred;
        public uint Page;
        public uint[] Referred = [];
        public byte[] Retain = [];
        public int HeaderStart;
        public int HeaderLength;
        public int DataStart;
        public int DataLength;

        public bool Retains(int index) => (Retain[index / 8] & (1 << (index % 8))) != 0;
    }

    private sealed class Page
    {
        public int Flags;
        public long Width;
        public bool Striped;
        public int MaxStripe;
        public long Height;
        public long LastStripeEnd = -1;
        public long LowestRow = -1;
        public bool Ended;
        public bool HasProfiles;
    }

    /// <param name="file">The whole file, ID string included.</param>
    /// <param name="maxSegments">The most segments read.</param>
    /// <exception cref="InvalidDataException">The bytes are not a file of Annex D that keeps the rules.</exception>
    internal static byte[] ReadSegments(ReadOnlySpan<byte> file, int maxSegments)
    {
        var position = IdLength;
        var flags = Take(file, ref position, 1)[0];
        if ((flags & 0xF0) != 0)
            throw Broken($"the file header flags 0x{flags:X2} set a reserved bit (D.4.2)");
        if ((flags & 0x08) != 0)
            throw Colour("the file header says a region is coloured (D.4.2)");
        var twelvePixelTemplates = (flags & 0x04) != 0;

        var sequential = (flags & 0x01) != 0;
        long pageCount = -1;
        if ((flags & 0x02) == 0)
            pageCount = BinaryPrimitives.ReadUInt32BigEndian(Take(file, ref position, 4));

        var segments = new List<Segment>();
        if (sequential)
        {
            while (position < file.Length)
            {
                var segment = ReadHeader(file, ref position, segments.Count, maxSegments);
                segment.DataStart = position;
                Take(file, ref position, segment.DataLength);
                segments.Add(segment);
            }
        }
        else
        {
            // D.2: all the headers, the last of them an end of file, then the data in the same order.
            do
            {
                segments.Add(ReadHeader(file, ref position, segments.Count, maxSegments));
            }
            while (segments[^1].Type != EndOfFile);

            foreach (var segment in segments)
            {
                segment.DataStart = position;
                Take(file, ref position, segment.DataLength);
            }

            if (position != file.Length)
                throw Broken("data follows the last segment (D.2)");
        }

        Check(file, segments, pageCount, twelvePixelTemplates);
        return InEmbeddedOrder(file, segments);
    }

    private static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> file, ref int position, long count)
    {
        if (count > file.Length - position)
            throw Broken($"the file ends inside a field at offset {position} (7.2)");
        var taken = file.Slice(position, (int)count);
        position += (int)count;
        return taken;
    }

    // 7.2.
    private static Segment ReadHeader(ReadOnlySpan<byte> file, ref int position, int count, int maxSegments)
    {
        if (count >= maxSegments)
            throw Broken($"the segment count exceeds the safety limit of {maxSegments}");

        var segment = new Segment { HeaderStart = position };
        segment.Number = BinaryPrimitives.ReadUInt32BigEndian(Take(file, ref position, 4));
        if (segment.Number > int.MaxValue)
            throw Broken($"segment number {segment.Number} is beyond the largest this loader reads, {int.MaxValue} (7.2.2)");

        var headerFlags = Take(file, ref position, 1)[0];
        segment.Type = headerFlags & 0x3F;
        segment.Deferred = (headerFlags & 0x80) != 0;

        var first = Take(file, ref position, 1)[0];
        var referred = first >> 5;
        if (referred <= 4)
        {
            segment.Retain = [(byte)(first & 0x1F)];
            if (segment.Retain[0] >> (referred + 1) != 0)
                throw Broken($"segment {segment.Number} sets a retain bit for a segment it does not refer to (7.2.4)");
        }
        else if (referred == 7)
        {
            position--;
            referred = (int)(BinaryPrimitives.ReadUInt32BigEndian(Take(file, ref position, 4)) & 0x1FFF_FFFF);
            segment.Retain = Take(file, ref position, (referred + 8L) / 8).ToArray();
            var used = (referred + 1) % 8;
            if (used != 0 && segment.Retain[^1] >> used != 0)
                throw Broken($"segment {segment.Number} sets a retain bit for a segment it does not refer to (7.2.4)");
        }
        else
        {
            throw Broken($"segment {segment.Number} gives a referred-to segment count of {referred}, which 7.2.4 forbids");
        }

        var width = segment.Number <= 256 ? 1 : segment.Number <= 65536 ? 2 : 4;
        var numbers = Take(file, ref position, (long)referred * width);
        segment.Referred = new uint[referred];
        for (var i = 0; i < referred; i++)
        {
            uint number = 0;
            foreach (var b in numbers.Slice(i * width, width))
                number = (number << 8) | b;
            segment.Referred[i] = number;
        }

        segment.Page = (headerFlags & 0x40) != 0
            ? BinaryPrimitives.ReadUInt32BigEndian(Take(file, ref position, 4))
            : Take(file, ref position, 1)[0];
        if (segment.Page > int.MaxValue)
        {
            throw Broken(
                $"segment {segment.Number} is on page {segment.Page}, beyond the largest this loader reads, " +
                $"{int.MaxValue} (7.2.6)");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(Take(file, ref position, 4));
        if (length == 0xFFFF_FFFF)
        {
            // 7.2.7 allows it for an immediate generic region, whose end is then found in the coded data. This
            // loader does not look for it.
            throw Broken($"segment {segment.Number} has an unknown data length (7.2.7), which this loader cannot use");
        }

        if (length > (uint)file.Length)
            throw Broken($"segment {segment.Number} gives a data length of {length}, longer than the file (7.2.7)");

        segment.DataLength = (int)length;
        segment.HeaderLength = position - segment.HeaderStart;
        return segment;
    }

    private static void Check(ReadOnlySpan<byte> file, List<Segment> segments, long pageCount, bool twelvePixelTemplates)
    {
        var byNumber = new Dictionary<uint, Segment>();
        var released = new HashSet<uint>();
        var refined = new HashSet<uint>();
        var pages = new Dictionary<uint, Page>();
        long previous = -1;
        var hasProfiles = false;
        var documentProfiles = false;

        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            var data = file.Slice(segment.DataStart, segment.DataLength);

            if (segment.Number <= previous)
                throw Broken($"segment {segment.Number} does not follow a lower number (D.1, D.2)");
            previous = segment.Number;

            CheckType(segment);
            CheckReferences(segment, byNumber, released, refined);
            byNumber.Add(segment.Number, segment);

            if (segment.Type == EndOfFile)
            {
                if (segment.Page != 0 || segment.DataLength != 0 || index != segments.Count - 1)
                    throw Broken($"the end of file segment {segment.Number} is not an empty last segment of no page (7.4.11)");
                continue;
            }

            if (segment.Type == Profiles)
            {
                hasProfiles = true;
                if (index == 0 && segment.Page == 0)
                    documentProfiles = true;
                else if (segment.Page == 0)
                    throw Broken($"profiles segment {segment.Number} has no page and is not the first segment (7.4.12)");
            }

            if (segment.Page == 0)
            {
                if (IsRegion(segment.Type) || segment.Type is PageInformation or EndOfPage or EndOfStripe)
                    throw Broken($"segment {segment.Number} of type {segment.Type} has no page (7.3.2)");
                continue;
            }

            if (segment.Type == PageInformation)
            {
                if (pages.ContainsKey(segment.Page))
                    throw Broken($"page {segment.Page} has two page information segments (7.4.8)");
                pages.Add(segment.Page, ReadPage(segment, data));
                continue;
            }

            if (!pages.TryGetValue(segment.Page, out var page))
                throw Broken($"page {segment.Page} does not start with a page information segment (7.4.8)");
            if (page.Ended)
                throw Broken($"segment {segment.Number} follows the end of page {segment.Page} (7.4.9)");

            if (IsRegion(segment.Type))
            {
                // The reference rules above leave a refinement region at most one segment to refer to, a region.
                var refinedRegion = ReadOnlySpan<byte>.Empty;
                if (IsRefinement(segment.Type) && segment.Referred.Length == 1)
                {
                    var target = byNumber[segment.Referred[0]];
                    refinedRegion = file.Slice(target.DataStart, target.DataLength);
                }

                CheckRegion(segment, data, refinedRegion, page, twelvePixelTemplates);
            }
            else if (segment.Type == EndOfPage)
            {
                if (segment.DataLength != 0)
                    throw Broken($"end of page segment {segment.Number} has data (7.4.9)");
                page.Ended = true;
            }
            else if (segment.Type == EndOfStripe)
            {
                CheckStripe(segment, data, page);
            }
            else if (segment.Type == Profiles)
            {
                if (page.HasProfiles)
                    throw Broken($"page {segment.Page} has two profiles segments (7.4.12)");
                page.HasProfiles = true;
            }
        }

        if (hasProfiles && !documentProfiles)
            throw Broken("the first segment is not the profiles segment (7.4.12)");
        if (!pages.ContainsKey(1))
            throw Broken("there is no page 1 (7.2.6)");
        foreach (var (number, page) in pages)
        {
            if (!page.Ended)
                throw Broken($"page {number} has no end of page segment (7.4.9)");
        }

        if (pageCount >= 0 && pageCount != pages.Count)
            throw Broken($"the file header gives {pageCount} pages and the file holds {pages.Count} (D.4.3)");
    }

    // 7.3.
    private static void CheckType(Segment segment)
    {
        if (segment.Type == ColourPalette)
            throw Colour($"segment {segment.Number} is a colour palette (7.4.16)");
        if (segment.Type is not (0 or 4 or 6 or 7 or 16 or 20 or 22 or 23 or 36 or 38 or 39 or 40 or 42 or 43
            or PageInformation or EndOfPage or EndOfStripe or EndOfFile or Profiles or 53 or Extension))
            throw Broken($"segment {segment.Number} has the reserved type {segment.Type} (7.3)");
    }

    private static bool IsRegion(int type) => type is 4 or 6 or 7 or 20 or 22 or 23 or 36 or 38 or 39 or 40 or 42 or 43;

    private static bool IsIntermediate(int type) => type is 4 or 20 or 36 or 40;

    private static bool IsRefinement(int type) => type is 40 or 42 or 43;

    // 7.2.4, 7.2.5, 7.3.1 and 7.3.2.
    private static void CheckReferences(
        Segment segment, Dictionary<uint, Segment> byNumber, HashSet<uint> released, HashSet<uint> refined)
    {
        var tables = 0;
        for (var i = 0; i < segment.Referred.Length; i++)
        {
            var number = segment.Referred[i];
            if (number >= segment.Number || !byNumber.TryGetValue(number, out var target))
                throw Broken($"segment {segment.Number} refers to {number}, which is not an earlier segment (7.2.5)");
            if (released.Contains(number))
                throw Broken($"segment {segment.Number} refers to {number} after its release (7.2.4)");
            if (target.Page != 0 && target.Page != segment.Page)
                throw Broken($"segment {segment.Number} refers to {number} of another page (7.3.2)");

            // 7.2.3: a deferred non-retain segment is kept for its attached extension segments only. An attached one
            // refers to it alone. What may stand between the two is not checked.
            if (target.Deferred && (segment.Type != Extension || segment.Referred.Length != 1))
            {
                throw Broken(
                    $"segment {segment.Number} refers to {number}, which only its attached extension segments may " +
                    "refer to (7.2.3)");
            }

            var allowed = segment.Type switch
            {
                0 or 4 or 6 or 7 => target.Type is 0 or 53,
                20 or 22 or 23 => target.Type == 16,
                40 or 42 or 43 => IsIntermediate(target.Type),
                Extension => true,
                _ => false,
            };
            if (!allowed)
                throw Broken($"segment {segment.Number} of type {segment.Type} refers to type {target.Type} (7.3.1)");
            if (target.Type == 53)
                tables++;
            if (IsIntermediate(target.Type) && segment.Type != Extension && !refined.Add(number))
                throw Broken($"intermediate region {number} is referred to twice (7.3.1)");
        }

        var count = segment.Referred.Length;
        var fits = segment.Type switch
        {
            20 or 22 or 23 or 40 => count == 1,
            42 or 43 => count <= 1,
            0 => tables <= 4,
            4 or 6 or 7 => tables <= 8,
            _ => true,
        };
        if (!fits)
            throw Broken($"segment {segment.Number} of type {segment.Type} refers to {count} segments (7.3.1)");

        if (!segment.Retains(0))
            released.Add(segment.Number);
        for (var i = 0; i < count; i++)
        {
            if (!segment.Retains(i + 1))
                released.Add(segment.Referred[i]);
        }
    }

    // 7.4.8.
    private static Page ReadPage(Segment segment, ReadOnlySpan<byte> data)
    {
        if (data.Length != 19)
            throw Broken($"page information segment {segment.Number} has {data.Length} data bytes, not 19 (7.4.8)");

        var width = BinaryPrimitives.ReadUInt32BigEndian(data);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        var striping = BinaryPrimitives.ReadUInt16BigEndian(data[17..]);
        if (width == 0 || height == 0)
            throw Broken($"page {segment.Page} has no width or no height (7.4.8)");
        if (height == 0xFFFF_FFFF)
            throw Broken($"page {segment.Page} has an unknown height (7.4.8.2), which this loader cannot use");

        return new Page
        {
            Flags = data[16],
            Width = width,
            Striped = (striping & 0x8000) != 0,
            MaxStripe = striping & 0x7FFF,
            Height = height,
        };
    }

    // 7.4.1, 7.4.6.2, 7.4.7.5, 7.4.8.5 and 7.4.10.
    private static void CheckRegion(
        Segment segment, ReadOnlySpan<byte> data, ReadOnlySpan<byte> refined, Page page, bool twelvePixelTemplates)
    {
        var generic = segment.Type is 36 or 38 or 39;
        if (data.Length < (generic ? 18 : 17))
            throw Broken($"region segment {segment.Number} is too short (7.4.1)");

        var regionFlags = data[16];
        if ((regionFlags & 0xF0) != 0)
            throw Broken($"region segment {segment.Number} sets a reserved flag bit (7.4.1.5)");
        if ((regionFlags & 0x08) != 0)
            throw Colour($"region segment {segment.Number} is coloured (7.4.1.5)");
        var combination = regionFlags & 0x07;
        if (combination > 4)
            throw Broken($"region segment {segment.Number} has the reserved combination operator {combination} (7.4.1.5)");
        if (generic && (data[17] & 0xE0) != 0)
            throw Broken($"generic region segment {segment.Number} sets a reserved flag bit (7.4.6.2)");

        // Bit 0 is MMR, bits 1 and 2 the template, bit 4 EXTTEMPLATE.
        if (generic && (data[17] & 0x01) != 0 && (data[17] & 0x06) != 0)
            throw Broken($"generic region segment {segment.Number} uses MMR with a template (7.4.6.2)");
        if (generic && (data[17] & 0x17) == 0x10 && !twelvePixelTemplates)
        {
            throw Broken(
                $"generic region segment {segment.Number} uses a 12-pixel template and the file header says none " +
                "does (D.4.2)");
        }

        var refinement = IsRefinement(segment.Type);
        if (refinement && segment.Referred.Length == 0 && combination != 4)
            throw Broken($"refinement region segment {segment.Number} refers to no region and does not use REPLACE (7.4.7.5)");

        // Width, height, position and operator are the 17 bytes of the region information field.
        if (!refined.IsEmpty && !data[..17].SequenceEqual(refined[..17]))
        {
            throw Broken(
                $"refinement region segment {segment.Number} differs in size, location or operator from the region " +
                "it refines (7.4.7.5)");
        }

        if (refinement && (page.Flags & 0x02) == 0)
            throw Broken($"segment {segment.Number} refines a page that says it has no refinements (7.4.8.5)");
        if (IsIntermediate(segment.Type) && (page.Flags & 0x20) == 0)
            throw Broken($"segment {segment.Number} needs a buffer on a page that says it needs none (7.4.8.5)");
        // A refinement of no region has to use REPLACE whatever bit 6 says, which is checked above.
        if ((page.Flags & 0x40) == 0 && !(refinement && segment.Referred.Length == 0)
            && combination != ((page.Flags >> 3) & 0x03))
        {
            throw Broken($"region segment {segment.Number} overrides an operator its page does not let it override (7.4.8.5)");
        }

        // An intermediate region is not drawn on the page, so a stripe does not bound it.
        if (IsIntermediate(segment.Type))
            return;

        long width = BinaryPrimitives.ReadUInt32BigEndian(data);
        long height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);

        // The position is read as signed, as the raster decoder reads it.
        long left = BinaryPrimitives.ReadInt32BigEndian(data[8..]);
        long top = BinaryPrimitives.ReadInt32BigEndian(data[12..]);

        // A region that touches no pixel of the page does not modify it, so no stripe bounds it.
        if (width == 0 || height == 0 || left >= page.Width || left + width <= 0 || top >= page.Height || top + height <= 0)
            return;
        if (Math.Max(top, 0) <= page.LastStripeEnd)
            throw Broken($"region segment {segment.Number} draws into a finished stripe (7.4.10)");
        page.LowestRow = Math.Max(page.LowestRow, Math.Min(top + height, page.Height) - 1);
    }

    // 7.4.8.6 and 7.4.10.
    private static void CheckStripe(Segment segment, ReadOnlySpan<byte> data, Page page)
    {
        if (!page.Striped)
            throw Broken($"segment {segment.Number} ends a stripe of a page that is not striped (7.4.8.6)");
        if (data.Length != 4)
            throw Broken($"end of stripe segment {segment.Number} does not have 4 data bytes (7.4.10)");

        long end = BinaryPrimitives.ReadUInt32BigEndian(data);
        // 7.4.8.6 measures a stripe from the previous end row, "or 0 in the case of the first end of stripe segment".
        if (end <= page.LastStripeEnd || end >= page.Height || end - Math.Max(page.LastStripeEnd, 0) > page.MaxStripe)
            throw Broken($"end of stripe segment {segment.Number} gives row {end} (7.4.8.6, 7.4.10)");
        if (page.LowestRow > end)
            throw Broken($"a region before end of stripe segment {segment.Number} reaches below row {end} (7.4.10)");
        page.LastStripeEnd = end;
    }

    private static byte[] InEmbeddedOrder(ReadOnlySpan<byte> file, List<Segment> segments)
    {
        var total = 0;
        foreach (var segment in segments)
            total += segment.HeaderLength + segment.DataLength;

        var embedded = new byte[total];
        var at = 0;
        foreach (var segment in segments)
        {
            file.Slice(segment.HeaderStart, segment.HeaderLength).CopyTo(embedded.AsSpan(at));
            at += segment.HeaderLength;
            file.Slice(segment.DataStart, segment.DataLength).CopyTo(embedded.AsSpan(at));
            at += segment.DataLength;
        }

        return embedded;
    }

    private static InvalidDataException Broken(string what)
        => new($"JBIG2: the file is not a T.88 Annex D file that can be loaded: {what}. Correct the file, or pass its " +
            "segments in the embedded form (T.88 D.3).");

    private static InvalidDataException Colour(string what)
        => new($"JBIG2: the file is not a T.88 Annex D file that can be loaded: {what}, and a 1-bit /DeviceGray " +
            "image cannot hold colour. Supply a bilevel file.");
}
