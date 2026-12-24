// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Conformance.Tests.Oracle;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Reader;
using KernelConformance = VellumPdf.Document.PdfConformance;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// When a text entry that PDF/UA-1 or PDF/A-2b asks for counts as given (#889).
/// <see cref="PdfPreflight"/> and veraPDF are both asked about a file the library writes, as it is
/// or with an appended revision that replaces one entry.
/// </summary>
[Collection("veraPDF")]
public sealed class UaEmptyTextTests
{
    public static TheoryData<string, string, bool> Grid(string entries)
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var entry in entries.Split(", "))
        {
            foreach (var value in new[] { "text", "space", "byte order mark and space", "indirect text" })
                data.Add(entry, value, true);
            foreach (var value in new[]
            {
                "byte order mark", "UTF-8 byte order mark", "indirect byte order mark",
                "empty", "empty hex", "missing", "integer",
            })
                data.Add(entry, value, false);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Grid), "figure alt, formula alt")]
    public void AStructureElementAlt(string entry, string value, bool described) => Edited(entry, value, described);

    [Theory]
    [MemberData(nameof(Grid), "link contents")]
    public void ALinkContents(string entry, string value, bool described) => Edited(entry, value, described);

    [Theory]
    [MemberData(nameof(Grid), "annotation contents, element alt")]
    public void AnAnnotationDescription(string entry, string value, bool described) => Edited(entry, value, described);

    [Theory]
    [MemberData(nameof(Grid), "configuration name UA, configuration name 2b")]
    public void AnOptionalContentName(string entry, string value, bool described) => Edited(entry, value, described);

    [Theory]
    [MemberData(nameof(Grid), "F, UF")]
    public void AnEmbeddedFileName(string entry, string value, bool described) => Edited(entry, value, described);

    private static void Edited(string entry, string value, bool described)
    {
        var editor = new Editor(Written());
        var replacement = editor.Value(value);
        var key = entry.EndsWith("contents", StringComparison.Ordinal) ? PdfName.Contents : new PdfName("Alt");
        switch (entry)
        {
            case "figure alt":
                editor.Element("Figure").Set(key, replacement);
                break;
            case "formula alt":
                editor.Element("Formula").Set(key, replacement);
                break;
            case "element alt":
                editor.Link().Set(PdfName.Contents, PdfNull.Instance);
                editor.Element("Link").Set(key, replacement);
                break;
            case "configuration name UA" or "configuration name 2b":
                editor.AddOptionalContent(replacement);
                break;
            case "F" or "UF":
                editor.AddEmbeddedFile(entry, replacement);
                break;
            case "annotation alt":
                editor.Link().Set(PdfName.Contents, PdfNull.Instance).Set(key, replacement);
                break;
            case "own and element alt":
                editor.Link().Set(PdfName.Contents, PdfNull.Instance).Set(key, replacement);
                editor.Element("Link").Set(key, replacement);
                break;
            default:
                editor.Link().Set(key, replacement);
                break;
        }

        AssertBothAnswer(editor.Append(), Rule(entry), described);
    }

    // Neither is the mark the rules strip: a little-endian mark, and the mark a second time, are
    // bytes after it.
    [Theory]
    [InlineData("figure alt", "UTF-16LE byte order mark")]
    [InlineData("figure alt", "byte order mark twice")]
    [InlineData("link contents", "UTF-16LE byte order mark")]
    [InlineData("link contents", "byte order mark twice")]
    [InlineData("configuration name UA", "hex text")]
    [InlineData("configuration name 2b", "hex text")]
    public void OtherBytesAreText(string entry, string value) => Edited(entry, value, described: true);

    // ISO 32000-1, 14.9.3: an annotation is described through /Contents, so an /Alt in its own
    // dictionary describes nothing, whatever it holds (#911).
    [Theory]
    [InlineData("text")]
    [InlineData("indirect text")]
    [InlineData("byte order mark")]
    [InlineData("UTF-8 byte order mark")]
    public void AnAnnotationsOwnAltIsNoDescription(string value) => Edited("annotation alt", value, described: false);

    // The element's /Alt describes the annotation; an /Alt of its own takes nothing away.
    [Fact]
    public void AnAnnotationsOwnAltBesideTheElementsAlt() => Edited("own and element alt", "text", described: true);

    // ISO 14289-1, 7.2 asks for the language of text, and an empty /Contents holds none. veraPDF
    // asks for one all the same, unless the catalog declares a language (#911).
    [Theory]
    [InlineData("missing", true)]
    [InlineData("text", false)]
    public void AnEmptyContentsAndNoLanguage(string catalogLang, bool veraReports)
    {
        var editor = new Editor(Written());
        editor.Link().Set(PdfName.Contents, editor.Value("empty"));
        editor.Catalog().Set(new PdfName("Lang"), editor.Value(catalogLang));

        AssertBothAnswer(editor.Append(), ("ISO14289-1:7.2-24", "7.2", 24), described: true, veraReports);
    }

    // ISO 32000-1, 14.9.2.2: an empty language identifier says that the language is unknown.
    // veraPDF takes the entry for a language all the same (#911).
    [Theory]
    [InlineData("ISO14289-1:7.2-24", 24, "missing", true)]
    [InlineData("ISO14289-1:7.2-24", 24, "empty", false)]
    [InlineData("ISO14289-1:7.2-33", 33, "missing", true)]
    [InlineData("ISO14289-1:7.2-33", 33, "empty", false)]
    public void AnEmptyCatalogLanguage(string rule, int test, string catalogLang, bool veraReports)
    {
        var editor = new Editor(Written());
        editor.Catalog().Set(new PdfName("Lang"), editor.Value(catalogLang));

        AssertBothAnswer(editor.Append(), (rule, "7.2", test), described: false, veraReports);
    }

    // ISO 32000-1, 14.9.2.2: the empty string says that the language is unknown. veraPDF takes the
    // entry for a language.
    [Theory]
    [InlineData("catalog", "ISO14289-1:7.2-30", 30)]
    [InlineData("element", "ISO14289-1:7.2-22", 22)]
    [InlineData("property list", "ISO14289-1:7.2-30", 30)]
    public void AnEmptyLanguageIsNone(string place, string rule, int test)
    {
        var written = Written(
            span: place != "element",
            spanLanguage: place == "property list" ? "" : null,
            noLanguage: place != "catalog");
        // The library writes the list, so nothing is appended for it.
        if (place == "property list")
        {
            AssertBothAnswer(written, (rule, "7.2", test), described: false, veraReports: false);
            return;
        }

        var editor = new Editor(written);
        var empty = new PdfLiteralString(Array.Empty<byte>());
        if (place == "catalog")
            editor.Catalog().Set(new PdfName("Lang"), empty);
        if (place == "element")
        {
            editor.Element("Figure").Set(new PdfName("Lang"), empty);
            editor.Element("Formula").Set(new PdfName("Lang"), empty);
        }

        AssertBothAnswer(editor.Append(), (rule, "7.2", test), described: false, veraReports: false);
    }

    // Two names that are the same lone mark break both tests of 6.9. Preflight does not compare
    // two empty strings, where veraPDF does: the file fails 6.9-1 in both.
    [Theory]
    [InlineData("byte order mark", true)]
    [InlineData("UTF-8 byte order mark", true)]
    [InlineData("text", true)]
    [InlineData("empty", false)]
    public void TwoConfigurationsOfOneName(string value, bool preflightReports)
    {
        var editor = new Editor(Written());
        editor.AddOptionalContent(editor.Value(value), editor.Value(value));
        var bytes = editor.Append();

        AssertBothAnswer(
            bytes, ("ISO19005-2:6.9-2-config-name-unique", "6.9", 2), described: !preflightReports, veraReports: true);
    }

    [Theory]
    [InlineData("Figure", "figure alt")]
    [InlineData("Formula", "formula alt")]
    public void AnEmptyAltTextAsTheLibraryWritesIt(string type, string entry)
    {
        var bytes = Written(emptyAltOn: type);
        // The byte order mark and nothing after it.
        var alt = new Editor(bytes).Element(type).Get(new PdfName("Alt"));
        Assert.Equal([0xFE, 0xFF], Assert.IsType<PdfLiteralString>(alt).Bytes.ToArray());

        AssertBothAnswer(bytes, Rule(entry), described: false);
    }

    [Theory]
    [InlineData("link contents")]
    [InlineData("annotation contents")]
    public void AnEmptyContentsAsTheLibraryWritesIt(string entry) =>
        AssertBothAnswer(Written(linkContents: "", tagLink: false), Rule(entry), described: false);

    private static (string Id, string Clause, int Test) Rule(string entry) => entry switch
    {
        "figure alt" => ("ISO14289-1:7.3-1", "7.3", 1),
        "formula alt" => ("ISO14289-1:7.7-1", "7.7", 1),
        "link contents" => ("ISO14289-1:7.18.5-2", "7.18.5", 2),
        "configuration name UA" => ("ISO14289-1:7.10-1", "7.10", 1),
        "configuration name 2b" => ("ISO19005-2:6.9-1-config-name", "6.9", 1),
        "F" or "UF" => ("ISO14289-1:7.11-1", "7.11", 1),
        _ => ("ISO14289-1:7.18.1-2", "7.18.1", 2),
    };

    internal static void AssertBothAnswer(
        byte[] bytes, (string Id, string Clause, int Test) rule, bool described, bool? veraReports = null)
    {
        var pdfA = rule.Id.StartsWith("ISO19005-2", StringComparison.Ordinal);
        var preflightFails = PdfPreflight.Validate(bytes, pdfA ? PdfConformance.PdfA2B : PdfConformance.PdfUA1)
            .Assertions.Any(a => a.RuleId == rule.Id);

        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-889-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, pdfA ? "2b" : "ua1");
            Assert.Contains(
                pdfA ? "profileName=\"PDF/A-2b validation profile\"" : "profileName=\"PDF/UA-1 validation profile\"",
                report,
                StringComparison.Ordinal);
            var veraFails = report.Contains(
                $"clause=\"{rule.Clause}\" testNumber=\"{rule.Test}\" status=\"failed\"", StringComparison.Ordinal);
            // Preflight first, veraPDF second.
            Assert.Equal((!described, veraReports ?? !described), (preflightFails, veraFails));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A tagged figure, a formula element and one link, each with a description unless a case says otherwise.
    private static byte[] Written(
        string? emptyAltOn = null,
        string linkContents = "A link",
        bool tagLink = true,
        bool span = false,
        string? spanLanguage = null,
        bool noLanguage = false)
    {
        using var d = new PdfDocument
        {
            Conformance = KernelConformance.PdfUA1,
            Language = noLanguage ? null : "en-US",
        };
        d.Info.Title = "Alternative descriptions";
        var page = d.AddPage();

        var image = d.RegisterImageXObject(page, BmpImageLoader.Load(OnePixelBmp()), "Im0");
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("Figure");
        if (span)
            canvas.BeginSpanMarkedContent(spanLanguage, "picture");
        canvas.SaveState().Concat(40, 0, 0, 40, 100, 600).DoXObject(image).RestoreState();
        if (span)
            canvas.EndMarkedContent();
        canvas.EndMarkedContent();
        canvas.Finish();

        d.RegisterStructElem(new PdfStructElem("Figure")
        {
            Page = page,
            Mcid = mcid,
            AltText = emptyAltOn == "Figure" ? "" : "An image",
        });
        d.RegisterStructElem(new PdfStructElem("Formula") { AltText = emptyAltOn == "Formula" ? "" : "x" });

        var link = new PdfLinkAnnotation
        {
            Rect = new PdfRectangle(100, 500, 300, 520),
            Uri = "https://example.org/",
            Contents = linkContents,
        };
        d.RegisterLinkAnnotation(page, link);
        if (tagLink)
        {
            var element = new PdfStructElem("Link");
            element.AddLinkReference(page, link);
            d.RegisterStructElem(element);
        }

        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    private static byte[] OnePixelBmp()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("BM"u8);
        w.Write(58); // file size
        w.Write(0);
        w.Write(54); // offset of the pixel row
        w.Write(40); // BITMAPINFOHEADER
        w.Write(1); // width
        w.Write(1); // height
        w.Write((short)1);
        w.Write((short)24);
        for (var i = 0; i < 6; i++)
            w.Write(0);
        w.Write(0x00808080);
        w.Flush();
        return ms.ToArray();
    }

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

        internal PdfDictionary Element(string type) => Change("S", type);

        internal PdfDictionary Link() => Change("Subtype", "Link");

        internal PdfDictionary Catalog() => Change("Type", "Catalog");

        internal void AddOptionalContent(PdfObject name, PdfObject? second = null)
        {
            var properties = new PdfDictionary()
                .Set(new PdfName("OCGs"), new PdfArray([]))
                .Set(new PdfName("D"), new PdfDictionary().Set(new PdfName("Name"), name));
            if (second is not null)
                properties.Set(new PdfName("Configs"), new PdfArray([new PdfDictionary().Set(new PdfName("Name"), second)]));
            Change("Type", "Catalog").Set(new PdfName("OCProperties"), properties);
        }

        // A file specification in the EmbeddedFiles name tree; the named entry takes the value.
        internal void AddEmbeddedFile(string entry, PdfObject value)
        {
            var stream = new PdfStream("data"u8.ToArray());
            stream.Dictionary.Set(PdfName.Type, new PdfName("EmbeddedFile"));
            var name = new PdfLiteralString("data.txt"u8.ToArray());
            var filespec = new PdfDictionary()
                .Set(PdfName.Type, new PdfName("Filespec"))
                .Set(new PdfName("F"), name)
                .Set(new PdfName("UF"), name)
                .Set(new PdfName("EF"), new PdfDictionary().Set(new PdfName("F"), Add(stream)));
            filespec.Set(new PdfName(entry), value);
            var tree = new PdfDictionary().Set(new PdfName("Names"), new PdfArray([name, Add(filespec)]));
            Change("Type", "Catalog").Set(new PdfName("Names"), new PdfDictionary().Set(new PdfName("EmbeddedFiles"), tree));
        }

        internal PdfObject Value(string kind)
        {
            static PdfLiteralString Literal(params byte[] bytes) => new(bytes);
            return kind switch
            {
                "text" => Literal("Description"u8.ToArray()),
                "space" => Literal(0x20),
                "byte order mark and space" => Literal(0xFE, 0xFF, 0x00, 0x20),
                "indirect text" => Add(Literal("Description"u8.ToArray())),
                "hex text" => new PdfHexString("Description"u8.ToArray()),
                "UTF-16LE byte order mark" => Literal(0xFF, 0xFE),
                "byte order mark twice" => Literal(0xFE, 0xFF, 0xFE, 0xFF),
                "byte order mark" => Literal(0xFE, 0xFF),
                "UTF-8 byte order mark" => Literal(0xEF, 0xBB, 0xBF),
                "indirect byte order mark" => Add(Literal(0xFE, 0xFF)),
                "empty" => Literal(),
                "empty hex" => new PdfHexString(Array.Empty<byte>()),
                "missing" => PdfNull.Instance,
                "integer" => new PdfInteger(5),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };
        }

        internal byte[] Append() =>
            _reader.AppendRevision([.. _changed.Select(c => (c.Key, 0, c.Value))]);

        private PdfDictionary Change(string key, string name)
        {
            var number = Enumerable.Range(1, _reader.Size - 1).Single(n =>
                _reader.Resolve(n) is PdfDictionary d && d.Get(new PdfName(key)) is PdfName value && value.Value == name);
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
