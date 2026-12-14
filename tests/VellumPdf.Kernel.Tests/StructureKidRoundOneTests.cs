// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.StructureKidSupport;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The review of #604 and #569 (PR #834), round 1: a linearized file that holds a referenced link, a form field on a page
/// outside the document, the bound on <c>PdfLinkAnnotation.Contents</c>, a <c>Form</c> element without a widget reference,
/// and an element with content kids under two parents.
/// </summary>
public sealed class StructureKidRoundOneTests
{
    private static PdfLinkAnnotation Link(double y, string? contents = null) =>
        new() { Rect = Box(y), Uri = "https://example.com/" + y, Contents = contents };

    private static byte[] SaveCounting(PdfDocument d, out long written)
    {
        using var ms = new MemoryStream();
        try
        {
            d.Save(ms);
        }
        finally
        {
            written = ms.Length;
        }

        return ms.ToArray();
    }

    // ── H1: linearization ────────────────────────────────────────────────────────────────────

    private static PdfDocument TwoPageDocumentWithAReferencedLinkOnEachPage(PdfConformance claim, bool referenced)
    {
        var d = NewDoc(claim);
        var section = new PdfStructElem("Sect");
        for (var i = 0; i < 2; i++)
        {
            var page = d.AddPage();
            var link = Link(700 + i, "Example site");
            d.RegisterLinkAnnotation(page, link);
            var elem = new PdfStructElem("Link");
            if (referenced)
                elem.AddLinkReference(page, link);
            else
                elem.Page = page;
            section.AddChild(elem);
        }

        d.RegisterStructElem(section);
        d.Linearize = true;
        return d;
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ALinearizedFileWithAReferencedLinkOnEachPageHasNoHintTableWarning(PdfConformance claim)
    {
        var bytes = Save(TwoPageDocumentWithAReferencedLinkOnEachPage(claim, referenced: true));

        // The artifact holds the change: two OBJR kids, one per page.
        var p = AuditScanner.Parse(bytes);
        Assert.Equal(2, p.Elements().Sum(e => p.Kids(e).Count(k => k is AuditScanner.PDict d && d.Name("Type") == "OBJR")));

        var path = Path.Combine(Path.GetTempPath(), $"vellum_kidlin_{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            ExternalTool.TryRun("qpdf", ["--check", path], out _, out var stdout, out var stderr, out var timedOut);
            Assert.False(timedOut, "qpdf --check timed out, or its output could not be fully captured.");
            var output = stdout + stderr;
            // Assert on the text: qpdf exits 0 with this warning.
            Assert.Contains("File is linearized", output);
            Assert.Contains("No syntax or stream encoding errors found", output);
            Assert.DoesNotContain("WARNING", output);
            Assert.DoesNotContain("object count mismatch", output);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ── M1: a field on a page outside the document ──────────────────────────────────────────

    [Fact]
    public void AFieldOnAPageOfAnotherDocumentIsRefusedBeforeAnythingIsWritten()
    {
        var foreign = new PdfDocument().AddPage();
        var d = NewDoc();
        var page = d.AddPage();
        d.AddTextField(foreign, "outside", Box(700));
        d.AddTextField(page, "inside", Box(600));
        var outside = new PdfStructElem("Form").AddFormFieldReference("outside");
        d.RegisterStructElem(outside);

        var ex = Assert.Throws<InvalidOperationException>(() => SaveCounting(d, out _));
        Assert.Contains("Form structure element", ex.Message, StringComparison.Ordinal);
        Assert.Contains("outside", ex.Message, StringComparison.Ordinal);
        Assert.Contains("not one of this document's pages", ex.Message, StringComparison.Ordinal);

        // Nothing was written, and the document was not marked written: the second save is refused for the same reason,
        // not with "already been written".
        long written = -1;
        var again = Assert.Throws<InvalidOperationException>(() => SaveCounting(d, out written));
        Assert.Equal(0, written);
        Assert.DoesNotContain("already been written", again.Message, StringComparison.Ordinal);
        Assert.Equal(ex.Message, again.Message);
    }

    [Fact]
    public void ARadioButtonOnAPageOfAnotherDocumentIsRefusedBeforeAnythingIsWritten()
    {
        var foreign = new PdfDocument().AddPage();
        var d = NewDoc();
        var page = d.AddPage();
        d.AddRadioButtonGroup("group", [new RadioOption(page, Box(700), "A"), new RadioOption(foreign, Box(650), "B")]);
        d.RegisterStructElem(new PdfStructElem("Form").AddFormFieldReference("group", "B"));

        long written = -1;
        var ex = Assert.Throws<InvalidOperationException>(() => SaveCounting(d, out written));
        Assert.Equal(0, written);
        Assert.Contains("not one of this document's pages", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'B'", ex.Message, StringComparison.Ordinal);

        // The button on the document's own page is resolved: the same document with the reference to "A" saves.
        var fixedDoc = NewDoc();
        var own = fixedDoc.AddPage();
        fixedDoc.AddRadioButtonGroup("group", [new RadioOption(own, Box(700), "A"), new RadioOption(fixedDoc.AddPage(), Box(650), "B")]);
        fixedDoc.RegisterStructElem(new PdfStructElem("Form").AddFormFieldReference("group", "B"));
        Assert.NotEmpty(Save(fixedDoc));
    }

    // ── M3: the bound on Contents ───────────────────────────────────────────────────────────

    [Fact]
    public void ContentsAcceptsTheBoundAndRefusesOneCharacterPastIt()
    {
        var atBound = new string('a', PageLabelTable.MaxPrefixLength);
        Assert.Equal(atBound, new PdfLinkAnnotation { Rect = Box(700), Contents = atBound }.Contents);

        var ex = Assert.Throws<ArgumentException>(() => new PdfLinkAnnotation { Rect = Box(700), Contents = atBound + "a" });
        Assert.Equal("value", ex.ParamName);
        Assert.Contains("16382", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AContentsAtTheBoundKeepsAPdfA2aFileFreeOfTheStringLimitRule()
    {
        var d = NewDoc(PdfConformance.PdfA2a);
        var page = d.AddPage();
        var link = Link(700, new string('a', PageLabelTable.MaxPrefixLength));
        d.RegisterLinkAnnotation(page, link);
        d.RegisterStructElem(new PdfStructElem("Link") { Page = page }.AddLinkReference(page, link));

        var failed = ConformanceAuditG6Support.Failed(PdfConformance.PdfA2a, Save(d));
        Assert.DoesNotContain(failed, f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    // ── M4: a Form element that holds no widget reference ───────────────────────────────────

    private static PdfDocument FormWithMarkedContentOnly(PdfConformance claim)
    {
        var d = NewDoc(claim);
        var page = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("Form").AddMarkedContent(page, 0));
        return d;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AFormElementThatHoldsMarkedContentAndNoWidgetReferenceIsRefusedUnderAClaim(PdfConformance claim)
    {
        long written = -1;
        var ex = Assert.Throws<InvalidOperationException>(() => SaveCounting(FormWithMarkedContentOnly(claim), out written));
        Assert.Equal(0, written);
        Assert.Contains("Form structure element", ex.Message, StringComparison.Ordinal);
        Assert.Contains("no widget reference", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Table 340", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFormElementThatHoldsMarkedContentIsAcceptedWithoutAClaim()
    {
        Assert.NotEmpty(Save(FormWithMarkedContentOnly(PdfConformance.None)));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AFormElementBuiltWithTheShippedMembersOnlyKeepsItsBytesUnderAClaim(PdfConformance claim)
    {
        // An Mcid leaf and an AddChild tree are the 2.3.3 API; this version writes them as it always did.
        var d = NewDoc(claim);
        var page = d.AddPage();
        var parent = new PdfStructElem("Sect");
        parent.AddChild(new PdfStructElem("Form") { Page = page, Mcid = 0 });
        var group = new PdfStructElem("Form");
        group.AddChild(new PdfStructElem("P") { Page = page, Mcid = 1 });
        parent.AddChild(group);
        d.RegisterStructElem(parent);
        Assert.NotEmpty(Save(d));
    }

    // ── L1: an element with content kids under two parents ──────────────────────────────────

    [Fact]
    public void AnElementWithContentKidsUnderTwoParentsIsRefusedBeforeAnythingIsWritten()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var link = Link(700);
        d.RegisterLinkAnnotation(page, link);
        var shared = new PdfStructElem("Link").AddLinkReference(page, link);
        var a = new PdfStructElem("Sect");
        var b = new PdfStructElem("Sect");
        a.AddChild(shared);
        b.AddChild(shared);
        d.RegisterStructElem(a);
        d.RegisterStructElem(b);

        long written = -1;
        var ex = Assert.Throws<InvalidOperationException>(() => SaveCounting(d, out written));
        Assert.Equal(0, written);
        Assert.Contains("Link structure element", ex.Message, StringComparison.Ordinal);
        Assert.Contains("more than one parent", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("already been written", Assert.Throws<InvalidOperationException>(() => Save(d)).Message, StringComparison.Ordinal);
    }

    // ── L4 ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TwoFieldReferencesInOneFormUnderAClaimAreRefusedWithoutMentioningALabel()
    {
        var d = NewDoc(PdfConformance.PdfA2a);
        var page = d.AddPage();
        d.AddTextField(page, "one", Box(700));
        d.AddTextField(page, "two", Box(650));
        d.RegisterStructElem(new PdfStructElem("Form").AddFormFieldReference("one").AddFormFieldReference("two"));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(d));
        Assert.Contains("Give each kid its own element", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("label", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
