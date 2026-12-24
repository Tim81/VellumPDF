// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The word of one caption (<see cref="Caption.Label"/>) and its language (#1056, #813), one row of the
/// input tables per case.
/// </summary>
public sealed class CaptionLabelGridTests
{
    // Counted captions of a table, a list and an image, with a reference to the table. Recorded before
    // Caption.Label existed, so writing Label = null out has to give the same bytes.
    [Theory]
    [InlineData(PdfConformance.None, false, "050A3D8117400D54CBCE6417686E6DBC86C1C897A5F726539B4AE52F7486333B")]
    [InlineData(PdfConformance.None, true, "B393D5DB6E9F3E65438AD50305C33A5B4DD02F18D7447A4A996904B494DA3C20")]
    [InlineData(PdfConformance.PdfA2u, true, "E0B4D76595C3C6E26E68AA2663DD68DDF24B1048CFF3F8BD911F959AC1A41B80")]
    public void ANullLabelWrittenOut_writesTheBytesOfACaptionWithoutTheProperty(PdfConformance claim, bool tagged, string recorded)
    {
        using var doc = Doc(tagged: tagged);
        doc.Conformance = claim;
        doc.Timestamp = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", Suffix = "." },
            Lists = new CaptionCounter { Label = "List" },
            Figures = new CaptionCounter(),
        };
        var style = claim == PdfConformance.None ? Courier10 : MonoStyle(doc);
        var table = new TableElement { DefaultCellStyle = style, Caption = new Caption("Totals", style) { Label = null }, Anchor = "t" };
        table.SetColumnWidths(200);
        table.AddRow().AddCell("R01");
        doc.Add(table);
        var list = new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = style, Caption = new Caption("Items", style) { Label = null } };
        list.Add("I01");
        doc.Add(list);
        doc.Add(Image(10, 10, new Caption("Square", style) { Label = null }, width: 40));
        doc.Add(new Paragraph([new TextRun("See ", style), TextRun.CaptionReference("t", style)]));

        var actual = ClaimReportSupport.Sha256(Save(doc));
        Assert.True(recorded == actual, $"the file hashes to {actual}, recorded {recorded}");
    }

    // ── Table G: a counted caption, the second table, in an en-US document ───

    private static string Content(byte[] pdf) => string.Concat(PageContents(pdf));

    // The text of the page between two cells, so that each caption reads on its own.
    private static string[] Segments(byte[] pdf, string cell = "R01") =>
        [.. string.Concat(Shown(Content(pdf))).Split(cell).Select(s => s.Trim())];

    // Every Span that declares a language, with the text shown inside it.
    private static List<(string Language, string Text)> Spans(byte[] pdf) =>
        [.. Regex.Matches(Content(pdf), @"/Span <</Lang \((?<l>[^)]*)\)>> BDC(?<in>.*?)EMC", RegexOptions.Singleline)
            .Select(m => (m.Groups["l"].Value, string.Concat(Shown(m.Groups["in"].Value)).Trim()))];

    // Every structure element of the given types that has a /Lang, as "Type:tag", sorted.
    private static List<string> Languages(byte[] pdf)
    {
        var found = new List<string>();
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(pdf), @"\d+ 0 obj\n(?<body>.*?)\nendobj", RegexOptions.Singleline))
        {
            var body = m.Groups["body"].Value;
            var lang = Regex.Match(body, @"/Lang \((?<v>[^)]*)\)");
            if (!lang.Success || !Regex.IsMatch(body, @"/Type /StructElem\b")) continue;
            var value = Encoding.Latin1.GetBytes(lang.Groups["v"].Value);
            var tag = value is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(value, 2, value.Length - 2) : lang.Groups["v"].Value;
            found.Add(Regex.Match(body, @"/S /(\w+)").Groups[1].Value + ":" + tag);
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static byte[] TwoTables(string? label, string counterLabel, string? language, Paragraph? after)
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = counterLabel, Suffix = "." } };
        doc.Add(Table(1, new Caption("first", Courier10)));
        doc.Add(Table(1, new Caption("Afstanden", Courier10) { Label = label, Language = language }, anchor: "t"));
        if (after is not null) doc.Add(after);
        return Save(doc);
    }

    private static Paragraph Referring(bool includeLabel, string? language) =>
        new([new TextRun("<", Courier10), TextRun.CaptionReference("t", Courier10, includeLabel), new TextRun(">", Courier10)])
        {
            Language = language,
        };

    private static string Between(byte[] pdf) =>
        Regex.Match(string.Concat(Shown(Content(pdf))), "<(.*?)>").Groups[1].Value;

    [Theory]
    // row, Label, counter Label, Language, drawn, /Lang on the P, Span in the P, reference, declared in English text, in Dutch text
    [InlineData("G1", null, "Table", null, "Table 2. Afstanden", null, null, "Table 2", null, "en-US")]
    [InlineData("G2", null, "Table", "nl-NL", "Table 2. Afstanden", "nl-NL", "en-US", "Table 2", null, "en-US")]
    [InlineData("G3", null, "Table", "EN-us", "Table 2. Afstanden", "EN-us", null, "Table 2", null, "en-US")]
    [InlineData("G4", null, "", null, "2. Afstanden", null, null, "2", null, null)]
    [InlineData("G5", null, "", "nl-NL", "2. Afstanden", "nl-NL", null, "2", null, null)]
    [InlineData("G6", null, "", "EN-us", "2. Afstanden", "EN-us", null, "2", null, null)]
    [InlineData("G7", "Tabel", "Table", null, "Tabel 2. Afstanden", null, null, "Tabel 2", null, "en-US")]
    [InlineData("G8", "Tabel", "Table", "nl-NL", "Tabel 2. Afstanden", "nl-NL", null, "Tabel 2", "nl-NL", null)]
    [InlineData("G9", "Tabel", "Table", "EN-us", "Tabel 2. Afstanden", "EN-us", null, "Tabel 2", null, "EN-us")]
    [InlineData("G10", "Tabel", "", null, "Tabel 2. Afstanden", null, null, "Tabel 2", null, "en-US")]
    [InlineData("G11", "Tabel", "", "nl-NL", "Tabel 2. Afstanden", "nl-NL", null, "Tabel 2", "nl-NL", null)]
    [InlineData("G12", "Tabel", "", "EN-us", "Tabel 2. Afstanden", "EN-us", null, "Tabel 2", null, "EN-us")]
    [InlineData("G13", "", "Table", null, "2. Afstanden", null, null, "2", null, null)]
    [InlineData("G14", "", "Table", "nl-NL", "2. Afstanden", "nl-NL", null, "2", null, null)]
    [InlineData("G15", "", "Table", "EN-us", "2. Afstanden", "EN-us", null, "2", null, null)]
    [InlineData("G16", "", "", null, "2. Afstanden", null, null, "2", null, null)]
    [InlineData("G17", "", "", "nl-NL", "2. Afstanden", "nl-NL", null, "2", null, null)]
    [InlineData("G18", "", "", "EN-us", "2. Afstanden", "EN-us", null, "2", null, null)]
    public void ACountedCaption(
        string row, string? label, string counterLabel, string? language, string drawn, string? paragraphLang,
        string? spanInCaption, string reference, string? inEnglish, string? inDutch)
    {
        var alone = TwoTables(label, counterLabel, language, after: null);

        Assert.True(Segments(alone)[1] == drawn, $"{row}: drawn '{Segments(alone)[1]}'");
        Assert.Equal(paragraphLang is null ? [] : ["P:" + paragraphLang], Languages(alone));
        Assert.Contains("Caption(P)", Tree(alone), StringComparison.Ordinal);
        var captionSpans = spanInCaption is null ? [] : new List<(string, string)> { (spanInCaption, drawn[..^" Afstanden".Length]) };
        Assert.Equal(captionSpans, Spans(alone));

        foreach (var (textLanguage, declared) in new[] { ((string?)null, inEnglish), ("nl-NL", inDutch) })
        {
            var pdf = TwoTables(label, counterLabel, language, Referring(includeLabel: true, textLanguage));

            Assert.Equal(reference, Between(pdf));
            var expected = new List<(string, string)>(captionSpans);
            if (declared is not null) expected.Add((declared, reference));
            Assert.Equal(expected, Spans(pdf));

            var bare = TwoTables(label, counterLabel, language, Referring(includeLabel: false, textLanguage));
            Assert.Equal("2", Between(bare));
            Assert.Equal(captionSpans, Spans(bare));
        }
    }

    // Under PDF/UA-1 the reference declares the word's language on a Link that holds nothing else.
    [Theory]
    [InlineData("Tabel", "nl-NL", null, "nl-NL")] // G8 in English text
    [InlineData("Tabel", null, "nl-NL", "en-US")] // G7 in Dutch text
    [InlineData(null, "nl-NL", "nl-NL", "en-US")] // G2 in Dutch text
    public void UnderPdfUa1_aReferenceDeclaresTheWordOnItsLink(string? label, string? language, string? textLanguage, string onTheLink)
    {
        var (doc, style) = ClaimReportSupport.Headings(PdfConformance.PdfUA1);
        using var held = doc;
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        doc.Add(OneCell(style, new Caption("Afstanden", style) { Label = label, Language = language }, anchor: "t"));
        doc.Add(new Paragraph([new TextRun("<", style), TextRun.CaptionReference("t", style)]) { Language = textLanguage });

        var pdf = Save(doc);

        Assert.Contains("Link:" + onTheLink, Languages(pdf));
    }

    private static TableElement OneCell(TextStyle style, Caption? caption, string? anchor = null, string? cellLanguage = null)
    {
        var table = new TableElement { DefaultCellStyle = style, Caption = caption, Anchor = anchor };
        table.SetColumnWidths(200);
        table.AddRow().AddCell(new Cell("c") { Language = cellLanguage });
        return table;
    }

    // ── Table K: the other elements, and where nothing is counted ────────────

    private static Caption Dutch(string word = "Tabel") => new("Afstanden", Courier10) { Label = word, Language = "nl-NL" };

    private static CaptionCounter Counter(string word) => new() { Label = word, Suffix = "." };

    private static byte[] Build(Action<Document> add, CaptionNumbering? numbering, bool tagged = true, HeadingNumbering? headings = null)
    {
        using var doc = Doc(tagged: tagged);
        doc.HeadingNumbering = headings;
        doc.CaptionNumbering = numbering;
        add(doc);
        return Save(doc);
    }

    private static CaptionNumbering FiguresAndTables() => new() { Figures = Counter("Figure"), Tables = Counter("Table") };

    private static Paragraph Reference(string anchor = "t") => new([new TextRun("<", Courier10), TextRun.CaptionReference(anchor, Courier10), new TextRun(">", Courier10)]);

    private static string Refused(Action<Document> add, CaptionNumbering? numbering) =>
        Assert.Throws<InvalidOperationException>(() => Build(add, numbering)).Message;

    [Theory]
    [InlineData(CaptionPlacement.Before, "Table(Caption(P),TR(TD(P)))")] // K1
    [InlineData(CaptionPlacement.After, "Table(TR(TD(P)),Caption(P))")] // K2
    public void K1K2_aTable(CaptionPlacement placement, string structure)
    {
        var pdf = Build(d => { d.Add(Table(1, Dutch(), placement, "t")); d.Add(Reference()); }, FiguresAndTables());

        Assert.Contains("Tabel 1. Afstanden", string.Concat(Shown(Content(pdf))), StringComparison.Ordinal);
        Assert.Contains(structure, Tree(pdf), StringComparison.Ordinal);
        Assert.Equal(["P:nl-NL"], Languages(pdf));
        Assert.Equal("Tabel 1", Between(pdf));
    }

    [Theory]
    [InlineData(false)] // K3
    [InlineData(true)] // K4
    public void K3K4_anImage(bool anchored)
    {
        var pdf = Build(
            d =>
            {
                var image = Image(10, 10, Dutch("Figuur"), width: 40, anchor: "t");
                if (anchored) d.Add(new AnchoredBlock(200).Add(image));
                else d.Add(image);
                d.Add(Reference());
            },
            FiguresAndTables());

        Assert.Contains("Figuur 1. Afstanden", string.Concat(Shown(Content(pdf))), StringComparison.Ordinal);
        Assert.Contains("Div(Figure,Caption(P))", Tree(pdf), StringComparison.Ordinal);
        Assert.Equal(["P:nl-NL"], Languages(pdf));
        Assert.Equal("Figuur 1", Between(pdf));
    }

    [Fact]
    public void K5_aList_countsWithTheOtherLists()
    {
        var pdf = Build(
            d =>
            {
                d.Add(List(1, Dutch("Lijst"), anchor: "t"));
                d.Add(List(1, new Caption("Items", Courier10)));
                d.Add(Reference());
            },
            new CaptionNumbering { Lists = Counter("List") });

        var text = string.Concat(Shown(Content(pdf)));
        Assert.Contains("Lijst 1. Afstanden", text, StringComparison.Ordinal);
        Assert.Contains("List 2. Items", text, StringComparison.Ordinal);
        Assert.Contains("L(Caption(P),LI(", Tree(pdf), StringComparison.Ordinal);
        Assert.Equal(["P:nl-NL"], Languages(pdf));
        Assert.Equal("Lijst 1", Between(pdf));
    }

    [Theory]
    [InlineData("table", CaptionPlacement.Before, "Tabel")]
    [InlineData("table", CaptionPlacement.After, "Tabel")]
    [InlineData("list", CaptionPlacement.Before, "Lijst")]
    public void K6_overThreePages_theCaptionIsWrittenOnce(string kind, CaptionPlacement placement, string word)
    {
        var pdf = Build(
            d =>
            {
                if (kind == "table") d.Add(Table(40, Dutch(word), placement, "t"));
                else d.Add(List(60, Dutch(word), anchor: "t"));
                d.Add(Reference());
            },
            new CaptionNumbering { Tables = Counter("Table"), Lists = Counter("List") });

        var text = string.Concat(Shown(Content(pdf)));
        Assert.True(PageContents(pdf).Count >= 3);
        Assert.Single(Regex.Matches(text, Regex.Escape(word + " 1. Afstanden")));
        Assert.DoesNotContain("continued", text, StringComparison.OrdinalIgnoreCase);
        Assert.Single(Regex.Matches(Tree(pdf), @"Caption\("));
        Assert.Equal(word + " 1", Between(pdf));
    }

    [Fact]
    public void K7_oneCountOverTwoWords()
    {
        var pdf = Build(
            d =>
            {
                d.Add(Table(1, new Caption("een", Courier10), anchor: "a"));
                d.Add(Table(1, new Caption("twee", Courier10) { Label = "Tabel", Language = "nl-NL" }, anchor: "b"));
                d.Add(Table(1, new Caption("drie", Courier10), anchor: "c"));
                d.Add(new Paragraph([
                    TextRun.CaptionReference("a", Courier10), new TextRun("|", Courier10),
                    TextRun.CaptionReference("b", Courier10), new TextRun("|", Courier10),
                    TextRun.CaptionReference("c", Courier10)]));
            },
            FiguresAndTables());

        var segments = Segments(pdf);
        Assert.Equal(["Table 1. een", "Tabel 2. twee", "Table 3. drie", "Table 1|Tabel 2|Table 3"], segments);
        Assert.Equal(["P:nl-NL"], Languages(pdf));
        var captions = Subtrees(pdf, "Caption");
        Assert.Equal(3, captions.Count);
    }

    [Fact]
    public void K8_inAChapter_theNumberHasTheChapterPart()
    {
        var pdf = Build(
            d =>
            {
                d.Add(new Heading("H", Courier10));
                d.Add(Table(1, Dutch(), anchor: "t"));
                d.Add(Reference());
            },
            new CaptionNumbering { Tables = new CaptionCounter { Label = "Table", Suffix = ".", ChapterLevel = 0 } },
            headings: new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha] });

        Assert.Contains("Tabel A.1. Afstanden", string.Concat(Shown(Content(pdf))), StringComparison.Ordinal);
        Assert.Equal("Tabel A.1", Between(pdf));
    }

    [Theory]
    [InlineData("K9", "table")]
    [InlineData("K10", "list")]
    [InlineData("K11", "unnumbered")]
    public void K9K10K11_noNumber_noWord(string row, string kind)
    {
        var numbering = kind switch
        {
            "table" => null,
            _ => new CaptionNumbering { Tables = Counter("Table") },
        };
        void Add(Document d)
        {
            if (kind == "list") d.Add(List(1, Dutch(), anchor: "t"));
            else d.Add(Table(1, new Caption("Afstanden", Courier10) { Label = "Tabel", Language = "nl-NL", Numbered = kind != "unnumbered" }, anchor: "t"));
        }

        var pdf = Build(Add, numbering);

        var text = string.Concat(Shown(Content(pdf)));
        Assert.True(text.Contains("Afstanden", StringComparison.Ordinal), row);
        Assert.DoesNotContain("Tabel", text, StringComparison.Ordinal);
        Assert.Equal(["P:nl-NL"], Languages(pdf));
        Assert.Contains("caption reference", Refused(d => { Add(d); d.Add(Reference()); }, numbering), StringComparison.Ordinal);
    }

    [Fact]
    public void K11_anUnnumberedCaptionDoesNotAdvanceTheCount()
    {
        var pdf = Build(
            d =>
            {
                d.Add(Table(1, new Caption("een", Courier10) { Label = "Tabel", Numbered = false }));
                d.Add(Table(1, new Caption("twee", Courier10)));
            },
            FiguresAndTables());

        Assert.Equal(["een", "Table 1. twee"], Segments(pdf).Take(2));
    }

    [Fact]
    public void K12_anImageInAnArtifactBlock()
    {
        static void Add(Document d)
        {
            d.Add(new AnchoredBlock(100) { IsArtifact = true }.Add(Image(10, 10, Dutch("Figuur"), width: 40)));
            d.Add(Image(10, 10, new Caption("twee", Courier10), width: 40));
        }

        var pdf = Build(Add, FiguresAndTables());

        var text = string.Concat(Shown(Content(pdf)));
        Assert.Contains("Afstanden", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Figuur", text, StringComparison.Ordinal);
        Assert.Contains("Figure 1. twee", text, StringComparison.Ordinal);
        Assert.Empty(Languages(pdf));
        Assert.Throws<InvalidOperationException>(() => Build(
            d =>
            {
                d.Add(new AnchoredBlock(100) { IsArtifact = true }.Add(Image(10, 10, Dutch("Figuur"), width: 40, anchor: "t")));
                d.Add(Reference());
            },
            FiguresAndTables()));
    }

    [Fact]
    public void K13_aBandLogo()
    {
        var pdf = Build(
            d =>
            {
                d.Header = new RunningBand(BandZone.Logo(Image(10, 10, Dutch("Figuur"), width: 40)), BandZone.Empty, BandZone.Empty) { Height = 20 };
                d.Add(Image(10, 10, new Caption("twee", Courier10), width: 40));
            },
            FiguresAndTables());

        var text = string.Concat(Shown(Content(pdf)));
        Assert.DoesNotContain("Afstanden", text, StringComparison.Ordinal);
        Assert.Contains("Figure 1. twee", text, StringComparison.Ordinal);
        Assert.Empty(Languages(pdf));
    }

    [Fact]
    public void K14_aTableStartedAfterItsFirstRow_drawsNoCaption()
    {
        static void Add(Document d) => d.Add(new TableRenderer(Table(3, Dutch(), anchor: "t"), 1));

        var pdf = Build(Add, FiguresAndTables());

        var text = string.Concat(Shown(Content(pdf)));
        Assert.DoesNotContain("Afstanden", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Tabel", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Caption", Tree(pdf), StringComparison.Ordinal);
        Assert.Contains("caption reference", Refused(d => { Add(d); d.Add(Reference()); }, FiguresAndTables()), StringComparison.Ordinal);
    }

    [Fact]
    public void K15_anUntaggedDocument_drawsTheSameTextAndDeclaresNothing()
    {
        var pdf = Build(
            d =>
            {
                d.Add(Table(1, Dutch(), anchor: "t"));
                d.Add(Image(10, 10, Dutch("Figuur"), width: 40));
                d.Add(List(1, Dutch("Lijst")));
                d.Add(Reference());
            },
            new CaptionNumbering { Figures = Counter("Figure"), Tables = Counter("Table"), Lists = Counter("List") },
            tagged: false);

        var text = string.Concat(Shown(Content(pdf)));
        Assert.Contains("Tabel 1. Afstanden", text, StringComparison.Ordinal);
        Assert.Contains("Figuur 1. Afstanden", text, StringComparison.Ordinal);
        Assert.Contains("Lijst 1. Afstanden", text, StringComparison.Ordinal);
        Assert.Equal("Tabel 1", Between(pdf));
        // The catalog's is the only one.
        Assert.Single(Regex.Matches(Encoding.Latin1.GetString(pdf), "/Lang"));
        Assert.DoesNotContain("/Span", Content(pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void K16_oneCountedCaptionOnTwoElements_isRefused()
    {
        var shared = Dutch();
        Assert.Contains("One numbered Caption", Refused(d => { d.Add(Table(1, shared)); d.Add(Table(1, shared)); }, FiguresAndTables()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en-US", 1)]
    [InlineData("nl-NL", 0)]
    public void K17_aHeadingTitleInsideTheCaption_isDeclaredOnlyWhereItsLanguageDiffers(string headingLanguage, int spans)
    {
        var pdf = Build(
            d =>
            {
                d.Add(new Heading("Title", Courier10) { Anchor = "h", Language = headingLanguage });
                d.Add(Table(1, new Caption([new TextRun("zie ", Courier10), TextRun.HeadingReference("h", Courier10, includeTitle: true)])
                {
                    Language = "nl-NL",
                    Label = "Tabel",
                }));
            },
            FiguresAndTables(), headings: new HeadingNumbering());

        Assert.Equal(spans, Spans(pdf).Count(s => s.Language == headingLanguage && s.Text.Contains("Title", StringComparison.Ordinal)));
        Assert.Equal(spans, Spans(pdf).Count);
        Assert.Contains("P:nl-NL", Languages(pdf));
    }

    // ── Table C: claim checks ────────────────────────────────────────────────

    private static bool IsLanguage(LayoutDiagnostic d) => d.Code == LayoutDiagnosticCode.MissingDocumentLanguage;

    private static List<(LayoutElementKind Kind, int? Index)> Reports(string? documentLanguage, Action<Document, TextStyle> add, CaptionNumbering? numbering = null)
    {
        using var doc = ClaimReportSupport.TitleAndLanguage(null, documentLanguage, add);
        doc.CaptionNumbering = numbering ?? new CaptionNumbering
        {
            Figures = new CaptionCounter { Label = "Figure" },
            Tables = new CaptionCounter { Label = "Table" },
            Lists = new CaptionCounter { Label = "List" },
        };
        Save(doc);
        return [.. doc.Diagnostics.Where(IsLanguage).Select(d => (d.ElementKind, d.ElementIndex))];
    }

    // The captioned element, each with everything but its caption declared (an image's alternate text cannot be).
    private static void Captioned(Document doc, TextStyle style, string kind, Caption caption)
    {
        switch (kind)
        {
            case "table":
                doc.Add(OneCell(style, caption, anchor: "t", cellLanguage: "de"));
                break;
            case "list":
                var list = new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = new TextStyle { Font = Standard14.Helvetica, FontSize = 12 }, Caption = caption, Anchor = "t" };
                list.Add(new ListItem("i") { Language = "de" });
                doc.Add(list);
                break;
            case "image":
                doc.Add(new LayoutImage(ImageFixtures.Png()) { Caption = caption, Anchor = "t" });
                break;
            default:
                doc.Add(new AnchoredBlock(100).Add(new LayoutImage(ImageFixtures.Png()) { Caption = caption, Anchor = "t" }));
                break;
        }
    }

    [Theory]
    [InlineData("table")]
    [InlineData("list")]
    public void C1C2C3_theCaption(string kind)
    {
        Assert.Empty(Reports("en-US", (d, s) => Captioned(d, s, kind, new Caption("Afstanden", s) { Language = "nl-NL" })));
        Assert.Empty(Reports("en-US", (d, s) => Captioned(d, s, kind, new Caption("Afstanden", s))));
        Assert.Single(Reports(null, (d, s) => Captioned(d, s, kind, new Caption("Afstanden", s))));
        Assert.Empty(Reports(null, (d, s) => Captioned(d, s, kind, new Caption("Afstanden", s) { Language = "nl-NL" })));
    }

    [Fact]
    public void C4_anImageIsReportedForItsAlternateText() =>
        Assert.Equal([(LayoutElementKind.Image, 0)],
            Reports(null, (d, s) => Captioned(d, s, "image", new Caption("Afstanden", s) { Language = "nl-NL" })));

    // C5 and C6: the paragraph holds only the reference and comes first, so it is the one named when it is reported.
    [Theory]
    [InlineData("table", "Tabel", "nl-NL", true, false)]
    [InlineData("list", "Lijst", "nl-NL", true, false)]
    [InlineData("image", "Figuur", "nl-NL", true, false)]
    [InlineData("image in a block", "Figuur", "nl-NL", true, false)]
    [InlineData("table", null, "nl-NL", true, true)] // the counter's word
    [InlineData("table", "Tabel", "nl-NL", false, true)] // includeLabel false
    [InlineData("table", "", "nl-NL", true, true)] // no word
    [InlineData("table", "Tabel", null, true, true)] // a word with no language
    [InlineData("table", "Tabel", " ", true, true)] // white space is no language
    public void C5C6_aParagraphOfOnlyACaptionReference(string kind, string? label, string? language, bool includeLabel, bool paragraphReported)
    {
        var reports = Reports(null, (d, s) =>
        {
            d.Add(new Paragraph([TextRun.CaptionReference("t", s, includeLabel)]));
            Captioned(d, s, kind, new Caption("Afstanden", s) { Label = label, Language = language });
        });

        Assert.Equal(paragraphReported, reports.Contains((LayoutElementKind.Paragraph, 0)));
    }

    // A counted caption that holds only a reference still draws its number, which has no language
    // (ISO 14289-1, 7.2). The holder comes second, after the captioned element the reference names.
    [Theory]
    [InlineData("table", "counted", true)]
    [InlineData("list", "counted", true)]
    [InlineData("table", "Numbered false", false)]
    [InlineData("list", "Numbered false", false)]
    [InlineData("table", "no counter", false)]
    [InlineData("list", "no counter", false)]
    [InlineData("table", "with a Language", false)]
    [InlineData("list", "with a Language", false)]
    public void C5_aCaptionOfOnlyAReference(string holder, string variant, bool reported)
    {
        var other = holder == "table" ? "list" : "table";
        var target = variant == "no counter" ? other : holder;
        var counter = new CaptionCounter { Label = "Item" };
        var numbering = new CaptionNumbering
        {
            Tables = variant != "no counter" || holder != "table" ? counter : null,
            Lists = variant != "no counter" || holder != "list" ? counter : null,
        };

        var reports = Reports(
            null,
            (d, s) =>
            {
                Captioned(d, s, target, new Caption("Afstanden", s) { Label = "Tabel", Language = "nl-NL" });
                Holder(d, s, holder, new Caption([TextRun.CaptionReference("t", s)])
                {
                    Numbered = variant != "Numbered false",
                    Language = variant == "with a Language" ? "nl-NL" : null,
                });
            },
            numbering);

        var kind = holder == "table" ? LayoutElementKind.Table : LayoutElementKind.List;
        Assert.Equal(reported ? [(kind, (int?)1)] : [], reports);
    }

    // A table or a list whose own text is declared, with no anchor.
    private static void Holder(Document doc, TextStyle style, string kind, Caption caption)
    {
        if (kind == "table")
        {
            doc.Add(OneCell(style, caption, cellLanguage: "de"));
            return;
        }

        var list = new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = new TextStyle { Font = Standard14.Helvetica, FontSize = 12 }, Caption = caption };
        list.Add(new ListItem("i") { Language = "de" });
        doc.Add(list);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.None)]
    public void C7C8_noOtherClaimReportsIt_andTheLanguageIsWritten(PdfConformance claim)
    {
        foreach (var documentLanguage in new[] { "en-US", null })
        {
            var (doc, style) = ClaimReportSupport.Headings(claim);
            using var held = doc;
            doc.Language = documentLanguage;
            doc.Tagged = true;
            doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
            doc.Add(OneCell(style, new Caption("Afstanden", style) { Label = "Tabel", Language = "nl-NL" }, anchor: "t"));
            doc.Add(new Paragraph([TextRun.CaptionReference("t", style)]));

            var pdf = Save(doc);

            Assert.DoesNotContain(doc.Diagnostics, d => IsLanguage(d));
            Assert.Contains("P:nl-NL", Languages(pdf));
        }
    }

    // ── veraPDF ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfA2u, "2u")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void ACaptionWithItsOwnWord_andReferencesToIt_passVeraPdf(PdfConformance claim, string flavour)
    {
        using var doc = new Document { Conformance = claim, Language = "en-US", Tagged = true };
        doc.Info.Title = "Caption label";
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table", Suffix = "." } };
        var style = MonoStyle(doc);
        doc.Add(OneCell(style, new Caption("Afstanden", style) { Label = "Tabel", Language = "nl-NL" }, anchor: "t"));
        foreach (var language in new[] { null, "nl-NL" })
            doc.Add(new Paragraph([new TextRun("<", style), TextRun.CaptionReference("t", style)]) { Language = language });
        // Not CreateTempSubdirectory: on Linux it makes the folder with mode 0700, and veraPDF runs in
        // a container as another user.
        var directory = Path.Combine(Path.GetTempPath(), $"vellumcaplabel_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, flavour + ".pdf");
            var pdf = Save(doc);
            Assert.Contains("nl-NL", string.Concat(Languages(pdf)), StringComparison.Ordinal);
            File.WriteAllBytes(path, pdf);

            ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);

            Assert.False(timedOut, "veraPDF timed out");
            Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");
            Assert.Empty(FontReportSupport.FailedRules(report));
            Assert.True(report.Contains("isCompliant=\"true\"", StringComparison.Ordinal), report);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ── What is refused ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\u00A0")]
    [InlineData(" \u2003 ")]
    public void ALabelOfWhiteSpaceOnly_isRefused(string label)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Caption("c") { Label = label });

        Assert.Equal("Label", ex.ParamName);
        Assert.Equal(
            "Caption.Label is white space only, so the caption would show a number with no word before it. Give the word, " +
            "such as \"Tabel\", an empty string for the number alone, or null for the counter's Label. (Parameter 'Label')",
            ex.Message);
    }

    // The label is given as code units: a lone surrogate does not survive as theory data.
    [Theory]
    [InlineData(new[] { 0x41, 0x07 }, "U+0007 at index 1", false)]
    [InlineData(new[] { 0x41, 0x0A }, "U+000A at index 1", false)]
    [InlineData(new[] { 0x41, 0x7F }, "U+007F at index 1", false)]
    [InlineData(new[] { 0x41, 0x85 }, "U+0085 at index 1", false)]
    [InlineData(new[] { 0xD800 }, "U+D800 at index 0", true)]
    [InlineData(new[] { 0x61, 0xDC00, 0x62 }, "U+DC00 at index 1", true)]
    [InlineData(new[] { 0xD83D, 0xDE00, 0xD800 }, "U+D800 at index 2", true)]
    public void ALabelThatCannotBeDrawn_isRefused(int[] units, string at, bool surrogate)
    {
        var label = string.Concat(units.Select(u => ((char)u).ToString()));

        var ex = Assert.Throws<ArgumentException>(() => new Caption("c") { Label = label });

        Assert.Equal("Label", ex.ParamName);
        var message = surrogate
            ? $"Caption.Label holds an unpaired surrogate, {at}, which is half a character and cannot be drawn. " +
              "Remove it, or write the whole pair."
            : $"Caption.Label holds a control character, {at}. The fonts of this library have no glyph for it, and a " +
              "PDF/UA-1 file may not show the .notdef glyph in its place (ISO 14289-1, 7.21.8). Remove it, or write a space.";
        Assert.Equal(message + " (Parameter 'Label')", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Tabel")]
    [InlineData("Tabel ")]
    [InlineData("\uD83D\uDE00")]
    public void ALabel_isKeptAsGiven(string? label) => Assert.Equal(label, new Caption("c") { Label = label }.Label);

    [Fact]
    public void ALabelTheFallbackChainLacks_isRefusedBeforeTheLayout_underAClaim()
    {
        var (doc, _) = ClaimReportSupport.Headings(PdfConformance.PdfA2b);
        using var held = doc;
        var sans = doc.UseTrueTypeFont(File.ReadAllBytes(Path.Combine(FontReportSupport.FontsDir, "LiberationSans-Regular.ttf")));
        var style = new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [sans] };
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        doc.Add(OneCell(style, new Caption("Cap", style) { Label = "\u2603" }));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("the number drawn before its text", ex.Message, StringComparison.Ordinal);
    }
}
