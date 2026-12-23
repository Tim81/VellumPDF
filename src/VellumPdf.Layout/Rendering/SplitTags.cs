// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// The structure element that the pieces of one split share, so that a paragraph, heading or
// preformatted block that a page end splits is one element with marked content on each page
// (#285). Layout makes one where it splits and numbers the pieces: the part that fits keeps the
// number of the renderer that was split, and the overflow takes the next one. A piece joins the
// element only when it follows the piece drawn before it, so a piece drawn twice or out of order
// starts an element of its own, as every piece did before.
internal sealed class SplitTags
{
    private PdfStructElem? _element;
    private PdfStructElem? _parent;
    private object? _document;
    private PdfPage? _page;
    private PdfCanvas? _canvas;
    private int _next;

    // The number of the piece that follows the one drawn last.
    internal int Next => _next;

    /// <summary>
    /// The holder the piece joins, or null when it is drawn as it is without one: untagged, or
    /// onto a page that is not the document's, which takes none of its marked content.
    /// </summary>
    internal static SplitTags? For(SplitTags? tags, DrawContext ctx) =>
        ctx.Tagged && ctx.DrawsOnOwnPage ? tags : null;

    /// <summary>
    /// The element that piece <paramref name="number"/> continues, or null when it has to start
    /// one. A second canvas on the page of the piece before restarts too: both canvases count
    /// their marked content from 0, and the save refuses that as it does for two elements.
    /// </summary>
    internal PdfStructElem? Continued(DrawContext ctx, PdfStructElem? parent, int number) =>
        number == _next
        && ReferenceEquals(ctx.OwningDocument, _document)
        && ReferenceEquals(parent, _parent)
        && (!ReferenceEquals(ctx.Page, _page) || ReferenceEquals(ctx.Canvas, _canvas))
            ? _element
            : null;

    /// <summary>Records that piece <paramref name="number"/> was drawn into <paramref name="element"/>.</summary>
    internal void Drew(DrawContext ctx, PdfStructElem? parent, PdfStructElem element, int number)
    {
        _element = element;
        _parent = parent;
        _document = ctx.OwningDocument;
        _page = ctx.Page;
        _canvas = ctx.Canvas;
        _next = number + 1;
    }
}
