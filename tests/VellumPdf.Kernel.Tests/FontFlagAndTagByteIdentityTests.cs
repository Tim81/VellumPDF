// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// #753 and #754 pins for files the fixes must leave alone: the bytes after normalisation (every Flate
/// stream inflated, xref offsets blanked, so the compressor of the runtime drops out). Each value was
/// recorded on 7c873852, before either fix, with this same body, which uses no member the fixes add.
/// A difference means a file that was valid came out changed (R1): a subset whose characters are all
/// in the Adobe standard Latin set, or a file written as PDF 2.0, or a PDF 1.7 file whose subset tags
/// were already different.
/// </summary>
public sealed class FontFlagAndTagByteIdentityTests
{
    private static void Pin(string expected, byte[] saved) =>
        Assert.True(expected == CatalogGoldenTests.NormalisedSha256(saved), $"computed {CatalogGoldenTests.NormalisedSha256(saved)}");

    // Every character is in the Latin set (clause D.2) or is U+00A0, which note 6 of ISO 32000-1 D.2 makes the space: a no-break
    // space, an en dash, curly quotes, the euro sign and the fi ligature, none of them in Latin-1 proper.
    private const string LatinText = "Hello, w\u00F6rld \u20AC\u00A0\u2013 \u2018q\u2019 \u201Cr\u201D \uFB01";

    private const string SourceSansLatin = "Hello \u00E9 \u2014 \u201Cq\u201D";

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ALatinOnlyGlyfSubsetKeepsItsBytes(PdfConformance claim) =>
        Pin(LatinGlyf[claim], Save(KernelDocument(claim, (DejaVu, LatinText))));

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ALatinOnlyCffSubsetKeepsItsBytes(PdfConformance claim) =>
        Pin(LatinCff[claim], Save(KernelDocument(claim, (SourceSans, SourceSansLatin))));

    [Fact]
    public void TwoLiberationFacesInAFileWithNoClaimKeepTheirBytes() =>
        Pin("C023AF400D6BBC797FC819D330E404E361A39C4C4BA82D5F85BB9F40AFBB5D92", Save(KernelDocument(PdfConformance.None, Faces(Standard14.Helvetica, Standard14.HelveticaBold))));

    [Fact]
    public void FourLiberationFacesInAFileWithNoClaimKeepTheirBytes() =>
        Pin("F7ABEBFA6797A6F19F2D5B054169EEAB8586A9A678B236263523D866C4BFD413", Save(KernelDocument(PdfConformance.None,
            Faces(Standard14.Helvetica, Standard14.HelveticaBold, Standard14.TimesRoman, Standard14.CourierBold))));

    [Fact]
    public void OneLiberationFaceInAPdfA2bFileKeepsItsBytes() =>
        Pin("65FE594BD290781725B929391954FE5179BD0D580BA6ED91ED360AC1D9171DFD", Save(KernelDocument(PdfConformance.PdfA2b, Faces(Standard14.Helvetica))));

    [Fact]
    public void ADejaVuAndASourceSansSubsetWithDifferentTagsInAPdfA2bFileKeepTheirBytes() =>
        Pin("409639C5A3D3782BB4EAE0ACF4C2D3D1E46096981341F78639406724508EA37E", Save(KernelDocument(PdfConformance.PdfA2b, (DejaVu, "Hello"), (SourceSans, "Hello \u00E9"))));

    [Fact]
    public void ASoftHyphenInADejaVuSubsetKeepsItsBytes() =>
        Pin("3C7213B4C757057DD01D65F275558FF123477AC9073232AE5F1EE0A17628EF9C", Save(KernelDocument(PdfConformance.PdfA2b, (DejaVu, "Hello\u00ADworld"))));

    [Fact]
    public void ASpaceStandInForAnAbsentNarrowNoBreakSpaceKeepsItsBytes() =>
        Pin("DB4D5715D68BCF5A80562813F522F5BE865855757C8383B6F92A31C1DFABE38B", Save(KernelDocument(PdfConformance.PdfA2b,
            (Standard14Substitutes.GetFontProgram(Standard14.CourierBold), "Hello\u202Fworld"))));

    private static (byte[] Font, string Text)[] Faces(params Standard14[] faces) =>
        [.. faces.Select(f => (Standard14Substitutes.GetFontProgram(f), "Hello"))];

    private static readonly Dictionary<PdfConformance, string> LatinGlyf = new()
    {
        [PdfConformance.None] = "E8CDA8DBA194C8018015CF88335386D702E3CE712F1B5B4008F4C7188878AC18",
        [PdfConformance.PdfA2b] = "8AF8984240F8B22656D27D50E6CF1A3A10CFECAF730FE099BB8182F9976F3118",
        [PdfConformance.PdfA2u] = "F0951CD33333A345835B6A3B7A1A5E6BFF01582CF6E96C2F30B42B40C2ADD854",
        [PdfConformance.PdfA2a] = "A82673EABD04A78F6ED25AFCE8731154D58F3D6ECAB7CEE0823C8B52F5E0BE93",
        [PdfConformance.PdfUA1] = "1AF9DEBF5D3B917BF88D689C6CD61A14F2F12DD1DD6A99C6C5247718EEAB4298",
    };

    private static readonly Dictionary<PdfConformance, string> LatinCff = new()
    {
        [PdfConformance.None] = "441E88C66614B6B6E91DFEBA706415FDF1C84C978885224461D7FF7EC8F853D2",
        [PdfConformance.PdfA2b] = "2EFD2AC73A87D138409A65588AC61B649E1EED26CA480919952E9170F891AD77",
        [PdfConformance.PdfA2u] = "27814C1368855EE281CF4450BA10ED2755264BC638BD44E34A0AE87A5BD4DFAB",
        [PdfConformance.PdfA2a] = "998D82C1451C13F50EE2C614EECE8B97E1A95BA3BF75FAE7C5536F33CFDE9BE7",
        [PdfConformance.PdfUA1] = "35BA13F838414A319F05B5D125C90A85C420EE1693F3F8198F4C934B6208EAC1",
    };
}
