// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

public sealed partial class ConformanceAuditG6Tests
{
    // The bytes a text string has to be written as, for each input, from ISO 32000-2 7.9.2.2.1 and Annex D.3 read by
    // hand: PDFDocEncoding where its byte and the character agree with Latin-1, else FE FF and UTF-16BE. These are
    // known answers, not the writer's own encoder run again.
    private static readonly (string Label, string Input, string Hex)[] TextStringCases =
    [
        ("ascii", "Name 1", "4E616D652031"),
        ("latin-1", "café", "636166E9"),
        ("cyrillic", "тест", "FEFF0442043504410442"),
        ("astral pair", "\U0001F600", "FEFFD83DDE00"),
        ("starts with the UTF-16 mark bytes", "þÿab", "FEFF00FE00FF00610062"),
        ("starts with the UTF-8 mark bytes", "ï»¿a", "FEFF00EF00BB00BF0061"),
        ("C1 control U+0080, a bullet in PDFDocEncoding", "\u0080", "FEFF0080"),
        ("soft hyphen, undefined in PDFDocEncoding", "­", "FEFF00AD"),
        ("euro sign", "€", "FEFF20AC"),
        ("U+0018, a breve in PDFDocEncoding", "x\u0018y", "FEFF007800180079"),
        ("DEL, undefined in PDFDocEncoding", "\u007F", "FEFF007F"),
        ("lone high surrogate", "a\uD800b", "FEFF0061FFFD0062"),
        ("lone low surrogate", "a\uDC00b", "FEFF0061FFFD0062"),
    ];

    // ── ISO 32000-1 7.9.2, ISO 32000-2 7.9.2.2 (#646): text strings ──────────────────────────

    [Fact]
    public void Iso32000_1_7_9_2_2_FieldNamesAreTextStringsInPdfDocEncodingOrUtf16Be()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var y = 760.0;
        foreach (var (_, input, _) in TextStringCases)
        {
            doc.AddCheckBox(page, input, new PdfRectangle(10, y, 30, y + 10));
            y -= 14;
        }

        var p = Scan.Parse(Save(doc));

        // The construct: one /T per case, in the order added.
        var written = p.RootFields().Select(f => Assert.IsType<Scan.PStr>(f.Dict!["T"])).ToList();
        Assert.Equal(TextStringCases.Length, written.Count);

        for (var i = 0; i < written.Count; i++)
            Assert.True(TextStringCases[i].Hex == Convert.ToHexString(written[i].Bytes), $"{TextStringCases[i].Label}: {Convert.ToHexString(written[i].Bytes)}");
    }

    [Fact]
    public void Iso32000_1_7_9_2_2_ChoiceOptionsAndButtonCaptionsAreTextStrings()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var options = TextStringCases.Select(c => c.Input).ToList();
        // The selected option is the first, "Name 1", which the appearance font can draw.
        doc.AddChoiceField(page, "c", Box(700), options, options[0]);
        // Captions the appearance font can draw: Latin-1, the bullet U+0080 of the C1 block, the soft hyphen and the euro.
        string[] drawable = ["café", "þÿab", "\u0080", "­", "€"];
        var y = 660.0;
        foreach (var caption in drawable)
        {
            doc.AddPushButton(page, "b" + y, Box(y), caption);
            y -= 40;
        }

        var p = Scan.Parse(Save(doc));
        var opt = p.Arr(p.FieldNamed("c").Dict!["Opt"]).Cast<Scan.PStr>().ToList();

        // The construct: every case is an option and every caption an MK /CA.
        Assert.Equal(TextStringCases.Length, opt.Count);
        for (var i = 0; i < opt.Count; i++)
            Assert.True(TextStringCases[i].Hex == Convert.ToHexString(opt[i].Bytes), $"option {TextStringCases[i].Label}");

        var expected = new Dictionary<string, string>
        {
            ["café"] = "636166E9",
            ["þÿab"] = "FEFF00FE00FF00610062",
            ["\u0080"] = "FEFF0080",
            ["­"] = "FEFF00AD",
            ["€"] = "FEFF20AC",
        };
        var captions = p.Widgets().Where(w => w.Dict!["MK"] is Scan.PDict mk && mk["CA"] is Scan.PStr && w.Dict.Has("T") && Decode((Scan.PStr)w.Dict["T"]!).StartsWith('b'))
            .Select(w => Assert.IsType<Scan.PStr>(p.Dict(w.Dict!["MK"])["CA"])).ToList();
        Assert.Equal(drawable.Length, captions.Count);
        for (var i = 0; i < drawable.Length; i++)
            Assert.Equal(expected[drawable[i]], Convert.ToHexString(captions[i].Bytes));
    }

    [Fact]
    public void Iso32000_1_7_9_2_2_ATextFieldValueIsATextStringAndTheAppearanceFontDrawsTheSameCharacters()
    {
        // Values the appearance font can draw, and the bytes /V needs for each.
        (string Input, string Hex)[] cases =
        [
            ("Hello", "48656C6C6F"),
            ("café ÿ", "636166E920FF"),
            ("€ 5", "FEFF20AC00200035"),
            ("þÿab", "FEFF00FE00FF00610062"),
            ("•—", "FEFF20222014"),
        ];
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        for (var i = 0; i < cases.Length; i++)
            doc.AddTextField(page, "t" + i, Box(760 - 30 * i), cases[i].Input);
        var p = Scan.Parse(Save(doc));

        for (var i = 0; i < cases.Length; i++)
        {
            var v = Assert.IsType<Scan.PStr>(p.FieldNamed("t" + i).Dict!["V"]);
            Assert.Equal(cases[i].Hex, Convert.ToHexString(v.Bytes));
            // Read back as a text string, /V is the value the caller passed.
            Assert.Equal(cases[i].Input, Decode(v));
        }
    }

    [Fact]
    public void Iso32000_1_7_9_2_2_ALoneSurrogateInANameIsWrittenAsTheReplacementCharacterAndInAValueIsRefused()
    {
        // #641's ruling: a lone surrogate is not a character, and a name or option holding one is written with U+FFFD.
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.AddCheckBox(page, "a\uD800b", Box(700));
        doc.AddChoiceField(page, "c", Box(660), ["ok", "x\uDC00y"], "ok");
        var p = Scan.Parse(Save(doc));

        Assert.Equal("FEFF0061FFFD0062", Convert.ToHexString(Assert.IsType<Scan.PStr>(p.RootFields()[0].Dict!["T"]).Bytes));
        var opt = p.Arr(p.FieldNamed("c").Dict!["Opt"]).Cast<Scan.PStr>().ToList();
        Assert.Equal("FEFF0078FFFD0079", Convert.ToHexString(opt[1].Bytes));
        // Both are well-formed UTF-16BE: a strict decoder reads them back without a fallback.
        var strict = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
        Assert.Equal("a�b", strict.GetString(Assert.IsType<Scan.PStr>(p.RootFields()[0].Dict!["T"]).Bytes, 2, 6));

        // A value is drawn by Helvetica, which cannot show a lone surrogate, so the save refuses it (the #648 row).
        var refused = NewDocument(PdfConformance.None);
        refused.AddTextField(refused.AddPage(), "t", Box(700), "a\uD800b");
        Assert.Throws<ArgumentException>(() => refused.Save(new MemoryStream()));
    }

    [Fact]
    public void Iso32000_1_7_9_2_2_PinsTodayTheEscapeCharacterIsWrittenAsItStands()
    {
        // 7.9.2.2.2: U+001B opens a language escape sequence, ESC code ESC. The writer does not refuse or escape it.
        var doc = NewDocument(PdfConformance.None);
        doc.AddCheckBox(doc.AddPage(), "x\u001By", Box(700));
        var p = Scan.Parse(Save(doc));

        Assert.Equal("FEFF0078001B0079", Convert.ToHexString(Assert.IsType<Scan.PStr>(p.RootFields().Single().Dict!["T"]).Bytes));
    }

    [Fact]
    public void Iso32000_1_7_9_2_2_PinsTodayAControlCodePDFDocEncodingLeavesUndefinedIsWrittenAsOneByte()
    {
        // Table D.3 marks the codes 0x00 to 0x08, 0x0B, 0x0C and 0x0E to 0x17 as undefined; U+0001 is written as byte 01.
        var doc = NewDocument(PdfConformance.None);
        doc.AddCheckBox(doc.AddPage(), "a\u0001b", Box(700));
        var p = Scan.Parse(Save(doc));

        Assert.Equal("610162", Convert.ToHexString(Assert.IsType<Scan.PStr>(p.RootFields().Single().Dict!["T"]).Bytes));
    }

    [Fact(Skip = "Gap G6-07: a text string with one of the control codes PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B, U+000C, U+000E to U+0017) is written as one byte (ISO 32000-1, 7.9.2.2: a text string is encoded in PDFDocEncoding or UTF-16BE; Annex D.3 marks those codes undefined).")]
    public void Iso32000_1_7_9_2_2_ATextStringHoldsNoCodePDFDocEncodingLeavesUndefined()
    {
        var undefined = new HashSet<byte>(Enumerable.Range(0, 9).Concat([0x0B, 0x0C]).Concat(Enumerable.Range(0x0E, 10)).Concat([0x7F, 0x9F, 0xAD]).Select(i => (byte)i));
        foreach (var c in new[] { '\u0000', '\u0001', '\u0008', '\u000B', '\u000C', '\u000E', '\u0017' })
        {
            var doc = NewDocument(PdfConformance.None);
            doc.AddCheckBox(doc.AddPage(), "a" + c + "b", Box(700));
            var bytes = Assert.IsType<Scan.PStr>(Scan.Parse(Save(doc)).RootFields().Single().Dict!["T"]).Bytes;
            var utf16 = bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF;
            Assert.True(utf16 || !bytes.Any(undefined.Contains), $"U+{(int)c:X4} was written as a PDFDocEncoding byte the table leaves undefined");
        }
    }

    // ── ISO 32000-1 7.3.3 (#639, #646): numbers ─────────────────────────────────────────────

    [Fact]
    public void Iso32000_1_7_3_3_ANumberOutsideInt32IsARealWithADecimalPointAndNoExponentInTheFormFile()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        doc.AddTextField(page, "big", new PdfRectangle(0, 0, 3e9, 3e9), "v", new FormFieldOptions { FontSize = 3e9 });
        var p = Scan.Parse(Save(doc));
        var w = p.Widgets().Single();

        // The construct: the Rect and BBox hold the 3e9 extent, and the DA the 3e9 size.
        Assert.Equal("3000000000.0", Assert.IsType<Scan.PNum>(((List<object?>)w.Dict!["Rect"]!)[2]).Raw);
        var stream = NormalAppearances(p, w.Dict).Single().Value;
        Assert.Equal("3000000000.0", Assert.IsType<Scan.PNum>(((List<object?>)stream.Dict!["BBox"]!)[2]).Raw);
        Assert.Equal("/Helv 3000000000.0 Tf 0 g", Encoding.Latin1.GetString(Assert.IsType<Scan.PStr>(w.Dict["DA"]).Bytes));

        // 7.3.3: a number is digits with an optional point and no exponent; 19005-2 6.1.13: an integer is at most
        // 2147483647 in magnitude, so a larger whole value has to be a real.
        var tokens = Content(stream).OfType<Scan.PNum>().ToList();
        Assert.All(tokens, t => Assert.False(t.Raw.Contains('E', StringComparison.OrdinalIgnoreCase)));
        Assert.All(tokens.Where(t => !t.IsReal), t => Assert.InRange(long.Parse(t.Raw, CultureInfo.InvariantCulture), -2147483648L, 2147483647L));
        Assert.Contains(tokens, t => t.Raw == "3000000000.0");
        Assert.DoesNotContain(p.Tokens, t => t.Kind == 'I' && Math.Abs(long.Parse(t.Raw, CultureInfo.InvariantCulture)) > 2147483647L);

        // veraPDF 2b reports no 6.1.13 rule for the file (it does report the font: the #671 row).
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, Save(NewBig())), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    private static string OnStateKey(Scan.Parsed p, Scan.Obj widget) =>
        p.Dict(p.Dict(widget.Dict!["AP"])["N"]).Entries.Select(e => e.Key).Single(k => k != "Off");

    private static PdfDocument NewBig()
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.AddTextField(doc.AddPage(), "big", new PdfRectangle(0, 0, 3e9, 3e9), "v", new FormFieldOptions { FontSize = 3e9 });
        return doc;
    }

    [Fact]
    public void Iso32000_1_7_3_3_AFontSizeIsWrittenAsADecimalWithAtMostThreePlacesWhateverTheCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var doc = NewDocument(PdfConformance.None);
            doc.AddTextField(doc.AddPage(), "t", Box(700), "v", new FormFieldOptions { FontSize = 12.3456789 });
            var p = Scan.Parse(Save(doc));
            var w = p.Widgets().Single();
            Assert.Equal("/Helv 12.346 Tf 0 g", Encoding.Latin1.GetString(Assert.IsType<Scan.PStr>(w.Dict!["DA"]).Bytes));
            Assert.Equal(12.346, FontsSelected(NormalAppearances(p, w.Dict).Single().Value).Single().Size);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Iso32000_1_7_3_3_ANonFiniteFontSizeHasNoPdfNumberAndIsRefusedAtSave(double size)
    {
        var doc = NewDocument(PdfConformance.None);
        doc.AddTextField(doc.AddPage(), "t", Box(700), "v", new FormFieldOptions { FontSize = size });

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));
        Assert.Contains("font size", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Iso19005_2_6_1_13_PinsTodayAFontSizeAbove3p403e38AndAValueOver32767BytesAreWritten()
    {
        var size = NewDocument(PdfConformance.PdfA2b);
        size.AddTextField(size.AddPage(), "t", Box(700), "v", new FormFieldOptions { FontSize = 1e39 });
        var sizeBytes = Save(size);
        var value = NewDocument(PdfConformance.PdfA2b);
        value.AddTextField(value.AddPage(), "t", Box(700), new string('a', 40000));
        var valueBytes = Save(value);

        // The construct: the Tf operand is a 1e39 real, and /V is 40000 bytes.
        Assert.Contains("/Helv 1000000000000000000000000000000000000000.0 Tf", Encoding.Latin1.GetString(sizeBytes), StringComparison.Ordinal);
        var v = Assert.IsType<Scan.PStr>(Scan.Parse(valueBytes).Widgets().Single().Dict!["V"]);
        Assert.Equal(40000, v.Bytes.Length);

        // veraPDF 2b: 6.1.13-2 (a real above 3.403e38) and 6.1.13-3 (a string over 32767 bytes), each with the font rule.
        Assert.Equal(["6.1.13-2", "6.2.11.4.1-1"], Failed(PdfConformance.PdfA2b, sizeBytes));
        Assert.Equal(["6.1.13-3", "6.2.11.4.1-1"], Failed(PdfConformance.PdfA2b, valueBytes));
    }

    [Fact(Skip = "Gap #666: a form font size above 3.403e38 and a field value over 32767 bytes are written under a PDF/A claim and fail 6.1.13 (veraPDF 6.1.13-2 and 6.1.13-3).")]
    public void Iso19005_2_6_1_13_AFormFileKeepsEveryRealAndStringWithinTheLimits()
    {
        var failures = new List<string>();
        foreach (var (label, build) in new (string, Action<PdfDocument, PdfPage>)[]
        {
            ("font size 1e39", (d, page) => d.AddTextField(page, "t", Box(700), "v", new FormFieldOptions { FontSize = 1e39 })),
            ("value of 40000 bytes", (d, page) => d.AddTextField(page, "t", Box(700), new string('a', 40000))),
        })
        {
            var doc = NewDocument(PdfConformance.PdfA2b);
            try
            {
                build(doc, doc.AddPage());
                failures.AddRange(Failed(PdfConformance.PdfA2b, Save(doc)).Where(f => f.StartsWith("6.1.13", StringComparison.Ordinal)).Select(f => $"{label}: {f}"));
            }
            catch (ArgumentException)
            {
                // A refusal meets the clause.
            }
            catch (InvalidOperationException)
            {
                // So does this one.
            }
        }

        Assert.Empty(failures);
    }

    // ── ISO 19005-2 6.1.13, ISO 32000-1 7.3.5 (#740): the names a radio group writes ─────────

    [Fact]
    public void Iso19005_2_6_1_13_PinsTodayARadioExportValueOf128BytesAndTwoValuesAbove255CollideAsQuestionMarks()
    {
        var longName = NewDocument(PdfConformance.PdfA2b);
        var page = longName.AddPage();
        longName.AddRadioButtonGroup("r", [new RadioOption(page, Box(700), new string('E', 128)), new RadioOption(page, Box(660), "B")], "B");
        var longBytes = Save(longName);

        var cjk = NewDocument(PdfConformance.PdfA2b);
        var cjkPage = cjk.AddPage();
        cjk.AddRadioButtonGroup("r", [new RadioOption(cjkPage, Box(700), "漢"), new RadioOption(cjkPage, Box(660), "字")], "字");
        var cjkFile = Scan.Parse(Save(cjk));

        // The construct: the on-state key of the first button is 128 characters long.
        var first = Scan.Parse(longBytes);
        Assert.Equal(128, OnStateKey(first, first.Widgets()[0]).Length);
        Assert.Equal(["6.1.13-4", "6.2.11.4.1-1"], Failed(PdfConformance.PdfA2b, longBytes));

        // Two different export values are written as the same name /? and V names both buttons' on state.
        var keys = cjkFile.Widgets().Select(w => OnStateKey(cjkFile, w)).ToList();
        Assert.Equal(["?", "?"], keys);
        Assert.Equal("?", Assert.IsType<Scan.PName>(cjkFile.FieldNamed("r").Dict!["V"]).Text);
    }

    [Fact(Skip = "Gap #740: a radio export value is written as a name without a length or character check: 128 bytes fail 6.1.13-4 under PDF/A, and two characters above U+00FF both become /? so V cannot name one button (ISO 32000-2, 7.3.5: names that differ denote different objects).")]
    public void Iso19005_2_6_1_13_ARadioExportValueIsANameOfAtMost127BytesThatNamesOneButton()
    {
        var tooLong = SaveOrRefusal((d, page) => d.AddRadioButtonGroup(
            "r", [new RadioOption(page, Box(700), new string('E', 128)), new RadioOption(page, Box(660), "B")], "B"), PdfConformance.PdfA2b);
        if (tooLong is not null)
        {
            var key = OnStateKey(tooLong, tooLong.Widgets()[0]);
            Assert.True(key.Length <= 127, $"a name of {key.Length} bytes");
        }

        var collide = SaveOrRefusal((d, page) => d.AddRadioButtonGroup(
            "r", [new RadioOption(page, Box(700), "漢"), new RadioOption(page, Box(660), "字")], "字"), PdfConformance.PdfA2b);
        if (collide is not null)
        {
            var keys = collide.Widgets().Select(w => OnStateKey(collide, w)).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count());
        }
    }
}
