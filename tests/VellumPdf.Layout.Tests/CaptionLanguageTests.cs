// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The language of a caption (#813): <c>/Lang</c> on the <c>P</c> inside <c>Caption</c> (ISO 32000-1,
/// 14.9.2.3), the counter's word in the document's language inside it (ISO 14289-1, 7.2), and the
/// refusal of a value that is not a language tag (ISO 32000-2:2020, 14.9.2.2).
/// </summary>
public sealed class CaptionLanguageTests : IDisposable
{
    // Not CreateTempSubdirectory: on Linux it makes the folder with mode 0700, and veraPDF runs in a
    // container as another user.
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"vellumcaplang_{Guid.NewGuid():N}");

    public CaptionLanguageTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    private const string EnglishSpan = "/Span <</Lang (en-US)>> BDC";

    private static Caption Dutch(string text = "Afstanden", string? language = "nl-NL") =>
        new(text, Courier10) { Language = language };

    // Every structure element as its type, followed by ":tag" when it has a /Lang, sorted.
    private static List<string> Elements(byte[] pdf)
    {
        var found = new List<string>();
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(pdf), @"\d+ 0 obj\n(?<body>.*?)\nendobj", RegexOptions.Singleline))
        {
            var body = m.Groups["body"].Value;
            if (!Regex.IsMatch(body, @"/Type /StructElem\b")) continue;
            var type = Regex.Match(body, @"/S /(\w+)").Groups[1].Value;
            var lang = Regex.Match(body, @"/Lang \((?<v>[^)]*)\)");
            found.Add(lang.Success ? type + ":" + Decode(Encoding.Latin1.GetBytes(lang.Groups["v"].Value)) : type);
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static string Decode(byte[] bytes) =>
        bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2) : Encoding.Latin1.GetString(bytes);

    private static List<string> WithLanguage(byte[] pdf) => [.. Elements(pdf).Where(e => e.Contains(':', StringComparison.Ordinal))];

    private static byte[] Build(Action<Document> add, string? documentLanguage = "en-US", CaptionCounter? tables = null)
    {
        using var doc = Doc();
        doc.Language = documentLanguage;
        if (tables is not null)
            doc.CaptionNumbering = new CaptionNumbering { Tables = tables };
        add(doc);
        return Save(doc);
    }

    private static string Content(byte[] pdf) => string.Concat(PageContents(pdf));

    private static int Count(string content, string part) => Regex.Matches(content, Regex.Escape(part)).Count;

    // ── Where /Lang is written ───────────────────────────────────────────────

    [Theory]
    [InlineData(CaptionPlacement.Before)]
    [InlineData(CaptionPlacement.After)]
    public void ATablesCaption_hasTheLanguageOnItsParagraph_andNothingElseHas(CaptionPlacement placement)
    {
        var pdf = Build(d => d.Add(Table(2, Dutch(), placement)));

        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
        Assert.Contains("Caption(P)", Tree(pdf), StringComparison.Ordinal);
        Assert.DoesNotContain("/Span", Content(pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void AListsCaption_hasTheLanguageOnItsParagraph()
    {
        var pdf = Build(d => d.Add(List(2, Dutch())));

        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
    }

    [Fact]
    public void AnImagesCaption_hasTheLanguageOnItsParagraph_andTheFigureHasNone()
    {
        var pdf = Build(d => d.Add(Image(10, 10, Dutch(), width: 40)));

        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
        Assert.Contains("Figure", Elements(pdf));
    }

    [Theory]
    [InlineData(CaptionPlacement.Before)]
    [InlineData(CaptionPlacement.After)]
    public void ATableOverPages_hasOneCaptionWithOneLanguage(CaptionPlacement placement)
    {
        var pdf = Build(d => d.Add(Table(40, Dutch(), placement)));

        Assert.True(PageContents(pdf).Count > 1);
        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NoLanguage_writesNone_alsoInACountedCaption(string? language)
    {
        var pdf = Build(d => d.Add(Table(2, Dutch(language: language))), tables: new CaptionCounter { Label = "Table" });
        var unset = Build(d => d.Add(Table(2, new Caption("Afstanden", Courier10))), tables: new CaptionCounter { Label = "Table" });

        Assert.Empty(WithLanguage(pdf));
        Assert.Equal(PageContents(unset), PageContents(pdf));
    }

    [Fact]
    public void AnUntaggedDocument_writesNoLanguageForTheCaption()
    {
        using var doc = Doc(tagged: false);
        doc.Language = null;
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        doc.Add(Table(2, Dutch()));

        var pdf = Save(doc);

        Assert.DoesNotContain("/Lang", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
        Assert.DoesNotContain("/Span", Content(pdf), StringComparison.Ordinal);
    }

    // ── The counter's word ───────────────────────────────────────────────────

    [Fact]
    public void TheCountersWord_isInASpanOfTheDocumentsLanguage_insideTheCaptionsParagraph()
    {
        var content = Content(Build(d => d.Add(Table(1, Dutch())), tables: new CaptionCounter { Label = "Table" }));

        Assert.Equal(1, Count(content, "/Span <<"));
        var paragraph = content.IndexOf("/P <<", StringComparison.Ordinal);
        var span = content.IndexOf(EnglishSpan, StringComparison.Ordinal);
        Assert.True(paragraph >= 0 && paragraph < span, content);
        var end = content.IndexOf("EMC", span, StringComparison.Ordinal);
        Assert.Equal("Table 1", string.Concat(Shown(content[span..end])).TrimEnd());
        Assert.Equal("Afstanden", string.Concat(Shown(content[end..content.IndexOf("R01", StringComparison.Ordinal)])).Trim());
    }

    [Theory]
    [InlineData("", "nl-NL", "en-US")] // a number with no word
    [InlineData("Table", "en-US", "en-US")]
    [InlineData("Table", "EN-us", "en-US")] // tags are compared without case
    [InlineData("Table", "nl-NL", null)] // the word's language is unknown
    public void NoSpanIsWritten(string label, string captionLanguage, string? documentLanguage)
    {
        var content = Content(Build(
            d => d.Add(Table(1, Dutch(language: captionLanguage))), documentLanguage, new CaptionCounter { Label = label }));

        Assert.DoesNotContain("/Span", content, StringComparison.Ordinal);
    }

    // ── References ───────────────────────────────────────────────────────────

    private static byte[] Referencing(string? captionLanguage, string? paragraphLanguage) => Build(
        d =>
        {
            d.Add(Table(1, Dutch(language: captionLanguage), anchor: "t"));
            d.Add(new Paragraph([new TextRun("<", Courier10), TextRun.CaptionReference("t", Courier10)])
            {
                Language = paragraphLanguage,
            });
        },
        tables: new CaptionCounter { Label = "Table" });

    // The reference prints the counter's word, which is the document's, so the caption's language
    // does not reach it. The label declares the word's language only where the paragraph round it has
    // another one (#957): on a Span here, where no PDF/UA-1 claim is made.
    [Theory]
    [InlineData(null, null, 0, "")]
    [InlineData("nl-NL", null, 1, "P:nl-NL")] // the caption's own number
    [InlineData(null, "nl-NL", 1, "P:nl-NL")] // the reference
    [InlineData("nl-NL", "nl-NL", 2, "P:nl-NL,P:nl-NL")]
    public void ACaptionReference_doesNotTakeTheCaptionsLanguage(
        string? captionLanguage, string? paragraphLanguage, int spans, string languages)
    {
        var pdf = Referencing(captionLanguage, paragraphLanguage);

        Assert.Equal(spans, Count(Content(pdf), EnglishSpan));
        Assert.Equal(spans, Count(Content(pdf), "/Span <<"));
        Assert.Equal(languages, string.Join(",", WithLanguage(pdf)));
    }

    [Fact]
    public void ACaptionReferenceInsideACaptionWithALanguage_declaresTheWordsLanguage()
    {
        var pdf = Build(
            d =>
            {
                d.Add(Table(1, new Caption("first", Courier10), anchor: "t"));
                d.Add(Table(1, new Caption([new TextRun("zie ", Courier10), TextRun.CaptionReference("t", Courier10)])
                {
                    Language = "nl-NL",
                    Numbered = false,
                }));
            },
            tables: new CaptionCounter { Label = "Table" });

        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
        Assert.Equal(1, Count(Content(pdf), EnglishSpan));
        Assert.Equal(1, Count(Content(pdf), "/Span <<"));
    }

    // Under PDF/UA-1 the reference's label declares its language on a Link instead of a Span.
    [Theory]
    [InlineData(null, null, 0, "")]
    [InlineData("nl-NL", null, 1, "P:nl-NL")] // the caption's own number
    [InlineData(null, "nl-NL", 0, "Link:en-US,P:nl-NL")] // the reference
    [InlineData("nl-NL", "nl-NL", 1, "Link:en-US,P:nl-NL,P:nl-NL")]
    public void UnderPdfUa1_aCaptionReferenceDeclaresTheWordsLanguageOnItsLink(
        string? captionLanguage, string? paragraphLanguage, int spans, string languages)
    {
        using var doc = Ua1();
        var style = MonoStyle(doc);
        doc.Add(Ua1Table(style, new Caption("Afstanden", style) { Language = captionLanguage }, anchor: "t"));
        doc.Add(new Paragraph([new TextRun("<", style), TextRun.CaptionReference("t", style)])
        {
            Language = paragraphLanguage,
        });

        var pdf = Save(doc);

        Assert.Equal(spans, Count(Content(pdf), EnglishSpan));
        Assert.Equal(spans, Count(Content(pdf), "/Span <<"));
        Assert.Equal(languages, string.Join(",", WithLanguage(pdf)));
    }

    // The number's Span has to end before the Link of the caption's own text starts.
    [Fact]
    public void UnderPdfUa1_aNumberedCaptionWithALink_closesTheNumbersSpanBeforeTheLink()
    {
        using var doc = Ua1();
        var style = MonoStyle(doc);
        var link = new TextStyle { FontRef = style.FontRef, FontSize = 10, LinkUri = "https://example.com/a" };
        var caption = new Caption([new TextRun("zie ", style), new TextRun("hier", link)]) { Language = "nl-NL" };
        doc.Add(Ua1Table(style, caption));

        var pdf = Save(doc);
        var content = Content(pdf);

        Assert.Equal(1, Count(content, "/Span <<"));
        var span = content.IndexOf(EnglishSpan, StringComparison.Ordinal);
        Assert.True(span >= 0, content);
        var end = content.IndexOf("EMC", span, StringComparison.Ordinal);
        var linked = content.IndexOf("/Link <<", span, StringComparison.Ordinal);
        Assert.True(end >= 0 && end < linked, content);
        // A new Link takes the language of the element that holds it.
        Assert.Equal(["Link:nl-NL", "P:nl-NL"], WithLanguage(pdf));
    }

    private static Document Ua1()
    {
        var doc = new Document { Conformance = PdfConformance.PdfUA1, Language = "en-US", Tagged = true };
        doc.Info.Title = "Caption language";
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        return doc;
    }

    private static TableElement Ua1Table(TextStyle style, Caption caption, string? anchor = null)
    {
        var table = new TableElement { DefaultCellStyle = style, Caption = caption, Anchor = anchor };
        table.SetColumnWidths(200);
        table.AddRow().AddCell("R01");
        return table;
    }

    // ── A list, an image and a number that wraps ─────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACountedCaptionOfAListOrAnImage_hasTheCountersWordInASpan(bool image)
    {
        var pdf = Build(d =>
        {
            d.CaptionNumbering = new CaptionNumbering
            {
                Lists = new CaptionCounter { Label = "List" },
                Figures = new CaptionCounter { Label = "Figure" },
            };
            if (image) d.Add(Image(10, 10, Dutch(), width: 40));
            else d.Add(List(2, Dutch()));
        });

        Assert.Equal(1, Count(Content(pdf), EnglishSpan));
        Assert.Equal(1, Count(Content(pdf), "/Span <<"));
        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
    }

    // Every line of a number that takes more than one is in the document's language.
    [Fact]
    public void ANumberThatWraps_isWhollyInTheDocumentsLanguage()
    {
        const string label = "Table of the measured distances between the larger towns of the north";
        var content = Content(Build(d => d.Add(Table(1, Dutch())), tables: new CaptionCounter { Label = label }));

        var inSpans = Regex.Matches(content, Regex.Escape(EnglishSpan) + "(?<in>.*?)EMC", RegexOptions.Singleline)
            .SelectMany(m => Shown(m.Groups["in"].Value))
            .ToList();

        Assert.True(inSpans.Count > 1, content);
        Assert.Equal((label + " 1").Replace(" ", "", StringComparison.Ordinal),
            string.Concat(inSpans).Replace(" ", "", StringComparison.Ordinal));
        Assert.Equal(Count(content, EnglishSpan), Count(content, "/Span <<"));
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("en_US")]
    [InlineData("en-")]
    [InlineData("en-1")]
    [InlineData("e")]
    [InlineData("not a tag")]
    public void AValueThatIsNotATag_isRefused(string language)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Caption("c") { Language = language });

        Assert.Equal("Language", ex.ParamName);
        Assert.Equal(
            $"Caption.Language \"{language}\" is not a well-formed language tag (RFC 5646, section 2.1: BCP 47, " +
            "which ISO 32000-2:2020, 14.9.2.2 names). Write a tag such as \"en\", \"nl-NL\" or \"zh-Hant-TW\", " +
            "or leave Language null. (Parameter 'Language')",
            ex.Message);
    }

    [Theory]
    [InlineData("nl")]
    [InlineData("nl-NL")]
    [InlineData(" nl-NL ")]
    [InlineData("x-private")]
    public void AWellFormedTag_isKeptAsGiven(string language) =>
        Assert.Equal(language, new Caption("c") { Language = language }.Language);

    // ── veraPDF ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void ACountedCaptionWithItsOwnLanguage_passesVeraPdf(PdfConformance claim, string flavour)
    {
        using var doc = new Document { Conformance = claim, Language = "en-US", Tagged = true };
        doc.Info.Title = "Caption language";
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        var style = MonoStyle(doc);
        var table = new TableElement { DefaultCellStyle = style, Caption = new Caption("Afstanden", style) { Language = "nl-NL" } };
        table.SetColumnWidths(200);
        table.AddRow().AddCell("R01");
        doc.Add(table);
        var path = Path.Combine(_dir, flavour + ".pdf");
        File.WriteAllBytes(path, Save(doc));
        Assert.Contains(EnglishSpan, Content(File.ReadAllBytes(path)), StringComparison.Ordinal);

        ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);

        Assert.False(timedOut, "veraPDF timed out");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");
        Assert.Empty(FontReportSupport.FailedRules(report));
        Assert.True(report.Contains("isCompliant=\"true\"", StringComparison.Ordinal), report);
    }
}
