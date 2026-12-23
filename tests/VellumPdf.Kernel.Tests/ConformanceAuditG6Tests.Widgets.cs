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
        FormTagging.ForUa1(doc, ("onFirst", null), ("spread", "A"), ("spread", "B"), ("onSecond", null));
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

        // The two check boxes and the two radio buttons, and under PDF/A the push button (#776).
        var pdfA = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;
        Assert.Equal(pdfA ? 5 : 4, withStates);
    }

    // ── ISO 19005-2 6.3.3: the appearance dictionary ────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso19005_2_6_3_3_AnAppearanceDictionaryHoldsOnlyNAndOnlyAButtonHasASubdictionaryAsN(PdfConformance claim)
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
        // check boxes and radio buttons, and for a push button under PDF/A.
        foreach (var name in new[] { "text", "combo", "list" })
            Assert.NotNull(p.Get(Assert.IsType<Scan.PRef>(p.Dict(p.FieldNamed(name).Dict!["AP"])["N"]).Number).StreamData);

        foreach (var name in new[] { "checkOn", "checkOff" })
        {
            var states = p.Dict(p.Dict(p.FieldNamed(name).Dict!["AP"])["N"]);
            Assert.All(states.Entries, e => Assert.NotNull(p.Get(((Scan.PRef)e.Value!).Number).StreamData));
        }

        var push = p.Dict(p.FieldNamed("push").Dict!["AP"])["N"];
        var pdfA = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;
        Assert.Equal(pdfA, !IsStream(p, push));
    }

    // The same stream as without a claim, held as the one state of a subdictionary. Both files have
    // the form font, so only the claim differs.
    [Theory]
    [MemberData(nameof(PdfAClaimData))]
    public void Iso19005_2_6_3_3_TheNormalAppearanceOfAButtonWidgetIsASubdictionary(PdfConformance claim)
    {
        var p = Parsed(claim, Kind.Push);
        var w = p.Widgets().Single().Dict!;
        Assert.Equal("Btn", w.Name("FT"));

        var n = p.Dict(w["AP"])["N"];
        Assert.False(IsStream(p, n));
        Assert.Equal(["Off"], p.Dict(n).Entries.Select(e => e.Key).ToArray());
        Assert.Equal("Off", w.Name("AS"));

        var doc = FormDocument(PdfConformance.None, Kind.Push);
        doc.SetFormFont(TestFormFont.Bytes);
        var unclaimed = Scan.Parse(Save(doc));
        Assert.Equal(
            StreamBytes(NormalAppearances(unclaimed, unclaimed.Widgets().Single().Dict!)[""]),
            StreamBytes(NormalAppearances(p, w)["Off"]));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void WithoutAPdfAClaim_ThePushButtonAppearanceStaysOneStream(PdfConformance claim)
    {
        var p = Parsed(claim, Kind.Push);
        var w = p.Widgets().Single().Dict!;

        Assert.True(IsStream(p, p.Dict(w["AP"])["N"]));
        Assert.False(w.Has("AS"));
    }

    [Theory]
    [InlineData(72, 600, 72, 620)]
    [InlineData(72, 600, 272, 600)]
    public void UnderPdfA_APushButtonWithNoAreaHasTheSubdictionaryToo(double llx, double lly, double urx, double ury)
    {
        using var doc = NewDocument(PdfConformance.PdfA2b);
        doc.AddPushButton(doc.AddPage(), "push", new PdfRectangle(llx, lly, urx, ury), "Go");

        var p = Scan.Parse(Save(doc));
        var w = p.Widgets().Single().Dict!;

        var n = p.Dict(w["AP"])["N"];
        Assert.False(IsStream(p, n));
        Assert.True(IsStream(p, p.Dict(n)["Off"]));
        Assert.Equal("Off", w.Name("AS"));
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

        // A size written as 0 or below stays in the DA, and the stream selects the size of #781:
        // 12 on this rectangle for both.
        foreach (var given in new[] { 0.0, -12.0 })
        {
            using var doc = NewDocument(claim);
            var page = doc.AddPage();
            var options = new FormFieldOptions { FontSize = given };
            doc.AddTextField(page, "text", Box(700), "Hello", options);
            doc.AddChoiceField(page, "combo", Box(630), ["x", "y"], "y", true, options);
            doc.AddChoiceField(page, "list", Box(560), ["x", "y"], "x", false, options);
            FormTagging.ForUa1(doc, ("text", null), ("combo", null), ("list", null));
            var sized = Scan.Parse(Save(doc));

            foreach (var name in new[] { "text", "combo", "list" })
            {
                var w = sized.FieldNamed(name).Dict!;
                var da = Encoding.Latin1.GetString(Assert.IsType<Scan.PStr>(w["DA"]).Bytes).Split(' ');
                var (font, size) = Assert.Single(FontsSelected(NormalAppearances(sized, w).Single().Value));
                Assert.Equal(given, double.Parse(da[1], System.Globalization.CultureInfo.InvariantCulture));
                Assert.Equal(da[0].TrimStart('/'), font);
                Assert.Equal(12, size);
            }
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_2_3_ButtonAppearancesDrawTheirMarksOnlyInTheOnState(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        // A check box and a radio button: the on state draws a mark and the Off state nothing. Without a
        // claim the mark is a ZapfDingbats character, 4 or l; under one it is a path (#671).
        var check = NormalAppearances(p, p.FieldNamed("checkOn").Dict!);
        var kid = p.Get(((Scan.PRef)p.Arr(p.FieldNamed("radio").Dict!["Kids"])[0]!).Number).Dict!;
        var radio = NormalAppearances(p, kid);
        if (claim == PdfConformance.None)
        {
            Assert.Equal(["q", "BT", "Tf", "g", "Td", "Tj", "ET", "Q"], Operators(check["Yes"]));
            Assert.Equal("ZaDb", Assert.Single(FontsSelected(check["Yes"])).Font);
            Assert.Equal("4", Encoding.Latin1.GetString(Assert.Single(ShownStrings(check["Yes"]))));
            Assert.Equal("l", Encoding.Latin1.GetString(Assert.Single(ShownStrings(radio["A"]))));
        }
        else
        {
            Assert.Equal(["q", "g", "m", "l", "l", "l", "l", "l", "h", "f", "Q"], Operators(check["Yes"]));
            Assert.Equal(["q", "g", "m", "c", "c", "c", "c", "f", "Q"], Operators(radio["A"]));
        }

        Assert.Empty(Operators(check["Off"]));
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
                // #782 refuses nothing: the save has to succeed.
                Assert.NotNull(p);
                var w = p.Widgets().Single().Dict!;
                var held = kind == "push" ? w["MK"] is Scan.PDict mk ? mk["CA"] : null : w["V"];
                Assert.Contains(c, Decode(Assert.IsType<Scan.PStr>(held)));
                // Annex D.2 gives these codes no glyph, or another character's: the character is
                // drawn as nothing or as a space.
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

    [Fact]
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
