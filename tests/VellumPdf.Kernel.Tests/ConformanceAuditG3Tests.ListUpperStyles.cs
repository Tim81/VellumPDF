// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

// ListNumbering of the uppercase list styles (#302): ISO 32000-1 14.8.5.5, Table 347.
public sealed partial class ConformanceAuditG3Tests
{
    // An upper-alpha list with a nested level, then an upper-Roman list the page end splits.
    private static LayoutDocument UpperLists(PdfConformance claim)
    {
        var doc = G3Fixtures.Probe(claim, (d, font) =>
        {
            var st = new TextStyle { FontRef = font, FontSize = 11 };
            d.DrawNestedListLevels = true;
            var one = new ListItem("one", st);
            one.AddChild("child");
            d.Add(new ListElement(ListStyle.OrderedUpperAlpha, [one]) { DefaultStyle = st });
            var roman = new ListElement(ListStyle.OrderedUpperRoman) { DefaultStyle = st };
            for (var i = 0; i < 80; i++) roman.Add("item", st);
            d.Add(roman);
        }, tagged: true);
        return doc;
    }

    private static void AssertUpperListNumbering(byte[] bytes, PdfConformance claim, string? password = null)
    {
        using var pdf = new Pdf(bytes, password);
        var (scan, structure) = Read(pdf);
        var lists = structure.OfType("L").ToList();
        var values = lists.Select(l => ListNumberingOf(pdf, l)).ToList();

        // The construct: one L for the alpha list and one for the Roman one, which splits.
        Assert.Equal(2, lists.Count);
        var romanPages = lists[1].Children.SelectMany(li => li.Children).SelectMany(c => c.Children)
            .SelectMany(p => SequencesOf(scan, p)).Select(s => s.Page).Distinct().Count();
        Assert.True(romanPages > 1, "the Roman list splits");
        if (claim == PdfConformance.PdfUA1)
        {
            Assert.Equal("UpperAlpha", values[0]);
            Assert.Equal("UpperRoman", values[1]);
        }
        else
        {
            Assert.All(values, v => Assert.Null(v));
        }
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task Iso14289_1_7_6_AnUppercaseListCarriesListNumberingUnderPdfUaOneOnlyOnEverySavePath(
        PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(UpperLists, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null) return;
            var encrypted = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
            AssertUpperListNumbering(outcome.Bytes, claim, encrypted ? SaveMatrix.OwnerPassword : null);
        });

    [Theory]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    public void Iso14289_1_7_6_VeraPdfAcceptsTheUppercaseLists(PdfConformance claim, string flavour)
    {
        using var doc = UpperLists(claim);
        var bytes = Save(doc);
        // veraPDF has no rule for ListNumbering, so the file is read for it first.
        AssertUpperListNumbering(bytes, claim);
        Assert.Empty(VeraPdfFailures(flavour, bytes));
    }
}
