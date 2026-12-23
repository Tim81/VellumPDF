// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.Signing;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A radio group whose export values cannot all be names keeps them in <c>/Opt</c> and names each
/// button's on state by its position (#740; ISO 32000-2, Table 230).
/// </summary>
public sealed class RadioExportValueTests
{
    private const long NoToggleToOff = 1 << 14;
    private const string Cjk = "\u6F22";

    private static readonly PdfConformance[] PdfA =
        [PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a];

    private static RadioOption Option(PdfPage page, int i, string value) =>
        new(page, new PdfRectangle(72, 400 - 30 * i, 92, 420 - 30 * i), value);

    private static PdfDocument Group(PdfConformance claim, string[] values, int selected) =>
        FormTagging.ForUa1(Untagged(claim, values, selected), [.. values.Select(v => ("r", (string?)v))]);

    private static PdfDocument Untagged(PdfConformance claim, string[] values, int selected)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        doc.AddRadioButtonGroup(
            "r", [.. values.Select((v, i) => Option(page, i, v))], selected < 0 ? null : values[selected]);
        return doc;
    }

    private sealed record State(string[]? Opt, string V, string[] On, string[] As, long Flags);

    private static State Read(byte[] file)
    {
        var p = Scan.Parse(file);
        var field = p.FieldNamed("r").Dict!;
        var kids = p.Arr(field["Kids"]).Select(r => p.Dict(r)).ToList();
        return new State(
            field["Opt"] is null ? null : [.. p.Arr(field["Opt"]).Select(o => Decode(Assert.IsType<Scan.PStr>(o)))],
            field.Name("V")!,
            [.. kids.Select(k => p.Dict(p.Dict(k["AP"])["N"]).Entries.Select(e => e.Key).Single(n => n != "Off"))],
            [.. kids.Select(k => k.Name("AS")!)],
            field.Int("Ff")!.Value);
    }

    private static void AssertNumbered(State s, string[] values, int selected)
    {
        var positions = values.Select((_, i) => i.ToString(CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(values, s.Opt);
        Assert.Equal(positions, s.On);
        Assert.Equal(selected < 0 ? "Off" : positions[selected], s.V);
        Assert.Equal(positions.Select((n, i) => i == selected ? n : "Off"), s.As);
        Assert.Equal(selected < 0 ? 0 : NoToggleToOff, s.Flags & NoToggleToOff);
    }

    public static TheoryData<PdfConformance, string[], int> Triggers()
    {
        var data = new TheoryData<PdfConformance, string[], int>();
        foreach (var claim in Claims)
        {
            data.Add(claim, ["A", Cjk], 0);
            data.Add(claim, ["1", Cjk], 1);
            data.Add(claim, ["a\u0000b", "B"], 0);
            data.Add(claim, [Cjk, "\u5B57"], 1);
            data.Add(claim, ["\u0100", "B"], 1);
            data.Add(claim, ["\uFF2Fff", "B"], 0);
            data.Add(claim, [Cjk, "B"], -1);
        }

        foreach (var claim in PdfA)
        {
            data.Add(claim, [new string('a', 128), "B"], 1);
            data.Add(claim, [new string('\u00E9', 128), "B"], 0);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Triggers))]
    public void A_group_with_a_value_that_is_no_name_is_numbered(PdfConformance claim, string[] values, int selected)
    {
        AssertNumbered(Read(Save(Group(claim, values, selected))), values, selected);
    }

    [Theory]
    [InlineData(127, false)]
    [InlineData(128, true)]
    public void Under_pdfa_2b_the_limit_is_127_bytes(int length, bool numbered)
    {
        var value = new string('\u00E9', length);

        var s = Read(Save(Group(PdfConformance.PdfA2b, [value, "B"], 0)));

        Assert.Equal(numbered ? [value, "B"] : null, s.Opt);
        Assert.Equal(numbered ? "0" : value, s.V);
        Assert.Equal(numbered ? "0" : value, s.As[0]);
    }

    public static TheoryData<string[], string?> Missing() => new()
    {
        { ["", Cjk], null },
        { [Cjk, ""], null },
        { [Cjk, "B"], "" },
        { ["A", "B"], "" },
    };

    [Theory]
    [MemberData(nameof(Missing))]
    public void An_empty_value_is_refused_at_the_save(string[] values, string? addedAfterTheCall)
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = values.Select((v, i) => Option(page, i, v)).ToList();
        doc.AddRadioButtonGroup("r", list);
        if (addedAfterTheCall is not null)
            list.Add(Option(page, 2, addedAfterTheCall));

        Assert.Equal("value", Assert.Throws<ArgumentException>(() => Save(doc)).ParamName);
    }

    [Theory]
    [InlineData(Cjk)]
    [InlineData("A")]
    public void A_null_value_added_after_the_call_is_refused_at_the_save(string first)
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = new List<RadioOption> { Option(page, 0, first), Option(page, 1, "B") };
        doc.AddRadioButtonGroup("r", list);
        list.Add(Option(page, 2, null!));

        Assert.Equal("value", Assert.Throws<ArgumentNullException>(() => Save(doc)).ParamName);
    }

    [Fact]
    public void A_selected_value_repeated_after_the_call_turns_one_button_on()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = new List<RadioOption> { Option(page, 0, Cjk), Option(page, 1, "B") };
        doc.AddRadioButtonGroup("r", list, Cjk);
        list.Add(Option(page, 2, Cjk));

        AssertNumbered(Read(Save(doc)), [Cjk, "B", Cjk], 0);
    }

    // What AddRadioButtonGroup says not to do: without /Opt both buttons carry the state /V names.
    [Fact]
    public void A_selected_value_repeated_after_the_call_turns_both_buttons_on_without_Opt()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = new List<RadioOption> { Option(page, 0, "A"), Option(page, 1, "B") };
        doc.AddRadioButtonGroup("r", list, "A");
        list.Add(Option(page, 2, "A"));

        var s = Read(Save(doc));

        Assert.Null(s.Opt);
        Assert.Equal("A", s.V);
        Assert.Equal(["A", "Off", "A"], s.As);
    }

    [Fact]
    public void A_selected_value_removed_after_the_call_leaves_a_numbered_group_off()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = new List<RadioOption> { Option(page, 0, "A"), Option(page, 1, Cjk), Option(page, 2, "B") };
        doc.AddRadioButtonGroup("r", list, "A");
        list.RemoveAt(0);

        AssertNumbered(Read(Save(doc)), [Cjk, "B"], -1);
    }

    [Fact]
    public void A_selected_value_removed_after_the_call_leaves_other_groups_as_they_were()
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = new List<RadioOption> { Option(page, 0, "A"), Option(page, 1, "B") };
        doc.AddRadioButtonGroup("r", list, "A");
        list.RemoveAt(0);

        var s = Read(Save(doc));

        Assert.Null(s.Opt);
        Assert.Equal("A", s.V);
        Assert.Equal(["Off"], s.As);
        Assert.Equal(NoToggleToOff, s.Flags & NoToggleToOff);
    }

    private sealed class CountingList(RadioOption[] items) : IReadOnlyList<RadioOption>
    {
        internal int Reads { get; set; }

        public int Count => items.Length;

        public RadioOption this[int index]
        {
            get
            {
                Reads++;
                return items[index];
            }
        }

        public IEnumerator<RadioOption> GetEnumerator()
        {
            for (var i = 0; i < items.Length; i++)
                yield return this[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Theory]
    [InlineData(Cjk)]
    [InlineData("A")]
    public void The_save_reads_each_button_once(string first)
    {
        var doc = NewDocument(PdfConformance.None);
        var page = doc.AddPage();
        var list = new CountingList([Option(page, 0, first), Option(page, 1, "B")]);
        doc.AddRadioButtonGroup("r", list, "B");
        list.Reads = 0;

        Save(doc);

        Assert.Equal(2, list.Reads);
    }

    /// <summary>A list that breaks the ICollection contract: its Count and CopyTo are not its items.</summary>
    private sealed class MiscountingList(RadioOption[] items, int shortBy) : IReadOnlyList<RadioOption>, ICollection<RadioOption>
    {
        public int Count => items.Length - shortBy;

        public bool IsReadOnly => true;

        public RadioOption this[int index] => items[index];

        public IEnumerator<RadioOption> GetEnumerator() => ((IEnumerable<RadioOption>)items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

        public void CopyTo(RadioOption[] array, int arrayIndex)
        {
            // Throws when the count is right, so that each case breaks in one way only.
            if (shortBy == 0)
                throw new NotSupportedException();
            Array.Copy(items, 0, array, arrayIndex, Count);
        }

        public bool Contains(RadioOption item) => items.Contains(item);

        public void Add(RadioOption item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();

        public bool Remove(RadioOption item) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData(PdfConformance.None, 0)]
    [InlineData(PdfConformance.None, 1)]
    [InlineData(PdfConformance.PdfUA1, 0)]
    [InlineData(PdfConformance.PdfUA1, 1)]
    public void The_list_is_read_by_enumeration_alone(PdfConformance claim, int shortBy)
    {
        string[] values = ["A", "B", "D"];
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        RadioOption[] items = [.. values.Select((v, i) => Option(page, i, v))];
        doc.AddRadioButtonGroup("r", new MiscountingList(items, shortBy), "D");
        FormTagging.ForUa1(doc, [.. values.Select(v => ("r", (string?)v))]);

        Assert.Equal(Save(Group(claim, values, 2)), Save(doc));
    }

    // ── The save paths ──────────────────────────────────────────────────────────────────────

    public static TheoryData<PdfConformance, string> SavePaths()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in Claims)
        {
            foreach (var path in new[] { "plain", "async", "object streams", "linearized", "prepared", "signed" })
                data.Add(claim, path);
            // PDF/A forbids encryption (ISO 19005-2, 6.1.3), so those cells do not exist.
            if (claim is PdfConformance.None or PdfConformance.PdfUA1)
                data.Add(claim, "encrypted");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SavePaths))]
    public async Task Every_save_path_numbers_the_group(PdfConformance claim, string path)
    {
        // 128 bytes triggers under PDF/A only, so it shows that the path passes the claim on.
        string[] values = PdfA.Contains(claim) ? [new string('a', 128), "B"] : ["1", Cjk];
        var doc = Group(claim, values, 0);
        using var ms = new MemoryStream();
        byte[] file;
        switch (path)
        {
            case "async":
                await doc.SaveAsync(ms, TestContext.Current.CancellationToken);
                file = ms.ToArray();
                break;
            case "object streams":
                doc.UseObjectStreams = true;
                file = Save(doc);
                break;
            case "linearized":
                doc.Linearize = true;
                file = Save(doc);
                break;
            case "prepared":
                file = doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
                break;
            case "signed":
                doc.Sign(ms, new PdfSignatureSettings { Certificate = Certificate.Value, SigningTime = Pinned });
                file = ms.ToArray();
                break;
            case "encrypted":
                doc.Encrypt(new Encryption.PdfEncryptionSettings { UserPassword = "u", OwnerPassword = "o" });
                file = Decrypted(Save(doc));
                break;
            default:
                file = Save(doc);
                break;
        }

        AssertNumbered(Read(file), values, 0);
    }

    private static byte[] Decrypted(byte[] encrypted)
    {
        using var dir = new TempDir();
        var input = dir.Path("in.pdf");
        var output = dir.Path("out.pdf");
        File.WriteAllBytes(input, encrypted);
        if (!TestSupport.ExternalTool.TryRun("qpdf", ["--password=u", "--decrypt", input, output], out var exit, out _, out var stderr, out _))
            TestSupport.OracleGate.Unavailable("qpdf");
        Assert.True(exit == 0, stderr);
        return File.ReadAllBytes(output);
    }

    // ── Tagged documents (#834) ─────────────────────────────────────────────────────────────

    private static PdfDocument Tagged(PdfConformance claim, string export)
    {
        var doc = Untagged(claim, ["A", Cjk], -1);
        var form = new PdfStructElem("Form") { AltText = claim == PdfConformance.PdfUA1 ? "r" : null };
        form.AddFormFieldReference("r", export);
        doc.RegisterStructElem(form);
        // The other button, which PDF/UA-1 also asks to be referenced.
        return FormTagging.ForUa1(doc, ("r", "A"));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void A_form_field_reference_names_a_numbered_button_by_its_export_value(PdfConformance claim)
    {
        var p = Scan.Parse(Save(Tagged(claim, Cjk)));

        var objr = p.KidDict(Assert.Single(p.Kids(p.ElemsOf("Form")[0])));
        var kids = p.Arr(p.FieldNamed("r").Dict!["Kids"]);
        Assert.Equal(StructureKidSupport.Ref(kids[1]), StructureKidSupport.Ref(objr["Obj"]));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void A_form_field_reference_by_position_is_refused(PdfConformance claim)
    {
        var doc = Tagged(claim, "0");

        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    // ── Other readers of the file ───────────────────────────────────────────────────────────

    public static TheoryData<PdfConformance, string> Oracles()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in Claims)
        {
            foreach (var kind in new[] { "cjk", "null", "best-fit off", "128 bytes" })
            {
                if (kind != "128 bytes" || PdfA.Contains(claim))
                    data.Add(claim, kind);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Oracles))]
    public void A_numbered_group_passes_qpdf_and_adds_no_veraPDF_failure(PdfConformance claim, string kind)
    {
        string[] values = kind switch
        {
            "cjk" => [Cjk, "\u5B57"],
            "null" => ["a\u0000b", "B"],
            "best-fit off" => ["\uFF2Fff", "B"],
            _ => [new string('a', 128), "B"],
        };
        var file = Save(Group(claim, values, 0));

        AssertNumbered(Read(file), values, 0);
        QpdfChecks(file);
        if (claim != PdfConformance.None)
            Assert.Equal(Failed(claim, Save(Group(claim, ["A", "B"], 0))), Failed(claim, file));
    }
}
