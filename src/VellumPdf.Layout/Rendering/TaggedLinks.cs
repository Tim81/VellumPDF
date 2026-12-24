// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// Draws the marked content of one piece of a paragraph or one table cell that holds links: its
// own and, between, one sequence for each stretch of a link (ISO 32000-1, 14.8.4.4.2). Marked
// content and text objects nest properly, so each change closes the text object too.
internal sealed class TaggedLinks(
    DrawContext ctx, string type, string? linkLanguage, LinkOwner owner = LinkOwner.Run, (int Row, int Cell)? at = null,
    PdfStructElem? continued = null)
{
    private readonly List<(LinkSpan Span, PdfStructElem Element, List<LayoutBox> Boxes)> _links = [];
    private LinkSpan? _current;
    private bool _open;
    private bool _newBox;
    private double _lineTop, _lineHeight;

    public PdfStructElem Element { get; } = continued ?? new(type);

    // The sequences of replaced runs, which nest inside the ones opened here.
    public ActualTextSpans? Spans { get; set; }

    // The words cut over lines, whose sequence can be open when a link is refused.
    public BrokenWords? Words { get; set; }

    // Whether the Link that is open declares the language of its text itself.
    public bool CarriesLanguage => _open && _current?.LabelLanguage is not null;

    // The line that Enter is called for next, in layout space.
    public void Line(double top, double height) => (_lineTop, _lineHeight) = (top, height);

    // A link to a URI with nothing to describe it that lies wholly off the page is exempt (ISO 14289-1,
    // 7.18.1): no Link element is made for it, its text stays in the sequence around it, and Cover
    // writes it as an untagged link. A piece of it on the page needs a Link, and the save refuses. A
    // link to an anchor is refused on the page and off it.
    private bool IsOffPage(double x, double width, double top, double height)
    {
        var (left, bottom, w, h) = ctx.ToPdfRect(new LayoutBox(x, top, width, height));
        return PdfDocument.IsOffPage(
            new VellumPdf.Document.PdfRectangle(left, bottom, left + w, bottom + h), ctx.Page!.MediaBox);
    }

    // Opens the sequence the fragment is shown in. A piece of the link that is open stays in
    // it whatever its width, so that the structure reads it at its place. Elsewhere only a
    // linked fragment with a width opens a link: there is otherwise no area to click.
    public void Enter(LineFragment fragment, double width, double x)
    {
        var span = fragment.Link;
        if (_open && span is not null && ReferenceEquals(span, _current)) return;
        if (!(width > 0) || !ParagraphRenderer.IsLinked(fragment.Style)) span = null;
        if (span is { Contents: null, Uri: not null } && IsOffPage(x, width, _lineTop, _lineHeight)) span = null;
        if (_open && ReferenceEquals(span, _current)) return;

        var canvas = ctx.Canvas;
        Close();
        var element = Element;
        if (span is not null)
        {
            if (_links.Count == 0 || !ReferenceEquals(_links[^1].Span, span))
            {
                var link = new PdfStructElem("Link");
                // A link that holds only a referenced title declares the title's language, which
                // its /Contents is in too (#957); otherwise it has the language of its holder.
                var language = LabelLanguages.Declared(span.LabelLanguage, linkLanguage, ctx) ?? linkLanguage;
                if (language is not null) link.Language = language;
                Holder(span).AddChild(link);
                _links.Add((span, link, []));
            }

            element = _links[^1].Element;
        }

        element.AddMarkedContent(ctx.Page!, canvas.BeginMarkedContent(span is null ? type : "Link"));
        canvas.BeginText();
        (_current, _open) = (span, true);
    }

    // What a new Link element stands in: the piece's element, or for a citation a Reference of it
    // (ISO 14289-1, 7.9). One Reference holds the citation's links on all its pages: a later piece
    // finds it as the last kid of the element it continues. Where marked content came after it, a
    // new one is made, so that the link stays after that content in reading order.
    private PdfStructElem Holder(LinkSpan span)
    {
        if (!span.IsCitation) return Element;
        var last = Element.KidCount - 1;
        if (span.Reference is { } held && last >= 0 && ReferenceEquals(Element.KidAt(last).Element, held))
            return held;

        var reference = new PdfStructElem("Reference");
        Element.AddChild(reference);
        span.Reference = reference;
        return reference;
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

        if (span.Contents is null)
        {
            if (span.Uri is { } uri && IsOffPage(x, width, top, height))
            {
                ctx.AddUntaggedUriLinkAnnotation(new LayoutBox(x, top, width, height), uri);
                return;
            }

            // Closed first, so that the refusal leaves no marked content or text object open.
            Words?.Close(ctx.Canvas);
            Close();
            throw Undescribed(span);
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
                span.Contents ?? throw Undescribed(span),
                owner);
    }

    // A link of a table cell is named by its row and cell, counted as the other table messages count.
    private InvalidOperationException Undescribed(LinkSpan span)
    {
        var start = at is { } place ? $"Table row {place.Row}, cell {place.Cell}: the" : "The";
        var (what, why) = span.Uri is not null
            ? ("URI", "its LinkUri is blank")
            : ("anchor", "its LinkAnchor is blank");
        // A blank anchor name is refused with or without the claim, so only a URI link has that way out.
        var change = span.Uri is not null
            ? "gives the link text or a LinkUri that is not blank, or that has no claim"
            : "gives LinkAnchor the name of an anchor that an element of the document holds";
        return new InvalidOperationException(
            $"{start} link to the {what} \"{span.Target}\" has no text to describe it and {why}, and under " +
            "a PDF/UA-1 claim every link carries a description (ISO 14289-1, 7.18.5). This document cannot be " +
            $"saved again; build a new one that {change}.");
    }

    private void Close()
    {
        if (!_open) return;
        Spans?.Close(ctx.Canvas);
        ctx.Canvas.EndText();
        ctx.Canvas.EndMarkedContent();
        _open = false;
    }
}
