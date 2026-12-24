// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// A null value of an inheritable page attribute is passed over (#960): ISO 32000-1, 7.3.9 makes it
/// the same as an omitted entry, and 7.7.3.4 then takes the value of an ancestor. An object that is
/// referred to and does not exist is null too.
/// </summary>
[Collection("veraPDF")]
public sealed class InheritedNullTests
{
    private const string Contents = "ISO14289-1:7.18.1-2";
    private const string InheritedResources = "ISO19005-2:6.2.2-2";
    private const string PdfAEmbedding = "ISO19005-2:6.2.11.4.1-font-embedding";

    // Object 4 is the null object; object 99 is not in the file.
    private const string Null = "null";
    private const string NullObject = "4 0 R";
    private const string Missing = "99 0 R";

    // A free entry of the table, written after the six objects of a tree with no middle node.
    private const string Free = "7 0 R";

    private const string Page = "/MediaBox [0 0 612 792]";

    [Theory]
    [InlineData(Null)]
    [InlineData(NullObject)]
    [InlineData(Missing)]
    public void ANullCropBoxLeavesTheMediaBox(string value)
    {
        // The annotation is outside the media box, so 7.18.1 does not ask it for a description.
        var bytes = Built(Page, $"/CropBox {value}", "[700 900 720 920]");

        Assert.DoesNotContain(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == Contents);
        AssertVeraPdf(bytes, "ua1", "7.18.1", 2, failed: false);
    }

    [Theory]
    [InlineData(Null)]
    [InlineData(NullObject)]
    [InlineData(Missing)]
    [InlineData(Free)]
    public void ANullBoxOnThePageTakesTheParentsBox(string value)
    {
        foreach (var key in (string[])["CropBox", "MediaBox"])
        {
            var root = key == "MediaBox" ? "/MediaBox [0 0 100 100]" : $"{Page} /CropBox [0 0 100 100]";
            var bytes = Built(root, $"/{key} {value}", "[200 200 220 220]");

            Assert.DoesNotContain(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == Contents);
        }
    }

    [Theory]
    [InlineData(Null)]
    [InlineData(NullObject)]
    [InlineData(Missing)]
    public void ANullBoxOnAParentTakesTheBoxAboveIt(string value)
    {
        var bytes = Built($"{Page} /CropBox [0 0 100 100]", "", "[200 200 220 220]", middle: $"/CropBox {value}");

        Assert.DoesNotContain(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == Contents);
    }

    [Fact]
    public void AnAnnotationInsideTheBoxIsStillAskedForItsDescription()
    {
        var bytes = Built(Page, "/CropBox null", "[10 10 20 20]");

        Assert.Contains(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == Contents);
        AssertVeraPdf(bytes, "ua1", "7.18.1", 2, failed: true);
    }

    [Fact]
    public void ACropBoxOfAWrongTypeStillHidesTheParentsBox()
    {
        var bytes = Built($"{Page} /CropBox [0 0 100 100]", "/CropBox 5", "[200 200 220 220]");

        Assert.Contains(Found(bytes, PdfConformance.PdfUA1), a => a.RuleId == Contents);
    }

    [Fact]
    public void NullResourcesWithNoneAboveThemInheritNothing()
    {
        var bytes = Built(Page, "/Resources null /Contents 5 0 R", "[10 10 20 20]");

        Assert.DoesNotContain(Found(bytes, PdfConformance.PdfA2B), a => a.RuleId == InheritedResources);
    }

    [Theory]
    [InlineData(Null)]
    [InlineData(NullObject)]
    [InlineData(Missing)]
    public void ANullFontEntryOfAParentDefinesNoName(string value)
    {
        var bytes = Built($"{Page} /Resources << /Font << /F {value} >> >>", "/Contents 5 0 R", "[10 10 20 20]");

        Assert.DoesNotContain(Found(bytes, PdfConformance.PdfA2B), a => a.RuleId == InheritedResources);
    }

    [Theory]
    [InlineData(Null)]
    [InlineData(NullObject)]
    [InlineData(Missing)]
    public void NullResourcesTakeTheParentsResources(string value)
    {
        var bytes = Built(
            $"{Page} /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>",
            $"/Resources {value} /Contents 5 0 R",
            "[10 10 20 20]");

        var found = Found(bytes, PdfConformance.PdfA2B);

        // The page shows text in the parent's Helvetica, and has no Resources dictionary of its own.
        Assert.Contains(found, a => a.RuleId == PdfAEmbedding);
        Assert.Contains(found, a => a.RuleId == InheritedResources);
        // ISO 32000-1, 7.3.7 and 7.3.10 make all three forms the same as no entry. veraPDF 1.30.4
        // does not report 6.2.11.4.1 for a reference to a null object or to a missing one; that is
        // asserted too, so that a change of veraPDF is seen. It is asked about 6.2.2 for the
        // literal null only, the one form for which CI has shown an answer.
        AssertVeraPdf(bytes, "2b", "6.2.11.4.1", 1, failed: value == Null);
        if (value == Null)
            AssertVeraPdf(bytes, "2b", "6.2.2", 2, failed: true);
    }

    [Theory]
    [InlineData(Null)]
    [InlineData(NullObject)]
    [InlineData(Missing)]
    public void ANullMediaBoxOnThePageLeavesTheParentsSizeToBeChecked(string value)
    {
        var bytes = Built("/MediaBox [0 0 20000 100]", $"/MediaBox {value}", "[10 10 20 20]");

        Assert.Contains(
            Found(bytes, PdfConformance.PdfA2B),
            a => a.RuleId == "ISO19005-2:6.1.13-page-bounds");
    }

    private static List<PreflightAssertion> Found(byte[] bytes, PdfConformance level)
        => [.. PdfPreflight.Validate(bytes, level).Assertions];

    private static void AssertVeraPdf(byte[] bytes, string flavour, string clause, int test, bool failed)
    {
        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-960-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, flavour);
            Assert.Contains(
                flavour == "2b" ? "profileName=\"PDF/A-2b validation profile\"" : "profileName=\"PDF/UA-1 validation profile\"",
                report,
                StringComparison.Ordinal);
            Assert.Equal(
                failed,
                report.Contains($"clause=\"{clause}\" testNumber=\"{test}\" status=\"failed\"", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A page tree of a root, an optional middle node and one page with one Text annotation.
    private static byte[] Built(string root, string page, string rect, string? middle = null)
    {
        const string content = "BT /F 12 Tf 10 10 Td (A) Tj ET";
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{(middle is null ? 3 : 7)} 0 R] /Count 1 {root} >>",
            $"<< /Type /Page /Parent {(middle is null ? 2 : 7)} 0 R /Annots [6 0 R] {page} >>",
            "null",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            $"<< /Type /Annot /Subtype /Text /Rect {rect} /F 4 >>",
        };
        if (middle is not null)
            objects.Add($"<< /Type /Pages /Parent 2 0 R /Kids [3 0 R] /Count 1 {middle} >>");

        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        var size = objects.Count + (middle is null ? 2 : 1);
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {size}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        if (middle is null)
            pdf.Append("0000000000 00001 f \n");
        pdf.Append(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {size} /Root 1 0 R /ID [<00> <00>] >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
