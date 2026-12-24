// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// Which page boundaries the size limit of ISO 19005-2, 6.1.13 is asked of (#961). A page takes
/// <c>MediaBox</c> and <c>CropBox</c> from a parent; ISO 32000-1, 7.7.3.3 and Table 30 give it no
/// <c>BleedBox</c>, <c>TrimBox</c> or <c>ArtBox</c> from there.
/// </summary>
public sealed class PageBoxInheritanceTests
{
    private const string PageBounds = "ISO19005-2:6.1.13-page-bounds";
    private const string TooWide = "[0 0 20000 100]";

    [Theory]
    [InlineData("MediaBox")]
    [InlineData("CropBox")]
    [InlineData("BleedBox")]
    [InlineData("TrimBox")]
    [InlineData("ArtBox")]
    public void ABoxOfThePageIsChecked(string box) =>
        Assert.True(Reported(root: box == "MediaBox" ? "" : "/MediaBox [0 0 612 792]", page: $"/{box} {TooWide}"));

    [Theory]
    [InlineData("MediaBox", true)]
    [InlineData("CropBox", true)]
    [InlineData("BleedBox", false)]
    [InlineData("TrimBox", false)]
    [InlineData("ArtBox", false)]
    public void ABoxOfAParentIsCheckedWhereThePageTakesIt(string box, bool taken)
    {
        var media = box == "MediaBox" ? "" : "/MediaBox [0 0 612 792] ";

        Assert.Equal(taken, Reported(root: $"{media}/{box} {TooWide}", page: ""));
    }

    [Theory]
    [InlineData("BleedBox")]
    [InlineData("TrimBox")]
    [InlineData("ArtBox")]
    public void ANullBoxOfThePageTakesNothingFromTheParent(string box) =>
        Assert.False(Reported(root: $"/MediaBox [0 0 612 792] /{box} {TooWide}", page: $"/{box} null"));

    private static bool Reported(string root, string page)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [3 0 R] /Count 1 {root} >>",
            $"<< /Type /Page /Parent 2 0 R {page} >>",
        ];

        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /ID [<00> <00>] >>\nstartxref\n{xref}\n%%EOF\n");

        return PdfPreflight.Validate(Encoding.ASCII.GetBytes(pdf.ToString()), PdfConformance.PdfA2B)
            .Assertions.Any(a => a.RuleId == PageBounds);
    }
}
