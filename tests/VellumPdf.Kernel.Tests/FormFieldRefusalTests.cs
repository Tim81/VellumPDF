// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.Signing;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Under a PDF/UA-1 claim a widget on a page is referenced by a Form element and has a description, or the save is refused
/// (ISO 14289-1, 7.18.1 and 7.18.4, #777).
/// </summary>
public sealed class FormFieldRefusalTests
{
    private static string NameOf(Kind kind) => kind switch
    {
        Kind.Text => "text",
        Kind.CheckOn => "checkOn",
        Kind.CheckOff => "checkOff",
        Kind.Radio => "radio",
        Kind.Combo => "combo",
        Kind.List => "list",
        Kind.Push => "push",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static void Add(
        PdfDocument doc, PdfPage page, Kind kind, PdfRectangle rect, FormFieldOptions? options = null, string? text = null)
    {
        var name = NameOf(kind);
        switch (kind)
        {
            case Kind.Text:
                doc.AddTextField(page, name, rect, text ?? "Hello", options);
                break;
            case Kind.CheckOn:
            case Kind.CheckOff:
                doc.AddCheckBox(page, name, rect, kind == Kind.CheckOn, options);
                break;
            case Kind.Radio:
                doc.AddRadioButtonGroup(name, [new RadioOption(page, rect, "A")], "A", options);
                break;
            case Kind.Combo:
                doc.AddChoiceField(page, name, rect, [text ?? "x"], text ?? "x", true, options);
                break;
            case Kind.List:
                doc.AddChoiceField(page, name, rect, [text ?? "x"], text ?? "x", false, options);
                break;
            case Kind.Push:
                doc.AddPushButton(page, name, rect, text ?? "Go", options);
                break;
        }
    }

    private static PdfStructElem Reference(PdfDocument doc, Kind kind, string? altText)
    {
        var form = new PdfStructElem("Form") { AltText = altText };
        if (kind == Kind.Radio)
            form.AddFormFieldReference(NameOf(kind), "A");
        else
            form.AddFormFieldReference(NameOf(kind));
        doc.RegisterStructElem(form);
        return form;
    }

    private static PdfDocument One(Kind kind, FormFieldOptions? options = null, PdfConformance claim = PdfConformance.PdfUA1)
    {
        var doc = NewDocument(claim);
        Add(doc, doc.AddPage(), kind, Box(700), options);
        return doc;
    }

    private static FormFieldOptions Described() => new() { Description = "Family name" };

    private static string Refusal(PdfDocument doc)
    {
        using var ms = new MemoryStream();
        var e = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));
        Assert.Equal(0, ms.Length);
        return e.Message;
    }

    public static TheoryData<int> KindNumbers()
    {
        var data = new TheoryData<int>();
        foreach (var kind in AllKinds)
            data.Add((int)kind);
        return data;
    }

    private static string What(Kind kind) => kind == Kind.Radio
        ? "The radio button 'A' of the form field 'radio' on page 1"
        : $"The form field '{NameOf(kind)}' on page 1";

    private static string Call(Kind kind) => kind == Kind.Radio
        ? "AddFormFieldReference(name, exportValue)"
        : "AddFormFieldReference(name)";

    private const string Claim = " The document claims PDF/UA-1, and ISO 14289-1, ";

    private const string Else = ", or set Conformance to None. Nothing was written, so the document can be saved after either change.";

    private const string Added = " FormFieldOptions.Description is set when the field is added, so using it needs a new document.";

    [Theory]
    [MemberData(nameof(KindNumbers))]
    public void AFieldWithNeitherATagNorADescriptionIsRefused(int number)
    {
        var kind = (Kind)number;

        Assert.Equal(
            What(kind) + " has no Form structure element and no description." + Claim +
            "7.18.4 requires a widget annotation to be nested in a Form tag, and 7.18.1 requires an annotation without " +
            "Contents to have an alternative description, which a screen reader uses to name the field, so the saved file " +
            "would not comply. Register a PdfStructElem of type Form with RegisterStructElem and call " + Call(kind) +
            " on it, and set AltText on that element" + Else + Added,
            Refusal(One(kind)));
    }

    [Theory]
    [MemberData(nameof(KindNumbers))]
    public void ADescribedFieldWithNoTagIsRefused(int number)
    {
        var kind = (Kind)number;

        Assert.Equal(
            What(kind) + " has no Form structure element." + Claim +
            "7.18.4 requires a widget annotation to be nested in a Form tag, so the saved file would not comply. Register a " +
            "PdfStructElem of type Form with RegisterStructElem and call " + Call(kind) + " on it" + Else,
            Refusal(One(kind, Described())));
    }

    [Theory]
    [MemberData(nameof(KindNumbers))]
    public void ATaggedFieldWithNoDescriptionIsRefused(int number)
    {
        var kind = (Kind)number;
        foreach (var blank in new[] { null, "", " " })
        {
            var doc = One(kind);
            Reference(doc, kind, blank);

            Assert.Equal(
                What(kind) + " has no description." + Claim +
                "7.18.1 requires an annotation without Contents to have an alternative description, which a screen reader " +
                "uses to name the field, so the saved file would not comply. Set AltText on the Form element that " +
                "references it (a blank one does not count)" + Else + Added,
                Refusal(doc));
        }
    }

    // The file has the two constructs, and veraPDF reports nothing but the font rule for a shown text (#671).
    [Theory]
    [MemberData(nameof(KindNumbers))]
    public void ATaggedAndDescribedFieldSaves(int number)
    {
        var kind = (Kind)number;
        string[] fonts = IsMarkButton(kind) ? [] : ["7.21.4.1-1"];
        foreach (var (options, alt) in new[] { (Described(), (string?)null), (null, "Family name") })
        {
            var doc = One(kind, options);
            Reference(doc, kind, alt);

            var bytes = Save(doc);

            var p = Scan.Parse(bytes);
            Assert.True(p.Widgets().Single().Dict!.Has("StructParent"));
            Assert.Equal(fonts, Failed(PdfConformance.PdfUA1, bytes));
        }
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void AnUntaggedFieldSavesUnderEveryOtherClaim(PdfConformance claim)
    {
        foreach (var kind in AllKinds)
            Assert.NotEmpty(Save(One(kind, claim: claim)));
    }

    // The refusal comes before anything is written or added to a page, so the retry writes the file a new document writes.
    [Theory]
    [MemberData(nameof(KindNumbers))]
    public void ARefusedDocumentSavesAfterTheCorrectionAsANewOneDoes(int number)
    {
        var kind = (Kind)number;
        var refused = One(kind);
        _ = Refusal(refused);
        Reference(refused, kind, "Family name");

        var fresh = One(kind);
        Reference(fresh, kind, "Family name");

        Assert.Equal(Save(fresh), Save(refused));
    }

    // What the three messages offer for the refused document itself, followed on it.
    [Theory]
    [InlineData("register", true, false)]
    [InlineData("register and describe", false, false)]
    [InlineData("describe", false, true)]
    [InlineData("claim", false, false)]
    [InlineData("claim", true, false)]
    [InlineData("claim", false, true)]
    public void TheRemedyInTheMessageWorksOnTheRefusedDocument(string remedy, bool described, bool tagged)
    {
        foreach (var kind in AllKinds)
        {
            var doc = One(kind, described ? Described() : null);
            PdfStructElem? form = tagged ? Reference(doc, kind, null) : null;
            _ = Refusal(doc);

            if (remedy == "claim")
                doc.Conformance = PdfConformance.None;
            else if (remedy == "describe")
                form!.AltText = "Family name";
            else
                _ = Reference(doc, kind, remedy == "register" ? null : "Family name");

            Assert.NotEmpty(Save(doc));
        }
    }

    // The field builder refuses what a caller added to the list after the call. Under PDF/UA-1 the new button has no element,
    // so the builder is asked before anything is written; with no claim it is asked while the file is written.
    [Theory]
    [InlineData(PdfConformance.PdfUA1)]
    [InlineData(PdfConformance.None)]
    public void AListCorrectedAfterARefusalSavesOrANewDocumentDoes(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        List<RadioOption> buttons = [new RadioOption(page, Box(700), "A")];
        doc.AddRadioButtonGroup("radio", buttons, "A", Described());
        _ = Reference(doc, Kind.Radio, null);
        buttons.Add(new RadioOption(page, Box(660), ""));
        using var ms = new MemoryStream();
        _ = Assert.Throws<ArgumentException>(() => doc.Save(ms));
        buttons.RemoveAt(1);

        if (claim == PdfConformance.PdfUA1)
        {
            Assert.NotEmpty(Save(doc));
            return;
        }

        var again = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("already been written", again.Message);
        var fresh = NewDocument(claim);
        fresh.AddRadioButtonGroup("radio", [new RadioOption(fresh.AddPage(), Box(700), "A")], "A", Described());
        Assert.NotEmpty(Save(fresh));
    }

    // A page box may give any two opposite corners (ISO 32000-1, 7.9.5).
    [Theory]
    [InlineData(595, 842, 0, 0)]
    [InlineData(0, 842, 595, 0)]
    [InlineData(595, 0, 0, 842)]
    public void APageBoxWithSwappedCornersIsReadAsTheSameBox(double llx, double lly, double urx, double ury)
    {
        var box = new PdfRectangle(llx, lly, urx, ury);
        var inside = NewDocument(PdfConformance.PdfUA1);
        Add(inside, inside.AddPage(box), Kind.Text, new PdfRectangle(100, 100, 200, 120));
        var outside = NewDocument(PdfConformance.PdfUA1);
        Add(outside, outside.AddPage(box), Kind.Text, new PdfRectangle(600, 100, 700, 120));

        _ = Refusal(inside);
        Assert.NotEmpty(Save(outside));
    }

    [Theory]
    [InlineData(600, 800, -10, -10, -10, -10)]
    [InlineData(-10, 800, 600, -10, -10, -10)]
    [InlineData(600, 800, 10, 10, 0, 0)]
    public void TheSignatureWidgetStaysOffAPageBoxWithSwappedCorners(
        double llx, double lly, double urx, double ury, double x, double y)
    {
        var doc = NewDocument(PdfConformance.PdfUA1);
        doc.AddPage(new PdfRectangle(llx, lly, urx, ury));

        var bytes = doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });

        var p = Scan.Parse(bytes);
        Assert.Equal([x, y, x, y], p.Nums(p.Widgets().Single().Dict!["Rect"]));
    }

    [Fact]
    public void TheFirstWidgetThatFailsIsNamed_WithItsPage()
    {
        var doc = NewDocument(PdfConformance.PdfUA1);
        var first = doc.AddPage();
        var second = doc.AddPage();
        var name = new string('n', 39) + "\uD83D\uDE00tail";
        doc.AddRadioButtonGroup(
            name,
            [new RadioOption(first, Box(700), "A"), new RadioOption(second, Box(660), new string('e', 41))],
            "A",
            Described());
        var form = new PdfStructElem("Form");
        form.AddFormFieldReference(name, "A");
        doc.RegisterStructElem(form);

        Assert.StartsWith(
            $"The radio button '{new string('e', 40)}...' of the form field '{new string('n', 39)}...' on page 2 has no Form " +
            "structure element.",
            Refusal(doc));
    }

    [Fact]
    public void AnElementThatIsNotRegisteredDoesNotCount()
    {
        var doc = One(Kind.Text, Described());
        new PdfStructElem("Form").AddFormFieldReference("text");

        Assert.Contains(" has no Form structure element.", Refusal(doc));
    }

    // ── Each way to save ────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task EverySaveCallRefusesAnUntaggedFieldUnderPdfUa1Alone(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(c => One(Kind.Text, claim: c), claim, call, settings, outcome =>
        {
            var expected = SaveMatrix.ExpectedRefusal(claim, call, settings)
                ?? (claim == PdfConformance.PdfUA1 ? typeof(InvalidOperationException) : null);
            Assert.Equal(expected, outcome.Refusal?.GetType());
            if (claim == PdfConformance.PdfUA1 && SaveMatrix.ExpectedRefusal(claim, call, settings) is null)
            {
                Assert.Equal(0, outcome.BytesWritten);
                Assert.StartsWith("The form field 'text' on page 1 has no Form structure element", outcome.Refusal!.Message);
            }
        },
        builderRefusal: SaveMatrix.ExpectedRefusal(claim, call, settings) is null && claim == PdfConformance.PdfUA1
            ? typeof(InvalidOperationException)
            : null);

    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task EverySaveCallWritesATaggedDescribedField(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(
            c =>
            {
                var doc = One(Kind.Text, Described(), c);
                Reference(doc, Kind.Text, null);
                return doc;
            },
            claim, call, settings,
            outcome => Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType()));

    // ── What the field builder refuses keeps its exception ──────────────────────────────────

    public static TheoryData<string, int> Unwritable()
    {
        var data = new TheoryData<string, int>();
        foreach (var kind in AllKinds)
        {
            data.Add("size", (int)kind);
            data.Add("corner", (int)kind);
            data.Add("width", (int)kind);
            if (kind is Kind.Text or Kind.Combo or Kind.List or Kind.Push)
                data.Add("character", (int)kind);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Unwritable))]
    public void AFieldThatCannotBeWrittenIsRefusedAsBefore(string what, int number)
    {
        var kind = (Kind)number;
        Exception Run(PdfConformance claim)
        {
            var doc = NewDocument(claim);
            var rect = what switch
            {
                "corner" => new PdfRectangle(72, 700, double.PositiveInfinity, 720),
                // Both corners are finite and the width is not.
                "width" => new PdfRectangle(-1e308, 700, 1e308, 720),
                _ => Box(700),
            };
            Add(
                doc, doc.AddPage(), kind, rect,
                what == "size" ? new() { FontSize = double.NaN } : null,
                what == "character" ? "\u0141" : null);
            using var ms = new MemoryStream();
            return Record.Exception(() => doc.Save(ms))!;
        }

        var before = Run(PdfConformance.None);
        var after = Run(PdfConformance.PdfUA1);

        Assert.NotNull(before);
        Assert.Equal(before.GetType(), after.GetType());
        Assert.Equal(before.Message, after.Message);
    }

    [Fact]
    public void ASignaturePagePastTheLastIsRefusedAsBefore()
    {
        var e = Assert.Throws<ArgumentOutOfRangeException>(
            () => One(Kind.Text).PrepareForSigning(new SignaturePlaceholderOptions { SignaturePage = 1 }));

        Assert.Equal("options", e.ParamName);
    }

    // ── What the clause exempts (ISO 14289-1, 7.18.1: outside the CropBox) ──────────────────

    // A page box of 0 0 595 842. Each rectangle misses it or only touches it.
    public static TheoryData<double, double, double, double> Outside() => new()
    {
        { -100, 100, -10, 120 },
        { 600, 100, 700, 120 },
        { 100, -100, 200, -10 },
        { 100, 850, 200, 900 },
        { -100, 100, 0, 120 },
        { 595, 100, 700, 120 },
        { 100, -100, 200, 0 },
        { 100, 842, 200, 900 },
        { -100, -100, 0, 0 },
        { 0, 0, 0, 0 },
        { 595, 842, 595, 842 },
        // Written as 0, so it only touches.
        { -100, 100, 0.000001, 120 },
        // Corners in the other order.
        { 0, 120, -100, 100 },
    };

    [Theory]
    [MemberData(nameof(Outside))]
    public void AWidgetOutsideThePageSavesUntagged(double llx, double lly, double urx, double ury)
    {
        var doc = NewDocument(PdfConformance.PdfUA1);
        Add(doc, doc.AddPage(new PdfRectangle(0, 0, 595, 842)), Kind.Text, new PdfRectangle(llx, lly, urx, ury));

        var failed = Failed(PdfConformance.PdfUA1, Save(doc));

        Assert.DoesNotContain(failed, rule => rule.StartsWith("7.18", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(-100, 100, 0.001, 120)]
    [InlineData(594.999, 100, 700, 120)]
    [InlineData(100, -100, 200, 0.001)]
    [InlineData(100, 841.999, 200, 900)]
    [InlineData(100, 100, 100, 100)]
    [InlineData(100, 100, 100, 120)]
    [InlineData(-100, -100, 700, 900)]
    public void AWidgetThatReachesIntoThePageIsRefused(double llx, double lly, double urx, double ury)
    {
        var doc = NewDocument(PdfConformance.PdfUA1);
        Add(doc, doc.AddPage(new PdfRectangle(0, 0, 595, 842)), Kind.Text, new PdfRectangle(llx, lly, urx, ury));

        _ = Refusal(doc);
    }

    // ── The signature widget (#569; ISO 32000-1, 12.7.4.5) ──────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.PdfUA1, -10, -10, -10, -10)]
    [InlineData(PdfConformance.PdfUA1, -10, 0, 0, 0)]
    [InlineData(PdfConformance.PdfUA1, 0, 0, 0, 0)]
    [InlineData(PdfConformance.PdfUA1, 10, 10, 0, 0)]
    [InlineData(PdfConformance.None, -10, -10, 0, 0)]
    [InlineData(PdfConformance.PdfA2b, -10, -10, 0, 0)]
    public void TheSignatureWidgetStaysOffThePage(PdfConformance claim, double left, double bottom, double x, double y)
    {
        var doc = NewDocument(claim);
        doc.AddPage(new PdfRectangle(left, bottom, 600, 800));

        var bytes = doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });

        var p = Scan.Parse(bytes);
        Assert.Equal([x, y, x, y], p.Nums(p.Widgets().Single().Dict!["Rect"]));
        if (claim == PdfConformance.PdfUA1)
            Assert.DoesNotContain(Failed(claim, bytes), rule => rule.StartsWith("7.18", StringComparison.Ordinal));
    }

    // The document timestamp of a B-LTA signature is a second widget, appended to the first page.
    [Theory]
    [InlineData(PdfConformance.PdfUA1, -10, -10, -10, -10)]
    [InlineData(PdfConformance.PdfUA1, 0, 0, 0, 0)]
    [InlineData(PdfConformance.PdfUA1, 10, 10, 0, 0)]
    [InlineData(PdfConformance.PdfA2b, -10, -10, 0, 0)]
    public void TheDocumentTimestampWidgetStaysOffThePage(PdfConformance claim, double left, double bottom, double x, double y)
    {
        var doc = NewDocument(claim);
        doc.AddPage(new PdfRectangle(left, bottom, 600, 800));
        using var ms = new MemoryStream();

        doc.Sign(ms, new PdfSignatureSettings
        {
            Certificate = Certificate.Value,
            SigningTime = Pinned,
            Level = PadesLevel.B_LTA,
            TimestampClient = new TestTimestampClient(Pinned),
            RevocationClient = new CannedRevocation(),
        });

        var bytes = ms.ToArray();
        var p = Scan.Parse(bytes);
        var widgets = p.Widgets();
        Assert.Equal(2, widgets.Count);
        Assert.All(widgets, w => Assert.Equal([x, y, x, y], p.Nums(w.Dict!["Rect"])));
        if (claim == PdfConformance.PdfUA1)
            Assert.DoesNotContain(Failed(claim, bytes), rule => rule.StartsWith("7.18", StringComparison.Ordinal));
    }

    // ── A page the document does not hold (#851) ────────────────────────────────────────────

    // Its widget is in /Fields and no page shows it, so 7.18.1 and 7.18.4, which are about annotations on a page, do not
    // reach it. A tagged save refuses a reference to it (#569), which is why none is made here.
    [Theory]
    [InlineData("text", "foreign")]
    [InlineData("check", "foreign")]
    [InlineData("choice", "foreign")]
    [InlineData("button", "foreign")]
    [InlineData("radioAllForeign", "foreign")]
    [InlineData("text", "detached")]
    [InlineData("radioAllForeign", "detached")]
    public void AFieldOnAPageTheDocumentDoesNotHoldSavesUntagged(string kind, string where)
    {
        foreach (var path in new[] { "Save", "SaveAsync", "PrepareForSigning", "Linearize", "ObjectStreams" })
        {
            var doc = ForeignPageDocuments.New(PdfConformance.PdfUA1);
            var own = doc.AddPage();
            var other = where == "foreign" ? ForeignPageDocuments.Lender().Page : new PdfPage(PageSize.A4);
            ForeignPageDocuments.AddField(doc, kind, own, other);

            var bytes = ForeignPageDocuments.Write(doc, path);

            Assert.DoesNotContain(Failed(PdfConformance.PdfUA1, bytes), rule => rule.StartsWith("7.18", StringComparison.Ordinal));
        }
    }

    // A group with one button on an own page is judged by that button alone.
    [Theory]
    [InlineData("radioForeignFirst", "2")]
    [InlineData("radioForeignLast", "1")]
    public void TheButtonOnTheDocumentsOwnPageIsJudged(string kind, string export)
    {
        var doc = ForeignPageDocuments.New(PdfConformance.PdfUA1);
        ForeignPageDocuments.AddField(doc, kind, doc.AddPage(), ForeignPageDocuments.Lender().Page, "r");

        var refusal = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(doc));

        Assert.StartsWith($"The radio button '{export}' of the form field 'r' on page 1 has no Form structure element", refusal.Message);
    }

    // With both faults the structure check speaks first, and the field once that is put right.
    [Fact]
    public void AForeignPageLeafIsReportedBeforeAnUntaggedField()
    {
        var doc = ForeignPageDocuments.New(PdfConformance.PdfUA1);
        var page = doc.AddPage();
        var leaf = new PdfStructElem("P") { Page = ForeignPageDocuments.Lender().Page, Mcid = 0 };
        doc.RegisterStructElem(leaf);
        doc.AddTextField(page, "t", new PdfRectangle(72, 600, 272, 620), "v");

        var first = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(doc));
        leaf.Mcid = -1;
        var second = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(doc));

        Assert.Contains("14.7.5.2", first.Message);
        Assert.StartsWith("The form field 't' on page 1 has no Form structure element and no description.", second.Message);
    }
}
