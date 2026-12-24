// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A figure with no alternative text of its own is reported, and <see cref="LayoutImage.Decorative"/> writes an
/// image as an artifact (#583; ISO 14289-1:2014, 7.1 and 7.3; ISO 32000-1, 14.8.2.2).
/// </summary>
/// <remarks>
/// Open question, not claimed here: whether veraPDF's PDF/A-2a profile checks a Figure's alternative text, and what
/// it says about an <c>/Alt</c> of white space.
/// </remarks>
public sealed class FigureAltTextTests
{
    public static TheoryData<PdfConformance, bool> TaggedClaims => new()
    {
        { PdfConformance.None, true },
        { PdfConformance.PdfA2b, true },
        { PdfConformance.PdfA2u, true },
        { PdfConformance.PdfA2a, false },
        { PdfConformance.PdfUA1, false },
    };

    private static Document Doc(PdfConformance claim, bool tagged = true)
    {
        var doc = NewDocument(claim);
        doc.Info.Title = "Figures";
        doc.Language = "en-US";
        doc.Tagged = tagged;
        return doc;
    }

    private static PdfImageXObject Pixels() => BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10));

    private static LayoutImage Image(string? alt = null, bool decorative = false) =>
        new(Pixels()) { Width = 40, Height = 40, AltText = alt, Decorative = decorative };

    private static PieChart Pie(string? label = null, string? alt = null, bool decorative = false) => new()
    {
        Slices = [new PieSlice(1, new ColorRgb(1, 0, 0), label)],
        Diameter = 40,
        AltText = alt,
        Decorative = decorative,
    };

    private static string Latin1(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    private static List<string> Figures(byte[] pdf) =>
        [.. Regex.Matches(Latin1(pdf), @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Where(d => d.Contains("/Type /StructElem", StringComparison.Ordinal)
                && Regex.IsMatch(d, @"/S /Figure\b"))];

    // The /Alt of each Figure. The texts here need no escape in a literal string.
    private static string[] Alts(byte[] pdf) => [.. Figures(pdf).Select(d =>
    {
        var raw = Encoding.Latin1.GetBytes(Regex.Match(d, @"/Alt \(([^)]*)\)").Groups[1].Value);
        return raw is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2) : Encoding.Latin1.GetString(raw);
    })];

    private static string Content(byte[] pdf) => PdfTestUtil.DecompressAllFlatStreams(pdf);

    private static List<LayoutDiagnostic> FigureReports(Document doc) =>
        [.. doc.Diagnostics.Where(d => d.Code is LayoutDiagnosticCode.FigureWithoutAltText
            or LayoutDiagnosticCode.FigureWithPlaceholderAltText)];

    [Fact]
    public void UnderPdfUa1_anImageWithNoAltTextKeepsTheWordFigure_andIsAnError()
    {
        using var doc = Doc(PdfConformance.PdfUA1);
        doc.Add(Image());

        var pdf = Save(doc);

        Assert.Equal(["Figure"], Alts(pdf));
        var report = Assert.Single(FigureReports(doc));
        Assert.Equal(LayoutDiagnosticCode.FigureWithoutAltText, report.Code);
        Assert.Equal(LayoutDiagnosticSeverity.Error, report.Severity);
        Assert.Equal("ISO 14289-1:2014, 7.3", report.Clause);
        Assert.Equal(LayoutElementKind.Image, report.ElementKind);
        Assert.Equal(0, report.ElementIndex);
        Assert.Equal(1, report.PageNumber);
        Assert.Equal(
            "The image of 10 by 10 pixels has no alternative text and is written as a Figure whose /Alt is the " +
            "word Figure. The document claims PDF/UA-1, and ISO 14289-1:2014, 7.3 requires a figure to have " +
            "alternative text or replacement text that represents its contents, so the file does not comply. " +
            "Set LayoutImage.AltText to a description of the image, set LayoutImage.Decorative to true if it " +
            "carries no meaning, or set Conformance to None.",
            report.Message);
    }

    [Theory]
    [InlineData(PdfConformance.None, null)]
    [InlineData(PdfConformance.PdfA2b, null)]
    [InlineData(PdfConformance.PdfA2u, null)]
    [InlineData(PdfConformance.PdfA2a, "ISO 19005-2:2011, 6.7.5")]
    public void InAnyOtherTaggedDocument_aMissingAltTextIsAWarning(PdfConformance claim, string? clause)
    {
        using var doc = Doc(claim);
        doc.StrictDiagnostics = true;
        doc.Add(Image());

        var pdf = Save(doc);

        Assert.Equal(["Figure"], Alts(pdf));
        var report = Assert.Single(FigureReports(doc));
        Assert.Equal(LayoutDiagnosticCode.FigureWithPlaceholderAltText, report.Code);
        Assert.Equal(LayoutDiagnosticSeverity.Warning, report.Severity);
        Assert.Equal(clause, report.Clause);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AnAltTextThatIsEmptyOrWhiteSpaceIsWrittenAsGiven_andReported(string alt)
    {
        using var doc = Doc(PdfConformance.PdfUA1);
        doc.Add(Image(alt));

        var pdf = Save(doc);

        Assert.Equal([alt], Alts(pdf));
        Assert.StartsWith(
            "The image of 10 by 10 pixels has an AltText that is empty or white space",
            Assert.Single(FigureReports(doc)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(TaggedClaims))]
    public void AnImageWithAnAltTextIsNotReported(PdfConformance claim, bool setTagged)
    {
        using var doc = Doc(claim, setTagged);
        doc.Add(Image("A square"));

        var pdf = Save(doc);

        Assert.Equal(["A square"], Alts(pdf));
        Assert.Empty(FigureReports(doc));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    public void AnUntaggedDocumentReportsNothing_andDecorativeChangesNoByte(PdfConformance claim)
    {
        using var plain = Doc(claim, tagged: false);
        plain.Add(Image());
        plain.Add(Pie());
        using var decorative = Doc(claim, tagged: false);
        decorative.Add(Image(decorative: true));
        decorative.Add(Pie());

        Assert.Equal(Save(plain), Save(decorative));
        Assert.Empty(FigureReports(plain));
        Assert.Empty(FigureReports(decorative));
    }

    [Fact]
    public void UnderStrictDiagnostics_pdfUa1RefusesAMissingAltText()
    {
        using var doc = Doc(PdfConformance.PdfUA1);
        doc.StrictDiagnostics = true;
        doc.Add(Image());

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith(
            "StrictDiagnostics refused the save: FigureWithoutAltText (ISO 14289-1:2014, 7.3) in Image 0, page 1:",
            ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(TaggedClaims))]
    public void ADecorativeImageIsALayoutArtifactWithItsBox_andNoFigure(PdfConformance claim, bool setTagged)
    {
        using var doc = Doc(claim, setTagged);
        doc.StrictDiagnostics = true;
        doc.PageSize = new PdfRectangle(0, 0, 300, 400);
        doc.Margins = new EdgeInsets(40);
        doc.Add(Image(decorative: true));

        var pdf = Save(doc);

        Assert.Empty(Figures(pdf));
        Assert.Empty(FigureReports(doc));
        var content = Content(pdf);
        Assert.Contains("/Artifact <</Type /Layout /BBox [40 320 80 360]>> BDC\n", content, StringComparison.Ordinal);
        Assert.DoesNotContain("/MCID", content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, PdfConformance.PdfUA1)]
    [InlineData(true, PdfConformance.PdfUA1)]
    public void InABlock_theImagesReportTheBlock_andAnArtifactBlockReportsNothing(bool artifact, PdfConformance claim)
    {
        using var doc = Doc(claim);
        doc.Add(new AnchoredBlock(200) { IsArtifact = artifact }.Add(Image()).Add(Image()));

        var pdf = Save(doc);

        if (artifact)
        {
            Assert.Empty(Figures(pdf));
            Assert.Empty(FigureReports(doc));
            return;
        }

        Assert.Equal(["Figure", "Figure"], Alts(pdf));
        Assert.Equal(2, FigureReports(doc).Count);
        Assert.All(FigureReports(doc), r => Assert.Equal(LayoutElementKind.AnchoredBlock, r.ElementKind));
    }

    [Fact]
    public void ABandLogoIsNotReported()
    {
        using var doc = Doc(PdfConformance.PdfUA1);
        doc.StrictDiagnostics = true;
        doc.Header = new RunningBand(BandZone.Logo(new LayoutImage(Pixels())), BandZone.Empty, BandZone.Empty);
        doc.Add(Image("A square"));

        Save(doc);

        Assert.Empty(FigureReports(doc));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("Share", null, false)]
    [InlineData(null, "Share of votes", false)]
    [InlineData("Share", " ", true)]
    public void APieChartIsReportedWhenItsAltIsThePlaceholderOrBlank(string? label, string? alt, bool reported)
    {
        using var doc = Doc(PdfConformance.PdfUA1);
        doc.Add(Pie(label, alt));

        Save(doc);

        Assert.Equal(reported ? 1 : 0, FigureReports(doc).Count);
        Assert.All(FigureReports(doc), r => Assert.Equal(LayoutElementKind.PieChart, r.ElementKind));
    }

    [Fact]
    public void ADecorativePieChartIsNotReported()
    {
        using var doc = Doc(PdfConformance.PdfUA1);
        doc.StrictDiagnostics = true;
        doc.Add(Pie(decorative: true));

        Save(doc);

        Assert.Empty(FigureReports(doc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADecorativeImageHasNoTextToDeclareALanguageFor(bool inBlock)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Language = null;
        if (inBlock)
            doc.Add(new AnchoredBlock(200).Add(Image(decorative: true)));
        else
            doc.Add(Image(decorative: true));

        Save(doc);

        // The title is text too, so the document-wide item stays and no element is named.
        Assert.DoesNotContain(
            doc.Diagnostics,
            d => d.Code == LayoutDiagnosticCode.MissingDocumentLanguage && d.ElementKind != LayoutElementKind.Document);
    }

    public static TheoryData<string, string> Conflicts => new()
    {
        {
            "alt",
            "The image has Decorative true and AltText \"A square\". A decorative image is written as an artifact " +
            "(ISO 32000-1, 14.8.2.2), which is not in the structure tree and has no alternative text, so the text " +
            "would be lost. Remove AltText, or set Decorative to false."
        },
        {
            "empty alt",
            "The image has Decorative true and AltText \"\". A decorative image is written as an artifact " +
            "(ISO 32000-1, 14.8.2.2), which is not in the structure tree and has no alternative text, so the text " +
            "would be lost. Remove AltText, or set Decorative to false."
        },
        {
            "caption",
            "The image has Decorative true and a Caption. A caption accompanies a figure (ISO 14289-1:2014, 7.3), " +
            "and a decorative image is written as an artifact, not as a figure. Remove Caption, or set Decorative " +
            "to false."
        },
        {
            "anchor",
            "The image has Decorative true and Anchor \"here\". An anchor names a place in the document's content, " +
            "and a decorative image is written as an artifact, which is not part of that content (ISO 32000-1, " +
            "14.8.2.2). Remove Anchor, or set Decorative to false."
        },
    };

    private static LayoutImage Conflicting(string which) => which switch
    {
        "alt" => new(Pixels()) { Decorative = true, AltText = "A square" },
        "empty alt" => new(Pixels()) { Decorative = true, AltText = "" },
        "caption" => new(Pixels()) { Decorative = true, Caption = new Caption("A caption") },
        _ => new(Pixels()) { Decorative = true, Anchor = "here" },
    };

    [Theory]
    [MemberData(nameof(Conflicts))]
    public void DecorativeWithTextCaptionOrAnchorIsRefusedWhereTheImageIsAdded(string which, string message)
    {
        var image = Conflicting(which);

        var renderer = Assert.Throws<ArgumentException>(() => new LayoutImageRenderer(image));
        Assert.Equal("img", renderer.ParamName);
        Assert.Equal(message + " (Parameter 'img')", renderer.Message);

        using var doc = new Document();
        Assert.Equal("img", Assert.Throws<ArgumentException>(() => doc.Add(image)).ParamName);

        var block = Assert.Throws<ArgumentException>(() => new AnchoredBlock(200).Add(image));
        Assert.Equal(message + " (Parameter 'image')", block.Message);
    }

    [Fact]
    public void ALongAltTextIsCutInTheRefusal()
    {
        var image = new LayoutImage(Pixels()) { Decorative = true, AltText = new string('a', 50) };

        var ex = Assert.Throws<ArgumentException>(() => new LayoutImageRenderer(image));

        Assert.Contains("AltText \"" + new string('a', 40) + "...\".", ex.Message, StringComparison.Ordinal);
    }
}
