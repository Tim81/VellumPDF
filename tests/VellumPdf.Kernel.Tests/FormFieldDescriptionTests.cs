// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary><see cref="FormFieldOptions.Description"/> and the <c>/TU</c> entry it writes (#777).</summary>
public sealed class FormFieldDescriptionTests
{
    private const string Text = "Family name";

    // Every field, with the names ConformanceAuditG6Support.AddField uses.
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

    private static void Add(PdfDocument doc, PdfPage page, Kind kind, double y, FormFieldOptions? options)
    {
        var name = NameOf(kind);
        switch (kind)
        {
            case Kind.Text:
                doc.AddTextField(page, name, Box(y), "Hello", options);
                break;
            case Kind.CheckOn:
            case Kind.CheckOff:
                doc.AddCheckBox(page, name, Box(y), kind == Kind.CheckOn, options);
                break;
            case Kind.Radio:
                doc.AddRadioButtonGroup(
                    name,
                    [new RadioOption(page, Box(y), "A"), new RadioOption(page, Box(y - 30), "B")],
                    "A",
                    options);
                break;
            case Kind.Combo:
                doc.AddChoiceField(page, name, Box(y), ["x", "y"], "y", true, options);
                break;
            case Kind.List:
                doc.AddChoiceField(page, name, Box(y), ["x", "y"], "y", false, options);
                break;
            case Kind.Push:
                doc.AddPushButton(page, name, Box(y), "Go", options);
                break;
        }
    }

    private static PdfDocument Document(PdfConformance claim, FormFieldOptions? options, params Kind[] kinds)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        var y = 700.0;
        foreach (var kind in kinds)
        {
            Add(doc, page, kind, y, options);
            y -= 70;
        }

        return doc;
    }

    // Under PDF/UA-1 a field that has no description needs AltText to be saved at all.
    private static PdfDocument Tagged(PdfDocument doc, Kind kind) => FormTagging.ForUa1(
        doc, [.. (kind == Kind.Radio ? new string?[] { "A", "B" } : [null]).Select(e => (NameOf(kind), e))]);

    private static FormFieldOptions Described(string text = Text) => new() { Description = text };

    private static string[] Keys(Scan.Obj o) => [.. o.Dict!.Entries.Select(e => e.Key)];

    public static TheoryData<PdfConformance, int> ClaimsAndKinds()
    {
        var data = new TheoryData<PdfConformance, int>();
        foreach (var claim in Claims)
        {
            foreach (var kind in AllKinds)
                data.Add(claim, (int)kind);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ClaimsAndKinds))]
    public void TheDescriptionIsTheLastEntryOfTheFieldDictionaryAndOfNoOther(PdfConformance claim, int kindNumber)
    {
        var kind = (Kind)kindNumber;
        var described = Scan.Parse(Save(Tagged(Document(claim, Described(), kind), kind)));
        var plain = Scan.Parse(Save(Tagged(Document(claim, null, kind), kind)));

        var field = described.FieldNamed(NameOf(kind));
        // A tagged widget that is also the field has StructParent after the field's own entries.
        var expected = Keys(plain.FieldNamed(NameOf(kind))).ToList();
        expected.Insert(expected[^1] == "StructParent" ? expected.Count - 1 : expected.Count, "TU");
        Assert.Equal(expected, Keys(field));
        Assert.Equal(Text, Decode(Assert.IsType<Scan.PStr>(field.Dict!["TU"])));
        Assert.Single(described.Objects, o => o.Dict?["TU"] is not null);
        Assert.DoesNotContain(plain.Objects, o => o.Dict?["TU"] is not null);
    }

    [Theory]
    [InlineData("Größe (mm) \\ )")]
    [InlineData("Ω € \uD83D\uDE00")]
    [InlineData(" padded ")]
    public void TheTextIsDecodedAsItWasPassed(string text)
    {
        var file = Scan.Parse(Save(Document(PdfConformance.None, Described(text), Kind.Text)));

        Assert.Equal(text, Decode(Assert.IsType<Scan.PStr>(file.FieldNamed("text").Dict!["TU"])));
    }

    [Fact]
    public void OneOptionsObjectDescribesEachFieldItIsPassedTo()
    {
        var file = Scan.Parse(Save(Document(PdfConformance.None, Described(), AllKinds)));

        Assert.Equal(AllKinds.Length, file.Objects.Count(o => o.Dict?["TU"] is not null));
    }

    public static TheoryData<int> RefusedValues()
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < Refused.Length; i++)
            data.Add(i);
        return data;
    }

    // By index: a lone surrogate does not survive as a theory argument.
    private static readonly string[] Refused =
    [
        "",
        " ",
        "\t\r\n",
        "\u00A0\u3000",
        "\uD800",
        "a\uDC00b",
        "ab\uD800",
        "\uDC00\uD800",
        new string('a', 16_383),
        "Family\u001Bname",
        "\u200B",
        "\uFEFF",
        "\u00AD",
        "\0",
        " \u200B\t\0\u00AD\uFEFF ",
        "\U000E0001", // a format character above U+FFFF
    ];

    [Theory]
    [MemberData(nameof(RefusedValues))]
    public void AnUnusableValueIsRefusedByTheInitializer(int index)
    {
        var e = Assert.Throws<ArgumentException>(() => new FormFieldOptions { Description = Refused[index] });

        Assert.Equal("value", e.ParamName);
    }

    // One visible character is enough, and the text is written as passed.
    [Theory]
    [InlineData("a\u200B")]
    [InlineData("\uFEFFa")]
    [InlineData("a\u00AD")]
    [InlineData("a\0")]
    [InlineData("\U000E0001a")]
    public void AnInvisibleCharacterBesideALetterIsWrittenAsPassed(string text)
    {
        var file = Scan.Parse(Save(Document(PdfConformance.None, Described(text), Kind.Text)));

        Assert.Equal(text, Decode(Assert.IsType<Scan.PStr>(file.FieldNamed("text").Dict!["TU"])));
    }

    private static string Message(string value) =>
        Assert.Throws<ArgumentException>(() => new FormFieldOptions { Description = value }).Message;

    [Theory]
    [InlineData("\u200B", "1 character, not visible")]
    [InlineData("   ", "3 characters, none visible")]
    public void TheRefusalOfABlankValueSaysWhy(string value, string count) => Assert.Equal(
        $"FormFieldOptions.Description is blank ({count}). It is written as the field's alternative " +
        "name (/TU, ISO 32000-2, 12.7.4.1), and a blank one names nothing. Pass a text that names the field, or leave " +
        "Description null. (Parameter 'value')",
        Message(value));

    [Theory]
    [InlineData("a")]
    [InlineData("\uD83D\uDE00")]
    public void TheRefusalOfALongValueSaysWhy(string last)
    {
        // The second case puts a surrogate pair across the point the quoted start is cut at.
        var value = new string('x', 39) + last + new string('y', 16_383 - 39 - last.Length);
        var start = new string('x', 39) + (last.Length == 1 ? last : "");

        Assert.Equal(
            $"FormFieldOptions.Description has 16383 characters, beginning \"{start}...\"; the limit is 16382. A longer " +
            "one can pass the 32,767 bytes ISO 19005-2, 6.1.13 allows a string in a PDF/A-2 file, so the limit holds " +
            "with and without that claim. Shorten the text. (Parameter 'value')",
            Message(value));
    }

    [Fact]
    public void TheRefusalOfAnUnpairedSurrogateSaysWhy() => Assert.Equal(
        "FormFieldOptions.Description holds an unpaired surrogate, U+DC00, at index 1. It is not a character, so the " +
        "text cannot be written as a PDF text string (ISO 32000-2, 7.9.2.2.1). Remove it or complete the pair. " +
        "(Parameter 'value')",
        Message("a\uDC00b"));

    // A complete escape is refused like a lone one.
    [Theory]
    [InlineData("\u001BFamily name", 0)]
    [InlineData("Family\u001Bname", 6)]
    [InlineData("Family name\u001B", 11)]
    [InlineData("\u001Bnl\u001BFamilienaam", 0)]
    [InlineData("\u001B", 0)]
    public void TheRefusalOfAnEscapeCharacterSaysWhy(string value, int index) => Assert.Equal(
        $"FormFieldOptions.Description holds U+001B at index {index}. In a PDF text string U+001B starts and ends a " +
        "language escape (ISO 32000-2, 7.9.2.2.2), and Description takes text only. Remove it, and set the " +
        "language with PdfDocument.Language. (Parameter 'value')",
        Message(value));

    [Fact]
    public void TheDocumentStaysUsableAfterARefusedDescription()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        Assert.Throws<ArgumentException>(
            () => doc.AddTextField(page, "text", Box(700), "Hello", Described("Family\u001Bname")));

        doc.AddTextField(page, "text", Box(700), "Hello", Described());
        var file = Scan.Parse(Save(doc));

        Assert.Equal(Text, Decode(Assert.IsType<Scan.PStr>(file.FieldNamed("text").Dict!["TU"])));
    }

    [Fact]
    public void NullIsAccepted()
    {
        Assert.Null(new FormFieldOptions { Description = null }.Description);
        Assert.Null(new FormFieldOptions().Description);
    }

    // 16,382 characters in UTF-16BE with its mark is 32,766 bytes, one under the PDF/A-2 limit.
    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void TheLongestDescriptionSavesUnderPdfAAndVeraPdfReportsNoStringLimit(PdfConformance claim)
    {
        var text = new string('Ω', 16_382);
        var bytes = Save(Document(claim, Described(text), Kind.Text));

        var field = Scan.Parse(bytes).FieldNamed("text");
        Assert.Equal(32_766, Assert.IsType<Scan.PStr>(field.Dict!["TU"]).Bytes.Length);
        Assert.DoesNotContain(Failed(claim, bytes), rule => rule.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    public static TheoryData<int> KindNumbers()
    {
        var data = new TheoryData<int>();
        foreach (var kind in AllKinds)
            data.Add((int)kind);
        return data;
    }

    // What is left is the two font rules (#671). The same document without the description is refused.
    [Theory]
    [MemberData(nameof(KindNumbers))]
    public void UnderPdfUa1_AReferencedWidgetWithADescriptionFailsNo718Rule(int kindNumber)
    {
        var kind = (Kind)kindNumber;
        string[] fonts = UsesZapfDingbats(kind) ? ["7.21.4.1-1", "7.21.7-1"] : ["7.21.4.1-1"];

        var described = Referenced(Described(), kind);
        var file = Scan.Parse(described);
        // Only StructParent, which the Form reference adds to a widget, comes after TU.
        string[] fromTu = kind == Kind.Radio ? ["TU"] : ["TU", "StructParent"];
        Assert.Equal(fromTu, Keys(file.FieldNamed(NameOf(kind))).SkipWhile(k => k != "TU"));
        Assert.Contains("/OBJR", Encoding.Latin1.GetString(described));
        Assert.DoesNotContain("/Alt ", Encoding.Latin1.GetString(described));

        Assert.Equal(fonts, Failed(PdfConformance.PdfUA1, described));
        // With neither a description nor AltText there is no file to compare with.
        var refused = Assert.Throws<InvalidOperationException>(() => Referenced(null, kind));
        Assert.Contains("has no description", refused.Message);
    }

    // Each widget referenced from a Form element of its own, with no AltText.
    private static byte[] Referenced(FormFieldOptions? options, Kind kind)
    {
        var doc = Document(PdfConformance.PdfUA1, options, kind);
        foreach (var export in kind == Kind.Radio ? new string?[] { "A", "B" } : [null])
        {
            var form = new PdfStructElem("Form");
            if (export is null)
                form.AddFormFieldReference(NameOf(kind));
            else
                form.AddFormFieldReference(NameOf(kind), export);
            doc.RegisterStructElem(form);
        }

        return Save(doc);
    }

    // PDFDocEncoding where its byte and the character agree, UTF-16BE with its mark otherwise.
    [Theory]
    [InlineData("Family name", "46616D696C79206E616D65")]
    [InlineData("Ω", "FEFF03A9")]
    public void TuIsWrittenAsTheseBytes(string text, string hex)
    {
        var file = Scan.Parse(Save(Document(PdfConformance.None, Described(text), Kind.Text)));

        Assert.Equal(hex, Convert.ToHexString(Assert.IsType<Scan.PStr>(file.FieldNamed("text").Dict!["TU"]).Bytes));
    }

    // Each save call writes the fields. An encrypted file hides the strings, so those cells are only run.
    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task EverySaveCallWritesTheDescriptions(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(c => AllKinds.Aggregate(Document(c, Described(), AllKinds), Tagged), claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null
                || (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            {
                return;
            }

            var file = Scan.Parse(outcome.Bytes);
            Assert.Equal(
                AllKinds.Select(_ => Text),
                file.Objects.Where(o => o.Dict?["TU"] is not null)
                    .Select(o => Decode(Assert.IsType<Scan.PStr>(o.Dict!["TU"]))));
        });
}
