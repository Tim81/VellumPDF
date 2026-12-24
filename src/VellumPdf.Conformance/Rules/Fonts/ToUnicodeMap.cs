// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;
using VellumPdf.Reader;

namespace VellumPdf.Conformance.Rules.Fonts;

/// <summary>
/// The codes a <c>/ToUnicode</c> CMap maps (ISO 32000-1, 9.10.3): its <c>bfchar</c> and
/// <c>bfrange</c> entries. A range is kept as a range, and where entries overlap the later one holds.
/// </summary>
internal sealed class ToUnicodeMap
{
    // Not overlapping, in the order of their first codes.
    private readonly List<(long Low, long High, Entry Entry)> _segments;

    private ToUnicodeMap(List<(long, long, Entry)> segments, bool readInFull)
    {
        _segments = segments;
        ReadInFull = readInFull;
    }

    /// <summary>
    /// False where the CMap holds something that was not read, so that a code without an entry here
    /// may have one in the file.
    /// </summary>
    public bool ReadInFull { get; }

    /// <summary>Whether <paramref name="code"/> has an entry.</summary>
    public bool Maps(long code) => Find(code) is not null;

    /// <summary>
    /// The first UTF-16 code unit of the value of <paramref name="code"/> that no ToUnicode value may
    /// hold (<see cref="ToUnicodeValues.IsForbidden"/>), or <see langword="null"/>.
    /// </summary>
    public int? ForbiddenValue(long code)
    {
        if (Find(code) is not { } entry)
            return null;
        if (entry.Forbidden is { } fixedUnit)
            return fixedUnit;
        if (entry.Units.Length == 0)
            return null;

        // In a range, the last unit counts up from the first code.
        var last = entry.Units[^1] + (code - entry.Low);
        return last <= int.MaxValue && ToUnicodeValues.IsForbidden((int)last) ? (int)last : null;
    }

    /// <summary>
    /// Reads <paramref name="bytes"/>. Where <paramref name="sourceDigits"/> is given, only entries
    /// whose source codes are written with that many hex digits are kept.
    /// </summary>
    public static ToUnicodeMap Parse(byte[] bytes, int? sourceDigits = null)
    {
        var entries = new List<Entry>();
        var readInFull = true;
        try
        {
            var lexer = new PdfLexer(bytes);
            while (true)
            {
                var token = lexer.NextToken();
                if (token.Kind == TokenKind.EndOfInput)
                    break;
                if (token.Kind != TokenKind.Keyword)
                    continue;

                if (Is(token, "beginbfchar"u8))
                    readInFull &= ReadChars(lexer, entries, sourceDigits);
                else if (Is(token, "beginbfrange"u8))
                    readInFull &= ReadRanges(lexer, entries, sourceDigits);
                else if (Is(token, "usecmap"u8))
                    readInFull = false;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            readInFull = false; // what was read before the fault still counts
        }

        return new ToUnicodeMap(Flatten(entries), readInFull);
    }

    private static bool Is(Token token, ReadOnlySpan<byte> keyword) => token.Raw.Span.SequenceEqual(keyword);

    private static bool ReadChars(PdfLexer lexer, List<Entry> entries, int? sourceDigits)
    {
        while (true)
        {
            var source = lexer.NextToken();
            if (source.Kind == TokenKind.Keyword)
                return Is(source, "endbfchar"u8);
            if (source.Kind != TokenKind.HexString || !TryReadCode(source, out var code, out var digits))
                return false;

            var destination = lexer.NextToken();
            if (destination.Kind is not (TokenKind.HexString or TokenKind.Name))
                return false;
            if (sourceDigits is null || digits == sourceDigits)
                entries.Add(new Entry(code, code, Units(destination)));
        }
    }

    private static bool ReadRanges(PdfLexer lexer, List<Entry> entries, int? sourceDigits)
    {
        while (true)
        {
            var first = lexer.NextToken();
            if (first.Kind == TokenKind.Keyword)
                return Is(first, "endbfrange"u8);
            if (first.Kind != TokenKind.HexString || !TryReadCode(first, out var low, out var lowDigits))
                return false;
            var second = lexer.NextToken();
            if (second.Kind != TokenKind.HexString || !TryReadCode(second, out var high, out var highDigits))
                return false;

            var kept = sourceDigits is null || (lowDigits == sourceDigits && highDigits == sourceDigits);
            var destination = lexer.NextToken();
            if (destination.Kind == TokenKind.HexString)
            {
                if (kept && low <= high)
                    entries.Add(new Entry(low, high, Units(destination)));
                continue;
            }

            if (destination.Kind != TokenKind.ArrayBegin)
                return false;
            for (var code = low; ; code++)
            {
                var item = lexer.NextToken();
                if (item.Kind == TokenKind.ArrayEnd)
                    break;
                if (item.Kind is not (TokenKind.HexString or TokenKind.Name))
                    return false;
                if (kept && code <= high)
                    entries.Add(new Entry(code, code, Units(item)));
            }
        }
    }

    // A source code of one to four bytes.
    private static bool TryReadCode(Token token, out long code, out int digits)
    {
        code = 0;
        digits = 0;
        foreach (var b in token.Raw.Span)
        {
            var value = HexValue(b);
            if (value < 0)
                continue;
            if (++digits > 8)
                return false;
            code = (code << 4) | (uint)value;
        }

        return digits >= 2 && digits % 2 == 0;
    }

    // The UTF-16 code units of a destination. A glyph name, and a string that is no whole number of
    // units, give none: the code is mapped, and no value is read.
    private static char[] Units(Token token)
    {
        if (token.Kind != TokenKind.HexString)
            return [];

        var units = new List<char>();
        int unit = 0, digits = 0;
        foreach (var b in token.Raw.Span)
        {
            var value = HexValue(b);
            if (value < 0)
                continue;
            unit = ((unit << 4) | value) & 0xFFFF;
            if (++digits % 4 == 0)
                units.Add((char)unit);
        }

        return digits % 4 == 0 ? [.. units] : [];
    }

    private static int HexValue(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => -1,
    };

    // Cuts the entries, which may overlap, into segments that do not, each with the latest entry
    // that covers it.
    private static List<(long, long, Entry)> Flatten(List<Entry> entries)
    {
        var order = Enumerable.Range(0, entries.Count).OrderBy(i => entries[i].Low).ToArray();
        var open = new PriorityQueue<int, int>(); // the latest entry first
        var segments = new List<(long, long, Entry)>();
        long code = 0;
        var next = 0;
        while (next < order.Length || open.Count > 0)
        {
            if (open.Count == 0)
                code = Math.Max(code, entries[order[next]].Low);
            while (next < order.Length && entries[order[next]].Low <= code)
            {
                open.Enqueue(order[next], -order[next]);
                next++;
            }

            while (open.Count > 0 && entries[open.Peek()].High < code)
                open.Dequeue();
            if (open.Count == 0)
                continue;

            var entry = entries[open.Peek()];
            var end = next < order.Length ? Math.Min(entry.High, entries[order[next]].Low - 1) : entry.High;
            segments.Add((code, end, entry));
            code = end + 1;
        }

        return segments;
    }

    private Entry? Find(long code)
    {
        int low = 0, high = _segments.Count - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            var (first, last, entry) = _segments[middle];
            if (code < first)
                high = middle - 1;
            else if (code > last)
                low = middle + 1;
            else
                return entry;
        }

        return null;
    }

    private sealed class Entry(long low, long high, char[] units)
    {
        public long Low { get; } = low;

        public long High { get; } = high;

        public char[] Units { get; } = units;

        // The first forbidden unit before the last one, looked for once.
        public int? Forbidden { get; } = FirstForbidden(units);

        private static int? FirstForbidden(char[] units)
        {
            for (var i = 0; i < units.Length - 1; i++)
            {
                if (ToUnicodeValues.IsForbidden(units[i]))
                    return units[i];
            }

            return null;
        }
    }
}
