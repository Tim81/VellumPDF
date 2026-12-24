// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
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
        },
        builderRefusal: claim != PdfConformance.None && !font && ShowsText(kind) ? typeof(InvalidOperationException) : null);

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
        // The widths the file's own cmap and hmtx give. 0x80 is the euro, 0x7F, 0x81 and 0x95 are the bullet,
        // and the no-break space and the soft hyphen take the space and the hyphen.
        var file = new FontFile(Liberation);
        foreach (var (code, character) in new (int, int)[]
        {
            (0x20, ' '), ('A', 'A'), ('W', 'W'), (0x7F, 0x2022), (0x80, 0x20AC), (0x81, 0x2022), (0x95, 0x2022),
            (0xA0, ' '), (0xAD, '-'), (0xE9, 0xE9),
        })
        {
            Assert.Equal(file.Width(character), Width(code));
        }

        // Two widths that differ, so that the table is not one value repeated.
        Assert.NotEqual(Width(' '), Width('W'));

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

        var bytes = Save(FormTagging.ForUa1(doc, ("f", null)));

        // Every character is in the appearance: 95 printable ASCII, 96 from U+00A0 and 27 of the range 0x80 to 0x9F.
        var p = Scan.Parse(bytes);
        var stream = NormalAppearances(p, p.Widgets().Single().Dict!).Single().Value;
        Assert.Equal(218, Assert.Single(ShownStrings(stream)).Length);
        Assert.Empty(Failed(claim, bytes));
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

        // The size that fits a line of W goes down as W gets wider.
        var expected = (double)new FontFile(Liberation).Width('W') / new FontFile(DejaVu).Width('W');
        Assert.NotEqual(1.0, expected, 2);
        Assert.Equal(expected, Size(DejaVu) / Size(Liberation), 2);
    }

    // Reads widths from a font file with code of its own: the table directory, head, hhea, hmtx and the (3,1)
    // format 4 cmap subtable (OpenType specification).
    private sealed class FontFile(byte[] data)
    {
        private int U16(int at) => (data[at] << 8) | data[at + 1];

        private int U32(int at) => (U16(at) << 16) | U16(at + 2);

        private int Table(string tag)
        {
            for (var i = 0; i < U16(4); i++)
            {
                var record = 12 + i * 16;
                if (Encoding.ASCII.GetString(data, record, 4) == tag)
                    return U32(record + 8);
            }

            throw new InvalidOperationException("No table " + tag);
        }

        private int Glyph(int character)
        {
            var cmap = Table("cmap");
            for (var i = 0; i < U16(cmap + 2); i++)
            {
                var record = cmap + 4 + i * 8;
                if (U16(record) != 3 || U16(record + 2) != 1)
                    continue;
                var sub = cmap + U32(record + 4);
                var segments = U16(sub + 6);
                var ends = sub + 14;
                var starts = ends + segments + 2;
                var deltas = starts + segments;
                var offsets = deltas + segments;
                for (var s = 0; s < segments; s += 2)
                {
                    if (character > U16(ends + s))
                        continue;
                    var start = U16(starts + s);
                    Assert.True(character >= start, "The font has no glyph for the character.");
                    var offset = U16(offsets + s);
                    var glyph = offset == 0 ? character : U16(offsets + s + offset + 2 * (character - start));
                    return (glyph + U16(deltas + s)) & 0xFFFF;
                }
            }

            throw new InvalidOperationException("No glyph.");
        }

        /// <summary>The advance of a character's glyph in thousandths of the em.</summary>
        internal int Width(int character)
        {
            var glyph = Math.Min(Glyph(character), U16(Table("hhea") + 34) - 1);
            var advance = U16(Table("hmtx") + glyph * 4);
            return (int)Math.Round(advance * 1000.0 / U16(Table("head") + 18));
        }
    }

    // ── The call ────────────────────────────────────────────────────────────────────────────

    private static byte[] WithOs2(int fsType, int version = 3)
    {
        var os2 = EmbeddedFontFixtures.Table(Liberation, "OS/2");
        if (os2.Length < 96)
            Array.Resize(ref os2, 96);
        EmbeddedFontFixtures.PutI16(os2, 0, version);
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
            "field already added shows, so that needs a new document." + End,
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

    [Fact]
    public void AnUntaggedFieldWithoutAFormFontIsToldOfBothRefusals()
    {
        var doc = Bare(PdfConformance.PdfUA1);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "Hello", new FormFieldOptions { Description = "Name" });

        var untagged = Refused<InvalidOperationException>(doc);
        Assert.EndsWith(
            ", or set Conformance to None. Nothing was written. With the claim kept, the next save also refuses the " +
            "text of the form until PdfDocument.SetFormFont gives it a usable font.",
            untagged,
            StringComparison.Ordinal);

        var form = new PdfStructElem("Form");
        form.AddFormFieldReference("f");
        doc.RegisterStructElem(form);
        Assert.Contains("shows text", Refused<InvalidOperationException>(doc), StringComparison.Ordinal);

        doc.SetFormFont(Liberation);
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
            "changes what a field already added shows, so another text needs a new document. Nothing was written, so " +
            "the document can be changed and saved again.",
            message,
            StringComparison.Ordinal);

        doc.SetFormFont(Liberation);
        Assert.NotEmpty(Save(doc));
    }

    // ── A font that is damaged where a shown glyph is ───────────────────────────────────────

    // One (3,1) format 4 subtable with a segment per character, in ascending order.
    private static byte[] Cmap(byte[] font, params (int Character, int Glyph)[] map)
    {
        var n = map.Length + 1;
        var words = new List<int> { 0, 1, 3, 1, 0, 12, 4, 16 + 8 * n, 0, 2 * n, 0, 0, 0 };
        words.AddRange(map.Select(m => m.Character));
        words.AddRange([0xFFFF, 0]);
        words.AddRange(map.Select(m => m.Character));
        words.Add(0xFFFF);
        words.AddRange(map.Select(m => m.Glyph - m.Character));
        words.Add(1);
        words.AddRange(Enumerable.Repeat(0, n));
        var cmap = words.SelectMany(w => new[] { (byte)(w >> 8), (byte)w }).ToArray();
        return EmbeddedFontFixtures.WithTables(font, new Dictionary<string, byte[]> { ["cmap"] = cmap });
    }

    private static byte[] Changed(string tag, Func<byte[], byte[]> change) => EmbeddedFontFixtures.WithTables(
        Liberation,
        new Dictionary<string, byte[]> { [tag] = change(EmbeddedFontFixtures.Table(Liberation, tag)) });

    [Fact]
    public void ACharacterWhoseGlyphIdIsPastTheGlyphCountHasNoGlyph()
    {
        var maxp = EmbeddedFontFixtures.Table(Liberation, "maxp");
        var glyphs = (maxp[4] << 8) | maxp[5];
        var doc = Bare(PdfConformance.PdfA2b);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A");
        doc.SetFormFont(Cmap(Liberation, ('A', glyphs)));

        Assert.StartsWith(
            "The text field 'f' shows U+0041, and the form font 'LiberationSans' has no glyph for it.",
            Refused<ArgumentException>(doc),
            StringComparison.Ordinal);
    }

    // The second loca entry becomes the last one, so that the range of glyph 1 ends before it starts.
    private static byte[] LocaBackwards() => Changed("loca", loca =>
    {
        var head = EmbeddedFontFixtures.Table(Liberation, "head");
        var width = head[51] == 0 ? 2 : 4;
        loca.AsSpan(loca.Length - width).CopyTo(loca.AsSpan(width));
        return loca;
    });

    [Theory]
    [InlineData("backwards")]
    [InlineData("outside glyf")]
    [InlineData("loca too short")]
    public void AFontWithADamagedLocaIsRefusedAtTheCall(string damage)
    {
        var font = damage switch
        {
            "backwards" => LocaBackwards(),
            "outside glyf" => Changed("glyf", glyf => glyf[..(glyf.Length / 2)]),
            _ => Changed("loca", loca => loca[..(loca.Length / 2)]),
        };

        var e = Assert.Throws<InvalidDataException>(() => Bare(PdfConformance.None).SetFormFont(font));

        var cause = Assert.IsType<InvalidDataException>(e.InnerException).Message;
        Assert.Equal(
            $"The form font is damaged: {cause} It is embedded whole, so the file could refer to glyphs that it does " +
            "not define, which a PDF/UA-1 or PDF/A claim does not allow (ISO 14289-1, 7.21.4.1; ISO 19005-2, " +
            "6.2.11.4.1). Pass an undamaged font. The form font set before, if any, stays in place.",
            e.Message);
    }

    // ── Set Conformance to None, as a message offers, works on the refused document ─────────

    // The font may not be embedded, or has a name PDF/A cannot hold, and it has no B either.
    private static byte[] NoB(byte[] font) => Cmap(font, (0x20, 3), (0x41, 36));

    [Theory]
    [InlineData("fsType")]
    [InlineData("name")]
    public void AMissingGlyphIsReportedBeforeTheFontsOtherFaults(string fault)
    {
        var bad = fault == "fsType" ? WithOs2(0x0002) : WithPostScriptName(new string('A', 128));
        var doc = Bare(PdfConformance.PdfA2b);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A B");
        doc.SetFormFont(NoB(bad));

        Assert.Contains("has no glyph for it", Refused<ArgumentException>(doc), StringComparison.Ordinal);

        // With the glyphs there, the message about the other fault offers None, and None saves.
        doc.SetFormFont(bad);
        using (var ms = new MemoryStream())
        {
            var e = Record.Exception(() => doc.Save(ms));
            Assert.Contains("set Conformance to None", e!.Message, StringComparison.Ordinal);
            Assert.Equal(0, ms.Length);
        }

        doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void AnUntaggedFieldWithAMissingGlyphIsToldOfTheGlyphFirst()
    {
        var doc = Bare(PdfConformance.PdfUA1);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A B", new FormFieldOptions { Description = "Name" });
        doc.SetFormFont(NoB(Liberation));

        Assert.Contains("has no glyph for it", Refused<ArgumentException>(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUntaggedFieldWithAFontThatMayNotBeEmbeddedSavesWithoutTheClaim()
    {
        var doc = Bare(PdfConformance.PdfUA1);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "Hello", new FormFieldOptions { Description = "Name" });
        doc.SetFormFont(WithOs2(0x0002));

        Assert.Contains("set Conformance to None", Refused<InvalidOperationException>(doc), StringComparison.Ordinal);

        doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(Save(doc));
    }

    // A field that cannot be written at all keeps its own exception, whatever is wrong with the form font.
    [Theory]
    [InlineData("fsType")]
    [InlineData("name")]
    [InlineData("glyph")]
    public void AFieldThatCannotBeWrittenIsReportedBeforeTheFormFont(string fault)
    {
        var font = fault switch
        {
            "fsType" => WithOs2(0x0002),
            "name" => WithPostScriptName(new string('A', 128)),
            _ => NoB(Liberation),
        };
        var doc = Bare(PdfConformance.PdfA2b);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "AB", new FormFieldOptions { FontSize = double.NaN });
        doc.SetFormFont(font);
        using var ms = new MemoryStream();

        var refusal = Record.Exception(() => doc.Save(ms));

        Assert.Contains("NaN", refusal!.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
    }

    // ── A field on a page of another document ───────────────────────────────────────────────

    private static PdfDocument OnAnotherDocumentsPage(PdfDocument other, PdfConformance claim, byte[]? font)
    {
        var doc = Bare(claim);
        doc.AddPage();
        doc.AddTextField(other.AddPage(), "f", Box(700), "Hello");
        if (font is not null)
            doc.SetFormFont(font);
        return doc;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AFieldOnAPageOfAnotherDocumentNeedsNoFormFont(PdfConformance claim)
    {
        using var other = new PdfDocument();

        Assert.NotEmpty(Save(OnAnotherDocumentsPage(other, claim, font: null)));
    }

    // The font is written for that field too, so it is held to the claim.
    [Theory]
    [InlineData(PdfConformance.PdfA2b, "fsType", "may not be embedded")]
    [InlineData(PdfConformance.PdfUA1, "fsType", "may not be embedded")]
    [InlineData(PdfConformance.PdfA2b, "name", "The PostScript name")]
    public void AFormFontForAFieldOnAPageOfAnotherDocumentIsHeldToTheClaim(PdfConformance claim, string fault, string says)
    {
        using var other = new PdfDocument();
        var font = fault == "fsType" ? WithOs2(0x0002) : WithPostScriptName(new string('A', 128));
        var doc = OnAnotherDocumentsPage(other, claim, font);
        using var ms = new MemoryStream();

        var refusal = Record.Exception(() => doc.Save(ms));

        Assert.Contains(says, refusal!.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
        doc.SetFormFont(Liberation);
        Assert.NotEmpty(Save(doc));
    }

    // Off the page and with no area, a field is still one of this file's and is refused.
    [Theory]
    [InlineData(900.0, 920.0)]
    [InlineData(700.0, 700.0)]
    public void AFieldThatNoPageShowsStillNeedsTheFormFont(double bottom, double top)
    {
        var doc = Bare(PdfConformance.PdfA2b);
        doc.AddTextField(doc.AddPage(), "f", new PdfRectangle(72, bottom, 272, top), "Hello");

        Refused<InvalidOperationException>(doc);
    }

    // ── A character outside WinAnsiEncoding ─────────────────────────────────────────────────

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    public void WithAFormFontACharacterOutsideWinAnsiIsRefusedBeforeAnythingIsWritten(PdfConformance claim)
    {
        var doc = Bare(claim);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A\u0416");
        doc.SetFormFont(Liberation);

        var message = Refused<ArgumentException>(doc);

        Assert.StartsWith("Character U+0416", message, StringComparison.Ordinal);
        // The document was not written, so the next save gives the same refusal.
        Assert.Equal(message, Refused<ArgumentException>(doc));
        using var ms = new MemoryStream();
        Assert.Equal("value", Assert.Throws<ArgumentException>(() => doc.Save(ms)).ParamName);
    }

    // The write finds it, while it builds the objects and before it writes the header.
    [Fact]
    public void WithoutAFormFontAndAClaimACharacterOutsideWinAnsiIsRefusedByTheWrite()
    {
        var doc = Bare(PdfConformance.None);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A\u0416");
        using var ms = new MemoryStream();

        Assert.Throws<ArgumentException>(() => doc.Save(ms));
        Assert.Equal(0, ms.Length);
    }

    // ── The character a glyph is looked up for ──────────────────────────────────────────────

    [Theory]
    [InlineData("A\u00A0", "U+00A0", "U+0020")]
    [InlineData("A\u00AD", "U+00AD", "U+002D")]
    [InlineData("A\t", "U+0009", "U+0020")]
    public void TheMessageNamesTheCharacterTheFontLacksAndTheOneThatAskedForIt(string value, string written, string lacked)
    {
        var doc = Bare(PdfConformance.None);
        doc.AddTextField(doc.AddPage(), "f", Box(700), value);
        doc.SetFormFont(Cmap(Liberation, ('A', 36)));

        Assert.StartsWith(
            $"The text field 'f' shows {written}, which is drawn with the glyph of {lacked}, and the form font " +
            "'LiberationSans' has no glyph for that. The appearance would not show the value. Call " +
            $"PdfDocument.SetFormFont with a font that has {lacked}, which replaces this one.",
            Refused<ArgumentException>(doc),
            StringComparison.Ordinal);
    }

    // Annex D.2 gives code 0xA0 the space and 0xAD the hyphen, so no glyph of their own is needed.
    [Fact]
    public void ANoBreakSpaceAndASoftHyphenTakeTheGlyphsOfTheSpaceAndTheHyphen()
    {
        var doc = Bare(PdfConformance.None);
        doc.AddTextField(doc.AddPage(), "f", Box(700), "A\u00A0A\u00ADA");
        doc.SetFormFont(Cmap(Liberation, (0x20, 3), (0x2D, 16), (0x41, 36)));

        Assert.NotEmpty(Save(doc));
    }

    // ── What the XML documentation says of the call and of the refusals ─────────────────────

    [Fact]
    public void ARefusalAtTheSaveHasTheDocumentedParamName()
    {
        var glyph = Bare(PdfConformance.None);
        glyph.AddTextField(glyph.AddPage(), "f", Box(700), "B");
        glyph.SetFormFont(NoB(Liberation));
        using var ms = new MemoryStream();
        Assert.Equal("value", Assert.Throws<ArgumentException>(() => glyph.Save(ms)).ParamName);

        var name = With("text", PdfConformance.PdfA2b, font: false);
        name.SetFormFont(WithPostScriptName(new string('A', 128)));
        Assert.Equal("fontData", Assert.Throws<ArgumentException>(() => name.Save(ms)).ParamName);
    }

    [Fact]
    public void AFontWithNoUnitsPerEmOrANullInItsNameIsRefusedAtTheCall()
    {
        var units = EmbeddedFontFixtures.WithHead(Liberation, head => EmbeddedFontFixtures.PutI16(head, 18, 0));

        foreach (var font in new[] { units, WithPostScriptName("A\0B") })
            Assert.Equal("fontData", Assert.Throws<ArgumentException>(() => Bare(PdfConformance.None).SetFormFont(font)).ParamName);
    }

    [Fact]
    public void ARefusedCallKeepsTheFirstFont()
    {
        var doc = With("text", PdfConformance.PdfA2b, font: true);

        Assert.Throws<InvalidDataException>(() => doc.SetFormFont([]));

        Assert.True(Holds(Saved(doc), "BaseFont", "LiberationSans"));
    }

    [Fact]
    public void TheCallIsRefusedOnADisposedDocument()
    {
        var doc = Bare(PdfConformance.None);
        doc.Dispose();

        Assert.Throws<ObjectDisposedException>(() => doc.SetFormFont(Liberation));
    }

    [Fact]
    public void AClaimSetAfterTheFontIsHeldToIt()
    {
        var doc = With("text", PdfConformance.None, font: false);
        doc.SetFormFont(WithOs2(0x0002));
        doc.Conformance = PdfConformance.PdfA2b;

        Assert.Contains("may not be embedded", Refused<InvalidOperationException>(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void AFixedPitchItalicFontHasItsFlags()
    {
        var doc = With("text", PdfConformance.PdfA2b, font: false);
        doc.SetFormFont(Standard14Substitutes.GetFontProgram(Standard14.CourierOblique));

        var descriptor = Saved(doc).Objects.Single(o => o.Dict?.Name("Type") == "FontDescriptor").Dict!;

        Assert.Equal(97, descriptor.Int("Flags"));
    }

    // Bit 9 is assigned from version 2 of the table, and bit 8 forbids subsetting, which is not done here.
    [Theory]
    [InlineData(1, 0x0200)]
    [InlineData(3, 0x0100)]
    [InlineData(3, 0x0004)]
    [InlineData(3, 0x0008)]
    public void AnFsTypeThatAllowsEmbeddingSaves(int version, int fsType)
    {
        var doc = With("text", PdfConformance.PdfA2b, font: false);
        doc.SetFormFont(WithOs2(fsType, version));

        Assert.True(Holds(Saved(doc), "BaseFont", "LiberationSans"));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ARefusedDocumentSavesAfterSetFormFontAsANewOneDoes(PdfConformance claim)
    {
        var refused = With("text", claim, font: false);
        Refused<InvalidOperationException>(refused);
        refused.SetFormFont(Liberation);

        Assert.Equal(Save(With("text", claim, font: true)), Save(refused));
    }

    // A font is selected in a blank field with neither a claim nor a form font only.
    [Theory]
    [InlineData(PdfConformance.None, false, 1)]
    [InlineData(PdfConformance.None, true, 0)]
    [InlineData(PdfConformance.PdfA2b, false, 0)]
    [InlineData(PdfConformance.PdfA2b, true, 0)]
    [InlineData(PdfConformance.PdfUA1, false, 0)]
    public void AnEmptyAppearanceSelectsAFontWithNeitherAClaimNorAFormFont(PdfConformance claim, bool font, int selected)
    {
        var doc = Bare(claim);
        var page = doc.AddPage();
        doc.AddTextField(page, "text", Box(700));
        doc.AddChoiceField(page, "choice", Box(660), []);
        doc.AddPushButton(page, "push", Box(620), "");
        if (font)
            doc.SetFormFont(Liberation);
        var p = Saved(FormTagging.ForUa1(doc, ("text", null), ("choice", null), ("push", null)));

        Assert.All(p.Widgets(), w => Assert.Equal(selected, FontsSelected(NormalAppearances(p, w.Dict!).Single().Value).Count));
    }
}
