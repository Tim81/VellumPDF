// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.IO;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

// What ISO 19005-2 (clauses 6.1.13, 6.3, 6.5, 6.7.6) and ISO 14289-1 (7.17, 7.18) say about the
// navigation constructs, and the oracles that check the file against them. ISO 19005-2 is not held in
// the repository; the clause numbers are those of the notes taken from a licensed copy.
public sealed partial class ConformanceAuditG1Tests
{
    // ── ISO 19005-2, 6.3 and 6.5: annotations and actions ───────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void Iso19005_2_6_3_ALinkAnnotationNeedsFlagsAndNoAppearance(PdfConformance claim)
    {
        using var pdf = new Pdf(Navigation(claim));
        var links = AnnotationsOf(pdf);

        Assert.NotEmpty(links);
        // 6.3.1: only a type ISO 32000-1 defines, and none of 3D, Sound, Screen or Movie.
        Assert.All(links, l => Assert.Equal("Link", Subtype(l.Dict)));
        // 6.3.2: F is present; Print is 1; Hidden, Invisible, ToggleNoView and NoView are 0.
        Assert.All(links, l =>
        {
            var flags = Assert.IsType<PdfInteger>(l.Dict.Get(N("F"))).Value;
            Assert.Equal(4, flags & 295); // Invisible 1, Hidden 2, Print 4, NoView 32 and ToggleNoView 256
        });
        // 6.3.3: a Link is exempt from the appearance dictionary, and none is written, so the rule
        // that an AP holds only N has nothing to apply to.
        Assert.All(links, l => Assert.Null(l.Dict.Get(N("AP"))));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void Iso19005_2_6_5_TheOnlyActionsAreUriActionsAndNothingHasAdditionalActions(PdfConformance claim)
    {
        using var pdf = new Pdf(Navigation(claim));
        var links = AnnotationsOf(pdf);

        var actions = links.Where(l => l.Dict.Get(N("A")) is not null).Select(l => pdf.Dict(l.Dict.Get(N("A")))).ToList();
        Assert.NotEmpty(actions);
        // 6.5.1 lists the actions it refuses (Launch, Sound, Movie, ResetForm, ImportData, Hide,
        // SetOCGState, Rendition, Trans, GoTo3DView, JavaScript, Named other than four); URI is not one.
        Assert.All(actions, a => Assert.Equal("URI", Assert.IsType<PdfName>(a.Get(N("S"))).Value));
        // 6.5.2: no AA on the catalog, on a page, or on an annotation.
        Assert.Null(pdf.Catalog.Get(N("AA")));
        Assert.Null(pdf.Catalog.Get(N("OpenAction")));
        Assert.All(pdf.Pages(), p => Assert.Null(p.Get(N("AA"))));
        Assert.All(links, l => Assert.Null(l.Dict.Get(N("AA"))));
        // No JavaScript name tree either.
        Assert.Null(pdf.NameDictionary!.Get(N("JavaScript")));
    }

    // ── ISO 19005-2, 6.1.13 and the oracles ─────────────────────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.PdfA2b, "2b")]
    [InlineData(PdfConformance.PdfA2u, "2u")]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    public void Iso19005_2_TheNavigationFixtureIsAcceptedByVeraPdfAndQpdf(PdfConformance claim, string flavour)
    {
        var bytes = Navigation(claim);

        // The change is in the file: destinations, labels, an outline and links of both kinds.
        using (var pdf = new Pdf(bytes))
        {
            Assert.NotNull(pdf.Catalog.Get(N("Outlines")));
            Assert.NotNull(pdf.Catalog.Get(N("PageLabels")));
            Assert.NotEmpty(DestsTree(pdf).Entries);
            Assert.Contains(AnnotationsOf(pdf), l => l.Dict.Get(N("Dest")) is not null);
            Assert.Contains(AnnotationsOf(pdf), l => l.Dict.Get(N("A")) is not null);
        }

        Assert.Empty(VeraPdfFailures(flavour, bytes));
        QpdfChecks(bytes);
    }

    [Fact]
    public void Iso19005_2_6_1_13_EveryNavigationStringIsWithinTheLimits()
    {
        // 6.1.13: a string is at most 32,767 bytes, a name at most 127, an integer within 32 bits.
        using var pdf = new Pdf(Navigation(PdfConformance.PdfA2u));
        var strings = new List<byte[]>();
        var integers = new List<long>();
        var names = new List<string>();

        void Collect(PdfObject? value, HashSet<PdfObject> seen)
        {
            switch (value)
            {
                case null or PdfIndirectReference:
                    return;
                case PdfLiteralString s:
                    strings.Add(s.Bytes.ToArray());
                    return;
                case PdfInteger i:
                    integers.Add(i.Value);
                    return;
                case PdfName n:
                    names.Add(n.Value);
                    return;
                case PdfArray a when seen.Add(a):
                    foreach (var item in a.Items())
                        Collect(item, seen);
                    return;
                case PdfDictionary d when seen.Add(d):
                    foreach (var entry in d.Entries)
                    {
                        names.Add(entry.Key.Value);
                        Collect(entry.Value, seen);
                    }

                    return;
            }
        }

        var seen = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
        foreach (var link in AnnotationsOf(pdf))
            Collect(link.Dict, seen);
        foreach (var node in Flatten(ReadOutline(pdf).Top))
            Collect(node.Dict, seen);
        foreach (var entry in LabelsTree(pdf).Entries)
            Collect(pdf.Resolve(entry.Value), seen);
        foreach (var entry in DestsTree(pdf).Entries)
        {
            strings.Add(entry.NameKey!);
            Collect(pdf.Resolve(entry.Value), seen);
        }

        Assert.True(strings.Count > 50 && integers.Count > 50 && names.Count > 50, "the walk reached the constructs");
        Assert.All(strings, s => Assert.True(s.Length <= 32767));
        Assert.All(names, n => Assert.True(Encoding.UTF8.GetByteCount(n) <= 127));
        Assert.All(integers, i => Assert.InRange(i, int.MinValue, int.MaxValue));
    }

    [Fact]
    public void Iso19005_2_6_1_13_TheBoundsTheLibraryAppliesToNavigationStringsStayWithinTheLimits()
    {
        // A destination name is at most 127 characters (a name object is limited to 127 bytes, and the
        // name is also a string key); the prefix of a page label is at most 16,382 UTF-16 units, which
        // are 32,766 bytes with the byte order mark; a name-tree key is at most 32,767 bytes.
        using var doc = new PdfDocument { Timestamp = Pinned };
        var page = doc.AddPage(new PdfRectangle(0, 0, 200, 200));
        doc.AddNamedDestination(new string('n', 127), page, 0, 100);
        Assert.Throws<ArgumentException>(() => doc.AddNamedDestination(new string('n', 128), page, 0, 100));
        doc.AddPageLabelRange(0, PdfPageLabelStyle.Decimal, new string('p', 16_382));
        Assert.Throws<ArgumentException>(() => doc.AddPageLabelRange(0, PdfPageLabelStyle.Decimal, new string('p', 16_383)));
        using var pdf = new Pdf(Save(doc));

        var name = Assert.Single(DestsTree(pdf).Entries).NameKey!;
        Assert.Equal(127, name.Length);
        var prefix = Assert.IsType<PdfLiteralString>(pdf.Dict(Assert.Single(LabelsTree(pdf).Entries).Value).Get(N("P"))).Bytes;
        Assert.Equal(32_766, prefix.Length);

        var registry = new PdfObjectRegistry();
        _ = NameTreeWriter.Write([new KeyValuePair<byte[], PdfObject>(new byte[32_767], PdfNull.Instance)], registry);
        Assert.Throws<ArgumentException>(() =>
            NameTreeWriter.Write([new KeyValuePair<byte[], PdfObject>(new byte[32_768], PdfNull.Instance)], registry));
    }

    // One document an input: a refusal for one would keep the others from being written.
    [Theory]
    [InlineData("uri")]
    [InlineData("bookmark")]
    [InlineData("heading")]
    public void Iso19005_2_6_1_13_AUriOrABookmarkTitleLongerThan32767BytesIsRefusedOrNotWritten(string input)
    {
        var doc = NewLayoutDocument(PdfConformance.PdfA2b);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = font, FontSize = 11 };
        switch (input)
        {
            case "uri":
                doc.Add(new Paragraph([new TextRun("x", new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.com/" + new string('a', 40000) })]));
                break;
            // 16,400 two-byte characters: 32,802 bytes as UTF-16BE.
            case "bookmark":
                doc.Add(new Heading([new TextRun("h", style)]) { BookmarkTitle = new string('\u00E9', 16_400) });
                break;
            // No BookmarkTitle, and text of 4,500 words: 17,999 characters, 36,000 bytes with the BOM.
            // Set small so that the heading stays on one page.
            default:
                doc.Add(new Heading([new TextRun(string.Join(' ', Enumerable.Repeat("\u00E9t\u00E9", 4_500)), new TextStyle { FontRef = font, FontSize = 4 })]));
                break;
        }

        // The URI is refused. The titles fit one byte a character and are written.
        if (input == "uri")
        {
            Assert.Throws<InvalidOperationException>(() => Save(doc));
            return;
        }

        Assert.DoesNotContain("6.1.13-3", VeraPdfFailures("2b", Save(doc)));
    }

    // ── ISO 19005-2, 6.7.6, and ISO 14289-1, 7.18: tagging and Contents of links (#550) ──────

    [Fact(Skip = "#550: under PDF/A-2a a Layout link has no Contents, and Layout has no member that sets it yet; ISO 19005-2, 6.7.6 (level A, should)")]
    public void Iso19005_2_6_7_6_AnnotationsThatShowNoTextCarryContents()
    {
        using var pdf = new Pdf(Navigation(PdfConformance.PdfA2a));
        Assert.All(AnnotationsOf(pdf), l => Assert.NotNull(l.Dict.Get(N("Contents"))));
    }

    [Fact]
    public void Iso14289_1_7_18_5_LinksAreTaggedAsLinkElementsAndCarryContents()
    {
        var doc = NewLayoutDocument(PdfConformance.PdfUA1);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Paragraph([new TextRun("link", new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.com/" })]));
        var bytes = Save(doc);

        using var pdf = new Pdf(bytes);
        var link = Assert.Single(AnnotationsOf(pdf));
        Assert.NotNull(link.Dict.Get(N("Contents")));
        Assert.NotNull(link.Dict.Get(N("StructParent")));
        Assert.Empty(VeraPdfFailures("ua1", bytes));
    }

    [Fact]
    public void Iso14289_1_7_18_5_ALinkInATableCellUnderUa1FailsExactlyTheRulesOfIssue550()
    {
        var doc = NewLayoutDocument(PdfConformance.PdfUA1);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(CellHolding(new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.com/" }));
        var bytes = Save(doc);

        using var pdf = new Pdf(bytes);
        var link = Assert.Single(AnnotationsOf(pdf));
        // The construct is present, and shows the gap: no Contents, no StructParent, no Link element.
        Assert.Null(link.Dict.Get(N("Contents")));
        Assert.Null(link.Dict.Get(N("StructParent")));
        // What the oracle says, pinned so that the day a cell link is tagged this test fails.
        Assert.Equal(["7.18.1-2", "7.18.5-1", "7.18.5-2"], VeraPdfFailures("ua1", bytes).Distinct().Order());
    }

    // ── ISO 14289-1, 7.18.3 and 7.17 ────────────────────────────────────────────────────────

    [Fact]
    public void Iso14289_1_7_18_3_EveryPageWithAnAnnotationDeclaresTabsS()
    {
        var doc = NewLayoutDocument(PdfConformance.PdfUA1);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.com/" };
        for (var i = 0; i < 3; i++)
        {
            doc.Add(new Paragraph([new TextRun("link " + i, style)]));
            doc.Add(new PageBreak());
        }

        doc.Add(new Paragraph("a page without a link", new TextStyle { FontRef = font, FontSize = 11 }));
        var bytes = Save(doc);

        using var pdf = new Pdf(bytes);
        var pages = pdf.Pages();
        Assert.Equal(4, pages.Count);
        for (var i = 0; i < 3; i++)
        {
            Assert.NotNull(pages[i].Get(PdfName.Annots));
            Assert.Equal("S", Assert.IsType<PdfName>(pages[i].Get(N("Tabs"))).Value);
        }

        Assert.Null(pages[3].Get(PdfName.Annots));
        Assert.DoesNotContain("7.18.3-1", VeraPdfFailures("ua1", bytes));
    }

    [Fact]
    public void Iso14289_1_7_17_And7_2_ADocumentWithAnOutlineAndLabelsPassesUa1AndDeclaresItsLanguage()
    {
        var parts = NavigationDocument(PdfConformance.PdfUA1, withLinks: false);
        var bytes = Save(parts.Doc);

        using (var pdf = new Pdf(bytes))
        {
            // 7.17: the outline is there, in reading order of the headings; 7.2 (Matterhorn 11-003):
            // the language of the bookmark text is determinable, which here is the catalog's.
            var (_, top) = ReadOutline(pdf);
            Assert.Equal(8, Flatten(top).Count());
            Assert.Equal("en-US", TextString(pdf.Catalog.Get(N("Lang"))!));
            Assert.NotNull(pdf.Catalog.Get(N("PageLabels")));
            Assert.Empty(AnnotationsOf(pdf));
            // Anchors that nothing links to are still destinations.
            Assert.Equal(Anchors.Length, DestsTree(pdf).Entries.Count);
        }

        Assert.Empty(VeraPdfFailures("ua1", bytes));
        QpdfChecks(bytes);
    }

    private static byte[] KernelLinkByNameUnderUa1()
    {
        using var doc = new PdfDocument { Timestamp = Pinned, Conformance = PdfConformance.PdfUA1, Language = "en-US" };
        doc.Info.Title = "Kernel link";
        var page = doc.AddPage(new PdfRectangle(0, 0, 200, 200));
        doc.AddNamedDestination("t", page, 0, 150);
        doc.RegisterLinkAnnotation(page, new VellumPdf.Annotations.PdfLinkAnnotation { Rect = new PdfRectangle(10, 10, 60, 30), DestName = "t" });
        return Save(doc);
    }

    [Fact]
    public void Iso14289_1_7_18_5_AKernelLinkByNameUnderUa1FailsTheRulesOfIssue745()
    {
        var bytes = KernelLinkByNameUnderUa1();

        // The construct is in the file: a link by name, with no Contents and no StructParent, which the
        // Kernel gives no way to set. Layout refuses the same link; the Kernel saves it.
        using var pdf = new Pdf(bytes);
        var link = Assert.Single(AnnotationsOf(pdf));
        Assert.Equal("t", DestKey(link.Dict.Get(N("Dest"))!));
        Assert.Null(link.Dict.Get(N("Contents")));
        Assert.Null(link.Dict.Get(N("StructParent")));
        Assert.Equal(["7.18.1-2", "7.18.5-1", "7.18.5-2"], VeraPdfFailures("ua1", bytes).Distinct().Order());
    }

    [Fact(Skip = "#745: a Kernel link saves under a PDF/UA-1 claim untagged and without Contents; ISO 14289-1, 7.18.1 and 7.18.5")]
    public void Iso14289_1_7_18_5_AKernelLinkUnderUa1IsRefusedOrTaggedWithContents()
    {
        byte[] bytes;
        try
        {
            bytes = KernelLinkByNameUnderUa1();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        Assert.Empty(VeraPdfFailures("ua1", bytes));
    }

    [Fact]
    public void Iso14289_1_7_18_5_ALinkToAnAnchorInATableCellIsRefusedUnderUa1BecauseItWouldBeUntagged()
    {
        var doc = NewLayoutDocument(PdfConformance.PdfUA1);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Paragraph("target", new TextStyle { FontRef = font, FontSize = 11 }) { Anchor = "target" });
        doc.Add(CellHolding(new TextStyle { FontRef = font, FontSize = 11, LinkAnchor = "target" }));

        var failure = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("7.18.5", failure.Message, StringComparison.Ordinal);
    }

    private static TableElement CellHolding(TextStyle link)
    {
        var table = new TableElement();
        table.AddRow().AddCell(new Cell([new TextRun("link", link)]));
        return table;
    }

    // ── The same fixture with no claim ──────────────────────────────────────────────────────

    [Fact]
    public void Iso32000_1_TheNavigationFixtureWithoutAClaimPassesQpdf()
    {
        var bytes = Navigation(PdfConformance.None);
        using (var pdf = new Pdf(bytes))
            Assert.NotEmpty(AnnotationsOf(pdf));

        QpdfChecks(bytes);
    }

    // ── Destinations and text strings that name nothing or are not text (#737 and #738) ──

    [Fact]
    public void Iso32000_1_12_3_2_2_AnOutlineEntryForAPageOfAnotherDocumentIsRefused()
    {
        using var other = new PdfDocument();
        var foreign = other.AddPage();
        using var doc = new PdfDocument { Timestamp = Pinned };
        doc.AddPage();

        // ISO 32000-1 and -2, 12.3.2.2: the first element of an explicit destination is an indirect
        // reference to a page object, so a page this document has no object for cannot be a target.
        var refusal = Assert.Throws<ArgumentException>(
            () => doc.AddOutlineEntry(new VellumPdf.Annotations.PdfOutlineEntry { Title = "foreign title", DestPage = foreign }));
        Assert.Equal("entry", refusal.ParamName);
        Assert.Contains("foreign title", refusal.Message, StringComparison.Ordinal);

        // Nothing was added, so the document saves as one that never saw the call.
        using var fresh = new PdfDocument { Timestamp = Pinned };
        fresh.AddPage();
        var bytes = Save(doc);
        Assert.Equal(Save(fresh), bytes);
        using var pdf = new Pdf(bytes);
        Assert.Null(pdf.Catalog.Get(N("Outlines")));
    }

    [Fact]
    public async Task Iso32000_1_12_3_2_2_ARefusedNestedOutlineEntryLeavesTheValidOnesAndEverySavePath()
    {
        static PdfDocument Valid(out PdfPage first, out PdfPage second)
        {
            var d = new PdfDocument { Timestamp = Pinned };
            first = d.AddPage();
            second = d.AddPage();
            d.AddOutlineEntry(new VellumPdf.Annotations.PdfOutlineEntry { Title = "a", DestPage = first });
            d.AddOutlineEntry(new VellumPdf.Annotations.PdfOutlineEntry { Title = "a1", DestPage = second, Level = 1 });
            return d;
        }

        using var other = new PdfDocument();
        var foreign = other.AddPage();

        PdfDocument AfterRefusals()
        {
            var d = Valid(out _, out _);

            // A child of a child, and a sibling after valid entries.
            foreach (var level in new[] { 2, 1, 0 })
            {
                var refusal = Assert.Throws<ArgumentException>(() => d.AddOutlineEntry(
                    new VellumPdf.Annotations.PdfOutlineEntry { Title = "bad" + level, DestPage = foreign, Level = level }));
                Assert.Equal("entry", refusal.ParamName);
            }

            return d;
        }

        byte[] fresh = [];
        await SaveMatrix.RunKernel(
            c => Valid(out _, out _), PdfConformance.None, SaveCall.PrepareForSigning, SaveSettings.None,
            outcome => fresh = outcome.Bytes);
        await SaveMatrix.RunKernel(
            c => AfterRefusals(), PdfConformance.None, SaveCall.PrepareForSigning, SaveSettings.None,
            outcome => Assert.Equal(fresh, outcome.Bytes));
    }

    [Theory]
    [InlineData(SaveCall.Save, SaveSettings.None)]
    [InlineData(SaveCall.Save, SaveSettings.Linearize)]
    [InlineData(SaveCall.SaveAsync, SaveSettings.None)]
    [InlineData(SaveCall.SaveAsync, SaveSettings.Linearize)]
    public async Task Iso32000_1_12_3_2_2_ARefusedOutlineEntryLeavesSaveAndSaveAsyncAndLinearizedUnchanged(
        SaveCall call, SaveSettings settings)
    {
        static PdfDocument Valid()
        {
            var d = new PdfDocument { Timestamp = Pinned };
            var page = d.AddPage();
            d.AddOutlineEntry(new VellumPdf.Annotations.PdfOutlineEntry { Title = "ok", DestPage = page });
            return d;
        }

        using var other = new PdfDocument();
        var foreign = other.AddPage();

        PdfDocument AfterRefusal()
        {
            var d = Valid();
            Assert.Throws<ArgumentException>(() => d.AddOutlineEntry(
                new VellumPdf.Annotations.PdfOutlineEntry { Title = "bad", DestPage = foreign, Level = 1 }));
            return d;
        }

        // Both calls are compared with the synchronous save of a document that saw no refused call.
        byte[] fresh = [];
        await SaveMatrix.RunKernel(
            c => Valid(), PdfConformance.None, SaveCall.Save, settings, outcome => fresh = outcome.Bytes);
        await SaveMatrix.RunKernel(
            c => AfterRefusal(), PdfConformance.None, call, settings, outcome => Assert.Equal(fresh, outcome.Bytes));
    }

    [Fact]
    public void Iso32000_1_12_3_2_2_AnOutlineEntryWithNoPageIsStoredAndTheSaveThrowsAsBefore()
    {
        using var doc = new PdfDocument { Timestamp = Pinned };
        doc.AddPage();
        doc.AddOutlineEntry(new VellumPdf.Annotations.PdfOutlineEntry { Title = "x", DestPage = null! });
        Assert.Throws<ArgumentNullException>(() => Save(doc));
    }

    [Theory]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void Iso32000_2_7_9_2_2_ABookmarkTitleIsWellFormedUtf16(int unpairedSurrogate)
    {
        // The string is built here: xunit's theory data cannot carry a lone surrogate.
        var title = "lone " + (char)unpairedSurrogate + " end";
        var doc = NewLayoutDocument(PdfConformance.PdfA2b);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Heading([new TextRun("h", new TextStyle { FontRef = font, FontSize = 11 })]) { BookmarkTitle = title });
        using var pdf = new Pdf(Save(doc));

        var bytes = Assert.IsType<PdfLiteralString>(Assert.Single(Flatten(ReadOutline(pdf).Top)).Dict.Get(N("Title"))).Bytes.ToArray();
        // Strict decoding throws on an unpaired surrogate.
        var strict = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
        Assert.Equal("lone \uFFFD end", strict.GetString(bytes, 2, bytes.Length - 2));
    }

    [Theory]
    [InlineData(0xD800, "FEFF0061FFFD0062")]
    [InlineData(0xDC00, "FEFF0061FFFD0062")]
    public void Iso32000_2_7_9_2_2_AnInfoTitleIsWellFormedUtf16(int unpairedSurrogate, string expected)
    {
        var title = "a" + (char)unpairedSurrogate + "b";
        var doc = NewLayoutDocument(PdfConformance.PdfA2b);
        doc.Info.Title = title;
        doc.Add(new Paragraph([new TextRun("p", new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 })]));
        var p = AuditScanner.Parse(Save(doc));

        var bytes = Assert.IsType<AuditScanner.PStr>(p.Info!["Title"]).Bytes;
        Assert.Equal(expected, Convert.ToHexString(bytes));
        var strict = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
        _ = strict.GetString(bytes, 2, bytes.Length - 2);
    }

    [Theory]
    [InlineData(0xD800, "FEFF0061FFFD0062")]
    [InlineData(0xDC00, "FEFF0061FFFD0062")]
    public void Iso32000_2_7_9_2_2_AnImageAltTextIsWellFormedUtf16(int unpairedSurrogate, string expected)
    {
        var alt = "a" + (char)unpairedSurrogate + "b";
        var doc = NewLayoutDocument(PdfConformance.PdfA2a);
        doc.Add(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(TinyBmp())) { Width = 40, AltText = alt });
        var p = AuditScanner.Parse(Save(doc));

        // The construct: the Figure element holds /Alt.
        var figure = Assert.Single(p.Objects, o => o.Dict is { } d && d.Has("Alt"));
        var bytes = Assert.IsType<AuditScanner.PStr>(figure.Dict!["Alt"]).Bytes;
        Assert.Equal(expected, Convert.ToHexString(bytes));
        var strict = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
        _ = strict.GetString(bytes, 2, bytes.Length - 2);
    }
}
