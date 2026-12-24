// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.ClaimReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The report of a <c>Language</c> that is not a language identifier under PDF/A-2a and PDF/UA-1
/// (#749). ISO 32000-1:2008, 14.9.2.2: "A language identifier shall either be the empty text string,
/// to indicate that the language is unknown, or a Language-Tag as defined in RFC 3066". RFC 3066,
/// section 2.1, with ALPHA and DIGIT as RFC 2234 has them:
/// <code>
/// Language-Tag   = Primary-subtag *( "-" Subtag )
/// Primary-subtag = 1*8ALPHA
/// Subtag         = 1*8(ALPHA / DIGIT)
/// </code>
/// Tags are case-insensitive. <see cref="Grid"/> is the acceptance table: each row is one value, the
/// production it exercises, and whether it is a Language-Tag, written from those three lines and not
/// read off the code under test.
/// </summary>
public sealed class LanguageTagGridTests
{
    private const string Primary = "Primary-subtag = 1*8ALPHA";
    private const string Sub = "Subtag = 1*8(ALPHA / DIGIT)";
    private const string Tag = "Language-Tag = Primary-subtag *( \"-\" Subtag )";

    // Whether the save writes the value as /Lang: it trims it, and writes nothing for what is left empty.
    public enum Written { Tag, NotATag, Nothing }

    public sealed record Row(string Value, Written Outcome, string Production)
    {
        public override string ToString() => $"{Value.Replace("\n", "\\n")} ({Production})";
    }

    public static readonly Row[] Grid =
    [
        // Well-formed.
        new("en", Written.Tag, Primary + ", two letters"),
        new("e", Written.Tag, Primary + ", the lower bound of 1"),
        new("abcdefgh", Written.Tag, Primary + ", the upper bound of 8"),
        new("EN", Written.Tag, "ALPHA in upper case; tags are case-insensitive"),
        new("eN-uS", Written.Tag, "ALPHA in mixed case"),
        new("nl-NL", Written.Tag, Tag + ", one Subtag of letters"),
        new("en-1", Written.Tag, Sub + ", one digit"),
        new("en-12345678", Written.Tag, Sub + ", eight digits, the upper bound"),
        new("en-abcdefgh", Written.Tag, Sub + ", eight letters, the upper bound"),
        new("en-a1b2c3d4", Written.Tag, Sub + ", letters and digits mixed"),
        new("x-private", Written.Tag, Tag + ", the private-use form with Primary-subtag x"),
        new("i-klingon", Written.Tag, Tag + ", the registered-tag form with Primary-subtag i"),
        new("zh-Hant-TW-x-a", Written.Tag, Tag + ", four Subtags"),
        new("de-DE-1996", Written.Tag, Tag + ", a Subtag of digits after a Subtag of letters"),
        new("a-b-c-d-e-f-g-h-i-j", Written.Tag, Tag + ", ten one-character subtags"),
        new("en-US-x-twain", Written.Tag, Tag + ", a repeated Subtag production"),
        new(" nl-NL ", Written.Tag, "the writer trims; what is written is nl-NL"),
        new("\tfr\n", Written.Tag, "the writer trims every white-space character"),
        // Empty: 14.9.2.2 allows the empty string, and the writer writes nothing for it.
        new("", Written.Nothing, "14.9.2.2: the empty text string, language unknown"),
        new(" ", Written.Nothing, "white space only, trimmed to the empty string"),
        new(" ", Written.Nothing, "an em space only, trimmed to the empty string"),
        // Not a Language-Tag.
        new("abcdefghi", Written.NotATag, Primary + ", nine letters, one past the bound"),
        new("en-abcdefghi", Written.NotATag, Sub + ", nine letters, one past the bound"),
        new("en-123456789", Written.NotATag, Sub + ", nine digits, one past the bound"),
        new("1en", Written.NotATag, Primary + ", a digit first"),
        new("e1", Written.NotATag, Primary + ", a digit inside"),
        new("12", Written.NotATag, Primary + ", digits only"),
        new("en-", Written.NotATag, Tag + ", a trailing hyphen leaves an empty Subtag"),
        new("-en", Written.NotATag, Tag + ", a leading hyphen leaves an empty Primary-subtag"),
        new("en--US", Written.NotATag, Tag + ", a double hyphen leaves an empty Subtag"),
        new("-", Written.NotATag, Tag + ", a hyphen alone"),
        new("en-US-", Written.NotATag, Tag + ", a trailing hyphen after two subtags"),
        new("en US", Written.NotATag, "a space is not ALPHA, DIGIT or a hyphen"),
        new("not a tag", Written.NotATag, "spaces between words"),
        new("not a tag!", Written.NotATag, "spaces and a punctuation mark"),
        new("en_US", Written.NotATag, "an underscore is not a hyphen"),
        new("en.US", Written.NotATag, "a full stop is not a hyphen"),
        new("en\nUS", Written.NotATag, "a line feed inside the value, which the trim leaves"),
        new("é", Written.NotATag, "ALPHA is ASCII: e with an acute accent in the Primary-subtag"),
        new("en-é", Written.NotATag, "ALPHA is ASCII: e with an acute accent in a Subtag"),
        new("en-ÜS", Written.NotATag, "ALPHA is ASCII: U with a diaeresis"),
        new("日本語", Written.NotATag, "ALPHA is ASCII: three CJK characters"),
        new("en–US", Written.NotATag, "an en dash is not a hyphen"),
        new("١٢", Written.NotATag, "DIGIT is ASCII: Arabic-Indic digits"),
        new("en-１", Written.NotATag, "DIGIT is ASCII: a fullwidth digit one"),
        new("én", Written.NotATag, "a combining accent is not ALPHA"),
    ];

    public static TheoryData<PdfConformance> Claims => new() { PdfConformance.PdfUA1, PdfConformance.PdfA2a };

    // RFC 3066's productions as a regular expression over the trimmed value, written separately from
    // LanguageTags and from the Grid column; the pattern veraPDF's rule 7.2-29 applies is the same one.
    private static readonly Regex Rfc3066 = new(
        "^[A-Za-z]{1,8}(-[A-Za-z0-9]{1,8})*$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static bool IsLanguageReport(LayoutDiagnostic d) => d.Code == LayoutDiagnosticCode.LanguageNotATag;

    private static Document Build(PdfConformance claim, string? documentLanguage, Action<Document, TextStyle>? add = null, bool strict = false)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.Info.Title = "Language grid";
        doc.Language = documentLanguage;
        doc.StrictDiagnostics = strict;
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 };
        if (add is null) doc.Add(new Paragraph("text", style) { Language = "en" });
        else add(doc, style);
        return doc;
    }

    // One test runs the whole grid, for both claims that read a Language, as the document's language
    // and as that of a paragraph, and for the claims that do not.
    [Fact]
    public void Grid_isReportedExactlyWhereTheValueIsNotALanguageTag_underBothClaims_andAtEveryElement()
    {
        Assert.True(Grid.Length >= 30);
        var failures = new List<string>();
        foreach (var row in Grid)
        {
            // The table's own column agrees with the grammar written out as a pattern.
            var written = row.Value.Trim();
            var expected = row.Outcome switch
            {
                Written.Tag => true,
                Written.NotATag => false,
                _ => true, // nothing written, nothing to report
            };
            if (row.Outcome != Written.Nothing && Rfc3066.IsMatch(written) != expected)
                failures.Add($"{row}: the table says {row.Outcome}, the pattern says {Rfc3066.IsMatch(written)}");
            if (row.Outcome == Written.Nothing && written.Length != 0)
                failures.Add($"{row}: a Nothing row is not empty after the trim");

            foreach (var claim in new[] { PdfConformance.PdfUA1, PdfConformance.PdfA2a })
            {
                var clause = claim == PdfConformance.PdfUA1 ? "ISO 14289-1:2014, 7.2" : "ISO 19005-2:2011, 6.7.4";

                // As the document's language.
                var doc = Build(claim, row.Value);
                var bytes = Save(doc);
                var reports = doc.Diagnostics.Where(IsLanguageReport).ToList();
                if (reports.Count != (expected ? 0 : 1)) failures.Add($"{row} {claim} document: {reports.Count} reports");
                else if (!expected)
                {
                    var item = reports[0];
                    if (item.Clause != clause || item.ElementKind != LayoutElementKind.Document || item.ElementIndex is not null
                        || item.Severity != LayoutDiagnosticSeverity.Error)
                        failures.Add($"{row} {claim} document: wrong item {item}");
                }

                // What the file holds agrees with the outcome column: a trimmed tag is the /Lang, and a
                // value that trims to nothing writes none (the paragraph writes "en", so look for the
                // catalog's by the value itself).
                var latin1 = System.Text.Encoding.Latin1.GetString(bytes);
                if (row.Outcome == Written.Nothing && Regex.Matches(latin1, @"/Lang\s*[(<]").Count != 1)
                    failures.Add($"{row} {claim}: the paragraph's /Lang should be the file's only one");

                // As the language of each element that has one, with a valid document language.
                foreach (var (kind, index, add) in ElementHosts(row.Value))
                {
                    var host = Build(claim, "en", add);
                    Save(host);
                    var found = host.Diagnostics.Where(IsLanguageReport).ToList();
                    if (found.Count != (expected ? 0 : 1)) failures.Add($"{row} {claim} {kind}: {found.Count} reports");
                    else if (!expected && (found[0].ElementKind != kind || found[0].ElementIndex != index || found[0].Clause != clause))
                        failures.Add($"{row} {claim} {kind}: wrong item {found[0]}");
                }
            }

            // The claims that do not read a Language report nothing, whatever it holds.
            foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u })
            {
                var doc = Build(claim, row.Value, strict: true);
                Save(doc);
                if (doc.Diagnostics.Any(IsLanguageReport)) failures.Add($"{row} {claim}: reported");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    // Every member of Layout that holds a Language: a paragraph, a heading, a list item and a child item,
    // a table cell, a note block's paragraph and an anchored block's paragraph.
    // Preformatted.Language is not one of them: it refuses a bad value where it is set (#759).
    private static IEnumerable<(LayoutElementKind Kind, int Index, Action<Document, TextStyle> Add)> ElementHosts(string language)
    {
        yield return (LayoutElementKind.Paragraph, 0, (d, s) => d.Add(new Paragraph("p", s) { Language = language }));
        yield return (LayoutElementKind.Heading, 0, (d, s) => d.Add(new Heading("h", s) { Language = language }));
        yield return (LayoutElementKind.List, 0, (d, s) =>
            d.Add(new ListElement(ListStyle.Unordered, [new ListItem("i", s) { Language = language }]) { DefaultStyle = s }));
        yield return (LayoutElementKind.List, 0, (d, s) =>
        {
            var item = new ListItem("i", s);
            item.AddChild(new ListItem("child", s) { Language = language });
            d.Add(new ListElement(ListStyle.Unordered, [item]) { DefaultStyle = s });
        }
        );
        yield return (LayoutElementKind.Table, 0, (d, s) =>
        {
            var table = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100);
            table.AddRow().AddCell(new Cell("c") { Language = language });
            d.Add(table);
        }
        );
        yield return (LayoutElementKind.NoteBlock, 0, (d, s) => d.Add(new NoteBlock().Add(new Paragraph("n", s) { Language = language })));
        yield return (LayoutElementKind.AnchoredBlock, 0, (d, s) => d.Add(new AnchoredBlock(100).Add(new Paragraph("a", s) { Language = language })));
    }

    [Theory]
    [MemberData(nameof(Claims))]
    public void Strict_refusesABadLanguageBeforeAnyLayout_andANoteAboutTheValueIsInTheMessage(PdfConformance claim)
    {
        var doc = Build(claim, "not a tag", strict: true);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.LanguageNotATag), ex.Message);
        Assert.Contains("\"not a tag\"", ex.Message);
        Assert.Contains("RFC 3066", ex.Message);
        doc.StrictDiagnostics = false;
        Save(doc);
        Assert.Equal(1, doc.Diagnostics.Count(IsLanguageReport));
    }

    [Theory]
    [MemberData(nameof(Claims))]
    public void TwoBadValuesAreTwoItems_andTheSameValueOnTwoElementsIsTwo(PdfConformance claim)
    {
        var doc = Build(claim, "en", (d, s) =>
        {
            d.Add(new Paragraph("a", s) { Language = "bad one" });
            d.Add(new Paragraph("b", s) { Language = "bad one" });
            d.Add(new Heading("c", s) { Language = "bad_two" });
        });

        Save(doc);

        var items = doc.Diagnostics.Where(IsLanguageReport).ToList();
        Assert.Equal([(LayoutElementKind.Paragraph, 0), (LayoutElementKind.Paragraph, 1), (LayoutElementKind.Heading, 2)],
            items.Select(i => (i.ElementKind, i.ElementIndex!.Value)));
    }

    // One value in every cell of a table is one item, so it leaves room in the channel for what
    // comes after it: here the heading level, which is reported after the languages.
    [Fact]
    public void OneBadValueInEveryCellOfATable_isOneItemWithTheCount_andTheNextErrorIsListed()
    {
        const int Rows = 120, Columns = 10;
        static void Add(Document d, TextStyle s)
        {
            var table = new TableElement { DefaultCellStyle = s }.SetColumnWidths([.. Enumerable.Repeat(40.0, Columns)]);
            for (var r = 0; r < Rows; r++)
            {
                var row = table.AddRow();
                for (var c = 0; c < Columns; c++)
                    row.AddCell(new Cell("c") { Language = "en_US" });
            }

            d.Add(table);
            d.Add(new Heading("h", s) { Level = 2 });
        }

        var doc = Build(PdfConformance.PdfUA1, "en", Add);
        Save(doc);

        var language = Assert.Single(doc.Diagnostics, IsLanguageReport);
        Assert.Equal(Rows * Columns, language.Count);
        Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.DiagnosticsDropped);

        // The refusal counts further items, not occurrences.
        var message = Assert.Throws<InvalidOperationException>(
            () => Save(Build(PdfConformance.PdfUA1, "en", Add, strict: true))).Message;
        Assert.Contains("LanguageNotATag", message);
        Assert.Contains(" 1 further error item(s).", message);
    }

    // The two values differ past the point where a message cuts them.
    [Fact]
    public void TwoValuesWithOneQuoteInOneElementAreTwoItems()
    {
        var head = new string('a', 45);
        var doc = Build(PdfConformance.PdfUA1, "en", (d, s) =>
        {
            var table = new TableElement { DefaultCellStyle = s }.SetColumnWidths(100);
            foreach (var language in new[] { head + "_1", head + "_2", head + "_1" })
                table.AddRow().AddCell(new Cell("c") { Language = language });
            d.Add(table);
        });

        Save(doc);

        var items = doc.Diagnostics.Where(IsLanguageReport).ToList();
        Assert.Equal([2, 1], items.Select(i => i.Count));
        Assert.Equal(items[0].Message, items[1].Message);
    }

    // With the setting off, a value the save does not write is not reported: each probe ties the report to the bad value being in the file. The twin row below is the one case where the two differ.
    [Theory]
    [MemberData(nameof(Claims))]
    public void AValueTheSaveDoesNotWrite_isNotReported_andAValueItWrites_is(PdfConformance claim)
    {
        const string Bad = "en_bad";
        var probes = new (string Name, Action<Document, TextStyle> Add, bool Written)[]
        {
            ("paragraph", (d, s) => d.Add(new Paragraph("p", s) { Language = Bad }), true),
            ("paragraph of an artifact anchored block", (d, s) => d.Add(new AnchoredBlock(100) { IsArtifact = true }.Add(new Paragraph("p", s) { Language = Bad })), false),
            ("paragraph of a structure anchored block", (d, s) => d.Add(new AnchoredBlock(100).Add(new Paragraph("p", s) { Language = Bad })), true),
            ("child item, level 1", (d, s) => d.Add(GrandChild(s, depth: 1)), true),
            ("grandchild item, level 2, nested levels off", (d, s) => d.Add(GrandChild(s, depth: 2)), false),
            ("grandchild item, level 2, nested levels on", (d, s) => { d.DrawNestedListLevels = true; d.Add(GrandChild(s, depth: 2)); }, true),
        };
        foreach (var (name, add, written) in probes)
        {
            var doc = Build(claim, "en", add);
            var bytes = Save(doc);
            // A /Lang is a text string written as UTF-16BE after the byte order mark.
            var utf16 = System.Text.Encoding.Latin1.GetString(System.Text.Encoding.BigEndianUnicode.GetBytes(Bad));
            var inFile = System.Text.Encoding.Latin1.GetString(bytes).Contains(utf16, StringComparison.Ordinal);
            var reported = doc.Diagnostics.Any(IsLanguageReport);
            Assert.True(inFile == written, $"{name}: the file holds the value is {inFile}, expected {written}");
            Assert.True(reported == written, $"{name}: reported is {reported}, expected {written}");
        }
    }

    // The report runs before layout, which is where a list falls back to two levels, so with the
    // setting on it reads every level: a value the fallback list does not write is still reported,
    // and strict mode refuses the save.
    [Theory]
    [MemberData(nameof(Claims))]
    public void WithNestedLevelsOn_aValueBelowTheSecondLevelOfAListThatFallsBackToTwoLevels_isReportedAndNotWritten(PdfConformance claim)
    {
        const string Bad = "en_bad";
        void Add(Document d, TextStyle s)
        {
            d.DrawNestedListLevels = true;
            var top = new ListItem("0", s) { Language = "en" };
            var last = top;
            for (var i = 1; i < ClaimReportBaseCases.ChainLength; i++)
            {
                var next = new ListItem("n", s) { Language = i == 3 ? Bad : "en" };
                last.AddChild(next);
                last = next;
            }

            d.Add(new ListElement(ListStyle.Unordered, [top]) { DefaultStyle = s });
        }

        var doc = Build(claim, "en", Add);
        var bytes = Save(doc);

        var utf16 = System.Text.Encoding.Latin1.GetString(System.Text.Encoding.BigEndianUnicode.GetBytes(Bad));
        Assert.DoesNotContain(utf16, System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        Assert.Single(doc.Diagnostics, IsLanguageReport);
        var strict = Build(claim, "en", Add);
        strict.StrictDiagnostics = true;
        Assert.Contains(nameof(LayoutDiagnosticCode.LanguageNotATag), Assert.Throws<InvalidOperationException>(() => Save(strict)).Message);
    }

    // A list of one item, with a child, and under it a grandchild, whose Language is the bad value at the depth asked.
    private static ListElement GrandChild(TextStyle style, int depth)
    {
        var item = new ListItem("item", style);
        var child = new ListItem("child", style) { Language = depth == 1 ? "en_bad" : null };
        var grandchild = new ListItem("grandchild", style) { Language = depth == 2 ? "en_bad" : null };
        child.AddChild(grandchild);
        item.AddChild(child);
        return new ListElement(ListStyle.Unordered, [item]) { DefaultStyle = style };
    }

    // The cut steps back when it would land between the two halves of a surrogate pair.
    [Fact]
    public void TheQuoteNeverEndsInALoneSurrogate()
    {
        var doc = Build(PdfConformance.PdfUA1, new string('a', 39) + "\U0001F600 tail");

        Save(doc);

        var item = Assert.Single(doc.Diagnostics, IsLanguageReport);
        Assert.Contains("\"" + new string('a', 39) + "...\"", item.Message);
        Assert.DoesNotContain(item.Message, char.IsSurrogate);
    }

    [Fact]
    public void TheMessageQuotesAtMostFortyCharactersOfTheValue()
    {
        var value = new string('a', 40) + " TAIL";
        var doc = Build(PdfConformance.PdfUA1, value);

        Save(doc);

        var item = Assert.Single(doc.Diagnostics, IsLanguageReport);
        Assert.Contains("\"" + new string('a', 40) + "...\"", item.Message);
        Assert.DoesNotContain("TAIL", item.Message);
    }
}
