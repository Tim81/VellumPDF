// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// The structure element that the pieces of one split share, so that a paragraph, heading,
// preformatted block, list or table that a page end splits is one element (#285). Layout makes one where it splits and numbers the pieces: the part that fits keeps the
// number of the renderer that was split, and the overflow takes the next one. A piece joins the
// element only when it follows the piece drawn before it, so a piece drawn twice or out of order
// starts an element of its own, as every piece did before.
internal sealed class SplitTags
{
    private PdfStructElem? _element;
    private PdfStructElem? _parent;
    private object? _document;
    // The pages the element has content on. Only the last canvas is kept, so that the canvas of an
    // earlier page, and its content buffer, can go when the document drops it.
    private readonly HashSet<PdfPage> _pages = [];
    private PdfPage? _page;
    private PdfCanvas? _canvas;
    private int _next;

    // The number of the piece that follows the one drawn last.
    internal int Next => _next;

    // Whether everything drawn into the element so far is on this page.
    internal bool IsOnlyOn(PdfPage page) => _pages.Count == 1 && _pages.Contains(page);

    /// <summary>
    /// The holder the piece joins, or null when it is drawn as it is without one: untagged, or
    /// onto a page that is not the document's, which takes none of its marked content.
    /// </summary>
    internal static SplitTags? For(SplitTags? tags, DrawContext ctx) =>
        ctx.Tagged && ctx.DrawsOnOwnPage ? tags : null;

    /// <summary>
    /// The element that piece <paramref name="number"/> continues, or null when it has to start
    /// one. It joins on a page the element has no content on, or on the page of the piece before
    /// with the same canvas. A return to an earlier page restarts, whatever the canvas, and so does
    /// a second canvas: it counts its marked content from 0, which the element would refuse from
    /// Draw, and with two elements the save refuses it.
    /// </summary>
    internal PdfStructElem? Continued(DrawContext ctx, PdfStructElem? parent, int number) =>
        number == _next
        && ReferenceEquals(ctx.OwningDocument, _document)
        && ReferenceEquals(parent, _parent)
        && (!_pages.Contains(ctx.Page!) || (ReferenceEquals(ctx.Page, _page) && ReferenceEquals(ctx.Canvas, _canvas)))
            ? _element
            : null;

    /// <summary>Records that piece <paramref name="number"/> was drawn into <paramref name="element"/>.</summary>
    internal void Drew(DrawContext ctx, PdfStructElem? parent, PdfStructElem element, int number)
    {
        if (!ReferenceEquals(element, _element))
            _pages.Clear();
        _element = element;
        _parent = parent;
        _document = ctx.OwningDocument;
        _pages.Add(ctx.Page!);
        _page = ctx.Page;
        _canvas = ctx.Canvas;
        _next = number + 1;
    }
}
