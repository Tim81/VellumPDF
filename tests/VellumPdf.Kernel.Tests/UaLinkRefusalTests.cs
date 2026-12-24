// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using static VellumPdf.Kernel.Tests.StructureKidSupport;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Under PDF/UA-1 a link annotation that no <c>Link</c> element references is refused by the save (#745, ISO 14289-1,
/// 7.18.5), and one that 7.18.1 exempts is not.
/// </summary>
public sealed class UaLinkRefusalTests
{
    public static TheoryData<string> Paths => ["Save", "SaveAsync", "PrepareForSigning"];

    private const string Claim = " The document claims PDF/UA-1, and ISO 14289-1, 7.18.5 requires a link to be tagged as a " +
        "Link element that holds a reference to it";

    private const string What = "The link to the URI 'https://example.com/' on page 1, rectangle [72 700 272 720]";

    private static byte[] Write(string path, PdfDocument d, MemoryStream destination)
    {
        switch (path)
        {
            case "Save":
                d.Save(destination);
                return destination.ToArray();
            case "SaveAsync":
                d.SaveAsync(destination).GetAwaiter().GetResult();
                return destination.ToArray();
            default:
                var prepared = d.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
                destination.Write(prepared);
                return prepared;
        }
    }

    private static PdfLinkAnnotation Link(
        PdfRectangle? rect = null, string? contents = "Example site", PdfAnnotationFlags flags = PdfAnnotationFlags.Print) =>
        new() { Rect = rect ?? Box(700), Uri = "https://example.com/", Contents = contents, Flags = flags };

    private static PdfDocument With(PdfLinkAnnotation link, PdfConformance claim = PdfConformance.PdfUA1, int registrations = 1)
    {
        var d = NewDoc(claim);
        var page = d.AddPage(new PdfRectangle(0, 0, 612, 792));
        for (var i = 0; i < registrations; i++)
            d.RegisterLinkAnnotation(page, link);
        return d;
    }

    private static void Reference(PdfDocument d, PdfLinkAnnotation link)
    {
        var element = new PdfStructElem("Link");
        element.AddLinkReference(d.Pages[0], link);
        d.RegisterStructElem(element);
    }

    private static string Refusal(string path, PdfDocument d)
    {
        var destination = new MemoryStream();
        var message = Assert.Throws<InvalidOperationException>(() => Write(path, d, destination)).Message;
        Assert.Equal(0, destination.Length);
        return message;
    }

    // Setting Conformance to None, which the link's message offers, saves no text that the form font cannot draw, so
    // that refusal comes first.
    [Theory]
    [MemberData(nameof(Paths))]
    public void FormTextTheFontCannotDrawIsRefusedBeforeAnUntaggedLink(string path)
    {
        var d = With(Link(contents: null));
        d.AddTextField(d.Pages[0], "f", Box(600), "\u4E2D");

        foreach (var claim in new[] { PdfConformance.PdfUA1, PdfConformance.None })
        {
            d.Conformance = claim;
            var destination = new MemoryStream();
            var refusal = Assert.Throws<ArgumentException>(() => Write(path, d, destination));
            Assert.Contains("U+4E2D", refusal.Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);
        }
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void AnUnreferencedLinkIsRefused_andTheDocumentSavesOnceItIsReferenced(string path)
    {
        var link = Link();
        var d = With(link);

        Assert.Equal(
            $"{What}, is not referenced by a Link element in the structure tree.{Claim}, so the saved file would not comply. Register a PdfStructElem " +
            "of type Link with RegisterStructElem, call AddLinkReference with the page and the link on it, and save again. " +
            "Or set Conformance to None. Nothing was written, so the document can be changed and saved again.",
            Refusal(path, d));

        Reference(d, link);
        var bytes = Write(path, d, new MemoryStream());

        var p = Scan.Parse(bytes);
        var annotation = p.Objects.Single(o => o.Dict?.Name("Subtype") == "Link");
        Assert.True(annotation.Dict!.Has("StructParent"));
        Assert.Equal(annotation.Number, Ref(p.KidDict(p.Kids(p.Elem("Link")).Single())["Obj"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AnUnreferencedLinkWithoutContentsIsToldThatItCannotBeTagged(string? contents)
    {
        var d = With(Link(contents: contents));
        Assert.Equal(
            $"{What}, is not referenced by a Link element in the structure tree and has no Contents.{Claim}, with an " +
            "alternate description in Contents, so the saved file would not comply. Contents is set when the link is " +
            "created, so this link cannot be tagged now. Set Conformance to None and save this document again, or create " +
            "a new document, set Contents on the link and reference it with AddLinkReference. Nothing was written.",
            Refusal("Save", d));
        AssertSavesWithoutTheClaim(d);
    }

    [Fact]
    public void AnUnreferencedLinkRegisteredTwiceIsToldThatItCannotBeReferenced()
    {
        var d = With(Link(), registrations: 2);
        Assert.Equal(
            $"{What}, is registered more than once on that page and is not referenced by a Link element in the structure " +
            $"tree.{Claim}, and a link registered twice cannot be referenced: a registration cannot be undone. Set " +
            "Conformance to None and save this document again, or create a new document that registers the link once, " +
            "with Contents set, and references it with AddLinkReference. Nothing was written.",
            Refusal("Save", d));
        AssertSavesWithoutTheClaim(d);
    }

    // What both messages offer for the same document.
    private static void AssertSavesWithoutTheClaim(PdfDocument d)
    {
        d.Conformance = PdfConformance.None;
        using var ms = new MemoryStream();
        d.Save(ms);
        Assert.NotEqual(0, ms.Length);
    }

    // The check compares the five decimals the file gets, so the message prints them.
    [Fact]
    public void TheRectangleIsPrintedWithFiveDecimals()
    {
        var d = With(new PdfLinkAnnotation { Rect = new PdfRectangle(72.00001, 700, 272, 720), Uri = "https://example.com/" });
        Assert.Contains("rectangle [72.00001 700 272 720]", Refusal("Save", d), StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkByNameAndALinkToAPageAreNamedInTheMessage()
    {
        var byName = With(new PdfLinkAnnotation { Rect = Box(700), DestName = "t", Contents = "c" });
        byName.AddNamedDestination("t", byName.Pages[0], 0, 700);
        Assert.StartsWith("The link to the destination 't' on page 1,", Refusal("Save", byName), StringComparison.Ordinal);

        var toPage = NewDoc(PdfConformance.PdfUA1);
        var page = toPage.AddPage();
        toPage.RegisterLinkAnnotation(page, new PdfLinkAnnotation { Rect = Box(700), DestPage = page, Contents = "c" });
        Assert.StartsWith("The link to a page on page 1,", Refusal("Save", toPage), StringComparison.Ordinal);

        var nowhere = With(new PdfLinkAnnotation { Rect = Box(700), Contents = "c" });
        Assert.StartsWith("The link with no target on page 1,", Refusal("Save", nowhere), StringComparison.Ordinal);
    }

    [Fact]
    public void ALongUriIsCutBetweenTwoCharacters()
    {
        var uri = new string('a', 39) + "\U0001F600" + "tail";
        var d = With(new PdfLinkAnnotation { Rect = Box(700), Uri = uri, Contents = "c" });

        Assert.StartsWith($"The link to the URI '{new string('a', 39)}...' on page 1,", Refusal("Save", d), StringComparison.Ordinal);
    }

    // A Link element that is not in the registered tree is not written, so its reference does not count.
    [Fact]
    public void ALinkElementOutsideTheTreeDoesNotCount()
    {
        var link = Link();
        var d = With(link);
        new PdfStructElem("Link").AddLinkReference(d.Pages[0], link);

        Assert.StartsWith(What, Refusal("Save", d), StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkElementBelowAnotherElementCounts()
    {
        var link = Link();
        var d = With(link);
        var sect = new PdfStructElem("Sect");
        sect.AddChild(new PdfStructElem("Link").AddLinkReference(d.Pages[0], link));
        d.RegisterStructElem(sect);

        Assert.NotEmpty(Write("Save", d, new MemoryStream()));
    }

    [Theory]
    [InlineData("Save")]
    [InlineData("SaveAsync")]
    [InlineData("PrepareForSigning")]
    public void AHiddenLinkIsExempt(string path) =>
        Assert.NotEmpty(Write(path, With(Link(flags: PdfAnnotationFlags.Print | PdfAnnotationFlags.Hidden)), new MemoryStream()));

    // The page is 612 by 792. Outside it, or touching an edge, as the numbers are written.
    [Theory]
    [InlineData(612, 100, 700, 120)]
    [InlineData(-50, 100, 0, 120)]
    [InlineData(10, 792, 60, 800)]
    [InlineData(10, -20, 60, 0)]
    [InlineData(700, 900, 800, 950)]
    [InlineData(611.999999, 100, 700, 120)]
    [InlineData(700, 120, 612, 100)]
    public void ARectangleThatMissesThePageOrTouchesItIsExempt(double llx, double lly, double urx, double ury) =>
        Assert.NotEmpty(Write("Save", With(Link(new PdfRectangle(llx, lly, urx, ury), contents: null)), new MemoryStream()));

    [Theory]
    [InlineData(611.99, 100, 700, 120)]
    [InlineData(-50, 100, 0.01, 120)]
    [InlineData(10, 791.99, 60, 800)]
    [InlineData(700, 100, 10, 120)]
    [InlineData(-double.MaxValue, 700, double.MaxValue, 720)]
    public void ARectangleThatOverlapsThePageIsNot(double llx, double lly, double urx, double ury) =>
        Refusal("Save", With(Link(new PdfRectangle(llx, lly, urx, ury))));

    // Invisible and NoView are not among the exemptions of 7.18.1.
    [Theory]
    [InlineData(PdfAnnotationFlags.Invisible)]
    [InlineData(PdfAnnotationFlags.NoView)]
    public void InvisibleAndNoViewAreNotExempt(PdfAnnotationFlags flag) =>
        Refusal("Save", With(Link(flags: PdfAnnotationFlags.Print | flag)));

    // A rectangle that is not finite keeps the exception it had.
    [Theory]
    [InlineData(double.NaN, 700, 272, 720)]
    [InlineData(double.NegativeInfinity, 700, 272, 720)]
    [InlineData(72, 700, double.PositiveInfinity, 720)]
    public void ARectangleThatIsNotFiniteKeepsItsException(double llx, double lly, double urx, double ury)
    {
        var d = With(Link(new PdfRectangle(llx, lly, urx, ury)));
        Assert.Throws<ArgumentException>(() => Write("Save", d, new MemoryStream()));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    public void NoOtherClaimRefusesAnUnreferencedLink(PdfConformance claim) =>
        Assert.NotEmpty(Write("Save", With(Link(contents: null), claim), new MemoryStream()));

    // A link on a page of another document is never written, so it is not judged.
    [Fact]
    public void ALinkOnAPageOfAnotherDocumentIsNotJudged()
    {
        using var other = new PdfDocument();
        var d = NewDoc(PdfConformance.PdfUA1);
        d.AddPage();
        d.RegisterLinkAnnotation(other.AddPage(), Link());

        Assert.NotEmpty(Write("Save", d, new MemoryStream()));
    }

    [Fact]
    public void TheFirstUnreferencedLinkIsNamedByItsPage()
    {
        var d = NewDoc(PdfConformance.PdfUA1);
        d.AddPage();
        d.RegisterLinkAnnotation(d.AddPage(), Link());

        Assert.Contains("on page 2,", Refusal("Save", d), StringComparison.Ordinal);
    }
}
