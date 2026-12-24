// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using VellumPdf.Signing;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Under a PDF/A-2 claim a link whose flags break ISO 19005-2, 6.3.2 is refused by the save (#613, item U6).
/// </summary>
public sealed class LinkFlagRefusalTests
{
    private const PdfAnnotationFlags Print = PdfAnnotationFlags.Print;

    public static TheoryData<string> Paths => ["Save", "SaveAsync", "PrepareForSigning"];

    public static TheoryData<PdfConformance, PdfAnnotationFlags> Refused
    {
        get
        {
            var data = new TheoryData<PdfConformance, PdfAnnotationFlags>();
            foreach (var claim in new[] { PdfConformance.PdfA2a, PdfConformance.PdfA2b, PdfConformance.PdfA2u })
            {
                data.Add(claim, PdfAnnotationFlags.None);
                data.Add(claim, Print | PdfAnnotationFlags.Hidden);
                data.Add(claim, Print | PdfAnnotationFlags.Invisible);
                data.Add(claim, Print | PdfAnnotationFlags.NoView);
                data.Add(claim, Print | PdfAnnotationFlags.ToggleNoView);
            }

            return data;
        }
    }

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
                var prepared = d.PrepareForSigning(new SignaturePlaceholderOptions());
                destination.Write(prepared);
                return prepared;
        }
    }

    private static PdfLinkAnnotation Link(PdfAnnotationFlags flags, PdfRectangle? rect = null) =>
        new() { Rect = rect ?? new PdfRectangle(72, 700, 272, 720), Uri = "https://example.com/", Flags = flags };

    // Two pages, the link on the second.
    private static PdfDocument With(PdfConformance claim, PdfLinkAnnotation link)
    {
        var d = new PdfDocument { Conformance = claim };
        d.Info.Title = "T";
        d.AddPage();
        d.RegisterLinkAnnotation(d.AddPage(), link);
        return d;
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void FlagsThatThePdfAClaimForbidsAreRefusedAndNothingIsWritten(PdfConformance claim, PdfAnnotationFlags flags)
    {
        var d = With(claim, Link(flags));
        var destination = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => d.Save(destination));

        Assert.Contains("has the annotation flags", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(0, destination.Length);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void TheMessageSaysWhatTheValueTheLimitTheReasonAndTheFix(string path)
    {
        var d = With(PdfConformance.PdfA2b, Link(Print | PdfAnnotationFlags.Hidden));
        var destination = new MemoryStream();

        var message = Assert.Throws<InvalidOperationException>(() => Write(path, d, destination)).Message;

        Assert.Equal(
            "Link 1 on page 2 has the annotation flags Hidden, Print. The document claims PDF/A-2b, and ISO 19005-2, " +
            "6.3.2 requires the Print flag set and the Hidden, Invisible, ToggleNoView and NoView flags clear, so the " +
            "saved file would not comply. A registered link cannot be changed or removed. Set Conformance to None and " +
            "save this document again, or create a new document and leave Flags at its default, " +
            "PdfAnnotationFlags.Print. Nothing was written.",
            message);
        Assert.Equal(0, destination.Length);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void TheDocumentSavesOnceTheClaimIsRemoved(string path)
    {
        var d = With(PdfConformance.PdfA2b, Link(PdfAnnotationFlags.None));
        Assert.Throws<InvalidOperationException>(() => Write(path, d, new MemoryStream()));

        d.Conformance = PdfConformance.None;

        Assert.NotEmpty(Write(path, d, new MemoryStream()));
    }

    [Theory]
    [InlineData(PdfConformance.None, PdfAnnotationFlags.None)]
    [InlineData(PdfConformance.None, PdfAnnotationFlags.Hidden)]
    [InlineData(PdfConformance.PdfUA1, Print | PdfAnnotationFlags.Hidden)]
    [InlineData(PdfConformance.PdfA2b, Print)]
    [InlineData(
        PdfConformance.PdfA2b,
        Print | PdfAnnotationFlags.ReadOnly | PdfAnnotationFlags.Locked | PdfAnnotationFlags.NoZoom
        | PdfAnnotationFlags.NoRotate | PdfAnnotationFlags.LockedContents)]
    public void OtherFlagsAndClaimsSaveAsBefore(PdfConformance claim, PdfAnnotationFlags flags)
    {
        var d = With(claim, Link(flags));
        var destination = new MemoryStream();

        d.Save(destination);

        Assert.Contains($"/F {(int)flags}", System.Text.Encoding.Latin1.GetString(destination.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkOnAPageOfAnotherDocumentIsNotJudged()
    {
        using var other = new PdfDocument();
        var d = With(PdfConformance.PdfA2b, Link(Print));
        d.RegisterLinkAnnotation(other.AddPage(), Link(PdfAnnotationFlags.None));

        Assert.NotEmpty(Write("Save", d, new MemoryStream()));
    }

    // What 2.3.3 refused keeps its exception type.
    [Fact]
    public void ARectangleThatIsNotFiniteKeepsItsException()
    {
        var d = With(PdfConformance.PdfA2b, Link(PdfAnnotationFlags.None, new PdfRectangle(double.NaN, 0, 10, 10)));

        Assert.Throws<ArgumentException>(() => Write("Save", d, new MemoryStream()));
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public void AWrittenDestinationThatIsNotFiniteKeepsItsException(double left, double top)
    {
        var d = WithDestination(left, top, uri: null);

        Assert.Throws<ArgumentException>(() => Write("Save", d, new MemoryStream()));
    }

    // With a URI the destination is not written, so the flags are the only fault.
    [Fact]
    public void ADestinationThatIsNotWrittenDoesNotHideTheFlags()
    {
        var d = WithDestination(double.NaN, 0, "https://example.com/");

        Assert.Throws<InvalidOperationException>(() => Write("Save", d, new MemoryStream()));
    }

    // The write fails on the null rectangle, after the document is marked written, as it did before.
    [Fact]
    public void ARectangleThatIsNullKeepsItsException()
    {
        var d = With(PdfConformance.PdfA2b, new PdfLinkAnnotation
        {
            Rect = null!,
            Uri = "https://example.com/",
            Flags = PdfAnnotationFlags.None,
        });

        Assert.Throws<NullReferenceException>(() => Write("Save", d, new MemoryStream()));
        var again = Assert.Throws<InvalidOperationException>(() => Write("Save", d, new MemoryStream()));
        Assert.Contains("already", again.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void AFormFontThatLacksAShownCharacterIsReportedBeforeTheFlags(string path)
    {
        var d = With(PdfConformance.PdfA2b, Link(PdfAnnotationFlags.None));
        d.AddTextField(d.Pages[0], "f", new PdfRectangle(72, 600, 272, 620), "\u4E00");
        d.SetFormFont(TestFormFont.Bytes);

        Assert.Throws<ArgumentException>(() => Write(path, d, new MemoryStream()));
    }

    private static PdfDocument WithDestination(double left, double top, string? uri)
    {
        var d = new PdfDocument { Conformance = PdfConformance.PdfA2b };
        d.Info.Title = "T";
        var page = d.AddPage();
        d.RegisterLinkAnnotation(page, new PdfLinkAnnotation
        {
            Rect = new PdfRectangle(72, 700, 272, 720),
            DestPage = page,
            DestLeft = left,
            DestTop = top,
            Uri = uri,
            Flags = PdfAnnotationFlags.None,
        });
        return d;
    }

    [Fact]
    public void ASignaturePagePastTheLastKeepsItsException()
    {
        var d = With(PdfConformance.PdfA2b, Link(PdfAnnotationFlags.None));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => d.PrepareForSigning(new SignaturePlaceholderOptions { SignaturePage = 2 }));
    }
}
