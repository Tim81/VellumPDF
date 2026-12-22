// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

// Which fragments of the wrapped lines belong to one link, and what that link is described as.
public sealed partial class ParagraphRenderer
{
    private static bool IsLinked(TextStyle style) => style.LinkUri is not null || style.LinkAnchor is not null;

    /// <summary>
    /// Sets <see cref="LineFragment.Link"/> on every linked fragment of <paramref name="lines"/>,
    /// the whole wrap of <paramref name="runs"/>. One link is consecutive linked text with one
    /// target: white space without a link does not end it, and other text without a link does.
    /// </summary>
    /// <remarks>
    /// The description is read from the wrap's tokens, not from the fragments, because a line
    /// keeps neither the space it was broken at nor whether it was broken inside a word. The two
    /// hold the same characters other than U+0020 in the same order, so a link is found in the
    /// tokens by counting them.
    /// </remarks>
    private static void DescribeLinks(List<LineFragment[]> lines, IReadOnlyList<TextRun> runs, bool tabbed)
    {
        var links = new List<(LinkSpan Link, int Start, int End)>();
        LinkSpan? open = null;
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
                    }

                    fragment.Link = open;
                    links[^1] = (open, links[^1].Start, characters + count);
                }
                else if (!string.IsNullOrWhiteSpace(fragment.Text))
                {
                    open = null;
                }

                characters += count;
            }

        var text = JoinedWords(Tokenise(runs, tabbed, out _), static _ => true);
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

            link.Contents = LinkDescription.Of(text.AsSpan(from, at - from), link.Target);
        }
    }

    // The word tokens whose style passes, a space between words and nothing inside one.
    private static string JoinedWords(
        List<(string Text, TextStyle? Style, TokenKind Kind)> tokens, Func<TextStyle, bool> take)
    {
        var text = new StringBuilder();
        foreach (var (word, style, kind) in tokens)
        {
            if (kind is not (TokenKind.WordStart or TokenKind.WordContinue) || !take(style!)) continue;
            if (kind == TokenKind.WordStart && text.Length > 0) text.Append(' ');
            text.Append(word);
        }

        return text.ToString();
    }
}
