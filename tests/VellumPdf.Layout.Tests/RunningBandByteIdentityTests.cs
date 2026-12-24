// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #518 pins for running bands: the bytes after normalisation and the truncation report of fixed
/// documents. Each pin is a document class (tokens, truncation, zero-width glyphs, tagging, blank
/// pages) with its recorded normalised SHA-256, page count and report, so a banded document whose
/// output changes fails here. This pins those documents, not every band.
/// </summary>
public sealed class RunningBandByteIdentityTests
{
    private static readonly TextStyle Plain = new() { Font = Standard14.Helvetica, FontSize = 12 };

    private static string Words(int count) => string.Join(' ', Enumerable.Range(0, count).Select(i => $"w{i}"));

    private static Document NewDocument(bool tagged = false) => new()
    {
        PageSize = Page,
        Margins = Margins,
        Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
        DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        Tagged = tagged,
    };

    // One short paragraph per page, so the page count is exactly `pages`.
    private static void FillPages(Document doc, int pages)
    {
        for (var i = 0; i < pages; i++)
        {
            if (i > 0) doc.Add(new PageBreak());
            doc.Add(new Paragraph($"Body of page {i + 1}", Plain));
        }
    }

    private static string Run(Document doc)
    {
        using (doc)
        {
            using var ms = new MemoryStream();
            doc.Save(ms);
            var bytes = ms.ToArray();
            var cuts = string.Join(
                ';',
                doc.BandTruncations.Select(t => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{t.Band}@{t.PageNumber}:{t.DrawnCharacters}/{t.ResolvedCharacters}")));
            return $"{NormalisedSha256(bytes)} pages={PageCount(bytes)} cuts=[{cuts}]";
        }
    }

    private static Document Banded(string? header, string? footer, int pages, HorizontalAlignment alignment = HorizontalAlignment.Center, bool tagged = false, TextStyle? style = null)
    {
        var doc = NewDocument(tagged);
        if (header is not null) doc.Header = new RunningBand(header, style ?? Plain, alignment);
        if (footer is not null) doc.Footer = new RunningBand(footer, style ?? Plain, alignment);
        FillPages(doc, pages);
        return doc;
    }

    private static void Pin(string expected, string actual) =>
        Assert.True(expected == actual, $"computed {actual}");

    [Fact]
    public void Page_only() =>
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("127D7E49C5CFD986AE22534D5558D8D42C615873427DFBF2034B8EA31CE8D33B pages=12 cuts=[]", Run(Banded(null, "Page {page}", 12)));

    [Fact]
    public void Pages_only() =>
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("F57E2851E5CC3D2852584FD2BF9001801E0659AF033E40FF862626F537F45508 pages=12 cuts=[]", Run(Banded("of {pages}", null, 12)));

    [Fact]
    public void Both_tokens_header_and_footer() =>
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("32892CC540DBF2FAE0130D2AC74B7AECE87F504E2781CBA022F83F74FBCDFC87 pages=12 cuts=[]", Run(Banded("{page}/{pages} header", "Page {page} of {pages}", 12)));

    [Fact]
    public void No_token() =>
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("0026D38FF6F0EB23010530072B486DFCF6E24C4E4DF1161B96D26D24C83AB322 pages=12 cuts=[]", Run(Banded("Static header", "Static footer", 12)));

    [Fact]
    public void Tagged_and_untagged_documents()
    {
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
        Pin("72E1BD795EF564C7E2FC25A5A5830BEA34C67EA36DEB6E574D09DBD77068A9F5 pages=3 cuts=[]", Run(Banded("{page}/{pages}", "{page}", 3, tagged: true)));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("59F7D38A81C53EE7B71A73BBAE5C7F347F95BE6D315FF9C72C264F37CAD4D5A5 pages=3 cuts=[]", Run(Banded("{page}/{pages}", "{page}", 3, tagged: false)));
    }

    [Fact]
    public void Empty_template() =>
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("3172191CEC5D418CAF8BEBBC02D64FF3E69B8CFA30961143F61461DE88257000 pages=3 cuts=[]", Run(Banded("", "", 3)));

    [Fact]
    public void Partial_and_malformed_tokens_are_left_as_given() =>
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("41FB18A68B62E7582DA4F29B235D68D6944F84C5D29E504BAFA902BDA8C64D07 pages=4 cuts=[]", Run(Banded("{page {{page}} {pages}} {Page} { page }", "{pages{page}}", 4)));

    [Fact]
    public void Long_template_with_spaces_is_cut_at_a_word_and_reported()
    {
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("40F7D97BE1998AE00B0A886579C5EA35208A6242772FBBFEFEC7A6576D6DCF62 pages=12 cuts=[Footer@1:38/1894]", Run(Banded(null, "{page}/{pages} " + Words(400), 12)));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("7D708E5B190BC783A0ED1314A84A6E505C5519131957F12AAA687E89130C8D25 pages=12 cuts=[Header@1:40/1892]", Run(Banded("{pages} " + Words(400), null, 12, HorizontalAlignment.Right)));
    }

    [Fact]
    public void Long_template_without_spaces_is_cut_mid_token()
    {
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("E454CDC261EC7E890B7D7308355A7CA388C215E74B583585948B69A4EA9932B8 pages=12 cuts=[Footer@10:43/5005]", Run(Banded(null, "{page}/{pages}" + new string('x', 5000), 12, HorizontalAlignment.Left)));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("E596DF8A2C7860753903DDD5FF8A80DEB83CF581C3903C26C72B97BBCE53E783 pages=12 cuts=[Footer@10:43/5002]", Run(Banded(null, new string('x', 5000) + "{page}", 12)));
    }

    [Fact]
    public void Cut_that_changes_with_the_digit_count_reports_the_worst_page()
    {
        // 105 pages: the page number gains a digit at 10 and at 100, and so does the total, so the
        // resolved text is longer on later pages and the cut moves with it.
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("E578C197DC636E5DEB2B02B25F74C78A8B5C3CF0EE60317B2D9C06A6AD29512B pages=105 cuts=[Footer@1:39/235]", Run(Banded(null, "{page} {pages} " + Words(60), 105, HorizontalAlignment.Right)));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("E383F81932873F786815276C5C0F6300C738F35543D86E45B3CFE63EC3DF15DF pages=105 cuts=[Header@100:25/46]", Run(Banded("{pages}{page}" + new string('W', 40), null, 105)));
    }

    [Fact]
    public void Template_that_fits_exactly_on_some_pages_and_not_others()
    {
        // About one content width of text, so the one-digit pages fit and later pages do not.
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("3B48D2EB332289100DE6FA02EB905DE2FE58217EFC1C1C8759AADB7B88BE9C19 pages=12 cuts=[Footer@10:94/104]", Run(Banded(null, "{page}" + new string('i', 100) + "{pages}", 12)));
    }

    [Theory]
    [InlineData(Standard14.Symbol)]
    [InlineData(Standard14.ZapfDingbats)]
    public void Symbol_and_ZapfDingbats_bands_measure_zero_and_are_drawn_in_full(Standard14 font)
    {
        var style = new TextStyle { Font = font, FontSize = 12 };
        var expected = font == Standard14.Symbol
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            ? "2CEB89A9B40625B78F121A8144D56E33C860B416E36B2A4CC7FBF6499F8296A0 pages=12 cuts=[]"
            : "B48903246A1BFC155A3557DBE90D9B40BA0DCF884D1491814FE0CCEE1FF63C14 pages=12 cuts=[]";
        Pin(expected, Run(Banded(null, "{page}/{pages} " + new string('a', 3000), 12, style: style)));
    }

    [Fact]
    public void Surrogate_pair_and_lone_surrogate_in_the_template_on_a_standard_14_font()
    {
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("F037C993C02D0B24A41886DAA01322C6118AD007A95FC64298FDAF566971B488 pages=3 cuts=[]", Run(Banded("\U0001F600 {page}", "\uD800{page}\uDC00 x", 3)));
    }

    [Fact]
    public void Blank_recto_page_gets_no_band_and_is_counted()
    {
        var doc = NewDocument();
        doc.Header = new RunningBand("{page} of {pages}", Plain);
        doc.Footer = new RunningBand("{page} of {pages} " + Words(100), Plain);
        doc.Add(new Paragraph("one", Plain));
        doc.Add(new PageBreak { Recto = true });
        doc.Add(new Paragraph("three", Plain));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Pin("20948392CB1834B15721B02FEDAD6F38FF795D67F537C5D75A18B7BE6553DDD2 pages=3 cuts=[Footer@1:40/396]", Run(doc));
    }
}
