// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Conformance.Tests.Oracle;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The exemptions of ISO 14289-1, 7.18.1 against every rule of 7.18 that judges an annotation (#956). Each subtype is shown,
/// hidden, outside the crop box and touching it: the shown file is reported, and the three others are not.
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
    [InlineData("[5 0 R null]", "<< >>", true)]
    [InlineData("[]", "<< >>", false)]
    public void APageAsksForTabsWhenOneAnnotationIsNotExempt(string annots, string second, bool reported)
    {
        var bytes = Assemble("Popup", "shown", annots, second);

        Assert.Equal(reported, Preflight(bytes).Contains("7.18.3"));
    }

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
    // annotation where a case names it.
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
        var form = subtype == "Widget" ? " /AcroForm << /Fields [5 0 R] >>" : "";
        const string Xmp =
            "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\">"
            + "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" "
            + "xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
            + "<pdfuaid:part>1</pdfuaid:part><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Title</rdf:li></rdf:Alt>"
            + "</dc:title></rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /Lang (en-US) /MarkInfo << /Marked true >> /StructTreeRoot 4 0 R "
                + "/ViewerPreferences << /DisplayDocTitle true >> /Metadata 7 0 R" + form + " >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R {Boxes} /Annots {annots} >>",
            mark ? "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree << /Nums [0 6 0 R] >> >>" : "<< /Type /StructTreeRoot /K [] >>",
            $"<< /Type /Annot /Subtype /{subtype} /Rect {rect}{flags}{widget}{(mark ? " /StructParent 0" : "")} >>",
            mark ? "<< /Type /StructElem /S /Annot /P 4 0 R /Pg 3 0 R /K [ << /Type /OBJR /Obj 5 0 R >> ] >>" : "<< >>",
            $"<< /Type /Metadata /Subtype /XML /Length {Xmp.Length} >>\nstream\n{Xmp}\nendstream",
            second,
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
