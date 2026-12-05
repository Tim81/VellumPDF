// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Renderer for <see cref="AnchoredBlock"/>. It is internal, as <see cref="NoteBlockRenderer"/> is,
/// so a block is only ever a top-level element added with <see cref="Document.Add(AnchoredBlock)"/>
/// and the checks the document runs before any layout see every instance.
/// </summary>
/// <remarks>
/// It lays its elements out one under the next with their own renderers, in the width the block
/// asks for, and always answers with a box of no height at the top of the area it is offered, so
/// the cursor stays where it is. The document places it through <c>PlaceAnchored</c>, not through
/// the continuation loop: it never splits, so none of the 2.3.3 twin machinery applies to it. The
/// document tells it the page and the content area of the page it landed on before it lays out.
/// </remarks>
internal sealed class AnchoredBlockRenderer : IRenderer, IPlacementSource
{
    private readonly AnchoredBlock _block;

    // What the block's elements are drawn by, rebuilt by Validate and by Layout when the block
    // holds a different number of elements than the renderers.
    private IRenderer[] _children = [];
    private LayoutBox[] _boxes = [];

    // The position of this block in the document's elements, for the messages.
    private int _index;

    // The page the block is on and the content area of that page, set by the document.
    private LayoutBox _page;
    private LayoutBox _contentArea;
    private bool _laidOut;

    // The box Layout computed, in layout space, for the report and for the message.
    private LayoutBox _box;

    internal AnchoredBlockRenderer(AnchoredBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        _block = block;
    }

    internal AnchoredBlock Element => _block;

    /// <summary>Tells the block which page it is on and that page's content area.</summary>
    internal void SetPage(LayoutBox page, LayoutBox contentArea)
    {
        _page = page;
        _contentArea = contentArea;
    }

    /// <summary>
    /// Refuses, before any layout, what the block and the page alone decide, so the document stays
    /// saveable once the caller has changed it. The horizontal extent is checked against the page,
    /// and against the content area when its position does not depend on the page: with mirrored
    /// margins the left edge differs from page to page, and the check waits for the page.
    /// </summary>
    internal void Validate(int index, LayoutBox page, LayoutBox contentArea, bool mirrorMargins)
    {
        _index = index;
        _children = BuildChildren();

        if (_children.Length == 0)
            throw new InvalidOperationException(
                $"{Name} holds no element. Add a paragraph, a line separator or an image to it, " +
                $"or " +
                "remove it from the document. Nothing has been laid out, so the document can be " +
                "saved once that is done.");

        if (_block.IsArtifact) RefuseNavigation();

        foreach (var content in _block.Content)
        {
            if (content is not Paragraph { TabStops: { Count: > 0 } } paragraph)
                continue;
            LayoutValidation.ValidateTabStops(
                paragraph, _block.Width - paragraph.Margins.Left - paragraph.Margins.Right);
            LayoutValidation.ValidateLeaderSizes(paragraph);
        }

        if (_block.RelativeTo == AnchorFrame.ContentArea && mirrorMargins)
            return;
        var frame = _block.RelativeTo == AnchorFrame.Page ? page : contentArea;
        var (left, right) = Horizontal(frame);
        var anchoredTop = IsTop(_block.Position);
        var anchoredBottom = IsBottom(_block.Position);
        var topEdge = frame.Y + _block.OffsetY;
        var bottomEdge = frame.Bottom - _block.OffsetY;
        if (!FitsHorizontally(frame, page.Width, left, right)
            || (anchoredTop && !(topEdge <= page.Height))
            || (anchoredBottom && !(bottomEdge >= 0)))
            throw Outside(
                page, left, right, anchoredTop ? topEdge : null, anchoredBottom ? bottomEdge : null,
                "Nothing has been laid out, so the document can be saved once the block is " +
                "moved or " +
                "narrowed.");
    }

    private string Name => FormattableString.Invariant($"The anchored block at element {_index}");

    // A link, an anchor or a page reference the block would hold as an artifact. The scan reads
    // what the plan walk reads, so a block refused here is never one the walk would accept.
    private void RefuseNavigation()
    {
        for (var i = 0; i < _block.Content.Count; i++)
        {
            string? found = null;
            switch (_block.Content[i])
            {
                case Paragraph paragraph:
                    if (paragraph.Anchor is not null) found = "an anchor on a paragraph";
                    foreach (var run in paragraph.Runs)
                    {
                        if (found is not null) break;
                        if (run is null) continue;
                        if (run.Anchor is not null) found = "an anchor on a run";
                        else if (run.IsReference) found = "a page reference";
                        else if (run.Style?.LinkUri is not null
                            || run.Style?.LinkAnchor is not null)
                            found = "a link";
                    }

                    break;
                case LayoutImage { Anchor: not null }:
                    found = "an anchor on an image";
                    break;
            }

            if (found is not null)
                throw new InvalidOperationException(
                    $"{Name} is an artifact and holds {found} (element " +
                    $"{i.ToString(CultureInfo.InvariantCulture)} of the block). " +
                    "An artifact is outside the structure tree, so a link over it would be " +
                    "untagged " +
                    "(ISO 14289-1, 7.18.1 and 7.18.5) and an anchor or a page reference would " +
                    "name a " +
                    "place no structure element holds. Nothing has been laid out, so the " +
                    "document can " +
                    "be saved once the block is no longer an artifact or the link is removed.");
        }
    }

    private IRenderer[] BuildChildren()
    {
        var content = _block.Content;
        var children = new IRenderer[content.Count];
        for (var i = 0; i < children.Length; i++)
        {
            children[i] = content[i] switch
            {
                Paragraph paragraph =>
                    new ParagraphRenderer(paragraph) { ElementLanguage = paragraph.Language },
                LineSeparator separator => new LineSeparatorRenderer(separator),
                LayoutImage image => new LayoutImageRenderer(image),
                _ => throw new InvalidOperationException(
                    "An anchored block holds an element it cannot draw."),
            };
        }

        return children;
    }

    private static bool IsTop(AnchorPosition position) =>
        position is AnchorPosition.TopLeft or AnchorPosition.TopCenter or AnchorPosition.TopRight;

    private static bool IsBottom(AnchorPosition position) =>
        position is AnchorPosition.BottomLeft or AnchorPosition.BottomCenter
            or AnchorPosition.BottomRight;

    // Whether the block's left and right edge are on the page. The edge the block is aligned to is
    // compared with the room the page leaves, so a block that ends exactly on the page's edge is
    // never refused by the rounding of left + width.
    private bool FitsHorizontally(LayoutBox frame, double pageWidth, double left, double right)
    {
        switch (_block.Position)
        {
            case AnchorPosition.TopLeft or AnchorPosition.MiddleLeft or AnchorPosition.BottomLeft:
                return left >= 0 && left <= pageWidth - _block.Width;
            case AnchorPosition.TopRight or AnchorPosition.MiddleRight
                or AnchorPosition.BottomRight:
                return right <= pageWidth && _block.OffsetX <= frame.Right - _block.Width;
            default:
                return left >= 0 && left <= pageWidth - _block.Width;
        }
    }

    // The left and right edge of the block in the frame. A right position takes the right edge from
    // the frame and the left from it, so a block that ends exactly at the frame's edge has that
    // edge to the last bit, and a left position the other way round.
    private (double Left, double Right) Horizontal(LayoutBox frame)
    {
        var width = _block.Width;
        switch (_block.Position)
        {
            case AnchorPosition.TopLeft or AnchorPosition.MiddleLeft or AnchorPosition.BottomLeft:
                var left = frame.X + _block.OffsetX;
                return (left, left + width);
            case AnchorPosition.TopRight or AnchorPosition.MiddleRight
                or AnchorPosition.BottomRight:
                var right = frame.Right - _block.OffsetX;
                return (right - width, right);
            default:
                var centred = frame.X + (frame.Width - width) / 2;
                return (centred, centred + width);
        }
    }

    // A value that rounds to zero is written as 0: "-0" reads as a value off the page.
    private static string Pt(double value)
    {
        var text = value.ToString("0.##", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    private InvalidOperationException Outside(
        LayoutBox page, double left, double right, double? top, double? bottom, string tail)
    {
        var vertical = (top, bottom) switch
        {
            ({ } t, { } b) => $"its top edge is at {Pt(t)} and its bottom edge at {Pt(b)}",
            ({ } t, null) => $"its top edge is at {Pt(t)}",
            (null, { } b) => $"its bottom edge is at {Pt(b)}",
            _ => "its vertical extent is not known yet",
        };
        var frame = _block.RelativeTo == AnchorFrame.Page ? "page" : "content area";
        return new InvalidOperationException(
            $"{Name} ({_block.Position} of the {frame}, offsets {Pt(_block.OffsetX)} and " +
            $"{Pt(_block.OffsetY)}, width {Pt(_block.Width)}) lies outside the {Pt(page.Width)} " +
            $"by " +
            $"{Pt(page.Height)} point page: it spans x {Pt(left)} to {Pt(right)}, and " +
            $"{vertical}. " +
            "A block must lie wholly on the page, because a reader may discard content outside " +
            "the " +
            "page (ISO 32000-2, 14.11.2.1). " + tail);
    }

    /// <summary>
    /// Lays the elements out, finds the block's position on the page it is on and answers with a
    /// box of no height, so that the cursor does not move. Throws
    /// <see cref="InvalidOperationException"/> when an element is taller than the page or any part
    /// of the box lies outside the page.
    /// </summary>
    public LayoutResult Layout(LayoutContext context)
    {
        if (_children.Length != _block.Content.Count) _children = BuildChildren();
        if (_boxes.Length != _children.Length) _boxes = new LayoutBox[_children.Length];

        var frame = _block.RelativeTo == AnchorFrame.Page ? _page : _contentArea;
        var (left, right) = Horizontal(frame);
        var position = _block.Position;
        var fitsHorizontally = FitsHorizontally(frame, _page.Width, left, right);

        // A block that fits can still be a rounding step off the page edge it is meant to touch, so
        // the position is clamped to the page once the test has passed.
        if (fitsHorizontally) left = Math.Clamp(left, 0, _page.Width - _block.Width);

        // A top position knows where the block starts before it is laid out. The others need its
        // height, so the elements are laid out once at the top to measure it and again where they
        // go.
        double top;
        double height;
        bool fits;
        if (IsTop(position))
        {
            top = frame.Y + _block.OffsetY;
            height = Stack(context, left, top);
            fits = top <= _page.Height - height;
        }
        else
        {
            height = Stack(context, left, 0);
            if (IsBottom(position))
            {
                top = frame.Bottom - _block.OffsetY - height;
                fits = _block.OffsetY <= frame.Bottom - height;
            }
            else
            {
                top = frame.Y + (frame.Height - height) / 2;
                fits = top >= 0 && top <= _page.Height - height;
            }

            if (fits) top = Math.Clamp(top, 0, _page.Height - height);
            Stack(context, left, top);
        }

        // Each side is tested against the page with the value the block is placed by: the distance
        // from an edge is compared with the room left, never a recomputed sum of the position and
        // the size, which can round to a step past the page edge it was meant to touch.
        var bottom = top + height;
        if (!(fitsHorizontally && fits))
            throw Outside(
                _page, left, right, top, bottom,
                "The layout has already run, so this document cannot be saved again; create a " +
                "new " +
                "Document and move or narrow the block.");

        _box = new LayoutBox(left, top, _block.Width, height);
        _laidOut = true;
        return LayoutResult.Full(context.Area.WithHeight(0));
    }

    // Lays every element out from top, in the block's width, and returns the height they take. Each
    // element is offered what the page has left under the ones before it, so one that is taller
    // than that is refused here instead of being split.
    private double Stack(LayoutContext context, double left, double top)
    {
        var used = 0.0;
        for (var i = 0; i < _children.Length; i++)
        {
            if (i > 0) used += GapAfter(_block.Content[i - 1]);

            var room = _page.Height - used;
            var area = new LayoutBox(left, top + used, _block.Width, room);
            var answer = room > 0
                ? _children[i].Layout(new LayoutContext(area)
                {
                    BreakLongWordsAtPlaces = context.BreakLongWordsAtPlaces,
                })
                : LayoutResult.Nothing();
            if (answer.Status != LayoutResult.Outcome.Full)
                throw new InvalidOperationException(
                    $"{Name} holds an element that does not fit in the room the page has left " +
                    $"under the " +
                    $"elements above it (element {i.ToString(CultureInfo.InvariantCulture)} of " +
                    $"the " +
                    $"block; the elements above it and their gaps take {Pt(used)} pt of the " +
                    $"{Pt(_page.Height)} pt page). A block does not split, so its elements have " +
                    $"to fit " +
                    "the page height together. The layout has already run, so this document " +
                    "cannot be " +
                    "saved again; create a new Document and shorten the element or the elements " +
                    "above it.");

            _boxes[i] = answer.OccupiedArea!.Value;
            used = _boxes[i].Bottom - top;
        }

        return used;
    }

    private static double GapAfter(object element) => element switch
    {
        Paragraph paragraph => paragraph.SpaceAfter,
        LineSeparator separator => separator.SpaceAfter,
        LayoutImage image => image.SpaceAfter,
        _ => 0,
    };

    // The anchors of the elements, as the document reports them from a top-level element: the
    // renderer of each that holds one reports where it was laid out.
    void IPlacementSource.ReportPlacements(PlacementSink sink)
    {
        if (!_laidOut) return;
        foreach (var child in _children)
            if (child is IPlacementSource source)
                source.ReportPlacements(sink);
    }

    public void Draw(DrawContext ctx)
    {
        if (!_laidOut) return;

        var artifact = _block.IsArtifact;
        var canvas = ctx.Canvas;
        var tagged = ctx.Tagged;

        // An artifact block draws through a context that reads as untagged, so none of its elements
        // writes a marked-content id or a structure element inside the one artifact it opens.
        var inner = artifact ? ctx.WithoutTagging() : ctx;
        if (artifact && tagged) canvas.BeginArtifactMarkedContent();

        // Several elements are one Div, registered once its children are in; one element is
        // registered by its own renderer, as it would be in the flow.
        PdfStructElem? group =
            !artifact && tagged && _children.Length > 1 ? new PdfStructElem("Div") : null;
        foreach (var child in _children)
        {
            switch (child)
            {
                case ParagraphRenderer paragraph:
                    paragraph.ParentStructElem = group;
                    break;
                case LayoutImageRenderer image:
                    image.ParentStructElem = group;
                    break;
            }

            child.Draw(inner);
        }

        if (artifact && tagged) canvas.EndMarkedContent();
        if (group is { Children.Count: > 0 }) ctx.RegisterStructElemTree(group);
    }
}
