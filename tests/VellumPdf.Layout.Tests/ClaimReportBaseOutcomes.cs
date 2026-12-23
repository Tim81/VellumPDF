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
        { "item that is its own child", PdfConformance.PdfUA1, false, "saved CE7A9DDCBB0B675C10C8EA7AE313FE01FB72A44C9B9A7B4C00F94362E74BFA16" },
        { "item that is its own child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "item that is its own child", PdfConformance.PdfA2a, false, "saved 98AE7B2575F0910FBD64644A8F90568E2580FE44FB034D706C944F5599C7BE83" },
        { "item that is its own child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfUA1, false, "saved D31A981B4AC5B80A8854C4EC815FE8DEAEB8D3418B1369EF4274E405A7952F8C" },
        { "two items that are each other's child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfA2a, false, "saved A603ED1FB952ED1C45F966C2B7B59F0952A3FC9C3D997E45A0F23DA660A83A1A" },
        { "two items that are each other's child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "chain of 100000 items", PdfConformance.PdfUA1, false, "saved 9BECAB64EF4B6CA6665A010370F8819358DC62415DC4F5A00B9CEE4AFE57DEA7" },
        { "chain of 100000 items", PdfConformance.PdfUA1, true, "saved 7C876038B9E5CC521E679E8F39EF6A5DDF557C4658F271DC37EBE54BB9F4B986" },
        { "chain of 100000 items", PdfConformance.PdfA2a, false, "saved 08F482FF502023534E9489F05CE9E570E6D5B76FD1845AD8221F6DE0A44FDA44" },
        { "chain of 100000 items", PdfConformance.PdfA2a, true, "saved 0B07B351ABC4EA45995AAFD393EE116AF59068CA6384FE68C5F1D1ED790F4B89" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, false, "saved 6088D430ECE73B208223CA6742D604850E0E90B258A510E71EB091D9C5F33721" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, true, "saved 315650E3C519BDE5F7342BA22B3E98593C41E954398249921098C17DCA061B1C" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, false, "saved C5F866828E0CF81AD8DFAC7588804D16BA27DD1216FEC19F5EC6365C4F4B8FC2" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, true, "saved 230B75F3D2D0E01FA171A8E68EA0BD3A05EA1E248CD5F498D3C08FB286D854F4" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 664B22229201040223039E481BCF1EAC99E0409E72EF506F596BCA8CD279F7A1" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 664B22229201040223039E481BCF1EAC99E0409E72EF506F596BCA8CD279F7A1" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 1F3192EA2F26F762840E0853B5988312D2D2A876C7C6D7FF661781B384050B98" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 1F3192EA2F26F762840E0853B5988312D2D2A876C7C6D7FF661781B384050B98" },
        { "list item, no document language", PdfConformance.PdfUA1, false, "saved C3162BE104454037B6E9988D1AEC32B53D95092F5294BDECDB36E68EBE01E97A" },
        { "list item, no document language", PdfConformance.PdfUA1, true, "saved C3162BE104454037B6E9988D1AEC32B53D95092F5294BDECDB36E68EBE01E97A" },
        { "list item, no document language", PdfConformance.PdfA2a, false, "saved DDE422A419FCED1AB07E88DC3793B76ADCFEB7F00D75B453E8D5C36E18D2609F" },
        { "list item, no document language", PdfConformance.PdfA2a, true, "saved DDE422A419FCED1AB07E88DC3793B76ADCFEB7F00D75B453E8D5C36E18D2609F" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, false, "saved AB343965CE9923D6E4ACFB33DA4904C0B01D53F8890DCB3E222523DF9154E699" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, true, "saved AB343965CE9923D6E4ACFB33DA4904C0B01D53F8890DCB3E222523DF9154E699" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, false, "saved AC7198708939468C7B80616F752D0C759695E708C0B62926D90B5DB3371BBD9F" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, true, "saved AC7198708939468C7B80616F752D0C759695E708C0B62926D90B5DB3371BBD9F" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved E1F41199F6952686DE74670FC4014D34355FD5DAD5375D8D333F2FC173D1A3F5" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved E1F41199F6952686DE74670FC4014D34355FD5DAD5375D8D333F2FC173D1A3F5" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 3DCA1E7066ACC634DB5A31194692ADC077FC407A82781994B487DA15973B8D44" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 3DCA1E7066ACC634DB5A31194692ADC077FC407A82781994B487DA15973B8D44" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 73623D13462B893D42ECC192536C5AE8699D5082729ED668039205BB11B58660" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 73623D13462B893D42ECC192536C5AE8699D5082729ED668039205BB11B58660" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 71EEBD64E82620FCE5BD49C07D9E243307677D1B93615101525C035A92EF19C1" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 71EEBD64E82620FCE5BD49C07D9E243307677D1B93615101525C035A92EF19C1" },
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
