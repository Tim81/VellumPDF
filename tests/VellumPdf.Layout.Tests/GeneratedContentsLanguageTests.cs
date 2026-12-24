// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The language of a generated line (#814): a table of contents line takes its heading's
/// <c>Language</c>, and an index line takes <see cref="IndexEntry.Language"/>, as <c>/Lang</c> on the
/// line's <c>P</c> (ISO 32000-1, 14.9.2.3; ISO 14289-1, 7.2).
/// </summary>
public sealed class GeneratedContentsLanguageTests
{
    private sealed record Element(string Type, string? Language, string Body);

    private static List<Element> Elements(byte[] pdf)
    {
        var found = new List<Element>();
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(pdf), @"\d+ 0 obj\n(?<body>.*?)\nendobj", RegexOptions.Singleline))
        {
            var body = m.Groups["body"].Value;
            if (!Regex.IsMatch(body, @"/Type /StructElem\b")) continue;
            var type = Regex.Match(body, @"/S /(\w+)").Groups[1].Value;
            var lang = Regex.Match(body, @"/Lang \((?<v>[^)]*)\)");
            found.Add(new Element(
                type, lang.Success ? Decode(Encoding.Latin1.GetBytes(lang.Groups["v"].Value)) : null, body));
        }

        return found;
    }

    private static string Decode(byte[] bytes) =>
        bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2) : Encoding.Latin1.GetString(bytes);

    private static List<string> WithLanguage(byte[] pdf) =>
        [.. Elements(pdf).Where(e => e.Language is not null).Select(e => e.Type + ":" + e.Language).Order(StringComparer.Ordinal)];

    // The text of the first page's marked-content sequence that the one P with a /Lang names.
    private static string LineWithLanguage(byte[] pdf)
    {
        var line = Assert.Single(Elements(pdf), e => e.Type == "P" && e.Language is not null);
        var mcid = Regex.Match(line.Body, @"/K (\d+)(?!\d| 0 R)").Groups[1].Value;
        var sequence = Regex.Match(
            PreformattedSupport.PageContents(pdf)[0], @"/P <</MCID " + mcid + @">> BDC(?<in>.*?)EMC", RegexOptions.Singleline);
        Assert.True(sequence.Success, $"no P sequence {mcid} on the first page");
        return string.Concat(Shown(sequence.Groups["in"].Value));
    }

    // A contents list on the first page, then an English heading and a second one on the next.
    private static Document Contents(string? language, string? bookmarkTitle = null)
    {
        var doc = Page();
        doc.Tagged = true;
        doc.Language = "en-US";
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(new Heading("Safety", Helv(16)));
        doc.Add(new Heading("Veiligheid", Helv(16)) { Language = language, BookmarkTitle = bookmarkTitle });
        return doc;
    }

    // ── The table of contents ────────────────────────────────────────────────

    // The language covers the title and the page label. A BookmarkTitle is printed in place of the
    // text and is declared in the heading's language too.
    [Theory]
    [InlineData(null, "Veiligheid 2")]
    [InlineData("Kort", "Kort 2")]
    public void AContentsLine_hasItsHeadingsLanguage_andNoOtherLineHas(string? bookmarkTitle, string printed)
    {
        using var doc = Contents("nl-NL", bookmarkTitle);

        var pdf = Save(doc);

        Assert.Equal(["H1:nl-NL", "P:nl-NL"], WithLanguage(pdf));
        var line = LineWithLanguage(pdf);
        Assert.Equal(printed, line.Trim());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AHeadingWithNoLanguage_givesItsLineNone(string? language)
    {
        using var doc = Contents(language);

        Assert.Empty(WithLanguage(Save(doc)));
    }

    [Fact]
    public void AnUntaggedDocument_writesNoLanguageForTheLine()
    {
        using var doc = Contents("nl-NL");
        doc.Tagged = false;
        doc.Language = null;

        Assert.DoesNotContain("/Lang", Encoding.Latin1.GetString(Save(doc)), StringComparison.Ordinal);
    }

    // The heading reports the value once; the line writes it as given too.
    [Fact]
    public void ALanguageThatIsNotATag_isWrittenOnTheLine_andReportedOnceForTheHeading()
    {
        using var doc = Page();
        doc.Conformance = PdfConformance.PdfA2a;
        doc.Language = "en-US";
        doc.Tagged = true;
        var style = PreformattedSupport.MonoStyle(doc);
        doc.Add(new TableOfContents { EntryStyle = style });
        doc.Add(new Heading("Veiligheid", style) { Language = "nl_NL" });

        var pdf = Save(doc);

        Assert.Equal(["H1:nl_NL", "P:nl_NL"], WithLanguage(pdf));
        var report = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.LanguageNotATag);
        Assert.Equal(LayoutElementKind.Heading, report.ElementKind);
    }

    // ── The index ────────────────────────────────────────────────────────────

    // The index stands before its target, so its page label changes after the first measuring run
    // and the line is built again.
    private static Document Indexed(string? language)
    {
        var doc = Page();
        doc.Tagged = true;
        doc.Language = "en-US";
        doc.Add(new IndexElement { EntryStyle = Entry }
            .Add(new IndexEntry("zijde", "a1") { Language = language })
            .Add("alpha", "a1"));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("target", Helv(9)) { Anchor = "a1" });
        return doc;
    }

    [Fact]
    public void AnIndexLine_hasItsEntrysLanguage_andNoOtherLineHas()
    {
        using var doc = Indexed("nl-NL");

        var pdf = Save(doc);

        Assert.Equal(["P:nl-NL"], WithLanguage(pdf));
        var line = LineWithLanguage(pdf);
        Assert.Equal("zijde, 2", line.Trim());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEntryWithNoLanguage_givesItsLineNone(string? language)
    {
        using var doc = Indexed(language);

        Assert.Empty(WithLanguage(Save(doc)));
    }

    [Theory]
    [InlineData("en_US")]
    [InlineData("en-")]
    [InlineData("en-1")]
    [InlineData("e")]
    [InlineData("not a tag")]
    public void AnEntrysLanguageThatIsNotATag_isRefused(string language)
    {
        var ex = Assert.Throws<ArgumentException>(() => new IndexEntry("term", "a1") { Language = language });

        Assert.Equal("Language", ex.ParamName);
        Assert.Equal(
            $"The Language \"{language}\" is not a well-formed language tag (RFC 5646, section 2.1: BCP 47, " +
            "which ISO 32000-2:2020, 14.9.2.2 names). Write a tag such as \"en\", \"nl-NL\" or \"zh-Hant-TW\", " +
            "or leave Language null. (Parameter 'Language')",
            ex.Message);
    }

    [Theory]
    [InlineData("nl")]
    [InlineData(" nl-NL ")]
    [InlineData("x-private")]
    public void AnEntrysWellFormedTag_isKeptAsGiven(string language) =>
        Assert.Equal(language, new IndexEntry("term", "a1") { Language = language }.Language);

    // ── veraPDF ──────────────────────────────────────────────────────────────

    [Fact]
    public void LinesWithTheirOwnLanguage_passVeraPdf2a()
    {
        using var doc = Page();
        doc.Conformance = PdfConformance.PdfA2a;
        doc.Language = "en-US";
        doc.Tagged = true;
        var style = PreformattedSupport.MonoStyle(doc);
        doc.Add(new TableOfContents { EntryStyle = style });
        doc.Add(new Heading("Veiligheid", style) { Language = "nl-NL", Anchor = "a1" });
        doc.Add(new IndexElement { EntryStyle = style }.Add(new IndexEntry("zijde", "a1") { Language = "nl-NL" }));

        var pdf = Save(doc);

        Assert.Equal(["H1:nl-NL", "P:nl-NL", "P:nl-NL"], WithLanguage(pdf));
        Assert.Empty(FontReportSupport.FailedRules(FontReportSupport.VeraPdf("2a", pdf)));
    }
}
