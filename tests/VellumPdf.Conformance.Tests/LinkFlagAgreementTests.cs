// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using KernelConformance = VellumPdf.Document.PdfConformance;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The save under a PDF/A-2 claim refuses the link flags that the preflight reports, and no other
/// (ISO 19005-2, 6.3.2).
/// </summary>
public sealed class LinkFlagAgreementTests
{
    [Fact]
    public void TheSaveAndThePreflightAgreeOnEveryCombinationOfTheFlags()
    {
        for (var bits = 0; bits < 1 << 10; bits++)
        {
            var flags = (PdfAnnotationFlags)bits;

            var reported = PdfPreflight
                .Validate(Saved(KernelConformance.None, flags)!, PdfConformance.PdfA2B)
                .Assertions.Any(a => a.RuleId == "ISO19005-2:6.3-annotation" && a.Message.Contains("flag", StringComparison.Ordinal));

            Assert.True(
                reported == (Saved(KernelConformance.PdfA2b, flags) is null),
                $"flags {flags}: the preflight reports {reported}");
        }
    }

    // The saved file, or null where the save refuses it.
    private static byte[]? Saved(KernelConformance claim, PdfAnnotationFlags flags)
    {
        using var document = new PdfDocument { Conformance = claim };
        document.Info.Title = "T";
        var page = document.AddPage();
        document.RegisterLinkAnnotation(
            page,
            new PdfLinkAnnotation { Rect = new PdfRectangle(72, 700, 272, 720), Uri = "https://example.com/", Flags = flags });
        var stream = new MemoryStream();
        try
        {
            document.Save(stream);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return stream.ToArray();
    }
}
