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
/// </summary>
public sealed class ClaimReportBaseOutcomes
{
    public static TheoryData<string, PdfConformance, bool, string> Outcomes => new()
    {
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        { "item that is its own child", PdfConformance.PdfUA1, false, "saved E11582772583BC1F5AA94D5080BC76BA533AA5AA643034F053FA1E89D0D69DB8" },
        { "item that is its own child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "item that is its own child", PdfConformance.PdfA2a, false, "saved 6C54807DA8920FF0B1019D9E3A1B41333F6104B56BB73906E0E75949C8892B40" },
        { "item that is its own child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfUA1, false, "saved DA1A08702CF86E5D3BCD361EF6BCE2B49D546F00BB6CED86041518FD8385AF8F" },
        { "two items that are each other's child", PdfConformance.PdfUA1, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "two items that are each other's child", PdfConformance.PdfA2a, false, "saved A36035F9618B7289DA61DE76F474B7CC8431093D0C096F9C117E5683317DCB64" },
        { "two items that are each other's child", PdfConformance.PdfA2a, true, "InvalidOperationException: The list item \"a\" at level 3 is its own ancestor, so the list has no last level, so a list cannot be" },
        { "chain of 100000 items", PdfConformance.PdfUA1, false, "saved 46E218E22F45BB0D69AC3B39CCF65662619F497EEA30148BCD7FF9D170947A69" },
        { "chain of 100000 items", PdfConformance.PdfUA1, true, "saved 5694674B5D725B7B9E40756F8470643A52D6D21C616DE98B2108322BCD9B0D42" },
        { "chain of 100000 items", PdfConformance.PdfA2a, false, "saved 8DB0D4711E808466BAA82CAA6E7E560708C99E7448C41B5D9C4CF013C08A86AF" },
        { "chain of 100000 items", PdfConformance.PdfA2a, true, "saved CBF688B93873B0B63DC11E95469011085D4ED78EA7F270890030577062EC1F5A" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, false, "saved D231A83BEBE9F6A9AAE99623A989657C8897863CB8DBCB8E82FA576349692EB4" },
        { "40 levels of two items sharing both children", PdfConformance.PdfUA1, true, "saved D9BF3FD7A19405C853E052A6043B680F2D0A14474A0B7154BD69F8379F2F799D" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, false, "saved 1AF5AE54322BC07CD094E9219A6E61AE0DA9BA5E05FD98B19BA46EB250B8C32D" },
        { "40 levels of two items sharing both children", PdfConformance.PdfA2a, true, "saved 3D49F4224DD9F384301656FBA8E870AE6B97BA0C358568D3B0B4C8B2D1BB9860" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 3E0D2C499D306B431EE154D455C26C99F470E43DCC267485BD3E2C2498F6EB47" },
        { "list item with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 3E0D2C499D306B431EE154D455C26C99F470E43DCC267485BD3E2C2498F6EB47" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, false, "saved AF6C668E6F0BFF9E4B83F037EE8D1BC99EF6F1AC0CCFB0861F8F3D350F1FDD01" },
        { "list item with a language that is not a tag", PdfConformance.PdfA2a, true, "saved AF6C668E6F0BFF9E4B83F037EE8D1BC99EF6F1AC0CCFB0861F8F3D350F1FDD01" },
        { "list item, no document language", PdfConformance.PdfUA1, false, "saved C3162BE104454037B6E9988D1AEC32B53D95092F5294BDECDB36E68EBE01E97A" },
        { "list item, no document language", PdfConformance.PdfUA1, true, "saved C3162BE104454037B6E9988D1AEC32B53D95092F5294BDECDB36E68EBE01E97A" },
        { "list item, no document language", PdfConformance.PdfA2a, false, "saved DDE422A419FCED1AB07E88DC3793B76ADCFEB7F00D75B453E8D5C36E18D2609F" },
        { "list item, no document language", PdfConformance.PdfA2a, true, "saved DDE422A419FCED1AB07E88DC3793B76ADCFEB7F00D75B453E8D5C36E18D2609F" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 334B78CC618AB5FDE1BD54781EB56303FBD81659D5BD56556E5E7A51BA69126A" },
        { "cell with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 334B78CC618AB5FDE1BD54781EB56303FBD81659D5BD56556E5E7A51BA69126A" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 68C2051875F2ED8A65ED351FD331AF848DD51D20CDBC111BF39D697A40EE9A31" },
        { "cell with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 68C2051875F2ED8A65ED351FD331AF848DD51D20CDBC111BF39D697A40EE9A31" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved 27F4ABA4412A259D93B3F8A0C2E525ECE444FD05633BE694BB9506B9130E3C7E" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved 27F4ABA4412A259D93B3F8A0C2E525ECE444FD05633BE694BB9506B9130E3C7E" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 37B87BC80193D793B06FF12C8524FC0A093F0C9A2D73D07D2C0B2224A86FB3DD" },
        { "note paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 37B87BC80193D793B06FF12C8524FC0A093F0C9A2D73D07D2C0B2224A86FB3DD" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, false, "saved CEB68E77004AF483C61E689F1883D8085D93709A1301C1C311CAF4E2CA59E846" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfUA1, true, "saved CEB68E77004AF483C61E689F1883D8085D93709A1301C1C311CAF4E2CA59E846" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, false, "saved 8CDBA927B499E2984B3E393633071620EA944E05068A2DE7A1C2D028B5F530D6" },
        { "anchored paragraph with a language that is not a tag", PdfConformance.PdfA2a, true, "saved 8CDBA927B499E2984B3E393633071620EA944E05068A2DE7A1C2D028B5F530D6" },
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
