// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using static VellumPdf.Kernel.Tests.StructureKidSupport;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// An element the tree reaches by more than one path is refused before anything is written (#604, #569, #613 items 11 and
/// 24), because an element has one parent (ISO 32000-1, 14.7.2, Table 323).
/// </summary>
public sealed class StructureKidSharedAncestorTests
{
    private static readonly string[] WritePaths = ["Save", "SaveAsync", "PrepareForSigning"];

    private static void WriteBy(string path, PdfDocument d, MemoryStream destination)
    {
        if (path == "Save")
            d.Save(destination);
        else if (path == "SaveAsync")
            d.SaveAsync(destination).GetAwaiter().GetResult();
        else
            d.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
    }

    private static PdfLinkAnnotation Link() => new() { Rect = Box(700), Uri = "https://example.com/" };

    // The element that will hold the kid, and the action that adds it, so the kid can be added before or after sharing.
    private static (PdfStructElem Element, Action Add) Holder(PdfDocument d, PdfPage page, string kind)
    {
        switch (kind)
        {
            case "mcid":
                var p = new PdfStructElem("P");
                return (p, () => p.AddMarkedContent(page, 0));
            case "link":
                var link = Link();
                d.RegisterLinkAnnotation(page, link);
                var l = new PdfStructElem("Link");
                return (l, () => l.AddLinkReference(page, link));
            default:
                d.AddTextField(page, "name", Box(650));
                var f = new PdfStructElem("Form");
                return (f, () => f.AddFormFieldReference("name"));
        }
    }

    private static PdfDocument Shared(string shape, string kind)
    {
        var d = NewDoc();
        var page = d.AddPage();
        var (holder, add) = Holder(d, page, kind);
        if (shape != "added after sharing")
            add();

        var shared = new PdfStructElem("Sect");
        if (shape == "shared grandparent")
        {
            var middle = new PdfStructElem("Div");
            middle.AddChild(holder);
            shared.AddChild(middle);
        }
        else
        {
            shared.AddChild(holder);
        }

        var a = new PdfStructElem("Part");
        var b = new PdfStructElem("Art");
        a.AddChild(shared);
        if (shape == "same child twice")
            a.AddChild(shared);
        else
            b.AddChild(shared);
        d.RegisterStructElem(a);
        d.RegisterStructElem(b);
        if (shape == "added after sharing")
            add();
        return d;
    }

    private static void AssertRefusedBeforeWriting(Func<PdfDocument> build, params string[] fragments)
    {
        foreach (var path in WritePaths)
        {
            var d = build();
            var destination = new MemoryStream();
            var ex = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, destination));
            foreach (var fragment in fragments)
                Assert.Contains(fragment, ex.Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);
            var again = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, new MemoryStream()));
            Assert.Equal(ex.Message, again.Message);
        }
    }

    [Theory]
    [InlineData("shared parent", "mcid")]
    [InlineData("shared parent", "link")]
    [InlineData("shared parent", "field")]
    [InlineData("shared grandparent", "mcid")]
    [InlineData("shared grandparent", "link")]
    [InlineData("shared grandparent", "field")]
    [InlineData("added after sharing", "mcid")]
    [InlineData("added after sharing", "link")]
    [InlineData("added after sharing", "field")]
    [InlineData("same child twice", "mcid")]
    [InlineData("same child twice", "link")]
    [InlineData("same child twice", "field")]
    public void ASharedElementAboveAContentKidIsRefusedBeforeAnythingIsWritten(string shape, string kind) =>
        AssertRefusedBeforeWriting(
            () => Shared(shape, kind),
            "Sect structure element is in the structure tree more than once",
            "has more than one parent",
            "build a new document");

    [Fact]
    public void AnElementWithAContentKidAddedTwiceToOneParentSaysSo() =>
        AssertRefusedBeforeWriting(
            () =>
            {
                var d = NewDoc();
                var holder = new PdfStructElem("P").AddMarkedContent(d.AddPage(), 0);
                var parent = new PdfStructElem("Sect");
                parent.AddChild(holder);
                parent.AddChild(holder);
                d.RegisterStructElem(parent);
                return d;
            },
            "P structure element", "or was added to one parent twice");

    [Fact]
    public void ACycleAboveAContentKidKeepsItsOwnMessageAndWritesNothing() =>
        AssertRefusedBeforeWriting(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var a = new PdfStructElem("Sect");
                var b = new PdfStructElem("Div");
                a.AddChild(b);
                b.AddChild(a);
                b.AddChild(new PdfStructElem("P").AddMarkedContent(page, 0));
                d.RegisterStructElem(a);
                return d;
            },
            "The structure tree contains a cycle: an element is its own ancestor");

    [Fact]
    public void AFixableRefusalComesFirstAndTheSharedOneStillWritesNothingAfterTheFix()
    {
        foreach (var path in WritePaths)
        {
            var d = Shared("shared parent", "mcid");
            var unregistered = Link();
            var other = d.Pages[0];
            d.RegisterStructElem(new PdfStructElem("Link").AddLinkReference(other, unregistered));

            var first = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, new MemoryStream()));
            Assert.Contains("not registered", first.Message, StringComparison.Ordinal);
            d.RegisterLinkAnnotation(other, unregistered);
            var destination = new MemoryStream();
            var second = Assert.Throws<InvalidOperationException>(() => WriteBy(path, d, destination));
            Assert.Contains("in the structure tree more than once", second.Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);
        }
    }

    private const string Why =
        " is in the structure tree more than once: it has more than one parent or was added to one parent twice. An element " +
        "has one parent, which its /P entry names (ISO 32000-2, 14.7.2, Table 355; ISO 32000-1, 14.7.2, Table 323), so the " +
        "file would not be valid. Add each element to one parent, once, and make a new element for every other place. Nothing " +
        "was written, and the document is unchanged. No member removes a kid from an element or an element from the document, " +
        "so build a new document.";

    // The partition without a content kid on or below the shared element, and without any content kid in the tree.
    [Theory]
    [InlineData("two parents", false)]
    [InlineData("two parents", true)]
    [InlineData("one parent twice", false)]
    [InlineData("one parent twice", true)]
    [InlineData("registered twice", false)]
    [InlineData("registered twice", true)]
    [InlineData("two parents, leaf below", false)]
    [InlineData("two parents, leaf below", true)]
    [InlineData("two parents, is a leaf", false)]
    [InlineData("two parents, is a leaf", true)]
    public void ASharedElementIsRefusedWithoutAContentKidToo(string shape, bool contentKidElsewhere) =>
        AssertRefusedBeforeWriting(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var shared = shape == "two parents, is a leaf"
                    ? new PdfStructElem("Sect") { Page = page, Mcid = 1 }
                    : new PdfStructElem("Sect");
                if (shape == "two parents, leaf below")
                    shared.AddChild(new PdfStructElem("P") { Page = page, Mcid = 1 });
                var a = new PdfStructElem("Part");
                var b = new PdfStructElem("Art");
                a.AddChild(shared);
                if (shape == "one parent twice")
                    a.AddChild(shared);
                else if (shape != "registered twice")
                    b.AddChild(shared);
                d.RegisterStructElem(a);
                d.RegisterStructElem(b);
                if (shape == "registered twice")
                {
                    d.RegisterStructElem(shared);
                    d.RegisterStructElem(shared);
                }

                if (contentKidElsewhere)
                    d.RegisterStructElem(new PdfStructElem("P").AddMarkedContent(page, 0));
                return d;
            },
            "The Sect structure element" + Why);

    [Fact]
    public void TheMessageQuotesTheAltTextOfTheSharedElement()
    {
        var d = NewDoc();
        d.AddPage();
        var shared = new PdfStructElem("Figure") { AltText = "A chart" };
        d.RegisterStructElem(shared);
        d.RegisterStructElem(shared);

        var ex = Assert.Throws<InvalidOperationException>(() => d.Save(new MemoryStream()));

        Assert.Equal("The Figure structure element (AltText 'A chart')" + Why, ex.Message);
    }

    // A null child keeps the exception it had: ArgumentNullException, not the shared element's refusal.
    [Fact]
    public void ANullChildBesideASharedElementKeepsItsOwnException()
    {
        var d = NewDoc();
        d.AddPage();
        var shared = new PdfStructElem("Sect");
        shared.AddChild(null!);
        d.RegisterStructElem(shared);
        d.RegisterStructElem(shared);

        Assert.Throws<ArgumentNullException>(() => d.Save(new MemoryStream()));
    }

    [Fact]
    public void ANullChildBesideASharedElementAboveAContentKidGetsTheSharedMessage() =>
        AssertRefusedBeforeWriting(
            () =>
            {
                var d = NewDoc();
                var shared = new PdfStructElem("Sect");
                shared.AddChild(new PdfStructElem("P").AddMarkedContent(d.AddPage(), 0));
                shared.AddChild(null!);
                d.RegisterStructElem(shared);
                d.RegisterStructElem(shared);
                return d;
            },
            "The Sect structure element" + Why);

    // A chain where each element is the child of the one above it twice, with a null child or a cycle at the bottom. The
    // check raises it: nothing is written, Build does not run, and a second Save raises the same.
    [Theory]
    [InlineData(10, false)]
    [InlineData(14, false)]
    [InlineData(18, false)]
    [InlineData(10, true)]
    [InlineData(14, true)]
    [InlineData(18, true)]
    public void ASharedElementWithASecondFaultIsRefusedByTheCheck(int depth, bool cycle)
    {
        var d = DoublyLinkedChain(depth, bottom => bottom.AddChild(cycle ? bottom : null!));

        foreach (var attempt in new[] { 1, 2 })
        {
            var destination = new MemoryStream();
            var ex = Assert.ThrowsAny<Exception>(() => d.Save(destination));

            if (cycle)
                Assert.Equal(CycleMessage, Assert.IsType<InvalidOperationException>(ex).Message);
            else
                Assert.Equal("child", Assert.IsType<ArgumentNullException>(ex).ParamName);
            Assert.Equal(0, destination.Length);
            Assert.InRange(d.LastStructureWalkSteps, depth, (7L * depth) + 16);
            Assert.Equal(0, d.LastStructureBuildSteps);
        }
    }

    // The same chain, with the null child or cycle in an element of its own that is registered after it.
    [Theory]
    [InlineData(10, false)]
    [InlineData(14, false)]
    [InlineData(18, false)]
    [InlineData(10, true)]
    [InlineData(14, true)]
    [InlineData(18, true)]
    public void AFaultAfterTheSharedElementsIsRefusedByTheCheck(int depth, bool cycle)
    {
        var d = DoublyLinkedChain(depth);
        var faulty = new PdfStructElem("Sect");
        faulty.AddChild(cycle ? faulty : null!);
        d.RegisterStructElem(faulty);

        var ex = Assert.ThrowsAny<Exception>(() => d.Save(new MemoryStream()));

        if (cycle)
            Assert.Equal(CycleMessage, Assert.IsType<InvalidOperationException>(ex).Message);
        else
            Assert.Equal("child", Assert.IsType<ArgumentNullException>(ex).ParamName);
        Assert.InRange(d.LastStructureWalkSteps, depth, (9L * depth) + 16);
        Assert.Equal(0, d.LastStructureBuildSteps);
    }

    [Fact]
    public void AFixableRefusalComesFirstAndThenTheNullChild()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var shared = new PdfStructElem("Sect");
        shared.AddChild(null!);
        d.RegisterStructElem(shared);
        d.RegisterStructElem(shared);
        var link = Link();
        d.RegisterStructElem(new PdfStructElem("Link").AddLinkReference(page, link));

        var first = Assert.Throws<InvalidOperationException>(() => d.Save(new MemoryStream()));
        Assert.Contains("not registered", first.Message, StringComparison.Ordinal);
        d.RegisterLinkAnnotation(page, link);
        Assert.Throws<ArgumentNullException>(() => d.Save(new MemoryStream()));
        Assert.Throws<ArgumentNullException>(() => d.Save(new MemoryStream()));
    }

    // A document that is not tagged writes no tree.
    [Fact]
    public void AnUntaggedDocumentWithASharedElementStillSaves()
    {
        var d = NewDoc();
        d.AddPage();
        var shared = new PdfStructElem("Sect");
        d.RegisterStructElem(shared);
        d.RegisterStructElem(shared);
        d.Tagged = false;

        var destination = new MemoryStream();
        d.Save(destination);

        Assert.NotEqual(0, destination.Length);
    }

    // A chain of depth + 1 elements in which each is added twice to the one above it.
    private static PdfDocument DoublyLinkedChain(int depth, Action<PdfStructElem>? atBottom = null)
    {
        var d = NewDoc();
        var page = d.AddPage();
        var top = new PdfStructElem("Sect");
        var bottom = top;
        for (var i = 0; i < depth; i++)
        {
            var next = new PdfStructElem("Div");
            bottom.AddChild(next);
            bottom.AddChild(next);
            bottom = next;
        }

        atBottom?.Invoke(bottom);
        d.RegisterStructElem(top);
        d.RegisterStructElem(new PdfStructElem("P").AddMarkedContent(page, 0));
        return d;
    }

    private const string CycleMessage = "The structure tree contains a cycle: an element is its own ancestor, so the tree cannot be walked.";

    [Theory]
    [InlineData(10)]
    [InlineData(14)]
    [InlineData(18)]
    public void TheSharedElementWalkIsLinearWhateverTheNumberOfPaths(int depth)
    {
        var d = DoublyLinkedChain(depth);
        Assert.Throws<InvalidOperationException>(d.RefuseUnresolvableStructure);

        // The step count of the check stays within a fixed multiple of the depth.
        Assert.InRange(d.LastStructureWalkSteps, depth, (7L * depth) + 16);
    }

    // Each element of the chain holds the top as a child, so every one of them closes a cycle.
    [Theory]
    [InlineData(1000)]
    [InlineData(2000)]
    [InlineData(4000)]
    public void TheCycleWalkIsLinearInTheNumberOfBackEdges(int depth)
    {
        var d = NewDoc();
        var page = d.AddPage();
        var top = new PdfStructElem("Sect");
        var bottom = top;
        for (var i = 0; i < depth; i++)
        {
            bottom = bottom.AddChild(new PdfStructElem("Div"));
            bottom.AddChild(top);
        }

        d.RegisterStructElem(top);
        d.RegisterStructElem(new PdfStructElem("P").AddMarkedContent(page, 0));
        var ex = Assert.Throws<InvalidOperationException>(d.RefuseUnresolvableStructure);
        Assert.Equal(CycleMessage, ex.Message);

        Assert.InRange(d.LastStructureWalkSteps, depth, (7L * depth) + 16);
    }

    [Fact]
    public void AContentKidBelowALeafUnderASharedElementIsRefusedBeforeAnythingIsWritten() =>
        AssertRefusedBeforeWriting(
            () =>
            {
                var d = NewDoc();
                var page = d.AddPage();
                var header = new PdfStructElem("TH") { Page = page, Mcid = 3 };
                header.AddChild(new PdfStructElem("P").AddMarkedContent(page, 0));
                var shared = new PdfStructElem("Sect");
                shared.AddChild(header);
                d.RegisterStructElem(shared);
                d.RegisterStructElem(shared);
                return d;
            },
            "Sect structure element is in the structure tree more than once",
            "has more than one parent");

    [Fact]
    public void ADeepSharedSubtreeIsWalkedWithoutRecursion()
    {
        var d = NewDoc();
        var page = d.AddPage();
        var shared = new PdfStructElem("Sect");
        var bottom = shared;
        for (var i = 0; i < 100_000; i++)
            bottom = bottom.AddChild(new PdfStructElem("Div"));
        bottom.AddChild(new PdfStructElem("P").AddMarkedContent(page, 0));
        var a = new PdfStructElem("Part");
        a.AddChild(shared);
        a.AddChild(shared);
        d.RegisterStructElem(a);

        var ex = Assert.Throws<InvalidOperationException>(d.RefuseUnresolvableStructure);
        Assert.Contains("in the structure tree more than once", ex.Message, StringComparison.Ordinal);
    }
}
