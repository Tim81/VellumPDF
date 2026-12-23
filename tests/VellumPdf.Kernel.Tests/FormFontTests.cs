// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// <see cref="PdfDocument.SetFormFont"/>, and the refusal at the save of form text that a claim does
/// not allow (#671). The documents here get no font unless a test gives one.
/// </summary>
public sealed class FormFontTests
{
    private const string End = " Nothing was written, so the document can be saved after the change.";

    private static readonly byte[] Liberation = TestFormFont.Bytes;
    private static readonly byte[] DejaVu = EmbeddedFontFixtures.Load("DejaVuSans.ttf");

    private static PdfDocument Bare(PdfConformance claim)
    {
        var doc = new PdfDocument { Conformance = claim, Timestamp = Pinned, DocumentId = PinnedId, Language = "en-US" };
        doc.Info.Title = "Form font";
        return doc;
    }

    private static Scan.Parsed Saved(PdfDocument doc) => Scan.Parse(Save(doc));

    private static bool Holds(Scan.Parsed p, string key, string name) =>
        p.Objects.Any(o => o.Dict?.Name(key) == name);

    // ── The grid: field kinds, claims, save calls, with and without the font ────────────────

    private static readonly string[] Kinds =
        ["text", "checkOn", "radio", "combo", "list", "push", "space", "blankText", "noOptions", "noCaption"];

    private static bool ShowsText(string kind) => kind is "text" or "combo" or "list" or "push" or "space";

    private static bool TakesText(string kind) => kind is not ("checkOn" or "radio");

    private static PdfDocument With(string kind, PdfConformance claim, bool font)
    {
        var doc = Bare(claim);
        var page = doc.AddPage();
        switch (kind)
        {
            case "text": doc.AddTextField(page, "f", Box(700), "Hello"); break;
            case "space": doc.AddTextField(page, "f", Box(700), " "); break;
            case "blankText": doc.AddTextField(page, "f", Box(700)); break;
            case "checkOn": doc.AddCheckBox(page, "f", Box(700), true); break;
            case "radio": doc.AddRadioButtonGroup("f", [new RadioOption(page, Box(700), "A")], "A"); break;
            case "combo": doc.AddChoiceField(page, "f", Box(700), ["x", "y"], "y", combo: true); break;
            case "list": doc.AddChoiceField(page, "f", Box(700), ["x", "y"], null, combo: false); break;
            case "noOptions": doc.AddChoiceField(page, "f", Box(700), []); break;
            case "push": doc.AddPushButton(page, "f", Box(700), "Go"); break;
            case "noCaption": doc.AddPushButton(page, "f", Box(700), ""); break;
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }

        if (font)
            doc.SetFormFont(Liberation);
        return FormTagging.ForUa1(doc, ("f", kind == "radio" ? "A" : null));
    }

    public static TheoryData<PdfConformance, SaveCall, string, bool> Grid()
    {
        var data = new TheoryData<PdfConformance, SaveCall, string, bool>();
        foreach (var claim in SaveMatrix.Claims)
            foreach (var call in SaveMatrix.KernelCalls)
                foreach (var kind in Kinds)
                    foreach (var font in new[] { false, true })
                        data.Add(claim, call, kind, font);
        return data;
    }

    [Theory]
    [MemberData(nameof(Grid))]
    public Task TheSaveRefusesShownTextUnderAClaimWithoutAFormFontAndWritesTheFontWhereItIsUsed(
        PdfConformance claim, SaveCall call, string kind, bool font) =>
        SaveMatrix.RunKernel(c => With(kind, c, font), claim, call, SaveSettings.None, outcome =>
        {
            var claimed = claim != PdfConformance.None;
            if (claimed && !font && ShowsText(kind))
            {
                var refusal = Assert.IsType<InvalidOperationException>(outcome.Refusal);
                Assert.Contains("shows text, and the document claims", refusal.Message, StringComparison.Ordinal);
                Assert.Equal(0, outcome.BytesWritten);
                return;
            }

            Assert.Null(outcome.Refusal);
            var p = Scan.Parse(outcome.Bytes);
            Assert.Equal(font && TakesText(kind), Holds(p, "Subtype", "TrueType"));
            if (font && TakesText(kind))
                Assert.False(Holds(p, "BaseFont", "Helvetica"));
            // A button mark is a ZapfDingbats character only with neither a claim nor a form font.
            Assert.Equal(!claimed && !font, Holds(p, "BaseFont", "ZapfDingbats"));
        });

    // ── The font that is written ────────────────────────────────────────────────────────────

    [Fact]
    public void TheFontIsASimpleTrueTypeFontWithTheWholeProgram()
    {
        var p = Saved(With("text", PdfConformance.PdfA2b, font: true));

        var font = p.Objects.Single(o => o.Dict?.Name("Subtype") == "TrueType").Dict!;
        Assert.Equal("LiberationSans", font.Name("BaseFont"));
        Assert.Equal("WinAnsiEncoding", font.Name("Encoding"));
        Assert.Equal(32, font.Int("FirstChar"));
        Assert.Equal(255, font.Int("LastChar"));
        var widths = p.Nums(font["Widths"]);
        Assert.Equal(224, widths.Length);
        double Width(int code) => widths[code - 32];
        // Liberation Sans has Helvetica's widths. 0x80 is the euro, and 0x7F, 0x81 and 0x95 the bullet.
        Assert.Equal(278, Width(0x20));
        Assert.Equal(667, Width('A'));
        Assert.Equal(944, Width('W'));
        Assert.Equal(350, Width(0x7F));
        Assert.Equal(556, Width(0x80));
        Assert.Equal(350, Width(0x81));
        Assert.Equal(350, Width(0x95));
        Assert.Equal(278, Width(0xA0));
        Assert.Equal(333, Width(0xAD));

        var descriptor = p.Dict(font["FontDescriptor"]);
        Assert.Equal(32, descriptor.Int("Flags"));
        Assert.Equal("LiberationSans", descriptor.Name("FontName"));
        var program = p.Get(Assert.IsType<Scan.PRef>(descriptor["FontFile2"]).Number);
        Assert.Equal(Liberation.Length, program.Dict!.Int("Length1"));
        Assert.Equal(Liberation, Scan.Inflate(program.StreamData!));
    }

    [Theory]
    [MemberData(nameof(ConformanceAuditG6Tests.OracleClaimData), MemberType = typeof(ConformanceAuditG6Tests))]
    public void EveryCharacterOfWinAnsiEncodingPassesVeraPdf(PdfConformance claim)
    {
        var text = new StringBuilder();
        for (var c = 0x20; c < 0x7F; c++)
            text.Append((char)c);
        for (var c = 0xA0; c <= 0xFF; c++)
            text.Append((char)c);
        text.Append("\u20AC\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u017D" +
            "\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u017E\u0178");
        var doc = Bare(claim);
        doc.AddTextField(doc.AddPage(), "f", Box(700), text.ToString());
        doc.SetFormFont(Liberation);

        Assert.Empty(Failed(claim, Save(FormTagging.ForUa1(doc, ("f", null)))));
    }

    [Fact]
    public void ASecondCallReplacesTheFirst()
    {
        var doc = With("text", PdfConformance.PdfA2b, font: false);
        doc.SetFormFont(DejaVu);
        doc.SetFormFont(Liberation);

        var p = Saved(doc);

        Assert.Equal("LiberationSans", p.Objects.Single(o => o.Dict?.Name("Subtype") == "TrueType").Dict!.Name("BaseFont"));
    }

    [Fact]
    public void TheArrayIsCopiedAtTheCall()
    {
        var bytes = (byte[])Liberation.Clone();
        var doc = With("text", PdfConformance.PdfA2b, font: false);
        doc.SetFormFont(bytes);
        Array.Clear(bytes);

        var p = Saved(doc);

        var program = p.Objects.Single(o => o.Dict?.Has("Length1") == true);
        Assert.Equal(Liberation, Scan.Inflate(program.StreamData!));
    }

    [Fact]
    public void AnAutomaticFontSizeIsChosenWithTheFormFontsWidths()
    {
        double Size(byte[] font)
        {
            var doc = Bare(PdfConformance.None);
            doc.AddTextField(doc.AddPage(), "f", Box(700), new string('W', 20), new FormFieldOptions { FontSize = 0 });
            doc.SetFormFont(font);
            var p = Saved(doc);
            var n = NormalAppearances(p, p.Widgets().Single().Dict!)[""];
            var content = Encoding.Latin1.GetString(Scan.Inflate(n.StreamData!));
            var before = content[..content.IndexOf(" Tf", StringComparison.Ordinal)];
            return double.Parse(before[(before.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture);
        }

        // W is 944 units in 1000 in Liberation Sans and 989 in DejaVu Sans.
        Assert.Equal(944.0 / 989.0, Size(DejaVu) / Size(Liberation), 2);
    }

    // ── The call ────────────────────────────────────────────────────────────────────────────

    private static byte[] WithOs2(int fsType)
    {
        var os2 = EmbeddedFontFixtures.Table(Liberation, "OS/2");
        if (os2.Length < 96)
            Array.Resize(ref os2, 96);
        EmbeddedFontFixtures.PutI16(os2, 0, 3);
        EmbeddedFontFixtures.PutI16(os2, 8, fsType);
        return EmbeddedFontFixtures.WithTables(Liberation, new Dictionary<string, byte[]> { ["OS/2"] = os2 });
    }

    private static byte[] WithPostScriptName(string name) => EmbeddedFontFixtures.WithTables(
        Liberation, new Dictionary<string, byte[]> { ["name"] = ConformanceAuditG5Tests.PostScriptNameTable(name) });

    // A cmap with one (3,1) format 4 subtable that maps the space and A, and nothing else.
    private static byte[] SpaceAndAOnly()
    {
        int[] words =
        [
            0, 1, 3, 1, 0, 12,
            4, 40, 0, 6, 4, 1, 2,
            0x20, 0x41, 0xFFFF, 0,
            0x20, 0x41, 0xFFFF,
            3 - 0x20, 4 - 0x41, 1,
            0, 0, 0,
        ];
        var cmap = words.SelectMany(w => new[] { (byte)(w >> 8), (byte)w }).ToArray();
        return EmbeddedFontFixtures.WithTables(Liberation, new Dictionary<string, byte[]> { ["cmap"] = cmap });
    }

    [Fact]
    public void ANullArrayIsRefused()
    {
        var e = Assert.Throws<ArgumentNullException>(() => Bare(PdfConformance.None).SetFormFont(null!));
        Assert.Equal("fontData", e.ParamName);
    }

    [Fact]
    public void AFontWithCffOutlinesIsRefused()
    {
        var e = Assert.Throws<ArgumentException>(
            () => Bare(PdfConformance.None).SetFormFont(EmbeddedFontFixtures.Load("SourceSans3-ExtraLight.otf")));

        Assert.Equal("fontData", e.ParamName);
        Assert.StartsWith(
            "The form font has no TrueType outlines (a glyf and a loca table), and it is written as a simple " +
            "TrueType font. Pass a TrueType font; an OpenType font with CFF outlines cannot be used here.",
            e.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AFontWithoutAWindowsUnicodeCmapIsRefused()
    {
        var cmap = EmbeddedFontFixtures.Table(Liberation, "cmap");
        var records = (cmap[2] << 8) | cmap[3];
        for (var i = 0; i < records; i++)
        {
            var at = 4 + i * 8;
            if (cmap[at + 1] == 3 && cmap[at + 3] == 1)
                EmbeddedFontFixtures.PutI16(cmap, at, 0);
        }

        var font = EmbeddedFontFixtures.WithTables(Liberation, new Dictionary<string, byte[]> { ["cmap"] = cmap });

        var e = Assert.Throws<ArgumentException>(() => Bare(PdfConformance.None).SetFormFont(font));
        Assert.StartsWith("The form font has no Windows Unicode cmap subtable", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCallIsRefusedOnADocumentThatWasWritten()
    {
        var doc = With("blankText", PdfConformance.None, font: false);
        Save(doc);

        Assert.Throws<InvalidOperationException>(() => doc.SetFormFont(Liberation));
    }

    // ── The messages, whole, and every way out they offer ───────────────────────────────────

    private static string Refused<T>(PdfDocument doc) where T : Exception
    {
        using var ms = new MemoryStream();
        var e = Assert.Throws<T>(() => doc.Save(ms));
        Assert.Equal(0, ms.Length);
        return e.Message;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b, "text", "The text field", "PDF/A-2b", "ISO 19005-2, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfA2u, "combo", "The choice field", "PDF/A-2u", "ISO 19005-2, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfA2a, "list", "The choice field", "PDF/A-2a", "ISO 19005-2, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfUA1, "push", "The push button", "PDF/UA-1", "ISO 14289-1, 7.21.4.1")]
    public void WithoutAFormFontTheMessageSaysWhatToDo(
        PdfConformance claim, string kind, string what, string claimName, string clause)
    {
        var doc = With(kind, claim, font: false);

        Assert.Equal(
            $"{what} 'f' shows text, and the document claims {claimName}. Its appearance would use Helvetica, which " +
            $"is not embedded ({clause}). Call PdfDocument.SetFormFont with a TrueType font that may be embedded, " +
            "or set Conformance to None. A field with nothing to show needs no font, but no member changes what a " +
            "field already added shows, so that takes a new document." + End,
            Refused<InvalidOperationException>(doc));

        doc.SetFormFont(Liberation);
        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void WithoutAFormFontTheClaimCanBeRemoved()
    {
        var doc = With("text", PdfConformance.PdfA2b, font: false);
        Refused<InvalidOperationException>(doc);

        doc.Conformance = PdfConformance.None;

        Assert.NotEmpty(Save(doc));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b, 0x0002, "0x0002", "PDF/A-2b", "ISO 19005-2, 6.2.11.4.1")]
    [InlineData(PdfConformance.PdfUA1, 0x0200, "0x0200", "PDF/UA-1", "ISO 14289-1, 7.21.4.1")]
    public void AFontThatMayNotBeEmbeddedIsRefusedUnderAClaim(
        PdfConformance claim, int fsType, string written, string claimName, string clause)
    {
        var doc = With("text", claim, font: false);
        doc.SetFormFont(WithOs2(fsType));

        Assert.Equal(
            $"The form font 'LiberationSans' may not be embedded: its OS/2 fsType, {written}, says Restricted " +
            $"License embedding or bitmaps only. The document claims {claimName}, and {clause} allows only a font " +
            "program that may legally be embedded. Call PdfDocument.SetFormFont with another font, which replaces " +
            "this one, or set Conformance to None." + End,
            Refused<InvalidOperationException>(doc));

        doc.SetFormFont(Liberation);
        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void AFontThatMayNotBeEmbeddedIsWrittenWithoutAClaim()
    {
        var doc = With("text", PdfConformance.None, font: false);
        doc.SetFormFont(WithOs2(0x0002));

        Assert.True(Holds(Saved(doc), "Subtype", "TrueType"));
    }

    [Fact]
    public void ANameThatPdfACannotHoldIsRefusedUnderPdfAAlone()
    {
        var font = WithPostScriptName(new string('A', 128));
        var doc = With("text", PdfConformance.PdfA2b, font: false);
        doc.SetFormFont(font);

        var message = Refused<ArgumentException>(doc);
        Assert.StartsWith(
            $"The PostScript name '{new string('A', 40)}", message, StringComparison.Ordinal);
        Assert.Contains("Call PdfDocument.SetFormFont with a font whose name", message, StringComparison.Ordinal);
        doc.SetFormFont(Liberation);
        Assert.NotEmpty(Save(doc));

        var ua = With("text", PdfConformance.PdfUA1, font: false);
        ua.SetFormFont(font);
        Assert.NotEmpty(Save(ua));
    }

    [Theory]
    [InlineData(PdfConformance.None, "The appearance would not show the value.")]
    [InlineData(PdfConformance.PdfA2b, "The document claims PDF/A-2b, and ISO 19005-2, 6.2.11.8 forbids a reference to the .notdef glyph.")]
    [InlineData(PdfConformance.PdfUA1, "The document claims PDF/UA-1, and ISO 14289-1, 7.21.8 forbids a reference to the .notdef glyph.")]
    public void ACharacterTheFontLacksIsRefused(PdfConformance claim, string why)
    {
        var doc = Bare(claim);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A B");
        doc.SetFormFont(SpaceAndAOnly());
        FormTagging.ForUa1(doc, ("f", null));

        var message = Refused<ArgumentException>(doc);

        Assert.StartsWith(
            "The text field 'f' shows U+0042, and the form font 'LiberationSans' has no glyph for it. " + why +
            " Call PdfDocument.SetFormFont with a font that has the character, which replaces this one. No member " +
            "changes what a field already added shows, so another text takes a new document." + End,
            message,
            StringComparison.Ordinal);

        doc.SetFormFont(Liberation);
        Assert.NotEmpty(Save(doc));
    }
}
