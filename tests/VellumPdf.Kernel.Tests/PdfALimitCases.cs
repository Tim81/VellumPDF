// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Forms;
using VellumPdf.Graphics;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// One document per public input that can hold a value limited by ISO 19005-2, 6.1.13 (#666), with the value at
/// the limit. Each uses public members only.
/// </summary>
internal static class PdfALimitCases
{
    internal const double Real = 3.403e38;

    /// <summary>Written as 3.403e38, although the double is above it.</summary>
    internal const double RoundsToReal = 3.4030000000000004e38;

    private static PdfRectangle Box => new(72, 600, 272, 620);

    private static void Draw(PdfDocument doc, Action<PdfCanvas> draw)
    {
        var canvas = new PdfCanvas(doc.AddPage());
        draw(canvas);
        canvas.Finish();
    }

    private static void Page(PdfDocument doc, double llx, double lly, double urx, double ury) =>
        doc.AddPage(new PdfRectangle(llx, lly, urx, ury));

    private static void Link(PdfDocument doc, PdfRectangle rect, double left, double top, string? uri = null)
    {
        var page = doc.AddPage();
        var link = new PdfLinkAnnotation
        {
            Rect = rect,
            Uri = uri,
            DestPage = uri is null ? page : null,
            DestLeft = left,
            DestTop = top,
            Contents = LinkContents(doc),
        };
        doc.RegisterLinkAnnotation(page, link);
        TagLink(doc, page, link);
    }

    // PDF/UA-1 refuses a link that no Link element references or that has no description, and a form
    // field with no Form element or no description (ISO 14289-1, 7.18.1, 7.18.4 and 7.18.5). Under
    // that claim only, the next three members add them.
    internal static string? LinkContents(PdfDocument doc) =>
        doc.Conformance == PdfConformance.PdfUA1 ? "A link" : null;

    internal static void TagLink(PdfDocument doc, PdfPage page, PdfLinkAnnotation link)
    {
        if (doc.Conformance != PdfConformance.PdfUA1)
            return;

        var element = new PdfStructElem("Link");
        element.AddLinkReference(page, link);
        doc.RegisterStructElem(element);
    }

    /// <summary>A described <c>Form</c> element for the field, or one for each of its radio buttons.</summary>
    internal static void TagField(PdfDocument doc, string name, params string[] exportValues)
    {
        if (doc.Conformance != PdfConformance.PdfUA1)
            return;

        foreach (var export in exportValues.Cast<string?>().DefaultIfEmpty())
        {
            var element = new PdfStructElem("Form") { AltText = name };
            if (export is null)
                element.AddFormFieldReference(name);
            else
                element.AddFormFieldReference(name, export);
            doc.RegisterStructElem(element);
        }
    }

    internal static readonly IReadOnlyDictionary<string, Action<PdfDocument>> AtTheLimit =
        new Dictionary<string, Action<PdfDocument>>(StringComparer.Ordinal)
        {
            ["content-real"] = d => Draw(d, c => c.MoveTo(Real, -Real).LineTo(RoundsToReal, 5).Stroke()),
            ["content-dash"] = d => Draw(d, c => c.SetLineDash([Real], 0)),
            ["content-matrix"] = d => Draw(d, c => c.Concat(Real, 0, 0, 1, 0, Real)),
            ["content-font-size"] = d => Draw(d, c => c.SetFontByName("F9", Real)),
            ["gradient-coordinates"] = d => Draw(d, c => c.PaintAxialGradient(0, 0, Real, -Real, KernelColor.Black, KernelColor.White)),
            ["gradient-radius"] = d => Draw(d, c => c.PaintRadialGradient(0, 0, 0, 1, 1, Real, KernelColor.Black, KernelColor.White)),
            ["gradient-colour"] = d => Draw(d, c => c.PaintAxialGradient(0, 0, 1, 1, new KernelColor(Real, 0, 0), KernelColor.White)),
            ["opacity"] = d => Draw(d, c => c.SetFillAlpha(Real).SetStrokeAlpha(Real)),
            ["q-28"] = d => Draw(d, c => Nest(c, 28)),
            ["q-28-after-extra-Q"] = d => Draw(d, c =>
            {
                for (var i = 0; i < 10; i++)
                    c.RestoreState();
                Nest(c, 28);
            }),
            ["name-cs"] = d => Draw(d, c => c.SetFillColorSpace(new string('c', 127))),
            ["name-CS"] = d => Draw(d, c => c.SetStrokeColorSpace(new string('c', 127))),
            ["name-Tf"] = d => Draw(d, c => c.SetFontByName(new string('f', 127), 9)),
            ["name-font-resource"] = d => Draw(d, c => c.SetFont(new PdfFontResource(Standard14.Helvetica, new string('f', 127)), 9)),
            ["name-Do"] = d => Draw(d, c => c.DoXObject(new string('x', 127))),
            ["name-Do-escaped"] = d => Draw(d, c => c.DoXObject(new string('#', 127))),
            ["link-rect"] = d => Link(d, new PdfRectangle(-Real, -Real, Real, Real), 0, 0, "http://x/"),
            ["link-destination"] = d => Link(d, Box, Real, RoundsToReal),
            ["link-destination-not-written"] = d => Link(d, Box, 1e39, 1e39, "http://x/"),
            ["outline"] = d =>
            {
                var page = d.AddPage();
                d.AddOutlineEntry(new PdfOutlineEntry { Title = "t", DestPage = page, DestLeft = Real, DestTop = RoundsToReal });
            },
            ["field-rect"] = d =>
            {
                d.AddTextField(d.AddPage(), "t", new PdfRectangle(0, 0, Real, 20), "v");
                TagField(d, "t");
            },
            ["field-size"] = d =>
            {
                d.AddTextField(d.AddPage(), "t", Box, "v", new FormFieldOptions { FontSize = Real });
                TagField(d, "t");
            },
            ["choice-size"] = d =>
            {
                d.AddChoiceField(d.AddPage(), "c", Box, ["a"], fieldOptions: new FormFieldOptions { FontSize = Real });
                TagField(d, "c");
            },
            ["button-size"] = d =>
            {
                d.AddPushButton(d.AddPage(), "b", Box, "v", new FormFieldOptions { FontSize = Real });
                TagField(d, "b");
            },
            ["checkbox-size"] = d =>
            {
                d.AddCheckBox(d.AddPage(), "b", Box, true, new FormFieldOptions { FontSize = Real });
                TagField(d, "b");
            },
            ["radio-size"] = d =>
            {
                var page = d.AddPage();
                d.AddRadioButtonGroup("r", [new RadioOption(page, Box, "A")], "A", new FormFieldOptions { FontSize = Real });
                TagField(d, "r", "A");
            },
            ["page-3"] = d => Page(d, 0, 0, 3, 3),
            ["page-14400"] = d => Page(d, 0, 0, 14400, 14400),
            ["page-reversed"] = d => Page(d, 14400, 14400, 0, 0),
            ["page-reversed-small"] = d => Page(d, 3, 3, 0, 0),
            ["page-offset"] = d => Page(d, 100.1, -7200, 103.1, 7200),
            ["page-rounded-to-3"] = d => Page(d, 0, 0, 2.999999, 14400.000001),
        };

    internal static void Nest(PdfCanvas canvas, int depth)
    {
        for (var i = 0; i < depth; i++)
            canvas.SaveState();
        for (var i = 0; i < depth; i++)
            canvas.RestoreState();
    }
}
