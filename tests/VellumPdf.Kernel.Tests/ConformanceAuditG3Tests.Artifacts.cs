// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;

namespace VellumPdf.Kernel.Tests;

// Running bands (#658, #681, #735), the artifacts of the other constructs, a document that is not tagged,
// a deep structure tree (#645, #734) and what the oracles say.
public sealed partial class ConformanceAuditG3Tests
{
    private static List<Seq> BandSequences(Pdf pdf, Scan scan) =>
        [.. scan.Sequences.Where(s => s.Artifact && s.ShowsText && TextOf(pdf, s).Contains("page")
            || s.Artifact && TextOf(pdf, s).StartsWith("Zoned header", StringComparison.Ordinal))];

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_1_ABandItsRuleAndItsLogoAreOneArtifactOutsideTheStructureTree(PdfConformance claim)
    {
        var bytes = G3Fixtures.MainFile(claim, links: false);
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);
        Assert.Equal(2, pdf.Reader.PageCount);

        // The construct, on each of the two pages: a zoned header (a rule, a logo, a centre text and a
        // right text holding {page}) and a string footer holding {chapter}, {page} and {pages}.
        var bands = BandSequences(pdf, scan);
        var zoned = bands.Where(b => TextOf(pdf, b).StartsWith("Zoned header", StringComparison.Ordinal)).ToList();
        var footers = bands.Except(zoned).ToList();
        Assert.Equal(["Zoned header1", "Zoned header2"], zoned.Select(b => TextOf(pdf, b)));
        Assert.Equal(["Chapter one - page 1 of 2", "Chapter one - page 2 of 2"], footers.Select(b => TextOf(pdf, b)));

        // The zoned band is one sequence holding the rule (a stroke), the logo (Do) and two text strings; the
        // footer is one sequence holding one string. Nothing is tagged inside them.
        Assert.All(zoned, b => Assert.Equal(["S", "Do", "Tj", "Tj"], b.Ops));
        Assert.All(footers, b => Assert.Equal(["Tj"], b.Ops));
        Assert.All(bands, b => Assert.Null(b.Parent));

        // 14289-1 7.1 and 7.8, 19005-2 6.7.3.1: not in the structure tree, so no element holds an MCID of a
        // band, the text of a band is the text of no element, and no element is typed from a band.
        Assert.All(bands, b => Assert.True(b.Artifact && b.Mcid is null));
        // The logo is a Do inside the artifact, so no Figure (and no Alt) stands for it (14289-1 7.3).
        Assert.DoesNotContain(structure.All, e => e.Type == "Figure");
        var treeText = Leaves(structure).Select(e => TextOfElem(pdf, scan, e)).ToList();
        Assert.DoesNotContain(treeText, t => t.Contains("Zoned header") || t.Contains("page 1 of 2")
            || t.Contains("page 2 of 2"));
        MatchContentToStructure(pdf, scan, structure);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso32000_1_14_8_2_2_2_OnlyAPdfUaBandArtifactHasAPropertyList(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (scan, _) = Read(pdf);
        var artifacts = scan.Sequences.Where(s => s.Artifact).ToList();

        // The construct: the bands, the note-block box, the table borders.
        Assert.True(artifacts.Count >= 10, $"{artifacts.Count} artifacts");

        // Table 330: Type, Subtype and BBox are optional (Type, when present, is Pagination, Layout, Page or
        // Background), so a bare /Artifact BMC is within ISO 32000-1. The bands of a UA-1 file say what they are
        // (14289-1 7.8); every other artifact is bare, under 2a too, where 19005-2 6.7.3.1 has only a should.
        var typed = claim == PdfConformance.PdfUA1 ? BandSequences(pdf, scan) : [];
        Assert.Equal(claim == PdfConformance.PdfUA1 ? 4 : 0, typed.Count);
        Assert.All(artifacts, a =>
        {
            var isTyped = typed.Exists(t => t == a);
            Assert.Equal(isTyped, a.IsBdc);
            Assert.Equal(isTyped, a.Properties.Length > 0);
        });
    }

    [Fact]
    public void Iso14289_1_7_8_ARunningHeaderAndFooterArePaginationArtifactsWithTheirSubtype()
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(PdfConformance.PdfUA1, links: false));
        var (scan, _) = Read(pdf);
        var bands = BandSequences(pdf, scan);
        Assert.Equal(4, bands.Count);
        Assert.All(bands, b =>
        {
            Assert.True(b.IsBdc);
            Assert.Contains("/Type /Pagination", b.Properties);
        });
        // Each artifact is paired with its own text, so a header typed Footer and a footer typed Header fail.
        Assert.All(bands, b => Assert.Equal(
            TextOf(pdf, b).StartsWith("Zoned header", StringComparison.Ordinal) ? "/Header" : "/Footer",
            b.Properties.Trim('<', '>').Split(' ').SkipWhile(t => t != "/Subtype").Skip(1).First()));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_8_VeraPdfDoesNotCheckThePaginationTypeOfABand(PdfConformance claim)
    {
        var bytes = G3Fixtures.MainFile(claim, links: false);

        // veraPDF 1.30.4 has no rule for ISO 14289-1 7.8 or ISO 19005-2 6.7.3.1: the bare artifacts of the
        // bands pass 2a and the typed ones UA-1. Its silence is why the tests here read the artifacts.
        Assert.Empty(VeraPdfFailures(Flavour(claim), bytes));
    }

    [Fact]
    public void Iso14289_1_7_1_ThePageThatHoldsOnlyArtifactsHasNoStructParentsAndNoParentTreeEntry()
    {
        using var pdf = new Pdf(G3Fixtures.File("artifact-page", PdfConformance.PdfUA1));
        var (scan, structure) = Read(pdf);

        // The construct: page 1 (the second) holds a separator's stroke and the footer, both artifacts.
        Assert.Equal(2, pdf.Reader.PageCount);
        Assert.Contains(scan.Sequences, s => s.Page == 1);
        Assert.All(scan.Sequences.Where(s => s.Page == 1), s => Assert.True(s.Artifact));
        Assert.Contains(scan.Sequences, s => s.Page == 1 && s.Ops.Contains("S"));

        // 14.7.4.4: the parent tree has an entry for a content stream with at least one content item. A
        // page of artifacts only has none, so it has no StructParents key either.
        Assert.Null(pdf.Reader.GetPage(1).Dictionary.Get(N("StructParents")));
        Assert.NotNull(pdf.Reader.GetPage(0).Dictionary.Get(N("StructParents")));
        Assert.Equal([0L], ReadParentTree(pdf, structure).Keys.Order());
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_1_PdftotextExtractsTheTextOfABandButPdfinfoStructTextReadsTheTreeWithoutIt(
        PdfConformance claim)
    {
        var bytes = G3Fixtures.MainFile(claim, links: false);
        var text = PopplerText(bytes);

        // The construct: real content and the bands are all in pdftotext's text. pdftotext has no
        // marked-content filter, so an artifact's text is extracted as any text is: that is a limit of the
        // tool, and the file is right (the tests above read the bands inside /Artifact sequences).
        Assert.Contains("Chapter one", text);
        Assert.Contains("A heading with bold and a link", text);
        Assert.Contains("Zoned header", text);
        Assert.Contains("Chapter one - page 1 of 2", text);

        // poppler's own walk of the structure tree (pdfinfo -struct-text) is an independent reader of the
        // tree: it holds the real content and neither band, which is what 14289-1 7.1 and 7.8 ask for.
        var tree = PopplerStructText(bytes);
        Assert.Contains("Chapter one", tree);
        Assert.Contains("A heading with bold and a link", tree);
        Assert.DoesNotContain("Zoned header", tree);
        Assert.DoesNotContain("page 1 of 2", tree);
    }

    // ── A document that is not tagged ───────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(UntaggedClaimData))]
    public void Iso32000_1_14_8_1_AnUntaggedFileHasNoStructureNoMarkedContentAndNoStructParents(PdfConformance claim)
    {
        var bytes = G3Fixtures.MainFile(claim);
        using var pdf = new Pdf(bytes);

        // The construct: the same document with its text, bands, note box and tables drawn.
        Assert.True(pdf.Reader.PageCount >= 2);
        Assert.Contains("Chapter one", PopplerText(bytes));

        // No structure tree, no marked-content operator on any page, no StructParents. The bands and the
        // note box are plain content here, as nothing needs to tell them from real content.
        Assert.Null(pdf.Catalog.Get(N("StructTreeRoot")));
        var scan = ScanPages(pdf);
        Assert.Empty(scan.Sequences);
        Assert.Empty(scan.Problems);
        for (var i = 0; i < pdf.Reader.PageCount; i++)
            Assert.Null(pdf.Reader.GetPage(i).Dictionary.Get(N("StructParents")));
    }

    [Theory]
    [MemberData(nameof(UntaggedClaimData))]
    public void Iso32000_1_14_8_1_MarkInfoOfAnUntaggedFileIsWrittenWhenAClaimIsSetAndSaysMarkedTrue(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim));

        // Pinned, as G5 pins it for the catalog: a file with a claim has MarkInfo with Marked true, and a file
        // with no claim has none. Table 321 says Marked tells whether the document conforms to Tagged PDF
        // conventions, and 14.8.1 requires the entry of a Tagged PDF document. Whether it may stand on a file
        // with no structure tree is not said either way, so this is recorded as an ambiguity, not a verdict.
        if (claim == PdfConformance.None)
        {
            Assert.Null(pdf.Catalog.Get(N("MarkInfo")));
            return;
        }

        var markInfo = pdf.Dict(pdf.Catalog.Get(N("MarkInfo")));
        Assert.Equal(PdfBoolean.True, markInfo.Get(N("Marked")));
        Assert.Null(pdf.Catalog.Get(N("StructTreeRoot")));
    }

    [Theory(Skip = "Gap #766: a PDF/A-2b or 2u file with no structure tree says /Marked true; ISO 32000-1 Table 321 " +
        "defines Marked as the file conforming to Tagged PDF conventions.")]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    public void Iso32000_1_14_8_1_AFileWithNoStructureTreeDoesNotSayItIsMarked(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim));
        Assert.Null(pdf.Catalog.Get(N("StructTreeRoot")));
        Assert.True(pdf.Catalog.Get(N("MarkInfo")) is null
            || pdf.Dict(pdf.Catalog.Get(N("MarkInfo"))).Get(N("Marked")) is not PdfBoolean { Value: true });
    }

    [Theory]
    [MemberData(nameof(UntaggedClaimData))]
    public void Iso19005_2_6_7_AnUntaggedFileUnderALevelBOrULevelIsAcceptedByVeraPdfAndQpdf(PdfConformance claim)
    {
        var bytes = G3Fixtures.MainFile(claim);

        // 19005-2 5: level B and U exclude 6.7, so no structure is required there; veraPDF's 2b and 2u hold
        // no 6.7 rule, and the file passes. qpdf accepts every one, with no claim too.
        QpdfChecks(bytes);
        if (claim != PdfConformance.None)
            Assert.Empty(VeraPdfFailures(Flavour(claim), bytes));
    }

    [Fact]
    public void Iso32000_1_14_8_1_TaggedWithNoClaimWritesTheSameTreeAndMarkInfoAsALevelAFile()
    {
        var bytes = Save(G3Fixtures.MainDocument(PdfConformance.None, links: false, tagged: true));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        // The construct: a tree and marked content with no PDF/A or PDF/UA claim. The file is written as
        // PDF 2.0, where an element with no NS entry is in the PDF 1.7 structure namespace, so no
        // Namespaces or NS entry is needed for the standard types written.
        Assert.StartsWith("%PDF-2.0", System.Text.Encoding.ASCII.GetString(bytes, 0, 8));
        Assert.NotEmpty(structure.All);
        Assert.Equal(PdfBoolean.True, pdf.Dict(pdf.Catalog.Get(N("MarkInfo"))).Get(N("Marked")));
        Assert.Null(structure.Root.Get(N("Namespaces")));
        Assert.All(structure.All, e => Assert.Null(e.Dict.Get(N("NS"))));
        Assert.Equal(["Lbl>P"], Table5Violations(structure));
        MatchContentToStructure(pdf, scan, structure);
        Assert.All(scan.Sequences.Where(s => !s.Artifact), s => Assert.Equal($"<< /MCID {s.Mcid} >>", s.Properties));
        Assert.All(scan.Sequences, s => Assert.Null(s.Parent));
        Assert.Empty(scan.Unmarked);
        Assert.Empty(scan.Problems);
        QpdfChecks(bytes);
    }

    [Fact]
    public void Iso19005_2_6_7_ATaggedDocumentUnderLevelUIsAcceptedByVeraPdf()
    {
        var bytes = Save(G3Fixtures.MainDocument(PdfConformance.PdfA2u, links: false, tagged: true));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        // The construct: a tree under a claim that does not ask for one.
        Assert.NotEmpty(structure.All);
        MatchContentToStructure(pdf, scan, structure);
        Assert.Empty(VeraPdfFailures("2u", bytes));
        QpdfChecks(bytes);
    }

    // ── A deep structure tree (#645, #734) ──────────────────────────────────────────────────────

    private const int DeepLevels = 20_000;
    private const int DeepEvery = 50;

    [Fact]
    public void Iso32000_1_14_7_4_4_ADeepStructureTreeHasACompleteParentTreeAndANextKeyAboveEveryKey()
    {
        var (doc, leaves) = G3Fixtures.Deep(PdfConformance.PdfA2a, DeepLevels, DeepEvery);
        var bytes = Save(doc);
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        // The construct: a chain of 20,000 grouping elements with a paragraph every 150 levels, content on
        // two pages and an artifact alone on a third. The tree saves with no depth bound (#645), and reads
        // back through a walk with no recursion.
        // Every third level is an LBody, and every 50th of those holds a paragraph: 134 of the 6,666.
        Assert.Equal(134, leaves);
        Assert.Equal(DeepLevels, structure.All.Max(e => e.Depth));
        Assert.Equal(leaves, Leaves(structure).Count);
        Assert.Equal(DeepLevels + leaves + 1, structure.All.Count);
        Assert.Equal(3, pdf.Reader.PageCount);

        // Every MCID of every page maps to its element, in both directions (14.7.4.4), whatever the depth.
        Assert.Equal(leaves, MatchContentToStructure(pdf, scan, structure).Count);

        // The parent tree has one key for each of the two pages with content and none for the page of
        // artifacts; ParentTreeNextKey is above every key (Table 322); StructParents are on those two pages.
        var tree = ReadParentTree(pdf, structure);
        Assert.Equal([0L, 1L], tree.Keys.Order());
        Assert.Equal(2, Assert.IsType<PdfInteger>(structure.Root.Get(N("ParentTreeNextKey"))).Value);
        Assert.NotNull(pdf.Reader.GetPage(0).Dictionary.Get(N("StructParents")));
        Assert.NotNull(pdf.Reader.GetPage(1).Dictionary.Get(N("StructParents")));
        Assert.Null(pdf.Reader.GetPage(2).Dictionary.Get(N("StructParents")));

        // The element types follow Table 5 at every level of the chain (L > LI > LBody > L ...), and
        // qpdf and veraPDF 2a (6.7.2.2, 6.7.3.3, 6.7.3.4 and the file rules) read the 20,000 levels and
        // accept the file. The 20,000 is the depth measured; no clause bounds it (ISO 32000-2 Annex C
        // Table C.1 only says a processor may find deep nesting a problem).
        Assert.Empty(Table5Violations(structure));
        QpdfChecks(bytes);
        Assert.Empty(VeraPdfFailures("2a", bytes));
    }

    // ── What the oracles say ────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso19005_2_6_7_AndIso14289_1_7_VeraPdfAndQpdfAcceptEveryFixtureExceptTheLinksOfPdfUa1(
        string name, PdfConformance claim)
    {
        var bytes = G3Fixtures.File(name, claim);
        using (var pdf = new Pdf(bytes))
        {
            // The fixture holds the construct it is named for: marked content and a structure tree.
            Assert.NotNull(pdf.Catalog.Get(N("StructTreeRoot")));
            Assert.NotEmpty(ScanPages(pdf).Sequences);
        }

        // veraPDF 2a (6.7.2.2, 6.7.3.3, 6.7.3.4, 6.7.4 and the 2b rules) and UA-1 (7.1 to 7.9, 7.18). The one
        // set of failures is the three rules of #550, on the file that holds link annotations.
        Assert.Equal(ExpectedVeraPdfFailures(name, claim), VeraPdfFailures(Flavour(claim), bytes).Distinct().Order());
        QpdfChecks(bytes);
    }
}
