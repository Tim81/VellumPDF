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
        { "item that is its own child", PdfConformance.PdfUA1, false, "saved 8061E1D4C36A8540A19C37A46ADDA67202845829B2A3FA0868A3E89F6CF28780" },
        { "item that is its own child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "item that is its own child", PdfConformance.PdfA2a, false, "saved CDD93905FD80B00D47380764C3E7FE0A26D189E91FCF0FE3692453B789E2D72C" },
        { "item that is its own child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfUA1, false, "saved FC8D779424B01514A864F82BED9E8EB0D7ED567588559B9265A951407D63DB6A" },
        { "two items that are each other's child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfA2a, false, "saved 142B28961EB849DDC153F59B39561BDA9513E800722C028434C536D185522011" },
        { "two items that are each other's child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "chain of 100000 items", PdfConformance.PdfUA1, false, "saved 1B67F61EDDF9CF60062E9337454A672E5DF222F8F2B8BE0C405F20B38302DBE8" },
        { "chain of 100000 items", PdfConformance.PdfUA1, true, "saved AFB7CF10D0BC25E35433B3141597DC6CA37297FD70769DA3F373005642FE6686" },
        { "chain of 100000 items", PdfConformance.PdfA2a, false, "saved 17E5555B79DCFB9629C983F48A6D6CCDA0BDA94DCF3DA21832E98167CCD5D5E3" },
        { "chain of 100000 items", PdfConformance.PdfA2a, true, "saved 1AD84E4F5B0F40AEE8E12497CA2FBF580DFA65C2C2E454BC0B86AA6363745A6E" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, false, "saved A896CC781E8E97322A6265FD213B14CAC71F9193B7DF0A48E2C2173CD4AC0CB5" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, true, "saved E670467B0B266C4221555338A0525C3F0A142B595631F79475B09A82A8997708" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, false, "saved B7726682ACE817A6ACEDC4932312BB5330AE55C5221251D5177E5EFFF6A82B15" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, true, "saved 7EF7EF2959B71A09B863255F5242F37ABFE6C8CDC28A607E5449BA11197AF1C9" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 1C0290F9B766EFA9CF12B33ABF8DDD485504B4DF8FC9620E1A009C374A9913DD" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 1C0290F9B766EFA9CF12B33ABF8DDD485504B4DF8FC9620E1A009C374A9913DD" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, false, "saved BB91B4D5F2E4DD5E2D9AA47B6240A16EF0A9828BB3C302EB3FF5F996906B600E" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, true, "saved BB91B4D5F2E4DD5E2D9AA47B6240A16EF0A9828BB3C302EB3FF5F996906B600E" },
        { "list item, no document language", PdfConformance.PdfUA1, false, "saved C3E222B5153C2EF9008740C8552238EC2BD16163EDEBD9F92414F88BFAE0FB8D" },
        { "list item, no document language", PdfConformance.PdfUA1, true, "saved C3E222B5153C2EF9008740C8552238EC2BD16163EDEBD9F92414F88BFAE0FB8D" },
        { "list item, no document language", PdfConformance.PdfA2a, false, "saved 6F70EC545720FCC48677811CAE2DC420D60D399231121417FC94CF50287D5D57" },
        { "list item, no document language", PdfConformance.PdfA2a, true, "saved 6F70EC545720FCC48677811CAE2DC420D60D399231121417FC94CF50287D5D57" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 639D6CE46AB3D135DD9CC0C23B5B6D23194593D65C38E3A7D8CA2BE49D049CE1" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 639D6CE46AB3D135DD9CC0C23B5B6D23194593D65C38E3A7D8CA2BE49D049CE1" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 71D9CF27A0E9C8A62A3280989D2B4735CA8DFD9E94D7A6F036F37E1C4E7865F0" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 71D9CF27A0E9C8A62A3280989D2B4735CA8DFD9E94D7A6F036F37E1C4E7865F0" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved E5E44BEAEBED2AA16BBF5809F239F59C5E7A19D1522645135EDF4B7701F7DD20" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved E5E44BEAEBED2AA16BBF5809F239F59C5E7A19D1522645135EDF4B7701F7DD20" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 0157AC199E0F94C9A3EE8B0A773365820A6C75AC803359C99C80DA4CB2C2B922" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 0157AC199E0F94C9A3EE8B0A773365820A6C75AC803359C99C80DA4CB2C2B922" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 7F00E3FA997B29E277F32CE57B9B81200B72A5A0DDF9C0D6385ED38B252D915C" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 7F00E3FA997B29E277F32CE57B9B81200B72A5A0DDF9C0D6385ED38B252D915C" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved F09B2652BC7C83A0CDCC41329DE676506BD379842A7ECFF972119EB11218F6F5" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved F09B2652BC7C83A0CDCC41329DE676506BD379842A7ECFF972119EB11218F6F5" },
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
