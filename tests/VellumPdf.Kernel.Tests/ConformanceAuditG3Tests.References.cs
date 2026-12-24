// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

public sealed partial class ConformanceAuditG3Tests
{
    // One page reference in each element that can hold one: P, Hn, LBody, TD and Caption.
    private static VellumPdf.Layout.Document References(PdfConformance claim) => G3Fixtures.Probe(claim, (doc, font) =>
    {
        var st = new TextStyle { FontRef = font, FontSize = 11 };
        TextRun[] See() => [new("see ", st), TextRun.PageReference("t", st)];
        doc.Add(new Paragraph("target", st) { Anchor = "t" });
        doc.Add(new Paragraph(See()));
        doc.Add(new Heading(See()) { Level = 0 });
        doc.Add(new ListElement { DefaultStyle = st, Caption = new Caption(See()) }.Add(new ListItem(See())));
        var table = new TableElement { DefaultCellStyle = st }.SetColumnWidths(200);
        table.AddRow().AddCell(new Cell(See()));
        doc.Add(table);
    });

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void Iso14289_1_7_9_AReferenceMadeByLayoutIsAReferenceElementUnderPdfUa1Only(PdfConformance claim)
    {
        using var pdf = new Pdf(Save(References(claim)));
        var (_, structure) = Read(pdf);
        var references = structure.OfType("Reference").ToList();

        // The construct: five references are written as text under either claim.
        if (claim != PdfConformance.PdfUA1)
        {
            Assert.Empty(references);
            return;
        }

        Assert.Equal(5, references.Count);
        Assert.All(references, r => Assert.Equal(["Link"], r.Children.Select(c => c.Type)));
        Assert.Equal(["Lbl>P"], Table5Violations(structure));
    }
}
