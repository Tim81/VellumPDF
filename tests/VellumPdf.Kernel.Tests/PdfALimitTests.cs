// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text;
using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Forms;
using VellumPdf.Graphics;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A real, a page side, a <c>q</c> nesting depth or a content name over a limit of ISO 19005-2, 6.1.13 is
/// refused by the save under a PDF/A-2 claim, before anything is written (#666).
/// </summary>
public sealed class PdfALimitTests
{
    private const double Over = 3.40300000000001e38;

    private static readonly PdfConformance[] PdfAClaimsUnderTest =
        [PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a];

    private static PdfRectangle Box => new(72, 600, 272, 620);

    private static void Draw(PdfDocument doc, Action<PdfCanvas> draw)
    {
        var canvas = new PdfCanvas(doc.AddPage());
        draw(canvas);
        canvas.Finish();
    }

    private static PdfLinkAnnotation DirectLink(PdfPage page, PdfRectangle rect, double left = 0, double top = 0) =>
        new() { Rect = rect, DestPage = page, DestLeft = left, DestTop = top };

    private static void Link(PdfDocument doc, PdfRectangle rect, double left = 0, double top = 0)
    {
        var page = doc.AddPage();
        doc.RegisterLinkAnnotation(page, DirectLink(page, rect, left, top));
    }

    private static void Outline(PdfDocument doc, double left, double top)
    {
        var page = doc.AddPage();
        doc.AddOutlineEntry(new PdfOutlineEntry { Title = "Chapter", DestPage = page, DestLeft = left, DestTop = top });
    }

    private static void Text(PdfDocument doc, PdfRectangle rect, double size = 12) =>
        doc.AddTextField(doc.AddPage(), "t", rect, "v", new FormFieldOptions { FontSize = size });

    // Each entry holds one value over a limit, from one public input.
    private static readonly IReadOnlyDictionary<string, Action<PdfDocument>> OverTheLimit =
        new Dictionary<string, Action<PdfDocument>>(StringComparer.Ordinal)
        {
            ["MoveTo"] = d => Draw(d, c => c.MoveTo(Over, 0)),
            ["LineTo"] = d => Draw(d, c => c.MoveTo(0, 0).LineTo(0, -Over)),
            ["CurveTo"] = d => Draw(d, c => c.MoveTo(0, 0).CurveTo(0, 0, 0, Over, 0, 0)),
            ["AppendArc"] = d => Draw(d, c => c.MoveTo(0, 0).AppendArc(Over, 0, 1, 0, 1)),
            ["Rectangle"] = d => Draw(d, c => c.Rectangle(0, 0, Over, 1)),
            ["Concat"] = d => Draw(d, c => c.Concat(1, 0, 0, 1, Over, 0)),
            ["SetLineWidth"] = d => Draw(d, c => c.SetLineWidth(Over)),
            ["SetMiterLimit"] = d => Draw(d, c => c.SetMiterLimit(Over)),
            ["SetStrokeColorRgb"] = d => Draw(d, c => c.SetStrokeColorRgb(Over, 0, 0)),
            ["SetFillColorRgb"] = d => Draw(d, c => c.SetFillColorRgb(0, Over, 0)),
            ["SetStrokeColorGray"] = d => Draw(d, c => c.SetStrokeColorGray(Over)),
            ["SetFillColorGray"] = d => Draw(d, c => c.SetFillColorGray(Over)),
            ["SetStrokeColorCmyk"] = d => Draw(d, c => c.SetStrokeColorCmyk(0, 0, 0, Over)),
            ["SetFillColorCmyk"] = d => Draw(d, c => c.SetFillColorCmyk(0, 0, Over, 0)),
            ["SetStrokeColor"] = d => Draw(d, c => c.SetStrokeColor(Over)),
            ["SetFillColor"] = d => Draw(d, c => c.SetFillColor(0, Over)),
            ["SetLineDash"] = d => Draw(d, c => c.SetLineDash([1, Over], 0)),
            ["SetLineDash-phase"] = d => Draw(d, c => c.SetLineDash([1], Over)),
            ["SetFillAlpha"] = d => Draw(d, c => c.SetFillAlpha(Over)),
            ["SetStrokeAlpha"] = d => Draw(d, c => c.SetStrokeAlpha(-Over)),
            ["PaintAxialGradient"] = d => Draw(d, c => c.PaintAxialGradient(0, 0, Over, 0, KernelColor.Black, KernelColor.White)),
            ["PaintAxialGradient-colour"] = d => Draw(d, c => c.PaintAxialGradient(0, 0, 1, 0, KernelColor.Black, new KernelColor(0, 0, Over))),
            ["PaintRadialGradient"] = d => Draw(d, c => c.PaintRadialGradient(0, 0, 0, 0, 0, Over, KernelColor.Black, KernelColor.White)),
            // The page's resources hold the gradient although the canvas was never finished.
            ["PaintAxialGradient-unfinished"] = d => new PdfCanvas(d.AddPage()).PaintAxialGradient(Over, 0, 1, 0, KernelColor.Black, KernelColor.White),
            ["SetFont"] = d => Draw(d, c => c.SetFont(new PdfFontResource(Standard14.Helvetica, "F1"), Over)),
            ["SetFontByName"] = d => Draw(d, c => c.SetFontByName("F1", -Over)),
            ["ShowTextAligned"] = d => Draw(d, c => c.SetFont(new PdfFontResource(Standard14.Helvetica, "F1"), 9).ShowTextAligned("x", Over, 0)),
            ["ShowGlyphsAligned"] = d => Draw(d, c => c.ShowGlyphsAligned([1], 0, 0, Over)),
            ["SetTextMatrix"] = d => Draw(d, c => c.SetTextMatrix(1, 0, 0, 1, 0, Over)),
            ["MoveTextPosition"] = d => Draw(d, c => c.MoveTextPosition(Over, 0)),
            ["SetCharSpacing"] = d => Draw(d, c => c.SetCharSpacing(Over)),
            ["SetWordSpacing"] = d => Draw(d, c => c.SetWordSpacing(Over)),
            ["SetTextRise"] = d => Draw(d, c => c.SetTextRise(Over)),
            ["SetHorizScaling"] = d => Draw(d, c => c.SetHorizScaling(Over)),
            ["SetTextLeading"] = d => Draw(d, c => c.SetTextLeading(Over)),
            ["q-29"] = d => Draw(d, c => PdfALimitCases.Nest(c, 29)),
            ["q-29-open"] = d => Draw(d, c =>
            {
                for (var i = 0; i < 29; i++)
                    c.SaveState();
            }),
            ["q-29-after-extra-Q"] = d => Draw(d, c =>
            {
                for (var i = 0; i < 10; i++)
                    c.RestoreState();
                PdfALimitCases.Nest(c, 29);
            }),
            ["SetFillColorSpace-name"] = d => Draw(d, c => c.SetFillColorSpace(new string('c', 128))),
            ["SetStrokeColorSpace-name"] = d => Draw(d, c => c.SetStrokeColorSpace(new string('c', 128))),
            ["SetFontByName-name"] = d => Draw(d, c => c.SetFontByName(new string('f', 128), 9)),
            ["SetFont-name"] = d => Draw(d, c => c.SetFont(new PdfFontResource(Standard14.Helvetica, new string('f', 128)), 9)),
            ["DoXObject-name"] = d => Draw(d, c => c.DoXObject(new string('x', 128))),
            ["link-llx"] = d => Link(d, new PdfRectangle(-Over, 0, 1, 1)),
            ["link-lly"] = d => Link(d, new PdfRectangle(0, -Over, 1, 1)),
            ["link-urx"] = d => Link(d, new PdfRectangle(0, 0, Over, 1)),
            ["link-ury"] = d => Link(d, new PdfRectangle(0, 0, 1, Over)),
            ["link-DestLeft"] = d => Link(d, Box, left: Over),
            ["link-DestTop"] = d => Link(d, Box, top: Over),
            ["outline-DestLeft"] = d => Outline(d, Over, 0),
            ["outline-DestTop"] = d => Outline(d, 0, -Over),
            ["field-llx"] = d => Text(d, new PdfRectangle(Over, 0, Over, 20)),
            ["field-ury"] = d => Text(d, new PdfRectangle(0, 0, 100, Over)),
            // Each corner is inside the range and the width written in /BBox is not.
            ["field-width"] = d => Text(d, new PdfRectangle(-3e38, 0, 3e38, 20)),
            ["field-size"] = d => Text(d, Box, Over),
            ["field-size-negative"] = d => Text(d, Box, -Over),
            ["field-size-no-area"] = d => Text(d, new PdfRectangle(0, 0, 0, 0), Over),
            ["choice-size"] = d => d.AddChoiceField(d.AddPage(), "c", Box, ["a"], fieldOptions: new FormFieldOptions { FontSize = Over }),
            ["button-size"] = d => d.AddPushButton(d.AddPage(), "b", Box, "v", new FormFieldOptions { FontSize = Over }),
            ["checkbox-size"] = d => d.AddCheckBox(d.AddPage(), "b", Box, true, new FormFieldOptions { FontSize = Over }),
            ["checkbox-rect"] = d => d.AddCheckBox(d.AddPage(), "b", new PdfRectangle(0, 0, Over, 20), true),
            ["radio-size"] = d =>
            {
                var page = d.AddPage();
                d.AddRadioButtonGroup("r", [new RadioOption(page, Box, "A")], "A", new FormFieldOptions { FontSize = Over });
            },
            ["radio-rect"] = d =>
            {
                var page = d.AddPage();
                d.AddRadioButtonGroup("r", [new RadioOption(page, Box, "A"), new RadioOption(page, new PdfRectangle(0, 0, Over, 9), "B")], "A");
            },
            ["page-narrow"] = d => d.AddPage(new PdfRectangle(0, 0, 2.99999, 100)),
            ["page-flat"] = d => d.AddPage(new PdfRectangle(0, 0, 100, 2.99999)),
            ["page-wide"] = d => d.AddPage(new PdfRectangle(0, 0, 14400.00001, 100)),
            ["page-tall"] = d => d.AddPage(new PdfRectangle(0, 0, 100, 14400.00001)),
            ["page-reversed"] = d => d.AddPage(new PdfRectangle(14400.00001, 100, 0, 0)),
            ["page-reversed-small"] = d => d.AddPage(new PdfRectangle(100, 2.99999, 0, 0)),
            ["page-offset"] = d => d.AddPage(new PdfRectangle(100.1, 0, 103.09999, 100)),
            ["page-zero"] = d => d.AddPage(new PdfRectangle(0, 0, 0, 100)),
            // Each corner rounds outwards, to a side of 14400.00001.
            ["page-rounded"] = d => d.AddPage(new PdfRectangle(-0.000005, 0, 14399.999995, 100)),
            ["page-corner-real"] = d => d.AddPage(new PdfRectangle(Over, 0, Over, 100)),
        };

    public static TheoryData<string, PdfConformance> OverCells()
    {
        var data = new TheoryData<string, PdfConformance>();
        foreach (var name in OverTheLimit.Keys)
        {
            foreach (var claim in Claims)
                data.Add(name, claim);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(OverCells))]
    public void AValueOverALimitIsRefusedUnderAPdfAClaimOnly(string name, PdfConformance claim)
    {
        var doc = NewDocument(claim);
        OverTheLimit[name](doc);
        using var ms = new MemoryStream();

        if (PdfAClaimsUnderTest.Contains(claim))
        {
            var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
            Assert.Contains("ISO 19005-2, 6.1.13", refusal.Message, StringComparison.Ordinal);
            Assert.Equal(0, ms.Length);

            // Nothing was written, so without the claim the same document saves.
            doc.Conformance = PdfConformance.None;
            doc.Save(ms);
        }
        else
        {
            doc.Save(ms);
        }

        Assert.NotEqual(0, ms.Length);
    }

    // Fails when the canvas gains a method that takes a number and has no case above.
    [Fact]
    public void EveryCanvasMethodThatTakesANumberHasAnOverLimitCase()
    {
        var numeric = typeof(PdfCanvas).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetParameters().Any(p => p.ParameterType == typeof(double)
                || p.ParameterType == typeof(KernelColor) || p.ParameterType == typeof(ReadOnlySpan<double>)))
            .Select(m => m.Name)
            .Distinct();

        Assert.All(numeric, method => Assert.Contains(method, OverTheLimit.Keys));
    }

    // ── The whole message of each kind of refusal ───────────────────────────────────────────

    private const string Real = "ISO 19005-2, 6.1.13 allows no real number larger in magnitude than 3.403E+38, so the saved file would not comply.";
    private const string Side = "The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows a page side of 3 to 14400 units, so the saved file would not comply.";
    private const string Claims2b = "The document claims PDF/A-2b, and ";
    private const string PageStays = " A page cannot be resized or removed, so a new size needs a new document.";
    private const string EntryStays = " It cannot be removed, so correct the value in a new document.";

    public static TheoryData<string, string> Messages() => new()
    {
        {
            "page-wide",
            $"Page 1 is 14400.00001 by 100 units. {Side} Choose a smaller page size, or set Conformance to None.{PageStays}"
        },
        {
            "page-narrow",
            $"Page 1 is 2.99999 by 100 units. {Side} Choose a larger page size, or set Conformance to None.{PageStays}"
        },
        {
            "page-corner-real",
            $"Page 1 has a media box with llx = 3.40300000000001E+38. {Claims2b}{Real} Use a smaller coordinate, or set Conformance to None.{PageStays}"
        },
        {
            "LineTo",
            $"Page 1 holds the number -3.40300000000001E+38 in the 'l' operator. {Claims2b}{Real} Draw the page again on a new PdfCanvas with a smaller number, or set Conformance to None."
        },
        {
            "SetFontByName",
            $"Page 1 holds the number -3.40300000000001E+38 in the 'Tf' operator. {Claims2b}{Real} Draw the page again on a new PdfCanvas with a smaller number, or set Conformance to None."
        },
        {
            "q-29",
            $"Page 1 nests q operators 29 deep. {Claims2b}ISO 19005-2, 6.1.13 allows q and Q to nest at most 28 deep, so the saved file would not comply. " +
            "Draw the page again on a new PdfCanvas, calling RestoreState before the next SaveState, or set Conformance to None."
        },
        {
            "DoXObject-name",
            $"Page 1 has the name '{new string('x', 40)}...' of 128 bytes in the 'Do' operator. {Claims2b}ISO 19005-2, 6.1.13 allows no name longer than 127 bytes, so the saved file would not comply. " +
            "Draw the page again on a new PdfCanvas with a shorter resource name, or set Conformance to None."
        },
        {
            "PaintAxialGradient",
            $"Page 1 has a gradient with the number 3.40300000000001E+38. {Claims2b}{Real} Use smaller gradient coordinates, radii and colour components, or set Conformance to None. Correct the values in a new document."
        },
        {
            "SetStrokeAlpha",
            $"Page 1 has an opacity of -3.40300000000001E+38. {Claims2b}{Real} Pass an opacity from 0 to 1, or set Conformance to None. Correct the value in a new document."
        },
        {
            "link-DestTop",
            $"Link 1 on page 1 has DestTop = 3.40300000000001E+38. {Claims2b}{Real} Use a smaller value, or set Conformance to None.{EntryStays}"
        },
        {
            "outline-DestTop",
            $"The outline entry 'Chapter' has DestTop = -3.40300000000001E+38. {Claims2b}{Real} Use a smaller value, or set Conformance to None.{EntryStays}"
        },
        {
            "field-size",
            $"The form field 't' has FontSize = 3.40300000000001E+38. {Claims2b}{Real} Use a smaller rectangle or font size, or set Conformance to None.{EntryStays}"
        },
        {
            "field-width",
            $"The form field 't' has rectangle width = 6E+38. {Claims2b}{Real} Use a smaller rectangle or font size, or set Conformance to None.{EntryStays}"
        },
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public void ARefusalSaysWhatWhyAndWhatToDo(string name, string message)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        OverTheLimit[name](doc);

        Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream())).Message);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2u, "PDF/A-2u")]
    [InlineData(PdfConformance.PdfA2a, "PDF/A-2a")]
    public void ARefusalNamesTheClaim(PdfConformance claim, string name)
    {
        var doc = NewDocument(claim);
        doc.AddPage(new PdfRectangle(0, 0, 20000, 842));

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.PrepareForSigning(new()));
        Assert.StartsWith($"Page 1 is 20000 by 842 units. The document claims {name}, and ISO 19005-2", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MoveTo")]
    [InlineData("q-29")]
    [InlineData("DoXObject-name")]
    public void ADocumentSavesUnderTheClaimOnceThePageIsDrawnAgain(string name)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        OverTheLimit[name](doc);
        using var ms = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        var canvas = new PdfCanvas(doc.Pages[0]);
        canvas.MoveTo(1, 1);
        canvas.Finish();
        doc.Save(ms);

        Assert.NotEqual(0, ms.Length);
    }

    // ── A value that was refused before keeps its exception ─────────────────────────────────

    [Fact]
    public void ANonFiniteValueBesideAnOverLimitOneKeepsItsException()
    {
        var link = NewDocument(PdfConformance.PdfA2b);
        var page = link.AddPage();
        link.RegisterLinkAnnotation(page, DirectLink(page, new PdfRectangle(double.NaN, 0, Over, 1)));
        Assert.Throws<ArgumentException>(() => link.Save(new MemoryStream()));

        var size = NewDocument(PdfConformance.PdfA2b);
        Text(size, new PdfRectangle(0, 0, Over, 20), double.NaN);
        Assert.Throws<InvalidOperationException>(() => size.Save(new MemoryStream()));

        var undrawable = NewDocument(PdfConformance.PdfA2b);
        undrawable.AddTextField(undrawable.AddPage(), "t", Box, "\u6F22", new FormFieldOptions { FontSize = Over });
        var refusal = Assert.Throws<ArgumentException>(() => undrawable.Save(new MemoryStream()));
        Assert.Equal("value", refusal.ParamName);
    }

    // ── veraPDF at the limit, and over it ───────────────────────────────────────────────────

    public static TheoryData<string> AtTheLimitNames() => [.. PdfALimitCases.AtTheLimit.Keys];

    [Theory]
    [MemberData(nameof(AtTheLimitNames))]
    public void AValueAtTheLimitBreaksNoRuleOfClause6_1_13(string name)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        PdfALimitCases.AtTheLimit[name](doc);
        var bytes = Save(doc);

        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, bytes), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    // The control: veraPDF reads each construct, since it fails the same input one step over the limit. The claim
    // is taken off so that the library writes the file, and the file is checked against the PDF/A-2b profile.
    // veraPDF does not report an undefined XObject name of 128 bytes, so DoXObject has no row.
    [Theory]
    [InlineData("MoveTo", "6.1.13-2")]
    [InlineData("PaintAxialGradient", "6.1.13-2")]
    [InlineData("PaintAxialGradient-unfinished", "6.1.13-2")]
    [InlineData("link-urx", "6.1.13-2")]
    [InlineData("outline-DestLeft", "6.1.13-2")]
    [InlineData("field-ury", "6.1.13-2")]
    [InlineData("SetFillColorSpace-name", "6.1.13-4")]
    [InlineData("SetFontByName-name", "6.1.13-4")]
    [InlineData("q-29", "6.1.13-8")]
    [InlineData("page-narrow", "6.1.13-11")]
    [InlineData("page-offset", "6.1.13-11")]
    [InlineData("page-rounded", "6.1.13-11")]
    public void VeraPdfFailsTheSameInputOverTheLimit(string name, string rule)
    {
        var doc = NewDocument(PdfConformance.None);
        OverTheLimit[name](doc);

        Assert.Contains(rule, Failed(PdfConformance.PdfA2b, Save(doc)));
    }

    // The construct of the at-limit files, so that a clean verdict is about the value and not its absence.
    [Theory]
    [InlineData("content-real", "340300000000000000000000000000000000000.0 -340300000000000000000000000000000000000.0 m")]
    [InlineData("name-Do", " Do\n")]
    [InlineData("q-28", "q\nq\n")]
    public void TheAtLimitCaseHoldsItsConstruct(string name, string content)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        PdfALimitCases.AtTheLimit[name](doc);

        Assert.Contains(content, Encoding.Latin1.GetString(doc.Pages[0].ContentBytes!), StringComparison.Ordinal);
    }

    // ── Every save path, setting and claim ──────────────────────────────────────────────────

    public static TheoryData<string, PdfConformance, SaveCall, SaveSettings> MatrixCells()
    {
        var data = new TheoryData<string, PdfConformance, SaveCall, SaveSettings>();
        foreach (var input in new[] { "MoveTo", "page-wide", "q-29", "DoXObject-name" })
        {
            foreach (var claim in SaveMatrix.Claims)
            {
                foreach (var call in SaveMatrix.KernelCalls)
                {
                    foreach (var setting in SaveMatrix.KernelSettings)
                        data.Add(input, claim, call, setting);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MatrixCells))]
    public Task EverySavePathRefusesUnderAPdfAClaimAndNoOther(
        string input, PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(
            c =>
            {
                var doc = new PdfDocument { Conformance = c, Language = "en-US" };
                doc.Info.Title = "Limits";
                OverTheLimit[input](doc);
                return doc;
            },
            claim,
            call,
            settings,
            outcome =>
            {
                var expected = SaveMatrix.ExpectedRefusal(claim, call, settings)
                    ?? (PdfAClaimsUnderTest.Contains(claim) ? typeof(InvalidOperationException) : null);
                Assert.Equal(expected, outcome.Refusal?.GetType());
                if (expected is not null)
                    Assert.Equal(0, outcome.BytesWritten);
            });

    [Fact]
    public void AForeignPageLeafIsReportedBeforeAPageSizeOverTheLimit()
    {
        foreach (var path in ForeignPageDocuments.Paths)
        {
            var d = ForeignPageDocuments.New(PdfConformance.PdfA2b, tagged: true);
            d.AddPage(new PdfRectangle(0, 0, 20000, 842));
            var (lender, lent) = ForeignPageDocuments.Lender(PdfConformance.PdfA2b, tagged: true);
            var leaf = new PdfStructElem("P") { Page = lent, Mcid = 0 };
            d.RegisterStructElem(leaf);

            var both = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(d, path));
            Assert.Contains("The page is not in this document's file", both.Message, StringComparison.Ordinal);

            leaf.Mcid = -1;
            var limit = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(d, path));
            Assert.Contains("6.1.13", limit.Message, StringComparison.Ordinal);
            GC.KeepAlive(lender);
        }
    }
}
