// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using VellumPdf.Forms;
using static VellumPdf.Kernel.Tests.StructureKidSupport;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// What the content-kid members refuse, and where (#604, #569). A refusal that needs only the
/// element and the page is raised at the call, with the parameter named. A refusal that needs the
/// document is raised before anything is written by <c>Save</c>, <c>SaveAsync</c> and
/// <c>PrepareForSigning</c>, writes nothing, and leaves the document as it was. Three refusals have a fix the caller can make on
/// the same document, and those are saved again; the rest cannot be fixed, because no member removes a kid.
/// </summary>
public sealed class StructureKidRefusalTests
{
    private static PdfLinkAnnotation Link(double y, string? contents = null) =>
        new() { Rect = Box(y), Uri = "https://example.com/" + y, Contents = contents };

    private static PdfPage Detached() => new(new PdfRectangle(0, 0, 200, 200));

    // ── At the call ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ANullPageOrLinkOrFieldNameIsRefusedAtTheCallNamingTheParameter()
    {
        var page = new PdfDocument().AddPage();
        var e = new PdfStructElem("Link");

        Assert.Equal("page", Assert.Throws<ArgumentNullException>(() => e.AddMarkedContent(null!, 0)).ParamName);
        Assert.Equal("page", Assert.Throws<ArgumentNullException>(() => e.AddLinkReference(null!, Link(700))).ParamName);
        Assert.Equal("link", Assert.Throws<ArgumentNullException>(() => e.AddLinkReference(page, null!)).ParamName);
        var form = new PdfStructElem("Form");
        Assert.Equal("fieldName", Assert.Throws<ArgumentNullException>(() => form.AddFormFieldReference(null!)).ParamName);
        Assert.Equal("fieldName", Assert.Throws<ArgumentException>(() => form.AddFormFieldReference("")).ParamName);
        Assert.Equal("fieldName", Assert.Throws<ArgumentNullException>(() => form.AddFormFieldReference(null!, "A")).ParamName);
        Assert.Equal("fieldName", Assert.Throws<ArgumentException>(() => form.AddFormFieldReference("", "A")).ParamName);
        Assert.Equal("exportValue", Assert.Throws<ArgumentNullException>(() => form.AddFormFieldReference("f", null!)).ParamName);
        Assert.Equal("exportValue", Assert.Throws<ArgumentException>(() => form.AddFormFieldReference("f", "")).ParamName);
    }

    [Fact]
    public void APageBuiltWithTheConstructorIsRefusedAtTheCall()
    {
        var detached = Detached();
        Assert.Equal("page", Assert.Throws<ArgumentException>(() => new PdfStructElem("P").AddMarkedContent(detached, 0)).ParamName);
        Assert.Equal("page", Assert.Throws<ArgumentException>(() => new PdfStructElem("Link").AddLinkReference(detached, Link(700))).ParamName);
    }

    [Fact]
    public void ANegativeMcidIsRefusedAtTheCallAndZeroIsAccepted()
    {
        var page = new PdfDocument().AddPage();
        var e = new PdfStructElem("P");
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => e.AddMarkedContent(page, -1));
        Assert.Equal("mcid", ex.ParamName);
        e.AddMarkedContent(page, 0);
        Assert.Equal("mcid", Assert.Throws<ArgumentOutOfRangeException>(() => e.AddMarkedContent(page, int.MinValue)).ParamName);
        Assert.Equal("mcid", Assert.Throws<ArgumentOutOfRangeException>(() => e.AddMarkedContent(page, int.MaxValue)).ParamName);
    }

    [Fact]
    public void TheSamePageAndMcidTwiceInOneElementIsRefusedAtTheCallButAnotherPageIsNot()
    {
        var d = new PdfDocument();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var e = new PdfStructElem("P");
        e.AddMarkedContent(p1, 0);
        Assert.Equal("mcid", Assert.Throws<ArgumentException>(() => e.AddMarkedContent(p1, 0)).ParamName);
        e.AddMarkedContent(p2, 0);
        e.AddMarkedContent(p1, 1);
    }

    [Fact]
    public void TheSameLinkOnThePageTwiceInOneElementIsRefusedAtTheCall()
    {
        var d = new PdfDocument();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var link = Link(700);
        var e = new PdfStructElem("Link");
        e.AddLinkReference(p1, link);
        Assert.Equal("link", Assert.Throws<ArgumentException>(() => e.AddLinkReference(p1, link)).ParamName);
        // The same object registered on another page is another annotation, so another reference.
        e.AddLinkReference(p2, link);
    }

    [Fact]
    public void TheSameFieldTwiceInOneElementIsRefusedAtTheCall()
    {
        var e = new PdfStructElem("Form");
        e.AddFormFieldReference("a");
        Assert.Equal("fieldName", Assert.Throws<ArgumentException>(() => e.AddFormFieldReference("a")).ParamName);
        e.AddFormFieldReference("r", "A");
        Assert.Equal("fieldName", Assert.Throws<ArgumentException>(() => e.AddFormFieldReference("r", "A")).ParamName);
        e.AddFormFieldReference("r", "B");
    }

    [Fact]
    public void AnElementWithAnMcidRefusesEveryNewKidAtTheCall()
    {
        var page = new PdfDocument().AddPage();
        var leaf = new PdfStructElem("Link") { Page = page, Mcid = 0 };
        Assert.Throws<InvalidOperationException>(() => leaf.AddMarkedContent(page, 1));
        Assert.Throws<InvalidOperationException>(() => leaf.AddLinkReference(page, Link(700)));
        var form = new PdfStructElem("Form") { Mcid = 0 };
        Assert.Throws<InvalidOperationException>(() => form.AddFormFieldReference("f"));
        Assert.Throws<InvalidOperationException>(() => form.AddFormFieldReference("f", "A"));
    }

    [Fact]
    public void ALinkReferenceNeedsALinkElementAndAFieldReferenceAFormElement()
    {
        var page = new PdfDocument().AddPage();
        Assert.Throws<InvalidOperationException>(() => new PdfStructElem("P").AddLinkReference(page, Link(700)));
        Assert.Throws<InvalidOperationException>(() => new PdfStructElem("Span").AddFormFieldReference("f"));
        Assert.Throws<InvalidOperationException>(() => new PdfStructElem("Link").AddFormFieldReference("f", "A"));
        Assert.Throws<InvalidOperationException>(() => new PdfStructElem("Form").AddLinkReference(page, Link(700)));
    }

    [Fact]
    public void ARefusedCallAddsNoKid()
    {
        var page = new PdfDocument().AddPage();
        var e = new PdfStructElem("P");
        Assert.Throws<ArgumentOutOfRangeException>(() => e.AddMarkedContent(page, -1));
        Assert.Throws<InvalidOperationException>(() => e.AddLinkReference(page, Link(700)));
        var d = NewDoc();
        var real = d.AddPage();
        e.AddMarkedContent(real, 0);
        d.RegisterStructElem(e);
        var p = Scan.Parse(Save(d));
        Assert.Single(p.Kids(p.Elem("P")));
    }

    // ── Link /Contents ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void ALoneSurrogateInContentsIsRefusedWhereItIsSet()
    {
        var ex = Assert.Throws<ArgumentException>(() => new PdfLinkAnnotation { Rect = Box(700), Uri = "https://example.com/", Contents = "a\uD800" });
        Assert.Equal("value", ex.ParamName);
        Assert.Throws<ArgumentException>(() => new PdfLinkAnnotation { Rect = Box(700), Contents = "\uDC00a" });
        // A pair is a scalar, and an empty string is a valid text string.
        Assert.Equal("a😀", new PdfLinkAnnotation { Rect = Box(700), Contents = "a😀" }.Contents);
        Assert.Equal("", new PdfLinkAnnotation { Rect = Box(700), Contents = "" }.Contents);
    }

    [Fact]
    public void ContentsIsWrittenAsATextStringOnlyWhenSet()
    {
        var d = NewDoc();
        var page = d.AddPage();
        d.RegisterLinkAnnotation(page, Link(700, "Example site"));
        d.RegisterLinkAnnotation(page, Link(660));
        d.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = 0 });
        var p = Scan.Parse(Save(d));
        var annots = p.Objects.Where(o => o.Dict?.Name("Subtype") == "Link").ToList();
        var withContents = annots.Single(o => o.Dict!.Has("Contents"));
        var text = Assert.IsType<Scan.PStr>(withContents.Dict!["Contents"]);
        Assert.Equal("Example site", System.Text.Encoding.Latin1.GetString(text.Bytes));
        Assert.Single(annots, o => !o.Dict!.Has("Contents"));
    }

    // ── Before anything is written ──────────────────────────────────────────────────────────

    private static readonly string[] WritePaths = ["Save", "SaveAsync", "PrepareForSigning"];

    private static byte[] WriteBy(string path, PdfDocument d, MemoryStream destination)
    {
        switch (path)
        {
            case "Save":
                d.Save(destination);
                return destination.ToArray();
            case "SaveAsync":
                d.SaveAsync(destination).GetAwaiter().GetResult();
                return destination.ToArray();
            default:
                return d.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
        }
    }

    /// <summary>
    /// The three calls that write a document refuse the same input with the same message, before anything is written: the
    /// destination of Save and SaveAsync is empty after the throw, and a second call on the same document gives the same
    /// refusal and not "already been written", which is what a refusal moved after the header would give. A document that
    /// cannot be fixed says to build it again.
    /// </summary>
    private static void AssertRefusedByEveryWritePath(Func<PdfDocument> build, params string[] fragments) =>
        AssertRefused(build, fix: null, fragments);

    /// <summary>
    /// As <see cref="AssertRefusedByEveryWritePath"/>, for a refusal the caller can fix on the same document: after
    /// <paramref name="fix"/> the same path writes the bytes a fresh document with the same fix writes.
    /// </summary>
    private static void AssertRefusedThenFixed(Func<PdfDocument> build, Action<PdfDocument> fix, params string[] fragments) =>
        AssertRefused(build, fix, fragments);

    private static void AssertRefused(Func<PdfDocument> build, Action<PdfDocument>? fix, string[] fragments)
    {
        foreach (var path in WritePaths)
        {
            var d = build();
            var destination = new MemoryStream();
            var ex = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, destination));
            foreach (var fragment in fragments)
                Assert.Contains(fragment, ex.Message, StringComparison.Ordinal);
            Assert.Contains(fix is null ? "Nothing was written, and the document is unchanged" : "fix it and save again", ex.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("can still be saved", ex.Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);

            var again = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, new MemoryStream()));
            Assert.Equal(ex.Message, again.Message);
            if (fix is null)
                continue;

            fix(d);
            var fresh = build();
            fix(fresh);
            Assert.Equal(
                CatalogGoldenTests.NormalisedSha256(WriteBy(path, fresh, new MemoryStream())),
                CatalogGoldenTests.NormalisedSha256(WriteBy(path, d, new MemoryStream())));
        }
    }

    [Fact]
    public void AKidOnAPageOfAnotherDocumentIsRefusedBeforeAnythingIsWritten()
    {
        var foreign = new PdfDocument().AddPage();
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                d.AddPage();
                var e = new PdfStructElem("P");
                e.AddMarkedContent(foreign, 7);
                d.RegisterStructElem(e);
                return d;
            },
            "P structure element", "MCID 7", "not one of this document's pages");

        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                d.AddPage();
                var link = Link(700);
                var e = new PdfStructElem("Link");
                e.AddLinkReference(foreign, link);
                d.RegisterStructElem(e);
                return d;
            },
            "Link structure element", "not one of this document's pages");
    }

    [Fact]
    public void ALinkThatIsNotRegisteredOnThePageIsRefusedAndTheDocumentSavesOnceItIs()
    {
        PdfDocument Build(bool register)
        {
            var d = NewDoc();
            var page = d.AddPage();
            var link = Link(700);
            var e = new PdfStructElem("Link");
            e.AddLinkReference(page, link);
            d.RegisterStructElem(e);
            if (register)
                d.RegisterLinkAnnotation(page, link);
            return d;
        }

        PdfLinkAnnotation? latest = null;
        AssertRefusedThenFixed(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                latest = Link(700);
                var e = new PdfStructElem("Link");
                e.AddLinkReference(page, latest);
                d.RegisterStructElem(e);
                return d;
            },
            d => d.RegisterLinkAnnotation(d.Pages[0], latest!),
            "Link structure element", "page 1", "not registered");

        // Refuse, fix the input, save again: the same bytes a fresh document gives.
        var broken = NewDoc();
        var page = broken.AddPage();
        var link = Link(700);
        var e = new PdfStructElem("Link");
        e.AddLinkReference(page, link);
        broken.RegisterStructElem(e);
        Assert.Throws<InvalidOperationException>(() => Save(broken));
        broken.RegisterLinkAnnotation(page, link);
        var fixedBytes = Save(broken);

        var fresh = Save(Build(register: true));
        Assert.Equal(CatalogGoldenTests.NormalisedSha256(fresh), CatalogGoldenTests.NormalisedSha256(fixedBytes));
        var p = Scan.Parse(fixedBytes);
        Assert.Equal(p.Objects.Single(o => o.Dict?.Name("Subtype") == "Link").Number, Ref(p.KidDict(p.Kids(p.Elem("Link")).Single())["Obj"]));
    }

    [Fact]
    public void ALinkRegisteredTwiceOnThePageIsRefusedBecauseTwoAnnotationsWouldAnswerToOneReference()
    {
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var link = Link(700);
                d.RegisterLinkAnnotation(page, link);
                d.RegisterLinkAnnotation(page, link);
                var e = new PdfStructElem("Link");
                e.AddLinkReference(page, link);
                d.RegisterStructElem(e);
                return d;
            },
            "Link structure element", "registered more than once");

        // A link nobody references is not judged, and keeps today's bytes.
        var unreferenced = NewDoc();
        var pg = unreferenced.AddPage();
        var twice = Link(700);
        unreferenced.RegisterLinkAnnotation(pg, twice);
        unreferenced.RegisterLinkAnnotation(pg, twice);
        Save(unreferenced);
    }

    [Fact]
    public void ALinkReferencedFromTwoPlacesIsRefusedBecauseItHasOneStructParent()
    {
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var link = Link(700);
                d.RegisterLinkAnnotation(page, link);
                var root = new PdfStructElem("P");
                root.AddChild(new PdfStructElem("Link")).AddLinkReference(page, link);
                root.AddChild(new PdfStructElem("Link")).AddLinkReference(page, link);
                d.RegisterStructElem(root);
                return d;
            },
            "Link structure element", "more than one");
    }

    [Fact]
    public void AFieldThatNamesNoFieldIsRefusedAndTheDocumentSavesOnceItIsAdded()
    {
        AssertRefusedThenFixed(
            () =>
            {
                var broken = NewDoc();
                broken.AddPage();
                var element = new PdfStructElem("Form");
                element.AddFormFieldReference("late");
                broken.RegisterStructElem(element);
                return broken;
            },
            d => d.AddTextField(d.Pages[0], "late", Box(700), "v"),
            "Form structure element", "'late'");

        var d = NewDoc();
        var page = d.AddPage();
        var form = new PdfStructElem("Form");
        form.AddFormFieldReference("late");
        d.RegisterStructElem(form);
        var ex = Assert.Throws<InvalidOperationException>(() => Save(d));
        Assert.Contains("Form structure element", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'late'", ex.Message, StringComparison.Ordinal);
        d.AddTextField(page, "late", Box(700), "v");
        var fixedBytes = Save(d);

        var fresh = NewDoc();
        var freshPage = fresh.AddPage();
        fresh.AddTextField(freshPage, "late", Box(700), "v");
        var freshForm = new PdfStructElem("Form");
        freshForm.AddFormFieldReference("late");
        fresh.RegisterStructElem(freshForm);
        Assert.Equal(CatalogGoldenTests.NormalisedSha256(Save(fresh)), CatalogGoldenTests.NormalisedSha256(fixedBytes));
    }

    [Theory]
    [InlineData("radio-by-name-only")]
    [InlineData("radio-unknown-button")]
    [InlineData("radio-wrong-case")]
    [InlineData("text-with-export-value")]
    [InlineData("no-such-field")]
    public void ARadioGroupNeedsAButtonAndOtherFieldsNeedNone(string shape)
    {
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                d.AddRadioButtonGroup("radio", [new RadioOption(page, Box(600), "A"), new RadioOption(page, Box(560), "B")]);
                d.AddTextField(page, "text", Box(700), "v");
                var form = new PdfStructElem("Form");
                switch (shape)
                {
                    case "radio-by-name-only":
                        form.AddFormFieldReference("radio");
                        break;
                    case "radio-unknown-button":
                        form.AddFormFieldReference("radio", "C");
                        break;
                    case "radio-wrong-case":
                        form.AddFormFieldReference("radio", "a");
                        break;
                    case "text-with-export-value":
                        form.AddFormFieldReference("text", "A");
                        break;
                    default:
                        form.AddFormFieldReference("missing");
                        break;
                }

                d.RegisterStructElem(form);
                return d;
            },
            "Form structure element",
            shape switch
            {
                "radio-by-name-only" => "'radio'",
                "radio-unknown-button" => "'C'",
                "radio-wrong-case" => "'a'",
                "text-with-export-value" => "'text'",
                _ => "'missing'",
            });
    }

    [Fact]
    public void TheSameFieldReferencedFromTwoElementsIsRefused()
    {
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                d.AddTextField(page, "text", Box(700), "v");
                var root = new PdfStructElem("Sect");
                root.AddChild(new PdfStructElem("Form")).AddFormFieldReference("text");
                root.AddChild(new PdfStructElem("Form")).AddFormFieldReference("text");
                d.RegisterStructElem(root);
                return d;
            },
            "Form structure element", "'text'", "more than one");
    }

    [Fact]
    public void TheSamePageAndMcidClaimedByTwoElementsIsRefusedEvenWhenOneIsALegacyLeaf()
    {
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var root = new PdfStructElem("Sect");
                root.AddChild(new PdfStructElem("P")).AddMarkedContent(page, 4);
                root.AddChild(new PdfStructElem("H1")).AddMarkedContent(page, 4);
                d.RegisterStructElem(root);
                return d;
            },
            "H1 structure element", "MCID 4");

        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var root = new PdfStructElem("Sect");
                root.AddChild(new PdfStructElem("P") { Page = page, Mcid = 4 });
                root.AddChild(new PdfStructElem("H1")).AddMarkedContent(page, 4);
                d.RegisterStructElem(root);
                return d;
            },
            "H1 structure element", "MCID 4");

        // The same MCID on two different pages is two content streams, and valid.
        var ok = NewDoc();
        var p1 = ok.AddPage();
        var p2 = ok.AddPage();
        var sect = new PdfStructElem("Sect");
        sect.AddChild(new PdfStructElem("P")).AddMarkedContent(p1, 4);
        sect.AddChild(new PdfStructElem("H1")).AddMarkedContent(p2, 4);
        ok.RegisterStructElem(sect);
        Save(ok);
    }

    [Fact]
    public void AnMcidSetAfterTheElementWasGivenNewKidsIsRefusedAtSave()
    {
        PdfStructElem? latest = null;
        AssertRefusedThenFixed(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                latest = new PdfStructElem("P") { Page = page };
                latest.AddMarkedContent(page, 0);
                latest.Mcid = 3;
                d.RegisterStructElem(latest);
                return d;
            },
            _ => latest!.Mcid = -1,
            "P structure element", "Mcid is 3");
    }

    // ── The Form element under a claim (ISO 32000-1, Table 340; ISO 32000-2, Table 368) ────────

    private static PdfDocument FormWithALabel(PdfConformance claim)
    {
        var d = NewDoc(claim);
        var page = d.AddPage();
        d.AddTextField(page, "name", Box(700), "v");
        var form = new PdfStructElem("Form");
        form.AddChild(new PdfStructElem("Lbl") { Page = page, Mcid = 0 });
        form.AddFormFieldReference("name");
        d.RegisterStructElem(form);
        return d;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AFormElementThatHoldsAWidgetAndAnotherKidIsRefusedUnderAPdf17Claim(PdfConformance claim)
    {
        AssertRefusedByEveryWritePath(() => FormWithALabel(claim), "Form structure element", "'name'", "one child");
    }

    [Fact]
    public void AFormElementThatHoldsAWidgetAndAnotherKidIsAcceptedWithNoClaim()
    {
        var p = Scan.Parse(Save(FormWithALabel(PdfConformance.None)));
        var form = p.Elem("Form");
        Assert.Equal(2, p.Kids(form).Count);
        Assert.Equal("OBJR", p.KidDict(p.Kids(form)[1]).Name("Type"));
    }

    [Fact]
    public void AFormElementThatHoldsMarkedContentBesideTheWidgetIsRefusedUnderAClaimToo()
    {
        var d = NewDoc(PdfConformance.PdfA2a);
        var page = d.AddPage();
        d.AddTextField(page, "name", Box(700), "v");
        var form = new PdfStructElem("Form");
        form.AddMarkedContent(page, 0).AddFormFieldReference("name");
        d.RegisterStructElem(form);
        var ex = Assert.Throws<InvalidOperationException>(() => Save(d));
        Assert.Contains("'name'", ex.Message, StringComparison.Ordinal);
    }

    // ── A link under PDF/UA-1 needs /Contents (ISO 14289-1, 7.18.5) ───────────────────────────

    private static PdfDocument LinkUnder(PdfConformance claim, string? contents, bool referenced = true)
    {
        var d = NewDoc(claim);
        var page = d.AddPage();
        var link = Link(700, contents);
        d.RegisterLinkAnnotation(page, link);
        var e = new PdfStructElem("Link");
        if (referenced)
            e.AddLinkReference(page, link);
        else
            e.AddMarkedContent(page, 0);
        d.RegisterStructElem(e);
        return d;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \t")]
    public void AReferencedLinkWithoutContentsIsRefusedUnderPdfUA1(string? contents)
    {
        AssertRefusedByEveryWritePath(
            () => LinkUnder(PdfConformance.PdfUA1, contents),
            "Link structure element", "page 1", "72", "700", "create the PdfLinkAnnotation with Contents");
    }

    [Fact]
    public void AReferencedLinkWithContentsIsAccepted_andAnUnreferencedOneIsRefusedUnderPdfUa1Only()
    {
        Save(LinkUnder(PdfConformance.PdfUA1, "Example"));
        // PDF/UA-1 refuses the unreferenced one (#745).
        Assert.Throws<InvalidOperationException>(() => Save(LinkUnder(PdfConformance.PdfUA1, null, referenced: false)));
        Save(LinkUnder(PdfConformance.PdfA2a, null, referenced: false));
        // No other claim asks for Contents.
        Save(LinkUnder(PdfConformance.None, null));
        Save(LinkUnder(PdfConformance.PdfA2a, null));
    }

    // ── An untagged document discards the tree ──────────────────────────────────────────────

    [Fact]
    public void AnElementRegisteredWhileTaggedIsIgnoredOnceTheDocumentIsNoLongerTagged()
    {
        // The element holds a kid on a page of another document, which a tagged save refuses. RegisterStructElem keeps
        // the element only while Tagged is true, so this reaches the pre-write check with a tree that no longer applies.
        var foreign = new PdfDocument().AddPage();

        byte[] Build(bool withElement)
        {
            var d = NewDoc();
            var page = d.AddPage();
            var link = Link(700);
            d.RegisterLinkAnnotation(page, link);
            if (withElement)
            {
                var e = new PdfStructElem("P");
                e.AddMarkedContent(foreign, 7);
                d.RegisterStructElem(e);
            }

            d.Tagged = false;
            return Save(d);
        }

        Assert.Equal(CatalogGoldenTests.NormalisedSha256(Build(false)), CatalogGoldenTests.NormalisedSha256(Build(true)));
    }

    // ── A structure fault and a name fault together ──────────────────────────────────────────

    [Fact]
    public void AStructureRefusalComesBeforeARefusalOfAName()
    {
        foreach (var path in WritePaths)
        {
            var d = NewDoc(PdfConformance.PdfA2b);
            var page = d.AddPage();
            var link = Link(700);
            d.RegisterStructElem(new PdfStructElem("Link").AddLinkReference(page, link));
            // A table header scope is written as a name, and a claim allows 127 bytes of it (ISO 19005-2, 6.1.13).
            d.RegisterStructElem(new PdfStructElem("TH") { Page = page, Mcid = 0, TableHeaderScope = new string('a', 128) });

            var destination = new MemoryStream();
            var ex = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, destination));
            Assert.Contains("not registered", ex.Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);

            d.RegisterLinkAnnotation(page, link);
            Assert.Contains("table header scope", Assert.Throws<ArgumentException>(() => WriteBy(path, d, destination)).Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);
        }
    }

    // ── A cycle through content kids (ISO 32000-1, 14.7.2: the structure hierarchy is a tree) ──────

    [Fact]
    public void ACycleThroughElementsWithContentKidsIsRefusedBeforeAnythingIsWritten()
    {
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var a = new PdfStructElem("Sect");
                var b = new PdfStructElem("P");
                a.AddMarkedContent(page, 0);
                b.AddMarkedContent(page, 1);
                a.AddChild(b);
                b.AddChild(a);
                d.RegisterStructElem(a);
                return d;
            },
            "is its own ancestor");
    }

    [Fact]
    public void ACycleWhoseRepeatedElementHasNoContentKidsIsRefusedWhenAnotherElementOnItHasThem()
    {
        // The walk meets a again, and a holds no content kid; b, which does, is never met twice.
        AssertRefusedByEveryWritePath(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var a = new PdfStructElem("Sect");
                var b = new PdfStructElem("P");
                b.AddMarkedContent(page, 0);
                a.AddChild(b);
                b.AddChild(a);
                d.RegisterStructElem(a);
                return d;
            },
            "P structure element", "is its own ancestor");
    }

    // ── The pre-write check grows with the references it resolves ───────────────────────

    [Theory]
    [InlineData(5000, 1)]
    [InlineData(10000, 1)]
    [InlineData(20000, 1)]
    [InlineData(5000, 5000)]
    [InlineData(10000, 10000)]
    [InlineData(20000, 20000)]
    public void TheStructureCheckResolvesEachReferenceInConstantTime(int links, int pages)
    {
        var d = NewDoc();
        var page = d.AddPage();
        for (var i = 1; i < pages; i++)
            d.AddPage();
        var e = new PdfStructElem("Link");
        for (var i = 0; i < links; i++)
        {
            var target = d.Pages[i % pages];
            var link = Link(100 + (i % 600));
            d.RegisterLinkAnnotation(target, link);
            e.AddLinkReference(target, link);
        }

        d.RegisterStructElem(e);
        d.RefuseUnresolvableStructure();

        // One insert for each page and each registration, and one lookup of the page number and one of the count for each
        // reference: four steps for each reference at most, whatever the number of links on a page. A scan of the page's
        // annotations for each reference would be links * links / pages.
        Assert.InRange(d.LastStructureCheckSteps, links, (4L * links) + pages + 16);
    }

    [Theory]
    [InlineData(5000)]
    [InlineData(10000)]
    [InlineData(20000)]
    public void TheStructureCheckFindsEachFieldByNameInConstantTime(int fields)
    {
        var d = NewDoc();
        var page = d.AddPage();
        for (var i = 0; i < fields; i++)
        {
            d.AddTextField(page, "f" + i, Box(100 + (i % 600)), "v");
            // A Form element holds one field reference under no claim, so each reference has an element of its own.
            var own = new PdfStructElem("Form");
            own.AddFormFieldReference("f" + i);
            d.RegisterStructElem(own);
        }

        d.RefuseUnresolvableStructure();

        // One insert for the page, one for each field, and one lookup for each reference; a scan of the field list for
        // each reference would be fields * fields / 2.
        Assert.InRange(d.LastStructureCheckSteps, fields, (3L * fields) + 16);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(2000)]
    public void TheStructureCheckFindsEachButtonOfOneGroupInConstantTime(int buttons)
    {
        var d = NewDoc();
        var page = d.AddPage();
        d.AddRadioButtonGroup(
            "g", [.. Enumerable.Range(0, buttons).Select(i => new RadioOption(page, Box(100 + (i % 600)), "b" + i))]);
        for (var i = 0; i < buttons; i++)
        {
            var own = new PdfStructElem("Form");
            own.AddFormFieldReference("g", "b" + i);
            d.RegisterStructElem(own);
        }

        d.RefuseUnresolvableStructure();

        // One insert for each button, made once, and for each reference one lookup of the field and one of the button.
        // A scan of the group for each reference would not be counted, and a table built for each would be buttons squared.
        Assert.InRange(d.LastStructureCheckSteps, 3L * buttons, (3L * buttons) + 16);
    }
}
