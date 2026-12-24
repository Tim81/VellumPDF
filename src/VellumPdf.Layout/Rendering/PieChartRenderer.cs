// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>Renders a <see cref="PieChart"/> as a set of filled Bézier-approximated wedges.</summary>
/// <remarks>Does not split. The chart's refusals are raised from <see cref="Layout"/>; see
/// <see cref="PieChart"/>.</remarks>
public sealed class PieChartRenderer : IRenderer, ISpaceAfterSource
{
    // See Draw: the magnitude of a start angle from which it is reduced to a full turn.
    private const double NormaliseStartAngleFrom = 1e12;

    // How far the curve AppendArc writes reaches from the centre, as a multiple of the radius. It
    // cuts a sweep into segments of 90 degrees or less with control points at 4/3 tan(delta/4); at 90
    // degrees |B(t)| is largest near t = 0.21 and 0.79, at 1.00027253, and less for a narrower one.
    private const double ArcReach = 1.000273;

    // The miter limit a page starts with (ISO 32000-2, 8.4.3.5). Draw sets neither it nor the join.
    private const double DefaultMiterLimit = 10;

    private readonly PieChart _chart;
    private LayoutBox _occupied;

    internal PieChart Element => _chart;

    // The diameter actually used to place and draw the chart, computed once in Layout from
    // _chart.Diameter and the area Layout was handed. See the clamp in Layout for why it is
    // measured against that area rather than against the width left after deflating the
    // chart's own margins.
    private double _placementDiameter;

    /// <summary>Creates a renderer for the given pie chart.</summary>
    /// <remarks>
    /// A null <paramref name="chart"/> is refused here.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="chart"/> is <see langword="null"/>.
    /// </exception>
    public PieChartRenderer(PieChart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        _chart = chart;
    }

    // Explicit, because a public renderer would otherwise gain a public member. The gap belongs to
    // the element, so a renderer added through Document.Add(IRenderer) honours it as well.
    double ISpaceAfterSource.SpaceAfter => _chart.SpaceAfter;

    /// <summary>Validates the slices, reserves the chart diameter plus margins, and reports the occupied region.</summary>
    /// <remarks>
    /// This renderer does not split. A chart taller than the area returns
    /// <see cref="LayoutResult.Outcome.Nothing"/>, and the document's save then throws
    /// <see cref="InvalidOperationException"/> saying the element is too tall to fit. This method
    /// raises the chart's refusals itself. When the document calls this method, they reach you from
    /// the save.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <see cref="PieChart.Slices"/>, <see cref="PieChart.Diameter"/>,
    /// <see cref="PieChart.StartAngle"/> or <see cref="PieChart.StrokeWidth"/> is refused;
    /// <c>ParamName</c> names the property.
    /// </exception>
    public LayoutResult Layout(LayoutContext ctx)
    {
        // Every refusal below named nameof(_chart), a private field of this renderer, so the
        // caller's ParamName read "_chart" -- a name that appears nowhere in their code (#481).
        // Each now names the property of PieChart that the caller actually set.
        if (_chart.Slices.Count == 0)
            throw new ArgumentException(
                "A pie chart must have at least one slice.", nameof(PieChart.Slices));

        var total = 0.0;
        foreach (var slice in _chart.Slices)
        {
            if (!double.IsFinite(slice.Value) || slice.Value < 0)
                throw new ArgumentException(
                    FormattableString.Invariant(
                $"Pie slice values must be finite and non-negative (was {slice.Value})."),
                    nameof(PieChart.Slices));
            total += slice.Value;
        }

        // Each slice is finite, but two of 1e308 sum to +Infinity, and every wedge's sweep is then
        // value / Infinity = 0: the chart has no curves. The file is valid, so it is kept;
        // PieChart.Slices says not to pass it.

        if (total <= 0)
            throw new ArgumentException(
                "The sum of pie slice values must be positive.", nameof(PieChart.Slices));

        if (!double.IsFinite(_chart.Diameter) || _chart.Diameter <= 0)
            throw new ArgumentException(
                FormattableString.Invariant(
                $"Pie chart diameter must be a positive finite number (was {_chart.Diameter})."),
                nameof(PieChart.Diameter));
        if (!double.IsFinite(_chart.StartAngle))
            throw new ArgumentException(
                FormattableString.Invariant(
                $"Pie chart start angle must be a finite number (was {_chart.StartAngle})."),
                nameof(PieChart.StartAngle));
        if (!double.IsFinite(_chart.StrokeWidth) || _chart.StrokeWidth < 0)
            throw new ArgumentException(
                FormattableString.Invariant(
                $"Pie chart stroke width must be a non-negative finite number (was {_chart.StrokeWidth})."),
                nameof(PieChart.StrokeWidth));

        // Clamp against the area Layout was handed, not against the width left after deflating
        // the chart's own margins. PieChart.Margins defaults to EdgeInsets(6), and a Diameter 300
        // chart with those defaults spans exactly [50, 350] in a 300pt content box today -- a
        // correct document. Clamping against the deflated 288pt would move it to [56, 344]
        // instead, which moves bytes a document that already fits has no reason to move. Guarded
        // on a positive width even though, unlike LayoutImageRenderer's own clamp, ctx.Area.Width
        // here is never deflated by this chart's own margins: ordinary positive margins cannot
        // make it non-positive when this renderer is reached through DocumentRenderer, whose
        // ValidateGeometry already refuses horizontal margins that reach the page width. The guard
        // stays regardless, because PieChartRenderer and LayoutContext are both public, and a
        // caller can lay this renderer out directly against an area DocumentRenderer would never
        // hand it.
        _placementDiameter = ctx.Area.Width > 0
            ? Math.Min(_chart.Diameter, ctx.Area.Width)
            : _chart.Diameter;

        // This bounds the placement, not the emitted geometry, which overshoots it in two
        // independent ways this clamp does not attempt to absorb. AppendArc's control points
        // overshoot the true arc: measured at diameter 300 in a 300pt box with one slice, the
        // operand extent spans 1.000 times the diameter at the default start angle and, over every
        // start angle, as much as 1.14237 times it, near a start angle of 0.5046. And the drawn
        // curve itself bulges past the nominal radius, by up to 1.00027253 times it (measured by
        // evaluating the emitted cubics at 2,048 points per segment), 0.0409pt of x beyond the
        // nominal edge at this diameter. Shrinking the chart to absorb either figure is left to
        // the caller's own margin.
        var totalHeight = _placementDiameter + _chart.Margins.Vertical;
        if (ctx.Area.Height + ctx.FitSlack < totalHeight) return LayoutResult.Nothing();

        _occupied = ctx.Area.WithHeight(totalHeight);
        return LayoutResult.Full(_occupied);
    }

    /// <summary>Fills each wedge, optionally stroking separators. In a tagged document the chart is a Figure, or an artifact when <c>Decorative</c> is set.</summary>
    /// <remarks>See <see cref="IRenderer.Draw"/>. In a tagged document the Figure's
    /// <see cref="PdfStructElem.BoundingBox"/> is a square about the centre that holds the circle and,
    /// when <see cref="PieChart.StrokeColor"/> is set, the stroke, with the miter tips of the wedges at
    /// the centre. The tips are worked out for the miter join and the miter limit of 10 that a page
    /// starts with. A line join or miter limit set earlier on the canvas is not read, so under a limit
    /// above 10 a narrow wedge's tip can pass the box. The box is not set while a transform from
    /// <c>PdfCanvas.Concat</c> applies to the canvas.</remarks>
    /// <exception cref="ArgumentException">
    /// A slice or stroke colour with a <c>NaN</c> or infinite channel is refused by <see cref="VellumPdf.Canvas.PdfCanvas"/> where it
    /// is written (<c>ParamName</c> is null). It is written only for a slice with a positive angle.
    /// </exception>
    public void Draw(DrawContext ctx)
    {
        var area = _occupied.Deflate(_chart.Margins);
        var xOff = _chart.Alignment switch
        {
            HorizontalAlignment.Center => (area.Width - _placementDiameter) / 2,
            HorizontalAlignment.Right => area.Width - _placementDiameter,
            _ => 0,
        };

        // Layout reserves exactly _placementDiameter + margins, so the deflated area height
        // equals _placementDiameter -- not necessarily _chart.Diameter, which the clamp in
        // Layout may have shrunk to fit the area -- and the circle is centred horizontally
        // within the content width. Reserving the unclamped Diameter here would hold vertical
        // space nothing draws in.
        var (areaX, y, _, _) = ctx.ToPdfRect(area);
        var (boxX, _, _, _) = ctx.ToPdfRect(_occupied);

        // Clamping the diameter is not sufficient on its own. The offset above is measured inside
        // the area the chart's own margins deflate, so a circle as wide as the content box is then
        // pushed out of it by a margin on whichever side the alignment favours: measured on a
        // 400x900pt page with 50pt margins and the chart's default 6pt, a Diameter 300 circle in
        // the [50, 350] box ran to [56, 356] under Left and [44, 344] under Right, and on a
        // 454.4pt page with a 1.2pt document margin each of those was 4.8pt off the page itself.
        //
        // So the position is clamped into the content box rather than the alignment being measured
        // against a different width. That distinction is what keeps a chart that already fits from
        // moving: a Diameter of 290 with the default margins sits at [56, 346], inside the box,
        // and switching the basis instead would have moved it to [50, 340]. The clamp cannot fire
        // on a circle whose edges are already inside the box, by construction. It is skipped
        // entirely when the diameter is wider than the box, which only the non-positive-width
        // branch in Layout can leave behind, since Math.Clamp requires its bounds in order.
        // The difference is parenthesised for the reason written out in LayoutImageRenderer's own
        // clamp: left-associated, (boxX + _occupied.Width) - _placementDiameter cancels
        // catastrophically when the circle nearly fills the box and can land below boxX, which
        // hands Math.Clamp a maximum below its minimum. Taking the difference first cannot.
        var left = areaX + xOff;
        if (_placementDiameter <= _occupied.Width)
            left = Math.Clamp(left, boxX, boxX + (_occupied.Width - _placementDiameter));

        var radius = _placementDiameter / 2;
        var cx = left + radius;
        var cy = y + radius;

        // Single pass: total magnitude, count of drawable (non-zero) slices, and the lone
        // colour to use when only one slice is drawable.
        var total = 0.0;
        var drawable = 0;
        var soleColor = ColorRgb.Black;
        foreach (var slice in _chart.Slices)
        {
            total += slice.Value;
            if (slice.Value > 0)
            {
                drawable++;
                soleColor = slice.Color;
            }
        }

        var canvas = ctx.Canvas;

        // Tagged PDF: a data-bearing chart is a Figure with alternate text (mirrors
        // LayoutImageRenderer); a chart flagged Decorative is an artifact the structure
        // tree omits, so assistive technology skips it.
        var mcid = -1;
        if (ctx.Tagged)
        {
            if (_chart.Decorative)
                canvas.BeginArtifactMarkedContent();
            else
                mcid = canvas.BeginMarkedContent("Figure");
        }

        // Save/restore so the fill colour, stroke colour and line width set below do not
        // leak into content drawn by later elements on the same page.
        canvas.SaveState();

        var strokeColor = _chart.StrokeColor;
        if (strokeColor is { } stroke)
            canvas.SetStrokeColorRgb(stroke.R, stroke.G, stroke.B).SetLineWidth(_chart.StrokeWidth);

        void Paint()
        {
            if (strokeColor.HasValue) canvas.FillAndStroke(); else canvas.Fill();
        }

        var direction = _chart.Clockwise ? -1.0 : 1.0;
        // A start angle of 1e12 or more is reduced to a full turn before any sweep is added. Doubles
        // near 1e16 are further apart than a wedge's sweep, so adding one to such an angle loses it and
        // the wedges overlap or collapse (#546). The remainder is exact. A smaller angle is left as it
        // was, so that every kept input writes the bytes 2.3.3 wrote.
        var angle = Math.Abs(_chart.StartAngle) >= NormaliseStartAngleFrom
            ? _chart.StartAngle % (2 * Math.PI)
            : _chart.StartAngle;

        // A lone drawable slice spans the whole circle; a 360° wedge has coincident radial
        // edges that show as a seam when stroked, so draw a seamless circle instead.
        if (drawable == 1)
        {
            canvas.SetFillColorRgb(soleColor.R, soleColor.G, soleColor.B)
                  .MoveTo(cx + (radius * Math.Cos(angle)), cy + (radius * Math.Sin(angle)))
                  .AppendArc(cx, cy, radius, angle, angle + (direction * 2 * Math.PI))
                  .ClosePath();
            Paint();
        }
        else
        {
            foreach (var slice in _chart.Slices)
            {
                if (slice.Value <= 0) continue; // zero-value slices contribute no wedge

                var endAngle = angle + (direction * 2 * Math.PI * (slice.Value / total));
                canvas.SetFillColorRgb(slice.Color.R, slice.Color.G, slice.Color.B)
                      .MoveTo(cx, cy)
                      .LineTo(cx + (radius * Math.Cos(angle)), cy + (radius * Math.Sin(angle)))
                      .AppendArc(cx, cy, radius, angle, endAngle)
                      .ClosePath();
                Paint();

                angle = endAngle;
            }
        }

        canvas.RestoreState();

        if (ctx.Tagged)
        {
            canvas.EndMarkedContent();

            if (mcid >= 0)
            {
                var half = BoxHalfSide(radius, total, drawable);
                var alt = _chart.AltText ?? BuildAltText(total);
                // The composed text names the slices by their labels; with no label that holds text it
                // says nothing about this chart (#583).
                if (_chart.AltText is null
                        ? _chart.Slices.All(s => string.IsNullOrWhiteSpace(s.Label))
                        : string.IsNullOrWhiteSpace(alt))
                    FigureTextDiagnostics.ReportPieChart(ctx.Diagnostics, _chart);
                ctx.RegisterStructElem(new PdfStructElem("Figure")
                {
                    Mcid = mcid,
                    AltText = alt,
                    BoundingBox = ctx.ElementBox(cx - half, cy - half, cx + half, cy + half),
                });
            }
        }
    }

    // How far the painted chart reaches from its centre: the curve, and with a stroke also the
    // corners where the stroke joins.
    private double BoxHalfSide(double radius, double total, int drawable)
    {
        var curve = radius * ArcReach;
        if (_chart.StrokeColor is null) return curve;

        var halfWidth = _chart.StrokeWidth / 2;
        if (drawable == 1) return curve + halfWidth; // a circle, with no radius and so no corner

        // A radius meets the arc at a right angle, so the miter corner there lies half the width
        // beyond the rim and half the width beside the radius.
        var reach = Math.Max(curve + halfWidth, double.Hypot(radius + halfWidth, halfWidth));

        foreach (var slice in _chart.Slices)
        {
            if (slice.Value <= 0) continue;

            // Two radii meet at the centre. The miter there is 1 / sin(angle / 2) widths long, above
            // 180 degrees too, and past the limit it is cut off to a bevel (8.4.3.4).
            var sine = Math.Sin(Math.PI * (slice.Value / total));
            if (sine > 0 && 1 / sine <= DefaultMiterLimit)
                reach = Math.Max(reach, halfWidth / sine);
        }

        return reach;
    }

    /// <summary>
    /// Composes alternate text from the slice labels and their share of the total.
    /// Falls back to "Pie chart" when no slice carries a label.
    /// </summary>
    private string BuildAltText(double total)
    {
        var parts = new List<string>();
        foreach (var slice in _chart.Slices)
        {
            if (string.IsNullOrEmpty(slice.Label)) continue;
            var percent = Math.Round(slice.Value / total * 100);
            // No invariant wrapper here, unlike the exception messages above: percent is rounded
            // to a whole number, so it carries no decimal separator to vary.
            parts.Add($"{slice.Label} {percent}%");
        }

        return parts.Count == 0 ? "Pie chart" : "Pie chart: " + string.Join(", ", parts);
    }
}
