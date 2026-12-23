// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>Renders a <see cref="LineSeparator"/> as a horizontal rule spanning the content width.</summary>
/// <remarks>
/// Does not split. A line width that is not finite or is negative, an inset that is not
/// finite and a colour channel that is not finite are refused from <see cref="Layout"/>.
/// </remarks>
public sealed class LineSeparatorRenderer : IRenderer, ISpaceAfterSource
{
    private readonly LineSeparator _sep;
    private LayoutBox _occupied;

    /// <summary>Creates a renderer for the given line separator.</summary>
    /// <remarks>
    /// A null <paramref name="sep"/> is refused here.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sep"/> is <see langword="null"/>.
    /// </exception>
    public LineSeparatorRenderer(LineSeparator sep)
    {
        ArgumentNullException.ThrowIfNull(sep);
        _sep = sep;
    }

    // Explicit, because a public renderer would otherwise gain a public member. The gap belongs to
    // the element, so a renderer added through Document.Add(IRenderer) honours it as well.
    double ISpaceAfterSource.SpaceAfter => _sep.SpaceAfter;

    /// <summary>Reserves the separator's line width plus margins and reports the occupied region.</summary>
    /// <remarks>
    /// This renderer does not split. It refuses the line width, the insets and the colour itself,
    /// in that order. When the document calls this method, the refusal reaches you from the save.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <see cref="LineSeparator.LineWidth"/> is not finite or is negative, an edge of
    /// <see cref="LineSeparator.Margins"/> is not finite, or a channel of
    /// <see cref="LineSeparator.Color"/> is not finite. The message names the line separator and
    /// the value.
    /// </exception>
    public LayoutResult Layout(LayoutContext ctx)
    {
        // A non-finite width reaches the stream as "NaN w", and carries into the line's own
        // coordinates as "10 NaN m" and "290 NaN l". Zero is fine: "0 w" asks for the thinnest
        // line the device renders.
        LayoutValidation.ValidateLineWidth(_sep.LineWidth, "A line separator");
        LayoutValidation.ValidateInsets(_sep.Margins, "A line separator");
        LayoutValidation.ValidateColor(_sep.Color, "A line separator", "colour");

        var totalHeight = _sep.Margins.Top + _sep.LineWidth + _sep.Margins.Bottom;
        if (ctx.Area.Height + ctx.FitSlack < totalHeight) return LayoutResult.Nothing();
        _occupied = ctx.Area.WithHeight(totalHeight);
        return LayoutResult.Full(_occupied);
    }

    /// <summary>Strokes the separator line at the configured colour and width.</summary>
    /// <remarks>See <see cref="IRenderer.Draw"/>.</remarks>
    /// <inheritdoc cref="IRenderer.Draw" path="/exception"/>
    public void Draw(DrawContext ctx)
    {
        var (x, y, w, h) = ctx.ToPdfRect(_occupied);
        var lineY = y + _sep.Margins.Bottom + _sep.LineWidth / 2;
        if (ctx.Tagged) ctx.Canvas.BeginArtifactMarkedContent();
        ctx.Canvas
            .SetStrokeColorRgb(_sep.Color.R, _sep.Color.G, _sep.Color.B)
            .SetLineWidth(_sep.LineWidth)
            .MoveTo(x, lineY)
            .LineTo(x + w, lineY)
            .Stroke();
        if (ctx.Tagged) ctx.Canvas.EndMarkedContent();
    }
}
