// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

// The constructs of v2.4 that write structure: a note block (#721), a heading and a list item built from
// runs (#654, #367), tables whose rows are all headers (#649) and cells built from runs (#698), and a
// Preformatted block (#662).
public sealed partial class ConformanceAuditG3Tests
{
    private static List<Elem> Leaves(Structure structure) => [.. structure.All.Where(e => e.Mcids.Any())];

    private static string TextOfElem(Pdf pdf, Scan scan, Elem e) =>
        Text(pdf, scan.Sequences.Single(s => !s.Artifact && s.Page == e.Page && s.Mcid == e.Mcids.Single()));

    // ── NoteBlock: one Div, paragraphs as children, the box an artifact (#721) ──────────────────────

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso32000_1_14_8_4_2_ANoteBlockIsOneDivHoldingOnePPerParagraphAndItsBoxIsAnArtifact(
        PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (scan, structure) = Read(pdf);

        // The construct: the Div, with the block's three paragraphs (the middle one empty) as its children.
        var div = Assert.Single(structure.OfType("Div"));
        Assert.Equal(["P", "P", "P"], div.Children.Select(c => c.Type));
        Assert.DoesNotContain(div.Kids, k => k.Kind == "MCID");
        Assert.Equal("Document", div.Parent!.Type);
        Assert.All(div.Children, c => Assert.Single(c.Kids));
        Assert.Equal(["First note paragraph.", "", "Third note paragraph."],
            div.Children.Select(c => TextOfElem(pdf, scan, c)));

        // 14.8.4.2: a Div is a grouping element, so it holds no content item itself and is a Div in every
        // file (it is a standard type in the PDF 1.7 namespace, so no role map or namespace is needed).
        // The block is not a Table and is not a Note (14289-1 7.9 is about footnotes).
        Assert.DoesNotContain(structure.OfType("Div"), e => e.Mcids.Any());

        // The box is an artifact: a bare BMC sequence of two fills (the background and the one path that
        // holds the four border bars), on the page before the first paragraph's sequence, and it is
        // matched to no structure element.
        var first = scan.Sequences.Single(s => !s.Artifact && s.Page == div.Children[0].Page
            && s.Mcid == div.Children[0].Mcids.Single());
        var box = Assert.Single(scan.Sequences,
            s => s.Artifact && s.Page == first.Page && s.Ops.SequenceEqual(["f", "f"]));
        Assert.False(box.IsBdc);
        Assert.Equal("", box.Properties);
        Assert.True(scan.Sequences.IndexOf(box) < scan.Sequences.IndexOf(first));
        Assert.Empty(box.Shown);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso32000_1_14_8_4_2_ABlankParagraphInANoteBlockWritesAnEmptyPWithAMarkedContentSequence(
        PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (scan, structure) = Read(pdf);
        var blank = Assert.Single(Leaves(structure), e => e.Parent!.Type == "Div" && TextOfElem(pdf, scan, e) == "");

        // A pin of the output, not a clause: the sequence is empty (no show operator), which 14.6.3 allows,
        // and the P is empty, which no clause forbids. The same shape as an empty table cell (#589).
        var seq = scan.Sequences.Single(s => !s.Artifact && s.Page == blank.Page && s.Mcid == blank.Mcids.Single());
        Assert.Empty(seq.Ops);
        Assert.Equal("P", seq.Tag);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso32000_1_14_8_4_2_ANoteBlockThatSplitsIsOneDivWithOnePPerFragmentOfAParagraph(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("split-note", claim));
        var (scan, structure) = Read(pdf);

        // The construct: the block's two paragraphs, the first cut by the page end, so 2 pages and 3 fragments.
        Assert.Equal(2, pdf.Reader.PageCount);
        var div = Assert.Single(structure.OfType("Div"));

        // One Div for the block (not one for each page): the later fragments are children of the first
        // piece's Div. A paragraph that crosses the page is two P elements, one for each fragment (#285);
        // 14289-1 and ISO 19005-2 do not forbid it.
        Assert.Equal([0, 1, 1], div.Children.Select(c => c.Page!.Value));
        Assert.Equal(0, div.Page);
        MatchContentToStructure(pdf, scan, structure);
        // The box is an artifact on each of the two pages, and unmatched.
        Assert.Equal(2, scan.Sequences.Count(s => s.Artifact && s.Ops.SequenceEqual(["f", "f"])));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_2_AnEmptyParagraphOrHeadingWritesAnEmptyElementWithAMarkedContentSequence(
        PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("empties", claim));
        var (scan, structure) = Read(pdf);

        // The construct: a paragraph and a heading of the empty string, then a paragraph of one letter.
        var leaves = Leaves(structure);
        Assert.Equal(["P", "H1", "P"], leaves.Select(e => e.Type));
        Assert.Equal(["", "", "x"], leaves.Select(e => TextOfElem(pdf, scan, e)));

        // A pin of the output, not a clause: the first two sequences paint nothing, so a P and an H1 stand
        // for no content (the shape of #589 for an empty cell). 14.6.3 allows an empty marked-content
        // sequence and no shall of ISO 14289-1 or ISO 19005-2 forbids the elements, so veraPDF passes.
        var sequences = scan.Sequences.Where(s => !s.Artifact).ToList();
        Assert.Equal([0, 0, 1], sequences.Select(s => s.Ops.Count));
    }

    [Fact(Skip = "Gap #760 (class of #589): an empty paragraph, heading or note-block paragraph " +
        "is written as an empty P or Hn with a marked-content sequence that paints nothing; a heading that is " +
        "empty is a heading a reader can land on and hear nothing.")]
    public void Iso14289_1_7_2_AnEmptyParagraphOrHeadingWritesNoStructureElement()
    {
        using var pdf = new Pdf(G3Fixtures.File("empties", PdfConformance.PdfUA1));
        var (scan, structure) = Read(pdf);
        Assert.All(Leaves(structure), e => Assert.NotEqual("", TextOfElem(pdf, scan, e)));
        Assert.DoesNotContain(scan.Sequences, s => !s.Artifact && s.Ops.Count == 0);
    }

    private static readonly string[] WrappingFixtures = ["split-heading", "split-list", "split-note"];

    /// <summary>The text of every tagged sequence of a wrapping fixture that holds the words of its filler, joined.</summary>
    private static List<string> WordsText(string name)
    {
        using var pdf = new Pdf(G3Fixtures.File(name, PdfConformance.PdfUA1));
        var (scan, _) = Read(pdf);
        return [.. scan.Sequences.Where(s => !s.Artifact).Select(s => Text(pdf, s)).Where(t => t.Contains("word1"))];
    }

    [Fact]
    public void Iso19005_2_6_7_3_2_AWordEndingAtASoftLineEndOfAHeadingAListItemOrANoteParagraphJoinsTheNextLineWithoutASpace()
    {
        // The construct: a heading, a list item and a note-block paragraph of words "wordN" that wrap over lines.
        foreach (var name in WrappingFixtures)
        {
            var texts = WordsText(name);
            Assert.NotEmpty(texts);

            // The pin of #588: the last show string of each wrapped line has no trailing space, so the
            // words of two lines read as one, which 14.8.2.5 and ISO 19005-2 6.7.3.2 do not allow.
            Assert.Contains(texts, t => System.Text.RegularExpressions.Regex.IsMatch(t, @"word\d+word\d+"));
        }
    }

    [Fact(Skip = "Gap #588: the last show string of a line that wrapped at a space has no trailing space, in a " +
        "heading, a list item and a note-block paragraph as in a paragraph.")]
    public void Iso19005_2_6_7_3_2_AWordEndingAtASoftLineEndOfAHeadingAListItemOrANoteParagraphHasASpaceInItsShowString()
    {
        foreach (var name in WrappingFixtures)
        {
            Assert.DoesNotContain(WordsText(name),
                t => System.Text.RegularExpressions.Regex.IsMatch(t, @"word\d+word\d+"));
        }
    }

    // ── Heading and ListItem from runs: one element and one sequence (#654, #367) ───────────────────

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_4_AHeadingFromRunsIsOneHnWithOneMarkedContentSequence(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim));
        var (scan, structure) = Read(pdf);

        // The construct: a heading of one run and a heading of three runs (plain, bold, link).
        var h1 = Assert.Single(structure.OfType("H1"));
        var h2 = Assert.Single(structure.OfType("H2"));
        Assert.Equal("Chapter one", TextOfElem(pdf, scan, h1));
        var tagged = claim == PdfConformance.PdfUA1;
        Assert.Equal(tagged ? "A heading with bold " : "A heading with bold and a link", TextOfElem(pdf, scan, h2));

        // 14289-1 7.4: heading tags for headings. One Hn holding one MCID, whatever the number of runs; the
        // runs are show strings (three fonts' worth of operators) in one sequence. Under PDF/UA-1 the
        // run that links stands in a Link inside the Hn (#550).
        Assert.Equal(tagged ? 2 : 1, h2.Kids.Count);
        var seq = scan.Sequences.Single(s => !s.Artifact && s.Page == h2.Page && s.Mcid == h2.Mcids.Single());
        Assert.Equal("H2", seq.Tag);
        Assert.Equal(tagged ? 2 : 3, seq.Ops.Count(o => o == "Tj"));
        if (tagged)
            Assert.Equal("and a link", TextOfElem(pdf, scan, Assert.Single(h2.Children)));
        Assert.Equal(["Document", "Document"], [h1.Parent!.Type, h2.Parent!.Type]);
        // The first heading is H1 and the next is H2, so numbered headings descend without skipping (7.4.2;
        // veraPDF 7.4.2-1 passes). A weakly structured document: no H is written (7.4.4).
        Assert.Equal(["H1", "H2"], structure.All.Where(e => e.Type.StartsWith('H')).Select(e => e.Type));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_4_ARunThatLinksIsATaggedLinkUnderUa1InAHeadingAndAListItemButNotInACell(
        PdfConformance claim)
    {
        var bytes = G3Fixtures.MainFile(claim);
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);

        // The construct: the link annotations of the heading and the list item, and without PDF/UA-1 the one of the
        // run cell, which that claim refuses (#550, #745).
        var links = AnnotationsOf(pdf);
        Assert.Equal(claim == PdfConformance.PdfUA1 ? 2 : 3, links.Count);
        Assert.All(links, l => Assert.Equal(G3Fixtures.Link, System.Text.Encoding.ASCII.GetString(
            Assert.IsType<PdfLiteralString>(pdf.Dict(l.Dict.Get(N("A"))).Get(N("URI"))).Bytes.ToArray())));

        // Under PDF/UA-1 the heading's and the list item's links are tagged, each with StructParent and
        // Contents (14289-1 7.18.5). Under PDF/A-2a none is tagged (19005-2 6.7.6 says Contents should be present).
        var expected = claim == PdfConformance.PdfUA1 ? 2 : 0;
        Assert.Equal(expected, structure.OfType("Link").Count());
        Assert.Equal(expected, links.Count(l => l.Dict.Get(N("StructParent")) is not null));
        Assert.Equal(expected, links.Count(l => l.Dict.Get(N("Contents")) is not null));
        Assert.Empty(VeraPdfFailures(Flavour(claim), bytes));
    }

    [Fact(Skip = "Gap #550: a link in a table cell run is not tagged, so a PDF/UA-1 save refuses it; " +
        "ISO 14289-1 7.18.5 wants a Link element holding an OBJR to it, and Contents.")]
    public void Iso14289_1_7_18_5_ARunThatLinksIsATaggedLinkWithContents()
    {
        var bytes = Save(G3Fixtures.MainDocument(PdfConformance.PdfUA1, cellLink: true));
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);
        Assert.Equal(3, structure.OfType("Link").Count());
        Assert.All(AnnotationsOf(pdf), l => Assert.NotNull(l.Dict.Get(N("StructParent"))));
        Assert.Empty(VeraPdfFailures("ua1", bytes));
    }

    [Fact]
    public void Iso14289_1_7_4_AHeadingLevelBecomesTheNumberedTypeAndLevelsPastTheFifthAreWrittenAsH6()
    {
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var style = new TextStyle { FontRef = font, FontSize = 11 };
            for (var level = 0; level <= 6; level++)
                d.Add(new Heading("h" + level, style) { Level = level });
        });
        using var pdf = new Pdf(Save(doc));
        var (_, structure) = Read(pdf);

        // The construct: seven headings. Level 0 is H1 and so on up to H6; a level of 6 is H6 as well (#514),
        // where ISO 14289-1 7.4.3 would let it be H7. The pin is of today's output, not a verdict.
        Assert.Equal(["H1", "H2", "H3", "H4", "H5", "H6", "H6"],
            structure.All.Where(e => e.Type.StartsWith('H')).Select(e => e.Type));
    }

    [Fact(Skip = "Gap #514: a heading level past the fifth is written as H6; ISO 14289-1 7.4.3 has H7 and up for " +
        "a heading that needs them.")]
    public void Iso14289_1_7_4_3_AHeadingPastTheSixthLevelIsAnH7()
    {
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var style = new TextStyle { FontRef = font, FontSize = 11 };
            for (var level = 0; level <= 6; level++)
                d.Add(new Heading("h" + level, style) { Level = level });
        });
        using var pdf = new Pdf(Save(doc));
        var (_, structure) = Read(pdf);
        Assert.Equal("H7", structure.All.Last(e => e.Type.StartsWith('H')).Type);
    }

    [Fact]
    public void Iso14289_1_7_4_2_AFirstHeadingBelowLevelOneIsWrittenAsGivenAndVeraPdfRefusesTheFile()
    {
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var style = new TextStyle { FontRef = font, FontSize = 11 };
            d.Add(new Heading("a", style) { Level = 2 });
            d.Add(new Heading("b", style) { Level = 0 });
        });
        var bytes = Save(doc);
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);

        // The construct: H3 is the first heading. 14289-1 7.4.2 wants H1 first; the writer writes what the
        // caller's levels say, and the save reports the first heading (#767), so the file is refused
        // by veraPDF's 7.4.2-1 and by the clause.
        Assert.Equal(["H3", "H1"], structure.All.Where(e => e.Type.StartsWith('H')).Select(e => e.Type));
        var report = Assert.Single(doc.Diagnostics, d => d.Code == VellumPdf.Layout.LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
        Assert.Equal(0, report.ElementIndex);
        Assert.Equal(["7.4.2-1"], VeraPdfFailures("ua1", bytes).Distinct().Order());
    }

    [Theory]
    [InlineData(2, -1)]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void Iso14289_1_7_4_2_AFirstHeadingBelowLevelOneOrASkippedLevelIsReportedUnderThePdfUa1Claim(
        int first, int second)
    {
        LayoutDocument Build(bool strict) => G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var style = new TextStyle { FontRef = font, FontSize = 11 };
            d.Add(new Heading("a", style) { Level = first });
            if (second >= 0)
                d.Add(new Heading("b", style) { Level = second });
            d.StrictDiagnostics = strict;
        });

        // A default save still saves, and lists the case as a diagnostic that names the clause; strict
        // mode refuses it. The first heading is the one reported for (2, -1) and (2, 0), the second for (0, 2).
        var doc = Build(strict: false);
        var bytes = Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == VellumPdf.Layout.LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
        Assert.Equal("ISO 14289-1:2014, 7.4.2", item.Clause);
        Assert.Equal(first == 2 ? 0 : 1, item.ElementIndex);
        Assert.Contains("7.4.2-1", VeraPdfFailures("ua1", bytes));
        Assert.Contains(nameof(VellumPdf.Layout.LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa), Assert.Throws<InvalidOperationException>(() => Save(Build(strict: true))).Message);
    }

    [Fact]
    public void Iso14289_1_7_4_2_ADescentThatSkipsNoLevelSavesUnderPdfUa1AndVeraPdfPassesIt()
    {
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var style = new TextStyle { FontRef = font, FontSize = 11 };
            foreach (var level in new[] { 0, 1, 2, 2, 1 })
                d.Add(new Heading("h" + level, style) { Level = level });
            d.StrictDiagnostics = true;
        });
        var bytes = Save(doc);
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);

        // The construct: H1 H2 H3 H3 H2, the clause's own note 1 shape.
        Assert.Equal(["H1", "H2", "H3", "H3", "H2"], structure.All.Where(e => e.Type.StartsWith('H')).Select(e => e.Type));
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == VellumPdf.Layout.LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
        Assert.Empty(VeraPdfFailures("ua1", bytes));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_4_AHeadingThatSplitsAcrossAPageIsOneHnForEachPage(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("split-heading", claim));
        var (scan, structure) = Read(pdf);

        // The construct: a heading of 40 words at 18 point that the page end cuts.
        Assert.Equal(2, pdf.Reader.PageCount);
        var headings = structure.OfType("H1").ToList();

        // A pin: one H1 for each page (#285), where the heading is one logical element. Neither
        // ISO 14289-1 nor ISO 19005-2 says a heading must be one element, and the text of the two H1
        // elements read in order is the whole heading.
        Assert.Equal([0, 1], headings.Select(h => h.Page!.Value));
        Assert.Equal(Words(40).Replace(" ", ""),
            string.Concat(headings.Select(h => TextOfElem(pdf, scan, h))).Replace(" ", ""));
        MatchContentToStructure(pdf, scan, structure);
    }

    private static string Words(int count) => G3Fixtures.Words(count);

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_6_AListItemFromRunsIsLiWithLblAndLBodyAndOneSequenceForTheBody(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (scan, structure) = Read(pdf);

        // The construct: a list of two items, the first built from three runs.
        var list = Assert.Single(structure.OfType("L"));
        Assert.Equal(["LI", "LI"], list.Children.Select(c => c.Type));
        Assert.All(list.Children, li => Assert.Equal(["Lbl", "LBody"], li.Children.Select(c => c.Type)));

        // 14289-1 7.6: LI holds Lbl and LBody. The label is the bullet, and the body holds one P with one
        // MCID for the item whatever the number of runs (three show strings in one sequence). The label's
        // P is #586.
        var item = list.Children[0];
        var body = Assert.Single(item.Children[1].Children);
        Assert.Equal("P", body.Type);
        Assert.Equal("Item with bold and a link", TextOfElem(pdf, scan, body));
        var seq = scan.Sequences.Single(s => !s.Artifact && s.Page == body.Page && s.Mcid == body.Mcids.Single());
        Assert.Equal(3, seq.Ops.Count(o => o == "Tj"));
        var label = Assert.Single(item.Children[0].Children);
        Assert.Equal("•", TextOfElem(pdf, scan, label));
        Assert.Equal("P", label.Type);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_6_AnItemThatSplitsContinuesInALBodyAloneInAnotherL(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("split-list", claim));
        var (scan, structure) = Read(pdf);

        // The construct: one ordered item whose text the page end cuts.
        Assert.Equal(2, pdf.Reader.PageCount);
        var lists = structure.OfType("L").ToList();

        // A pin (#285): the continuation is a second L > LI > LBody with no Lbl, on the next page. LI may
        // hold LBody alone (14289-1 7.6 says Lbl and LBody "may be included"; veraPDF 7.2-20 passes).
        Assert.Equal(2, lists.Count);
        Assert.Equal(["Lbl", "LBody"], lists[0].Children.Single().Children.Select(c => c.Type));
        Assert.Equal(["LBody"], lists[1].Children.Single().Children.Select(c => c.Type));
        MatchContentToStructure(pdf, scan, structure);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_6_AnOrderedListCarriesListNumberingDecimalUnderUaOneAndNothingUnderPdfA2a(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("split-list", claim));
        var (_, structure) = Read(pdf);

        // The construct: an ordered list with the label "1.", split over two pages into two L elements.
        var lists = structure.OfType("L").ToList();
        Assert.Equal(2, lists.Count);
        Assert.NotEmpty(lists[0].Children);

        // 14289-1 7.6 wants ListNumbering on the L of an ordered list, and ISO 32000-1 14.8.5.5 Table 347
        // calls it optional, so only the PDF/UA-1 claim writes it (#515). veraPDF has no rule for it
        // (Matterhorn 16-001 is human-only for the tool), so the dictionary is read here.
        if (claim == PdfConformance.PdfUA1)
        {
            Assert.All(lists, l =>
            {
                var attrs = pdf.Dict(l.Dict.Get(N("A")));
                Assert.Equal(["ListNumbering", "O"], attrs.Entries.Select(e => e.Key.Value).Order(StringComparer.Ordinal));
                Assert.Equal("List", Assert.IsType<PdfName>(attrs.Get(N("O"))).Value);
                Assert.Equal("Decimal", Assert.IsType<PdfName>(attrs.Get(N("ListNumbering"))).Value);
            });
        }
        else
        {
            Assert.All(lists, l => Assert.Null(l.Dict.Get(N("A"))));
        }

        // Nowhere in the tree is another attribute dictionary but the Table owner's and, under UA-1, the List's.
        var allowed = claim == PdfConformance.PdfUA1 ? new[] { "Table", "List" } : ["Table"];
        Assert.All(structure.All.Where(e => e.Dict.Get(N("A")) is not null), e =>
            Assert.Contains(Assert.IsType<PdfName>(pdf.Dict(e.Dict.Get(N("A"))).Get(N("O"))).Value, allowed));
    }

    // ── Tables: all header rows (#649) and cells from runs (#698) ──────────────────────────────

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_5_EveryCellOfAnAllHeaderTableIsAThWithAColumnScopeAndOnePerCell(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (scan, structure) = Read(pdf);

        // The construct: the first table, two rows of two header cells.
        var table = structure.OfType("Table").First();
        Assert.Equal(["TR", "TR"], table.Children.Select(c => c.Type));
        var cells = table.Children.SelectMany(r => r.Children).ToList();
        Assert.Equal(4, cells.Count);

        // 14289-1 7.5 (veraPDF 7.5-1, Matterhorn 15-003): a TH has Scope; ISO 32000-1 Table 349: the owner
        // is Table, the value Row, Column or Both, and a span of 1 is not written. The cell holds one P.
        Assert.All(cells, c =>
        {
            Assert.Equal("TH", c.Type);
            var attrs = pdf.Dict(c.Dict.Get(N("A")));
            Assert.Equal(["O", "Scope"], attrs.Entries.Select(e => e.Key.Value).Order());
            Assert.Equal("Table", Assert.IsType<PdfName>(attrs.Get(N("O"))).Value);
            Assert.Equal("Column", Assert.IsType<PdfName>(attrs.Get(N("Scope"))).Value);
            Assert.Equal("P", Assert.Single(c.Children).Type);
        });
        Assert.Equal(["Name", "Value", "Second header", "row"],
            cells.Select(c => TextOfElem(pdf, scan, c.Children[0])));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_5_ACellFromRunsIsOnePWithOneSequenceAndAHeaderRowIsTh(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim));
        var (scan, structure) = Read(pdf);

        // The construct: the second table, a header row then a row of two cells built from runs, one
        // with two runs (plain, bold) and one that is a link.
        var table = structure.OfType("Table").Last();
        Assert.Equal(["TH", "TH"], table.Children[0].Children.Select(c => c.Type));
        Assert.Equal(["TD", "TD"], table.Children[1].Children.Select(c => c.Type));

        // A cell of runs is one P with one MCID, whatever the number of runs, as a string cell is (14.8.4.3.4,
        // Table 337: TR holds TH and TD, which hold the content). The link's annotation is outside the tree.
        var runs = table.Children[1].Children[0].Children.Single();
        Assert.Equal("cell with bold", TextOfElem(pdf, scan, runs));
        Assert.Equal(2, scan.Sequences.Single(s => !s.Artifact && s.Page == runs.Page && s.Mcid == runs.Mcids.Single())
            .Ops.Count(o => o == "Tj"));
        Assert.Equal("a link", TextOfElem(pdf, scan, table.Children[1].Children[1].Children.Single()));
        Assert.Equal(claim == PdfConformance.PdfUA1 ? 2 : 3, AnnotationsOf(pdf).Count);
        // The data cells hold no Scope: it belongs to TH (Table 349).
        Assert.Null(table.Children[1].Children[0].Dict.Get(N("A")));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_5_AnAllHeaderTableThatSplitsIsOneTablePerPageOfThCells(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("table-all-header", claim));
        var (scan, structure) = Read(pdf);

        // The construct: 40 header rows over three pages.
        Assert.Equal(3, pdf.Reader.PageCount);
        var tables = structure.OfType("Table").ToList();

        // A pin (#285): one Table for each page. Every cell of every page is a TH with Scope, so an
        // all-header table has no TD (the cut slice of a row #516 splits is the only TD there can be).
        Assert.Equal([0, 1, 2], tables.Select(t => t.Page!.Value));
        Assert.Equal(40, tables.Sum(t => t.Children.Count));
        Assert.All(tables.SelectMany(t => t.Children).SelectMany(r => r.Children), c => Assert.Equal("TH", c.Type));
        Assert.All(tables.SelectMany(t => t.Children).SelectMany(r => r.Children),
            c => Assert.NotNull(c.Dict.Get(N("A"))));
        MatchContentToStructure(pdf, scan, structure);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_5_ATableOnOnePageCarriesNoBBox(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (_, structure) = Read(pdf);

        // The construct: two tables, each wholly on the first page (a table that appears in its entirety on a
        // single page is what Table 344 of ISO 32000-1 requires a BBox for).
        var tables = structure.OfType("Table").ToList();
        Assert.Equal(2, tables.Count);
        Assert.All(tables, t => Assert.All(t.Children.SelectMany(r => r.Children), c => Assert.Equal(0, c.Page)));

        // The pin behind #587: no element holds a Layout attribute object, and the only attribute object in
        // the tree is the Table-owned Scope of a TH. veraPDF has no rule for it (its BBox rule is for page
        // boundaries).
        Assert.All(structure.All.Where(e => e.Dict.Get(N("A")) is not null), e =>
            Assert.Equal("Table", Assert.IsType<PdfName>(pdf.Dict(e.Dict.Get(N("A"))).Get(N("O"))).Value));
        Assert.All(tables, t => Assert.Null(t.Dict.Get(N("A"))));
    }

    [Fact(Skip = "Gap #587: a table that appears in its entirety on one page has no BBox; ISO 32000-1 Table 344 " +
        "requires it (ISO 32000-2 makes it optional, with a should for content that does not reflow).")]
    public void Iso32000_1_14_8_5_4_3_ATableThatFitsOnOnePageCarriesItsBBox()
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(PdfConformance.PdfUA1, links: false));
        var (scan, structure) = Read(pdf);
        Assert.All(structure.OfType("Table"), t =>
        {
            var attrs = pdf.Dict(t.Dict.Get(N("A")));
            Assert.Equal("Layout", Assert.IsType<PdfName>(attrs.Get(N("O"))).Value);
            var box = pdf.Array(attrs.Get(N("BBox"))).Items().Select(Number).ToArray();
            Assert.Equal(4, box.Length);

            // The rectangle that encloses the table's visible content: the two columns of 150 points from the
            // left margin of 40, and every cell's text origin inside it.
            Assert.Equal(40, box[0], 1);
            Assert.Equal(300, box[2] - box[0], 1);
            var origins = t.Children.SelectMany(r => r.Children).SelectMany(c => c.Children)
                .Select(p => scan.Sequences.Single(s => !s.Artifact && s.Page == p.Page && s.Mcid == p.Mcids.Single()))
                .Select(s => s.Shown[0]).ToList();
            Assert.All(origins, o =>
            {
                Assert.InRange(o.X, box[0], box[2]);
                Assert.InRange(o.Y, box[1], box[3]);
            });
        });
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_2_AnEmptyListItemAWhiteSpaceParagraphAnEmptyPreformattedAndAnEmptyCellWriteEmptyElements(
        PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("empty-more", claim));
        var (scan, structure) = Read(pdf);

        // The construct: a white-space paragraph, a list of two empty items, a table with an empty cell and
        // a cell "x", and a Preformatted block of the empty string.
        var leaves = Leaves(structure);
        Assert.Equal(["", "\u2022", "", "\u2022", "", "", "x", ""], leaves.Select(e => TextOfElem(pdf, scan, e)));

        // A pin (class of #589): each empty text is an element whose sequence paints nothing, except the
        // empty cell, whose sequence shows an empty string with Tj (a show operator that draws no glyph).
        var ops = leaves.Select(e => scan.Sequences.Single(s => !s.Artifact && s.Page == e.Page
            && s.Mcid == e.Mcids.Single()).Ops.Count(o => o == "Tj")).ToList();
        Assert.Equal([0, 1, 0, 1, 0, 1, 1, 0], ops);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_5_AHeaderRowThatRepeatsOnAContinuationPageIsTaggedAgainAsRealContent(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("table-header-data", claim));
        var (scan, structure) = Read(pdf);

        // The construct: a header row and 60 data rows over four pages.
        Assert.Equal(4, pdf.Reader.PageCount);
        var tables = structure.OfType("Table").ToList();
        Assert.Equal(4, tables.Count);

        // A pin of what #582 describes: the header row is drawn again on the continuation pages and
        // written as a TR of TH with real content (MCIDs, not an artifact), so "H1" and "H2" are in the tree
        // four times. 14289-1 7.5 does not forbid it.
        Assert.All(tables, t => Assert.Equal(["TH", "TH"], t.Children[0].Children.Select(c => c.Type)));
        Assert.Equal(4, Leaves(structure).Count(e => TextOfElem(pdf, scan, e) == "H1"));
    }

    // ── Preformatted: one P for each drawn piece (#662) ─────────────────────────────────────────

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_2_APreformattedBlockThatSplitsIsOnePPerPieceAndNeverACode(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(claim, links: false));
        var (scan, structure) = Read(pdf);

        // The construct: 40 lines of code, of which the page holds 15.
        Assert.Equal(2, pdf.Reader.PageCount);
        var pieces = structure.Document.Children.Where(c => c.Type == "P" && c.Mcids.Any()
            && TextOfElem(pdf, scan, c).Contains("code()")).ToList();
        Assert.Equal(2, pieces.Count);

        // One P for each piece, each with one MCID and one sequence tagged P, in the Document as a block
        // paragraph is. The type is P and not Code (#663): ISO 14289-1 7.2 asks for the most appropriate
        // tag, which no validator checks. The lines are separate show strings in one text object.
        Assert.Equal([0, 1], pieces.Select(p => p.Page!.Value));
        Assert.All(pieces, p => Assert.Single(p.Kids));
        var lines = pieces.Select(p => scan.Sequences.Single(s => !s.Artifact && s.Page == p.Page
            && s.Mcid == p.Mcids.Single()).Ops.Count(o => o == "Tj")).ToList();
        Assert.Equal([15, 25], lines);
        Assert.DoesNotContain(structure.All, e => e.Type == "Code");
        var all = string.Concat(pieces.Select(p => TextOfElem(pdf, scan, p)));
        Assert.Equal(40, System.Text.RegularExpressions.Regex.Matches(all, @"line \d\d  code\(\)").Count);
    }

    [Fact(Skip = "Gap #663: a Preformatted block that holds code is P > MCID and not P > Code > MCID; " +
        "ISO 14289-1 7.2 asks for the most appropriate tag.")]
    public void Iso14289_1_7_2_ACodeBlockIsAPHoldingACode()
    {
        using var pdf = new Pdf(G3Fixtures.MainFile(PdfConformance.PdfUA1, links: false));
        var (_, structure) = Read(pdf);
        Assert.NotEmpty(structure.OfType("Code"));
        Assert.All(structure.OfType("Code"), c => Assert.Equal("P", c.Parent!.Type));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_1_TheMarkerAtTheEndOfAWrappedPreformattedLineIsAnArtifactOutsideTheP(PdfConformance claim)
    {
        using var pdf = new Pdf(G3Fixtures.File("preformatted-wrap", claim));
        var (scan, structure) = Read(pdf);

        // The construct: one line of 160 characters wrapped at the 320 point content box, so a marker
        // is drawn at each wrap, and one short line.
        var piece = Assert.Single(Leaves(structure));
        Assert.Equal("P", piece.Type);
        var markers = scan.Sequences.Where(s => s.Artifact && s.Ops.Count > 0 && s.Ops.All(o => o == "S")).ToList();
        Assert.NotEmpty(markers);

        // Each marker is two stroked paths in a bare artifact, drawn after the P's sequence has closed
        // (14289-1 7.1: not tagged, not in a tagged sequence), and shows no text.
        Assert.All(markers, m =>
        {
            Assert.Null(m.Parent);
            Assert.False(m.IsBdc);
            Assert.Equal(["S", "S"], m.Ops);
            Assert.Empty(m.Shown);
        });
        var pieceSeq = scan.Sequences.Single(s => !s.Artifact);
        Assert.All(markers, m => Assert.True(scan.Sequences.IndexOf(m) > scan.Sequences.IndexOf(pieceSeq)));
        // No hook character is in the text of the P: the wrapped line reads as its own characters.
        Assert.Equal(string.Concat(Enumerable.Repeat("0123456789", 16)) + "short",
            TextOfElem(pdf, scan, piece).Replace(" ", ""));
    }
}
