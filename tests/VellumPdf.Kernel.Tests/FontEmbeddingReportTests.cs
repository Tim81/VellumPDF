// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport.Matrix;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The report of a font whose OS/2 <c>fsType</c> states Restricted License or bitmap-only
/// embedding, under a PDF/A or PDF/UA-1 claim (#267): ISO 19005-2, 6.2.11.4.1 and ISO 14289-1,
/// 7.21.4.1.
/// </summary>
public sealed class FontEmbeddingReportTests
{
    private static readonly byte[] DejaVu = EmbeddedFontFixtures.Load("DejaVuSans.ttf");
    private static readonly byte[] SourceSans = EmbeddedFontFixtures.Load("SourceSans3-ExtraLight.otf");

    private static byte[] Restricted => FontEmbeddingPermissionTests.WithOs2(DejaVu, 3, 0x0002);

    private const FontEmbeddingRestrictions NoRestriction = FontEmbeddingRestrictions.None;
    private const FontEmbeddingRestrictions Licence = FontEmbeddingRestrictions.RestrictedLicense;
    private const FontEmbeddingRestrictions Whole = FontEmbeddingRestrictions.NoSubsetting;
    private const FontEmbeddingRestrictions Bitmap = FontEmbeddingRestrictions.BitmapOnly;

    private static LayoutDocument New(PdfConformance claim)
    {
        var doc = new LayoutDocument { Conformance = claim, Language = "en-US" };
        doc.Info.Title = "fsType";
        return doc;
    }

    private static TextStyle Style(LayoutDocument doc, byte[] font) =>
        new() { FontRef = doc.UseTrueTypeFont(font), FontSize = 11 };

    private static LayoutDocument WithText(PdfConformance claim, byte[] font)
    {
        var doc = New(claim);
        doc.Add(new Paragraph("Hello", Style(doc, font)));
        return doc;
    }

    private static List<LayoutDiagnostic> Reports(LayoutDocument doc)
    {
        using (doc)
        {
            doc.Save(new MemoryStream());
            return [.. doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.FontEmbeddingRestricted)];
        }
    }

    private static string? Clause(PdfConformance claim) => claim == PdfConformance.PdfUA1
        ? "ISO 14289-1:2014, 7.21.4.1"
        : "ISO 19005-2:2011, 6.2.11.4.1";

    // The expected property, then the words the report uses, or null for no report.
    [Theory]
    [InlineData(3, 0x0000, NoRestriction, null)]
    [InlineData(3, 0x0002, Licence, "states Restricted License embedding in its")]
    [InlineData(1, 0x0002, Licence, "states Restricted License embedding in its")]
    [InlineData(3, 0x0003, NoRestriction, null)]
    [InlineData(3, 0x0004, NoRestriction, null)]
    [InlineData(3, 0x0006, NoRestriction, null)]
    [InlineData(3, 0x0008, NoRestriction, null)]
    [InlineData(3, 0x0100, Whole, null)]
    [InlineData(3, 0x0200, Bitmap, "states bitmap-only embedding in its")]
    [InlineData(1, 0x0200, NoRestriction, null)]
    [InlineData(2, 0x0302, Licence | Whole | Bitmap,
        "states Restricted License embedding and bitmap-only embedding in its")]
    public void TheHandleSaysWhatTheFontStatesAndASaveUnderAClaimReportsIt(
        int version, int fsType, FontEmbeddingRestrictions expected, string? words)
    {
        foreach (var source in (byte[][])[DejaVu, SourceSans])
        {
            var font = FontEmbeddingPermissionTests.WithOs2(source, version, fsType);
            using (var kernel = new PdfDocument())
                Assert.Equal(expected, kernel.UseTrueTypeFont(font).EmbeddingRestrictions);

            foreach (var claim in SaveMatrix.Claims)
            {
                var reports = Reports(WithText(claim, font));
                if (claim == PdfConformance.None || words is null)
                {
                    Assert.Empty(reports);
                    continue;
                }

                var report = Assert.Single(reports);
                Assert.Equal(LayoutDiagnosticSeverity.Error, report.Severity);
                Assert.Equal(Clause(claim), report.Clause);
                Assert.Equal(LayoutElementKind.Document, report.ElementKind);
                Assert.Null(report.ElementIndex);
                Assert.Null(report.PageNumber);
                Assert.Contains(words, report.Message, StringComparison.Ordinal);
            }
        }
    }

    // What, the value, why with the claim and clause, and what to do.
    [Theory]
    [InlineData(PdfConformance.PdfA2b, "PDF/A-2b", "ISO 19005-2:2011, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfA2u, "PDF/A-2u", "ISO 19005-2:2011, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfA2a, "PDF/A-2a", "ISO 19005-2:2011, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfUA1, "PDF/UA-1", "ISO 14289-1:2014, 7.21.4.1")]
    public void TheMessageSaysWhyAndWhatToDo(PdfConformance claim, string claimName, string clause)
    {
        var report = Assert.Single(Reports(WithText(claim, Restricted)));

        Assert.Equal(
            "The font DejaVuSans (TT1) states Restricted License embedding in its OS/2 fsType and is embedded all " +
            $"the same. The document claims {claimName}, and {clause} allows only a font that may legally be " +
            "embedded for unlimited, universal rendering. Use another font. If your licence permits this " +
            "embedding, keep StrictDiagnostics off. A document that needs no claim can set Conformance to None.",
            report.Message);
    }

    [Fact]
    public void TheMessageCutsTheFontNameAfterFortyCharacters()
    {
        var font = EmbeddedFontFixtures.WithTables(Restricted, new Dictionary<string, byte[]>
        {
            ["name"] = ConformanceAuditG5Tests.PostScriptNameTable(new string('P', 40) + "Q"),
        });

        var report = Assert.Single(Reports(WithText(PdfConformance.PdfA2b, font)));

        Assert.StartsWith($"The font {new string('P', 40)}... (TT1) states ", report.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task EverySaveCallReportsIt(PdfConformance claim, SaveCall call, SaveSettings settings)
    {
        LayoutDocument? last = null;
        return SaveMatrix.RunLayout(
            c => last = WithText(c, Restricted), claim, call, settings, outcome =>
            {
                if (outcome.Refusal is not null) return;
                Assert.NotEmpty(outcome.Bytes);
                Assert.Equal(
                    claim == PdfConformance.None ? 0 : 1,
                    last!.Diagnostics.Count(d => d.Code == LayoutDiagnosticCode.FontEmbeddingRestricted));
            });
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public async Task StrictModeRefusesTheSaveUnderAClaim(PdfConformance claim)
    {
        using var sync = WithText(claim, Restricted);
        sync.StrictDiagnostics = true;
        var output = new MemoryStream();
        var refusal = Assert.Throws<InvalidOperationException>(() => sync.Save(output));
        Assert.Contains(nameof(LayoutDiagnosticCode.FontEmbeddingRestricted), refusal.Message);
        Assert.Equal(0, output.Length);

        using var later = WithText(claim, Restricted);
        later.StrictDiagnostics = true;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => later.SaveAsync(new MemoryStream(), TestContext.Current.CancellationToken));
    }

    private const string Spent =
        " The layout had started, so this document cannot be saved again: in a new Document, correct the cause, " +
        "or leave StrictDiagnostics off, which accepts the defect.";

    private static string Refusal(string claimName, string clause) =>
        $"StrictDiagnostics refused the save: FontEmbeddingRestricted ({clause}) in Document: " +
        "The font DejaVuSans (TT1) states Restricted License embedding in its OS/2 fsType and is embedded all " +
        $"the same. The document claims {claimName}, and {clause} allows only a font that may legally be " +
        "embedded for unlimited, universal rendering. Use another font. If your licence permits this " +
        "embedding, keep StrictDiagnostics off. A document that needs no claim can set Conformance to None.";

    // The font is judged after the drawing pass, so the refused document is spent and says so.
    [Theory]
    [InlineData(PdfConformance.PdfA2b, "PDF/A-2b", "ISO 19005-2:2011, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfUA1, "PDF/UA-1", "ISO 14289-1:2014, 7.21.4.1")]
    public void TheStrictRefusalGivesTheReasonAndSaysTheDocumentCannotBeSavedAgain(
        PdfConformance claim, string claimName, string clause)
    {
        using var doc = WithText(claim, Restricted);
        doc.StrictDiagnostics = true;

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Equal(Refusal(claimName, clause) + Spent, refusal.Message);
        var again = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));
        Assert.StartsWith("This document cannot be saved again", again.Message, StringComparison.Ordinal);
    }

    // The report comes after everything the layout noticed, so warnings can fill the channel first.
    [Fact]
    public void TheStrictRefusalGivesTheReasonWhenWarningsFilledTheChannelFirst()
    {
        using var doc = New(PdfConformance.PdfA2b);
        doc.StrictDiagnostics = true;
        var restricted = Style(doc, Restricted);
        var free = Style(doc, DejaVu);
        doc.Add(new Paragraph("Hello", restricted));
        var wide = new string('x', 200);
        for (var i = 0; i < 1000; i++)
            doc.Add(new Preformatted(wide, free));

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));

        Assert.Equal(
            Refusal("PDF/A-2b", "ISO 19005-2:2011, 6.2.11.4.1") +
            " This report was dropped past the channel's limit of 1000 items, so Diagnostics does not list it. " +
            "Error reports dropped in all: 1." + Spent,
            refusal.Message);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.FontEmbeddingRestricted);
        Assert.Equal(1000, doc.Diagnostics.Count(d => d.Code == LayoutDiagnosticCode.PreformattedLineWrapped));
    }

    [Fact]
    public void StrictModeSavesWithoutAClaim()
    {
        using var doc = WithText(PdfConformance.None, Restricted);
        doc.StrictDiagnostics = true;
        doc.Save(new MemoryStream());
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void AFontThatNoPageUsesIsNotReported()
    {
        var doc = WithText(PdfConformance.PdfA2b, DejaVu);
        doc.UseTrueTypeFont(Restricted);
        var output = new MemoryStream();
        using (doc)
        {
            doc.Save(output);
            Assert.Empty(doc.Diagnostics);
        }

        // Both programs are in the file.
        Assert.Equal(2, Encoding.Latin1.GetString(output.ToArray()).Split("/FontFile2 ").Length - 1);
    }

    [Fact]
    public void AFontThatAPageSelectsAndShowsNoGlyphOfIsReported()
    {
        var doc = WithText(PdfConformance.PdfA2b, DejaVu);
        var table = new TableElement { DefaultCellStyle = Style(doc, Restricted) }.SetColumnWidths(100);
        table.AddRow().AddCell("");
        doc.Add(table);

        Assert.Single(Reports(doc));
    }

    // After the drawing pass: the cut bands, the restricted fonts, and the substitutions that the
    // write finds.
    [Fact]
    public void TheReportsAfterTheDrawingPassComeInAFixedOrder()
    {
        using var doc = new LayoutDocument { Conformance = PdfConformance.PdfUA1 };
        var style = Style(doc, Restricted);
        doc.Header = new RunningBand(new string('W', 400), style);
        doc.Add(new Paragraph("a\uFEFFb", style));

        doc.Save(new MemoryStream());

        Assert.Equal(
            [
                LayoutDiagnosticCode.MissingDocumentTitle,
                LayoutDiagnosticCode.MissingDocumentLanguage,
                LayoutDiagnosticCode.BandTruncated,
                LayoutDiagnosticCode.FontEmbeddingRestricted,
                LayoutDiagnosticCode.ToUnicodeValueSubstituted,
            ],
            doc.Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void EachUsedFontIsReportedOnceHoweverOftenItIsLoadedAndOnHoweverManyPages()
    {
        var doc = New(PdfConformance.PdfA2b);
        var first = Style(doc, Restricted);
        var again = Style(doc, Restricted);
        var other = Style(doc, FontEmbeddingPermissionTests.WithOs2(SourceSans, 3, 0x0002));
        doc.Add(new Paragraph("Hello", first));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("Hello", again));
        doc.Add(new Paragraph("Hello", other));

        Assert.Equal(2, Reports(doc).Count);
    }

    [Fact]
    public void AFontUsedOnlyOnALaterPageIsReported()
    {
        var doc = WithText(PdfConformance.PdfA2b, DejaVu);
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("Hello", Style(doc, Restricted)));

        Assert.Single(Reports(doc));
    }

    [Fact]
    public void AFontUsedOnlyByARunningBandIsReported()
    {
        var doc = WithText(PdfConformance.PdfA2b, DejaVu);
        doc.Header = new RunningBand("Head", Style(doc, Restricted));

        Assert.Single(Reports(doc));
    }
}
