// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The language of the words that a reference shows (#957, ISO 14289-1, 7.2): a label with a
/// heading title is in the heading's language, or the document's when the heading has none, a label
/// with a caption counter's word is in the document's, and either is declared where the element that
/// holds the label has another.
/// </summary>
/// <remarks>
/// Each shown string is read with the language a consumer finds for it: that of the nearest
/// <c>Span</c> round it, else that of its structure element or one above, else the catalog's
/// (ISO 32000-1, 14.9.2). The heading's own content is left out. A band is not here, because every
/// document refuses a heading reference in one, and a heading is not, for the same reason.
/// </remarks>
public sealed class ReferencedTitleLanguageTests
{
    private static readonly string[] Places =
        ["paragraph", "note block", "anchored block", "item", "nested item", "cell", "caption"];

    private static readonly string[] TaggedClaimsHere = ["tagged", "2a", "ua1"];

    /// <summary><c>Title</c> is the language the title is known to be in, written out here and not
    /// computed: null when neither the heading nor the document gives one, or what they give is no
    /// tag of RFC 5646.</summary>
    private sealed record Languages(string? Document, string? Round, string? Heading, string? Title);

    private static readonly Dictionary<string, Languages> Cases = new()
    {
        ["heading differs from the document"] = new("en", null, "fr", "fr"),
        ["round differs from the document"] = new("en", "de", null, "en"),
        ["heading differs from round"] = new("en", "de", "fr", "fr"),
        ["no language set but the document's"] = new("en", null, null, "en"),
        ["heading is round's"] = new("en", "de", "de", "de"),
        ["case and spaces"] = new("en-US", null, " EN-us ", "EN-us"),
        ["blank heading language"] = new("en", "de", "  ", "en"),
        ["title unknown"] = new(null, "de", null, null),
        ["no document language"] = new(null, null, "fr", "fr"),
        ["not a tag"] = new("en", null, "en-1", null),
        // Without the trim of the heading's value nothing would be declared here, and without the
        // trim of the holder's something would be declared in the second.
        ["spaces round the heading's"] = new("en", "de", " fr ", "fr"),
        ["spaces round the holder's"] = new("en", " de ", "de", "de"),
    };

    private static readonly string CutTitle = "Zed" + new string('Z', 80);

    private static TextRun[] TitleOf(string shape, TextStyle style) => shape switch
    {
        // In DejaVu Sans at 11 pt 30 of these words take 3 lines or more at every width here, and
        // 200 take more than the 12 lines of 13.2 points that a page of 160 points holds.
        "wraps" or "justified" => [new(Words(30), style)],
        "two pages" => [new(Words(200), style)],
        "actual text" => [new("Zed1 ", style), new("Zed2", style) { ActualText = "gamma" }],
        // Wider than any place, so it is cut over lines.
        "cut word" => [new(CutTitle, style)],
        _ => [new("Zed", style)],
    };

    private static string Words(int count) => string.Join(' ', Enumerable.Range(1, count).Select(i => "Zed" + i));

    private static TextStyle Linked(TextStyle plain) =>
        new() { FontRef = plain.FontRef, FontSize = plain.FontSize, LinkAnchor = "h" };

    private static byte[] Build(
        string claim, Languages languages, string place, string shape, Func<TextStyle, TextRun[]>? runs = null)
    {
        var doc = new VellumPdf.Layout.Document
        {
            Conformance = claim switch
            {
                "2a" => PdfConformance.PdfA2a,
                "2b" => PdfConformance.PdfA2b,
                "2u" => PdfConformance.PdfA2u,
                "ua1" => PdfConformance.PdfUA1,
                _ => PdfConformance.None,
            },
            Timestamp = Pinned,
            DocumentId = new byte[16],
            PageSize = new PdfRectangle(0, 0, 360, 200),
            Margins = new EdgeInsets(20),
            HeadingNumbering = new HeadingNumbering(),
            CaptionNumbering = new CaptionNumbering
            {
                Tables = new CaptionCounter { Label = "Zabel", Suffix = ".", TextSeparator = " " },
            },
        };
        using (doc)
        {
            if (claim == "tagged") doc.Tagged = true;
            if (claim is "2a" or "2b" or "2u") doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");
            doc.Info.Title = "Referenced titles";
            doc.Language = languages.Document;
            var plain = new TextStyle { FontRef = doc.UseTrueTypeFont(ConformanceAuditG1Support.DejaVuBytes), FontSize = 11 };
            TextRun[] content = shape switch
            {
                "number only" => [new("see ", plain), TextRun.HeadingReference("h", plain), new(" end", plain)],
                "caption word" => [new("see ", plain), TextRun.CaptionReference("c", plain), new(" end", plain)],
                "caption number" =>
                    [new("see ", plain), TextRun.CaptionReference("c", plain, includeLabel: false), new(" end", plain)],
                // A linked space of the caller's beside the label: it has no language to speak of,
                // so the Link still holds the label alone.
                "linked space" =>
                [
                    new("see ", plain),
                    TextRun.HeadingReference("h", plain, includeTitle: true),
                    new(" ", Linked(plain)),
                    new("end", plain),
                ],
                "joined link" =>
                [
                    new("see ", Linked(plain)),
                    TextRun.HeadingReference("h", plain, includeTitle: true),
                    new(" end", plain),
                ],
                _ => [new("see ", plain), TextRun.HeadingReference("h", plain, includeTitle: true), new(" end", plain)],
            };
            if (runs is not null) content = runs(plain);
            var round = languages.Round;
            var alignment = shape == "justified" ? HorizontalAlignment.Justify : HorizontalAlignment.Left;

            switch (place)
            {
                case "paragraph":
                    doc.Add(new Paragraph(content) { Language = round, Alignment = alignment });
                    break;
                case "note block":
                    doc.Add(new NoteBlock().Add(new Paragraph(content) { Language = round, Alignment = alignment }));
                    break;
                case "anchored block":
                    doc.Add(new AnchoredBlock(300).Add(new Paragraph(content) { Language = round, Alignment = alignment }));
                    break;
                case "item":
                    doc.Add(new ListElement { DefaultStyle = plain }.Add(new ListItem(content) { Language = round }));
                    break;
                case "nested item":
                    // The child does not take its parent's language.
                    var outer = new ListItem("outer", plain) { Language = "es" };
                    outer.AddChild(new ListItem(content) { Language = round });
                    doc.Add(new ListElement { DefaultStyle = plain }.Add(outer));
                    break;
                case "cell":
                    var table = new TableElement { DefaultCellStyle = plain }.SetColumnWidths(300);
                    table.AddRow().AddCell(new Cell(content) { Language = round });
                    doc.Add(table);
                    break;
                default:
                    doc.Add(new ListElement { DefaultStyle = plain, Caption = new Caption(content) }.Add("x", plain));
                    break;
            }

            doc.Add(new Heading(TitleOf(shape, plain)) { Level = 0, Anchor = "h", Language = languages.Heading });
            if (shape == "two titles")
                doc.Add(new Heading([new TextRun("Yed", plain)]) { Level = 0, Anchor = "g", Language = "de" });
            if (shape is "caption word" or "caption number")
            {
                var captioned = new TableElement
                {
                    DefaultCellStyle = plain,
                    Caption = new Caption("totals", plain),
                    Anchor = "c",
                }.SetColumnWidths(200);
                captioned.AddRow().AddCell("row");
                doc.Add(captioned);
            }

            return Save(doc);
        }
    }

    // ── What a consumer reads ───────────────────────────────────────────────────────────────

    private sealed record Read(int Page, string Text, double X, double Y, string? Language, bool InHeading);

    private static string? LangIn(string properties) =>
        Regex.Match(properties, @"/Lang \(([^)]*)\)") is { Success: true } m ? m.Groups[1].Value : null;

    private static List<Read> ReadText(Pdf pdf)
    {
        var scan = ScanPages(pdf);
        Assert.Empty(scan.Problems);
        var structure = ReadStructure(pdf);
        var byMcid = new Dictionary<(int Page, int Mcid), Elem>();
        foreach (var element in structure.All)
            foreach (var kid in element.Kids.Where(k => k.Kind is "MCID" or "MCR"))
                byMcid[((kid.Page ?? element.Page)!.Value, kid.Mcid)] = element;
        var catalog = pdf.Catalog.Get(N("Lang")) is { } l ? TextString(l) : null;
        var fonts = EmbeddedFonts(pdf).ToDictionary(f => f.ResourceName);

        var result = new List<(int Order, Read Read)>();
        foreach (var sequence in scan.Sequences.Where(s => s.ShowsText))
        {
            string? language = null;
            Elem? element = null;
            for (var s = sequence; s is not null; s = s.Parent)
            {
                language ??= LangIn(s.Properties);
                if (element is null && s.Mcid is { } mcid) element = byMcid[(s.Page, mcid)];
            }

            var inHeading = false;
            for (var e = element; e is not null; e = e.Parent)
            {
                language ??= e.Dict.Get(N("Lang")) is { } own ? TextString(own) : null;
                inHeading |= e.Type == "H1";
            }

            foreach (var shown in sequence.Shown)
            {
                result.Add((shown.Order, new Read(
                    sequence.Page, Decode(shown, fonts[shown.Resource]), shown.X, shown.Y,
                    language ?? catalog, inHeading)));
            }
        }

        // In content order: a sequence lists its own strings only, so a sequence inside it would
        // otherwise be read after the strings that follow it.
        return [.. result.OrderBy(r => r.Read.Page).ThenBy(r => r.Order).Select(r => r.Read)];
    }

    // The title's words hold a Z, and the number stands alone only in a label.
    private static bool IsLabel(Read read) => !read.InHeading && (read.Text.Contains('Z') || read.Text.Trim() == "1");

    // The reference prints no suffix, so the captioned table's own "Zabel 1." is not one.
    private static bool IsCaptionLabel(Read read) => !read.InHeading && read.Text.Trim() is "Zabel 1" or "1";

    private static bool IsAround(Read read) =>
        !read.InHeading && (read.Text.Contains("see", StringComparison.Ordinal) || read.Text.Contains("end", StringComparison.Ordinal));

    private static string Streams(Pdf pdf) =>
        string.Join('\n', Enumerable.Range(0, pdf.Reader.PageCount).Select(pdf.Page));

    // ── The grid ────────────────────────────────────────────────────────────────────────────

    public static TheoryData<string, string, string, string> Cells()
    {
        var data = new TheoryData<string, string, string, string>();
        foreach (var claim in TaggedClaimsHere)
        {
            foreach (var place in Places)
                foreach (var languages in Cases.Keys)
                    data.Add(claim, place, "one line", languages);

            foreach (var place in new[] { "paragraph", "item", "cell" })
                foreach (var shape in new[] { "wraps", "two pages", "actual text", "cut word", "joined link", "number only" })
                    foreach (var languages in new[] { "heading differs from the document", "heading differs from round" })
                        data.Add(claim, place, shape, languages);

            foreach (var place in Places)
                foreach (var shape in new[] { "caption word", "caption number" })
                    data.Add(claim, place, shape, "round differs from the document");

            foreach (var place in new[] { "paragraph", "note block", "anchored block" })
                data.Add(claim, place, "justified", "heading differs from round");

            foreach (var place in new[] { "paragraph", "cell" })
                data.Add(claim, place, "linked space", "heading differs from round");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void Iso14289_1_7_2_ALabelWithATitleIsReadInTheTitlesLanguage(
        string claim, string place, string shape, string name)
    {
        var languages = Cases[name];
        using var pdf = new Pdf(Build(claim, languages, place, shape));
        var read = ReadText(pdf);

        // The captions of this grid set no Language.
        var holder = (place == "caption" ? null : languages.Round?.Trim()) ?? languages.Document;
        // A counter's word is in the document's language; a label of numbers alone has none.
        var title = shape switch
        {
            "number only" or "caption number" => null,
            "caption word" => languages.Document,
            _ => languages.Title,
        };
        var expected = title is null || string.Equals(title, holder, StringComparison.OrdinalIgnoreCase) ? holder : title;

        var label = read.Where(shape is "caption word" or "caption number" ? IsCaptionLabel : IsLabel).ToList();
        Assert.NotEmpty(label);
        Assert.All(label, r => Assert.Equal(expected, r.Language));
        var around = read.Where(IsAround).ToList();
        Assert.NotEmpty(around);
        Assert.All(around, r => Assert.Equal(holder, r.Language));

        var streams = Streams(pdf);
        if (expected == holder) Assert.DoesNotContain("/Lang", streams, StringComparison.Ordinal);
        if (shape == "two pages") Assert.True(label.Select(r => r.Page).Distinct().Count() > 1, "the label is on one page");
        if (shape is "wraps" or "justified") Assert.True(label.Select(r => (r.Page, r.Y)).Distinct().Count() > 1, "the label is on one line");
        // One sequence for the heading's own text and one or more for the label's.
        if (shape is "actual text" or "cut word") Assert.True(Regex.Count(streams, "/ActualText") >= 2, "the label has none");
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void ALanguageMovesNoText(string claim, string place, string shape, string name)
    {
        using var with = new Pdf(Build(claim, Cases[name], place, shape));
        using var without = new Pdf(Build(claim, new(null, null, null, null), place, shape));

        static List<(int, string, double, double)> Positions(Pdf pdf) => [.. ReadText(pdf).Select(r => (r.Page, r.Text, r.X, r.Y))];

        Assert.Equal(Positions(without), Positions(with));
        Assert.DoesNotContain("/Lang", Streams(without), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("2b")]
    [InlineData("2u")]
    public void AnUntaggedFileDeclaresNoLanguageInItsContent(string claim)
    {
        foreach (var place in Places)
        {
            using var pdf = new Pdf(Build(claim, Cases["heading differs from round"], place, "one line"));
            Assert.DoesNotContain("/Lang", Streams(pdf), StringComparison.Ordinal);
        }
    }

    // ── Where the language is written ───────────────────────────────────────────────────────

    // Under UA-1 a Link that holds only the label declares the language itself, which its /Contents
    // is then in too, and no Span is inside it; a Link joined with a caller's text keeps its
    // holder's, and the label has a Span.
    [Theory]
    [InlineData("tagged", "paragraph", "one line", true, null)]
    [InlineData("2a", "paragraph", "one line", true, null)]
    [InlineData("ua1", "paragraph", "one line", false, "fr")]
    [InlineData("ua1", "paragraph", "two pages", false, "fr")]
    [InlineData("ua1", "paragraph", "justified", false, "fr")]
    [InlineData("ua1", "paragraph", "joined link", true, "de")]
    [InlineData("ua1", "paragraph", "linked space", false, "fr")]
    [InlineData("ua1", "cell", "one line", false, "fr")]
    [InlineData("ua1", "cell", "joined link", true, "de")]
    [InlineData("ua1", "cell", "linked space", false, "fr")]
    public void TheLanguageIsOnTheLinkOrOnASpan(string claim, string place, string shape, bool span, string? link)
    {
        using var pdf = new Pdf(Build(claim, Cases["heading differs from round"], place, shape));

        if (span)
            Assert.Contains("/Span <</Lang (fr)>> BDC", Streams(pdf), StringComparison.Ordinal);
        else
            Assert.DoesNotContain("/Lang", Streams(pdf), StringComparison.Ordinal);

        var links = ReadStructure(pdf).OfType("Link").ToList();
        if (link is null)
        {
            Assert.Empty(links);
            return;
        }

        Assert.NotEmpty(links);
        Assert.All(links, l => Assert.Equal(link, TextString(l.Dict.Get(N("Lang"))!)));
    }

    // A word that goes on from the title into the caller's own link to the same heading is in two
    // languages, so no one sequence with its ActualText can stand over it. The file whose heading
    // has no language shows that the word is cut, because it has that sequence.
    [Theory]
    [MemberData(nameof(CutCells))]
    public void AWordCutOverAChangeOfLanguageGetsNoActualText(string claim, string place)
    {
        TextRun[] Runs(TextStyle plain) =>
        [
            TextRun.HeadingReference("h", plain, includeTitle: true),
            new(new string('Z', 80), Linked(plain)),
        ];
        byte[] With(string? heading) => Build(claim, new("en", null, heading, null), place, "cut word edge", Runs);

        using var same = new Pdf(With(null));
        using var other = new Pdf(With("fr"));

        Assert.Contains("/ActualText", Streams(same), StringComparison.Ordinal);
        Assert.DoesNotContain("/ActualText", Streams(other), StringComparison.Ordinal);
        Assert.Contains(ReadText(other), r => !r.InHeading && r.Language == "fr");
        Assert.Contains(ReadText(other), r => !r.InHeading && r.Language == "en");
    }

    public static TheoryData<string, string> CutCells()
    {
        var data = new TheoryData<string, string>();
        foreach (var claim in TaggedClaimsHere)
        {
            data.Add(claim, "paragraph");
            data.Add(claim, "cell");
        }

        return data;
    }

    // Two labels that touch, each in its own language: the one sequence ends where the other starts.
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void TwoTitlesSideBySideAreEachReadInTheirOwnLanguage(string claim)
    {
        using var pdf = new Pdf(Build(claim, new("en", null, "fr", "fr"), "paragraph", "two titles", plain =>
        [
            TextRun.HeadingReference("h", plain, includeTitle: true),
            TextRun.HeadingReference("g", plain, includeTitle: true),
        ]));
        var read = ReadText(pdf).Where(r => !r.InHeading).ToList();

        Assert.Contains(read, r => r.Text.Contains('Z'));
        Assert.Contains(read, r => r.Text.Contains('Y'));
        Assert.All(read.Where(r => r.Text.Contains('Z')), r => Assert.Equal("fr", r.Language));
        Assert.All(read.Where(r => r.Text.Contains('Y')), r => Assert.Equal("de", r.Language));
    }

    // A character of no width without a link stands inside one link and takes nothing from the
    // language of the labels round it, in a paragraph and in a cell alike.
    [Theory]
    [InlineData("paragraph")]
    [InlineData("cell")]
    public void UnlinkedTextOfNoWidthLeavesTheLinkInTheTitlesLanguage(string place)
    {
        using var pdf = new Pdf(Build("ua1", Cases["heading differs from the document"], place, "one line", plain =>
        [
            TextRun.HeadingReference("h", plain, includeTitle: true),
            new("\u200B", plain),
            TextRun.HeadingReference("h", plain, includeTitle: true),
        ]));

        var link = Assert.Single(ReadStructure(pdf).OfType("Link"));
        Assert.Equal("fr", TextString(link.Dict.Get(N("Lang"))!));
    }

    // With no Document.Language, a paragraph that holds only a titled reference has its text
    // declared when the heading has a language, and the report does not name it.
    [Theory]
    [InlineData("fr", false)]
    [InlineData(null, true)]
    // No tag, so nothing is declared and the label is counted; a tag with spaces round it is one.
    [InlineData("en-1", true)]
    [InlineData(" fr ", false)]
    public void TheMissingLanguageReportDoesNotNameADeclaredTitle(string? heading, bool named)
    {
        using var doc = new VellumPdf.Layout.Document { Conformance = PdfConformance.PdfUA1 };
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Info.Title = "Referenced titles";
        var plain = new TextStyle { FontRef = doc.UseTrueTypeFont(ConformanceAuditG1Support.DejaVuBytes), FontSize = 11 };
        doc.Add(new Paragraph([TextRun.HeadingReference("h", plain, includeTitle: true)]));
        doc.Add(new Heading([new TextRun("Zed", plain)]) { Level = 0, Anchor = "h", Language = heading });
        Save(doc);

        var report = Assert.Single(doc.Diagnostics, d => d.Code == VellumPdf.Layout.LayoutDiagnosticCode.MissingDocumentLanguage);
        Assert.Equal(named, report.Message.Contains("the Paragraph at position 0", StringComparison.Ordinal));
    }

    public static TheoryData<string> TaggedClaimData()
    {
        var data = new TheoryData<string>();
        foreach (var claim in TaggedClaimsHere)
            data.Add(claim);
        return data;
    }

    // ── veraPDF ─────────────────────────────────────────────────────────────────────────────

    // With no document Language the text is in a language only where an element or a sequence says
    // so. The control has the same words as the caller's own link, which declares none. Other rules
    // fail in both files, so only these two are compared: 7.2-34 for the shown text and 7.2-24 for
    // the annotation's /Contents.
    [Fact]
    public void VeraPdf_findsTheLanguageOfAReferencedTitle()
    {
        var languages = new Languages(null, null, "fr", "fr");
        var reference = Build("ua1", languages, "paragraph", "one line",
            plain => [TextRun.HeadingReference("h", plain, includeTitle: true)]);
        var control = Build("ua1", languages, "paragraph", "one line",
            plain => [new("1 Zed", Linked(plain))]);

        var failed = VeraPdfFailures("ua1", reference);
        var controlFailed = VeraPdfFailures("ua1", control);

        Assert.Contains("7.2-34", controlFailed);
        Assert.Contains("7.2-24", controlFailed);
        Assert.DoesNotContain("7.2-34", failed);
        Assert.DoesNotContain("7.2-24", failed);
    }

    public static TheoryData<string, string> GuardCells()
    {
        var data = new TheoryData<string, string>();
        foreach (var claim in new[] { "2a", "ua1" })
            foreach (var place in Places)
                data.Add(claim, place);
        return data;
    }

    [Theory]
    [MemberData(nameof(GuardCells))]
    public void VeraPdf_acceptsAReferencedTitleInEveryPlace(string claim, string place) =>
        Assert.Empty(VeraPdfFailures(claim, Build(claim, Cases["heading differs from round"], place, "one line")));
}
