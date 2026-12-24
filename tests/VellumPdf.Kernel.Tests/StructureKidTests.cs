// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Document;
using static VellumPdf.Kernel.Tests.StructureKidSupport;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A structure element holds marked-content kids, link annotations and widgets beside its element
/// kids, in call order (ISO 32000-1, 14.7.4.1 to 14.7.4.4; #604, #569). Every test reads the saved
/// file back and states the expected kid, key or reference from the rule, not from the output.
/// </summary>
public sealed class StructureKidTests
{
    private static PdfLinkAnnotation Link(double y, string? contents = null) =>
        new() { Rect = Box(y), Uri = "https://example.com/" + y, Contents = contents };

    // ── The shapes of 14.7.4.2 and 14.7.4.3 ─────────────────────────────────────────────────

    [Fact]
    public void ALinkThatWrapsAcrossTwoPagesNamesEachAnnotationsOwnPageInItsObjectReference()
    {
        var d = NewDoc();
        var first = d.AddPage();
        var second = d.AddPage();
        var onFirst = Link(700);
        var onSecond = Link(660);
        d.RegisterLinkAnnotation(first, onFirst);
        d.RegisterLinkAnnotation(second, onSecond);
        // One Link element that starts on page 1 and carries on over page 2: marked content and a reference on each.
        var e = new PdfStructElem("Link");
        e.AddMarkedContent(first, 0).AddLinkReference(first, onFirst).AddMarkedContent(second, 0).AddLinkReference(second, onSecond);
        d.RegisterStructElem(e);

        var p = Scan.Parse(Save(d));
        var objrs = p.Kids(p.Elem("Link")).OfType<Scan.PDict>().Where(k => k.Name("Type") == "OBJR").ToList();
        Assert.Equal(2, objrs.Count);
        Assert.NotEqual(p.PageObj(0).Number, p.PageObj(1).Number);
        // ISO 32000-1, Table 325: Pg is the page on which the object is rendered, which is the page whose /Annots holds it.
        foreach (var objr in objrs)
        {
            var annotation = Ref(objr["Obj"]);
            var holder = Enumerable.Range(0, 2).Single(i => p.AnnotNumbers(i).Contains(annotation));
            Assert.Equal(p.PageObj(holder).Number, Ref(objr["Pg"]));
        }

        Assert.Equal([0, 1], objrs.Select(o => Enumerable.Range(0, 2).Single(i => p.AnnotNumbers(i).Contains(Ref(o["Obj"])))));
    }

    [Fact]
    public void AParagraphHoldsMarkedContentALinkElementAndMoreMarkedContentInCallOrder()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var link = Link(700);
        d.RegisterLinkAnnotation(page, link);
        // Three marked-content sequences, siblings in the stream (14.7.4.1: a content item may not nest another).
        var canvas = new PdfCanvas(page);
        var first = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        var inLink = canvas.BeginMarkedContent("Link");
        canvas.EndMarkedContent();
        var last = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        canvas.Finish();
        Assert.Equal([0, 1, 2], [first, inLink, last]);
        var para = new PdfStructElem("P");
        var linkElem = new PdfStructElem("Link");
        para.AddMarkedContent(page, first);
        para.AddChild(linkElem);
        linkElem.AddMarkedContent(page, inLink).AddLinkReference(page, link);
        para.AddMarkedContent(page, last);
        d.RegisterStructElem(para);

        var p = Scan.Parse(Save(d));
        var pElem = p.Elem("P");
        var lElem = p.Elem("Link");

        // P: the integer MCID 0, then the Link element, then the integer MCID 2. An array, as an element with kids has always been.
        Assert.True(pElem.KidsAreAnArray());
        var pKids = p.Kids(pElem);
        Assert.Equal(3, pKids.Count);
        Assert.Equal(0, Int(pKids[0]));
        Assert.Equal(lElem.Number, Ref(pKids[1]));
        Assert.Equal(2, Int(pKids[2]));

        // Link: the integer MCID 1, then one OBJR whose /Obj is the annotation and whose /Pg is the page.
        var lKids = p.Kids(lElem);
        Assert.Equal(2, lKids.Count);
        Assert.Equal(1, Int(lKids[0]));
        var objr = p.KidDict(lKids[1]);
        Assert.Equal("OBJR", objr.Name("Type"));
        Assert.Equal(["Type", "Pg", "Obj"], objr.Entries.Select(e => e.Key));
        var annot = p.Objects.Single(o => o.Dict?.Name("Subtype") == "Link");
        Assert.Equal(annot.Number, Ref(objr["Obj"]));
        Assert.Equal(p.PageObj(0).Number, Ref(objr["Pg"]));

        // ParentTree: the page's array holds P, Link, P at MCIDs 0, 1, 2, and the annotation's key maps to Link.
        var structParents = Int(p.PageObj(0).Dict!["StructParents"]);
        var annotKey = Int(annot.Dict!["StructParent"]);
        var tree = p.ParentTree();
        Assert.Equal(new[] { structParents, annotKey }.Order(), tree.Select(t => t.Key));
        Assert.Equal([pElem.Number, lElem.Number, pElem.Number], p.PageArray(tree.Single(t => t.Key == structParents).Value));
        Assert.Equal(lElem.Number, Ref(tree.Single(t => t.Key == annotKey).Value));

        // Table 326: a page has StructParents, an annotation StructParent, and no object has both.
        Assert.False(annot.Dict.Has("StructParents"));
        Assert.False(p.PageObj(0).Dict!.Has("StructParent"));

        // 14.7.4.1: the stream's marked-content sequences are siblings, so BDC and EMC never nest.
        var content = System.Text.Encoding.Latin1.GetString(p.PageContents().Single());
        var depth = 0;
        var maxDepth = 0;
        foreach (var token in content.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token is "BDC" or "BMC")
                maxDepth = Math.Max(maxDepth, ++depth);
            else if (token == "EMC")
                depth--;
        }

        Assert.Equal((1, 0), (maxDepth, depth));
    }

    [Fact]
    public void OneElementWithMarkedContentOnTwoPagesHoldsAnIntegerForItsPageAndAnMcrForTheOther()
    {
        var d = NewDoc();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var e = new PdfStructElem("P") { Page = p1 };
        e.AddMarkedContent(p1, 3).AddMarkedContent(p2, 0);
        d.RegisterStructElem(e);

        var p = Scan.Parse(Save(d));
        var elem = p.Elem("P");
        Assert.Equal(p.PageObj(0).Number, Ref(elem.Dict!["Pg"]));
        var kids = p.Kids(elem);
        Assert.Equal(2, kids.Count);
        Assert.Equal(3, Int(kids[0]));
        var mcr = p.KidDict(kids[1]);
        Assert.Equal("MCR", mcr.Name("Type"));
        Assert.Equal(["Type", "Pg", "MCID"], mcr.Entries.Select(x => x.Key));
        Assert.Equal(p.PageObj(1).Number, Ref(mcr["Pg"]));
        Assert.Equal(0, Int(mcr["MCID"]));

        // Both pages' arrays point at the element, each at its own MCID.
        var tree = p.ParentTree();
        Assert.Equal(2, tree.Count);
        var firstPage = p.PageArray(tree.Single(t => t.Key == Int(p.PageObj(0).Dict!["StructParents"])).Value);
        var secondPage = p.PageArray(tree.Single(t => t.Key == Int(p.PageObj(1).Dict!["StructParents"])).Value);
        Assert.Equal([-1, -1, -1, elem.Number], firstPage);
        Assert.Equal([elem.Number], secondPage);
    }

    [Fact]
    public void AnElementsPageWinsOverItsFirstKidAndWithoutOneTheFirstContentKidSetsIt()
    {
        var d = NewDoc();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var withPage = new PdfStructElem("P") { Page = p2 };
        withPage.AddMarkedContent(p1, 0).AddMarkedContent(p2, 0);
        var without = new PdfStructElem("H1");
        without.AddMarkedContent(p2, 1).AddMarkedContent(p1, 1);
        d.RegisterStructElem(withPage);
        d.RegisterStructElem(without);

        var p = Scan.Parse(Save(d));

        // Page set: its /Pg is the page, though the first kid is on page 1; the kid on page 1 is an MCR, the one on page 2 an integer.
        var pElem = p.Elem("P");
        Assert.Equal(p.PageObj(1).Number, Ref(pElem.Dict!["Pg"]));
        var pKids = p.Kids(pElem);
        Assert.Equal("MCR", p.KidDict(pKids[0]).Name("Type"));
        Assert.Equal(p.PageObj(0).Number, Ref(p.KidDict(pKids[0])["Pg"]));
        Assert.Equal(0, Int(pKids[1]));

        // No page: the page of the first content kid, page 2, and the kid on page 1 is the MCR.
        var hElem = p.Elem("H1");
        Assert.Equal(p.PageObj(1).Number, Ref(hElem.Dict!["Pg"]));
        var hKids = p.Kids(hElem);
        Assert.Equal(1, Int(hKids[0]));
        Assert.Equal("MCR", p.KidDict(hKids[1]).Name("Type"));
        Assert.Equal(p.PageObj(0).Number, Ref(p.KidDict(hKids[1])["Pg"]));
    }

    [Fact]
    public void ParentTreeNextKeyIsAboveEveryKeyOfTheNumberTreeWithTwoPagesAndThreeAnnotations()
    {
        var d = NewDoc();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var root = new PdfStructElem("Sect");
        var links = new[] { (p1, Link(700)), (p1, Link(660)), (p2, Link(700)) };
        var mcid = 0;
        foreach (var (page, link) in links)
        {
            d.RegisterLinkAnnotation(page, link);
            var elem = root.AddChild(new PdfStructElem("Link") { Page = page });
            elem.AddMarkedContent(page, mcid++).AddLinkReference(page, link);
        }

        d.RegisterStructElem(root);
        var p = Scan.Parse(Save(d));

        var keys = p.ParentTree().Select(t => t.Key).ToList();
        Assert.Equal(5, keys.Count);
        // The number tree's keys ascend (7.9.7), and the next key is above the largest of them.
        Assert.Equal(keys.Order(), keys);
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.True(p.NextKey() > keys.Max(), $"ParentTreeNextKey {p.NextKey()} against largest key {keys.Max()}");

        // Page keys come first, then the annotations in the order the walk meets their OBJRs.
        Assert.Equal([0, 1], [Int(p.PageObj(0).Dict!["StructParents"]), Int(p.PageObj(1).Dict!["StructParents"])]);
        var annotKeys = p.Objects.Where(o => o.Dict?.Name("Subtype") == "Link").Select(o => Int(o.Dict!["StructParent"])).ToList();
        Assert.Equal([2, 3, 4], annotKeys);
    }

    [Fact]
    public void TwoLinksOnOnePageEachInItsOwnLinkElementKeepTheirOwnObjectAndKey()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var first = Link(700);
        var second = Link(660);
        d.RegisterLinkAnnotation(page, first);
        d.RegisterLinkAnnotation(page, second);
        var root = new PdfStructElem("P");
        var a = root.AddChild(new PdfStructElem("Link"));
        var b = root.AddChild(new PdfStructElem("Link"));
        // The second link is referenced first, so an implementation that takes "the first annotation on the page" fails.
        b.AddLinkReference(page, second);
        a.AddLinkReference(page, first);
        d.RegisterStructElem(root);

        var p = Scan.Parse(Save(d));
        var annots = p.Objects.Where(o => o.Dict?.Name("Subtype") == "Link").ToList();
        Assert.Equal(2, annots.Count);
        var firstObj = annots.Single(o => o.Raw.Contains("/700"));
        var secondObj = annots.Single(o => o.Raw.Contains("/660"));
        var links = p.ElemsOf("Link");
        var aElem = links[0];
        var bElem = links[1];
        Assert.Equal(firstObj.Number, Ref(p.KidDict(p.Kids(aElem).Single())["Obj"]));
        Assert.Equal(secondObj.Number, Ref(p.KidDict(p.Kids(bElem).Single())["Obj"]));
        var tree = p.ParentTree();
        Assert.Equal(aElem.Number, Ref(tree.Single(t => t.Key == Int(firstObj.Dict!["StructParent"])).Value));
        Assert.Equal(bElem.Number, Ref(tree.Single(t => t.Key == Int(secondObj.Dict!["StructParent"])).Value));
        // The walk meets the first Link element's OBJR first, so its annotation takes the lower key.
        Assert.True(Int(firstObj.Dict!["StructParent"]) < Int(secondObj.Dict!["StructParent"]));
    }

    [Fact]
    public void TheSignedPathWritesTheSameKidsAndParentTreeAsTheSavePath()
    {
        PdfDocument Build()
        {
            var d = NewDoc();
            var p1 = d.AddPage();
            var p2 = d.AddPage();
            var link = Link(700);
            d.RegisterLinkAnnotation(p1, link);
            var para = new PdfStructElem("P") { Page = p1 };
            para.AddMarkedContent(p1, 0).AddMarkedContent(p2, 0);
            var l = para.AddChild(new PdfStructElem("Link"));
            l.AddMarkedContent(p1, 1).AddLinkReference(p1, link);
            d.RegisterStructElem(para);
            return d;
        }

        var saved = Scan.Parse(Save(Build()));
        var signed = Scan.Parse(Build().PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned }));

        foreach (var p in new[] { saved, signed })
        {
            var pElem = p.Elem("P");
            var lElem = p.Elem("Link");
            var kids = p.Kids(pElem);
            Assert.Equal(3, kids.Count);
            Assert.Equal(0, Int(kids[0]));
            Assert.Equal("MCR", p.KidDict(kids[1]).Name("Type"));
            Assert.Equal(lElem.Number, Ref(kids[2]));
            var annot = p.Objects.Single(o => o.Dict?.Name("Subtype") == "Link");
            Assert.Equal(annot.Number, Ref(p.KidDict(p.Kids(lElem)[1])["Obj"]));
            var tree = p.ParentTree();
            Assert.Equal(3, tree.Count);
            Assert.Equal(lElem.Number, Ref(tree.Single(t => t.Key == Int(annot.Dict!["StructParent"])).Value));
            Assert.Equal(3, p.NextKey());
        }

        // Same elements, same keys, same kids: the two files differ in object numbers only through the signature objects.
        Assert.Equal(
            saved.ParentTree().Select(t => t.Key),
            signed.ParentTree().Select(t => t.Key));
    }

    // ── The shipped members keep their meaning ─────────────────────────────────────────

    [Fact]
    public void AnElementWithAnMcidStillWritesOnlyThatMcidAndIgnoresItsChildren()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var th = new PdfStructElem("TH") { Page = page, Mcid = 0 };
        th.AddChild(new PdfStructElem("P") { Page = page, Mcid = 1 });
        d.RegisterStructElem(th);

        var p = Scan.Parse(Save(d));
        var elem = p.Elem("TH");
        Assert.False(elem.KidsAreAnArray());
        Assert.Equal(0, Int(elem.Dict!["K"]));
        Assert.Single(p.Kids(elem));
    }

    [Fact]
    public void ChildrenKeepsReturningOnlyElementKidsAndOrderIsKept()
    {
        var page = new PdfDocument().AddPage();
        var e = new PdfStructElem("L");
        var a = new PdfStructElem("LI");
        var b = new PdfStructElem("LI");
        e.AddChild(a);
        e.AddMarkedContent(page, 0);
        e.AddChild(b);
        Assert.Equal([a, b], e.Children);
    }

    [Fact]
    public void AnElementWithNoKidsWritesNoK()
    {
        var d = NewDoc();
        d.AddPage();
        d.RegisterStructElem(new PdfStructElem("Sect"));
        var p = Scan.Parse(Save(d));
        Assert.False(p.Elem("Sect").Dict!.Has("K"));
    }

    // ── Page keys follow the walk ──────────────────────────────────────────────────────

    [Fact]
    public void APageFirstMetAsThePageOfAContentKidIsKeyedWhereTheWalkMeetsIt()
    {
        var d = NewDoc();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        // Page 2 is met first, through a content kid of the first element; page 1 second, through the next element's Page.
        var first = new PdfStructElem("Sect");
        first.AddMarkedContent(p2, 0);
        var second = new PdfStructElem("P") { Page = p1, Mcid = 0 };
        d.RegisterStructElem(first);
        d.RegisterStructElem(second);

        var p = Scan.Parse(Save(d));
        Assert.Equal(0, Int(p.PageObj(1).Dict!["StructParents"]));
        Assert.Equal(1, Int(p.PageObj(0).Dict!["StructParents"]));
    }

    [Fact]
    public void AnObjectReferenceDoesNotKeyItsPage()
    {
        var d = NewDoc();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var link = Link(700);
        d.RegisterLinkAnnotation(p1, link);
        var e = new PdfStructElem("Link");
        e.AddLinkReference(p1, link);
        d.RegisterStructElem(e);
        d.RegisterStructElem(new PdfStructElem("P") { Page = p2, Mcid = 0 });

        var p = Scan.Parse(Save(d));
        // 14.7.4.4: a page is in the parent tree only for marked content, so page 1 has no /StructParents.
        Assert.False(p.PageObj(0).Dict!.Has("StructParents"));
        Assert.Equal(0, Int(p.PageObj(1).Dict!["StructParents"]));
        // The annotation's key follows the page keys.
        Assert.Equal(1, Int(p.Objects.Single(o => o.Dict?.Name("Subtype") == "Link").Dict!["StructParent"]));
        Assert.Equal(2, p.NextKey());
    }

    // ── The MCID bound ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void AnMcidOfOneMillionIsAcceptedAndWrittenAndOneMillionAndOneIsRefused()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var e = new PdfStructElem("P");
        e.AddMarkedContent(page, 1_000_000);
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => e.AddMarkedContent(page, 1_000_001));
        Assert.Equal("mcid", ex.ParamName);
        d.RegisterStructElem(e);

        var p = Scan.Parse(Save(d));
        var tree = p.ParentTree();
        var array = p.PageArray(tree.Single().Value);
        Assert.Equal(1_000_001, array.Count);
        Assert.Equal(p.Elem("P").Number, array[1_000_000]);
    }

    [Fact]
    public void AnMcidBelowMinusOne_SavesTheSameFileAsMinusOne()
    {
        static byte[] Saved(int mcid)
        {
            using var doc = new PdfDocument
            {
                Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                DocumentId = new byte[16],
            };
            doc.Tagged = true;
            var page = doc.AddPage();
            doc.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = mcid });
            var stream = new MemoryStream();
            doc.Save(stream);
            return stream.ToArray();
        }

        Assert.Equal(Saved(-1), Saved(-5));
    }
}
