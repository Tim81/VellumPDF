// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.Reader;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// What describes a form field for ISO 14289-1:2014, 7.18.1 (#881): each case is a file the library
/// writes, most with an appended revision that edits it, and <see cref="PdfPreflight"/> and veraPDF
/// are both asked about it.
/// </summary>
[Collection("veraPDF")]
public sealed class UaFormFieldDescriptionTests
{
    private const string RuleId = "ISO14289-1:7.18.1-3";

    [Theory]
    [InlineData("text", true)]
    [InlineData("space", true)]
    [InlineData("indirect text", true)]
    [InlineData("hex", true)]
    [InlineData("empty", false)]
    [InlineData("byte order mark", false)]
    [InlineData("UTF-8 byte order mark", false)]
    [InlineData("integer", false)]
    [InlineData("indirect empty", false)]
    public void TuOfAMergedField(string value, bool described) =>
        Check(TextField(alt: null), e => e.Widget(0).Set(new PdfName("TU"), e.Value(value)), "/TU", described);

    [Theory]
    [InlineData("text", true)]
    [InlineData("space", true)]
    [InlineData("byte order mark and space", true)]
    [InlineData("indirect text", true)]
    [InlineData("hex", true)]
    [InlineData("empty", false)]
    [InlineData("byte order mark", false)]
    [InlineData("empty hex", false)]
    [InlineData("UTF-8 byte order mark", false)]
    [InlineData("name", false)]
    public void AltOfTheFormElement(string value, bool described) =>
        Check(TextField(alt: null), e => e.Form(0).Set(new PdfName("Alt"), e.Value(value)), "/Alt", described);

    [Fact]
    public void AnEmptyAltTextAsTheLibraryWritesIt()
    {
        var bytes = TextField(alt: "");
        // The byte order mark and nothing after it.
        var alt = new Editor(bytes).Form(0).Get(new PdfName("Alt"));
        var written = alt is PdfHexString hex ? hex.Bytes : Assert.IsType<PdfLiteralString>(alt).Bytes;
        Assert.Equal([0xFE, 0xFF], written.ToArray());
        AssertBothAnswer(bytes, described: false);
    }

    [Theory]
    [InlineData("text", "empty", true)]
    [InlineData("empty", "text", true)]
    [InlineData("empty", "empty", false)]
    public void TuAndAltTogether(string tu, string alt, bool described) =>
        Check(
            TextField(alt: null),
            e =>
            {
                e.Widget(0).Set(new PdfName("TU"), e.Value(tu));
                e.Form(0).Set(new PdfName("Alt"), e.Value(alt));
            },
            "/TU",
            described);

    [Fact]
    public void ARadioGroupWithNoDescription() => AssertBothAnswer(RadioGroup(), described: false, findings: 3);

    [Theory]
    [InlineData("text", true)]
    [InlineData("byte order mark", false)]
    public void TuOnTheFieldOfARadioGroup(string value, bool described) =>
        Check(RadioGroup(), e => e.Field().Set(new PdfName("TU"), e.Value(value)), "/TU", described, findings: 3);

    [Fact]
    public void AltOnOneOfTwoWidgets() =>
        Check(RadioGroup(), e => e.Form(0).Set(new PdfName("Alt"), e.Value("text")), "/Alt", described: false, findings: 2);

    [Fact]
    public void TuOnTheWidgetsOfARadioGroupAlone() =>
        Check(
            RadioGroup(),
            e =>
            {
                e.Widget(0).Set(new PdfName("TU"), e.Value("text"));
                e.Widget(1).Set(new PdfName("TU"), e.Value("text"));
            },
            "/TU",
            described: false);

    [Fact]
    public void AnEmptyTuOnAWidgetDoesNotHideTheTuOfItsField() =>
        Check(
            RadioGroup(),
            e =>
            {
                e.Field().Set(new PdfName("TU"), e.Value("text"));
                e.Widget(0).Set(new PdfName("TU"), e.Value("empty"));
                e.Widget(1).Set(new PdfName("TU"), e.Value("empty"));
            },
            "/TU",
            described: true);

    // A widget with a partial name is a field of its own, so the TU of its parent is not its TU.
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public void AKidWithAPartialNameHasItsOwnTu(bool onParent, bool onKids, bool described) =>
        Check(
            RadioGroup(),
            e =>
            {
                for (var i = 0; i < 2; i++)
                {
                    e.Widget(i).Set(new PdfName("T"), e.Value("text"));
                    if (onKids)
                        e.Widget(i).Set(new PdfName("TU"), e.Value("text"));
                }

                if (onParent)
                    e.Field().Set(new PdfName("TU"), e.Value("text"));
            },
            "/T",
            described,
            findings: 2);

    [Fact]
    public void TuAboveTheFieldOfARadioGroup() =>
        Check(RadioGroup(), e => e.PutUnderNamedParent(e.Value("text")), "/TU", described: false, findings: 3);

    [Theory]
    [InlineData(null)]
    [InlineData("empty")]
    public void TuAboveAMergedField(string? own) =>
        Check(
            TextField(alt: null),
            e =>
            {
                if (own is not null)
                    e.Widget(0).Set(new PdfName("TU"), e.Value(own));
                e.PutUnderNamedParent(e.Value("text"));
            },
            "/TU",
            described: false);

    // A null entry is no entry (ISO 32000-1, 7.3.9), so a widget with a null T takes the TU of its
    // parent. veraPDF 1.30.4 agrees for a direct null and reads a reference to null as a name.
    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, false, true)]
    public void AWidgetWithANullPartialName(bool onParent, bool indirect, bool described, bool veraDescribed)
    {
        var editor = new Editor(RadioGroup());
        for (var i = 0; i < 2; i++)
        {
            var widget = editor.Widget(i);
            widget.Set(new PdfName("T"), editor.Value(indirect ? "indirect null" : "null"));
            if (!onParent)
                widget.Set(new PdfName("TU"), editor.Value("text"));
        }

        if (onParent)
            editor.Field().Set(new PdfName("TU"), editor.Value("text"));

        AssertBothAnswer(editor.Append(), described, veraDescribed);
    }

    // veraPDF does not take such a widget for a field widget (docs/conformance-divergences.md, D8).
    [Fact]
    public void AWidgetWithNeitherAPartialNameNorAParent()
    {
        var editor = new Editor(TextField(alt: null));
        editor.Widget(0).Set(new PdfName("T"), PdfNull.Instance);

        AssertBothAnswer(editor.Append(), described: false, veraDescribed: true);
    }

    [Fact]
    public void AFieldThatIsItsOwnParent() =>
        Check(
            RadioGroup(),
            e => e.Field().Set(PdfName.Parent, new PdfIndirectReference(e.FieldNumber)),
            "/Parent",
            described: false,
            findings: 3);

    private static void Check(byte[] written, Action<Editor> edit, string key, bool described, int findings = 1)
    {
        var editor = new Editor(written);
        edit(editor);
        var bytes = editor.Append();
        Assert.Contains(key, Encoding.Latin1.GetString(bytes.AsSpan(written.Length)), StringComparison.Ordinal);
        AssertBothAnswer(bytes, described, findings: findings);
    }

    // findings is what preflight reports when the case is not described.
    private static void AssertBothAnswer(byte[] bytes, bool described, bool? veraDescribed = null, int findings = 1)
    {
        var result = PdfPreflight.Validate(bytes, PdfConformance.PdfUA1);
        var found = result.Assertions.Where(a => a.RuleId == RuleId).ToList();
        Assert.Equal(described ? 0 : findings, found.Count);
        Assert.All(found, a =>
        {
            Assert.Equal(PreflightSeverity.Error, a.Severity);
            Assert.Equal("ISO 14289-1:2014, 7.18.1", a.Clause);
        });

        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-881-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, "ua1");
            Assert.Contains("profileName=\"PDF/UA-1 validation profile\"", report, StringComparison.Ordinal);
            Assert.Equal(
                !(veraDescribed ?? described),
                report.Contains("clause=\"7.18.1\" testNumber=\"3\" status=\"failed\"", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static PdfRectangle Box(double y) => new(100, y, 300, y + 20);

    // Tagged and with no claim: a PDF/UA-1 save refuses a widget with no description (#777), and these cases need one.
    // The rule under test is asked for by name below, so it does not depend on what the file claims.
    private static byte[] Saved(Action<PdfDocument, PdfPage> build)
    {
        using var d = new PdfDocument { Tagged = true, Language = "en-US" };
        d.Info.Title = "Form descriptions";
        build(d, d.AddPage());
        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    private static byte[] TextField(string? alt) => Saved((d, page) =>
    {
        d.AddTextField(page, "f", Box(600), "v");
        var form = new PdfStructElem("Form") { AltText = alt };
        form.AddFormFieldReference("f");
        d.RegisterStructElem(form);
    });

    private static byte[] RadioGroup() => Saved((d, page) =>
    {
        d.AddRadioButtonGroup("f", [new RadioOption(page, Box(600), "a"), new RadioOption(page, Box(540), "b")], "a");
        foreach (var export in new[] { "a", "b" })
        {
            var form = new PdfStructElem("Form");
            form.AddFormFieldReference("f", export);
            d.RegisterStructElem(form);
        }
    });

    // The objects of a written file that a case changes or adds, appended as one revision.
    private sealed class Editor
    {
        private readonly PdfDocumentReader _reader;
        private readonly Dictionary<int, PdfObject> _changed = [];
        private int _next;

        internal Editor(byte[] written)
        {
            _reader = PdfReader.Open(written);
            _next = _reader.Size;
        }

        private PdfDictionary Catalog => (PdfDictionary)Resolve(CatalogNumber);

        private int CatalogNumber => ((PdfIndirectReference)_reader.Trailer.Get(PdfName.Root)!).ObjectNumber;

        internal int FieldNumber =>
            ((PdfIndirectReference)((PdfArray)AcroForm(out _, out _).Get(new PdfName("Fields"))!)[0]).ObjectNumber;

        internal PdfDictionary Field() => Change(FieldNumber);

        // The merged field of a text field, or the i-th kid of a radio group.
        internal PdfDictionary Widget(int i)
        {
            var field = (PdfDictionary)Resolve(FieldNumber);
            return field.Get(PdfName.Kids) is PdfArray kids
                ? Change(((PdfIndirectReference)kids[i]).ObjectNumber)
                : Change(FieldNumber);
        }

        internal PdfDictionary Form(int i) => Change(Enumerable.Range(1, _reader.Size - 1)
            .Where(n => _reader.Resolve(n) is PdfDictionary d && d.Get(new PdfName("S")) is PdfName { Value: "Form" })
            .ElementAt(i));

        internal PdfObject Value(string kind)
        {
            static PdfLiteralString Literal(params byte[] bytes) => new(bytes);
            return kind switch
            {
                "text" => Literal("Description"u8.ToArray()),
                "space" => Literal(0x20),
                "empty" => Literal(),
                "empty hex" => new PdfHexString(Array.Empty<byte>()),
                "byte order mark" => Literal(0xFE, 0xFF),
                "byte order mark and space" => Literal(0xFE, 0xFF, 0x00, 0x20),
                "UTF-8 byte order mark" => Literal(0xEF, 0xBB, 0xBF),
                "name" => new PdfName("Description"),
                "integer" => new PdfInteger(5),
                "indirect text" => Add(Literal("Description"u8.ToArray())),
                "indirect empty" => Add(Literal()),
                "hex" => new PdfHexString("Description"u8.ToArray()),
                "null" => PdfNull.Instance,
                "indirect null" => Add(PdfNull.Instance),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };
        }

        // A non-terminal field that holds the form's one field and carries the TU.
        internal void PutUnderNamedParent(PdfObject tu)
        {
            var child = FieldNumber;
            var parent = Add(new PdfDictionary()
                .Set(new PdfName("T"), new PdfLiteralString("group"u8.ToArray()))
                .Set(PdfName.Kids, new PdfArray([new PdfIndirectReference(child)]))
                .Set(new PdfName("TU"), tu));
            Change(child).Set(PdfName.Parent, parent);

            var acroForm = AcroForm(out var owner, out var holder);
            acroForm.Set(new PdfName("Fields"), new PdfArray([parent]));
            if (holder is not null)
                holder.Set(new PdfName("AcroForm"), acroForm);
            _changed[owner] = holder ?? acroForm;
        }

        internal byte[] Append() =>
            _reader.AppendRevision([.. _changed.Select(c => (c.Key, 0, c.Value))]);

        // The AcroForm dictionary, the number of the object to rewrite for it, and that object when
        // the dictionary is written inside the catalog.
        private PdfDictionary AcroForm(out int owner, out PdfDictionary? holder)
        {
            var entry = Catalog.Get(new PdfName("AcroForm"))!;
            if (entry is PdfIndirectReference reference)
            {
                owner = reference.ObjectNumber;
                holder = null;
                return ((PdfDictionary)Resolve(owner)).ShallowCopy();
            }

            owner = CatalogNumber;
            holder = Catalog.ShallowCopy();
            return ((PdfDictionary)entry).ShallowCopy();
        }

        private PdfObject Resolve(int number) =>
            _changed.TryGetValue(number, out var changed) ? changed : _reader.Resolve(number)!;

        private PdfDictionary Change(int number)
        {
            if (!_changed.TryGetValue(number, out var changed))
                _changed[number] = changed = ((PdfDictionary)_reader.Resolve(number)!).ShallowCopy();
            return (PdfDictionary)changed;
        }

        private PdfIndirectReference Add(PdfObject value)
        {
            _changed[_next] = value;
            return new PdfIndirectReference(_next++);
        }
    }
}
