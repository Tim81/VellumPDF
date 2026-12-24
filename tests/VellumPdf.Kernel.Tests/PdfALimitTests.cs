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
/// A real, a page side, a <c>q</c> nesting depth or a content name over a limit of ISO 19005-2,
/// 6.1.13 is refused by the save under a PDF/A-2 claim, before anything is written (#666).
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

    private static PdfLinkAnnotation DirectLink(
        PdfPage page, PdfRectangle rect, double left = 0, double top = 0, string? contents = null) =>
        new() { Rect = rect, DestPage = page, DestLeft = left, DestTop = top, Contents = contents };

    private static void Link(PdfDocument doc, PdfRectangle rect, double left = 0, double top = 0)
    {
        var page = doc.AddPage();
        var link = DirectLink(page, rect, left, top, PdfALimitCases.LinkContents(doc));
        doc.RegisterLinkAnnotation(page, link);
        PdfALimitCases.TagLink(doc, page, link);
    }

    private static void Outline(PdfDocument doc, double left, double top)
    {
        var page = doc.AddPage();
        doc.AddOutlineEntry(new PdfOutlineEntry { Title = "Chapter", DestPage = page, DestLeft = left, DestTop = top });
    }

    private static void Text(PdfDocument doc, PdfRectangle rect, double size = 12)
    {
        doc.AddTextField(doc.AddPage(), "t", rect, "v", new FormFieldOptions { FontSize = size });
        PdfALimitCases.TagField(doc, "t");
    }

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
            ["choice-size"] = d =>
            {
                d.AddChoiceField(d.AddPage(), "c", Box, ["a"], fieldOptions: new FormFieldOptions { FontSize = Over });
                PdfALimitCases.TagField(d, "c");
            },
            ["button-size"] = d =>
            {
                d.AddPushButton(d.AddPage(), "b", Box, "v", new FormFieldOptions { FontSize = Over });
                PdfALimitCases.TagField(d, "b");
            },
            ["checkbox-size"] = d =>
            {
                d.AddCheckBox(d.AddPage(), "b", Box, true, new FormFieldOptions { FontSize = Over });
                PdfALimitCases.TagField(d, "b");
            },
            ["checkbox-rect"] = d =>
            {
                d.AddCheckBox(d.AddPage(), "b", new PdfRectangle(0, 0, Over, 20), true);
                PdfALimitCases.TagField(d, "b");
            },
            ["radio-size"] = d =>
            {
                var page = d.AddPage();
                d.AddRadioButtonGroup("r", [new RadioOption(page, Box, "A")], "A", new FormFieldOptions { FontSize = Over });
                PdfALimitCases.TagField(d, "r", "A");
            },
            ["radio-rect"] = d =>
            {
                var page = d.AddPage();
                d.AddRadioButtonGroup("r", [new RadioOption(page, Box, "A"), new RadioOption(page, new PdfRectangle(0, 0, Over, 9), "B")], "A");
                PdfALimitCases.TagField(d, "r", "A", "B");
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

    // Each page is drawn again on a new canvas with a plain line, or with q operators that stay
    // within the limit, in place of the refused content, and veraPDF reads the result.
    [Theory]
    [InlineData("MoveTo", "number")]
    [InlineData("SetFontByName-size", "number")]
    [InlineData("q-29", "q")]
    [InlineData("SetFillColorSpace-name", "cs")]
    [InlineData("SetStrokeColorSpace-name", "CS")]
    [InlineData("SetFontByName-name", "Tf")]
    [InlineData("DoXObject-name", "Do")]
    public void ADocumentSavesUnderTheClaimOnceThePageIsDrawnAgain(string name, string advice)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        if (name == "SetFontByName-size")
            Draw(doc, c => c.SetFontByName("F1", Over));
        else
            OverTheLimit[name](doc);
        using var ms = new MemoryStream();
        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
        Assert.Contains("Draw the page again on a new PdfCanvas", refusal.Message, StringComparison.Ordinal);

        var canvas = new PdfCanvas(doc.Pages[0]);
        if (advice == "q")
            canvas.SaveState().RestoreState().SaveState().RestoreState();
        else
            canvas.MoveTo(1, 1).LineTo(2, 2).Stroke();
        canvas.Finish();
        doc.Save(ms);

        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, ms.ToArray()), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingThePageContentDropsWhatTheCanvasRecorded()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        Draw(doc, c =>
        {
            // The path is painted first: marked content cannot begin inside one.
            c.MoveTo(Over, 0).Stroke();
            for (var i = 0; i < 29; i++)
                c.SaveState();
            c.DoXObject(new string('x', 128));
            c.BeginMarkedContent(new string('t', 128));
            c.EndMarkedContent();
            c.BeginMarkedContent("Span", actualText: new string('e', 32768));
            c.EndMarkedContent();
        });
        var page = doc.Pages[0];
        Assert.NotNull(page.ContentLimits.Real);
        Assert.Equal(29, page.ContentLimits.QDepth);
        Assert.NotNull(page.ContentLimits.Name);
        Assert.NotNull(page.LongestMarkedContentTag);
        Assert.Equal(32768, page.PropertyListExtremes.StringBytes);
        Assert.ThrowsAny<Exception>(() => doc.Save(Stream.Null));

        page.ContentBytes = "q Q"u8.ToArray();

        Assert.Equal(default(ContentLimits), page.ContentLimits);
        Assert.Null(page.LongestMarkedContentTag);
        Assert.Equal(default(PropertyListExtremes), page.PropertyListExtremes);

        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, Save(doc)), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    // The link is written with no destination, so its DestLeft and DestTop are not in the file.
    [Fact]
    public void ALinkToAPageOfAnotherDocumentIsNotRefusedForItsDestination()
    {
        var foreign = NewDocument(PdfConformance.None).AddPage();
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.RegisterLinkAnnotation(doc.AddPage(), DirectLink(foreign, Box, Over, Over));

        var file = Save(doc);

        Assert.DoesNotContain("/XYZ", Encoding.Latin1.GetString(file), StringComparison.Ordinal);
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, file), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    // The names, strings and artifact boxes the save also refuses. A value on a page is put on the
    // second one.
    [Theory]
    [InlineData("tag", "tag",
        "Page 2 has the marked-content tag 'tttttttttttttttttttttttttttttttttttttttt...' of 128 bytes. The document "
        + "claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows no name longer than 127 bytes, so the saved file would "
        + "not comply. Draw the page again on a new PdfCanvas with a shorter tag, or set Conformance to None.")]
    [InlineData("actual-text", "actualText",
        "Page 2 has a marked-content property list whose actualText string is 32768 bytes. The document claims "
        + "PDF/A-2b, and ISO 19005-2, 6.1.13 allows no string longer than 32767 bytes, so the saved file would not "
        + "comply. Draw the page again on a new PdfCanvas with a shorter value, or set Conformance to None.")]
    [InlineData("bbox", "bbox",
        "Page 2 has an artifact BBox with a number of magnitude 3.40300000000001E+38. The document claims PDF/A-2b, "
        + "and ISO 19005-2, 6.1.13 allows no real number larger in magnitude than 3.403E+38, so the saved file would "
        + "not comply. Draw the page again on a new PdfCanvas with a smaller box, or set Conformance to None.")]
    [InlineData("scope", "value",
        "The table header scope 'SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS...' of a structure element is 128 bytes. "
        + "The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows no name longer than 127 bytes, so the saved "
        + "file would not comply. Set a shorter TableHeaderScope, or set Conformance to None.")]
    [InlineData("font", "handle",
        "The PostScript name 'PPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPP...' of the embedded font TT1 is 128 bytes, and "
        + "ISO 19005-2, 6.1.13 allows no name longer than 127. The document claims PDF/A-2b, so the saved file would "
        + "not comply. A font stays in the document once it is added: in a new document, use a font whose name table "
        + "gives a PostScript name that is printable ASCII and at most 63 characters, or set Conformance to None.")]
    public void ANameStringOrBoxRefusalSaysWhatWhyAndWhatToDo(string kind, string parameter, string message)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.AddPage();
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        switch (kind)
        {
            case "tag":
                canvas.BeginMarkedContent(new string('t', 128));
                canvas.EndMarkedContent();
                break;
            case "actual-text":
                canvas.BeginMarkedContent("Span", actualText: new string('e', 32768));
                canvas.EndMarkedContent();
                break;
            case "bbox":
                canvas.BeginArtifactMarkedContent(null, bbox: new PdfRectangle(0, 0, Over, 1));
                canvas.EndMarkedContent();
                break;
            case "scope":
                doc.Tagged = true;
                doc.RegisterStructElem(new PdfStructElem("TH") { TableHeaderScope = new string('S', 128) });
                break;
            default:
                var name = ConformanceAuditG5Tests.PostScriptNameTable(new string('P', 121));
                doc.UseTrueTypeFont(EmbeddedFontFixtures.WithTables(
                    EmbeddedFontFixtures.Load("DejaVuSans.ttf"),
                    add: new Dictionary<string, byte[]> { ["name"] = name }));
                break;
        }

        canvas.Finish();
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<ArgumentException>(() => doc.Save(ms));

        Assert.Equal($"{message} (Parameter '{parameter}')", refusal.Message);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void ABoundingBoxOverTheLimitIsRefusedUntilItIsSetSmaller()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Tagged = true;
        doc.AddPage();
        var figure = new PdfStructElem("Figure") { AltText = "A figure", BoundingBox = new PdfRectangle(0, 0, Over, 1) };
        doc.RegisterStructElem(figure);
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.Equal(
            "The Figure structure element has a BoundingBox with UrX = 3.40300000000001E+38. The document claims "
            + "PDF/A-2b, and ISO 19005-2, 6.1.13 allows no real number larger in magnitude than 3.403E+38, so the "
            + "saved file would not comply. Set a smaller BoundingBox, or, where Layout set it, keep the element within the page, or set Conformance to None.",
            refusal.Message);
        Assert.Equal(0, ms.Length);
        figure.BoundingBox = new PdfRectangle(0, 0, 1, 1);
        doc.Save(ms);
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, ms.ToArray()), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("LlX", -Over, 0, 1, 1, "-3.40300000000001E+38")]
    [InlineData("LlY", 0, -Over, 1, 1, "-3.40300000000001E+38")]
    [InlineData("UrX", 0, 0, Over, 1, "3.40300000000001E+38")]
    [InlineData("UrY", 0, 0, 1, Over, "3.40300000000001E+38")]
    public void EachEdgeOfABoundingBoxOfANestedElementIsJudged(
        string edge, double llx, double lly, double urx, double ury, string shown)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Tagged = true;
        doc.AddPage();
        var section = new PdfStructElem("Sect");
        section.AddChild(new PdfStructElem("Figure") { AltText = "A figure", BoundingBox = new PdfRectangle(llx, lly, urx, ury) });
        doc.RegisterStructElem(section);
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.StartsWith($"The Figure structure element has a BoundingBox with {edge} = {shown}. ", refusal.Message);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void ABoundingBoxRefusalNamesThePageOfItsElement()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Tagged = true;
        doc.AddPage();
        var page = doc.AddPage();
        doc.RegisterStructElem(new PdfStructElem("Figure")
        {
            AltText = "A figure",
            BoundingBox = new PdfRectangle(0, 0, Over, 1),
            Page = page,
        });
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.StartsWith("The Figure structure element on page 2 has a BoundingBox with UrX = ", refusal.Message);
    }

    [Fact]
    public void AnUntaggedDocumentIsNotRefusedForABoundingBoxItDoesNotWrite()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.AddPage();
        // An element is registered only while the document is tagged, so the tree holds it after Tagged is cleared.
        doc.Tagged = true;
        doc.RegisterStructElem(new PdfStructElem("Figure") { AltText = "A figure", BoundingBox = new PdfRectangle(0, 0, Over, 1) });
        doc.Tagged = false;
        using var ms = new MemoryStream();

        doc.Save(ms);

        Assert.DoesNotContain("/BBox", System.Text.Encoding.Latin1.GetString(ms.ToArray()));
    }

    // ── A font name given to SetFont stays on the page ──────────────────────────────────────

    private static readonly string LongName = new('n', 128);

    private static void DrawWithFont(PdfPage page, string resourceName)
    {
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFont(new PdfFontResource(Standard14.Helvetica, resourceName), 12).EndText();
        canvas.Finish();
    }

    [Theory]
    [InlineData("first-drawing")]
    [InlineData("drawn-again")]
    [InlineData("content-set")]
    public void AFontResourceNameOnThePageIsRefusedHoweverTheContentChanged(string how)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        DrawWithFont(page, LongName);
        if (how == "drawn-again")
            DrawWithFont(page, "F1");
        if (how == "content-set")
            page.ContentBytes = "q Q"u8.ToArray();
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.Equal(
            $"Page 1 has the font resource name '{new string('n', 40)}...' of 128 bytes among its resources. The document "
            + "claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows no name longer than 127 bytes, so the saved file would "
            + "not comply. Use a shorter resource name in a new document, or set Conformance to None. A font name stays "
            + "on its page when the page is drawn again.",
            refusal.Message);
        Assert.Equal(0, ms.Length);

        // The control: without the claim the file is written, and veraPDF fails the name.
        doc.Conformance = PdfConformance.None;
        Assert.Contains("6.1.13-4", Failed(PdfConformance.PdfA2b, Save(doc)));

        var fresh = NewDocument(PdfConformance.PdfA2b);
        DrawWithFont(fresh.AddPage(), "F1");
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, Save(fresh)), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("image")]
    [InlineData("colour-space")]
    public void ARegisteredResourceNameIsRefusedWithTheAdviceOfANewDocument(string kind)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        void Register(string resourceName)
        {
            if (kind == "image")
                doc.RegisterImageXObject(page, Images.PngImageLoader.Load(ConformanceAuditG5Tests.TinyPng()), resourceName);
            else
                doc.RegisterIccBasedColorSpace(page, IccProfiles.Srgb, 3, resourceName);
        }

        Register(LongName);
        using var ms = new MemoryStream();
        var refusal = Assert.Throws<ArgumentException>(() => doc.Save(ms));
        Assert.Equal(
            $"Page 1 has the resource name '{new string('n', 40)}...' of 128 bytes. The document claims PDF/A-2b, and "
            + "ISO 19005-2, 6.1.13 allows no name longer than 127 bytes, so the saved file would not comply. Register "
            + "a shorter name in a new document, or set Conformance to None. A registered name cannot be removed or "
            + "replaced. (Parameter 'resourceName')",
            refusal.Message);

        // A second registration does not take the first away, so the same document stays refused.
        Register("Short");
        Assert.Throws<ArgumentException>(() => doc.Save(ms));
    }

    [Fact]
    public void ARefusedFontNameStaysRefusedAfterThePageIsDrawnAgain()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        DrawWithFont(page, LongName);
        using var ms = new MemoryStream();
        var first = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
        Assert.Contains("in a new document", first.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Draw the page again", first.Message, StringComparison.Ordinal);

        DrawWithFont(page, "F1");

        Assert.Equal(first.Message, Assert.Throws<InvalidOperationException>(() => doc.Save(ms)).Message);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void AFontNameOf127BytesIsSavedAfterThePageIsDrawnAgain()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        DrawWithFont(page, new string('n', 127));
        DrawWithFont(page, "F1");

        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, Save(doc)), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    // Five more messages are followed: a shorter tag or string and a smaller box by drawing the
    // page again, and a gradient or opacity value in a new document. The page, link, outline and
    // field messages are not followed here.
    [Theory]
    [InlineData("tag", "Draw the page again on a new PdfCanvas with a shorter tag", false)]
    [InlineData("actual-text", "Draw the page again on a new PdfCanvas with a shorter value", false)]
    [InlineData("bbox", "Draw the page again on a new PdfCanvas with a smaller box", false)]
    [InlineData("gradient", "Correct the values in a new document", true)]
    [InlineData("opacity", "Correct the value in a new document", true)]
    public void WhatAMessageAdvisesGivesAFileThatKeepsTheClause(string kind, string advice, bool newDocument)
    {
        void DrawKind(PdfPage page, bool over)
        {
            var canvas = new PdfCanvas(page);
            switch (kind)
            {
                case "tag":
                    canvas.BeginMarkedContent(new string('t', over ? 128 : 127));
                    canvas.EndMarkedContent();
                    break;
                case "actual-text":
                    canvas.BeginMarkedContent("Span", actualText: new string('e', over ? 32768 : 2));
                    canvas.EndMarkedContent();
                    break;
                case "bbox":
                    canvas.BeginArtifactMarkedContent(null, bbox: new PdfRectangle(0, 0, over ? Over : 1, 1));
                    canvas.EndMarkedContent();
                    break;
                case "gradient":
                    canvas.PaintAxialGradient(0, 0, over ? Over : 1, 0, KernelColor.Black, KernelColor.White);
                    break;
                default:
                    canvas.SetFillAlpha(over ? Over : 0.5);
                    break;
            }

            canvas.Finish();
        }

        var doc = NewDocument(PdfConformance.PdfA2b);
        DrawKind(doc.AddPage(), over: true);
        using var ms = new MemoryStream();
        var refusal = Assert.ThrowsAny<Exception>(() => doc.Save(ms));
        Assert.Contains(advice, refusal.Message, StringComparison.Ordinal);

        if (newDocument)
            doc = NewDocument(PdfConformance.PdfA2b);
        DrawKind(newDocument ? doc.AddPage() : doc.Pages[0], over: false);

        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, Save(doc)), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.MinValue)]
    public void AFiniteNumberIsNotShownAsInfinity(double value)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        Draw(doc, c => c.MoveTo(value, 0));

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(Stream.Null));

        Assert.DoesNotContain("Infinity", refusal.Message, StringComparison.Ordinal);
        Assert.StartsWith($"Page 1 holds the number {(value < 0 ? "-" : "")}17976931348623", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("... in the 'm' operator.", refusal.Message, StringComparison.Ordinal);
    }

    // ── The side a message shows ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 9e28, "9E+28")]
    [InlineData(-5e28, 5e28, "1E+29")]
    public void AVeryLargePageSideIsShownAsItIs(double from, double to, string shown)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.AddPage(new PdfRectangle(from, 0, to, 842));

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(Stream.Null));

        Assert.StartsWith($"Page 1 is {shown} by 842 units.", refusal.Message, StringComparison.Ordinal);
    }

    // ── Cost: a link's destination page is asked who owns it, once for each link ──

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void EachDirectLinkAsksItsDestinationForItsOwnerOnce(int pages)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        for (var i = 0; i < pages; i++)
            doc.AddPage();
        var last = doc.Pages[^1];
        for (var i = 0; i < 10; i++)
            doc.RegisterLinkAnnotation(last, DirectLink(last, Box));

        doc.Save(Stream.Null);

        Assert.Equal(10, doc.LastLinkCheckSteps);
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

    // Under a claim an empty caption selects no font (#671), so the size is not written: a push button has no /DA.
    // A null caption is refused by AddPushButton itself.
    [Fact]
    public void APushButtonFontSizeOverTheLimitIsRefusedOnlyWhenACaptionIsDrawn()
    {
        var empty = NewDocument(PdfConformance.PdfA2b);
        empty.AddPushButton(empty.AddPage(), "b", Box, "", new FormFieldOptions { FontSize = Over });

        var bytes = Save(empty);

        Assert.Contains("/Btn", System.Text.Encoding.Latin1.GetString(bytes));
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, bytes), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
        var captioned = NewDocument(PdfConformance.PdfA2b);
        captioned.AddPushButton(captioned.AddPage(), "b", Box, "v", new FormFieldOptions { FontSize = Over });
        var refusal = Assert.Throws<InvalidOperationException>(() => captioned.Save(new MemoryStream()));
        Assert.Contains("has font size = 3.40300000000001E+38.", refusal.Message);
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
                var doc = TestFormFont.WhenClaimed(new PdfDocument { Conformance = c, Language = "en-US" });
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
                // Where no rule of the save call refuses, the refusal is the limit's.
                if (expected is not null && SaveMatrix.ExpectedRefusal(claim, call, settings) is null)
                    Assert.Contains("6.1.13", outcome.Refusal!.Message, StringComparison.Ordinal);
            },
            builderRefusal: SaveMatrix.ExpectedRefusal(claim, call, settings) is null && PdfAClaimsUnderTest.Contains(claim)
                ? typeof(InvalidOperationException)
                : null);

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
