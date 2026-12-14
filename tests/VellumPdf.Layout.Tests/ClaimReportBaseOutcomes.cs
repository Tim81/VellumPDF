// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the save of a list graph, a table, a note, an anchored block or an image does, pinned as the
/// SHA-256 of the file or as the exception, for documents that trigger a claim report (#748, #749)
/// or whose list graph a pre-layout walk could fail on (a loop, a chain of 100,000 items, a
/// subtree shared by 40 levels). Each outcome was recorded on a detached checkout of 7c873852,
/// before the reports existed, with <see cref="ClaimReportBaseCases"/> and
/// <see cref="ClaimReportSupport"/> copied in unchanged, and checked on this branch afterwards. The
/// save reads the diagnostics for none of them: strict mode is off.
/// </summary>
public sealed class ClaimReportBaseOutcomes
{
    public static TheoryData<string, PdfConformance, bool, string> Outcomes => new()
    {
        { "item that is its own child", PdfConformance.PdfUA1, false, "saved 5B48A0886E4B461143F1517A809B89542DC83D79CA25F27E2F761D9EBE67693A" },
        { "item that is its own child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "item that is its own child", PdfConformance.PdfA2a, false, "saved B742CBE8463448EA67EF95F7E6196E4CB139F3CD0EE3D7CC22DAAE753308AA34" },
        { "item that is its own child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfUA1, false, "saved 53B3BBCE5EBC8BE8744D704D80A42E73C23DB4D6FD18129EE4C8EF9166C35560" },
        { "two items that are each other's child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfA2a, false, "saved 144E108F64F83579E4C3C13902FEA4507B3B18C8DB807529D1F10C18FCD017FC" },
        { "two items that are each other's child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "chain of 100000 items", PdfConformance.PdfUA1, false, "saved 0E2C264396FE6D3A0AFC2C4323998298707A839D17172827829580A79C104587" },
        { "chain of 100000 items", PdfConformance.PdfUA1, true, "saved BD444AD189DB4205C8D19A0059483CE5F03CD81F4010DEAB374D5926D619BA3B" },
        { "chain of 100000 items", PdfConformance.PdfA2a, false, "saved CB4E9E308D4249B23697C9A5A8AFC46F2CB614E55E7E2741FA9A4CD830E66E0C" },
        { "chain of 100000 items", PdfConformance.PdfA2a, true, "saved 6CA9FFB80A238773DEA85894CF8EB83CE45AAB5F65FE9D9D91840D5D625F0B28" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, false, "saved C07BF5035ACC65D87FE2CEF69443A87FFF0B47547686CA54F1B84ADC474E2FAF" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, true, "saved 93B44B52BA8CF7F42AF941C7A889B450A016C12A845C93A7F7097D4E947E0632" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, false, "saved A986BC20D9FBE9B503973D9CB39FA4545EDFBBA69F2C0615819910CA43A090F9" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, true, "saved EC6B507A9E7BA3A89F7D65F53A389792292012E9774C8C42D2BE622E4CB57706" },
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
        { "image with alternate text and a subject, no document language", PdfConformance.PdfUA1, false, "saved 6458DA15C2CD99BE3D7929CEDFBEFA992F164D56F552A9C986B9BF04382C3374" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfUA1, true, "saved 6458DA15C2CD99BE3D7929CEDFBEFA992F164D56F552A9C986B9BF04382C3374" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfA2a, false, "saved A5BA8208D387B4C4924FAD1439C1BC74263B20BD2860BEDEB9F2709E56A999E2" },
        { "image with alternate text and a subject, no document language", PdfConformance.PdfA2a, true, "saved A5BA8208D387B4C4924FAD1439C1BC74263B20BD2860BEDEB9F2709E56A999E2" },
    };

    [Theory]
    [MemberData(nameof(Outcomes))]
    public void Save_underAClaim_doesWhatItDidBeforeTheReports(string name, PdfConformance claim, bool nested, string expected)
    {
        var actual = ClaimReportBaseCases.Outcome(ClaimReportBaseCases.Build(name, claim, nested));
        Assert.True(expected == actual, $"{name}, {claim}, nested {nested}: {actual}");
    }
}
