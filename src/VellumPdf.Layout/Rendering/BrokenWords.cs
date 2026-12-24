// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>A stretch of one wrapped line: its text and style, and whether a tagged link shows it
/// outside the link, because it has no width, and the language declared round it.</summary>
internal readonly record struct LinePiece(string Text, TextStyle Style, bool NoLinkArea = false, string? Language = null);

/// <summary>
/// The words of one element's lines that were cut over two or more of them. Each is shown inside
/// one <c>Span</c> sequence with the whole word as <c>ActualText</c> (ISO 32000-1, 14.9.4), so that
/// a reader does not take the cut for the end of a word. A word that goes on to another page gets
/// none, because a sequence cannot cross a page; its glyphs still map to their characters.
/// </summary>
/// <remarks>
/// A cut word has its lines to itself: every wrap starts a word that is wider than the line on a
/// line of its own and puts nothing after its last piece. So the sequence opens before the first
/// string of the word's first line and closes after the last string of its last line. A word is
/// what the wrap takes for one, so a run of text without spaces, as Chinese, Japanese or Thai text
/// is written, is one word here too and becomes one sequence.
/// </remarks>
internal sealed class BrokenWords
{
    // The bound of TextRun.ActualText.
    private const int MaxActualText = 16_381;

    // The line that opens each word's sequence, with its value, and the line that closes it.
    private readonly Dictionary<int, string> _opens = [];
    private readonly HashSet<int> _closes = [];

    private string? _opening;
    private bool _closing;
    private bool _open;

    /// <summary>
    /// Finds the cut words that lie wholly in the lines <paramref name="first"/> up to
    /// <paramref name="end"/>; null when there is none. <paramref name="cutAfter"/> says that a
    /// line ends inside a word, and <paramref name="pieces"/> gives a line.
    /// </summary>
    internal static BrokenWords? Find(
        int first, int end, Func<int, bool> cutAfter, Func<int, IReadOnlyList<LinePiece>> pieces)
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
                (found ??= new BrokenWords()).Add(line, last, pieces);
            line = last - 1;
        }

        return found is { _opens.Count: > 0 } ? found : null;
    }

    // One word over the lines from start to last.
    private void Add(int start, int last, Func<int, IReadOnlyList<LinePiece>> pieces)
    {
        var word = new System.Text.StringBuilder();
        TextStyle? style = null;
        string? language = null;
        for (var line = start; line <= last; line++)
        {
            foreach (var piece in pieces(line))
            {
                // A run with ActualText has its own sequence, a change of link would put the word
                // in two marked-content sequences, and so would a piece a tagged link leaves out.
                if (piece.Style.Replacement is not null) return;
                if (style is null) (style, language) = (piece.Style, piece.Language);
                // Nor can one sequence stand over a change of language, which has its own.
                if (language != piece.Language) return;
                if (style.LinkUri != piece.Style.LinkUri || style.LinkAnchor != piece.Style.LinkAnchor) return;
                if (piece.NoLinkArea && (style.LinkUri ?? style.LinkAnchor) is not null) return;
                word.Append(piece.Text);
            }
        }

        // The word ends its last line, so a space belongs after it, as in the string shown there.
        // The value needs no glyph, so it has the space also where no font of the style has one.
        word.Append(' ');

        if (word.Length > MaxActualText || !CanStand(word)) return;

        _opens[start] = word.ToString();
        _closes.Add(last);
    }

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

    /// <summary>Starts the line whose strings are shown next.</summary>
    internal void StartLine(int line)
    {
        _opening = _opens.GetValueOrDefault(line);
        _closing = _closes.Contains(line);
    }

    /// <summary>Comes before every string of the line: opens the sequence before the first.</summary>
    internal void Open(PdfCanvas canvas)
    {
        if (_opening is null) return;
        canvas.BeginSpanMarkedContent(actualText: _opening);
        _opening = null;
        _open = true;
    }

    /// <summary>Comes after the line's last string: closes the sequence that ends there.</summary>
    internal void EndLine(PdfCanvas canvas)
    {
        if (!_closing) return;
        Close(canvas);
        _closing = false;
    }

    /// <summary>Closes the sequence that is open, if one is, for a draw that stops inside a word.</summary>
    internal void Close(PdfCanvas canvas)
    {
        if (!_open) return;
        canvas.EndMarkedContent();
        _open = false;
    }
}
