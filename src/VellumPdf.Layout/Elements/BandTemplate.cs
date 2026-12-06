// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// The substitutions a band template knows, one per entry of <see cref="BandTokens"/>.
/// </summary>
internal enum BandToken
{
    /// <summary><c>{page}</c>: the number of the page the band is drawn on.</summary>
    Page = 0,

    /// <summary><c>{pages}</c>: the total page count.</summary>
    Pages = 1,

    /// <summary>
    /// <c>{chapter}</c>: the title of the chapter the page is in. Recognised only in a template
    /// compiled with the token on, which <see cref="RunningBand.ChapterToken"/> asks for.
    /// </summary>
    Chapter = 2,

    /// <summary>
    /// <c>{rangepages}</c>: the number of pages in the page-label range the page is in. Recognised
    /// only in a template compiled with the token on, which
    /// <see cref="RunningBand.RangePagesToken"/> asks for.
    /// </summary>
    RangePages = 3,
}

/// <summary>
/// The one table of tokens the save substitutes. A new token is a new <see cref="BandToken"/>
/// member, a row here, a value in <see cref="BandText.Reset"/> and a pass in
/// <c>RunningBand.Resolve</c>, which scans the template on its own. A token that a caller must ask
/// for, as it must for <c>{chapter}</c> and <c>{rangepages}</c>, also needs a test in
/// <see cref="BandTemplate.Compile"/>.
/// </summary>
internal static class BandTokens
{
    /// <summary>
    /// Token text, matched ordinally and case-sensitively. No entry may be a prefix of another, so
    /// that at most one entry matches at a given position: <c>{page}</c> is not a prefix of
    /// <c>{pages}</c> because its sixth character is a brace and the other's is <c>s</c>.
    /// </summary>
    private static readonly (string Text, BandToken Kind)[] Table =
    [
        ("{page}", BandToken.Page),
        ("{pages}", BandToken.Pages),
        ("{chapter}", BandToken.Chapter),
        ("{rangepages}", BandToken.RangePages),
    ];

    internal static int Count => Table.Length;

    internal static ReadOnlySpan<(string Text, BandToken Kind)> Entries => Table;

    /// <summary>
    /// Calls <paramref name="found"/> with the text of each brace token in <paramref name="text"/>
    /// that the band does not replace, left to right, one call per occurrence. A token is a brace,
    /// spaces, one or more ASCII letters, digits or underscores, spaces and a closing brace, so
    /// <c>{ page }</c> is one and <c>{a b}</c>, <c>{}</c> and JSON-like text are not. A token is
    /// known only when its text is exactly an entry of the table that the band has turned on.
    /// </summary>
    internal static void ForEachUnknown(string text, bool chapterToken, bool rangePagesToken, Action<string> found)
    {
        var pos = 0;
        while (true)
        {
            var open = text.IndexOf('{', pos);
            if (open < 0) return;

            var i = open + 1;
            while (i < text.Length && text[i] == ' ') i++;
            var nameStart = i;
            while (i < text.Length && IsNameChar(text[i])) i++;
            var named = i > nameStart;
            while (i < text.Length && text[i] == ' ') i++;
            if (!named || i >= text.Length || text[i] != '}')
            {
                pos = open + 1;
                continue;
            }

            var token = text.AsSpan(open, i + 1 - open);
            if (!IsKnown(token, chapterToken, rangePagesToken)) found(token.ToString());
            pos = i + 1;
        }
    }

    private static bool IsNameChar(char c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';

    private static bool IsKnown(ReadOnlySpan<char> token, bool chapterToken, bool rangePagesToken)
    {
        foreach (var (text, kind) in Table)
        {
            if (kind == BandToken.Chapter && !chapterToken) continue;
            if (kind == BandToken.RangePages && !rangePagesToken) continue;
            if (token.Equals(text, StringComparison.Ordinal)) return true;
        }

        return false;
    }
}

/// <summary>
/// A band template scanned once into literal runs and tokens, so that resolving it for a page needs
/// no pass over the template.
/// </summary>
/// <remarks>
/// One left-to-right scan gives the same text as replacing <c>{page}</c> and then <c>{pages}</c>
/// with ordinal comparison, which is what <see cref="RunningBand.Resolve"/> does. The two tokens
/// cannot overlap, because each holds one brace, at its start, and neither is a prefix of the
/// other. A replacement is made of digits and a minus sign, so it can neither create nor destroy an
/// occurrence of the other token, which is made of braces and letters. The one exception is a page
/// label (<see cref="BandText.Reset"/>), which a caller's prefix can make hold braces: it is copied
/// as given and never scanned, which is what a single scan does and what two replacements in turn
/// would not. Immutable once built, so one instance may serve every save and every thread.
/// </remarks>
internal sealed class BandTemplate
{
    internal readonly string Source;

    // A literal run is (start, length) into Source with kind -1; a token is its BandToken value.
    internal readonly int[] Starts;
    internal readonly int[] Lengths;
    internal readonly sbyte[] Kinds;

    /// <summary>Characters of <see cref="Source"/> outside every token.</summary>
    internal readonly int LiteralLength;

    /// <summary>How many times each <see cref="BandToken"/> occurs, indexed by its value.</summary>
    internal readonly int[] TokenCounts;

    private BandTemplate(string source, int[] starts, int[] lengths, sbyte[] kinds, int literalLength, int[] counts)
    {
        Source = source;
        Starts = starts;
        Lengths = lengths;
        Kinds = kinds;
        LiteralLength = literalLength;
        TokenCounts = counts;
    }

    /// <param name="template">The template text.</param>
    /// <param name="chapterToken">
    /// Whether <c>{chapter}</c> is a token. When false the text stays literal, as it always has, so
    /// a template that holds it is scanned exactly as before the token existed.
    /// </param>
    /// <param name="rangePagesToken">
    /// Whether <c>{rangepages}</c> is a token, with the same meaning for false as
    /// <paramref name="chapterToken"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="template"/> is <see langword="null"/>. <c>ParamName</c> is <c>template</c>,
    /// as for <see cref="RunningBand.Resolve"/>.
    /// </exception>
    internal static BandTemplate Compile(string template, bool chapterToken = false, bool rangePagesToken = false)
    {
        if (template is null) throw new ArgumentNullException("template", "The band's template is null.");

        var starts = new List<int>();
        var lengths = new List<int>();
        var kinds = new List<sbyte>();
        var counts = new int[BandTokens.Count];
        var literal = 0;
        var runStart = 0;
        var pos = 0;

        while (true)
        {
            var brace = template.IndexOf('{', pos);
            if (brace < 0) break;

            var matched = false;
            foreach (var (text, kind) in BandTokens.Entries)
            {
                if (kind == BandToken.Chapter && !chapterToken) continue;
                if (kind == BandToken.RangePages && !rangePagesToken) continue;
                if (!template.AsSpan(brace).StartsWith(text, StringComparison.Ordinal)) continue;

                if (brace > runStart)
                {
                    starts.Add(runStart);
                    lengths.Add(brace - runStart);
                    kinds.Add(-1);
                    literal += brace - runStart;
                }

                starts.Add(brace);
                lengths.Add(text.Length);
                kinds.Add((sbyte)kind);
                counts[(int)kind]++;
                pos = runStart = brace + text.Length;
                matched = true;
                break;
            }

            if (!matched) pos = brace + 1;
        }

        if (template.Length > runStart)
        {
            starts.Add(runStart);
            lengths.Add(template.Length - runStart);
            kinds.Add(-1);
            literal += template.Length - runStart;
        }

        return new BandTemplate(template, [.. starts], [.. lengths], [.. kinds], literal, counts);
    }
}

/// <summary>
/// One band's template resolved for one page, produced on demand: a caller that reads the first
/// <c>n</c> characters causes about <c>n</c> to be produced, whatever the template's length.
/// </summary>
/// <remarks>
/// One instance serves every page of a save: <see cref="Reset"/> points it at the next page and
/// keeps its buffer, so a page costs the characters read and nothing else. Not thread-safe.
/// </remarks>
internal sealed class BandText
{
    private readonly string[] _values = new string[BandTokens.Count];
    private char[] _buffer = new char[64];
    private int _produced;
    private int _segment;
    private int _offset;

    internal BandText(BandTemplate template) => Template = template;

    internal BandTemplate Template { get; }

    /// <summary>Length of the whole resolved text, computed without producing it.</summary>
    internal int Length { get; private set; }

    /// <summary>Characters produced for the current page so far.</summary>
    internal int Produced => _produced;

    /// <param name="pageNumber">The physical page number, 1-based.</param>
    /// <param name="totalPages">The total page count.</param>
    /// <param name="pageLabel">
    /// What <c>{page}</c> prints, or null for the decimal <paramref name="pageNumber"/>. The text is
    /// copied as it is and never scanned for a token.
    /// </param>
    /// <param name="chapter">
    /// What <c>{chapter}</c> prints, or null for no text. Copied as it is and never scanned for a
    /// token. The caller has already read its control white space as spaces; see
    /// <see cref="LayoutText.ControlSpacesToSpaces"/>.
    /// </param>
    /// <param name="rangePages">
    /// What <c>{rangepages}</c> prints: the page count of the page's range. Read only by a template
    /// compiled with that token on.
    /// </param>
    internal void Reset(
        int pageNumber, int totalPages, string? pageLabel = null, string? chapter = null, int rangePages = 0)
    {
        // The label is caller text, so a tab, a line break or a form feed in it is a space, as it
        // is in the template's own text; the replacement keeps the length, so what is measured is
        // what is drawn.
        _values[(int)BandToken.Page] = pageLabel is null
            ? pageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : LayoutText.ControlSpacesToSpaces(pageLabel);
        _values[(int)BandToken.Pages] = totalPages.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _values[(int)BandToken.Chapter] = chapter ?? "";
        _values[(int)BandToken.RangePages] = rangePages.ToString(System.Globalization.CultureInfo.InvariantCulture);

        long length = Template.LiteralLength;
        for (var k = 0; k < _values.Length; k++)
            length += (long)Template.TokenCounts[k] * _values[k].Length;
        // The literal text and the page and count values cannot overflow int: a template over
        // 1,073,741,823 characters throws OutOfMemoryException first and a token is at least 6
        // characters. A chapter title can: a long one repeated by many {chapter} tokens is a text
        // no band could draw, and no string could hold.
        if (length > int.MaxValue)
            throw new InvalidOperationException(
                "The band's text is too long: its template repeats {chapter} " +
                $"{Template.TokenCounts[(int)BandToken.Chapter]} times and the chapter title is " +
                $"{_values[(int)BandToken.Chapter].Length} characters long.");
        Length = (int)length;

        _produced = 0;
        _segment = 0;
        _offset = 0;
    }

    /// <summary>How many literal runs and tokens the template holds.</summary>
    internal int SegmentCount => Template.Kinds.Length;

    /// <summary>
    /// The kind (a <see cref="BandToken"/> value, or -1 for literal text) and the length in the
    /// resolved text of segment <paramref name="segment"/>. A token's length is its value's, which is
    /// what the last <see cref="Reset"/> set.
    /// </summary>
    internal (int Kind, int Length) SegmentAt(int segment)
    {
        var kind = Template.Kinds[segment];
        return (kind, kind < 0 ? Template.Lengths[segment] : _values[kind].Length);
    }

    internal char this[int index]
    {
        get
        {
            Produce(index + 1);
            return _buffer[index];
        }
    }

    /// <summary>The <paramref name="length"/> characters from <paramref name="start"/>.</summary>
    internal string Slice(int start, int length)
    {
        Produce(start + length);
        return new string(_buffer, start, length);
    }

    /// <summary>The first <paramref name="length"/> characters.</summary>
    internal string Prefix(int length) => Slice(0, length);

    // Extends the buffer to hold `count` characters, or the whole text when that is shorter.
    private void Produce(int count)
    {
        if (count > Length) count = Length;
        if (_produced >= count) return;

        if (_buffer.Length < count) Array.Resize(ref _buffer, Math.Max(count, _buffer.Length * 2));

        var template = Template;
        while (_produced < count)
        {
            // A token's run in the template is its text; its run in the output is the value.
            var kind = template.Kinds[_segment];
            var runLength = kind < 0 ? template.Lengths[_segment] : _values[kind].Length;
            var take = Math.Min(runLength - _offset, count - _produced);

            if (kind < 0)
            {
                template.Source.CopyTo(template.Starts[_segment] + _offset, _buffer, _produced, take);

                // A band draws one line, so a tab, a line break or a form feed in the template is a
                // space: left as written it would reach the font as a control character.
                for (var i = _produced; i < _produced + take; i++)
                    if (LayoutText.IsControlSpace(_buffer[i])) _buffer[i] = ' ';
            }
            else
                _values[kind].CopyTo(_offset, _buffer, _produced, take);

            _produced += take;
            _offset += take;
            if (_offset == runLength)
            {
                _segment++;
                _offset = 0;
            }
        }
    }
}
