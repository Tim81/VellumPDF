// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// Draws the marked content of one piece of a paragraph or one table cell that holds links: its
// own and, between, one sequence for each stretch of a link (ISO 32000-1, 14.8.4.4.2). Marked
// content and text objects nest properly, so each change closes the text object too.
internal sealed class TaggedLinks(
    DrawContext ctx, string type, string? linkLanguage, LinkOwner owner = LinkOwner.Run)
{
    private readonly List<(LinkSpan Span, PdfStructElem Element, List<LayoutBox> Boxes)> _links = [];
    private LinkSpan? _current;
    private bool _open;
    private bool _newBox;

    public PdfStructElem Element { get; } = new(type);

    // Opens the sequence the fragment is shown in. A piece of the link that is open stays in
    // it whatever its width, so that the structure reads it at its place. Elsewhere only a
    // linked fragment with a width opens a link: there is otherwise no area to click.
    public void Enter(LineFragment fragment, double width)
    {
        var span = fragment.Link;
        if (_open && span is not null && ReferenceEquals(span, _current)) return;
        if (!(width > 0) || !ParagraphRenderer.IsLinked(fragment.Style)) span = null;
        if (_open && ReferenceEquals(span, _current)) return;

        var canvas = ctx.Canvas;
        Close();
        var element = Element;
        if (span is not null)
        {
            if (_links.Count == 0 || !ReferenceEquals(_links[^1].Span, span))
            {
                var link = new PdfStructElem("Link");
                if (linkLanguage is not null) link.Language = linkLanguage;
                Element.AddChild(link);
                _links.Add((span, link, []));
            }

            element = _links[^1].Element;
        }

        element.AddMarkedContent(ctx.Page!, canvas.BeginMarkedContent(span is null ? type : "Link"));
        canvas.BeginText();
        (_current, _open) = (span, true);
    }

    // Adds what the fragment covers on its line to its link: one box for each stretch of the
    // link on a line, and a new one where a tab stop placed the text.
    public void Cover(LineFragment fragment, double x, double width, double top, double height)
    {
        if (fragment.StartX is not null) _newBox = true;
        if (fragment.Text.Length == 0 || !(fragment.Width > 0) || !ParagraphRenderer.IsLinked(fragment.Style)
            || fragment.Link is not { } span)
        {
            return;
        }

        // A justified line covers its fragments after it has drawn them all, so the link
        // is looked for from the last one back.
        var at = _links.Count - 1;
        while (!ReferenceEquals(_links[at].Span, span)) at--;
        var boxes = _links[at].Boxes;
        if (!_newBox && boxes.Count > 0 && boxes[^1].Y == top)
        {
            var last = boxes[^1];
            var left = Math.Min(last.X, x);
            boxes[^1] = new LayoutBox(left, top, Math.Max(last.X + last.Width, x + width) - left, height);
        }
        else
        {
            boxes.Add(new LayoutBox(x, top, width, height));
        }

        _newBox = false;
    }

    public void Finish()
    {
        Close();
        foreach (var (span, element, boxes) in _links)
            ctx.AddTaggedLinkAnnotation(
                element, boxes, span.Uri, span.Anchor,
                span.Contents ?? throw new InvalidOperationException(
                    $"The link to the URI \"{span.Target}\" has no text to describe it and its LinkUri is blank, and under " +
                    "a PDF/UA-1 claim every link carries a description (ISO 14289-1, 7.18.5). This document cannot be " +
                    "saved again; build a new one that gives the link text or a LinkUri, or that has no claim."),
                owner);
    }

    private void Close()
    {
        if (!_open) return;
        ctx.Canvas.EndText();
        ctx.Canvas.EndMarkedContent();
        _open = false;
    }
}
