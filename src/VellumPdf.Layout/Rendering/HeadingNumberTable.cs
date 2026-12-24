// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>The number the walk gave one placement of a heading.</summary>
/// <param name="Renderer">The renderer the heading was placed with.</param>
/// <param name="Index">The position of the element in the order added.</param>
/// <param name="Number">The number without its suffix: <c>1.2</c>.</param>
/// <param name="Prefix">What is drawn before the heading's text: at level 0 the run's prefix, then the number,
/// suffix and title separator.</param>
/// <param name="TitleSeparator">The title separator of the run, which a reference writes before a title.</param>
internal sealed record HeadingNumber(HeadingRenderer Renderer, int Index, string Number, string Prefix, string TitleSeparator);

/// <summary>
/// The numbers of one save, assigned once, in element order, by the walk over the added elements
/// before any layout (so a measuring run never counts), and read by whatever needs a number
/// afterwards: the heading's own drawing, the outline, a cross-reference.
/// </summary>
/// <remarks>
/// A table is built for each save and nothing is written into the elements, so a second save
/// starts from the same state. <see cref="GeneratedContents"/> counts with a table of its own,
/// because the lines of a table of contents are built before this one is.
/// </remarks>
internal sealed class HeadingNumberTable(HeadingNumbering options)
{
    internal const int MaxRoman = 3999;

    // Each run keeps its own count, so one run goes on after headings of another. The run of the last
    // numbered level-0 heading is the one deeper headings and caption chapter parts read.
    private readonly Dictionary<HeadingNumbering, long[]> _runs = new(ReferenceEqualityComparer.Instance);
    private long[] _counts = new long[6];
    private readonly Dictionary<string, HeadingNumber?> _byAnchor = new(StringComparer.Ordinal);

    internal HeadingNumbering Options { get; } = options;

    /// <summary>The settings of the run the last numbered heading counted in.</summary>
    internal HeadingNumbering Current { get; private set; } = options;

    /// <summary>The numbers in document order, one for each numbered placement.</summary>
    internal List<HeadingNumber> Entries { get; } = [];

    /// <summary>
    /// Counts the heading at <paramref name="level"/>, 0 to 5, and returns the number: a part for
    /// each level up to it, a level no heading has reached since its parent as 0. A level-0 heading
    /// chooses the run, <paramref name="own"/> or else the document's; a deeper heading stays in it.
    /// </summary>
    /// <exception cref="InvalidOperationException">A Roman part would pass 3999.</exception>
    internal string Assign(int level, string where, HeadingNumbering? own)
    {
        if (level == 0) Select(own ?? Options);
        for (var k = level + 1; k < _counts.Length; k++) _counts[k] = 0;
        _counts[level] = _counts[level] == 0 ? Current.Start : _counts[level] + 1;
        return Join(level, where);
    }

    /// <summary>
    /// The number a heading at <paramref name="level"/>, 0 to 5, would show now, from the counts the
    /// headings counted so far left: a part for each level up to it, a level no heading has reached
    /// since its parent as 0. Counts nothing, so a caption can read the chapter it is in without
    /// moving the headings.
    /// </summary>
    /// <remarks>
    /// It does not throw. Every part above 0 was written, and so checked against 3999 when it is a
    /// Roman part, by the <see cref="Assign"/> that set it, and a part no heading has reached is 0.
    /// </remarks>
    internal string PrefixThrough(int level) => Join(level, "The chapter part of a caption number");

    private void Select(HeadingNumbering run)
    {
        if (ReferenceEquals(run, Current)) return;
        _runs[Current] = _counts;
        _counts = _runs.TryGetValue(run, out var counts) ? counts : new long[6];
        Current = run;
    }

    private string Join(int level, string where)
    {
        var text = new StringBuilder();
        for (var k = 0; k <= level; k++)
        {
            if (k > 0) text.Append(Current.Separator);
            if (_counts[k] == 0)
            {
                text.Append('0');
                continue;
            }

            var format = Current.FormatOf(k);
            if (format is NumberingFormat.UpperRoman or NumberingFormat.LowerRoman && _counts[k] > MaxRoman)
                throw new InvalidOperationException(
                    $"{where} would get {_counts[k].ToString(CultureInfo.InvariantCulture)} as the part of level " +
                    $"{k.ToString(CultureInfo.InvariantCulture)}, but a Roman numeral is written only up to " +
                    $"{MaxRoman.ToString(CultureInfo.InvariantCulture)}. Nothing has been laid out" +
                    // The settings of a heading's own run cannot be changed on this document.
                    (ReferenceEquals(Current, Options)
                        ? ", so the document can be saved once the level uses another format, or fewer headings, " +
                          "or a smaller Start."
                        : ". Build the document again with another format, a smaller Start or fewer headings in the run."));
            text.Append(Format(_counts[k], format));
        }

        return text.ToString();
    }

    /// <summary>What a heading draws before its text: at level 0 the run's prefix, then the number, the suffix
    /// and the title separator.</summary>
    internal string PrefixOf(string number, int level) =>
        (level == 0 ? Current.Prefix : "") + number + Current.Suffix + Current.TitleSeparator;

    /// <summary>Records the number of a placement, and the anchor of an unnumbered one as having none.</summary>
    internal void Add(HeadingNumber number, string? anchor)
    {
        Entries.Add(number);
        if (anchor is not null) _byAnchor[anchor] = number;
    }

    internal void AddUnnumbered(string? anchor)
    {
        if (anchor is not null) _byAnchor[anchor] = null;
    }

    /// <summary>Whether a heading holds the anchor; <paramref name="number"/> is null when it has none.</summary>
    internal bool TryGet(string anchor, out HeadingNumber? number) => _byAnchor.TryGetValue(anchor, out number);

    internal static string Format(long value, NumberingFormat format)
    {
        switch (format)
        {
            case NumberingFormat.UpperRoman:
            case NumberingFormat.LowerRoman:
                var roman = Roman(value);
                return format == NumberingFormat.LowerRoman ? roman.ToLowerInvariant() : roman;
            case NumberingFormat.UpperAlpha:
                return Alpha(value, 'A');
            case NumberingFormat.LowerAlpha:
                return Alpha(value, 'a');
            default:
                return value.ToString(CultureInfo.InvariantCulture);
        }
    }

    // Bijective base 26: 26 is Z, 27 is AA, 28 is AB, 52 is AZ, 53 is BA.
    private static string Alpha(long value, char first)
    {
        Span<char> buffer = stackalloc char[16];
        var at = buffer.Length;
        while (value > 0)
        {
            value--;
            buffer[--at] = (char)(first + (int)(value % 26));
            value /= 26;
        }

        return new string(buffer[at..]);
    }

    private static string Roman(long value)
    {
        ReadOnlySpan<int> values = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
        string[] symbols = ["M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I"];
        var text = new StringBuilder();
        for (var i = 0; i < values.Length; i++)
            while (value >= values[i])
            {
                text.Append(symbols[i]);
                value -= values[i];
            }

        return text.ToString();
    }
}
