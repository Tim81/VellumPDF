// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Conformance.Tests.Oracle;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The exemptions of ISO 14289-1, 7.18.1 against every rule of 7.18 that judges an annotation (#956). Each subtype is shown,
/// partly outside the crop box, hidden, outside it and touching it. The first two are reported and the other three are not;
/// a Popup is exempt in all five.
/// </summary>
[Collection("veraPDF")]
public sealed class UaAnnotationExemptionTests
{
    private static readonly string[] Subtypes = ["Text", "Link", "Widget", "TrapNet", "PrinterMark", "Popup"];
    private static readonly string[] States = ["shown", "partly outside", "hidden", "outside", "touching"];

    // The crop box is smaller than the media box, so a rectangle outside it is still on the sheet.
    private const string Boxes = "/MediaBox [0 0 612 792] /CropBox [0 0 300 300]";

    public static TheoryData<string, string> Grid()
    {
        var data = new TheoryData<string, string>();
        foreach (var subtype in Subtypes)
        {
            foreach (var state in States)
                data.Add(subtype, state);
        }

        return data;
    }

    private static bool Exempt(string subtype, string state) =>
        subtype == "Popup" || state is "hidden" or "outside" or "touching";

    // What a shown annotation with no description, no structure element and no Tabs on its page breaks.
    private static string[] Broken(string subtype) => subtype switch
    {
        "Text" => ["7.18.1-1", "7.18.1-2", "7.18.3"],
        "Link" => ["7.18.1-2", "7.18.3", "7.18.5-1", "7.18.5-2"],
        "Widget" => ["7.18.1-3", "7.18.3", "7.18.4-1"],
        "TrapNet" => ["7.18.1-1", "7.18.1-2", "7.18.2-1", "7.18.3"],
        // A printer mark is the one that is put in the structure tree, which is what 7.18.8 refuses.
        "PrinterMark" => ["7.18.1-2", "7.18.3", "7.18.8-1"],
        "Popup" => ["7.18.1-1", "7.18.1-2", "7.18.3"],
        _ => throw new ArgumentOutOfRangeException(nameof(subtype), subtype, null),
    };

    [Theory]
    [MemberData(nameof(Grid))]
    public void PreflightReportsWhatTheClauseAsks(string subtype, string state)
    {
        var expected = Exempt(subtype, state) ? [] : Broken(subtype);

        Assert.Equal(expected, Preflight(File1(subtype, state)));
    }

    // veraPDF has no Popup exemption, and its Tabs test has none of the three (D11).
    [Theory]
    [MemberData(nameof(Grid))]
    public void VeraPdfAnswersAsItsProfileReads(string subtype, string state)
    {
        var exemptThere = state is "hidden" or "outside" or "touching";
        var expected = exemptThere ? ["7.18.3"] : Broken(subtype);

        Assert.Equal(expected, VeraPdfFailures(File1(subtype, state)));
    }

    [Theory]
    [InlineData("[5 0 R 8 0 R]", "<< /Type /Annot /Subtype /Text /Rect [100 100 120 120] >>", true)]
    [InlineData("[5 0 R 8 0 R]", "<< /Type /Annot /Subtype /Text /Rect [100 100 120 120] /F 2 >>", false)]
    [InlineData("[5 0 R 8 0 R]", "<< /Type /Annot /Subtype /Popup /Rect [100 100 120 120] >>", false)]
    [InlineData("[5 0 R null]", "<< >>", false)]
    [InlineData("[5 0 R 99 0 R]", "<< >>", false)]
    [InlineData("[5 0 R 3]", "<< >>", true)]
    [InlineData("[]", "<< >>", false)]
    public void APageAsksForTabsWhenOneAnnotationIsNotExempt(string annots, string second, bool reported)
    {
        var bytes = Assemble("Popup", "shown", annots, second);

        Assert.Equal(reported, Preflight(bytes).Contains("7.18.3"));
    }

    [Fact]
    public void APageWithOneJudgedAnnotationIsRefusedByBoth()
    {
        var bytes = Assemble("Popup", "shown", "[5 0 R 8 0 R]", "<< /Type /Annot /Subtype /Text /Rect [100 100 120 120] >>");

        Assert.Contains("7.18.3", Preflight(bytes));
        Assert.Contains("7.18.3", VeraPdfFailures(bytes));
    }

    [Fact]
    public void APageWhoseOnlyEntryIsNullIsReportedByNeither()
    {
        var bytes = Assemble("Popup", "shown", "[null]", "<< >>");

        Assert.DoesNotContain("7.18.3", Preflight(bytes));
        Assert.DoesNotContain("7.18.3", VeraPdfFailures(bytes));
    }

    [Fact]
    public void TheTabsMessageNamesThePage()
    {
        var message = Assert.Single(TabsMessages(File1("Text", "shown")));

        Assert.Equal(
            "Page 1 has an /Annots entry that is not shown to be exempt under ISO 14289-1, 7.18.1 (it exempts a hidden "
            + "annotation, a Popup and one outside the crop box), and the page's /Tabs entry is not /S. PDF/UA-1 requires /Tabs /S on such a "
            + "page, so that the tab order follows the structure (ISO 14289-1:2014, 7.18.3). Set the page's /Tabs entry to /S.",
            message);
    }

    // What the rule reads of an annotation, in the forms the grid does not have. A Text annotation with no description is
    // reported under 7.18.1-2 exactly when it is judged.
    [Theory]
    [InlineData("/Subtype /Text /Rect [100 100 120 120] /F 1", "<< >>", Boxes, true)]
    [InlineData("/Subtype /Text /Rect [100 100 120 120] /F 32", "<< >>", Boxes, true)]
    [InlineData("/Subtype /Text /Rect [100 100 120 120] /F 8 0 R", "2", Boxes, false)]
    [InlineData("/Subtype 8 0 R /Rect [100 100 120 120]", "/Popup", Boxes, false)]
    [InlineData("/Subtype /Text /Rect [400 400]", "<< >>", Boxes, true)]
    [InlineData("/Subtype /Text", "<< >>", Boxes, true)]
    [InlineData("/Subtype /Text /Rect [700 100 720 120]", "<< >>", "/MediaBox [0 0 612 792]", false)]
    [InlineData("/Subtype /Text /Rect [400 400 420 420]", "<< >>", "/MediaBox [0 0 612 792]", true)]
    public void AnAnnotationIsJudgedUnlessOneOfTheThreeHolds(string entries, string second, string boxes, bool judged)
    {
        var bytes = Build($"<< /Type /Annot {entries} >>", second, boxes, "[5 0 R]");

        Assert.Equal(judged, Preflight(bytes).Contains("7.18.1-2"));
    }

    [Fact]
    public void ABrokenAnnotationUnderTabsSIsNotReportedForTheTabOrder()
    {
        var bytes = Build("<< /Type /Annot /Subtype }", "<< >>", Boxes + " /Tabs /S", "[5 0 R]");

        Assert.Empty(TabsMessages(bytes));
    }

    [Fact]
    public void APageWithoutAnnotsIsPassedOverWhateverItsTabsHolds()
    {
        var bytes = Build("<< >>", "<< /Type }", Boxes + " /Tabs 8 0 R", annots: "");

        Assert.Empty(TabsMessages(bytes));
    }

    // Page 1 has an entry that does not parse. Page 2, with a sound link and no Tabs, is still judged.
    [Fact]
    public void ABrokenAnnotationDoesNotEndTheTabOrderCheck()
    {
        var bytes = Build(
            "<< /Type /Annot /Subtype }", "<< /Type /Annot /Subtype /Link /Rect [100 100 120 120] /Contents (link) >>",
            Boxes, "[5 0 R]", secondPage: true);

        Assert.Contains(TabsMessages(bytes), m => m.StartsWith("Page 2 has", StringComparison.Ordinal));
    }

    private static string[] TabsMessages(byte[] bytes) =>
    [
        .. PdfPreflight.Validate(bytes, PdfConformance.PdfUA1).Assertions
            .Where(a => a.RuleId == "ISO14289-1:7.18.3-tabs")
            .Select(a => a.Message),
    ];

    private static string[] Preflight(byte[] bytes) =>
    [
        .. PdfPreflight.Validate(bytes, PdfConformance.PdfUA1).Assertions
            .Select(a => a.RuleId)
            .Where(id => id.StartsWith("ISO14289-1:7.18", StringComparison.Ordinal))
            .Select(id => id["ISO14289-1:".Length..].Replace("-tabs", "", StringComparison.Ordinal))
            .Distinct()
            .Order(StringComparer.Ordinal),
    ];

    private static string[] VeraPdfFailures(byte[] bytes)
    {
        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-956-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, "ua1");
            Assert.Contains("profileName=\"PDF/UA-1 validation profile\"", report, StringComparison.Ordinal);
            (string Clause, int Test, string Id)[] rules =
            [
                ("7.18.1", 1, "7.18.1-1"), ("7.18.1", 2, "7.18.1-2"), ("7.18.1", 3, "7.18.1-3"), ("7.18.2", 1, "7.18.2-1"),
                ("7.18.3", 1, "7.18.3"), ("7.18.4", 1, "7.18.4-1"), ("7.18.5", 1, "7.18.5-1"), ("7.18.5", 2, "7.18.5-2"),
                ("7.18.8", 1, "7.18.8-1"),
            ];
            return
            [
                .. rules
                    .Where(r => report.Contains(
                        $"clause=\"{r.Clause}\" testNumber=\"{r.Test}\" status=\"failed\"", StringComparison.Ordinal))
                    .Select(r => r.Id),
            ];
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] File1(string subtype, string state) => Assemble(subtype, state, "[5 0 R]", "<< >>");

    // 1 catalog, 2 page tree, 3 page, 4 structure tree root, 5 annotation, 6 structure element, 7 metadata, 8 a second
    // object where a case names it, 9 a second page that holds object 8.
    private static byte[] Assemble(string subtype, string state, string annots, string second)
    {
        var rect = state switch
        {
            "partly outside" => "[290 100 310 120]",
            "outside" => "[400 400 420 420]",
            "touching" => "[300 100 320 120]",
            _ => "[100 100 120 120]",
        };
        var flags = state == "hidden" ? " /F 2" : "";
        var widget = subtype == "Widget" ? " /FT /Tx /T (f)" : "";
        var mark = subtype == "PrinterMark";
        var annotation = $"<< /Type /Annot /Subtype /{subtype} /Rect {rect}{flags}{widget}{(mark ? " /StructParent 0" : "")} >>";

        return Build(annotation, second, Boxes, annots, mark: mark, form: subtype == "Widget");
    }

    private static byte[] Build(
        string annotation, string second, string boxes, string annots, bool mark = false, bool form = false, bool secondPage = false)
    {
        var acroForm = form ? " /AcroForm << /Fields [5 0 R] >>" : "";
        const string Xmp =
            "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\">"
            + "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" "
            + "xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
            + "<pdfuaid:part>1</pdfuaid:part><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Title</rdf:li></rdf:Alt>"
            + "</dc:title></rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /Lang (en-US) /MarkInfo << /Marked true >> /StructTreeRoot 4 0 R "
                + "/ViewerPreferences << /DisplayDocTitle true >> /Metadata 7 0 R" + acroForm + " >>",
            secondPage ? "<< /Type /Pages /Kids [3 0 R 9 0 R] /Count 2 >>" : "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R {boxes}{(annots.Length == 0 ? "" : " /Annots " + annots)} >>",
            mark ? "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree << /Nums [0 6 0 R] >> >>" : "<< /Type /StructTreeRoot /K [] >>",
            annotation,
            mark ? "<< /Type /StructElem /S /Annot /P 4 0 R /Pg 3 0 R /K [ << /Type /OBJR /Obj 5 0 R >> ] >>" : "<< >>",
            $"<< /Type /Metadata /Subtype /XML /Length {Xmp.Length} >>\nstream\n{Xmp}\nendstream",
            second,
            secondPage ? $"<< /Type /Page /Parent 2 0 R {boxes} /Annots [8 0 R] >>" : "<< >>",
        ];

        var text = new StringBuilder("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");
        var offsets = new int[objects.Length];
        for (var i = 0; i < objects.Length; i++)
        {
            offsets[i] = text.Length;
            text.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = text.Length;
        text.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /ID [<00112233445566778899AABBCCDDEEFF> "
            + $"<00112233445566778899AABBCCDDEEFF>] >>\nstartxref\n{xref}\n%%EOF\n");
        // Every character is below U+0100, so a character is a byte and the offsets hold.
        return Encoding.Latin1.GetBytes(text.ToString());
    }
}
