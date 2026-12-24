// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Internal: one styled text segment within a wrapped line.
/// Produced by word-wrapping and consumed by ParagraphRenderer.Draw.
/// </summary>
internal sealed class LineFragment(string Text, TextStyle Style, double Width)
{
    public string Text { get; } = Text;
    public TextStyle Style { get; } = Style;
    public double Width { get; } = Width;

    /// <summary>
    /// Where the fragment starts, in points from the left edge of the paragraph's content, when a
    /// tab stop placed it; null when it follows the fragment before it.
    /// </summary>
    public double? StartX { get; init; }

    /// <summary>The leader to draw before this fragment, or null.</summary>
    public LineLeader? Leader { get; init; }

    /// <summary>The link the fragment belongs to; null until a tagged draw asks for links.</summary>
    public LinkSpan? Link { get; set; }
}

/// <summary>Internal: one link of a wrapped paragraph, over as many lines and pages as it takes.</summary>
internal sealed class LinkSpan(string? uri, string? anchor)
{
    public string? Uri { get; } = uri;

    public string? Anchor { get; } = uri is null ? anchor : null;

    /// <summary>The /Contents of the link; null when neither its text nor its target says anything.</summary>
    public string? Contents { get; set; }

    public string Target => Uri ?? Anchor!;

    /// <summary>True when the label of a page, heading or caption reference is part of the link.</summary>
    public bool IsCitation { get; private set; }

    /// <summary>
    /// <see cref="TextStyle.LabelLanguage"/> when all of the link's text that is not white space has
    /// the same one; null otherwise. The Link element can then declare the language itself.
    /// </summary>
    public string? LabelLanguage { get; private set; }

    private bool _hasText;

    /// <summary>Takes note of one stretch of the link's text.</summary>
    public void Read(TextStyle style, string text)
    {
        IsCitation |= style.IsCitation;
        if (string.IsNullOrWhiteSpace(text)) return;
        LabelLanguage = !_hasText || LabelLanguage == style.LabelLanguage ? style.LabelLanguage : null;
        _hasText = true;
    }

    /// <summary>The <c>Reference</c> element the link of a citation was last put in.</summary>
    public PdfStructElem? Reference { get; set; }

    public bool HasTargetOf(TextStyle style) =>
        style.LinkUri is { } other
            ? string.Equals(Uri, other, StringComparison.Ordinal)
            : Uri is null && string.Equals(Anchor, style.LinkAnchor, StringComparison.Ordinal);
}

/// <summary>
/// Internal: the span a tab stop's leader fills, in points from the left edge of the paragraph's
/// content, and the style whose size and colour it takes.
/// </summary>
internal sealed record LineLeader(TabLeader Kind, double From, double To, TextStyle Style);
