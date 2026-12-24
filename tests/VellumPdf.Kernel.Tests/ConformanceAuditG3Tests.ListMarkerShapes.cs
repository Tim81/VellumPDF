// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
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
// 14.8.5.5, Table 347, and ISO 14289-1 7.3 and 7.6.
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
            // A square this font has no character for, so one marker on every save path is a path.
            var cut = new TextStyle
            {
                FontRef = d.UseTrueTypeFont(AsciiOnlyFont.Cut(EmbeddedFontFixtures.Load("DejaVuSans.ttf"))),
                FontSize = 11,
            };
            d.Add(new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = cut }.Add("item", cut));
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
                claim == PdfConformance.PdfUA1
                    ? [.. MarkerShapes.Select(s => (string?)s.Value), "Square"]
                    : [null, null, null, null, null],
                lists.Select(l => ListNumberingOf(pdf, l)));
            // UnorderedNone and the path marker have no Lbl: each of the other three lists has one.
            Assert.Equal(3, structure.OfType("Lbl").Count());
            Assert.All(
                structure.OfType("LI").Skip(3), i => Assert.Equal(["LBody"], i.Children.Select(c => c.Type)));
            Assert.Single(Regex.Matches(pdf.Page(0), "/Artifact BMC"));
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

    // Three levels of path markers, and a first item long enough to run over a page.
    private static byte[] ThreeLevelPaths(PdfConformance claim, ListStyle style) =>
        Save(G3Fixtures.Probe(claim, (d, _) =>
        {
            d.DrawNestedListLevels = true;
            var file = EmbeddedFontFixtures.Load("DejaVuSans.ttf");
            var st = new TextStyle { FontRef = d.UseTrueTypeFont(AsciiOnlyFont.Cut(file)), FontSize = 11 };
            var third = new ListItem("three", st);
            var second = new ListItem("two", st);
            second.AddChild(third);
            var first = new ListItem(G3Fixtures.Words(900), st);
            first.AddChild(second);
            var list = new ListElement(style, [first]) { DefaultStyle = st };
            list.Add("four", st);
            d.Add(list);
        }, tagged: true));

    public static TheoryData<PdfConformance, ListStyle> PathCells()
    {
        var cells = new TheoryData<PdfConformance, ListStyle>();
        PdfConformance[] claims =
        [
            PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a,
            PdfConformance.PdfUA1,
        ];
        foreach (var claim in claims)
            foreach (var (style, _) in MarkerShapes.Where(s => s.Style != ListStyle.UnorderedNone))
                cells.Add(claim, style);
        return cells;
    }

    [Theory]
    [MemberData(nameof(PathCells))]
    public void Iso14289_1_7_3_APathMarkerIsAnArtifactAndItsItemHasNoLbl(PdfConformance claim, ListStyle style)
    {
        using var pdf = new Pdf(ThreeLevelPaths(claim, style));
        var pages = Enumerable.Range(0, pdf.Reader.PageCount).Select(pdf.Page).ToList();
        var (_, structure) = Read(pdf);

        Assert.True(pages.Count > 1, "the construct: the list splits");
        Assert.Empty(structure.OfType("Lbl"));
        var items = structure.OfType("LI").ToList();
        Assert.Equal(4, items.Count);
        Assert.All(items, i => Assert.Equal(["LBody"], i.Children.Select(c => c.Type)));
        // One artifact per item, none for the piece that continues it.
        var paint = style == ListStyle.UnorderedCircle ? "RG\n[^Q]*\nS" : "rg\n[^Q]*\nf";
        Assert.Equal(4, pages.Sum(c => Regex.Matches(c, $@"/Artifact BMC\nq\n[^Q]* {paint}\nQ\nEMC\n").Count));
        // Every sequence with an MCID is the text of an LBody, and the first item's stands on two pages.
        var sequences = structure.All.Sum(e => e.Kids.Count(k => k.Kind is "MCID" or "MCR"));
        Assert.True(sequences > items.Count, "the construct: the first item continues");
        Assert.Equal(sequences, pages.Sum(c => Regex.Matches(c, "/MCID ").Count));
        Assert.All(pages, c => Assert.DoesNotContain("/ActualText", c, StringComparison.Ordinal));
        Assert.DoesNotContain("/ActualText", Encoding.Latin1.GetString(pdf.Bytes), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void Iso14289_1_7_6_ACharacterMarkerIsInALblWithAP(PdfConformance claim)
    {
        using var pdf = new Pdf(PathLists(claim, cut: false));
        var (_, structure) = Read(pdf);
        var labels = structure.OfType("Lbl").ToList();

        Assert.Equal(3, labels.Count);
        Assert.All(labels, l => Assert.Equal("P", Assert.Single(l.Children).Type));
        Assert.All(labels, l => Assert.Single(Assert.Single(l.Children).Mcids));
        Assert.DoesNotContain("/Artifact", pdf.Page(0), StringComparison.Ordinal);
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
