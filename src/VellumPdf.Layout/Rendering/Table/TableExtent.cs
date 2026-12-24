// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering.Table;

/// <summary>
/// The rectangle that holds what one piece of a table draws on its page, in layout coordinates (y down): its
/// cells, its caption, and any line of text that reaches past them (#587; ISO 32000-1, Table 344: the box
/// encloses the visible content). Borders and backgrounds are artifacts and are not counted.
/// </summary>
/// <remarks>One instance per <c>Draw</c> call, so nothing of it outlives the page (#894).</remarks>
internal sealed class TableExtent
{
    private double _left = double.PositiveInfinity;
    private double _top = double.PositiveInfinity;
    private double _right = double.NegativeInfinity;
    private double _bottom = double.NegativeInfinity;
    private bool _empty = true;

    // Takes any two opposite corners. Math.Min and Math.Max answer NaN for a NaN operand, which
    // DrawContext.ElementBox then turns into no box.
    internal void Add(double x1, double y1, double x2, double y2)
    {
        _empty = false;
        _left = Math.Min(_left, Math.Min(x1, x2));
        _top = Math.Min(_top, Math.Min(y1, y2));
        _right = Math.Max(_right, Math.Max(x1, x2));
        _bottom = Math.Max(_bottom, Math.Max(y1, y2));
    }

    // A piece of one line: as wide as its advance, as tall at its size as the bounding boxes of the
    // fonts that draw it.
    internal void AddText(double x, double width, double baseline, TextStyle style, string text)
    {
        var (ascent, descent) = BandFontExtent.Of(style, text);
        Add(x, baseline - ascent * style.FontSize, x + width, baseline + descent * style.FontSize);
    }

    // The box in default user space, or null when nothing was added or ElementBox gives none.
    internal VellumPdf.Document.PdfRectangle? Box(DrawContext ctx) =>
        _empty ? null : ctx.ElementBox(_left, ctx.ToPdfY(_bottom), _right, ctx.ToPdfY(_top));
}
