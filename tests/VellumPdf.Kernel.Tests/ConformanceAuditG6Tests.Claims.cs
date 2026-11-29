// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.Signing;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

public sealed partial class ConformanceAuditG6Tests
{
    private static readonly Kind[] OracleKinds = [Kind.Text, Kind.CheckOn, Kind.Radio, Kind.Combo, Kind.Push];

    public static TheoryData<PdfConformance, string> OracleFixtures()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in ClaimsWithAnOracle)
            foreach (var kind in OracleKinds)
                data.Add(claim, kind.ToString());
        return data;
    }

    /// <summary>The rules veraPDF 1.30.4 fails for a one-field file today, from the gap rows of the docs table.</summary>
    private static string[] ExpectedFailures(PdfConformance claim, Kind kind)
    {
        var failed = new List<string>();
        if (claim == PdfConformance.PdfUA1)
        {
            failed.AddRange(["7.18.1-3", "7.18.4-1", "7.21.4.1-1"]);
            if (UsesZapfDingbats(kind))
                failed.Add("7.21.7-1");
        }
        else
        {
            failed.Add("6.2.11.4.1-1");
            if (kind == Kind.Push)
                failed.Add("6.3.3-3");
            if (claim != PdfConformance.PdfA2b && UsesZapfDingbats(kind))
                failed.Add("6.2.11.7.2-1");
        }

        return [.. failed.Order(StringComparer.Ordinal)];
    }

    // ── The oracles over every claimed fixture ──────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(OracleFixtures))]
    public void Iso19005_2_PinsTodayTheFormFileFailsExactlyTheRulesTheGapRowsName(PdfConformance claim, string kindName)
    {
        var kind = Enum.Parse<Kind>(kindName);
        var bytes = FileBytes(claim, kind);

        // The construct: one widget (two for the radio group) of the kind, with an AcroForm.
        Assert.Equal(kind == Kind.Radio ? 2 : 1, Parsed(claim, kind).Widgets().Count);

        // Every rule the clauses of the annotation and form rows have (6.3.1 to 6.3.3 except 6.3.3-3, 6.4.1, 6.4.2,
        // 6.5.1, 6.5.2; 7.18.3) passes, and what fails is the rows marked as gaps.
        Assert.Equal(ExpectedFailures(claim, kind), Failed(claim, bytes));
    }

    [Theory]
    [MemberData(nameof(PdfAClaimData))]
    public void Iso19005_2_6_2_11_4_1_PinsTodayEveryFormFieldFailsTheEmbeddedFontRule(PdfConformance claim)
    {
        // The #671 measurement, widened: under 2b and 2a as well as 2u, whatever the characters of the field.
        foreach (var kind in new[] { Kind.Text, Kind.Combo })
            Assert.Contains("6.2.11.4.1-1", Failed(claim, FileBytes(claim, kind)));
    }

    [Theory(Skip = "Gap #671: the field's /DR font and every appearance use the unembedded Helvetica or ZapfDingbats (ISO 19005-2, 6.2.11.4.1; ISO 14289-1, 7.21.4.1; veraPDF 6.2.11.4.1-1, 7.21.4.1-1); the claim is stamped and the save does not refuse.")]
    [MemberData(nameof(OracleClaimData))]
    public void Iso19005_2_6_2_11_4_1_AFormFieldUsesAnEmbeddedFontOrTheSaveRefusesIt(PdfConformance claim)
    {
        // One file holds every kind, so the Helvetica path and the ZapfDingbats path are both checked, on the bytes saved here.
        byte[] bytes;
        try
        {
            bytes = Save(FormDocument(claim, AllKinds));
        }
        catch (ArgumentException)
        {
            return;
        }
        catch (InvalidOperationException)
        {
            return;
        }

        Assert.DoesNotContain(Failed(claim, bytes), f => f is "6.2.11.4.1-1" or "7.21.4.1-1");
    }

    [Theory(Skip = "Gap #671: the check box and radio button appearances use ZapfDingbats, which has no ToUnicode map and no embedded program (ISO 19005-2, 6.2.11.7.2; ISO 14289-1, 7.21.7; veraPDF 6.2.11.7.2-1, 7.21.7-1); the font is the Standard 14 class of #711.")]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void Iso19005_2_6_2_11_7_2_AFormFileHasAToUnicodeMapForTheFontsItDrawsWith(PdfConformance claim)
    {
        byte[] bytes;
        try
        {
            bytes = FileBytes(claim, Kind.CheckOn);
        }
        catch (InvalidOperationException)
        {
            return; // a refusal meets the clause
        }
        catch (ArgumentException)
        {
            return;
        }

        var failed = Failed(claim, bytes);
        Assert.DoesNotContain(failed, f => f is "6.2.11.7.2-1" or "7.21.7-1");
    }

    // ── ISO 14289-1 7.18: annotations and forms under PDF/UA-1 ──────────────────────────────

    [Fact]
    public void Iso14289_1_7_18_3_EveryPageWithAnAnnotationHasTabsSUnderPdfUA1()
    {
        var p = TwoPageFile(PdfConformance.PdfUA1);

        // The construct: both pages carry annotations.
        Assert.Equal(2, p.PageAnnots(0).Count);
        Assert.Equal(2, p.PageAnnots(1).Count);
        // 7.18.3: the Tabs key of each such page is S.
        foreach (var index in new[] { 0, 1 })
            Assert.Equal("S", p.Page(index).Dict!.Name("Tabs"));

        // The signing path writes the same page dictionary.
        var signed = Scan.Parse(Signed(PdfConformance.PdfUA1, withFields: true));
        Assert.Equal("S", signed.Page(0).Dict!.Name("Tabs"));
    }

    [Fact]
    public void Iso14289_1_7_18_PinsTodayAWidgetHasNoAlternativeDescriptionAndIsNotInTheStructureTree()
    {
        var p = Parsed(PdfConformance.PdfUA1, AllKinds);

        // The construct: a tagged file with a structure tree root, and eight widgets.
        Assert.True(p.Catalog.Has("StructTreeRoot"));
        Assert.Equal(8, p.Widgets().Count);

        // 7.18.1: a form field has TU, or its widgets have an alternative description in the structure element, and
        // a Contents entry would do too. Neither is written. 7.18.4: a widget is nested in a Form element, which holds
        // an object reference and needs a StructParent on the widget. None is written.
        foreach (var w in p.Widgets())
        {
            Assert.False(w.Dict!.Has("TU"));
            Assert.False(w.Dict.Has("Contents"));
            Assert.False(w.Dict.Has("StructParent"));
        }

        Assert.DoesNotContain(p.Objects, o => o.Dict?.Name("Type") == "OBJR");
        Assert.DoesNotContain(p.Objects, o => o.Dict?.Name("S") == "Form");
    }

    /// <summary>The structure elements of type Form that hold an object reference to <paramref name="widget"/>, directly or in an array.</summary>
    private static List<Scan.Obj> FormElementsHolding(Scan.Parsed p, Scan.Obj widget)
    {
        bool Refers(object? kid) => p.Resolve(kid) is Scan.PDict d && d.Name("Type") == "OBJR"
            && d["Obj"] is Scan.PRef r && r.Number == widget.Number;
        return [.. p.Objects.Where(o => o.Dict?.Name("S") == "Form" && o.Dict["K"] switch
        {
            List<object?> kids => kids.Any(Refers),
            var k => Refers(k),
        })];
    }

    [Fact(Skip = "Gap #777: a form field under a PDF/UA-1 claim is written with no TU and no structure element with an alternative description (ISO 14289-1, 7.18.1; veraPDF 7.18.1-3; Matterhorn 28-005).")]
    public void Iso14289_1_7_18_1_AFormFieldHasAnAlternativeDescription()
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "v"), PdfConformance.PdfUA1);
        if (p is null)
            return;

        // 28-005 and veraPDF 7.18.1-3: a TU, or an Alt on the enclosing structure element (a Contents entry is not enough).
        var widget = p.Widgets().Single();
        var hasTu = widget.Dict!["TU"] is Scan.PStr { Bytes.Length: > 0 };
        var hasAlt = FormElementsHolding(p, widget).Any(e => e.Dict!["Alt"] is Scan.PStr { Bytes.Length: > 0 });
        Assert.True(hasTu || hasAlt, "no TU, and no Form element with an Alt holds the widget");
    }

    [Fact(Skip = "Gap #777: a widget under a PDF/UA-1 claim is in no structure element: it has no StructParent and no Form element holds an object reference to it (ISO 14289-1, 7.18.1, 7.18.3 and 7.18.4; veraPDF 7.18.4-1; Matterhorn 28-010).")]
    public void Iso14289_1_7_18_4_AWidgetIsNestedInAFormElementThatHoldsOneObjectReference()
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "v"), PdfConformance.PdfUA1);
        if (p is null)
            return;

        var widget = p.Widgets().Single();
        Assert.True(widget.Dict!.Has("StructParent"), "the widget has no StructParent");
        Assert.NotEmpty(FormElementsHolding(p, widget));
    }

    [Fact(Skip = "Waits for #569: a widget under PDF/A-2a is in no structure element, because the Kernel cannot tag one yet. Untagged, it is not real content (ISO 32000-1, 14.8.2.2.1), so the row is compliant; once #569 tags widgets, the position of an annotation in the content order comes from the structure (14.8.2.3.2) and a widget is a Form element (14.8.4.5, Table 340).")]
    public void Iso32000_1_14_8_2_3_2_AWidgetIsInTheLogicalStructureUnderPdfA2a()
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "v"), PdfConformance.PdfA2a);
        if (p is null)
            return;

        var widget = p.Widgets().Single();
        Assert.True(widget.Dict!.Has("StructParent"), "the widget has no StructParent");
        Assert.NotEmpty(FormElementsHolding(p, widget));
    }

    [Fact]
    public void Iso32000_1_14_8_2_2_1_AnUntaggedWidgetIsNotRealContentUnderPdfA2a()
    {
        var p = Parsed(PdfConformance.PdfA2a, AllKinds);

        // The construct: a level A file with a structure tree and eight widgets.
        Assert.True(p.Catalog.Has("StructTreeRoot"));
        Assert.Equal(8, p.Widgets().Count);
        // 14.8.2.2.1: an annotation is real content only when it is included in the logical structure, and 14.7.4.4 asks for
        // a StructParent on an annotation that is a structural content item. Here none is, so it is not real content.
        Assert.All(p.Widgets(), w => Assert.False(w.Dict!.Has("StructParent")));
        Assert.DoesNotContain(p.Objects, o => o.Dict?.Name("Type") == "OBJR");
        // veraPDF 2a has no rule for it: the only structure-related failures of the file are none.
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2a, FileBytes(PdfConformance.PdfA2a, Kind.Text)), f => f.StartsWith("6.7", StringComparison.Ordinal));
    }

    // ── The signature field (ISO 32000-1 12.7.4.5, 12.8; ISO 19005-2 6.4.3) ─────────────────

    private static void AssertSignatureField(Scan.Parsed p, Scan.Obj field, string name, string valueType)
    {
        var d = field.Dict!;
        Assert.Equal("Sig", d.Name("FT"));
        Assert.Equal("Widget", d.Name("Subtype"));
        Assert.Equal(name, Decode(Assert.IsType<Scan.PStr>(d["T"])));
        // 12.7.4.5: an invisible signature field has a Rect of zero height and width.
        Assert.Equal([0, 0, 0, 0], p.Nums(d["Rect"]));
        // 12.5.3: Print (bit 3) and Locked (bit 8); none of the bits that hide the widget.
        Assert.Equal(132, d.Int("F"));
        Assert.False(d.Has("AP"));
        Assert.False(d.Has("Parent"));
        Assert.Contains(field.Number, p.PageAnnots(0).Select(a => a.Number));
        Assert.Equal(p.Page(0).Number, Assert.IsType<Scan.PRef>(d["P"]).Number);

        // V is the signature dictionary of 12.8.1: Type, a Filter, a SubFilter, ByteRange and a hexadecimal Contents.
        var v = p.Dict(d["V"]);
        Assert.Equal(valueType, v.Name("Type"));
        Assert.NotNull(v.Name("Filter"));
        Assert.NotNull(v.Name("SubFilter"));
        Assert.Equal(4, p.Arr(v["ByteRange"]).Count);
        Assert.True(Assert.IsType<Scan.PStr>(v["Contents"]).IsHex);
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_5_ASignedFileHasOneInvisibleSignatureFieldWhoseValueIsTheSignatureDictionary(PdfConformance claim)
    {
        var p = Scan.Parse(Signed(claim, withFields: false));

        // The construct: the form has the signature field alone.
        var fields = p.RootFields();
        var field = Assert.Single(fields);
        AssertSignatureField(p, field, "Signature1", "Sig");

        // 12.7.2, Table 219: SignaturesExist (bit 1) and AppendOnly (bit 2), and no other bit.
        Assert.Equal(3, p.AcroForm().Int("SigFlags"));
        // The ByteRange covers the file but for the signature value (19005-2 6.4.3, veraPDF 6.4.3-1).
        var range = p.Nums(p.Dict(field.Dict!["V"])["ByteRange"]);
        Assert.Equal(0, range[0]);
        Assert.Equal(p.Bytes.Length, range[2] + range[3]);
        // The gap is exactly the Contents string: it opens with < and closes with >.
        Assert.Equal((byte)'<', p.Bytes[(int)range[1]]);
        Assert.Equal((byte)'>', p.Bytes[(int)range[2] - 1]);
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_2_ASignedFormKeepsEveryFieldAndAddsTheSignatureFieldWithSigFlags(PdfConformance claim)
    {
        var p = Scan.Parse(Signed(claim, withFields: true));

        // The construct: the seven root fields of the form, then the signature field.
        var fields = p.RootFields();
        Assert.Equal(8, fields.Count);
        AssertSignatureField(p, fields[^1], "Signature1", "Sig");
        Assert.Equal(["text", "checkOn", "checkOff", "radio", "combo", "list", "push"],
            fields.Take(7).Select(f => Decode((Scan.PStr)f.Dict!["T"]!)).ToArray());
        Assert.Equal(3, p.AcroForm().Int("SigFlags"));
        Assert.False(Assert.IsType<bool>(p.AcroForm()["NeedAppearances"]));
        Assert.Equal(9, p.Widgets().Count);
    }

    [Theory]
    [MemberData(nameof(OracleClaimData))]
    public void Iso19005_2_6_4_3_ASignedFileWithOnlyTheSignatureFieldPassesVeraPdfAndQpdf(PdfConformance claim)
    {
        var bytes = Signed(claim, withFields: false);

        // The construct: a signature value is in the file, not the placeholder.
        Assert.DoesNotContain("9999999999", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        // 6.3.2 and 6.3.3: F has Print set and the widget needs no appearance as its rectangle has no area.
        Assert.Empty(Failed(claim, bytes));
        QpdfChecks(bytes);
    }

    [Fact]
    public void Iso32000_2_12_8_5_ADocumentTimeStampIsTheValueOfAnInvisibleSignatureField()
    {
        var p = Scan.Parse(Signed(PdfConformance.PdfA2b, withFields: false, PadesLevel.B_LTA));

        // The construct: the form has the signature field and the document time-stamp field, in that order.
        var fields = p.RootFields();
        Assert.Equal(2, fields.Count);
        AssertSignatureField(p, fields[0], "Signature1", "Sig");
        var d = fields[1].Dict!;
        Assert.Equal("Sig", d.Name("FT"));
        Assert.Equal("DocTimeStamp1", Decode(Assert.IsType<Scan.PStr>(d["T"])));
        Assert.Equal([0, 0, 0, 0], p.Nums(d["Rect"]));
        Assert.Equal(132, d.Int("F"));
        Assert.False(d.Has("AP"));
        // Table 255: a document time-stamp has Type DocTimeStamp, and its SubFilter should be ETSI.RFC3161.
        var v = p.Dict(d["V"]);
        Assert.Equal("DocTimeStamp", v.Name("Type"));
        Assert.Equal("ETSI.RFC3161", v.Name("SubFilter"));
        Assert.Equal(4, p.Arr(v["ByteRange"]).Count);
        Assert.Equal(3, p.AcroForm().Int("SigFlags"));
        Assert.Empty(Failed(PdfConformance.PdfA2b, p.Bytes));
    }

    [Fact]
    public void Iso32000_1_12_7_4_5_NoPublicMemberWritesASignatureFieldThatHasNoSignature()
    {
        // The signature field exists only as the field Sign and PrepareForSigning write for a signature they fill in the
        // same save (#718 tracks an empty one for a person to sign later).
        var names = typeof(PdfDocument).GetMethods().Select(m => m.Name)
            .Concat(typeof(SigningExtensions).GetMethods().Select(m => m.Name))
            .Where(n => n.Contains("Signature", StringComparison.Ordinal) || n.Contains("Sign", StringComparison.Ordinal))
            .Distinct().Order().ToArray();
        Assert.DoesNotContain(names, n => n.Contains("Field", StringComparison.Ordinal));
        Assert.Contains("PrepareForSigning", typeof(PdfDocument).GetMethods().Select(m => m.Name));
    }

    // ── The save paths ──────────────────────────────────────────────────────────────────────

    public static TheoryData<PdfConformance, string> SavePaths()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2b })
            foreach (var path in new[] { "plain", "object streams", "linearized", "signed" })
                data.Add(claim, path);
        return data;
    }

    [Theory]
    [MemberData(nameof(SavePaths))]
    public void Iso32000_1_7_5_QpdfAcceptsTheFormFileInEverySavePathAndTheFormIsComplete(PdfConformance claim, string path)
    {
        byte[] bytes;
        if (path == "signed")
        {
            bytes = Signed(claim, withFields: true);
        }
        else
        {
            var doc = FormDocument(claim, AllKinds);
            doc.UseObjectStreams = path == "object streams";
            doc.Linearize = path == "linearized";
            bytes = Save(doc);
        }

        // The construct: all eight widgets and the seven root fields are in the file whatever the layout of its objects.
        var p = Scan.Parse(bytes);
        Assert.Equal(path == "signed" ? 9 : 8, p.Widgets().Count);
        Assert.Equal(path == "signed" ? 8 : 7, p.RootFields().Count);
        if (path == "object streams")
            Assert.Equal(1, p.ObjStmCount);

        QpdfChecks(bytes);
    }

    [Theory]
    [MemberData(nameof(PdfAClaimData))]
    public void Iso19005_2_6_2_4_3_TheAppearanceColoursAreCoveredByTheSrgbOutputIntent(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        // The construct: the appearances set DeviceGray and DeviceRGB colours, and use only these operators of ISO 32000-1.
        var used = p.Widgets().SelectMany(w => NormalAppearances(p, w.Dict!).Values).SelectMany(Operators).ToHashSet();
        string[] allowed = ["q", "Q", "BT", "ET", "Tf", "Td", "Tj", "g", "rg", "RG", "re", "f", "S", "w", "BMC", "EMC"];
        Assert.Empty(used.Except(allowed));
        Assert.Contains("rg", used);
        Assert.Contains("RG", used);
        Assert.Contains("g", used);

        // 6.2.4.3: the file has an output intent with an ICC profile, and veraPDF reports no 6.2.2, 6.2.4 or 6.2.9 rule.
        var intent = p.Dict(p.Arr(p.Catalog["OutputIntents"])[0]);
        Assert.Equal("GTS_PDFA1", intent.Name("S"));
        Assert.NotNull(intent["DestOutputProfile"]);
        Assert.DoesNotContain(Failed(claim, FileBytes(claim, AllKinds)), f => f.StartsWith("6.2.2-", StringComparison.Ordinal)
            || f.StartsWith("6.2.4", StringComparison.Ordinal) || f.StartsWith("6.2.9", StringComparison.Ordinal));
    }
}
