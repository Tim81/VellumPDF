// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The ISO audit of interactive forms (group G6), one test per clause. The clause inventory, the
/// feature matrix and the verdicts are in <c>docs/conformance-v2.4.md</c>. Every fixture is
/// generated here and read back with <see cref="AuditScanner"/>, which shares no code with the
/// writer; each test first asserts that the construct is in the file, then makes value-level
/// assertions against the clause. A requirement the code violates has a test that is skipped, with
/// the gap's label in the reason, beside a test that pins today's output.
/// </summary>
/// <remarks>
/// ISO 19005-2 is not held in the repository: its clause numbers come from a reading of the
/// standard, and the test names use them as written there. The other standards are the
/// copies in <c>docs/iso</c>.
/// </remarks>
public sealed partial class ConformanceAuditG6Tests
{
    public static TheoryData<PdfConformance> ClaimData()
    {
        var data = new TheoryData<PdfConformance>();
        foreach (var claim in Claims)
            data.Add(claim);
        return data;
    }

    public static TheoryData<PdfConformance> OracleClaimData()
    {
        var data = new TheoryData<PdfConformance>();
        foreach (var claim in ClaimsWithAnOracle)
            data.Add(claim);
        return data;
    }

    public static TheoryData<PdfConformance> PdfAClaimData()
    {
        var data = new TheoryData<PdfConformance>();
        foreach (var claim in new[] { PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a })
            data.Add(claim);
        return data;
    }

    /// <summary>Saves a document the clause needs a refusal or a file for: a refusal of the input meets the clause.</summary>
    private static Scan.Parsed? SaveOrRefusal(Action<PdfDocument, PdfPage> build, PdfConformance claim = PdfConformance.None)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        try
        {
            build(doc, page);
            return Scan.Parse(Save(doc));
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // ── ISO 32000-1 12.7.2, ISO 32000-2 12.7.3: the interactive form dictionary ───────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_2_FieldsHoldsOneIndirectReferenceToEveryRootField(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var acro = p.AcroForm();

        // The construct: seven root fields, each an indirect reference (12.7.3.1: a field dictionary shall be indirect).
        var fields = p.Arr(acro["Fields"]);
        Assert.Equal(7, fields.Count);
        Assert.All(fields, f => Assert.IsType<Scan.PRef>(f));
        Assert.Equal(7, fields.Cast<Scan.PRef>().Select(r => r.Number).Distinct().Count());

        // A root field has no ancestor: no Parent, and no field lists it as a kid.
        var kidRefs = p.RootFields().SelectMany(f => f.Dict!["Kids"] is null
            ? []
            : p.Arr(f.Dict["Kids"]).Cast<Scan.PRef>().Select(r => r.Number)).ToHashSet();
        foreach (var field in p.RootFields())
        {
            Assert.Null(field.Dict!["Parent"]);
            Assert.DoesNotContain(field.Number, kidRefs);
        }

        // Every widget of the file is a field or a kid of one, so the form holds all eight widgets.
        Assert.Equal(8, p.Widgets().Count);
        var reachable = p.RootFields().Select(f => f.Number).Concat(kidRefs).ToHashSet();
        Assert.All(p.Widgets(), w => Assert.Contains(w.Number, reachable));
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_2_12_7_3_NeedAppearancesIsFalseBecauseEveryVisibleWidgetHasAnAppearance(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        // The construct: the key is written, as the boolean false.
        Assert.False(Assert.IsType<bool>(p.AcroForm()["NeedAppearances"]));
        // Without a claim the file is PDF 2.0, where Table 224 deprecates the key, and it is written as false (the #325 row).
        // PDF/A-2 files are PDF 1.7 and allow false or absent.
        Assert.StartsWith(claim == PdfConformance.None ? "%PDF-2.0" : "%PDF-1.7", p.Header, StringComparison.Ordinal);

        // 32000-2 12.7.3: a writer that has not given every visible widget an appearance shall write true. Here every
        // widget has an AP with an N, so false is the value the clause allows; ISO 19005-2 6.4.1 needs false or absent.
        foreach (var widget in p.Widgets())
        {
            var rect = p.Nums(widget.Dict!["Rect"]);
            Assert.True(rect[2] > rect[0] && rect[3] > rect[1], "a visible widget");
            var ap = p.Dict(widget.Dict["AP"]);
            Assert.NotNull(ap["N"]);
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso19005_2_6_4_AWidgetAndAFieldHaveNoActionAndTheFormHasNoXfa(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        // The construct: eight widgets and seven root fields to look at.
        Assert.Equal(8, p.Widgets().Count);
        Assert.Equal(7, p.RootFields().Count);

        // 6.4.1 (and 6.5.2): no A or AA on a widget, no AA on a field. 6.4.2: no XFA in the form, no NeedsRendering in the catalog.
        foreach (var widget in p.Widgets().Concat(p.RootFields()))
        {
            Assert.False(widget.Dict!.Has("A"), $"object {widget.Number} has /A");
            Assert.False(widget.Dict.Has("AA"), $"object {widget.Number} has /AA");
        }

        Assert.False(p.AcroForm().Has("XFA"));
        Assert.False(p.Catalog.Has("NeedsRendering"));
        Assert.False(p.Catalog.Has("AA"));
        Assert.All(p.Objects.Where(o => o.Dict?.Name("Type") == "Page"), page => Assert.False(page.Dict!.Has("AA")));
        // The form has no CO: 12.7.3 requires it only when a field has an additional-actions C entry, and none has AA.
        Assert.False(p.AcroForm().Has("CO"));
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_2_DefaultResourcesNameTheFontOfEveryDefaultAppearance(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var acro = p.AcroForm();

        // The construct: DR holds a Font dictionary with the two names the appearances use.
        var fonts = p.Dict(p.Dict(acro["DR"])["Font"]);
        Assert.Equal(["Helv", "ZaDb"], fonts.Entries.Select(e => e.Key).Order().ToArray());
        Assert.Equal("Helvetica", p.Dict(fonts["Helv"]).Name("BaseFont"));
        Assert.Equal("ZapfDingbats", p.Dict(fonts["ZaDb"]).Name("BaseFont"));

        // Every font name a DA selects is in DR (12.7.3.3), and so is every font the appearance streams select.
        var daStrings = new List<byte[]>();
        // Every field dictionary's DA, a radio group's (on the parent, which is not a widget) included.
        daStrings.AddRange(p.Objects.Select(o => o.Dict?["DA"]).OfType<Scan.PStr>().Select(s => s.Bytes));
        // The text field's, the two choice fields' and the radio parent's, then the form's own.
        Assert.Equal(4, daStrings.Count);
        daStrings.Add(Assert.IsType<Scan.PStr>(acro["DA"]).Bytes);
        foreach (var da in daStrings)
        {
            var font = Encoding.Latin1.GetString(da).Split(' ')[0].TrimStart('/');
            Assert.Contains(font, fonts.Entries.Select(e => e.Key));
        }

        foreach (var widget in p.Widgets())
        {
            foreach (var stream in NormalAppearances(p, widget.Dict!).Values)
            {
                var resources = p.Dict(stream.Dict!["Resources"]);
                var used = FontsSelected(stream).Select(f => f.Font).ToHashSet();
                var declared = resources["Font"] is { } f ? p.Dict(f).Entries.Select(e => e.Key).ToHashSet() : [];
                foreach (var name in used)
                    Assert.Contains(name, declared);
                // 12.7.3.3: the resources come from DR, so a name in an appearance resolves to the DR object.
                foreach (var (key, value) in declared.Select(k => (k, p.Dict(resources["Font"])[k])))
                    Assert.Equal(fonts[key], value);
            }
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_3_3_TheDefaultAppearanceOfVariableTextIsOneFontOperatorAndTextStateOperators(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var allowed = new HashSet<string> { "Tf", "g", "G", "rg", "RG", "k", "K", "Tc", "Tw", "Tz", "TL", "Tr", "Ts", "Tm" };

        // The construct: the text field and both choice fields carry a DA, and so does the form.
        var das = new List<(string Owner, byte[] Da)> { ("AcroForm", Assert.IsType<Scan.PStr>(p.AcroForm()["DA"]).Bytes) };
        foreach (var name in new[] { "text", "combo", "list" })
            das.Add((name, Assert.IsType<Scan.PStr>(p.FieldNamed(name).Dict!["DA"]).Bytes));
        Assert.Equal(4, das.Count);

        foreach (var (owner, da) in das)
        {
            var tokens = Encoding.Latin1.GetString(da).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var tf = Array.IndexOf(tokens, "Tf");
            // 12.7.3.3: at least a Tf with a font name then a size, at most one Tm, only operators a text object allows.
            Assert.True(tf == 2, $"{owner}: Tf is at token {tf} in '{Encoding.Latin1.GetString(da)}'");
            Assert.StartsWith("/", tokens[0]);
            Assert.True(double.TryParse(tokens[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _), $"{owner}: size '{tokens[1]}'");
            Assert.True(tokens.Count(t => t == "Tm") <= 1);
            Assert.All(tokens.Where(t => t.Length > 0 && char.IsLetter(t[0])), t => Assert.Contains(t, allowed));
        }

        // The size in the field's DA is the FormFieldOptions.FontSize, 12, and the form default is the auto size 0.
        Assert.Equal("/Helv 12 Tf 0 g", Encoding.Latin1.GetString(Assert.IsType<Scan.PStr>(p.FieldNamed("text").Dict!["DA"]).Bytes));
        Assert.Equal("/Helv 0 Tf 0 g", Encoding.Latin1.GetString(das[0].Da));
    }

    // ── 12.7.3.1: the field dictionary ──────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_3_1_EveryTerminalFieldHasAFieldTypeAndParentAndKidsAgree(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);

        // The construct: widgets of each field type, and one non-terminal parent with kids.
        var types = p.Widgets().Select(w => InheritedFieldType(p, w.Dict!).Name("FT")).ToList();
        Assert.Equal(["Btn", "Btn", "Btn", "Btn", "Btn", "Ch", "Ch", "Tx"], types.Order().ToArray());

        // Every terminal field has a type, here or by inheritance (Table 220: FT is required for terminal fields, inheritable).
        Assert.All(types, t => Assert.Contains(t, new[] { "Tx", "Btn", "Ch", "Sig" }));

        // Parent is required when a field or widget is a child, and absent otherwise; the parent's Kids lists it.
        var radio = p.FieldNamed("radio");
        var kids = p.Arr(radio.Dict!["Kids"]).Cast<Scan.PRef>().ToList();
        Assert.Equal(2, kids.Count);
        foreach (var kid in kids)
        {
            var dict = p.Get(kid.Number).Dict!;
            Assert.Equal(radio.Number, Assert.IsType<Scan.PRef>(dict["Parent"]).Number);
            Assert.Null(dict["FT"]);
            Assert.Null(dict["T"]);
        }

        foreach (var w in p.Widgets().Where(w => !kids.Any(k => k.Number == w.Number)))
        {
            Assert.Null(w.Dict!["Parent"]);
            Assert.Null(w.Dict["Kids"]);
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_3_1_FieldFlagsNameOneKindOfButtonAndSetOnlyTheDefaultBits(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        const long noToggle = 1 << 14, radio = 1 << 15, push = 1 << 16, combo = 1 << 17;
        long Ff(string name) => long.Parse(Assert.IsType<Scan.PNum>(p.FieldNamed(name).Dict!["Ff"]).Raw);

        Assert.Equal(0, Ff("text"));
        Assert.Equal(0, Ff("checkOn"));
        Assert.Equal(0, Ff("checkOff"));
        // 12.7.4.2.4: a radio group sets Radio and NoToggleToOff and clears Pushbutton.
        Assert.Equal(radio | noToggle, Ff("radio"));
        Assert.Equal(push, Ff("push"));
        Assert.Equal(combo, Ff("combo"));
        Assert.Equal(0, Ff("list"));

        // 12.7.4.2.3: a check box has both Pushbutton and Radio clear; 12.7.4.2.4: Radio only when Pushbutton is clear.
        foreach (var name in new[] { "checkOn", "checkOff" })
            Assert.Equal(0, Ff(name) & (radio | push));
        Assert.Equal(0, Ff("radio") & push);
    }

    [Fact]
    public void Iso32000_1_12_7_3_1_TheReadOnlyRequiredAndMultilineOptionsSetTheirOwnBitsOnly()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.AddTextField(page, "t", Box(700), "v", new FormFieldOptions { ReadOnly = true, Required = true, Multiline = true });
        doc.AddCheckBox(page, "c", Box(660), false, new FormFieldOptions { ReadOnly = true, Required = true, Multiline = true });
        doc.AddPushButton(page, "b", Box(620), "Go", new FormFieldOptions { ReadOnly = true, Required = true, Multiline = true });
        doc.AddChoiceField(page, "ch", Box(580), ["a"], "a", true, new FormFieldOptions { ReadOnly = true, Required = true, Multiline = true });
        var p = Scan.Parse(Save(doc));

        long Ff(string n) => long.Parse(Assert.IsType<Scan.PNum>(p.FieldNamed(n).Dict!["Ff"]).Raw);
        // Table 221: ReadOnly is bit 1 and Required bit 2. Table 228: Multiline is bit 13 and applies to a text field only.
        Assert.Equal(1 + 2 + (1 << 12), Ff("t"));
        Assert.Equal(1 + 2, Ff("c"));
        Assert.Equal(1 + (1 << 16), Ff("b"));
        Assert.Equal(1 + 2 + (1 << 17), Ff("ch"));
    }

    // ── 12.7.4.2: button fields ─────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_2_2_APushButtonRetainsNoValue(PdfConformance claim)
    {
        var push = Parsed(claim, AllKinds).FieldNamed("push").Dict!;

        // The construct: a Btn with the Pushbutton flag.
        Assert.Equal("Btn", push.Name("FT"));
        Assert.NotEqual(0, long.Parse(Assert.IsType<Scan.PNum>(push["Ff"]).Raw) & (1 << 16));
        // 12.7.4.2.2: a push button shall not use V and DV.
        Assert.False(push.Has("V"));
        Assert.False(push.Has("DV"));
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_2_3_ACheckBoxValueIsTheStateNameItsAppearanceSelects(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        foreach (var (name, state) in new[] { ("checkOn", "Yes"), ("checkOff", "Off") })
        {
            var w = p.FieldNamed(name).Dict!;

            // The construct: AP/N is a subdictionary with the on and off states.
            var states = p.Dict(p.Dict(w["AP"])["N"]);
            Assert.Equal(["Off", "Yes"], states.Entries.Select(e => e.Key).Order().ToArray());

            // 12.7.4.2.3: V is a name that selects the appearance, Off is the off state and Yes the on state.
            Assert.Equal(state, Assert.IsType<Scan.PName>(w["V"]).Text);
            Assert.Equal(state, Assert.IsType<Scan.PName>(w["AS"]).Text);
            Assert.Equal("Btn", w.Name("FT"));
        }
    }

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_2_4_ARadioGroupHoldsOneWidgetPerButtonAndItsValueNamesTheOnButton(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        var group = p.FieldNamed("radio").Dict!;
        var kids = p.Arr(group["Kids"]).Cast<Scan.PRef>().Select(r => p.Get(r.Number).Dict!).ToList();

        // The construct: a group with two buttons A and B, B selected.
        Assert.Equal(2, kids.Count);
        Assert.Equal("B", Assert.IsType<Scan.PName>(group["V"]).Text);

        // Each kid's appearance subdictionary names its export value and Off, and AS selects the one V names.
        Assert.Equal(["A", "B"], kids.Select(k => p.Dict(p.Dict(k["AP"])["N"]).Entries.Select(e => e.Key).Single(key => key != "Off")).ToArray());
        Assert.Equal(["Off", "B"], kids.Select(k => Assert.IsType<Scan.PName>(k["AS"]).Text).ToArray());
        // Subtype Widget and the kid's Parent are the entries 12.5.6.19 asks for a child widget.
        Assert.All(kids, k => Assert.Equal("Widget", k.Name("Subtype")));
    }

    // ── 12.7.4.4: choice fields ─────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ClaimData))]
    public void Iso32000_1_12_7_4_4_AChoiceFieldHasTextStringOptionsAValueFromThemAndTheComboFlag(PdfConformance claim)
    {
        var p = Parsed(claim, AllKinds);
        foreach (var (name, selected, isCombo) in new[] { ("combo", "y", true), ("list", "x", false) })
        {
            var w = p.FieldNamed(name).Dict!;
            // The construct: FT Ch with an Opt array of two text strings.
            Assert.Equal("Ch", w.Name("FT"));
            var opt = p.Arr(w["Opt"]);
            Assert.Equal(["x", "y"], opt.Select(o => Decode(Assert.IsType<Scan.PStr>(o))).ToArray());

            // 12.7.4.4: V is a text string naming the selected item as the Opt array gives it; Combo is bit 18.
            var v = Decode(Assert.IsType<Scan.PStr>(w["V"]));
            Assert.Equal(selected, v);
            Assert.Contains(v, opt.Select(o => Decode((Scan.PStr)o!)));
            Assert.Equal(isCombo, (long.Parse(Assert.IsType<Scan.PNum>(w["Ff"]).Raw) & (1 << 17)) != 0);
            // The flags that make a choice field editable or multiple are not set.
            Assert.Equal(0, long.Parse(((Scan.PNum)w["Ff"]!).Raw) & ((1 << 18) | (1 << 19) | (1 << 21)));
        }
    }

    // ── Gaps found in the field dictionary ──────────────────────────────────────────────────

    [Theory]
    [InlineData("text")]
    [InlineData("check")]
    [InlineData("choice")]
    [InlineData("push")]
    [InlineData("radio")]
    public void Iso32000_1_12_7_3_2_APartialFieldNameHasNoPeriod(string kind)
    {
        // The construct: the name a.b, whose period would make a reader see the child b of a field a.
        foreach (var name in new[] { "a.b", ".", "a.", ".b" })
        {
            var doc = NewDocument(PdfConformance.None);
            var page = doc.AddPage();
            var ex = Assert.Throws<ArgumentException>(() =>
            {
                switch (kind)
                {
                    case "text":
                        doc.AddTextField(page, name, Box(700), "v");
                        break;
                    case "check":
                        doc.AddCheckBox(page, name, Box(700));
                        break;
                    case "choice":
                        doc.AddChoiceField(page, name, Box(700), ["x"], "x");
                        break;
                    case "push":
                        doc.AddPushButton(page, name, Box(700), "Go");
                        break;
                    default:
                        doc.AddRadioButtonGroup(name, [new RadioOption(page, Box(700), "A")], "A");
                        break;
                }
            });
            Assert.Equal("name", ex.ParamName);

            // The refusal reserved nothing: the same call with a name without a period saves, and /T is that name.
            switch (kind)
            {
                case "text":
                    doc.AddTextField(page, "ab", Box(700), "v");
                    break;
                case "check":
                    doc.AddCheckBox(page, "ab", Box(700));
                    break;
                case "choice":
                    doc.AddChoiceField(page, "ab", Box(700), ["x"], "x");
                    break;
                case "push":
                    doc.AddPushButton(page, "ab", Box(700), "Go");
                    break;
                default:
                    doc.AddRadioButtonGroup("ab", [new RadioOption(page, Box(700), "A")], "A");
                    break;
            }
            var p = Scan.Parse(Save(doc));
            Assert.Equal("ab", Decode(Assert.IsType<Scan.PStr>(p.FieldNamed("ab").Dict!["T"])));
        }
    }

    [Fact]
    public void Iso32000_1_12_7_4_2_4_PinsTodayARadioValueThatNamesNoButtonIsWrittenAndNoButtonIsOn()
    {
        var p = SaveOrRefusal((d, page) => d.AddRadioButtonGroup(
            "rg", [new RadioOption(page, Box(700), "A"), new RadioOption(page, Box(660), "B")], "Z"));

        Assert.NotNull(p);
        var group = p.FieldNamed("rg").Dict!;
        var kids = p.Arr(group["Kids"]).Cast<Scan.PRef>().Select(r => p.Get(r.Number).Dict!).ToList();
        // V names a state Z that neither kid's appearance subdictionary has, and every kid is Off.
        Assert.Equal("Z", Assert.IsType<Scan.PName>(group["V"]).Text);
        Assert.All(kids, k => Assert.Equal("Off", Assert.IsType<Scan.PName>(k["AS"]).Text));
        Assert.All(kids, k => Assert.DoesNotContain("Z", p.Dict(p.Dict(k["AP"])["N"]).Entries.Select(e => e.Key)));
    }

    [Fact(Skip = "Gap #783: a radio group whose selected export value names no button is written with V naming a state no button has (ISO 32000-2, 12.7.5.2.4: the value of the V key shall also be the value of the AS key; the no-claim file is PDF 2.0). The outcome #783 asks for: the call is refused, or the parent's V equals the AS of a kid.")]
    public void Iso32000_1_12_7_4_2_4_ARadioValueNamesTheButtonThatIsOn()
    {
        var p = SaveOrRefusal((d, page) => d.AddRadioButtonGroup(
            "rg", [new RadioOption(page, Box(700), "A"), new RadioOption(page, Box(660), "B")], "Z"));
        if (p is null)
            return; // the refusal #783 proposes

        var group = p.FieldNamed("rg").Dict!;
        var v = Assert.IsType<Scan.PName>(group["V"]).Text;
        var states = p.Arr(group["Kids"]).Cast<Scan.PRef>().Select(r => Assert.IsType<Scan.PName>(p.Get(r.Number).Dict!["AS"]).Text).ToList();
        Assert.Contains(v, states);
    }

    [Fact]
    public void Iso32000_1_12_7_4_2_4_PinsTodayARadioGroupWithNoSelectionSetsNoToggleToOff()
    {
        var p = SaveOrRefusal((d, page) => d.AddRadioButtonGroup(
            "rg", [new RadioOption(page, Box(700), "A"), new RadioOption(page, Box(660), "B")]));

        Assert.NotNull(p);
        var group = p.FieldNamed("rg").Dict!;
        var kids = p.Arr(group["Kids"]).Cast<Scan.PRef>().Select(r => p.Get(r.Number).Dict!).ToList();
        // NoToggleToOff (bit 15) is set, V is Off and no button is on.
        Assert.NotEqual(0, long.Parse(Assert.IsType<Scan.PNum>(group["Ff"]).Raw) & (1 << 14));
        Assert.Equal("Off", Assert.IsType<Scan.PName>(group["V"]).Text);
        Assert.All(kids, k => Assert.Equal("Off", Assert.IsType<Scan.PName>(k["AS"]).Text));
    }

    [Fact(Skip = "Gap #773: a radio group with no selection is written with NoToggleToOff set and every button off (ISO 32000-1, Table 226: if NoToggleToOff is set, exactly one button shall be selected at all times).")]
    public void Iso32000_1_12_7_4_2_4_NoToggleToOffNeedsExactlyOneButtonOn()
    {
        var p = SaveOrRefusal((d, page) => d.AddRadioButtonGroup(
            "rg", [new RadioOption(page, Box(700), "A"), new RadioOption(page, Box(660), "B")]));
        if (p is null)
            return;

        var group = p.FieldNamed("rg").Dict!;
        var on = p.Arr(group["Kids"]).Cast<Scan.PRef>().Count(r => Assert.IsType<Scan.PName>(p.Get(r.Number).Dict!["AS"]).Text != "Off");
        var noToggleToOff = (long.Parse(Assert.IsType<Scan.PNum>(group["Ff"]).Raw) & (1 << 14)) != 0;
        Assert.True(!noToggleToOff || on == 1, $"NoToggleToOff set with {on} buttons on");
    }

    [Fact]
    public void Iso32000_1_12_7_4_3_PinsTodayALineBreakInTheValueOfASingleLineFieldIsWritten()
    {
        var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "a\nb"));

        Assert.NotNull(p);
        var w = p.Widgets().Single().Dict!;
        // Multiline (bit 13) is clear and the value holds a line feed.
        Assert.Equal(0, long.Parse(Assert.IsType<Scan.PNum>(w["Ff"]).Raw) & (1 << 12));
        Assert.Equal("a\nb", Decode(Assert.IsType<Scan.PStr>(w["V"])));
    }

    [Fact(Skip = "Gap #774: a text field whose Multiline flag is clear is written with a line break in its value (ISO 32000-1, Table 228: if Multiline is clear the text shall be restricted to a single line, and 12.7.4.3: a conforming file shall obey the usage guidelines in Table 228). The test names LF, VT, FF, CR, NEL, LS and PS.")]
    public void Iso32000_1_12_7_4_3_ASingleLineFieldHoldsNoLineBreak()
    {
        var failures = new List<string>();
        foreach (var c in new[] { '\n', '\u000B', '\u000C', '\r', '\u0085', '\u2028', '\u2029' })
        {
            var p = SaveOrRefusal((d, page) => d.AddTextField(page, "t", Box(700), "a" + c + "b"));
            if (p is null)
                continue;
            var w = p.Widgets().Single().Dict!;
            var multiline = (long.Parse(Assert.IsType<Scan.PNum>(w["Ff"]).Raw) & (1 << 12)) != 0;
            if (!multiline && Decode(Assert.IsType<Scan.PStr>(w["V"])).Contains(c))
                failures.Add($"U+{(int)c:X4}");
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("q")]
    [InlineData("X")]
    [InlineData("")]
    [InlineData("x ")]
    public void Iso32000_1_12_7_4_4_AChoiceValueThatIsNotAnOptionIsRefused(string selected)
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var ex = Assert.Throws<ArgumentException>(() => doc.AddChoiceField(page, "c", Box(700), ["x", "y"], selected));
        Assert.Equal("selected", ex.ParamName);
        // No option can match a value: refused as well.
        Assert.Equal("selected", Assert.Throws<ArgumentException>(() => doc.AddChoiceField(page, "c", Box(700), [], selected)).ParamName);

        // The refusal reserved no name.
        doc.AddChoiceField(page, "c", Box(700), ["x", "y"], "y");
        var p = Scan.Parse(Save(doc));
        Assert.Equal("y", Decode(Assert.IsType<Scan.PStr>(p.FieldNamed("c").Dict!["V"])));
    }

    [Fact]
    public void Iso32000_1_12_7_4_4_AChoiceValueIsAnItemOfTheOptionArrayOrAbsent()
    {
        // The construct: no options and no selection. V is absent (default null, no item selected).
        var none = SaveOrRefusal((d, page) => d.AddChoiceField(page, "c", Box(700), [], null));
        Assert.NotNull(none);
        var w = none.Widgets().Single().Dict!;
        Assert.Empty(none.Arr(w["Opt"]));
        Assert.False(w.Entries.Any(e => e.Key == "V"), "V is written for a field with no option");

        // Options and no selection: V is the first option, as before. An option is its own V, whichever it is.
        var first = SaveOrRefusal((d, page) => d.AddChoiceField(page, "c", Box(700), ["x", "y"], null));
        Assert.NotNull(first);
        Assert.Equal("x", Decode(Assert.IsType<Scan.PStr>(first.Widgets().Single().Dict!["V"])));
        var second = SaveOrRefusal((d, page) => d.AddChoiceField(page, "c", Box(700), ["x", "y"], "y"));
        Assert.NotNull(second);
        Assert.Equal("y", Decode(Assert.IsType<Scan.PStr>(second.Widgets().Single().Dict!["V"])));
    }

    [Fact]
    public void Iso32000_1_12_7_3_2_NoTwoFieldsShareAName()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        doc.AddTextField(page, "n", Box(700), "v");

        // The construct: a second field of each kind with the same name, and a field named like the signature field, are refused.
        Assert.Throws<ArgumentException>(() => doc.AddTextField(page, "n", Box(660), "w"));
        Assert.Throws<ArgumentException>(() => doc.AddCheckBox(page, "n", Box(620)));
        Assert.Throws<ArgumentException>(() => doc.AddChoiceField(page, "n", Box(580), ["a"]));
        Assert.Throws<ArgumentException>(() => doc.AddPushButton(page, "n", Box(540), "Go"));
        Assert.Throws<ArgumentException>(() => doc.AddRadioButtonGroup("n", [new RadioOption(page, Box(500), "A")]));
        Assert.Throws<ArgumentException>(() => doc.AddTextField(page, "Signature1", Box(460), "x"));

        var p = Scan.Parse(Save(doc));
        Assert.Equal("n", Decode(Assert.IsType<Scan.PStr>(Assert.Single(p.RootFields()).Dict!["T"])));
    }

    [Fact(Skip = "Gap #325: the no-claim form file is PDF 2.0 and writes /NeedAppearances false, a key ISO 32000-2 deprecates (Table 224, clause 0.3: a deprecated feature should not be written). #325 stops writing the keys 2.0 deprecates under a 2.0 header.")]
    public void Iso32000_2_12_7_3_NeedAppearancesIsAbsentFromAPdf20File()
    {
        var p = Parsed(PdfConformance.None, AllKinds);

        Assert.StartsWith("%PDF-2.0", p.Header, StringComparison.Ordinal);
        Assert.False(p.AcroForm().Has("NeedAppearances"));
    }
}
