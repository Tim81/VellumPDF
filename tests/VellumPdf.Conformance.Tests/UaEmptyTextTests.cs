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

    // veraPDF does not take an annotation's own /Alt for a description, so only a value that
    // neither takes can be asked of both.
    [Theory]
    [InlineData("byte order mark")]
    [InlineData("UTF-8 byte order mark")]
    public void AnAnnotationsOwnAltThatIsOnlyAMark(string value) => Edited("annotation alt", value, described: false);

    // Two names of the same bytes are one name, in preflight and in veraPDF; without text they break
    // 6.9-1 as well.
    [Theory]
    [InlineData("byte order mark")]
    [InlineData("UTF-8 byte order mark")]
    [InlineData("text")]
    [InlineData("empty")]
    public void TwoConfigurationsOfOneName(string value)
    {
        var editor = new Editor(Written());
        editor.AddOptionalContent(editor.Value(value), editor.Value(value));
        var bytes = editor.Append();

        AssertBothAnswer(
            bytes, ("ISO19005-2:6.9-2-config-name-unique", "6.9", 2), described: false, veraReports: true);
    }

    // #919: the names are compared as text, whatever encoding each is written in.
    //
    // The last row differs only in a language escape sequence (ISO 32000-1, 7.9.2.2). The clause
    // says the sequence gives the language of the text after it, and does not say whether two such
    // strings are one name. veraPDF 1.30.4 does not report 6.9-2 for this pair (measured in CI), and
    // preflight counts the sequence as part of the name, so it does not either.
    [Theory]
    [InlineData("4465736372697074696F6E", "FEFF004400650073006300720069007000740069006F006E", false, true)]
    [InlineData("4465736372697074696F6E", "EFBBBF4465736372697074696F6E", false, true)]
    [InlineData("FEFF004400650073006300720069007000740069006F006E", "EFBBBF4465736372697074696F6E", false, true)]
    // The second name is written as a hex string.
    [InlineData("4465736372697074696F6E", "FEFF004400650073006300720069007000740069006F006E", true, true)]
    [InlineData("4465736372697074696F6E", "FEFF004F0074006800650072", false, false)]
    [InlineData("4465736372697074696F6E", "EFBBBF4F74686572", false, false)]
    [InlineData("FEFF004400650073006300720069007000740069006F006E", "EFBBBF4F74686572", false, false)]
    [InlineData(
        "FEFF004400650073006300720069007000740069006F006E",
        "FEFF001B656E001B004400650073006300720069007000740069006F006E",
        false,
        false)]
    public void TwoConfigurationNamesInTwoEncodings(string first, string second, bool secondIsHex, bool same)
    {
        var editor = new Editor(Written());
        var secondBytes = Convert.FromHexString(second);
        editor.AddOptionalContent(
            new PdfLiteralString(Convert.FromHexString(first)),
            secondIsHex ? new PdfHexString(secondBytes) : new PdfLiteralString(secondBytes));

        AssertBothAnswer(editor.Append(), ("ISO19005-2:6.9-2-config-name-unique", "6.9", 2), described: !same);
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

    private static void AssertBothAnswer(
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
    private static byte[] Written(string? emptyAltOn = null, string linkContents = "A link", bool tagLink = true)
    {
        using var d = new PdfDocument { Conformance = KernelConformance.PdfUA1, Language = "en-US" };
        d.Info.Title = "Alternative descriptions";
        var page = d.AddPage();

        var image = d.RegisterImageXObject(page, BmpImageLoader.Load(OnePixelBmp()), "Im0");
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("Figure");
        canvas.SaveState().Concat(40, 0, 0, 40, 100, 600).DoXObject(image).RestoreState();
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
