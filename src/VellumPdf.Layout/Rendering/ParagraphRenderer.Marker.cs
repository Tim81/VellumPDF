// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// What a list marker shows in place of text.
internal enum ListMarkerShape
{
    None,
    Disc,
    Circle,
    Square,
}

public sealed partial class ParagraphRenderer
{
    // The sizes of a path marker, as fractions of the font size: the advance it takes, how far
    // across the shape is, the line a circle is stroked with, and its centre above the baseline.
    internal const double ShapeAdvance = 0.35;
    private const double ShapeSize = 0.25;
    private const double ShapeStroke = 0.05;
    private const double ShapeCentre = 0.3;

    // Set on the marker of a list item that is not drawn as text. The paragraph's one run then
    // gives the style, and its text, where there is one, is the ActualText of a path.
    internal ListMarkerShape? Shape { get; init; }

    private void DrawShape(DrawContext ctx, ListMarkerShape shape)
    {
        if (shape == ListMarkerShape.None) return;

        var run = _para.Runs[0];
        var canvas = ctx.Canvas;
        var mcid = ctx.Tagged ? canvas.BeginMarkedContent(StructType, actualText: run.Text) : -1;

        if (_endLine > _startLine)
        {
            var size = run.Style.FontSize;
            var color = run.Style.Color;
            var x = _occupied.X + ShapeAdvance * size / 2;
            var y = ctx.ToPdfY(_occupied.Y) - size + ShapeCentre * size;
            var half = ShapeSize * size / 2;

            canvas.SaveState();
            switch (shape)
            {
                case ListMarkerShape.Square:
                    canvas.SetFillColorRgb(color.R, color.G, color.B)
                        .Rectangle(x - half, y - half, 2 * half, 2 * half)
                        .Fill();
                    break;
                case ListMarkerShape.Disc:
                    canvas.SetFillColorRgb(color.R, color.G, color.B);
                    CirclePath(canvas, x, y, half);
                    canvas.Fill();
                    break;
                default:
                    canvas.SetStrokeColorRgb(color.R, color.G, color.B).SetLineWidth(ShapeStroke * size);
                    CirclePath(canvas, x, y, half - ShapeStroke * size / 2);
                    canvas.Stroke();
                    break;
            }

            canvas.RestoreState();
        }

        if (mcid >= 0)
        {
            canvas.EndMarkedContent();
            AddStructElem(ctx, mcid);
        }
    }

    // Four Bezier quarters, counterclockwise from the point right of the centre.
    private static void CirclePath(PdfCanvas canvas, double x, double y, double r)
    {
        const double k = 0.5522847498;
        canvas.MoveTo(x + r, y)
            .CurveTo(x + r, y + r * k, x + r * k, y + r, x, y + r)
            .CurveTo(x - r * k, y + r, x - r, y + r * k, x - r, y)
            .CurveTo(x - r, y - r * k, x - r * k, y - r, x, y - r)
            .CurveTo(x + r * k, y - r, x + r, y - r * k, x + r, y)
            .ClosePath();
    }

    private void AddStructElem(DrawContext ctx, int mcid)
    {
        var elem = new PdfStructElem(StructType) { Mcid = mcid };
        if (ElementLanguage is not null)
            elem.Language = ElementLanguage;
        if (ParentStructElem is not null)
        {
            // Nested mode: add as child of the provided parent (table/list use case).
            ctx.StampStructElemPage(elem);
            ParentStructElem.AddChild(elem);
        }
        else
        {
            // Top-level mode: register at the document structure tree root.
            ctx.RegisterStructElem(elem);
        }
    }
}
