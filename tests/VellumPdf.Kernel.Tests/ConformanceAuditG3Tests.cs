// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The ISO audit of structure and artifacts (group G3), one test per clause. The clause inventory,
/// the feature matrix and the verdicts are in <c>docs/conformance-v2.4.md</c>. Every fixture is
/// generated here with the fonts in the tree, and each test first checks that the construct is in
/// the file before it asserts values against the clause. A requirement the code violates has a test
/// that is skipped, with the gap's issue in the reason, next to a test that pins what the file holds
/// today, so the day the gap is fixed the pin fails and the skipped test is switched on.
/// </summary>
/// <remarks>
/// ISO 19005-2 is not held in the repository: its clause numbers come from a reading of the
/// standard, and the test names use them as written there. The other standards are the copies
/// in <c>docs/iso</c>. The file is opened with <c>VellumPdf.Reader</c>; the structure tree, the marked
/// content and the parent tree are then walked and matched by code of the test's own
/// (<c>ConformanceAuditG3Support</c>), which shares no code with the writer. That code does not read
/// form XObjects or appearance streams, which no fixture writes. When #745 makes a PDF/UA-1 save refuse a
/// link, the UA-1 <c>main</c> fixture (it holds three links) will throw in <c>Save</c> and must be built
/// without links, with the links kept under PDF/A-2a.
/// veraPDF has no rule for Pagination artifacts, ListNumbering or the parent-child pairs of
/// ISO/TS 32005, so the tests assert the written keys and operands directly and use the oracles as a
/// second reading.
/// </remarks>
public sealed partial class ConformanceAuditG3Tests
{
    public static readonly PdfConformance[] TaggedClaims = [PdfConformance.PdfA2a, PdfConformance.PdfUA1];

    public static TheoryData<PdfConformance> TaggedClaimData()
    {
        var data = new TheoryData<PdfConformance>();
        foreach (var c in TaggedClaims)
            data.Add(c);
        return data;
    }

    /// <summary>The claims under which a Layout document is not tagged unless asked to be: no claim, 2b and 2u.</summary>
    public static TheoryData<PdfConformance> UntaggedClaimData() =>
        new() { PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u };

    public static TheoryData<string, PdfConformance> TaggedFiles()
    {
        var data = new TheoryData<string, PdfConformance>();
        foreach (var name in G3Fixtures.Names)
            foreach (var claim in TaggedClaims)
                data.Add(name, claim);
        return data;
    }

    /// <summary>What veraPDF fails, pinned per fixture. Only the file that holds links fails, and only under
    /// PDF/UA-1 (#550).</summary>
    private static string[] ExpectedVeraPdfFailures(string name, PdfConformance claim) =>
        name == "main" && claim == PdfConformance.PdfUA1 ? ["7.18.1-2", "7.18.5-1", "7.18.5-2"] : [];

    private static readonly HashSet<string> StandardTypes =
    [
        "Document", "Part", "Art", "Sect", "Div", "BlockQuote", "Caption", "TOC", "TOCI", "Index", "NonStruct",
        "Private", "P", "H", "H1", "H2", "H3", "H4", "H5", "H6", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH",
        "TD", "THead", "TBody", "TFoot", "Span", "Quote", "Note", "Reference", "BibEntry", "Code", "Link",
        "Annot", "Ruby", "RB", "RT", "RP", "Warichu", "WT", "WP", "Figure", "Formula", "Form",
    ];

    private static (Scan Scan, Structure Structure) Read(Pdf pdf) => (ScanPages(pdf), ReadStructure(pdf));

    private static string Text(Pdf pdf, Seq seq) => TextOf(pdf, seq);

    // ── ISO 32000-1, 14.6: marked content ───────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso32000_1_14_6_1_EverySequenceIsBalancedInOneContentStreamAndNestsWithTextObjects(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, _) = Read(pdf);

        // The construct: the file has marked content, on every page that draws anything.
        Assert.NotEmpty(scan.Sequences);

        // 14.6.1: BMC/BDC and EMC bracket a sequence within one content stream, and a sequence and a
        // text object (BT, ET) are each properly nested in the other. ScanPages reads one stream at a
        // time and reports a sequence that is never closed, an EMC with nothing open, and a sequence
        // that opens inside a text object and closes outside it, or the other way round.
        Assert.Empty(scan.Problems);
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso32000_1_14_6_2_ATaggedSequenceHasAnInlinePropertyListHoldingOnlyItsMcid(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, _) = Read(pdf);
        var tagged = scan.Sequences.Where(s => !s.Artifact).ToList();
        Assert.NotEmpty(tagged);

        // Table 320: BDC takes a tag name and a property list. Table 323 / 14.7.4.2: the list of a
        // content item holds MCID, an integer unique within the page's content. This writer holds
        // nothing else in it (no Lang, ActualText, Alt or Span).
        Assert.All(tagged, s =>
        {
            Assert.True(s.IsBdc, $"{s.Tag} on page {s.Page} is BDC");
            Assert.Equal($"<< /MCID {s.Mcid} >>", s.Properties);
        });
        foreach (var page in tagged.GroupBy(s => s.Page))
        {
            var mcids = page.Select(s => s.Mcid!.Value).ToList();
            Assert.Equal(mcids.Count, mcids.Distinct().Count());
            // The counter starts at 0 on each page and has no gaps here, which the parent tree's array relies on.
            Assert.Equal(Enumerable.Range(0, mcids.Count), mcids.Order());
        }
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso14289_1_7_1_NoArtifactIsInsideTaggedContentAndNoTaggedContentInsideAnArtifact(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, _) = Read(pdf);

        // The construct: tagged content is on the pages (and, in the fixtures that have a band, a box or a
        // border, so are artifacts).
        Assert.Contains(scan.Sequences, s => !s.Artifact);

        // 14.7.4.2: a content item's sequence holds no other content item; 14289-1 7.1 and Matterhorn
        // 01-003 and 01-004: artifacts are not nested in tagged content and the reverse. veraPDF 7.1-1
        // and 7.1-2 check the same. Every sequence here is outermost.
        Assert.All(scan.Sequences, s => Assert.Null(s.Parent));
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso14289_1_7_1_EveryPaintedObjectIsInAnArtifactOrATaggedSequence(string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, _) = Read(pdf);

        // The construct: text is painted in tagged sequences (and artifacts paint paths and text where the
        // fixture has bands, boxes or borders).
        Assert.Contains(scan.Sequences, s => !s.Artifact && s.ShowsText);

        // 14289-1 7.1 (veraPDF 7.1-3, Matterhorn 01-005): content is tagged real content or an artifact.
        // No painting operator (a show operator, a path paint, sh, Do) stands outside a sequence.
        Assert.Empty(scan.Unmarked);
    }

    // ── ISO 32000-1, 14.7: the structure tree, the parent tree and the content ──────────────────────

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso32000_1_14_7_4_4_EveryMcidIsOneStructureElementAndTheParentTreeSendsItThere(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, structure) = Read(pdf);

        // The construct: marked content and structure elements to match.
        var tagged = scan.Sequences.Where(s => !s.Artifact).ToList();
        Assert.NotEmpty(tagged);
        Assert.Contains(structure.All, e => e.Mcids.Any());

        // One to one, in both directions: a sequence's MCID is held by exactly one element whose type
        // is the sequence's tag (14.7.4.2: the tag should be the structure type), the page the element
        // names (Pg) is the page of the sequence, the parent tree entry of the page's StructParents key
        // holds that element at index MCID (14.7.4.4), and no element holds an MCID the page lacks.
        var matched = MatchContentToStructure(pdf, scan, structure);
        Assert.Equal(tagged.Count, matched.Count);
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso32000_1_14_7_4_4_StructParentsAreOnPagesWithTaggedContentAndEveryKeyIsInTheParentTree(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, structure) = Read(pdf);
        var parentTree = ReadParentTree(pdf, structure);

        var pagesWithContentItems = scan.Sequences.Where(s => !s.Artifact).Select(s => s.Page).Distinct().Order()
            .ToList();
        var keys = new Dictionary<int, long>();
        for (var i = 0; i < pdf.Reader.PageCount; i++)
        {
            var page = pdf.Reader.GetPage(i).Dictionary;
            // 14.7.4.4: at most one of StructParent and StructParents is in an object; a page holds the second.
            Assert.Null(page.Get(N("StructParent")));
            if (page.Get(N("StructParents")) is PdfInteger key)
                keys[i] = key.Value;
        }

        // A page has StructParents when and only when it holds a content item. A page of artifacts only has
        // none, and the parent tree has no entry for it.
        Assert.Equal(pagesWithContentItems, keys.Keys.Order());
        Assert.Equal(keys.Count, keys.Values.Distinct().Count());
        Assert.Equal(keys.Values.Order(), parentTree.Keys.Order());

        // ParentTreeNextKey is greater than every key in the tree (Table 322).
        var next = Assert.IsType<PdfInteger>(structure.Root.Get(N("ParentTreeNextKey"))).Value;
        Assert.True(next > parentTree.Keys.Max(), $"ParentTreeNextKey {next} exceeds {parentTree.Keys.Max()}");

        // Each entry is an array with one slot for each MCID of its page, and a slot holds an indirect
        // reference to an element.
        foreach (var (pageIndex, key) in keys)
        {
            var highest = scan.Sequences.Where(s => s.Page == pageIndex && !s.Artifact).Max(s => s.Mcid!.Value);
            var entries = parentTree[key];
            Assert.Equal(highest + 1, entries.Length);
            Assert.All(entries, e => Assert.IsType<PdfIndirectReference>(e));
        }
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso32000_1_14_7_2_TheRootHasOneDocumentChildAndEachElementHasItsRequiredKeys(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (_, structure) = Read(pdf);

        // Table 322 and 14.8.4.2: the root has Type StructTreeRoot, a K that is one element, the
        // top-level Document, and a ParentTree. No RoleMap, ClassMap or IDTree is written.
        Assert.Equal(["K", "ParentTree", "ParentTreeNextKey", "Type"],
            structure.Root.Entries.Select(e => e.Key.Value).Order());
        Assert.IsType<PdfIndirectReference>(structure.Root.Get(N("K")));
        Assert.Equal("Document", structure.Document.Type);
        Assert.Null(structure.Document.Parent);
        Assert.Single(structure.All, e => e.Type == "Document");

        // Table 323: Type StructElem, S, P and Pg. P is an indirect reference (ReadStructure asserted it
        // equals the element's real parent). Nothing else is written but Pg, K, A, Lang and Alt.
        Assert.All(structure.All, e =>
        {
            Assert.Subset(new HashSet<string> { "Type", "S", "P", "Pg", "K", "A", "Lang", "Alt" },
                e.Dict.Entries.Select(x => x.Key.Value).ToHashSet());
            // 14.7.4.2: an integer MCID in K is understood on the page named by Pg, so Pg is there.
            if (e.Mcids.Any())
                Assert.NotNull(e.Page);
        });

        // Table 349: Scope belongs to a TH, so no TD carries an attribute object and every TH carries one.
        Assert.All(structure.OfType("TD"), e => Assert.Null(e.Dict.Get(N("A"))));
        Assert.All(structure.OfType("TH"), e => Assert.NotNull(e.Dict.Get(N("A"))));

        // 14.7.4.2 forms: an element whose one kid is marked content holds it as an integer. A
        // marked-content reference is written only for a page other than the element's own, and only
        // a paragraph or heading that a page end splits has one (#285). Only a Link holds an object
        // reference, one (#550).
        Assert.All(structure.All, e =>
        {
            var references = e.Kids.Where(k => k.Kind == "MCR").ToList();
            Assert.All(references, k => Assert.NotEqual(e.Page, k.Page));
            if (references.Count > 0)
                Assert.Matches("^(P|H[1-6])$", e.Type);
            Assert.Equal(e.Type == "Link" ? 1 : 0, e.Kids.Count(k => k.Kind == "OBJR"));
            if (e.Kids is [{ Kind: "MCID" }])
                Assert.IsType<PdfInteger>(e.Dict.Get(N("K")));
        });
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso32000_1_14_8_4_EveryTypeWrittenIsAStandardTypeAndNoRoleMapIsWritten(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (_, structure) = Read(pdf);

        // 14.8.4, 14289-1 7.1 and 19005-2 6.7.3.4: a type is standard or role-mapped. All are standard,
        // so there is no RoleMap, and a standard type is not remapped (veraPDF 7.1-5 to 7.1-7).
        Assert.All(structure.All, e => Assert.Contains(e.Type, StandardTypes));
        Assert.Null(structure.Root.Get(N("RoleMap")));
        // The types this library writes for these constructs, and not the ones that need more than
        // this writer has: no Note (a footnote), THead, TBody, Span or H, and Link only under
        // PDF/UA-1 (#550). Code is written for a Preformatted with IsCode (#663) only, which none
        // of these files has.
        Assert.DoesNotContain(structure.All, e => e.Type is "Note" or "Code" or "THead" or "TBody" or "TFoot"
            or "Span" or "H" or "Aside" or "Title");
        if (claim != PdfConformance.PdfUA1)
            Assert.DoesNotContain(structure.All, e => e.Type == "Link");
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso32000_1_14_8_1_MarkInfoIsMarkedTrueAndNothingElse(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var markInfo = pdf.Dict(pdf.Catalog.Get(N("MarkInfo")));

        // Table 321, 19005-2 6.7.2.2 and 14289-1 7.1 (veraPDF 6.7.2.2-1, 6.2-1 and 7.1-4): Marked true; no
        // Suspects entry, whose default is false, and no UserProperties.
        Assert.Equal(["Marked"], markInfo.Entries.Select(e => e.Key.Value));
        Assert.Equal(PdfBoolean.True, markInfo.Get(N("Marked")));
        Assert.NotNull(pdf.Catalog.Get(N("StructTreeRoot")));
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void Iso14289_1_7_2_TheStructureOrderIsTheContentOrderAndItRunsDownThePage(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (scan, structure) = Read(pdf);
        var matched = MatchContentToStructure(pdf, scan, structure);

        // 14.8.2.3 and 14289-1 7.2: content in a logical order, here the reading order of a single
        // column. The leaves of the tree in pre-order are the sequences of the content stream in the
        // order they are written, and the baselines of the text they show never rise on a page.
        var treeOrder = structure.All.SelectMany(e => e.Kids.Where(k => k.Kind is "MCID" or "MCR")
            .Select(k => (Page: k.Page ?? e.Page!.Value, k.Mcid))).ToList();
        var contentOrder = scan.Sequences.Where(s => !s.Artifact).Select(s => (s.Page, s.Mcid!.Value)).ToList();
        Assert.Equal(contentOrder, treeOrder.Select(x => (x.Page, x.Mcid)).ToList());

        foreach (var page in matched.Select(m => m.Sequence).Where(s => s.FirstY is not null).GroupBy(s => s.Page))
        {
            var ys = page.Select(s => s.FirstY!.Value).ToList();
            for (var i = 1; i < ys.Count; i++)
                Assert.True(ys[i] <= ys[i - 1] + 0.01, $"page {page.Key}: baseline rises from {ys[i - 1]} to {ys[i]}");
        }
    }

    // ── ISO/TS 32005 Table 5: which element holds which ─────────────────────────────────────────

    // Table 5 children, read from ISO/TS 32005:2023 in pdftotext's layout mode and again in its plain
    // mode, keeping what agrees. Div takes the containment of its parent (ISO 32000-2, 14.8.4.4, Table 365). H1 to
    // H6 are Hn. A leaf element holds content items directly (Hn, P and Lbl list them).
    private static readonly Dictionary<string, string[]> Table5 = new()
    {
        ["Document"] =
        [
            "Document", "DocumentFragment", "Part", "Art", "Div", "Sect", "TOC", "Aside", "BlockQuote", "NonStruct",
            "Private", "P", "Note", "Code", "Hn", "H", "Title", "Link", "Annot", "Form", "FENote", "Index", "L",
            "Table", "Figure", "Formula", "Artifact",
        ],
        ["L"] = ["NonStruct", "Private", "L", "LI", "Caption", "Artifact"],
        ["Caption"] =
        [
            "Part", "Art", "Div", "Sect", "Aside", "BlockQuote", "NonStruct", "Private", "P", "Note", "Code", "Hn",
            "H", "Sub", "Lbl", "Em", "Strong", "Span", "Quote", "Link", "Reference", "Annot", "Form", "Ruby",
            "Warichu", "FENote", "Index", "L", "BibEntry", "Table", "Figure", "Formula", "Artifact",
        ],
        ["LI"] = ["Div", "NonStruct", "Private", "Lbl", "LBody", "Artifact"],
        ["Lbl"] =
        [
            "NonStruct", "Private", "Note", "Code", "Sub", "Em", "Strong", "Span", "Quote", "Link", "Reference",
            "Annot", "Form", "Ruby", "Warichu", "FENote", "BibEntry", "Figure", "Formula", "Artifact",
        ],
        ["LBody"] =
        [
            "Part", "Art", "Div", "Sect", "Aside", "BlockQuote", "NonStruct", "Private", "P", "Note", "Code", "Hn",
            "H", "Sub", "Em", "Strong", "Span", "Quote", "Link", "Reference", "Annot", "Form", "Ruby", "Warichu",
            "FENote", "Index", "L", "BibEntry", "Table", "Caption", "Figure", "Formula", "Artifact",
        ],
        ["Table"] = ["NonStruct", "Private", "TR", "THead", "TBody", "TFoot", "Caption", "Artifact"],
        ["TR"] = ["NonStruct", "Private", "TH", "TD", "Artifact"],
        ["TH"] =
        [
            "Art", "Div", "Sect", "NonStruct", "Private", "P", "Note", "Code", "Hn", "H", "Lbl", "Em", "Strong",
            "Span", "Quote", "Link", "Reference", "Annot", "Form", "Ruby", "Warichu", "FENote", "Index", "L",
            "BibEntry", "Table", "Figure", "Formula", "Artifact",
        ],
        ["TD"] =
        [
            "Art", "Div", "Sect", "NonStruct", "Private", "P", "Note", "Code", "Hn", "H", "Lbl", "Em", "Strong",
            "Span", "Quote", "Link", "Reference", "Annot", "Form", "Ruby", "Warichu", "FENote", "Index", "L",
            "BibEntry", "Table", "Figure", "Formula", "Artifact",
        ],
        ["P"] =
        [
            "NonStruct", "Private", "Note", "Code", "Sub", "Lbl", "Em", "Strong", "Span", "Quote", "Link",
            "Reference", "Annot", "Form", "Ruby", "Warichu", "FENote", "L", "BibEntry", "Table", "Figure",
            "Formula", "Artifact",
        ],
        ["Hn"] =
        [
            "Art", "Sect", "NonStruct", "Private", "Note", "Code", "Sub", "Lbl", "Em", "Strong", "Span", "Quote",
            "Link", "Reference", "Annot", "Form", "Ruby", "Warichu", "FENote", "BibEntry", "Figure", "Formula",
            "Artifact",
        ],
    };

    private static string Kind(string type) => type is "H1" or "H2" or "H3" or "H4" or "H5" or "H6" ? "Hn" : type;

    /// <summary>The element whose containment rules govern <paramref name="elem"/>'s children: a Div takes those
    /// of its nearest parent that is not a Div.</summary>
    private static string Governing(Elem elem)
    {
        var e = elem;
        while (e.Type == "Div" && e.Parent is not null)
            e = e.Parent;
        return Kind(e.Type);
    }

    private static List<string> Table5Violations(Structure structure)
    {
        var bad = new List<string>();
        foreach (var e in structure.All)
        {
            var allowed = Table5.GetValueOrDefault(Governing(e));
            foreach (var child in e.Children)
            {
                if (allowed is null || !allowed.Contains(Kind(child.Type)))
                    bad.Add($"{e.Type}>{child.Type}");
            }

            // Content items stand directly only in an element that lists them.
            if (e.Mcids.Any() && Kind(e.Type) is not ("P" or "Hn" or "Lbl" or "TH" or "TD" or "Figure" or "Caption" or "Link" or "Code"))
                bad.Add($"{e.Type}>content item");
        }

        return [.. bad.Distinct().Order()];
    }

    [Theory]
    [MemberData(nameof(TaggedFiles))]
    public void IsoTS32005_7_2_EveryParentAndChildPairWrittenIsInTable5ExceptALabelHoldingAP(
        string name, PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, claim));
        var (_, structure) = Read(pdf);
        var hasList = structure.All.Any(e => e.Type == "L");

        // The construct: a document with children.
        Assert.NotEmpty(structure.Document.Children);

        // The one pair Table 5 does not list is Lbl holding a P (#586). Nothing else is out of the table.
        Assert.Equal(hasList ? ["Lbl>P"] : [], Table5Violations(structure));
    }

    [Fact]
    public void IsoTS32005_7_2_TheNoteBlockDivTakesTheContainmentOfItsParent()
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(PdfConformance.PdfUA1, links: false));
        var (_, structure) = Read(pdf);
        var div = Assert.Single(structure.OfType("Div"));

        // A Div under the Document is allowed there and holds what the Document may hold (P), and its
        // own parent is Table 5's Document, not the root.
        Assert.Equal("Document", div.Parent!.Type);
        Assert.Equal("Document", Governing(div));
        Assert.All(div.Children, c => Assert.Contains(Kind(c.Type), Table5["Document"]));
    }

    [Fact(Skip = "Gap #586: a list label is written as Lbl > P > MCID, and ISO/TS 32005 Table 5 lists no P under Lbl; " +
        "the marked content belongs in Lbl itself.")]
    public void IsoTS32005_7_2_ALabelHoldsItsMarkedContentDirectly()
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(PdfConformance.PdfUA1, links: false));
        var (_, structure) = Read(pdf);
        Assert.NotEmpty(structure.OfType("Lbl"));
        Assert.Empty(Table5Violations(structure));
        Assert.All(structure.OfType("Lbl"), l => Assert.Single(l.Kids, k => k.Kind == "MCID"));
    }

    // ── ISO 14289-1 7.2 and ISO 19005-2 6.7.4: languages ───────────────────────────────────────────

    private static string LangOf(Elem e) => e.Dict.Get(N("Lang")) is { } l ? TextString(l) : "";

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_2_ALanguageSetOnAnElementIsLangOnItsStructureElementAndOnNoOther(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("languages", claim));
        var (scan, structure) = Read(pdf);
        var byText = structure.All.Where(e => e.Mcids.Any()).ToDictionary(
            e => Text(pdf, scan.Sequences.Single(s => !s.Artifact && s.Page == e.Page && s.Mcid == e.Mcids.Single())).TrimEnd(' '),
            e => e);

        // The construct: a paragraph, a heading, a note-block paragraph, a list item and two cells, each
        // in another language.
        Assert.Equal("nl-NL", LangOf(byText["x"]));
        Assert.Equal("fr", LangOf(byText["y"]));
        Assert.Equal("de", LangOf(byText["n"]));
        Assert.Equal("es", LangOf(byText["i"]));

        // 14.9.2.3: Lang on a structure element applies to its content and descendants. For a cell it is
        // on the TH or TD and the P below inherits it; the Div of a note block, the list and a
        // Preformatted block with no Language set carry none.
        Assert.Equal("it", LangOf(byText["h"].Parent!));
        Assert.Equal("pt-BR", LangOf(byText["c"].Parent!));
        Assert.Equal("", LangOf(Assert.Single(structure.OfType("Div"))));
        Assert.Equal("", LangOf(byText["code"]));
        Assert.Equal(6, structure.All.Count(e => e.Dict.Get(N("Lang")) is not null));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso19005_2_6_7_4_ALanguageIsWrittenAsATextStringOfTheTagGiven(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("languages", claim));
        var (_, structure) = Read(pdf);

        // ISO 32000-1 14.9.2.2: a language identifier is a text string. The tags are read back as given,
        // case kept, and veraPDF's rule 6.7.4-1 (7.2-29 under UA-1) accepts them.
        var withLang = structure.All.Where(e => e.Dict.Get(N("Lang")) is not null).ToList();
        Assert.Equal(["de", "es", "fr", "it", "nl-NL", "pt-BR"], withLang.Select(LangOf).Order());
        Assert.All(withLang, e => Assert.IsType<PdfLiteralString>(e.Dict.Get(N("Lang"))));
    }

    [Fact]
    public void Iso19005_2_6_7_4_AValueThatIsNotALanguageTagIsReportedUnderALevelAClaim()
    {
        LayoutDocument Build(bool strict) => G3Fixtures.Probe(PdfConformance.PdfA2a, (d, font) =>
        {
            d.Add(new Paragraph("x", new TextStyle { FontRef = font, FontSize = 11 }) { Language = "not a tag!" });
            d.StrictDiagnostics = strict;
        });

        // A default save still saves, writes the value as given, and lists it as a diagnostic that names the
        // clause; strict mode refuses it. 14.9.2.2 of ISO 32000-1 names RFC 3066, whose grammar has no space.
        var doc = Build(strict: false);
        var bytes = Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == VellumPdf.Layout.LayoutDiagnosticCode.LanguageNotATag);
        Assert.Equal("ISO 19005-2:2011, 6.7.4", item.Clause);
        Assert.Equal(VellumPdf.Layout.LayoutElementKind.Paragraph, item.ElementKind);
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);
        Assert.Contains("not a tag!", structure.All.Select(LangOf));
        Assert.Contains(nameof(VellumPdf.Layout.LayoutDiagnosticCode.LanguageNotATag), Assert.Throws<InvalidOperationException>(() => Save(Build(strict: true))).Message);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_2_APreformattedBlockCanDeclareItsLanguage(PdfConformance claim)
    {
        var doc = G3Fixtures.Probe(claim, (d, font) =>
            d.Add(new Preformatted("code", new TextStyle { FontRef = font, FontSize = 11 }) { Language = "de" }));

        using var pdf = new Pdf(Save(doc));
        var (_, structure) = Read(pdf);

        // ISO 32000-1 14.9.2.3: Lang on the structure element applies to its content.
        var block = Assert.Single(structure.OfType("P"));
        Assert.Equal("de", LangOf(block));
        Assert.Single(structure.All, e => e.Dict.Get(N("Lang")) is not null);
    }
}
