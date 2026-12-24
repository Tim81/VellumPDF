// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;
using VellumPdf.Reader;

namespace VellumPdf.Conformance.Rules.Fonts;

/// <summary>
/// The codes a <c>/ToUnicode</c> CMap maps (ISO 32000-1, 9.10.3): its <c>bfchar</c> and
/// <c>bfrange</c> entries. A range is kept as a range, and where entries overlap the later one holds.
/// A code is told by its length in bytes and its value (<see cref="Key"/>).
/// </summary>
internal sealed class ToUnicodeMap
{
    // Not overlapping, in the order of their first codes.
    private readonly List<(long Low, long High, Entry Entry)> _segments;

    private ToUnicodeMap(List<(long, long, Entry)> segments, bool readInFull, bool basedOnAnother)
    {
        _segments = segments;
        ReadInFull = readInFull && !basedOnAnother;
        BasedOnAnother = basedOnAnother;
    }

    /// <summary>The map of a stream that does not decode: no entries, and not read in full.</summary>
    public static ToUnicodeMap Unread { get; } = new([], readInFull: false, basedOnAnother: false);

    /// <summary>The key of the code of <paramref name="length"/> bytes with this value.</summary>
    public static long Key(int length, long code) => ((long)length << 32) | (uint)code;

    /// <summary>
    /// False where the CMap holds something that was not read, so that a code without an entry here
    /// may have one in the file.
    /// </summary>
    public bool ReadInFull { get; }

    /// <summary>
    /// Whether the CMap is based on another one, by <c>/UseCMap</c> or <c>usecmap</c>, so that a code
    /// without an entry here may be mapped there (ISO 32000-1, 9.10.3).
    /// </summary>
    public bool BasedOnAnother { get; }

    /// <summary>
    /// Whether the code of <paramref name="key"/> has an entry. An entry that writes the same value
    /// with another number of bytes counts.
    /// </summary>
    public bool Maps(long key)
    {
        if (Find(key) is not null)
            return true;
        for (var length = 1; length <= 4; length++)
        {
            if (Find(Key(length, key)) is not null)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The first UTF-16 code unit of the value of the code of <paramref name="key"/> that no ToUnicode
    /// value may hold (<see cref="ToUnicodeValues.IsForbidden"/>), or <see langword="null"/>. A range
    /// that counts out of the low surrogates gives no value.
    /// </summary>
    public int? ForbiddenValue(long key)
    {
        if (Find(key) is not { } entry)
            return null;
        var offset = key - entry.Low;
        if (offset > 0 && entry.Units.Length > 1 && char.IsHighSurrogate(entry.Units[^2])
            && entry.Units[^1] + offset is not (>= 0xDC00 and <= 0xDFFF))
            return null;
        if (entry.Forbidden is { } fixedUnit)
            return fixedUnit;
        if (entry.Units.Length == 0)
            return null;

        // In a range, the last unit counts up from the first code.
        var last = entry.Units[^1] + offset;
        return last <= int.MaxValue && ToUnicodeValues.IsForbidden((int)last) ? (int)last : null;
    }

    /// <summary>
    /// Reads <paramref name="bytes"/>. <paramref name="hasUseCMap"/> says that the stream dictionary
    /// has <c>/UseCMap</c>. A token that is no PostScript the reader knows is skipped, and the map is
    /// then not read in full.
    /// </summary>
    public static ToUnicodeMap Parse(byte[] bytes, bool hasUseCMap = false)
    {
        var entries = new List<Entry>();
        var readInFull = true;
        var basedOnAnother = hasUseCMap;
        var tokens = new Tokens(bytes);
        while (tokens.Next() is { Kind: not TokenKind.EndOfInput } token)
        {
            if (token.Kind != TokenKind.Keyword)
                continue;

            if (Is(token, "beginbfchar"u8))
                readInFull &= ReadChars(tokens, entries);
            else if (Is(token, "beginbfrange"u8))
                readInFull &= ReadRanges(tokens, entries);
            else if (Is(token, "usecmap"u8))
                basedOnAnother = true;
        }

        return new ToUnicodeMap(Flatten(entries), readInFull && !tokens.Skipped, basedOnAnother);
    }

    private static bool Is(Token token, ReadOnlySpan<byte> keyword) => token.Raw.Span.SequenceEqual(keyword);

    private static bool ReadChars(Tokens tokens, List<Entry> entries)
    {
        while (true)
        {
            var source = tokens.Next();
            if (source.Kind == TokenKind.Keyword)
                return Is(source, "endbfchar"u8);
            if (source.Kind != TokenKind.HexString || !TryReadCode(source, out var code, out var length))
                return false;

            var destination = tokens.Next();
            if (destination.Kind is not (TokenKind.HexString or TokenKind.Name))
                return false;
            var key = Key(length, code);
            entries.Add(new Entry(key, key, Units(destination)));
        }
    }

    private static bool ReadRanges(Tokens tokens, List<Entry> entries)
    {
        while (true)
        {
            var first = tokens.Next();
            if (first.Kind == TokenKind.Keyword)
                return Is(first, "endbfrange"u8);
            if (first.Kind != TokenKind.HexString || !TryReadCode(first, out var low, out var length))
                return false;
            var second = tokens.Next();
            if (second.Kind != TokenKind.HexString || !TryReadCode(second, out var high, out _))
                return false;

            // Both ends take the length of the first.
            var (from, to) = (Key(length, low), Key(length, high));
            var destination = tokens.Next();
            if (destination.Kind == TokenKind.HexString)
            {
                if (from <= to)
                    entries.Add(new Entry(from, to, Units(destination)));
                continue;
            }

            if (destination.Kind != TokenKind.ArrayBegin)
                return false;
            for (var code = from; ; code++)
            {
                var item = tokens.Next();
                if (item.Kind == TokenKind.ArrayEnd)
                    break;
                if (item.Kind is not (TokenKind.HexString or TokenKind.Name))
                    return false;
                if (code <= to)
                    entries.Add(new Entry(code, code, Units(item)));
            }
        }
    }

    // A source code of one to four bytes.
    private static bool TryReadCode(Token token, out long code, out int length)
    {
        code = 0;
        length = 0;
        var digits = 0;
        foreach (var b in token.Raw.Span)
        {
            var value = HexValue(b);
            if (value < 0)
                continue;
            if (++digits > 8)
                return false;
            code = (code << 4) | (uint)value;
        }

        length = digits / 2;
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

    // The tokens of a CMap. Where the lexer throws, reading goes on one byte further.
    private sealed class Tokens(byte[] bytes)
    {
        private PdfLexer _lexer = new(bytes, contentStreamMode: true);
        private int _start; // where the data of the lexer begins
        private long _passed;

        public bool Skipped { get; private set; }

        public Token Next()
        {
            while (true)
            {
                _lexer.SkipWhitespaceAndComments();
                var at = _start + _lexer.Position;
                try
                {
                    return _lexer.NextToken();
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Skipped = true;
                    _passed += _start + _lexer.Position - at;

                    _start = _passed > 4L * bytes.Length ? bytes.Length : at + 1;
                    _lexer = new PdfLexer(bytes.AsMemory(_start), contentStreamMode: true);
                }
            }
        }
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
