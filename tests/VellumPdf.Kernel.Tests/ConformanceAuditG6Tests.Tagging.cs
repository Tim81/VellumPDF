// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using VellumPdf.Forms;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Widgets and links put into the logical structure through the content-kid members of
/// <see cref="PdfStructElem"/> (#569, #604): the file holds the object references, the parent tree
/// maps each widget back to its Form element, and veraPDF no longer fails 7.18.4-1.
/// </summary>
public sealed partial class ConformanceAuditG6Tests
{
    /// <summary>The (name, export value) of each widget a field kind writes, by the name the fixture gives it.</summary>
    private static IEnumerable<(string Name, string? Export)> WidgetsOf(Kind kind) => kind switch
    {
        Kind.Text => [("text", null)],
        Kind.CheckOn => [("checkOn", null)],
        Kind.CheckOff => [("checkOff", null)],
        Kind.Radio => [("radio", "A"), ("radio", "B")],
        Kind.Combo => [("combo", null)],
        Kind.List => [("list", null)],
        Kind.Push => [("push", null)],
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>The fixture of <see cref="FormDocument"/>, with each widget referenced once from a Form element of its own.</summary>
    private static PdfDocument TaggedFormDocument(PdfConformance claim, params Kind[] kinds)
    {
        var doc = FormDocument(claim, kinds);
        foreach (var kind in kinds)
        {
            foreach (var (name, export) in WidgetsOf(kind))
            {
                var form = new PdfStructElem("Form");
                if (export is null)
                    form.AddFormFieldReference(name);
                else
                    form.AddFormFieldReference(name, export);
                doc.RegisterStructElem(form);
            }
        }

        return doc;
    }

    private static byte[] TaggedFormFile(PdfConformance claim, params Kind[] kinds) => Save(TaggedFormDocument(claim, kinds));

    [Fact]
    public void Iso32000_1_14_7_4_PinsEveryWidgetKindHasItsOwnFormElementWithOneObjectReferenceAndAParentTreeEntry()
    {
        var p = Scan.Parse(TaggedFormFile(PdfConformance.PdfA2a, AllKinds));
        var widgets = p.Widgets();
        var forms = p.ElemsOf("Form");

        // The construct: eight widgets and eight Form elements, each holding exactly one OBJR, and no other OBJR in the file.
        Assert.Equal(8, widgets.Count);
        Assert.Equal(8, forms.Count);
        Assert.Equal(8, CountDirectObjr(p));
        Assert.DoesNotContain(p.Objects, o => o.Dict?.Name("Type") == "OBJR");

        var tree = p.ParentTree().ToDictionary(t => t.Key, t => t.Value);
        var seenForms = new HashSet<int>();
        foreach (var widget in widgets)
        {
            // 14.7.4.4 and Table 326: the widget has StructParent, never StructParents, and the key maps to its Form element.
            Assert.False(widget.Dict!.Has("StructParents"));
            var key = StructureKidSupport.Int(widget.Dict["StructParent"]);
            Assert.Equal("StructParent", widget.Dict.Entries[^1].Key);
            var formNumber = StructureKidSupport.Ref(tree[key]);
            Assert.True(seenForms.Add(formNumber), "two widgets map to one Form element");
            var form = p.Get(formNumber);
            Assert.Equal("Form", form.Dict!.Name("S"));

            // 14.7.4.3: one OBJR whose Obj is this widget and whose Pg is the widget's page. An array of one, as an element with kids has always been.
            var kids = p.Kids(form);
            var objr = p.KidDict(Assert.Single(kids));
            Assert.Equal("OBJR", objr.Name("Type"));
            Assert.Equal(widget.Number, StructureKidSupport.Ref(objr["Obj"]));
            Assert.Equal(p.PageObj(0).Number, StructureKidSupport.Ref(objr["Pg"]));
        }

        // The radio group's field node is no widget, and carries no key.
        Assert.False(p.FieldNamed("radio").Dict!.Has("StructParent"));
        // No page holds marked content here, so no page has a key; the annotation keys are 0 to 7, in the walk's order, and the next key is 8.
        Assert.False(p.PageObj(0).Dict!.Has("StructParents"));
        Assert.Equal(Enumerable.Range(0, 8), widgets.Select(w => StructureKidSupport.Int(w.Dict!["StructParent"])).Order());
        Assert.Equal(8, p.NextKey());
    }

    [Fact]
    public void Iso32000_1_14_7_4_3_ARadioGroupOverTwoPagesNamesEachWidgetsOwnPageInItsObjectReference()
    {
        var d = NewDocument(PdfConformance.PdfA2a);
        var first = d.AddPage();
        var second = d.AddPage();
        d.AddRadioButtonGroup("radio", [new RadioOption(first, Box(700), "A"), new RadioOption(second, Box(700), "B")]);
        foreach (var export in new[] { "A", "B" })
        {
            var form = new PdfStructElem("Form");
            form.AddFormFieldReference("radio", export);
            d.RegisterStructElem(form);
        }

        var p = Scan.Parse(Save(d));
        var objrs = p.ElemsOf("Form").Select(f => p.KidDict(Assert.Single(p.Kids(f)))).ToList();
        Assert.Equal(2, objrs.Count);
        foreach (var objr in objrs)
        {
            var widget = StructureKidSupport.Ref(objr["Obj"]);
            var holder = Enumerable.Range(0, 2).Single(i => p.AnnotNumbers(i).Contains(widget));
            Assert.Equal(p.PageObj(holder).Number, StructureKidSupport.Ref(objr["Pg"]));
        }

        Assert.Equal(2, objrs.Select(o => StructureKidSupport.Ref(o["Pg"])).Distinct().Count());
    }

    private static int CountDirectObjr(Scan.Parsed p) =>
        p.Elements().Sum(e => p.Kids(e).Count(k => k is Scan.PDict d && d.Name("Type") == "OBJR"));

    // A claim without a structure tree (PDF/A-2b) writes no tree, so nothing is there to reference a widget.
    public static TheoryData<PdfConformance, string> TaggedOracleFixtures()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in ClaimsWithAnOracle.Where(c => c is PdfConformance.PdfA2a or PdfConformance.PdfUA1))
            foreach (var kind in OracleKinds)
                data.Add(claim, kind.ToString());
        return data;
    }

    [Theory]
    [MemberData(nameof(TaggedOracleFixtures))]
    public void Iso19005_2_TaggingTheWidgetKeepsEveryFailureOfTheFormFileAndAddsNone(PdfConformance claim, string kindName)
    {
        var kind = Enum.Parse<Kind>(kindName);
        var bytes = TaggedFormFile(claim, kind);

        // The change is in the artifact under test: each widget of the kind is referenced by an OBJR.
        var p = Scan.Parse(bytes);
        Assert.Equal(WidgetsOf(kind).Count(), CountDirectObjr(p));
        Assert.All(p.Widgets(), w => Assert.True(w.Dict!.Has("StructParent")));

        // The untagged file fails today's set; tagged, the set is the same, except that 7.18.4-1 (the widget is not
        // in a Form element) is gone under PDF/UA-1. The font rules (6.2.11.4.1-1, 7.21.4.1-1) and the missing TU
        // (7.18.1-3) stay, and no structure rule of 6.7 fails under 2a.
        var expected = ExpectedFailures(claim, kind).Where(f => f != "7.18.4-1").ToArray();
        var actual = Failed(claim, bytes);
        Assert.Equal(expected, actual);
        Assert.DoesNotContain(actual, f => f.StartsWith("6.7", StringComparison.Ordinal));
    }

    [Fact]
    public void Iso14289_1_7_18_4_ThePdfUA1FileNoLongerFails7_18_4_1AndWasFailingIt()
    {
        // The discriminating pair: the same fixture without the Form elements fails 7.18.4-1, and with them it does not.
        Assert.Contains("7.18.4-1", Failed(PdfConformance.PdfUA1, FileBytes(PdfConformance.PdfUA1, Kind.Text)));
        Assert.DoesNotContain("7.18.4-1", Failed(PdfConformance.PdfUA1, TaggedFormFile(PdfConformance.PdfUA1, Kind.Text)));
    }

    [Fact]
    public void Iso14289_1_7_18_5_AUriLinkTaggedThroughTheApiPassesVeraPdfUA1()
    {
        // No text, so no font rule applies; the link has Contents (7.18.5), and the page has Tabs /S (7.18.3).
        var d = NewDocument(PdfConformance.PdfUA1);
        var page = d.AddPage();
        var link = new PdfLinkAnnotation { Rect = Box(700), Uri = "https://example.com/", Contents = "Example site" };
        d.RegisterLinkAnnotation(page, link);
        var linkElem = new PdfStructElem("Link");
        linkElem.AddLinkReference(page, link);
        d.RegisterStructElem(linkElem);
        var bytes = Save(d);

        // The change is in the file: the Link element holds the OBJR, and the annotation has the StructParent and Contents.
        var p = Scan.Parse(bytes);
        var annot = p.Objects.Single(o => o.Dict?.Name("Subtype") == "Link");
        Assert.True(annot.Dict!.Has("StructParent"));
        Assert.True(annot.Dict.Has("Contents"));
        Assert.Equal(annot.Number, StructureKidSupport.Ref(p.KidDict(p.Kids(p.Elem("Link")).Single())["Obj"]));
        Assert.Equal("S", p.PageObj(0).Dict!.Name("Tabs"));

        Assert.Empty(Failed(PdfConformance.PdfUA1, bytes));
    }
}
