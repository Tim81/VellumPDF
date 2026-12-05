// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// How a tagged document holds the generated lines (#294): each is a <c>P</c> with one marked
/// content sequence, the leader sits outside it as an artifact, and no <c>TOC</c>, <c>TOCI</c>,
/// <c>Index</c>, <c>Reference</c> or <c>Link</c> element is written.
/// </summary>
public sealed class GeneratedContentsTaggingTests
{
    private static Document Tagged()
    {
        var doc = Page();
        doc.Tagged = true;
        doc.Add(new Heading("Contents", Helv(18)) { InContents = false });
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("Index", Helv(18)) { InContents = false });
        doc.Add(new IndexElement { EntryStyle = Entry }.Add("alpha", "a1").Add("beta", "a1"));
        doc.Add(new PageBreak());
        doc.Add(new Heading("Alpha", Helv(16)));
        doc.Add(new Paragraph("target", Helv(9)) { Anchor = "a1" });
        doc.Add(new PageBreak());
        doc.Add(new Heading("Beta", Helv(16)) { Level = 1 });
        return doc;
    }

    [Fact]
    public void EveryLine_isAPNotATocElement()
    {
        using var doc = Tagged();

        var tree = StructTree(Save(doc));

        // Two headings above the lines are H1, the 2 table lines and the 2 index lines are P, then
        // the body: a heading, its paragraph, and the second heading.
        Assert.Equal("Document(H1,P,P,H1,P,P,H1,P,H2)", tree);
        foreach (var name in new[] { "TOC", "TOCI", "Index", "Reference", "Link" })
            Assert.DoesNotContain(name, tree, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLeader_isDrawnAfterTheMarkedContentOfItsLine_asAnArtifact()
    {
        using var doc = Tagged();

        var content = PreformattedSupport.PageContents(Save(doc))[0];

        // Each table line is a P sequence that ends, and only then the leader as a bare artifact:
        // no artifact begins while a P sequence is open, and no P begins inside an artifact.
        var depth = 0;
        var leaders = 0;
        foreach (Match token in Regex.Matches(content, @"(?m)^(?<open>/\w+ <<[^>]*>> BDC|/Artifact BMC)$|^(?<close>EMC)$"))
        {
            if (token.Groups["open"].Success)
            {
                Assert.Equal(0, depth);
                if (token.Value.StartsWith("/Artifact", StringComparison.Ordinal)) leaders++;
                depth++;
            }
            else
            {
                Assert.Equal(1, depth);
                depth--;
            }
        }

        Assert.Equal(0, depth);
        Assert.Equal(2, leaders);
        Assert.Matches(@"/P <</MCID \d+>> BDC", content);
    }

    [Fact]
    public void AnUntaggedDocument_writesNoStructureAndNoArtifactMark()
    {
        using var doc = Tagged();
        doc.Tagged = false;

        var content = PreformattedSupport.PageContents(Save(doc))[0];

        Assert.DoesNotContain("BDC", content, StringComparison.Ordinal);
        Assert.DoesNotContain("/Artifact", content, StringComparison.Ordinal);
    }

    // A table or an index with no EntryStyle prints in Helvetica, which a PDF/A claim does not allow
    // unembedded; the save writes the file and reports it, as it does for any element.
    [Fact]
    public void ATable_withTheDefaultStyle_underPdfA2b_isReportedAsUnembedded()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        doc.Add(new TableOfContents());
        doc.Add(new Heading("Alpha", Helv(16)));

        Save(doc);

        Assert.Contains(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.UnembeddedFont
            && d.ElementKind == LayoutElementKind.TableOfContents && d.ElementIndex == 0);
    }

    [Fact]
    public void AnIndex_withTheDefaultStyle_underPdfA2b_isReportedAsUnembedded()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        doc.Add(new IndexElement().Add("alpha", "h"));
        doc.Add(new Heading("Alpha", Helv(16)) { Anchor = "h" });

        Save(doc);

        Assert.Contains(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.UnembeddedFont
            && d.ElementKind == LayoutElementKind.Index && d.ElementIndex == 0);
    }
}
