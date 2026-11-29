// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

public sealed partial class ConformanceAuditG6Tests
{
    // WinAnsiEncoding for the codes 0x80 to 0x9F, from ISO 32000-1, Annex D.2, written here as an independent
    // table: the writer's own mapping is not used to read back what the writer wrote.
    private static readonly Dictionary<byte, char> WinAnsiC1 = new()
    {
        [0x80] = '€',
        [0x82] = '‚',
        [0x83] = 'ƒ',
        [0x84] = '„',
        [0x85] = '…',
        [0x86] = '†',
        [0x87] = '‡',
        [0x88] = 'ˆ',
        [0x89] = '‰',
        [0x8A] = 'Š',
        [0x8B] = '‹',
        [0x8C] = 'Œ',
        [0x8E] = 'Ž',
        [0x91] = '‘',
        [0x92] = '’',
        [0x93] = '“',
        [0x94] = '”',
        [0x95] = '•',
        [0x96] = '–',
        [0x97] = '—',
        [0x98] = '˜',
        [0x99] = '™',
        [0x9A] = 'š',
        [0x9B] = '›',
        [0x9C] = 'œ',
        [0x9E] = 'ž',
        [0x9F] = 'Ÿ',
    };

    private static string WinAnsiDecode(byte[] bytes) =>
        string.Concat(bytes.Select(WinAnsiChar));

    // ISO 32000-1 Annex D.2, note 3: in WinAnsiEncoding all unused codes above octal 40 map to the bullet, and a code
    // below octal 40 has no character, which U+FFFD stands for here.
    private static char WinAnsiChar(byte b) => b switch
    {
        < 0x20 => '\uFFFD',
        0x7F => '\u2022',
        >= 0x80 and <= 0x9F => WinAnsiC1.GetValueOrDefault(b, '\u2022'),
        _ => (char)b,
    };

    private static Scan.Parsed TwoPageFile(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        var first = doc.AddPage();
        var second = doc.AddPage();
        doc.AddTextField(first, "onFirst", Box(700), "one");
        doc.AddRadioButtonGroup("spread", [new RadioOption(first, Box(640), "A"), new RadioOption(second, Box(640), "B")], "A");
        doc.AddPushButton(second, "onSecond", Box(700), "Two");
        return Scan.Parse(Save(doc));
    }

    // ── ISO 32000-1 12.5.6.19, 12.5.2: the widget annotation ─────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_5_6_19_EveryWidgetIsAnAnnotationOfExactlyOnePageAndPNamesThatPage(PdfConformance claim)
    {
        var p = TwoPageFile(claim);

        // The construct: four widgets (a text field, two radio buttons, a push button) over two pages.
        var widgets = p.Widgets();
        Assert.Equal(4, widgets.Count);

        foreach (var w in widgets)
        {
            var d = w.Dict!;
            // Table 164 and 188: Subtype Widget, a Type of Annot when present, and a Rect of four numbers in order.
            Assert.Equal("Annot", d.Name("Type"));
            var rect = p.Nums(d["Rect"]);
            Assert.Equal(4, rect.Length);
            Assert.True(rect[0] < rect[2] && rect[1] < rect[3]);

            // 12.5.2: an annotation dictionary is in the Annots of only one page, and P names that page.
            var owners = Enumerable.Range(0, 2).Where(i => p.PageAnnots(i).Any(a => a.Number == w.Number)).ToList();
            var owner = Assert.Single(owners);
            Assert.Equal(p.Page(owner).Number, Assert.IsType<Scan.PRef>(d["P"]).Number);
        }

        Assert.Equal(2, p.PageAnnots(0).Count);
        Assert.Equal(2, p.PageAnnots(1).Count);
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso19005_2_6_3_2_EveryWidgetHasFlagsWithPrintSetAndNothingElseThatHidesIt(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var widgets = p.Widgets();
        Assert.Equal(8, widgets.Count);

        foreach (var w in widgets)
        {
            // 6.3.1: Widget is an annotation type 32000-1 defines. 6.3.2: F is present, Print (bit 3) is set, and Invisible
            // (1), Hidden (2), NoView (6) and ToggleNoView (9) are clear. 12.5.3: the bits that are not defined are 0.
            Assert.Equal("Widget", w.Dict!.Name("Subtype"));
            var f = long.Parse(Assert.IsType<Scan.PNum>(w.Dict["F"]).Raw);
            Assert.NotEqual(0, f & 4);
            Assert.Equal(0, f & (1 | 2 | 32 | 256));
            Assert.Equal(0, f & ~0x3FFL);
            // The value is the Print flag alone: ReadOnly (7) is ignored for a widget and the others have no use here.
            Assert.Equal(4, f);
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_5_6_19_AppearanceCharacteristicsAreColoursInRangeAndCaptionsAreTextStrings(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var withColours = new[] { "text", "combo", "list", "push" };

        foreach (var name in withColours)
        {
            var mk = p.Dict(p.FieldNamed(name).Dict!["MK"]);
            // Table 189: BC and BG are arrays of 0, 1, 3 or 4 numbers in 0.0 to 1.0.
            foreach (var key in new[] { "BC", "BG" })
            {
                var values = p.Nums(mk[key]);
                Assert.Contains(values.Length, new[] { 0, 1, 3, 4 });
                Assert.All(values, v => Assert.InRange(v, 0.0, 1.0));
            }
        }

        // CA is a text string on every button kind: the caption of the push button, the mark of the others.
        Assert.Equal("Go", Decode(Assert.IsType<Scan.PStr>(p.Dict(p.FieldNamed("push").Dict!["MK"])["CA"])));
        Assert.Equal("4", Decode(Assert.IsType<Scan.PStr>(p.Dict(p.FieldNamed("checkOn").Dict!["MK"])["CA"])));
        foreach (var kid in p.Arr(p.FieldNamed("radio").Dict!["Kids"]).Cast<Scan.PRef>())
            Assert.Equal("l", Decode(Assert.IsType<Scan.PStr>(p.Dict(p.Get(kid.Number).Dict!["MK"])["CA"])));
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_5_2_AnAppearanceStateIsNamedWhenTheNormalAppearanceHasSubdictionaries(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var withStates = 0;

        foreach (var w in p.Widgets())
        {
            var n = p.Dict(w.Dict!["AP"])["N"];
            if (IsStream(p, n))
            {
                Assert.Null(w.Dict["AS"]);
                continue;
            }

            var states = p.Dict(n);

            // Table 164: AS is required when AP holds subdictionaries, and names one of their states.
            withStates++;
            var state = Assert.IsType<Scan.PName>(w.Dict["AS"]).Text;
            Assert.Contains(state, states.Entries.Select(e => e.Key));
        }

        // The two check boxes and the two radio buttons.
        Assert.Equal(4, withStates);
    }

    // ── ISO 19005-2 6.3.3: the appearance dictionary ────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso19005_2_6_3_3_AnAppearanceDictionaryHoldsOnlyNAndNIsAStreamExceptForCheckBoxesAndRadioButtons(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        foreach (var w in p.Widgets())
        {
            // 6.3.3: AP holds only N.
            var ap = p.Dict(w.Dict!["AP"]);
            Assert.Equal(["N"], ap.Entries.Select(e => e.Key).ToArray());
            Assert.Null(ap["R"]);
            Assert.Null(ap["D"]);
        }

        // The N entry's type per field kind: a stream for text and choice fields, a subdictionary of streams for
        // check boxes and radio buttons.
        foreach (var name in new[] { "text", "combo", "list" })
            Assert.NotNull(p.Get(Assert.IsType<Scan.PRef>(p.Dict(p.FieldNamed(name).Dict!["AP"])["N"]).Number).StreamData);

        foreach (var name in new[] { "checkOn", "checkOff" })
        {
            var states = p.Dict(p.Dict(p.FieldNamed(name).Dict!["AP"])["N"]);
            Assert.All(states.Entries, e => Assert.NotNull(p.Get(((Scan.PRef)e.Value!).Number).StreamData));
        }
    }

    [Fact]
    public void Iso19005_2_6_3_3_PinsTodayThePushButtonAppearanceIsOneStream()
    {
        var p = Parsed(PdfConformance.PdfA2b, Kind.Push);
        var w = p.Widgets().Single().Dict!;

        // The construct: a Btn widget whose normal appearance is a reference to a stream, not a subdictionary.
        Assert.Equal("Btn", w.Name("FT"));
        var n = Assert.IsType<Scan.PRef>(p.Dict(w["AP"])["N"]);
        Assert.True(IsStream(p, n));
    }

    [Fact(Skip = "Gap #776: the normal appearance of a push button is one stream, and ISO 19005-2, 6.3.3 requires an appearance subdictionary for a widget whose FT is Btn (veraPDF 6.3.3-3).")]
    public void Iso19005_2_6_3_3_TheNormalAppearanceOfAButtonWidgetIsASubdictionary()
    {
        var p = SaveOrRefusal((d, page) => d.AddPushButton(page, "pb", Box(700), "Go"), PdfConformance.PdfA2b);
        if (p is null)
            return;

        var w = p.Widgets().Single().Dict!;
        Assert.Equal("Btn", w.Name("FT"));
        Assert.False(IsStream(p, p.Dict(w["AP"])["N"]));
    }

    // ── ISO 32000-1 12.5.5, 12.7.3.3: the appearance streams ────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_5_5_EveryAppearanceIsAFormXObjectWhoseBoxIsTheWidgetRectangleAtTheOrigin(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var seen = 0;

        foreach (var w in p.Widgets())
        {
            var rect = p.Nums(w.Dict!["Rect"]);
            foreach (var stream in NormalAppearances(p, w.Dict).Values)
            {
                seen++;
                // 8.10.1: a form XObject has Subtype Form and a BBox. 12.7.3.3: the BBox corner is (0, 0) and the
                // top and right edges are the width and height of the annotation rectangle.
                Assert.Equal("Form", stream.Dict!.Name("Subtype"));
                Assert.Equal([0, 0, rect[2] - rect[0], rect[3] - rect[1]], p.Nums(stream.Dict["BBox"]));
                Assert.NotNull(stream.Dict["Resources"]);
            }
        }

        // Text, combo, list, push (one each); two check boxes and two radio buttons with two states each.
        Assert.Equal(4 + 4 + 4, seen);
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_3_3_TheAppearanceOfVariableTextIsTheTxMarkedContentBuiltFromTheDefaultAppearance(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        foreach (var (name, expectedValue) in new[] { ("text", "Hello"), ("combo", "y"), ("list", "x") })
        {
            var w = p.FieldNamed(name).Dict!;
            var stream = NormalAppearances(p, w).Single().Value;

            // 12.7.3.3: /Tx BMC, q, BT, the DA, positioning and showing operators, ET, Q, EMC.
            Assert.Equal(
                ["q", "rg", "re", "f", "RG", "w", "re", "S", "BMC", "q", "BT", "Tf", "g", "Td", "Tj", "ET", "Q", "EMC", "Q"],
                Operators(stream));
            Assert.Contains(Content(stream), t => t is Scan.PName { Text: "Tx" });

            // The font and size the stream selects are the field's DA, and the string is the field's value.
            var da = Encoding.Latin1.GetString(Assert.IsType<Scan.PStr>(w["DA"]).Bytes).Split(' ');
            var (font, size) = Assert.Single(FontsSelected(stream));
            Assert.Equal(da[0].TrimStart('/'), font);
            Assert.Equal(double.Parse(da[1], System.Globalization.CultureInfo.InvariantCulture), size);
            Assert.Equal(expectedValue, WinAnsiDecode(Assert.Single(ShownStrings(stream))));
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_2_3_ButtonAppearancesDrawZapfDingbatsMarksOnlyInTheOnState(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        // A check box: the Yes state shows the ZapfDingbats character 4 (a check mark) and the Off state draws nothing.
        var check = NormalAppearances(p, p.FieldNamed("checkOn").Dict!);
        Assert.Equal(["q", "BT", "Tf", "g", "Td", "Tj", "ET", "Q"], Operators(check["Yes"]));
        Assert.Equal("ZaDb", Assert.Single(FontsSelected(check["Yes"])).Font);
        Assert.Equal("4", Encoding.Latin1.GetString(Assert.Single(ShownStrings(check["Yes"]))));
        Assert.Empty(Operators(check["Off"]));

        // A radio button: the on state shows the character l (a filled circle), the Off state nothing.
        var kid = p.Get(((Scan.PRef)p.Arr(p.FieldNamed("radio").Dict!["Kids"])[0]!).Number).Dict!;
        var radio = NormalAppearances(p, kid);
        Assert.Equal("l", Encoding.Latin1.GetString(Assert.Single(ShownStrings(radio["A"]))));
        Assert.Empty(Operators(radio["Off"]));

        // A push button: background, border, then the caption in the default font.
        var push = NormalAppearances(p, p.FieldNamed("push").Dict!).Single().Value;
        Assert.Equal(["q", "rg", "re", "f", "RG", "w", "re", "S", "BT", "Tf", "g", "Td", "Tj", "ET", "Q"], Operators(push));
        Assert.Equal("Go", WinAnsiDecode(Assert.Single(ShownStrings(push))));
    }

    [Fact]
    public void Iso32000_1_12_7_1_TheAppearanceDrawsTheValueForEveryCharacterWinAnsiEncodingAndUnicodeAgreeOn()
    {
        // ASCII with the three characters a literal string escapes, Latin-1 above U+00A0, and WinAnsi punctuation.
        const string value = "Hello (a) \\ café ÿ¡ € • “q” … —";
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.AddTextField(page, "t", Box(700), value);
        doc.AddChoiceField(page, "c", Box(660), [value], null);
        doc.AddPushButton(page, "b", Box(620), value);
        var p = Scan.Parse(Save(doc));

        foreach (var name in new[] { "t", "c", "b" })
        {
            var w = p.FieldNamed(name).Dict!;
            // The construct: a stream that shows one string.
            var shown = Assert.Single(ShownStrings(NormalAppearances(p, w).Single().Value));
            // 12.7.1: an appearance is consistent with the current value. Decoded through WinAnsiEncoding the string is the value.
            Assert.Equal(value, WinAnsiDecode(shown));
            if (name != "b")
                Assert.Equal(value, Decode(Assert.IsType<Scan.PStr>(w["V"])));
        }
    }

    [Fact]
    public void Iso32000_1_12_7_1_PinsTodayAControlCharacterInTheValueIsDrawnAsTheWinAnsiGlyphOfItsByte()
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "a\u0080b\u0095c"));

        Assert.NotNull(p);
        var w = p.Widgets().Single().Dict!;
        // V holds U+0080 and U+0095, which are C1 controls; the appearance holds the bytes 0x80 and 0x95, which
        // WinAnsiEncoding draws as the euro sign and the bullet.
        Assert.Equal("a\u0080b\u0095c", Decode(Assert.IsType<Scan.PStr>(w["V"])));
        var shown = Assert.Single(ShownStrings(NormalAppearances(p, w).Single().Value));
        Assert.Equal([(byte)'a', 0x80, (byte)'b', 0x95, (byte)'c'], shown);
        Assert.Equal("a€b•c", WinAnsiDecode(shown));
    }

    [Fact]
    public void Iso32000_1_12_7_1_PinsTodayAC0ControlAndDelInTheValueAreDrawnAsNothingThatReadsAsTheCharacter()
    {
        // U+0001 and U+0009 are written as their byte in /V (PDFDocEncoding) and in the appearance; U+001F and U+007F take
        // the UTF-16BE form in /V and the byte in the appearance. WinAnsiEncoding has no character for a code below
        // octal 40 and draws the bullet for 0x7F.
        foreach (var (input, byteShown, decoded) in new[] { ('\u0001', (byte)1, '\uFFFD'), ('\u0009', (byte)9, '\uFFFD'), ('\u001F', (byte)0x1F, '\uFFFD'), ('\u007F', (byte)0x7F, '\u2022') })
        {
            var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "a" + input + "b"));
            Assert.NotNull(p);
            var w = p.Widgets().Single().Dict!;
            Assert.Equal("a" + input + "b", Decode(Assert.IsType<Scan.PStr>(w["V"])));
            var shown = Assert.Single(ShownStrings(NormalAppearances(p, w).Single().Value));
            Assert.Equal([(byte)'a', byteShown, (byte)'b'], shown);
            Assert.Equal("a" + decoded + "b", WinAnsiDecode(shown));
        }
    }

    [Fact(Skip = "Gap #782: a value or caption with a C0 control, DEL or a C1 control is written with the byte WinAnsiEncoding draws as nothing or as another character (a bullet for DEL, the euro sign for U+0080), so the appearance can read as a different character from /V (ISO 32000-1, 12.7.1: the appearance shall be consistent with the current value). The outcome #782 asks for: the save succeeds, /V holds the character, and the appearance draws it as nothing or as a space.")]
    public void Iso32000_1_12_7_1_TheAppearanceOfAControlCharacterValueIsConsistentWithTheValue()
    {
        var failures = new List<string>();
        foreach (var c in new[] { '\u0001', '\u0009', '\u001F', '\u007F', '\u0080', '\u0095' })
        {
            var value = "a" + c + "b";
            foreach (var kind in new[] { "text", "choice", "push" })
            {
                var p = SaveOrRefusal((d, page) =>
                {
                    switch (kind)
                    {
                        case "text":
                            d.AddTextField(page, "t", Box(700), value);
                            break;
                        case "choice":
                            d.AddChoiceField(page, "t", Box(700), ["ok", value], value);
                            break;
                        default:
                            d.AddPushButton(page, "t", Box(700), value);
                            break;
                    }
                });
                // The issue refuses nothing: the save has to succeed.
                Assert.NotNull(p);
                var w = p.Widgets().Single().Dict!;
                var held = kind == "push" ? w["MK"] is Scan.PDict mk ? mk["CA"] : null : w["V"];
                Assert.Contains(c, Decode(Assert.IsType<Scan.PStr>(held)));
                // Annex D.2 gives these codes no glyph, or another character's: a fix draws the character as nothing or as a space.
                var shown = Assert.Single(ShownStrings(NormalAppearances(p, w).Single().Value));
                if (shown.Any(b => b < 0x20 || b == 0x7F || b is >= 0x80 and <= 0x9F))
                    failures.Add($"U+{(int)c:X4} in a {kind} is drawn with the byte(s) {Convert.ToHexString(shown.Where(b => b < 0x20 || b == 0x7F || b is >= 0x80 and <= 0x9F).ToArray())}");
            }
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("Łódź", "text")]
    [InlineData("a\uD800b", "text")]
    [InlineData("Ł", "choice")]
    [InlineData("Ł", "push")]
    public void Iso32000_1_12_7_3_3_PinsTodayAValueTheAppearanceFontCannotDrawIsRefusedAtSaveAndNoFileIsWritten(string value, string kind)
    {
        // A refusal keeps a file that could not show the value from being written (#648 tracks the font option).
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        switch (kind)
        {
            case "text":
                doc.AddTextField(page, "t", Box(700), value);
                break;
            case "choice":
                doc.AddChoiceField(page, "c", Box(700), ["ok", value], value);
                break;
            default:
                doc.AddPushButton(page, "b", Box(700), value);
                break;
        }

        // The construct: the field was accepted by its Add method, so the refusal comes from the save.
        using var ms = new MemoryStream();
        var refusal = Assert.Throws<ArgumentException>(() => doc.Save(ms));
        Assert.Equal("value", refusal.ParamName);
        Assert.Contains("outside WinAnsiEncoding", refusal.Message, StringComparison.Ordinal);
    }

    // ── 12.5.6.19: where the forms API exists ───────────────────────────────────────────────

    [Fact]
    public void Iso32000_1_12_7_NoPublicApiOutsideTheKernelAndSigningBuildsAFormField()
    {
        // Layout has no form element (#300): none of its public members, or those of the Standard 14 fonts,
        // Reader, or the Kernel's public form members apart from PdfDocument's Add* methods, names a field kind.
        var names = new[] { "AcroForm", "Widget", "FormField", "TextField", "CheckBox", "PushButton", "RadioButton", "ChoiceField", "SignatureField" };
        var layout = typeof(VellumPdf.Layout.Document).Assembly;
        var members = layout.GetExportedTypes()
            .SelectMany(t => new[] { t.Name }.Concat(t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name)))
            .Where(n => names.Any(k => n.Contains(k, StringComparison.Ordinal)))
            .ToList();
        Assert.Empty(members);

        // The Kernel's own entry points are the five Add methods the fixtures call, and the field kinds are the five these tests cover.
        var adds = typeof(PdfDocument).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name)
            .Where(n => names.Any(k => n.Contains(k, StringComparison.Ordinal)) || n.StartsWith("AddRadio", StringComparison.Ordinal))
            .Distinct()
            .Order()
            .ToArray();
        Assert.Equal(["AddCheckBox", "AddChoiceField", "AddPushButton", "AddRadioButtonGroup", "AddTextField"], adds);
    }

    [Fact]
    public void Iso32000_1_12_5_5_PinsTodayAWidgetRectangleWithReversedCornersGetsAReversedBBox()
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", new PdfRectangle(272, 720, 72, 700), "v"));

        Assert.NotNull(p);
        var w = p.Widgets().Single();
        var stream = NormalAppearances(p, w.Dict!).Single().Value;
        Assert.Equal([272, 720, 72, 700], p.Nums(w.Dict!["Rect"]));
        Assert.Equal([0, 0, -200, -20], p.Nums(stream.Dict!["BBox"]));
        // The text is positioned at x 2, outside the box that runs from 0 to -200.
        var tokens = Content(stream);
        var td = tokens.FindIndex(t => t is Scan.PKeyword { Text: "Td" });
        Assert.Equal(2, Num(tokens[td - 2]));
    }

    [Fact(Skip = "Gap #780: a rectangle given with its corners reversed is written with a BBox of negative width and height and the appearance content at positive coordinates, outside it, so the appearance is clipped away (ISO 32000-1, 7.9.5 allows any two opposite corners; 12.7.3.3 sets the BBox from the rectangle's dimensions; 12.5.5 draws the appearance inside the rectangle). The outcome #780 asks for: the save succeeds and every appearance has the BBox [0 0 200 20].")]
    public void Iso32000_1_12_7_3_3_TheAppearanceOfAFieldWithReversedCornersIsDrawnInsideItsBox()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        PdfRectangle Reversed(double y) => new(272, y + 20, 72, y);
        doc.AddTextField(page, "text", Reversed(700), "v");
        doc.AddCheckBox(page, "check", Reversed(660), true);
        doc.AddChoiceField(page, "choice", Reversed(620), ["x"], "x");
        doc.AddPushButton(page, "push", Reversed(580), "Go");
        doc.AddRadioButtonGroup("radio", [new RadioOption(page, Reversed(540), "A"), new RadioOption(page, Reversed(500), "B")], "A");

        // The issue refuses nothing: the save has to succeed.
        var p = Scan.Parse(Save(doc));
        var failures = new List<string>();
        foreach (var widget in p.Widgets())
        {
            foreach (var stream in NormalAppearances(p, widget.Dict!).Values)
            {
                var box = p.Nums(stream.Dict!["BBox"]);
                if (!box.SequenceEqual(new double[] { 0, 0, 200, 20 }))
                    failures.Add($"object {stream.Number}: BBox {string.Join(" ", box)}");
            }
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-12.0)]
    public void Iso32000_2_9_3_1_PinsTodayAFontSizeAtOrBelowZeroIsWrittenAsGiven(double size)
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "v", new FormFieldOptions { FontSize = size }));

        Assert.NotNull(p);
        var w = p.Widgets().Single().Dict!;
        var expected = size == 0 ? "0" : "-12";
        Assert.Equal($"/Helv {expected} Tf 0 g", Encoding.Latin1.GetString(Assert.IsType<Scan.PStr>(w["DA"]).Bytes));
        Assert.Equal(size, Assert.Single(FontsSelected(NormalAppearances(p, w).Single().Value)).Size);
    }

    [Fact(Skip = "Gap #781: a form font size of 0 or below is written to the appearance as given. ISO 32000-2, 9.3.1 (Table 103): zero-size text marks no pixel; 9.4.4: a negative size turns the glyphs through 180 degrees, outside the BBox; so the appearance does not show the value (12.7.1). The outcome #781 asks for: the save succeeds and every appearance of every kind draws at a positive size.")]
    public void Iso32000_2_9_3_1_AFieldAppearanceShowsTheValueAtAPositiveSize()
    {
        var failures = new List<string>();
        foreach (var size in new[] { 0.0, -12.0 })
        {
            var doc = NewDocument(PdfConformance.None);
            var page = doc.AddPage();
            var options = new FormFieldOptions { FontSize = size };
            doc.AddTextField(page, "text", Box(700), "v", options);
            doc.AddCheckBox(page, "check", Box(660), true, options);
            doc.AddChoiceField(page, "choice", Box(620), ["x"], "x", true, options);
            doc.AddPushButton(page, "push", Box(580), "Go", options);
            doc.AddRadioButtonGroup("radio", [new RadioOption(page, Box(540), "A")], "A", options);
            // The issue refuses nothing: the save has to succeed.
            var p = Scan.Parse(Save(doc));
            foreach (var widget in p.Widgets())
            {
                foreach (var stream in NormalAppearances(p, widget.Dict!).Values)
                {
                    foreach (var (font, drawn) in FontsSelected(stream))
                    {
                        if (drawn <= 0)
                            failures.Add($"size {size}: object {stream.Number} selects {font} at {drawn}");
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Iso32000_1_12_5_2_PinsTodayAFieldOnAPageOfAnotherDocumentIsWrittenWithNoPage()
    {
        var other = NewDocument(PdfConformance.None);
        var foreign = other.AddPage();
        var doc = NewDocument(PdfConformance.None);
        doc.AddPage();
        doc.AddTextField(foreign, "t", Box(700), "v");
        var p = Scan.Parse(Save(doc));

        var w = p.Widgets().Single();
        Assert.False(w.Dict!.Has("P"));
        Assert.Empty(p.PageAnnots(0));
        Assert.Single(p.RootFields());
    }
}
