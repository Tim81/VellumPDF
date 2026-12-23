// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

// ListNumbering and the Lbl of the unordered styles that name their marker (#302): ISO 32000-1
// 14.8.5.5, Table 347, and ISO 14289-1 7.6.
public sealed partial class ConformanceAuditG3Tests
{
    private static readonly (ListStyle Style, string Value)[] MarkerShapes =
    [
        (ListStyle.UnorderedDisc, "Disc"), (ListStyle.UnorderedCircle, "Circle"),
        (ListStyle.UnorderedSquare, "Square"), (ListStyle.UnorderedNone, "None"),
    ];

    private static LayoutDocument ShapeLists(PdfConformance claim)
    {
        var doc = G3Fixtures.Probe(claim, (d, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            foreach (var (style, _) in MarkerShapes)
                d.Add(new ListElement(style) { DefaultStyle = st }.Add("item", st));
        }, tagged: true);
        return doc;
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task Iso32000_1_14_8_5_5_AShapeListNamesItsMarkerUnderPdfUaOneOnlyOnEverySavePath(
        PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(ShapeLists, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null) return;
            var encrypted = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
            using var pdf = new Pdf(outcome.Bytes, encrypted ? SaveMatrix.OwnerPassword : null);
            var (_, structure) = Read(pdf);
            var lists = structure.OfType("L").ToList();

            Assert.Equal(
                claim == PdfConformance.PdfUA1 ? MarkerShapes.Select(s => (string?)s.Value) : [null, null, null, null],
                lists.Select(l => ListNumberingOf(pdf, l)));
            // UnorderedNone has no Lbl: each of the other three lists has one.
            Assert.Equal(3, structure.OfType("Lbl").Count());
            Assert.Equal(["LBody"], structure.OfType("LI").ElementAt(3).Children.Select(c => c.Type));
        });

    // A path marker under a claim needs an embedded font without the character, so the fixtures cut
    // the cmap of DejaVu to ASCII.
    private static byte[] PathLists(PdfConformance claim, bool cut, bool chain = false)
    {
        using var doc = G3Fixtures.Probe(claim, (d, _) =>
        {
            var file = EmbeddedFontFixtures.Load("DejaVuSans.ttf");
            var st = new TextStyle
            {
                FontRef = d.UseTrueTypeFont(cut ? AsciiOnlyFont.Cut(file) : file),
                FontSize = 11,
                FallbackFonts = chain ? [d.UseTrueTypeFont(AsciiOnlyFont.Cut(file))] : [],
            };
            foreach (var (style, _) in MarkerShapes)
                d.Add(new ListElement(style) { DefaultStyle = st }.Add("item", st));
        }, tagged: true);
        return Save(doc);
    }

    [Theory]
    [InlineData(PdfConformance.PdfUA1, "ua1", false)]
    [InlineData(PdfConformance.PdfUA1, "ua1", true)]
    [InlineData(PdfConformance.PdfA2a, "2a", false)]
    [InlineData(PdfConformance.PdfA2a, "2a", true)]
    public void Iso14289_1_7_6_VeraPdfAcceptsTheShapeListsAsCharactersAndAsPaths(
        PdfConformance claim, string flavour, bool path) =>
        Assert.Empty(VeraPdfFailures(flavour, PathLists(claim, path)));

    // The check of a chain's characters reads no character for a marker drawn as a path: no font of
    // this chain has one, and a claim refuses a character that no font covers.
    [Theory]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    public void Iso19005_2_6_2_11_8_AFallbackChainWithoutTheCharacterSavesThePathMarkers(
        PdfConformance claim, string flavour) =>
        Assert.Empty(VeraPdfFailures(flavour, PathLists(claim, cut: true, chain: true)));

    [Fact]
    public void Iso32000_1_14_9_4_APathMarkerIsInItsLblWithTheCharacterAsActualText()
    {
        using var pdf = new Pdf(PathLists(PdfConformance.PdfUA1, cut: true));
        var content = pdf.Page(0);

        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(content, "/P <<[^>]*/ActualText[^>]*>> BDC").Count);
        var (_, structure) = Read(pdf);
        Assert.Equal(3, structure.OfType("Lbl").Count());
        Assert.All(structure.OfType("Lbl"), l => Assert.Equal("P", Assert.Single(l.Children).Type));
    }

    // What the XML docs of the three shapes say about poppler.
    [Fact]
    public void PopplerReturnsACharacterMarkerAndNotAPathMarker()
    {
        var characters = PopplerText(PathLists(PdfConformance.PdfUA1, cut: false));
        var paths = PopplerText(PathLists(PdfConformance.PdfUA1, cut: true));

        Assert.All(["\u2022", "\u25E6", "\u25AA"], c => Assert.Contains(c, characters, StringComparison.Ordinal));
        Assert.All(["\u2022", "\u25E6", "\u25AA"], c => Assert.DoesNotContain(c, paths, StringComparison.Ordinal));
    }
}
