// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>A stretch of one drawn line: its text and style, and whether it was placed apart from
/// the text before it.</summary>
internal readonly record struct LinePiece(string Text, TextStyle Style, bool Placed);

/// <summary>
/// The words of one element's lines that were cut over two or more of them. Each is shown inside
/// one <c>Span</c> sequence with the whole word as <c>ActualText</c> (ISO 32000-1, 14.9.4), so that
/// a reader does not take the cut for the end of a word. A word that goes on to another page gets
/// none, because a sequence cannot cross a page; its glyphs still map to their characters.
/// </summary>
internal sealed class BrokenWords
{
    // The longest ActualText that stays within 32767 bytes as UTF-16 with its byte order mark
    // (ISO 19005-2, 6.1.13).
    private const int MaxActualText = 16_381;

    // Per line, in the order of their offsets: where a word's sequence opens or closes, counted in
    // the characters the line shows. ActualText is null for a close.
    private readonly Dictionary<int, List<(int At, string? ActualText)>> _marks = [];

    private List<(int At, string? ActualText)>? _line;
    private int _next;
    private int _offset;

    /// <summary>
    /// Finds the cut words that lie wholly in the lines <paramref name="first"/> up to
    /// <paramref name="end"/>; null when there is none. <paramref name="cutAfter"/> says that a
    /// line ends inside a word, <paramref name="pieces"/> gives a line, and
    /// <paramref name="spaceAdded"/> says that the line is shown with a space after its last piece.
    /// </summary>
    internal static BrokenWords? Find(
        int first, int end, Func<int, bool> cutAfter, Func<int, IReadOnlyList<LinePiece>> pieces,
        Func<int, bool> spaceAdded)
    {
        BrokenWords? found = null;
        for (var line = first; line < end; line++)
        {
            if (!cutAfter(line)) continue;

            // The word began before these lines: the sequence cannot be written.
            var whole = !(line == first && line > 0 && cutAfter(line - 1));
            var last = line;
            while (last < end && cutAfter(last)) last++;
            if (whole && last < end)
                (found ??= new BrokenWords()).Add(line, last, pieces, spaceAdded(last));
            line = last - 1;
        }

        return found is { _marks.Count: > 0 } ? found : null;
    }

    // One word over the lines from start to last.
    private void Add(int start, int last, Func<int, IReadOnlyList<LinePiece>> pieces, bool spaceAdded)
    {
        var word = new System.Text.StringBuilder();
        TextStyle? style = null;

        // The word starts after the last space of its first line, or at the last piece placed
        // apart.
        var opens = 0;
        var length = 0;
        foreach (var piece in pieces(start))
        {
            if (piece.Placed) opens = length;
            var space = piece.Text.LastIndexOf(' ');
            if (space >= 0) opens = length + space + 1;
            length += piece.Text.Length;
        }

        var at = 0;
        foreach (var piece in pieces(start))
        {
            var from = Math.Max(0, opens - at);
            if (from < piece.Text.Length && !Take(word, ref style, piece.Style, piece.Text.AsSpan(from)))
                return;
            at += piece.Text.Length;
        }

        for (var line = start + 1; line < last; line++)
        {
            foreach (var piece in pieces(line))
            {
                if (!Take(word, ref style, piece.Style, piece.Text))
                    return;
            }
        }

        // It ends with the first space of its last line, which it takes along, or before a piece
        // placed apart, or with the line.
        var closes = 0;
        var done = false;
        foreach (var piece in pieces(last))
        {
            if (piece.Placed && closes > 0) { done = true; break; }
            var space = piece.Text.IndexOf(' ');
            // The space after a linked word often belongs to the text that follows it, which
            // the word's sequence cannot reach into. The word then closes before it.
            if (space == 0 && closes > 0 && (piece.Style.Replacement is not null || !SameLink(style!, piece.Style)))
            {
                done = true;
                break;
            }

            var take = space >= 0 ? space + 1 : piece.Text.Length;
            if (!Take(word, ref style, piece.Style, piece.Text.AsSpan(0, take)))
                return;
            closes += take;
            if (space >= 0) { done = true; break; }
        }

        if (!done && spaceAdded)
        {
            closes++;
            word.Append(' ');
        }

        if (word.Length == 0 || word.Length > MaxActualText || !CanStand(word)) return;

        Mark(start, opens, word.ToString());
        Mark(last, closes, null);
    }

    // Adds a stretch of the word. False when the word takes no sequence: a run with ActualText has
    // its own, and a change of link would put the word in two marked-content sequences.
    private static bool Take(
        System.Text.StringBuilder word, ref TextStyle? first, TextStyle style, ReadOnlySpan<char> text)
    {
        if (style.Replacement is not null) return false;
        first ??= style;
        if (!SameLink(first, style)) return false;
        word.Append(text);
        return true;
    }

    private static bool SameLink(TextStyle a, TextStyle b) =>
        a.LinkUri == b.LinkUri && a.LinkAnchor == b.LinkAnchor;

    // Whether the word can be written as a replacement: the characters TextRun.ActualText refuses
    // are left to the glyphs, as before.
    private static bool CanStand(System.Text.StringBuilder word)
    {
        for (var i = 0; i < word.Length; i++)
        {
            int scalar = word[i];
            if (char.IsSurrogate(word[i]))
            {
                if (!char.IsHighSurrogate(word[i]) || i + 1 >= word.Length || !char.IsLowSurrogate(word[i + 1]))
                    return false;
                scalar = char.ConvertToUtf32(word[i], word[++i]);
            }

            if (scalar is 0xFEFF or 0xFFFE || FallbackChecks.IsPrivateUse(scalar)
                || (scalar <= 0xFFFF && char.IsControl((char)scalar)))
            {
                return false;
            }
        }

        return true;
    }

    private void Mark(int line, int at, string? actualText)
    {
        if (!_marks.TryGetValue(line, out var list)) _marks[line] = list = [];
        list.Add((at, actualText));
        list.Sort(static (a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>Starts the line whose strings are shown next.</summary>
    internal void StartLine(int line)
    {
        _line = _marks.GetValueOrDefault(line);
        _next = 0;
        _offset = 0;
    }

    /// <summary>
    /// Shows one string of the line, cut where a word's sequence opens or closes. The text position
    /// moves as for the whole string, so nothing is placed anew. <paramref name="addedSpace"/> goes
    /// with the part that ends the string, and <paramref name="origin"/> is where the string starts;
    /// both are as <see cref="TextEmitter.Show(DrawContext, PdfCanvas, TextStyle, string,
    /// ref TextEmitter.SelectedFont?, bool, TextEmitter.LineOrigin?)"/> takes them.
    /// </summary>
    internal void Show(
        DrawContext ctx, PdfCanvas canvas, TextStyle style, string text, ref TextEmitter.SelectedFont? font,
        bool addedSpace, TextEmitter.LineOrigin? origin = null)
    {
        var from = 0;
        while (_line is not null && _next < _line.Count)
        {
            var (at, actualText) = _line[_next];
            var cut = at - _offset;
            // A word opens before the string that holds its first character, and closes after the
            // one that holds its last.
            if (actualText is null ? cut > text.Length : cut >= text.Length) break;
            cut = Math.Max(cut, from);
            if (cut > from)
            {
                TextEmitter.Show(
                    ctx, canvas, style, text[from..cut], ref font, addedSpace && cut == text.Length,
                    At(origin, style, text, from));

                // A space that ends the part may have been shown in a fallback font, which leaves
                // the text position where that font's space ends.
                if (cut < text.Length && text[cut - 1] == ' ' && style.HasChain && ctx.Tagged
                    && ctx.Conformance == PdfConformance.PdfA2a && At(origin, style, text, cut) is { } after)
                {
                    canvas.SetTextMatrix(1, 0, 0, 1, after.X, after.Y);
                }
            }

            from = cut;
            if (actualText is null) canvas.EndMarkedContent();
            else canvas.BeginSpanMarkedContent(actualText: actualText);
            _next++;
        }

        if (from < text.Length)
        {
            TextEmitter.Show(
                ctx, canvas, style, from == 0 ? text : text[from..], ref font, addedSpace,
                At(origin, style, text, from));
        }

        _offset += text.Length;
    }

    // Where the part of a string that starts at from stands. Only a style with a fallback chain
    // reads it, so no other text is measured.
    private static TextEmitter.LineOrigin? At(TextEmitter.LineOrigin? origin, TextStyle style, string text, int from) =>
        origin is { } start && from > 0 && style.HasChain
            ? start with { X = start.X + style.MeasureString(text[..from]) }
            : origin;
}
