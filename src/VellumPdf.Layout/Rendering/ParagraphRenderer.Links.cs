// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

// Which fragments of the wrapped lines belong to one link, and what that link is described as.
public sealed partial class ParagraphRenderer
{
    internal static bool IsLinked(TextStyle style) => style.LinkUri is not null || style.LinkAnchor is not null;

    // The writer of this piece's tagged links, or null when the piece is drawn as it is without
    // them: no PDF/UA-1 claim, an untagged context, no page of the document, or no linked text here.
    private TaggedLinks? TaggedLinksFor(DrawContext ctx, PdfStructElem? continued)
    {
        if (!ctx.Tagged || !ctx.DrawsOnOwnPage || ctx.Conformance != PdfConformance.PdfUA1)
            return null;

        LineFragment? first = null;
        for (var i = _startLine; i < _endLine && first is null; i++)
            foreach (var fragment in _lines![i])
                if (fragment.Text.Length > 0 && IsLinked(fragment.Style))
                {
                    first = fragment;
                    break;
                }

        if (first is null) return null;

        // The pieces of a split share the fragments, so the first of them describes every link.
        // A list marker is described from another paragraph's text, which can be wrapped again,
        // so it is described at each draw.
        if (DescribedBy is { } content)
            DescribeMarker(_lines!, content);
        else if (first.Link is null)
            DescribeLinks(_lines!, _wrappedRuns!, _wrappedTabbed, SplitAs233);

        // A marker stands in the item's Lbl, outside the paragraph that carries the item's
        // language, so its link takes the language itself (ISO 14289-1, 7.2).
        return new TaggedLinks(
            ctx, StructType, DescribedBy?.ElementLanguage ?? ElementLanguage, continued: continued);
    }

    // The link of a list marker is described by the item's text with the same target, and by the
    // item's whole text when none has it.
    private static void DescribeMarker(List<LineFragment[]> lines, ParagraphRenderer content)
    {
        var tokens = Tokenise(
            content._wrappedRuns ?? content._para.Runs, content._wrappedTabbed, out _, content.SplitAs233);
        LinkSpan? open = null;
        foreach (var line in lines)
            foreach (var fragment in line)
            {
                if (fragment.Text.Length == 0 || !IsLinked(fragment.Style)) continue;
                if (open is null)
                {
                    open = new LinkSpan(fragment.Style.LinkUri, fragment.Style.LinkAnchor);
                    var link = open;
                    var replaced = new List<(int Start, int End, RunReplacement By)>();
                    var text = JoinedWords(tokens, link.HasTargetOf, replaced);
                    if (text.Length == 0)
                        text = JoinedWords(tokens, static _ => true, replaced);
                    open.Contents = LinkDescription.Of(Replaced(text, 0, text.Length, replaced), open.Target);
                }

                fragment.Link = open;
            }
    }

    /// <summary>
    /// Sets <see cref="LineFragment.Link"/> on every linked fragment of <paramref name="lines"/>,
    /// the whole wrap of <paramref name="runs"/>. One link is consecutive linked text with one
    /// target: a piece without a link that is white space or has no width does not end it, and
    /// other text without a link does. The wrap gives a space to the piece before it, or with
    /// <see cref="LayoutContext.KeepSpacesInTheirRun"/> to the run it is written in. A piece of no
    /// width with a space in its fragment has a width, and ends the link. Such a piece between two parts of a link is given the link
    /// too, so that it is shown inside it.
    /// </summary>
    /// <remarks>
    /// The description is read from the wrap's tokens, not from the fragments, because a line
    /// keeps neither the space it was broken at nor whether it was broken inside a word. The two
    /// hold the same characters other than U+0020 in the same order, so a link is found in the
    /// tokens by counting them.
    /// </remarks>
    private static void DescribeLinks(
        List<LineFragment[]> lines, IReadOnlyList<TextRun> runs, bool tabbed, bool as233)
    {
        var links = new List<(LinkSpan Link, int Start, int End)>();
        LinkSpan? open = null;
        List<LineFragment>? between = null;
        var characters = 0;
        foreach (var line in lines)
            foreach (var fragment in line)
            {
                var count = fragment.Text.Length - CountSpaces(fragment.Text);
                if (IsLinked(fragment.Style) && fragment.Text.Length > 0)
                {
                    if (open is null || !open.HasTargetOf(fragment.Style))
                    {
                        open = new LinkSpan(fragment.Style.LinkUri, fragment.Style.LinkAnchor);
                        links.Add((open, characters, characters));
                        between?.Clear();
                    }

                    if (between is not null)
                    {
                        foreach (var piece in between)
                            piece.Link = open;
                        between.Clear();
                    }

                    fragment.Link = open;
                    open.Read(fragment.Style, fragment.Text);
                    links[^1] = (open, links[^1].Start, characters + count);
                }
                else if (fragment.Width > 0 && !string.IsNullOrWhiteSpace(fragment.Text))
                {
                    open = null;
                    between?.Clear();
                }
                else if (open is not null)
                {
                    (between ??= []).Add(fragment);
                }

                characters += count;
            }

        var replaced = new List<(int Start, int End, RunReplacement By)>();
        var text = JoinedWords(Tokenise(runs, tabbed, out _, as233), static _ => true, replaced);
        var at = 0;
        var passed = 0;
        foreach (var (link, start, end) in links)
        {
            while (at < text.Length && (text[at] == ' ' || passed < start))
            {
                if (text[at] != ' ') passed++;
                at++;
            }

            var from = at;
            while (at < text.Length && passed < end)
            {
                if (text[at] != ' ') passed++;
                at++;
            }

            link.Contents = LinkDescription.Of(Replaced(text, from, at, replaced), link.Target);
        }
    }

    // The text of the runs as a paragraph's link is described: the words with one space between two of
    // them, and each run that has a replacement read as that replacement, keeping the space round it.
    // A table cell describes its replaced links with it, so that the two cannot drift apart.
    internal static string AsDescribed(IReadOnlyList<TextRun> runs)
    {
        var replaced = new List<(int Start, int End, RunReplacement By)>();
        var text = JoinedWords(Tokenise(runs, tabbed: false, out _, as233: false), static _ => true, replaced);
        return Replaced(text, 0, text.Length, replaced);
    }

    // The text from..to with each run that has a replacement read as that replacement.
    private static string Replaced(
        string text, int from, int to, List<(int Start, int End, RunReplacement By)> replaced)
    {
        var result = new StringBuilder();
        var at = from;
        // The ranges are in order, and a paragraph asks once for each link: find the first that
        // ends after from.
        var low = 0;
        for (var high = replaced.Count; low < high;)
        {
            var mid = (low + high) / 2;
            if (replaced[mid].End <= from) low = mid + 1;
            else high = mid;
        }

        for (var i = low; i < replaced.Count && replaced[i].Start < to; i++)
        {
            var (start, end, by) = replaced[i];
            if (start > at) result.Append(text, at, start - at);
            result.Append(by.Text);
            at = Math.Min(end, to);
        }

        return result.Append(text, at, to - at).ToString();
    }

    // The word tokens whose style passes, with a space where a word starts between two of them or
    // a skipped piece is white space, such as a no-break space. replaced is filled with the range
    // of the result that each replaced run holds.
    private static string JoinedWords(
        List<(string Text, TextStyle? Style, TokenKind Kind)> tokens, Func<TextStyle, bool> take,
        List<(int Start, int End, RunReplacement By)> replaced)
    {
        replaced.Clear();
        var text = new StringBuilder();
        var space = false;
        foreach (var (word, style, kind) in tokens)
        {
            if (kind is not (TokenKind.WordStart or TokenKind.WordContinue)) continue;
            space |= kind == TokenKind.WordStart;
            if (!take(style!))
            {
                space |= word.Any(char.IsWhiteSpace);
                continue;
            }
            if (space && text.Length > 0) text.Append(' ');
            var start = text.Length;
            text.Append(word);
            if (style!.Replacement is { } by)
            {
                if (replaced.Count > 0 && ReferenceEquals(replaced[^1].By, by))
                    replaced[^1] = (replaced[^1].Start, text.Length, by);
                else
                    replaced.Add((start, text.Length, by));
            }

            space = false;
        }

        return text.ToString();
    }
}
