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
/// A difference means a file that was valid came out changed: a subset whose characters are all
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
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        Pin("425FFB46BC6E2E589809192401DFD86279568CF9FCF9F3991DF2BAD3FC4CADDE", Save(KernelDocument(PdfConformance.None, Faces(Standard14.Helvetica, Standard14.HelveticaBold))));

    [Fact]
    public void FourLiberationFacesInAFileWithNoClaimKeepTheirBytes() =>
        Pin("A53823AE83528D0635809D3B7087320EBF4C583242D25A3BC5D040C32CB2BFD7", Save(KernelDocument(PdfConformance.None,
            Faces(Standard14.Helvetica, Standard14.HelveticaBold, Standard14.TimesRoman, Standard14.CourierBold))));

    [Fact]
    public void OneLiberationFaceInAPdfA2bFileKeepsItsBytes() =>
        Pin("A7696C67299FC85C774B1899F4F87A936D7CC87093797A0C223A8D5ED69DBD56", Save(KernelDocument(PdfConformance.PdfA2b, Faces(Standard14.Helvetica))));

    [Fact]
    public void ADejaVuAndASourceSansSubsetWithDifferentTagsInAPdfA2bFileKeepTheirBytes() =>
        Pin("99E3692F0CD963F96D7308ACD08B56189DDFDDA64C3B509B21EC1F4F460A1109", Save(KernelDocument(PdfConformance.PdfA2b, (DejaVu, "Hello"), (SourceSans, "Hello \u00E9"))));

    [Fact]
    public void ASoftHyphenInADejaVuSubsetKeepsItsBytes() =>
        Pin("5187E1698492328F90689D0784A32E00DF47B4F23235DE3C4DADB0C11173AF06", Save(KernelDocument(PdfConformance.PdfA2b, (DejaVu, "Hello\u00ADworld"))));

    [Fact]
    public void ASpaceStandInForAnAbsentNarrowNoBreakSpaceKeepsItsBytes() =>
        Pin("5873809AE17007AA8F8FC8D81D9E14AEB6E5126388A03A3A513463C47FAE6DC9", Save(KernelDocument(PdfConformance.PdfA2b,
            (Standard14Substitutes.GetFontProgram(Standard14.CourierBold), "Hello\u202Fworld"))));

    private static (byte[] Font, string Text)[] Faces(params Standard14[] faces) =>
        [.. faces.Select(f => (Standard14Substitutes.GetFontProgram(f), "Hello"))];

    private static readonly Dictionary<PdfConformance, string> LatinGlyf = new()
    {
        [PdfConformance.None] = "5B69407B9F82DB9DEA42DC377FA0E2E91F51D255083FE9DB1555F5BD9F81F2CE",
        [PdfConformance.PdfA2b] = "37A7E6CEA80CCD64D0130B9B3F80C67017C3D397C8C3957279694F49DD918F63",
        [PdfConformance.PdfA2u] = "7661E890DA1C56BE78D5F731BD3426A99ADF0425644C48E497A83C147CC54479",
        [PdfConformance.PdfA2a] = "1841EB26501C95451C6FC9B62DA4F7D059A70D42BFE4F4F83313C148B192B09E",
        [PdfConformance.PdfUA1] = "A09B0F1378AC1E03DA317AAF6C3021AE40E9CFBD68F2C42A49A32D413092DE51",
    };

    private static readonly Dictionary<PdfConformance, string> LatinCff = new()
    {
        [PdfConformance.None] = "EAA806CF23486F3D6DF0FC7FF3B392B41C1DA66AD5342380285ED2E0C8CF1727",
        [PdfConformance.PdfA2b] = "18FA354B8EE8703A14BC1ECA5CDA2FB50B85D2F9967AB764D6928DE6B19FCB65",
        [PdfConformance.PdfA2u] = "7AB7E0EAA0C13A32CACF6F8AA2C24C382B075BB503157C3C7B772F79BF4666DD",
        [PdfConformance.PdfA2a] = "A522638DB5EEBA21D85460596160BDBD5B0B692BCCA5CFE6983229B9A75CA51E",
        [PdfConformance.PdfUA1] = "51EF4AF1A1BB5BFC8721F3B213BDB6F4F64C8FB63AB0A45FA4473AF20947069A",
    };
}
