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
/// <remarks>A map is read up to 1,048,576 entries, and one with more is not read in full.</remarks>
internal sealed class ToUnicodeMap
{
    private const int MaxEntries = 1 << 20;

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
        var (units, offset) = (entry.Value, key - entry.Low);
        if (offset > 0 && units.AfterHighSurrogate && units.Last + offset is not (>= 0xDC00 and <= 0xDFFF))
            return null;
        if (units.Forbidden is { } fixedUnit)
            return fixedUnit;
        if (units.Last < 0)
            return null;

        // In a range, the last unit counts up from the first code.
        var last = units.Last + offset;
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
        while (entries.Count < MaxEntries && tokens.Next() is { Kind: not TokenKind.EndOfInput } token)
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

        readInFull &= !tokens.Skipped && entries.Count < MaxEntries;
        return new ToUnicodeMap(Flatten(entries), readInFull, basedOnAnother);
    }

    private static bool Is(Token token, ReadOnlySpan<byte> keyword) => token.Raw.Span.SequenceEqual(keyword);

    // True where the section ends with its end operator. Another keyword is handed back.
    private static bool ReadChars(Tokens tokens, List<Entry> entries)
    {
        while (entries.Count < MaxEntries)
        {
            var source = tokens.Next();
            if (source.Kind == TokenKind.Keyword)
                return Ends(tokens, source, "endbfchar"u8);
            if (source.Kind != TokenKind.HexString || !TryReadCode(source, out var code, out var length))
                return false;

            var destination = tokens.Next();
            if (destination.Kind is not (TokenKind.HexString or TokenKind.Name))
                return HandBack(tokens, destination);
            var key = Key(length, code);
            entries.Add(new Entry(key, key, Read(destination)));
        }

        return false;
    }

    private static bool ReadRanges(Tokens tokens, List<Entry> entries)
    {
        while (entries.Count < MaxEntries)
        {
            var first = tokens.Next();
            if (first.Kind == TokenKind.Keyword)
                return Ends(tokens, first, "endbfrange"u8);
            if (first.Kind != TokenKind.HexString || !TryReadCode(first, out var low, out var length))
                return false;
            var second = tokens.Next();
            if (second.Kind != TokenKind.HexString || !TryReadCode(second, out var high, out _))
                return HandBack(tokens, second);

            // Both ends take the length of the first.
            var (from, to) = (Key(length, low), Key(length, high));
            var destination = tokens.Next();
            if (destination.Kind == TokenKind.HexString)
            {
                if (from <= to)
                    entries.Add(new Entry(from, to, Read(destination)));
                continue;
            }

            if (destination.Kind != TokenKind.ArrayBegin)
                return HandBack(tokens, destination);
            for (var code = from; entries.Count < MaxEntries; code++)
            {
                var item = tokens.Next();
                if (item.Kind == TokenKind.ArrayEnd)
                    break;
                if (item.Kind is not (TokenKind.HexString or TokenKind.Name))
                    return HandBack(tokens, item);
                if (code <= to)
                    entries.Add(new Entry(code, code, Read(item)));
            }
        }

        return false;
    }

    private static bool Ends(Tokens tokens, Token keyword, ReadOnlySpan<byte> end)
    {
        if (Is(keyword, end))
            return true;
        tokens.HandBack(keyword);
        return false;
    }

    private static bool HandBack(Tokens tokens, Token token)
    {
        if (token.Kind == TokenKind.Keyword)
            tokens.HandBack(token);
        return false;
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

    // What is asked of the UTF-16 code units of a destination. A glyph name, and a string that is no
    // whole number of units, give none: the code is mapped, and no value is read.
    private static Value Read(Token token)
    {
        if (token.Kind != TokenKind.HexString)
            return Value.None;

        int unit = 0, digits = 0, last = -1;
        int? forbidden = null;
        var afterHigh = false;
        foreach (var b in token.Raw.Span)
        {
            var value = HexValue(b);
            if (value < 0)
                continue;
            unit = ((unit << 4) | value) & 0xFFFF;
            if (++digits % 4 != 0)
                continue;

            // The unit before this one is now known not to be the last.
            if (last >= 0)
            {
                if (forbidden is null && ToUnicodeValues.IsForbidden(last))
                    forbidden = last;
                afterHigh = char.IsHighSurrogate((char)last);
            }

            last = unit;
        }

        return digits % 4 == 0 ? new Value(forbidden, last, afterHigh) : Value.None;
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
    private sealed class Tokens
    {
        private readonly byte[] _bytes;
        private PdfLexer _lexer = null!;
        private int _start; // where the data of the lexer begins
        private int _end; // and where it ends
        private long _passed;
        private bool _bySections;
        private Token? _held;

        public Tokens(byte[] bytes)
        {
            _bytes = bytes;
            Restart(0, bytes.Length);
        }

        public bool Skipped { get; private set; }

        public void HandBack(Token token) => _held = token;

        public Token Next()
        {
            if (_held is { } held)
            {
                _held = null;
                return held;
            }

            while (true)
            {
                _lexer.SkipWhitespaceAndComments();
                var at = _start + _lexer.Position;
                if (at < _end && _bytes[at] == (byte)')')
                {
                    Skipped = true;
                    Restart(at + 1, _end);
                    continue;
                }

                try
                {
                    var token = _lexer.NextToken();
                    if (token.Kind != TokenKind.EndOfInput || !_bySections || !NextSection(at))
                        return token;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Skipped = true;
                    if (!_bySections)
                    {
                        _passed += _start + _lexer.Position - at;
                        if (_passed <= 4L * _bytes.Length)
                        {
                            Restart(at + 1, _end);
                            continue;
                        }

                        // From here on the data is read from one beginbfchar or beginbfrange to the next.
                        _bySections = true;
                    }

                    if (!NextSection(at + 1))
                        Restart(_bytes.Length, _bytes.Length);
                }
            }
        }

        private void Restart(int start, int end)
        {
            (_start, _end) = (start, end);
            _lexer = new PdfLexer(_bytes.AsMemory(start, end - start), contentStreamMode: true);
        }

        private bool NextSection(int from)
        {
            var start = Find(from);
            if (start < 0)
                return false;

            var next = Find(start + 1);
            Restart(start, next < 0 ? _bytes.Length : next);
            return true;
        }

        // Where the next beginbfchar or beginbfrange starts, or -1.
        private int Find(int from)
        {
            while (from < _bytes.Length)
            {
                var found = _bytes.AsSpan(from).IndexOf("beginbf"u8);
                if (found < 0)
                    break;

                var at = from + found;
                var rest = _bytes.AsSpan(at + "beginbf".Length);
                if (rest.StartsWith("char"u8) || rest.StartsWith("range"u8))
                    return at;
                from = at + 1;
            }

            return -1;
        }
    }

    // The first forbidden unit before the last one, the last unit or -1, and whether the unit before
    // the last is a high surrogate.
    private readonly record struct Value(int? Forbidden, int Last, bool AfterHighSurrogate)
    {
        public static Value None { get; } = new(null, -1, false);
    }

    private sealed class Entry(long low, long high, Value value)
    {
        public long Low { get; } = low;

        public long High { get; } = high;

        public Value Value { get; } = value;
    }
}
