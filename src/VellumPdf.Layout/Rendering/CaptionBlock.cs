// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// A caption laid out by the element that owns it: the paragraph of its text, where it sits, and
/// the space it reserves. The table, list and image renderers each hold one per placed piece that
/// shows the caption, and draw it from their own <c>Draw</c>, so a caption is drawn wherever the
/// renderer is reached from, including from a renderer of a caller's that forwards to it.
/// </summary>
internal sealed class CaptionBlock
{
    private readonly ParagraphRenderer _renderer;
    private readonly bool _atPlaces;
    private readonly bool _ownRunSpaces;

    private CaptionBlock(Caption caption, ParagraphRenderer renderer, double x, double width, double height, bool atPlaces,
        bool ownRunSpaces)
    {
        Caption = caption;
        _renderer = renderer;
        X = x;
        Width = width;
        Height = height;
        _atPlaces = atPlaces;
        _ownRunSpaces = ownRunSpaces;
    }

    internal Caption Caption { get; }

    internal double X { get; }

    internal double Width { get; }

    /// <summary>The height of the caption's lines.</summary>
    internal double Height { get; }

    /// <summary>The top of the caption, once <see cref="PlaceAt"/> has run.</summary>
    internal double Y { get; private set; }

    /// <summary>The space the caption takes beside the element: its height and its gap.</summary>
    internal double Reserve => Height + Caption.Spacing;

    internal LayoutBox Box => new(X, Y, Width, Height);

    /// <summary>How far the font bounding boxes of the lines reach above and below <see cref="Box"/>.</summary>
    internal (double Above, double Below) Overhang => _renderer.FontBoxOverhang();

    /// <summary>
    /// Lays the caption out in <paramref name="width"/> and answers its height, or null when its
    /// lines do not fit <paramref name="room"/> or the width leaves it none.
    /// </summary>
    internal static CaptionBlock? Measure(
        Caption caption, double x, double width, double room, bool atPlaces, bool ownRunSpaces)
    {
        if (!(width > 0) || !(room > 0)) return null;

        // A counted caption is laid out with its number, in every piece and every twin of its
        // element, because the table is per save and keyed by the caption, not by a renderer.
        var body = ListLayoutRun.Current?.CaptionNumbers?.BodyOf(caption) ?? caption.Body;
        var renderer = new ParagraphRenderer(body) { RunOwner = "A caption run", ElementLanguage = caption.Language };
        var answer = renderer.Layout(Context(new LayoutBox(x, 0, width, room), atPlaces, ownRunSpaces));
        if (answer.Status != LayoutResult.Outcome.Full) return null;

        return new CaptionBlock(caption, renderer, x, width, answer.OccupiedArea!.Value.Height, atPlaces, ownRunSpaces);
    }

    private static LayoutContext Context(LayoutBox area, bool atPlaces, bool ownRunSpaces) =>
        new(area) { BreakLongWordsAtPlaces = atPlaces, KeepSpacesInTheirRun = ownRunSpaces };

    /// <summary>
    /// Lays the lines out again with their top at <paramref name="y"/>. The area offered is taller
    /// than the lines, so a rounding step cannot drop one.
    /// </summary>
    internal CaptionBlock PlaceAt(double y)
    {
        Y = y;
        var answer = _renderer.Layout(Context(new LayoutBox(X, y, Width, Height * 2 + 100), _atPlaces, _ownRunSpaces));
        if (answer.Status != LayoutResult.Outcome.Full)
            throw new InvalidOperationException("A caption that fitted was not placed again; this is a defect in the layout.");
        return this;
    }

    internal void ReportPlacements(PlacementSink sink) => ((IPlacementSource)_renderer).ReportPlacements(sink);

    /// <summary>
    /// Draws the caption. A tagged document gets a Caption element holding a P, which is added to
    /// <paramref name="container"/> and returned. With a null <paramref name="container"/> the
    /// element is only returned; no caller registers it now, and the untagged path passes null.
    /// </summary>
    internal PdfStructElem? Draw(DrawContext ctx, PdfStructElem? container)
    {
        PdfStructElem? element = null;
        if (ctx.Tagged)
            element = new PdfStructElem("Caption");

        _renderer.StructType = "P";
        _renderer.ParentStructElem = element;
        _renderer.Draw(ctx);
        _renderer.ParentStructElem = null;

        if (container is not null && element is not null) container.AddChild(element);
        return element;
    }
}
