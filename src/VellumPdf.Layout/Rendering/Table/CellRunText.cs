// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>A stretch of one drawn line of a cell that is shown in one style.</summary>
internal readonly record struct CellFragment(string Text, TextStyle Style, int Segment);

/// <summary>
/// The lines a run cell wraps into. Each entry of the list is the text of the line, which is what
/// the string cell's wrap returns, so the code that counts, cuts and slices lines reads it as it
/// reads that list; <see cref="Fragments"/> holds, for the same index, the stretches of the line
/// and their styles.
/// </summary>
internal sealed class CellRunLines : List<string>
{
    /// <summary>The stretches of each line, in drawing order, parallel to the list.</summary>
    internal List<CellFragment[]> Fragments { get; } = [];

    /// <summary>The range of the cell's wrapped text each line holds, parallel to the list.</summary>
    internal List<(int Start, int End)>? Ranges { get; set; }

    /// <summary>True when the line ends inside a word, which goes on in the next line.</summary>
    internal bool CutAfter(int line) =>
        Ranges is { } ranges && line + 1 < ranges.Count && ranges[line].End == ranges[line + 1].Start;

    /// <summary>
    /// True when the cell these lines were wrapped from has a run with ActualText or a label with
    /// a language of its own, so that the draw needs <see cref="ActualTextSpans"/>.
    /// </summary>
    internal bool Replaces { get; init; }

    private Dictionary<RunReplacement, ShownLines>? _replacements;

    /// <summary>Where the lines of one wrap show a replaced run.</summary>
    internal readonly record struct ShownLines(int First, int Last);

    /// <summary>
    /// For each replacement the first and the last line that show it. Read once for a wrap and kept
    /// with its lines, not with the cell, which two documents may draw at once.
    /// </summary>
    internal ShownLines Shown(RunReplacement replacement)
    {
        if (_replacements is null)
        {
            _replacements = [];
            for (var line = 0; line < Fragments.Count; line++)
            {
                var fragments = Fragments[line];
                for (var f = 0; f < fragments.Length; f++)
                {
                    if (fragments[f].Style.Replacement is not { } by) continue;
                    if (!_replacements.TryGetValue(by, out var seen)) seen = new(line, line);
                    _replacements[by] = fragments[f].Text.Length > 0 ? new(seen.First, line) : seen;
                }
            }
        }

        return _replacements[replacement];
    }

    internal void AddLine(CellFragment[] fragments)
    {
        Add(fragments.Length switch
        {
            0 => string.Empty,
            1 => fragments[0].Text,
            _ => string.Concat(fragments.Select(f => f.Text)),
        });
        Fragments.Add(fragments);
    }
}

/// <summary>
/// The text of a cell built from runs, wrapped the way <c>TableRenderer.WordWrapLines</c> wraps a
/// string: the same hard lines, the same break points, the same hard break of a word wider than
/// the line, so that a run cell whose runs share one style wraps exactly as the string cell of
/// the same text.
/// </summary>
/// <remarks>
/// The runs are joined into one string. A word is whatever lies between two spaces of that string,
/// so a run boundary inside a word draws no space and the word is measured in pieces, each in the
/// style of the run holding it. A space is measured in the style of the run that holds it. Adjacent
/// runs that share one style instance are one piece, which makes a cell of such runs the same cell
/// as one run of the joined text, kerning across the boundary included.
/// Every line of the cell is as tall as the tallest leading of the cell's runs and sits on a
/// baseline that follows the largest font size, so a row is cut between lines as a string cell is.
/// </remarks>
internal sealed class CellRunText
{
    private readonly TextStyle[] _styles;
    private readonly int[] _starts;
    private readonly double[] _spaceWidths;
    private string? _spaced;

    // The anchored runs and where each starts in Text, for a cell that holds any; a run with no
    // text starts where the text so far ends. Null for a cell with none, so it costs nothing.
    private readonly List<(TextRun Run, int Offset)>? _anchored;

    // True when a run is a label with a title, whose language the draw can have to declare.
    private readonly bool _labelled;

    internal CellRunText(IReadOnlyList<TextRun> runs)
    {
        var text = new StringBuilder();
        var styles = new List<TextStyle>();
        var starts = new List<int>();
        foreach (var run in runs)
        {
            if (run.Anchor is not null) (_anchored ??= []).Add((run, text.Length));
            if (run.Text.Length == 0) continue;
            var style = run.Style;
            _labelled |= style.LabelLanguage is not null;
            if (run.ActualText is { } replacement)
            {
                style = style.WithReplacement(replacement);
                Replaces = true;
            }

            if (styles.Count == 0 || !ReferenceEquals(styles[^1], style))
            {
                starts.Add(text.Length);
                styles.Add(style);
            }
            text.Append(run.Text);
        }

        Text = text.ToString();
        _styles = [.. styles];
        _starts = [.. starts];
        _spaceWidths = new double[_styles.Length];
        Array.Fill(_spaceWidths, double.NaN);

        // A cell with no text reads the style the string cell of that text reads, so these are
        // set only for a cell that holds some.
        Relevant = _styles;
        if (HasText)
        {
            FirstStyle = _styles[0];
            Leading = _styles.Max(s => s.EffectiveLeading);
            FontSize = _styles.Max(s => s.FontSize);
        }
    }

    /// <summary>
    /// True when some run holds text. A cell with none is the string cell of the empty string: its
    /// style is the cell's, and the styles of its runs are not read.
    /// </summary>
    internal bool HasText => _styles.Length > 0;

    /// <summary>True when a run with text has <see cref="TextRun.ActualText"/>.</summary>
    internal bool Replaces { get; }

    /// <summary>The text of every run, joined.</summary>
    internal string Text { get; }

    /// <summary>The styles of the runs that hold text.</summary>
    internal IReadOnlyList<TextStyle> Relevant { get; }

    /// <summary>
    /// The style the first stretch of text is drawn in, for the first font and colour; null when
    /// no run holds text.
    /// </summary>
    internal TextStyle? FirstStyle { get; }

    /// <summary>The height of every line of the cell; not read when no run holds text.</summary>
    internal double Leading { get; }

    /// <summary>The font size that places the first baseline below the top of the cell.</summary>
    internal double FontSize { get; }

    /// <summary>
    /// The number of lines <see cref="Lines"/> returns, without building them, and the widths over
    /// which that number holds: the wrap takes the same path at every width in
    /// [<paramref name="from"/>, <paramref name="below"/>), because each comparison it makes is of
    /// a width that does not depend on the line width against the line width, and the two bounds
    /// are the largest such width that fitted and the smallest that did not. This is the interval
    /// <c>TableRenderer.CountLines</c> finds for a string.
    /// </summary>
    internal int CountLines(double maxWidth, bool honourBreaks, out double from, out double below, bool atPlaces = false)
    {
        from = double.NegativeInfinity;
        below = double.PositiveInfinity;
        var d = Derived(honourBreaks);
        return Wrap(d, HardLines(honourBreaks), maxWidth, ref from, ref below, atPlaces).Count;
    }

    /// <summary>The number of lines <see cref="Lines"/> returns, without building them.</summary>
    internal int CountLines(double maxWidth, bool honourBreaks, bool atPlaces = false) =>
        CountLines(maxWidth, honourBreaks, out _, out _, atPlaces);

    /// <summary>The lines the text is drawn in, each with its stretches.</summary>
    internal CellRunLines Lines(double maxWidth, bool honourBreaks, bool atPlaces = false)
    {
        var d = Derived(honourBreaks);
        var from = double.NegativeInfinity;
        var below = double.PositiveInfinity;
        var ranges = Wrap(d, HardLines(honourBreaks), maxWidth, ref from, ref below, atPlaces);
        var lines = new CellRunLines { Replaces = Replaces || _labelled };
        foreach (var (start, end) in ranges)
            lines.AddLine(Fragments(d, start, end, removeControlSpaces: !honourBreaks));
        lines.Ranges = ranges;
        return lines;
    }

    /// <summary>
    /// The link each stretch of runs belongs to, by <see cref="CellFragment.Segment"/>, or null when
    /// no run links. One link is consecutive linked text with one target, read as in
    /// <c>ParagraphRenderer.DescribeLinks</c>: white space and text of no width between two parts
    /// of it stay inside it. Linked text that is only spaces is no link.
    /// </summary>
    internal LinkSpan?[]? Links(bool honourBreaks)
    {
        LinkSpan?[]? links = null;
        var open = (Link: (LinkSpan?)null, First: 0, Last: 0);
        for (var seg = 0; seg < _styles.Length; seg++)
        {
            var style = _styles[seg];
            if (ParagraphRenderer.IsLinked(style))
            {
                if (open.Link is null || !open.Link.HasTargetOf(style))
                {
                    Close();
                    open = (new LinkSpan(style.LinkUri, style.LinkAnchor), seg, seg);
                }

                open.Last = seg;
            }
            else if (open.Link is not null && SegmentText(seg) is var text && !string.IsNullOrWhiteSpace(text)
                && HasWidth(style, text))
            {
                Close();
            }
        }

        Close();
        return links;

        void Close()
        {
            if (open.Link is not { } link) return;
            open.Link = null;
            var end = open.Last + 1 < _starts.Length ? _starts[open.Last + 1] : Text.Length;
            var text = Text[_starts[open.First]..end];
            if (!honourBreaks) text = LayoutText.RemoveControlSpaces(text);
            if (text.All(LayoutText.IsWordSeparator)) return;

            if (Replaces) text = AsRead(open.First, open.Last, honourBreaks);
            link.Contents = LinkDescription.Of(text, link.Target);
            // Only linked text counts, as for a paragraph's link.
            for (var seg = open.First; seg <= open.Last; seg++)
                if (ParagraphRenderer.IsLinked(_styles[seg]))
                    link.Read(_styles[seg], SegmentText(seg));
            links ??= new LinkSpan?[_styles.Length];
            Array.Fill(links, link, open.First, open.Last - open.First + 1);
        }
    }

    // Measured without registering: this is the text as written, which the wrap did not measure, so a
    // break or a tab in it would otherwise add a glyph to the subset that nothing draws.
    private static bool HasWidth(TextStyle style, string text)
    {
        var before = FontReference.MeasuringWithoutRegistering;
        FontReference.MeasuringWithoutRegistering = true;
        try
        {
            return style.MeasureString(text) > 0;
        }
        finally
        {
            FontReference.MeasuringWithoutRegistering = before;
        }
    }

    // The text of the runs first..last as a paragraph's link reads it, replacements included.
    private string AsRead(int first, int last, bool honourBreaks)
    {
        var runs = new TextRun[last - first + 1];
        for (var seg = first; seg <= last; seg++)
        {
            var text = SegmentText(seg);
            runs[seg - first] = new TextRun(honourBreaks ? text : LayoutText.RemoveControlSpaces(text), _styles[seg]);
        }

        return ParagraphRenderer.AsDescribed(runs);
    }

    private string SegmentText(int seg) =>
        Text[_starts[seg]..(seg + 1 < _starts.Length ? _starts[seg + 1] : Text.Length)];

    /// <summary>True when a run of the cell holds an anchor.</summary>
    internal bool HasAnchors => _anchored is not null;

    /// <summary>
    /// The line of <paramref name="lines"/> each anchored run's first word character is on. A word
    /// character is one that <see cref="LayoutText.IsWordSeparator"/> is false for, which is the
    /// paragraph's reading, so a marker of an em space lands on the same word in a cell as in a
    /// paragraph even though the cell's wrap splits words at U+0020 only. A run with none of its
    /// own, or none after it in the cell, is on the cell's last line.
    /// </summary>
    internal List<(TextRun Run, string Name, int Line)> AnchorLines(CellRunLines lines, bool honourBreaks)
    {
        var found = new List<(TextRun, string, int)>();
        if (_anchored is null || lines.Ranges is not { } ranges) return found;

        var d = Derived(honourBreaks);
        foreach (var (run, offset) in _anchored)
        {
            var at = offset;
            while (at < d.Length && LayoutText.IsWordSeparator(d[at])) at++;

            var line = ranges.Count - 1;
            if (at < d.Length)
            {
                for (var k = 0; k < ranges.Count; k++)
                {
                    if (at >= ranges[k].Start && at < ranges[k].End)
                    {
                        line = k;
                        break;
                    }
                }
            }

            found.Add((run, run.Anchor!, line));
        }

        return found;
    }

    /// <summary>The widest word and the widest line, each line measured on its own.</summary>
    internal (double Longest, double Widest) Measure(bool honourBreaks)
    {
        var d = Derived(honourBreaks);
        var longest = 0.0;
        var widest = 0.0;
        var first = true;
        foreach (var (hs, he) in HardLines(honourBreaks))
        {
            var lineLongest = 0.0;
            var firstWord = true;
            var ws = hs;
            while (true)
            {
                var we = d.IndexOf(' ', ws, he - ws);
                var last = we < 0;
                if (last) we = he;
                var w = MeasureRange(d, ws, we);
                lineLongest = firstWord ? w : Math.Max(lineLongest, w);
                firstWord = false;
                if (last) break;
                ws = we + 1;
            }

            var lineWidth = MeasureRange(d, hs, he);
            longest = first ? lineLongest : Math.Max(longest, lineLongest);
            widest = first ? lineWidth : Math.Max(widest, lineWidth);
            first = false;
        }
        return (longest, widest);
    }

    /// <summary>
    /// The text that is wrapped: with every control white-space character a space when the breaks
    /// are honoured, which keeps every index of <see cref="Text"/>, and as written otherwise.
    /// </summary>
    private string Derived(bool honourBreaks) =>
        honourBreaks ? _spaced ??= LayoutText.ControlSpacesToSpaces(Text) : Text;

    /// <summary>
    /// The hard lines as ranges of the text. With breaks honoured a carriage return and line feed
    /// pair, a lone carriage return and a lone line feed each end one, as in
    /// <c>LayoutText.SplitHardLines</c>; otherwise the whole text is one line.
    /// </summary>
    private List<(int Start, int End)> HardLines(bool honourBreaks)
    {
        var text = Text;
        if (!honourBreaks || !LayoutText.HasLineBreak(text)) return [(0, text.Length)];

        var lines = new List<(int, int)>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\r' && c != '\n') continue;
            lines.Add((start, i));
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        lines.Add((start, text.Length));
        return lines;
    }

    /// <summary>
    /// Wraps each hard line as <c>TableRenderer.WrapLine</c> wraps a string, step for step, and
    /// returns each line as a range of <paramref name="d"/>. A line is always a stretch of the
    /// text, because the words it joins are the ones next to each other with their single space.
    /// </summary>
    private List<(int Start, int End)> Wrap(
        string d, List<(int Start, int End)> hardLines, double maxWidth, ref double from, ref double below, bool atPlaces)
    {
        var result = new List<(int, int)>();
        foreach (var (hs, he) in hardLines)
        {
            var before = result.Count;
            WrapLine(d, hs, he, maxWidth, result, ref from, ref below, atPlaces);
            if (result.Count == before) result.Add((hs, hs));
        }
        return result;
    }

    private void WrapLine(
        string d, int hs, int he, double maxWidth, List<(int, int)> result, ref double from, ref double below, bool atPlaces)
    {
        if (hs == he) { result.Add((hs, hs)); return; }

        // The string wrap measures a space before its first word, which adds the space glyph to an
        // embedded font's subset whether or not a second word joins a line. Measured here too, so
        // that a cell of one style saves the same font.
        SpaceWidth(hs);

        var has = false;
        var ls = 0;
        var le = 0;
        var lineW = 0.0;
        var ws = hs;
        var last = false;
        while (!last)
        {
            var we = d.IndexOf(' ', ws, he - ws);
            last = we < 0;
            if (last) we = he;

            var ww = MeasureRange(d, ws, we);
            if (!has)
            {
                StartLine(d, ws, we, ww, maxWidth, result, ref has, ref ls, ref le, ref lineW, ref from, ref below, atPlaces);
            }
            else
            {
                var spaceW = SpaceWidth(ws - 1);
                var joined = lineW + spaceW + ww;
                if (joined <= maxWidth)
                {
                    from = Math.Max(from, joined);
                    le = we;
                    lineW += spaceW + ww;
                }
                else
                {
                    below = Math.Min(below, joined);
                    result.Add((ls, le));
                    has = false;
                    lineW = 0.0;
                    StartLine(d, ws, we, ww, maxWidth, result, ref has, ref ls, ref le, ref lineW, ref from, ref below, atPlaces);
                }
            }

            ws = we + 1;
        }
        if (has) result.Add((ls, le));
    }

    /// <summary>
    /// A word at the start of a line: broken at its characters when it is wider than the line, and
    /// otherwise the line under way, which an empty word leaves empty.
    /// </summary>
    private void StartLine(
        string d, int ws, int we, double ww, double maxWidth, List<(int, int)> result,
        ref bool has, ref int ls, ref int le, ref double lineW, ref double from, ref double below, bool atPlaces)
    {
        if (ww > maxWidth)
        {
            below = Math.Min(below, ww);
            HardBreakWord(d, ws, we, maxWidth, result, ref from, ref below, atPlaces);
            return;
        }

        from = Math.Max(from, ww);
        if (we > ws) { has = true; ls = ws; le = we; }
        lineW = ww;
    }

    /// <summary>
    /// Breaks a word wider than <paramref name="maxWidth"/> at its characters, or after a place when the
    /// document set <see cref="VellumPdf.Layout.Document.BreakLongWordsAtPlaces"/>.
    /// </summary>
    private void HardBreakWord(
        string d, int ws, int we, double maxWidth, List<(int, int)> lines, ref double from, ref double below, bool atPlaces)
    {
        if (atPlaces)
        {
            HardBreakWordAtPlaces(d, ws, we, maxWidth, lines, ref from, ref below);
            return;
        }

        var fragmentStart = ws;
        var fragmentW = 0.0;
        var at = ws;
        foreach (var rune in d.AsSpan(ws, we - ws).EnumerateRunes())
        {
            var n = rune.Utf16SequenceLength;
            var charW = MeasureRange(d, at, at + n);
            if (at > fragmentStart)
            {
                var grown = fragmentW + charW;
                if (grown > maxWidth)
                {
                    below = Math.Min(below, grown);
                    lines.Add((fragmentStart, at));
                    fragmentStart = at;
                    fragmentW = 0.0;
                }
                else
                {
                    from = Math.Max(from, grown);
                }
            }
            fragmentW += charW;
            at += n;
        }
        if (at > fragmentStart) lines.Add((fragmentStart, at));
    }

    /// <summary>
    /// Breaks a word wider than <paramref name="maxWidth"/> after the last solidus, reverse solidus
    /// or hyphen-minus that leaves the line no wider than the width (<see cref="LongWordBreaks"/>),
    /// and at the character that does not fit when the word has none.
    /// </summary>
    private void HardBreakWordAtPlaces(
        string d, int ws, int we, double maxWidth, List<(int, int)> lines, ref double from, ref double below)
    {
        using var word = new LongWordBreaks.Word(we - ws);
        var offsets = new List<int>();
        var at = ws;
        foreach (var rune in d.AsSpan(ws, we - ws).EnumerateRunes())
        {
            var n = rune.Utf16SequenceLength;
            offsets.Add(at);
            word.Add(rune, MeasureRange(d, at, at + n));
            at += n;
        }

        var starts = new List<int>();
        word.Lines(maxWidth, ref from, ref below, starts);
        for (var s = 0; s < starts.Count; s++)
            lines.Add((offsets[starts[s]], s + 1 < starts.Count ? offsets[starts[s + 1]] : at));
    }

    /// <summary>
    /// The stretches of <c>d[start..end]</c> by run, with the control white space taken out of each
    /// when the cell is read unbroken, and a stretch left with nothing dropped.
    /// </summary>
    private CellFragment[] Fragments(string d, int start, int end, bool removeControlSpaces)
    {
        if (start >= end) return [];

        var found = new List<CellFragment>();
        var seg = SegmentAt(start);
        while (start < end)
        {
            var segEnd = seg + 1 < _starts.Length ? _starts[seg + 1] : Text.Length;
            var stop = Math.Min(end, segEnd);
            var piece = d.Substring(start, stop - start);
            if (removeControlSpaces) piece = LayoutText.RemoveControlSpaces(piece);
            if (piece.Length > 0) found.Add(new CellFragment(piece, _styles[seg], seg));
            start = stop;
            seg++;
        }
        return [.. found];
    }

    /// <summary>The width of <c>d[start..end]</c>, each stretch in the style of its run.</summary>
    private double MeasureRange(string d, int start, int end)
    {
        if (start >= end || _styles.Length == 0) return 0.0;

        var total = 0.0;
        var seg = SegmentAt(start);
        while (start < end)
        {
            var segEnd = seg + 1 < _starts.Length ? _starts[seg + 1] : Text.Length;
            var stop = Math.Min(end, segEnd);
            var style = _styles[seg];
            total += style.MeasureString(d.Substring(start, stop - start));
            start = stop;
            seg++;
        }
        return total;
    }

    private double SpaceWidth(int index)
    {
        var seg = SegmentAt(index);
        var cached = _spaceWidths[seg];
        if (!double.IsNaN(cached)) return cached;

        var style = _styles[seg];
        var measured = style.MeasureString(" ");
        // A NaN width is never cached, so a NaN font size measures again, as the string cell does.
        _spaceWidths[seg] = measured;
        return measured;
    }

    private int SegmentAt(int index)
    {
        var at = Array.BinarySearch(_starts, index);
        return at >= 0 ? at : (~at) - 1;
    }
}
