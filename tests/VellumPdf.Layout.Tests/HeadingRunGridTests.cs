// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Reader;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Numbered appendices (#1055): runs of heading numbers and the prefix of a level-0 heading. Each
/// case is one row of the input tables of the design (S, V, L and X), and every expected text is
/// written out by hand. Results are read back from the saved file.
/// </summary>
public sealed class HeadingRunGridTests
{
    private static HeadingNumbering X() => new()
    {
        Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal],
        Prefix = "Appendix ",
    };

    private static Document Doc(bool tagged = true, HeadingNumbering? numbering = null, double width = 300, double height = 400)
    {
        var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, width, height),
            Margins = new EdgeInsets(10),
            Timestamp = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero),
            DocumentId = new byte[16],
            Tagged = tagged,
            Language = "en-US",
            HeadingNumbering = numbering ?? new HeadingNumbering(),
        };
        return doc;
    }

    private static Heading H(
        string text, int level = 0, HeadingNumbering? run = null, string? anchor = null, bool numbered = true,
        bool inContents = true, string? bookmark = null, string? language = null) =>
        new(text, Helv(12))
        {
            Level = level,
            Numbering = run,
            Anchor = anchor,
            Numbered = numbered,
            InContents = inContents,
            BookmarkTitle = bookmark,
            Language = language,
        };

    private static Paragraph Refs(string anchor) => new(
    [
        new TextRun("N=", Helv(12)), TextRun.HeadingReference(anchor, Helv(12)),
        new TextRun(" T=", Helv(12)), TextRun.HeadingReference(anchor, Helv(12), includeTitle: true),
    ]);

    private static TableOfContents Contents() =>
        new() { EntryStyle = Helv(10), Leader = TabLeader.None, IndentPerLevel = 0 };

    // ── Readbacks ────────────────────────────────────────────────────────────

    // A running header is drawn after the body, so its line ("H:...") is moved to the front.
    private static List<List<string>> PageLines(byte[] pdf)
    {
        using var reader = PdfReader.Open(pdf);
        var pages = new List<List<string>>();
        for (var i = 0; i < reader.PageCount; i++)
            pages.Add([.. reader.GetPage(i).ExtractText().Text.Split('\n')
                .Select(l => Regex.Replace(l, "[ \t\r]+", " ").Trim(' ')).Where(l => l.Length > 0)
                .OrderBy(l => l.StartsWith("H:", StringComparison.Ordinal) ? 0 : 1)]);
        return pages;
    }

    // The outline titles in file order, decoded: UTF-16BE with a byte order mark, or bytes as they are.
    private static List<string> Titles(byte[] pdf)
    {
        var titles = new List<string>();
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Title \((?<t>(?:\\.|[^\\)])*)\)", RegexOptions.Singleline))
        {
            var bytes = Unescape(m.Groups["t"].Value);
            titles.Add(bytes is [0xFE, 0xFF, ..]
                ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
                : Encoding.Latin1.GetString(bytes));
        }

        return titles;
    }

    private static byte[] Unescape(string literal)
    {
        var bytes = new List<byte>();
        for (var i = 0; i < literal.Length; i++)
        {
            var c = literal[i];
            if (c == '\\')
            {
                c = literal[++i];
                c = c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => c };
            }

            bytes.Add((byte)c);
        }

        return [.. bytes];
    }

    // The tags of the headings in the structure tree, in order, and that none holds a Lbl.
    private static List<string> HeadingTags(byte[] pdf)
    {
        var tree = CaptionSupport.Tree(pdf);
        foreach (var level in new[] { "H1", "H2", "H3" })
            Assert.All(CaptionSupport.Subtrees(pdf, level), s => Assert.DoesNotContain("Lbl", s, StringComparison.Ordinal));
        return [.. Regex.Matches(tree, @"\bH[1-6]\b").Select(m => m.Value)];
    }

    // The /Lang of each heading element, in the order the objects are written; "" for none.
    private static List<string> HeadingLanguages(byte[] pdf) =>
        [.. Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Where(d => d.Contains("/Type /StructElem", StringComparison.Ordinal) && Regex.IsMatch(d, @"/S /H\d"))
            .Select(d => Regex.Match(d, @"/Lang \(([^)]*)\)").Groups[1].Value)];

    // Each Span sequence that declares a language, with the strings shown in it.
    private static List<(string Lang, string Text)> Spans(byte[] pdf) =>
        [.. Regex.Matches(PdfTestUtil.DecompressAllFlatStreams(pdf), @"/Span\s*<<\s*/Lang \(([^)]*)\)\s*>>\s*BDC(.*?)EMC", RegexOptions.Singleline)
            .Select(m => (m.Groups[1].Value, string.Concat(Regex.Matches(m.Groups[2].Value, @"\(((?:\\.|[^\\)])*)\)\s*Tj").Select(t => t.Groups[1].Value))))];

    // ── Table S: one document, in the order of the rows ──────────────────────

    public sealed record SRow(
        string Id, string Title, int Level, char Run, bool Numbered, string Heading, string? Number, string? WithTitle,
        string Chapter, string Caption, string Tag);

    private static readonly SRow[] S =
    [
        new("S1", "Intro", 0, 'D', true, "1 Intro", "1", "1 Intro", "Intro", "Table 1.1: d", "H1"),
        new("S2", "Setup", 0, 'D', true, "2 Setup", "2", "2 Setup", "Setup", "Table 2.1: d", "H1"),
        new("S3", "Unpack", 1, 'D', true, "2.1 Unpack", "2.1", "2.1 Unpack", "Setup", "Table 2.2: d", "H2"),
        new("S4", "Commands", 0, 'X', true, "Appendix A Commands", "A", "A Commands", "Commands", "Table A.1: d", "H1"),
        new("S5", "Status", 1, 'D', true, "A.1 Status", "A.1", "A.1 Status", "Commands", "Table A.2: d", "H2"),
        new("S6", "Detail", 2, 'D', true, "A.1.1 Detail", "A.1.1", "A.1.1 Detail", "Commands", "Table A.3: d", "H3"),
        new("S7", "Filters", 1, 'D', true, "A.2 Filters", "A.2", "A.2 Filters", "Commands", "Table A.4: d", "H2"),
        new("S8", "Glossary", 0, 'X', true, "Appendix B Glossary", "B", "B Glossary", "Glossary", "Table B.1: d", "H1"),
        new("S9", "Terms", 1, 'D', true, "B.1 Terms", "B.1", "B.1 Terms", "Glossary", "Table B.2: d", "H2"),
        new("S10", "Index", 0, 'X', false, "Index", null, null, "Index", "Table B.3: d", "H1"),
        new("S11", "Letters", 1, 'D', true, "B.2 Letters", "B.2", "B.2 Letters", "Index", "Table B.4: d", "H2"),
        new("S12", "Afterword", 0, 'D', true, "3 Afterword", "3", "3 Afterword", "Afterword", "Table 3.1: d", "H1"),
        new("S13", "Notes", 1, 'D', true, "3.1 Notes", "3.1", "3.1 Notes", "Afterword", "Table 3.2: d", "H2"),
        new("S14", "Law", 0, 'Y', true, "Annex I Law", "I", "I Law", "Law", "Table I.1: d", "H1"),
        new("S15", "Scope", 1, 'D', true, "I.1 Scope", "I.1", "I.1 Scope", "Law", "Table I.2: d", "H2"),
        new("S16", "Extra", 0, 'X', true, "Appendix C Extra", "C", "C Extra", "Extra", "Table C.1: d", "H1"),
        new("S17", "Deep", 2, 'D', true, "C.0.1 Deep", "C.0.1", "C.0.1 Deep", "Extra", "Table C.2: d", "H3"),
        new("S18", "Last", 0, 'D', true, "4 Last", "4", "4 Last", "Last", "Table 4.1: d", "H1"),
    ];

    // Row n is on page n; the contents and the index follow on pages of their own.
    private static readonly Lazy<byte[]> SDocument = new(() =>
    {
        var x = X();
        var y = new HeadingNumbering { Formats = [NumberingFormat.UpperRoman, NumberingFormat.Decimal], Prefix = "Annex " };
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", Suffix = ":", ChapterLevel = 0 },
        };
        doc.Header = new RunningBand("H:{chapter}", Helv(8)) { ChapterToken = true };
        var index = new IndexElement();
        for (var i = 0; i < S.Length; i++)
        {
            var row = S[i];
            if (i > 0) doc.Add(new PageBreak());
            var anchor = "a" + row.Id;
            doc.Add(H(row.Title, row.Level, row.Run == 'X' ? x : row.Run == 'Y' ? y : null, anchor, row.Numbered));
            var table = new TableElement { DefaultCellStyle = Helv(10), Caption = new Caption("d", Helv(10)) };
            table.SetColumnWidths(100);
            table.AddRow().AddCell("cell");
            doc.Add(table);
            if (row.Number is not null) doc.Add(Refs(anchor));
            index.Add("term " + row.Id, anchor);
        }

        doc.Add(new PageBreak());
        doc.Add(Contents());
        doc.Add(new PageBreak());
        doc.Add(index);
        return Save(doc);
    });

    public static TheoryData<string> SRows() => [.. S.Select(r => r.Id)];

    [Theory]
    [MemberData(nameof(SRows))]
    public void TableS_row(string id)
    {
        var i = Array.FindIndex(S, r => r.Id == id);
        var row = S[i];
        var pdf = SDocument.Value;
        var pages = PageLines(pdf);

        List<string> expected = ["H:" + row.Chapter, row.Heading, row.Caption, "cell"];
        if (row.Number is not null) expected.Add($"N={row.Number} T={row.WithTitle}");
        Assert.Equal(expected, pages[i]);

        var page = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rest = string.Join("\n", pages.Skip(S.Length).SelectMany(p => p)).Split('\n');
        Assert.Contains(row.Heading + " " + page, rest);
        Assert.Contains("term " + id + ", " + page, rest);
        Assert.Equal(row.Heading, Titles(pdf)[i]);
        Assert.Equal(row.Tag, HeadingTags(pdf)[i]);

        // The title and the page of the contents line, the index line, and both references where the
        // row has a number, link to the heading.
        var links = PageLinks(pdf).Where(l => l.Dest == "a" + id).ToList();
        Assert.Equal(row.Number is null ? 3 : 5, links.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowS10_aReferenceToTheUnnumberedHeading_isRefusedAsBefore(bool includeTitle)
    {
        using var doc = Doc();
        doc.Add(H("Index", run: X(), anchor: "i", numbered: false));
        doc.Add(new Paragraph([TextRun.HeadingReference("i", Helv(12), includeTitle)]));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("with Numbered set to false, so there is no number to print", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowS17_underPdfUa1_aLevel2AfterALevel0_isRefusedAsBefore()
    {
        using var doc = Doc();
        doc.Conformance = PdfConformance.PdfUA1;
        doc.Add(H("Extra", run: X()));
        doc.Add(H("Deep", 2));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("is tagged H3 after H1", ex.Message, StringComparison.Ordinal);
    }

    // ── Table V: variants of one heading ─────────────────────────────────────

    private sealed record VRow(List<string> Contents, List<List<string>> Body, List<string> Titles);

    // One page of contents, then the pages of the body; "H:" is the header, which holds {chapter}.
    private static VRow Row(string[] contents, string[] titles, params string[][] body) =>
        new([.. contents], [.. body.Select(p => p.ToList())], [.. titles]);

    private static (Document Doc, VRow Expected) Variant(string id)
    {
        var doc = Doc(tagged: id != "V26");
        doc.Header = new RunningBand("H:{chapter}", Helv(8)) { ChapterToken = true };
        doc.Add(Contents());
        doc.Add(new PageBreak());

        // "Glossary", level 0, Numbering = X, first of its run, and the two references to it.
        void Glossary(HeadingNumbering run)
        {
            doc.Add(H("Glossary", run: run, anchor: "g"));
            doc.Add(Refs("g"));
        }

        (Document, VRow) Simple(HeadingNumbering run, string heading, string number, string withTitle)
        {
            Glossary(run);
            return (doc, Row(
                [heading + " 2"], [heading],
                ["H:Glossary", heading, $"N={number} T={withTitle}"]));
        }

        HeadingNumbering With(Func<HeadingNumbering> make) => make();

        switch (id)
        {
            case "V1":
            case "V26":
                return Simple(X(), "Appendix A Glossary", "A", "A Glossary");
            case "V2":
                return Simple(With(() => new() { Formats = [NumberingFormat.LowerAlpha, NumberingFormat.Decimal], Prefix = "Appendix " }),
                    "Appendix a Glossary", "a", "a Glossary");
            case "V3":
                return Simple(With(() => new() { Formats = [NumberingFormat.UpperRoman, NumberingFormat.Decimal], Prefix = "Appendix " }),
                    "Appendix I Glossary", "I", "I Glossary");
            case "V4":
                return Simple(With(() => new() { Formats = [NumberingFormat.LowerRoman, NumberingFormat.Decimal], Prefix = "Appendix " }),
                    "Appendix i Glossary", "i", "i Glossary");
            case "V5":
                return Simple(With(() => new() { Formats = [NumberingFormat.Decimal], Prefix = "Appendix " }),
                    "Appendix 1 Glossary", "1", "1 Glossary");
            case "V7":
                {
                    var run = With(() => new() { Formats = [NumberingFormat.UpperAlpha], Prefix = "Appendix " });
                    Glossary(run);
                    doc.Add(H("Terms", 1, anchor: "t"));
                    doc.Add(Refs("t"));
                    return (doc, Row(
                        ["Appendix A Glossary 2", "A.A Terms 2"], ["Appendix A Glossary", "A.A Terms"],
                        ["H:Glossary", "Appendix A Glossary", "N=A T=A Glossary", "A.A Terms", "N=A.A T=A.A Terms"]));
                }

            case "V8":
                return Simple(With(() => new() { Formats = [NumberingFormat.UpperAlpha] }), "A Glossary", "A", "A Glossary");
            case "V9":
                return Simple(With(() => new() { Formats = [NumberingFormat.UpperAlpha], Prefix = "Appendix" }),
                    "AppendixA Glossary", "A", "A Glossary");
            case "V10":
                {
                    // The reader reads the no-break space of a WinAnsi font as a space, so the lines
                    // show one; RowV10 reads the byte in the content stream. The title keeps it.
                    var (made, row) = Simple(
                        With(() => new() { Formats = [NumberingFormat.UpperAlpha], Prefix = "Appendix\u00A0" }),
                        "Appendix A Glossary", "A", "A Glossary");
                    return (made, row with { Titles = ["Appendix\u00A0A Glossary"] });
                }
            case "V11":
                return Simple(With(() => new() { Formats = [NumberingFormat.UpperAlpha], Prefix = "Appendix ", Suffix = "." }),
                    "Appendix A. Glossary", "A", "A Glossary");
            case "V12":
            case "V14":
            case "V15":
            case "V18":
                {
                    var run = id switch
                    {
                        "V12" => new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal], Prefix = "Appendix ", Suffix = "." },
                        "V14" => new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal], Prefix = "Appendix ", Separator = "-" },
                        "V15" => new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal], Prefix = "Appendix ", Start = 3 },
                        _ => X(),
                    };
                    if (id == "V18") doc = Depth1(doc);
                    var (glossary, terms, number, sub) = id switch
                    {
                        "V12" => ("Appendix A. Glossary", "A.1. Terms", "A", "A.1"),
                        "V14" => ("Appendix A Glossary", "A-1 Terms", "A", "A-1"),
                        "V15" => ("Appendix C Glossary", "C.3 Terms", "C", "C.3"),
                        _ => ("Appendix A Glossary", "A.1 Terms", "A", "A.1"),
                    };
                    Glossary(run);
                    doc.Add(H("Terms", 1, anchor: "t"));
                    doc.Add(Refs("t"));
                    string[] lines = id == "V18" ? [glossary + " 2"] : [glossary + " 2", terms + " 2"];
                    return (doc, Row(
                        lines, [glossary, terms],
                        ["H:Glossary", glossary, $"N={number} T={number} Glossary", terms, $"N={sub} T={sub} Terms"]));
                }

            case "V13":
                return Simple(With(() => new() { Formats = [NumberingFormat.UpperAlpha], Prefix = "Appendix ", TitleSeparator = " - " }),
                    "Appendix A - Glossary", "A", "A - Glossary");
            case "V16":
                doc.Add(H("Glossary", run: X(), anchor: "g", bookmark: "Words"));
                doc.Add(Refs("g"));
                return (doc, Row(
                    ["Appendix A Words 2"], ["Words"],
                    ["H:Words", "Appendix A Glossary", "N=A T=A Glossary"]));
            case "V17":
                {
                    var run = X();
                    doc.Add(H("Glossary", run: run, anchor: "g", inContents: false));
                    doc.Add(Refs("g"));
                    doc.Add(new PageBreak());
                    doc.Add(H("Next", run: run));
                    return (doc, Row(
                        ["Appendix B Next 3"], ["Appendix A Glossary", "Appendix B Next"],
                        ["H:Glossary", "Appendix A Glossary", "N=A T=A Glossary"],
                        ["H:Next", "Appendix B Next"]));
                }

            case "V19":
                {
                    doc.Add(H("", run: X(), anchor: "g", inContents: false));
                    doc.Add(Refs("g"));
                    doc.Add(new PageBreak());
                    doc.Add(H("Z"));
                    return (doc, Row(
                        ["1 Z 3"], ["Appendix A ", "1 Z"],
                        ["H:", "Appendix A", "N=A T=A"],
                        ["H:Z", "1 Z"]));
                }

            case "V23":
                {
                    doc.Add(H("Glossary", run: X(), anchor: "g"));
                    doc.Add(Refs("g"));
                    doc.Add(new PageBreak());
                    doc.Add(H("Words", run: X(), anchor: "w"));
                    doc.Add(Refs("w"));
                    return (doc, Row(
                        ["Appendix A Glossary 2", "Appendix A Words 3"], ["Appendix A Glossary", "Appendix A Words"],
                        ["H:Glossary", "Appendix A Glossary", "N=A T=A Glossary"],
                        ["H:Words", "Appendix A Words", "N=A T=A Words"]));
                }

            case "V24":
                {
                    var own = doc.HeadingNumbering!;
                    doc.Add(H("Intro"));
                    doc.Add(new PageBreak());
                    doc.Add(H("Glossary", run: own, anchor: "g"));
                    doc.Add(Refs("g"));
                    return (doc, Row(
                        ["1 Intro 2", "2 Glossary 3"], ["1 Intro", "2 Glossary"],
                        ["H:Intro", "1 Intro"],
                        ["H:Glossary", "2 Glossary", "N=2 T=2 Glossary"]));
                }

            case "V25":
                {
                    doc.HeadingNumbering = new HeadingNumbering { Prefix = "Chapter " };
                    doc.Add(H("Intro", anchor: "i"));
                    doc.Add(Refs("i"));
                    doc.Add(H("Aim", 1, anchor: "a"));
                    doc.Add(Refs("a"));
                    return (doc, Row(
                        ["Chapter 1 Intro 2", "1.1 Aim 2"], ["Chapter 1 Intro", "1.1 Aim"],
                        ["H:Intro", "Chapter 1 Intro", "N=1 T=1 Intro", "1.1 Aim", "N=1.1 T=1.1 Aim"]));
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(id), id, null);
        }
    }

    // Replaces the contents table already added by one of depth 1.
    private static Document Depth1(Document old)
    {
        var doc = Doc();
        doc.Header = old.Header;
        doc.Add(new TableOfContents { Depth = 1, EntryStyle = Helv(10), Leader = TabLeader.None });
        doc.Add(new PageBreak());
        old.Dispose();
        return doc;
    }

    [Theory]
    [InlineData("V1")]
    [InlineData("V2")]
    [InlineData("V3")]
    [InlineData("V4")]
    [InlineData("V5")]
    [InlineData("V7")]
    [InlineData("V8")]
    [InlineData("V9")]
    [InlineData("V10")]
    [InlineData("V11")]
    [InlineData("V12")]
    [InlineData("V13")]
    [InlineData("V14")]
    [InlineData("V15")]
    [InlineData("V16")]
    [InlineData("V17")]
    [InlineData("V18")]
    [InlineData("V19")]
    [InlineData("V23")]
    [InlineData("V24")]
    [InlineData("V25")]
    [InlineData("V26")]
    public void TableV_row(string id)
    {
        var (doc, expected) = Variant(id);
        using (doc)
        {
            var pdf = Save(doc);
            var pages = PageLines(pdf);
            Assert.Equal(["H:", .. expected.Contents], pages[0]);
            Assert.Equal(expected.Body.Count, pages.Count - 1);
            for (var i = 0; i < expected.Body.Count; i++) Assert.Equal(expected.Body[i], pages[i + 1]);
            Assert.Equal(expected.Titles, Titles(pdf));
            if (id == "V26")
            {
                var raw = Encoding.Latin1.GetString(pdf) + PdfTestUtil.DecompressAllFlatStreams(pdf);
                Assert.DoesNotContain("StructElem", raw, StringComparison.Ordinal);
                Assert.Empty(Spans(pdf));
            }
        }
    }

    [Theory]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(28, "AB")]
    [InlineData(53, "BA")]
    public void RowV6_theLettersAfterZ(int nth, string letters)
    {
        using var doc = Doc();
        var run = X();
        for (var i = 1; i < nth; i++) doc.Add(H("T" + i, run: run));
        doc.Add(H("Glossary", run: run, anchor: "g"));
        doc.Add(Refs("g"));
        doc.Add(new PageBreak());
        doc.Add(Contents());
        var pdf = Save(doc);
        var lines = PageLines(pdf).SelectMany(p => p).ToList();
        Assert.Contains($"Appendix {letters} Glossary", lines);
        Assert.Contains(lines, l => l.StartsWith($"Appendix {letters} Glossary ", StringComparison.Ordinal));
        Assert.Contains($"N={letters} T={letters} Glossary", lines);
        Assert.Equal($"Appendix {letters} Glossary", Titles(pdf)[^1]);
    }

    [Fact]
    public void RowV10_theNoBreakSpace_keepsWordAndLetterOnOneLine()
    {
        // A word before "Appendix" makes the line end between the word and the letter: at this width
        // "See Appendix" fits and "See Appendix A" does not.
        byte[] Saved(string prefix)
        {
            using var doc = Doc(width: 95);
            doc.Add(H("Glossary", run: new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha], Prefix = prefix }));
            return Save(doc);
        }

        var joined = Saved("See Appendix\u00A0");
        Assert.Equal(["See", "Appendix A", "Glossary"], PageLines(joined)[0]);
        Assert.Contains("(Appendix\u00A0A", PdfTestUtil.DecompressAllFlatStreams(joined), StringComparison.Ordinal);

        Assert.Equal(["See Appendix", "A Glossary"], PageLines(Saved("See Appendix "))[0]);
    }

    [Fact]
    public void RowV20_aRunWithActualText_keepsIt()
    {
        using var doc = Doc();
        doc.Header = new RunningBand("H:{chapter}", Helv(8)) { ChapterToken = true };
        doc.Add(Contents());
        doc.Add(new PageBreak());
        doc.Add(new Heading(
        [
            new TextRun("Al ", Helv(12)), new TextRun("5", Helv(12)) { ActualText = "five" },
        ])
        {
            Numbering = X(),
            Anchor = "g",
        });
        doc.Add(Refs("g"));
        var pdf = Save(doc);
        var content = PdfTestUtil.DecompressAllFlatStreams(pdf);

        // The heading, the contents line and the reference with the title each carry the value.
        Assert.Equal(3, Regex.Matches(content, @"/ActualText \(").Count);
        Assert.Equal(["Appendix A Al five"], Titles(pdf));
        var pages = PageLines(pdf);
        Assert.Contains("H:Al five", pages[1]);
        var shown = string.Concat(Regex.Matches(content, @"\(((?:\\.|[^\\)])*)\)\s*Tj").Select(m => m.Groups[1].Value));
        Assert.Contains("Appendix A Al 5", shown, StringComparison.Ordinal);
        Assert.Contains("T=A Al 5", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("five", shown.Replace("H:Al five", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void RowV21_oneObjectAddedTwice_countsTwice()
    {
        using var doc = Doc();
        var heading = H("Glossary", run: X());
        doc.Add(heading);
        doc.Add(heading);
        doc.Add(Contents());
        var pdf = Save(doc);
        var lines = PageLines(pdf)[0];
        Assert.Equal("Appendix A Glossary", lines[0]);
        Assert.Equal("Appendix B Glossary", lines[1]);
        Assert.Equal(["Appendix A Glossary 1", "Appendix B Glossary 1"], lines.Skip(2));
        Assert.Equal(["Appendix A Glossary", "Appendix B Glossary"], Titles(pdf));
    }

    [Fact]
    public void RowV21_oneAnchoredObjectAddedTwice_isRefusedAsBefore()
    {
        using var doc = Doc();
        var heading = H("Glossary", run: X(), anchor: "g");
        doc.Add(heading);
        doc.Add(heading);
        doc.Add(Refs("g"));
        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    // V20 with a title separator of the run's own, which the reference has to take with the replaced run.
    [Fact]
    public void RowV20_aRunWithActualText_andATitleSeparatorOfTheRun()
    {
        using var doc = Doc();
        doc.Add(new Heading(
        [
            new TextRun("Al ", Helv(12)), new TextRun("5", Helv(12)) { ActualText = "five" },
        ])
        {
            Numbering = new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha], TitleSeparator = " - " },
            Anchor = "g",
        });
        doc.Add(Refs("g"));
        var pdf = Save(doc);

        var shown = string.Concat(Regex.Matches(PdfTestUtil.DecompressAllFlatStreams(pdf), @"\(((?:\\.|[^\\)])*)\)\s*Tj")
            .Select(m => m.Groups[1].Value));
        Assert.Contains("T=A - Al 5", shown, StringComparison.Ordinal);
        Assert.Equal(["A - Al five"], Titles(pdf));
    }

    [Fact]
    public void RowV22_aHeadingCutOverTwoPages_hasThePrefixOnce()
    {
        using var doc = Doc(width: 120, height: 60);
        doc.Header = new RunningBand("H:{chapter}", Helv(8)) { ChapterToken = true };
        doc.Add(H("one two three four five six seven eight nine ten", run: X(), anchor: "g"));
        doc.Add(new PageBreak());
        doc.Add(Refs("g"));
        var pdf = Save(doc);
        var pages = PageLines(pdf);
        Assert.True(pages.Count >= 3, "the heading does not cross a page");
        var all = string.Join(" ", pages.SelectMany(p => p).Where(l => !l.StartsWith("H:", StringComparison.Ordinal)));
        Assert.StartsWith("Appendix A one", all, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(all, "Appendix"));
        Assert.Contains("N=A", all, StringComparison.Ordinal);
        Assert.Equal(["Appendix A one two three four five six seven eight nine ten"], Titles(pdf));
        Assert.StartsWith("H:one two", pages[0][0], StringComparison.Ordinal);
    }

    [Fact]
    public void RowV27_aPageLabelPrefix_staysApartFromTheNumber()
    {
        using var doc = Doc();
        doc.Footer = new RunningBand("p {page}", Helv(8));
        doc.Add(Contents());
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, "A-") });
        doc.Add(H("Glossary", run: X()));
        var pages = PageLines(Save(doc));
        Assert.Equal("Appendix A Glossary A-1", pages[0][0]);
        Assert.Equal(["Appendix A Glossary", "p A-1"], pages[1]);
    }

    // Row K8 of the caption design (#1056): a caption with a word of its own, counted per chapter, in a
    // run of appendices.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RowK8_aCaptionWithItsOwnWord_inAnAppendix(bool tagged)
    {
        using var doc = Doc(tagged: tagged);
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", Suffix = ".", ChapterLevel = 0 },
        };
        var appendices = X();
        TableElement Table(string? label, string text, string? anchor = null)
        {
            var caption = new Caption(text, Helv(12)) { Label = label, Language = label is null ? null : "nl-NL" };
            var table = new TableElement { DefaultCellStyle = Helv(12), Caption = caption, Anchor = anchor };
            table.SetColumnWidths(200);
            table.AddRow().AddCell("x");
            return table;
        }

        doc.Add(H("One"));
        doc.Add(H("Two"));
        doc.Add(H("Commands", run: appendices));
        doc.Add(Table("Tabel", "Afstanden", "t"));
        doc.Add(Table("Tabel", "Maten"));
        doc.Add(H("Glossary", run: appendices));
        doc.Add(Table("Tabel", "Woorden"));
        doc.Add(H("Three"));
        doc.Add(Table(null, "Totals"));
        doc.Add(new Paragraph(
            [new TextRun("See ", Helv(12)), TextRun.CaptionReference("t", Helv(12))]));

        var pdf = Save(doc);

        var lines = PageLines(pdf).SelectMany(p => p).ToList();
        foreach (var expected in new[]
        {
            "Tabel A.1. Afstanden", "Tabel A.2. Maten", "Tabel B.1. Woorden", "Table 3.1. Totals", "See Tabel A.1",
        })
            Assert.Contains(expected, lines);
        var languages = Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Lang \(nl-NL\)").Count
            + Spans(pdf).Count(s => s.Lang == "nl-NL");
        if (tagged) Assert.True(languages >= 3, $"nl-NL declared {languages} times");
        else Assert.Equal(0, languages);
    }

    // A chapter level below the top: the count restarts after each level-1 heading, in a chapter and in an
    // appendix, and the chapter part is written with the run's separator.
    [Fact]
    public void ChapterLevel1_overTwoRuns()
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", Suffix = ".", ChapterLevel = 1 },
        };
        var appendices = new HeadingNumbering
        {
            Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal],
            Separator = "-",
        };
        void Table(string text)
        {
            var table = new TableElement { DefaultCellStyle = Helv(12), Caption = new Caption(text, Helv(12)) };
            table.SetColumnWidths(200);
            table.AddRow().AddCell("x");
            doc.Add(table);
        }

        doc.Add(H("One"));
        doc.Add(H("First", 1));
        Table("a");
        doc.Add(H("Second", 1));
        Table("b");
        doc.Add(H("Commands", run: appendices));
        doc.Add(H("Third", 1));
        Table("c");
        Table("d");
        doc.Add(H("Fourth", 1));
        Table("e");
        doc.Add(H("Two"));
        doc.Add(H("Fifth", 1));
        Table("f");

        var lines = PageLines(Save(doc)).SelectMany(p => p).Where(l => l.StartsWith("Table", StringComparison.Ordinal));

        Assert.Equal(
            ["Table 1.1.1. a", "Table 1.2.1. b", "Table A-1.1. c", "Table A-1.2. d", "Table A-2.1. e", "Table 2.1.1. f"],
            lines);
    }

    // ── Table L: the language of the prefix ──────────────────────────────────

    public sealed record LRow(
        string Id, string Whose, string? Heading, string? Document, int Level, string Drawn, string Lang, string? Span, string? SpanText);

    private static readonly LRow[] L =
    [
        new("L1a", "none", null, "en-US", 0, "2 Row", "", null, null),
        new("L1b", "none", "nl-NL", "en-US", 0, "2 Row", "nl-NL", null, null),
        new("L2", "heading", null, "en-US", 0, "Bijlage A Row", "", null, null),
        new("L3", "heading", "nl-NL", "en-US", 0, "Bijlage A Row", "nl-NL", null, null),
        new("L4", "document", null, "en-US", 0, "Chapter 2 Row", "", null, null),
        new("L5", "document", "nl-NL", "en-US", 0, "Chapter 2 Row", "nl-NL", "en-US", "Chapter 2 "),
        // L5 with the document's own instance set on the heading: still the document's word.
        new("L5b", "set", "nl-NL", "en-US", 0, "Chapter 2 Row", "nl-NL", "en-US", "Chapter 2 "),
        new("L6", "document", "EN-us", "en-US", 0, "Chapter 2 Row", "EN-us", null, null),
        new("L7", "document", "nl-NL", null, 0, "Chapter 2 Row", "nl-NL", null, null),
        new("L8", "document", "nl-NL", "en-US", 1, "1.1 Row", "nl-NL", null, null),
    ];

    public static TheoryData<string> LRows() => [.. L.Select(r => r.Id)];

    private static Document LDocument(LRow row, bool? reference)
    {
        var doc = Doc(numbering: new HeadingNumbering { Prefix = row.Whose is "document" or "set" ? "Chapter " : "" });
        doc.Language = row.Document;
        doc.Add(H("Intro"));
        var run = row.Whose == "heading" ? new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha], Prefix = "Bijlage " } : null;
        doc.Add(H("Row", row.Level, row.Whose == "set" ? doc.HeadingNumbering : run, "r", language: row.Heading));
        if (reference is { } title) doc.Add(new Paragraph([TextRun.HeadingReference("r", Helv(12), title)]));
        return doc;
    }

    [Theory]
    [MemberData(nameof(LRows))]
    public void TableL_row(string id)
    {
        var row = L.Single(r => r.Id == id);
        using var doc = LDocument(row, null);
        var pdf = Save(doc);
        Assert.Equal(row.Drawn, PageLines(pdf)[0][1]);
        Assert.Equal(row.Lang, HeadingLanguages(pdf)[1]);
        if (row.Span is null) Assert.Empty(Spans(pdf));
        else Assert.Equal([(row.Span, row.SpanText!)], Spans(pdf));
    }

    // A heading with no Language of its own declares nothing round the prefix, so its number keeps the
    // style of its text and the two are shown as one string.
    [Theory]
    [InlineData("L4", "(Chapter 1 Intro ) Tj", "(Chapter 2 Row ) Tj")]
    [InlineData("L5", "(Chapter 1 Intro ) Tj", "(Chapter 2 ) Tj")]
    public void TableL_aHeadingWithNoLanguage_showsNumberAndTextAsOneString(string id, string intro, string row)
    {
        using var doc = LDocument(L.Single(r => r.Id == id), null);
        var content = PdfTestUtil.DecompressAllFlatStreams(Save(doc));
        Assert.Contains(intro, content, StringComparison.Ordinal);
        Assert.Contains(row, content, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LRows))]
    public void TableL_row_aReferenceDeclaresWhatItDid(string id)
    {
        var row = L.Single(r => r.Id == id);
        var heading = Spans(Saved(LDocument(row, null)));

        // The number alone declares nothing.
        Assert.Equal(heading, Spans(Saved(LDocument(row, false))));

        // With the title it declares the heading's language, where that is not the document's.
        var added = Spans(Saved(LDocument(row, true))).Skip(heading.Count).ToList();
        if (row.Heading == "nl-NL")
            Assert.Equal("nl-NL", Assert.Single(added).Lang);
        else
            Assert.Empty(added);

        static byte[] Saved(Document doc)
        {
            using (doc) return Save(doc);
        }
    }

    [Fact]
    public void Iso14289_1_7_2_TheDocumentsHeadingPrefixIsDeclaredInAHeadingOfAnotherLanguage()
    {
        using var doc = LDocument(L.Single(r => r.Id == "L5"), null);
        var pdf = Save(doc);
        Assert.Equal(("en-US", "Chapter 2 "), Assert.Single(Spans(pdf)));
        Assert.Equal("nl-NL", HeadingLanguages(pdf)[1]);
    }

    // ── Table X: refused or ignored ──────────────────────────────────────────

    private const string NoNumbering =
        "The heading Heading 0 (level 0, text \"Glossary\") sets Numbering, but the document has no HeadingNumbering, " +
        "so none of its headings is numbered. Nothing has been laid out. Set Document.HeadingNumbering, or build " +
        "the document without Numbering on this heading. With it set, every heading is numbered unless its " +
        "Numbered is false.";

    private static string Deeper(int index, int level) =>
        $"The heading Heading {index} (level {level}, text \"Status\") sets Numbering, but only a heading of level 0 " +
        "chooses the run its number counts in; a deeper heading takes the run of the level-0 heading above it. " +
        "Nothing has been laid out. Build the document with this heading at Level 0, or without Numbering.";

    private static string Refused(Document doc) => Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;

    // Below the top level a document numbering would not help, so the message does not offer one.
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(6)]
    public void RowX1_noDocumentNumbering_belowTheTopLevel_offersOnlyToDropNumbering(int level)
    {
        using var doc = Doc();
        doc.HeadingNumbering = null;
        doc.Add(H("Status", level, X()));
        Assert.Equal(
            $"The heading Heading 0 (level {level}, text \"Status\") sets Numbering, but the document has no HeadingNumbering, " +
            "so none of its headings is numbered. Nothing has been laid out. Build the document without Numbering on this " +
            "heading.",
            Refused(doc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowsX1X6_noDocumentNumbering_isRefused_andSavesOnceItIsSet(bool contents)
    {
        using var doc = Doc();
        doc.HeadingNumbering = null;
        if (contents) doc.Add(new TableOfContents { EntryStyle = Helv(10), Leader = TabLeader.None });
        doc.Add(H("Glossary", run: X()));
        var expected = contents ? NoNumbering.Replace("Heading 0", "Heading 1", StringComparison.Ordinal) : NoNumbering;
        Assert.Equal(expected, Refused(doc));

        doc.HeadingNumbering = new HeadingNumbering();
        Assert.Contains("Appendix A Glossary", PageLines(Save(doc))[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowsX2X6_noDocumentNumbering_unnumbered_saves(bool contents)
    {
        using var doc = Doc();
        doc.HeadingNumbering = null;
        if (contents) doc.Add(Contents());
        doc.Add(H("Glossary", run: X(), numbered: false));
        Assert.Contains("Glossary", PageLines(Save(doc))[0]);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    public void RowsX3X6_numberingBelowLevel0_isRefused(int level, bool contents)
    {
        using var doc = Doc();
        if (contents) doc.Add(Contents());
        doc.Add(H("Intro"));
        doc.Add(H("Status", level, X()));
        Assert.Equal(Deeper(contents ? 2 : 1, level), Refused(doc));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    public void RowsX4X6_numberingBelowLevel0_unnumbered_saves_andChangesNoRun(int level, bool contents)
    {
        using var doc = Doc();
        if (contents) doc.Add(Contents());
        doc.Add(H("Intro"));
        doc.Add(H("Status", level, X(), numbered: false));
        doc.Add(H("Next"));
        var lines = PageLines(Save(doc)).SelectMany(p => p).ToList();
        Assert.Contains("Status", lines);
        Assert.Contains("2 Next", lines);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(6, false)]
    [InlineData(-1, true)]
    [InlineData(6, true)]
    public void RowsX5X6_aLevelOutOfRange_isRefusedForTheLevel(int level, bool contents)
    {
        using var doc = Doc();
        if (contents) doc.Add(Contents());
        doc.Add(H("Intro"));
        doc.Add(H("Status", level, X()));
        Assert.Contains("is numbered, but a level below 0 or above 5 has no heading tag", Refused(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void RowX7_aNullPrefix_isRefusedWhereItIsSet()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new HeadingNumbering { Prefix = null! });
        Assert.Equal("Prefix", ex.ParamName);
        Assert.StartsWith("HeadingNumbering.Prefix is null. Use an empty string for a number with no text before it.", ex.Message, StringComparison.Ordinal);
    }

    private const string WhiteSpace =
        "HeadingNumbering.Prefix is white space only, so it would move the number and show nothing. Give the word with " +
        "its space, such as \"Appendix \", or an empty string.";

    [Theory]
    [InlineData(" ", WhiteSpace)]
    [InlineData("\t", WhiteSpace)]
    [InlineData("A\u0007", "HeadingNumbering.Prefix holds a control character, U+0007 at index 1. The fonts of this library have no glyph for it, and a PDF/UA-1 file may not show the .notdef glyph in its place (ISO 14289-1, 7.21.8). Remove it, or write a space.")]
    [InlineData("A\u007F", "HeadingNumbering.Prefix holds a control character, U+007F at index 1. The fonts of this library have no glyph for it, and a PDF/UA-1 file may not show the .notdef glyph in its place (ISO 14289-1, 7.21.8). Remove it, or write a space.")]
    [InlineData("A\u0085", "HeadingNumbering.Prefix holds a control character, U+0085 at index 1. The fonts of this library have no glyph for it, and a PDF/UA-1 file may not show the .notdef glyph in its place (ISO 14289-1, 7.21.8). Remove it, or write a space.")]
    public void RowX7_aPrefixThatCannotBeDrawn_isRefusedWhereItIsSet(string prefix, string message)
    {
        var ex = Assert.Throws<ArgumentException>(() => new HeadingNumbering { Prefix = prefix });
        Assert.Equal("Prefix", ex.ParamName);
        Assert.StartsWith(message, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowX7_aPrefixWithHalfASurrogatePair_isRefusedWhereItIsSet()
    {
        // Built here, because a theory argument with half a pair does not survive its serialisation.
        foreach (var (prefix, at) in new[] { (new string((char)0xD800, 1), "U+D800 at index 0"), ("A" + (char)0xDC00, "U+DC00 at index 1") })
        {
            var ex = Assert.Throws<ArgumentException>(() => new HeadingNumbering { Prefix = prefix });
            Assert.Equal("Prefix", ex.ParamName);
            Assert.StartsWith(
                $"HeadingNumbering.Prefix holds an unpaired surrogate, {at}, which is half a character and cannot be drawn. Remove it, or write the whole pair.",
                ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RowX7_anEmptyPrefix_andAPair_areAccepted()
    {
        Assert.Equal("", new HeadingNumbering().Prefix);
        Assert.Equal("", new HeadingNumbering { Prefix = "" }.Prefix);
        Assert.Equal("\uD83D\uDE00 ", new HeadingNumbering { Prefix = "\uD83D\uDE00 " }.Prefix);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfUA1)]
    public void RowX8_aCharacterTheChainLacks_isRefusedForTheNumbersText(PdfConformance claim)
    {
        using var doc = Doc();
        doc.Conformance = claim;
        doc.Info.Title = "t";
        var font = doc.LoadTrueTypeFont(PreformattedSupport.DejaVuPath);
        var style = new TextStyle
        {
            FontRef = font,
            FontSize = 12,
            FallbackFonts = [doc.LoadTrueTypeFont(PreformattedSupport.MonoPath)],
        };
        doc.Add(new Heading("Glossary", style)
        {
            Numbering = new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha], Prefix = "\u4E00 " },
        });
        var message = Refused(doc);
        Assert.Contains("Heading 0, the number drawn before its text", message, StringComparison.Ordinal);
        Assert.Contains("U+4E00", message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowX9_theFourThousandthHeadingOfARomanRun_isRefused()
    {
        using var doc = Doc();
        var run = new HeadingNumbering { Formats = [NumberingFormat.UpperRoman], Prefix = "Annex " };
        for (var i = 0; i < 4000; i++) doc.Add(H("T", run: run));
        var message = Refused(doc);
        Assert.Contains("Heading 3999", message, StringComparison.Ordinal);
        Assert.Contains("would get 4000 as the part of level 0, but a Roman numeral is written only up to 3999", message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowX9_aRomanRunOfTheHeadingsOwn_isRefused_withAFixInThatRun()
    {
        using var doc = Doc();
        var annex = new HeadingNumbering { Formats = [NumberingFormat.UpperRoman], Start = 3999, Prefix = "Annex " };
        doc.Add(H("Status", run: annex));
        doc.Add(H("Status", run: annex));
        Assert.Equal(
            "Heading 1 (level 0, text \"Status\") would get 4000 as the part of level 0, but a Roman numeral is written only " +
            "up to 3999. Nothing has been laid out. Build the document again with another format, a smaller Start or " +
            "fewer headings in the run.",
            Refused(doc));
    }

    [Fact]
    public void RowX10_aRefusedSave_leavesNothingBehind()
    {
        using var doc = Doc();
        doc.Add(H("Intro"));
        doc.Add(H("Status", 1, X()));
        Assert.Equal(Refused(doc), Refused(doc));
    }
}
