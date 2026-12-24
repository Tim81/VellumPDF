// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the save of a list graph, a table, a note, an anchored block or an image does, pinned as the
/// SHA-256 of the file or as the exception, for documents that trigger a claim report (#748, #749)
/// or whose list graph a pre-layout walk could fail on (a loop, a chain of 100,000 items, a
/// subtree shared by 40 levels). The outcomes were recorded on a detached checkout of 7c873852,
/// before the reports existed, with <see cref="ClaimReportBaseCases"/> and
/// <see cref="ClaimReportSupport"/> copied in unchanged, except these 12: the saved files of the
/// item that is its own child and of the two items that are each other's child (nested off), and of
/// the chain and the 40 levels (nested off and on), under both claims. They were recorded again for
/// #753, because the second-level bullet U+25E6 is outside the Latin set and the DejaVu descriptor
/// is now Symbolic. The save reads the diagnostics for none of them: strict mode is off.
/// The four image outcomes were recorded again for #587: the Figure of an image now carries a BBox.
/// </summary>
public sealed class ClaimReportBaseOutcomes
{
    public static TheoryData<string, PdfConformance, bool, string> Outcomes => new()
    {
        // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
        { "item that is its own child", PdfConformance.PdfUA1, false, "saved 0B2897B25489923FC36DF971ABD1B673C8392B4BEDFF1CDD43670229114E4C54" },
        { "item that is its own child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "item that is its own child", PdfConformance.PdfA2a, false, "saved 173393E2E8C1120E4C46727C3C7E14AD9F5185B67D96199F82006A79ECC8A490" },
        { "item that is its own child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfUA1, false, "saved 4E9C562C76EAD89BC2D04D8A30D01DC76B4B75C5A20CF279C81E60D007E725CF" },
        { "two items that are each other's child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfA2a, false, "saved 6A6369CDE81045F704532851E89BB561B5EF04A40E5641D227E4F3A70295D302" },
        { "two items that are each other's child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "chain of 100000 items", PdfConformance.PdfUA1, false, "saved E837DCB6A67F3EED10D22AB8CC5234DE369066E9317DBB606EC7ADF64BCD1F3C" },
        { "chain of 100000 items", PdfConformance.PdfUA1, true, "saved 49549E6AAA7C9A66A93747F63F1456ABF03EB1130C25DE01AB96925FCE8E50A8" },
        { "chain of 100000 items", PdfConformance.PdfA2a, false, "saved 10C09771A3FC25E05B8A22363295784DEB1757E22B194F4C53460696432098A0" },
        { "chain of 100000 items", PdfConformance.PdfA2a, true, "saved 72826FF0D874595E45BF58AF78EB639C51FE551854677A1876D866996ABBA0C0" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, false, "saved 4D0DAEF6E5FEF453EC0E788ECB7F7980E99CA290B011D64BE7940690D1227708" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, true, "saved 2AF4FCD7F0F3981EADE709AFD21C414474603C057F2DEFD0ADA91F11D4426F78" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, false, "saved 53E60615268BC7D0EE0CFC19FD6816F851A02C17BAC3DC2666C2B8E80F36A2B3" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, true, "saved 6302DB1E28A1A56A979E0C6513F742609BE27106F4405E781EB61B1A8D592682" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 63E0EFE0ED2D1D632E66319EB3F70E86AE9849B6C56627DF26D3A2C227A3A2FC" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 63E0EFE0ED2D1D632E66319EB3F70E86AE9849B6C56627DF26D3A2C227A3A2FC" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 157857F7F5F8E343D1C5F7F3674981796F9EBDCF1969CC8F0FB681FD8C104E01" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 157857F7F5F8E343D1C5F7F3674981796F9EBDCF1969CC8F0FB681FD8C104E01" },
        { "list item, no document language", PdfConformance.PdfUA1, false, "saved C3E222B5153C2EF9008740C8552238EC2BD16163EDEBD9F92414F88BFAE0FB8D" },
        { "list item, no document language", PdfConformance.PdfUA1, true, "saved C3E222B5153C2EF9008740C8552238EC2BD16163EDEBD9F92414F88BFAE0FB8D" },
        { "list item, no document language", PdfConformance.PdfA2a, false, "saved 6F70EC545720FCC48677811CAE2DC420D60D399231121417FC94CF50287D5D57" },
        { "list item, no document language", PdfConformance.PdfA2a, true, "saved 6F70EC545720FCC48677811CAE2DC420D60D399231121417FC94CF50287D5D57" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 12337EF6670ECABDE49CE81314DB42460B8F6EC2F0340C5B6D7E3253B12E6FB7" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 12337EF6670ECABDE49CE81314DB42460B8F6EC2F0340C5B6D7E3253B12E6FB7" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 9AFDAB2BCB92E0E635AE0DC90641E50CA7358B39F0A7EA2A6E83012E945E784D" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 9AFDAB2BCB92E0E635AE0DC90641E50CA7358B39F0A7EA2A6E83012E945E784D" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved E9CCEAEB541741A03A65B4E8CE059B862E7619D53F4B9090828340D96B3BC10B" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved E9CCEAEB541741A03A65B4E8CE059B862E7619D53F4B9090828340D96B3BC10B" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved A4299FC581B9F41E2A2F7E0871883F23E2A2763094D9188B2B2E4E9946174B38" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved A4299FC581B9F41E2A2F7E0871883F23E2A2763094D9188B2B2E4E9946174B38" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 3E52EC5EE770C24C6BF4B24C45648EC1A95D2EC8EE9EB8CE0A664DDFA1CD27AF" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 3E52EC5EE770C24C6BF4B24C45648EC1A95D2EC8EE9EB8CE0A664DDFA1CD27AF" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 40CA96080F2DAE2C398CBF0B83EC65DA09950D8FA705310B2FD0E039A07810CF" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 40CA96080F2DAE2C398CBF0B83EC65DA09950D8FA705310B2FD0E039A07810CF" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfUA1, false, "saved 3689342E08DF0166B927E1AE042F8CA1239CE6C69693E51D00F4B6C117E5B053" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfUA1, true, "saved 3689342E08DF0166B927E1AE042F8CA1239CE6C69693E51D00F4B6C117E5B053" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfA2a, false, "saved F669068E6C11F0CE1B03808413887313F918BCF498D98C9C51DB9AE1A480F7B7" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfA2a, true, "saved F669068E6C11F0CE1B03808413887313F918BCF498D98C9C51DB9AE1A480F7B7" },
    };

    [Theory]
    [MemberData(nameof(Outcomes))]
    public void Save_underAClaim_doesWhatItDidBeforeTheReports(string name, PdfConformance claim, bool nested, string expected)
    {
        var actual = ClaimReportBaseCases.Outcome(ClaimReportBaseCases.Build(name, claim, nested));
        Assert.True(expected == actual, $"{name}, {claim}, nested {nested}: {actual}");
    }
}
