// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Forms;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The Add field methods check their arguments before they reserve a name (#830) and refuse a null
/// input at the call (#669). A refused call leaves the document as it was.
/// </summary>
public sealed class FormFieldArgumentCheckTests
{
    private static readonly DateTimeOffset Pinned = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    private static PdfRectangle Box(double y) => new(72, y, 272, y + 20);

    private static RadioOption Button(PdfPage page, string export) => new(page, Box(600), export);

    private enum Kind { Text, CheckBox, Choice, Radio, Push }

    private sealed record Refusal(Kind Kind, Type Exception, string ParamName, Action<PdfDocument, PdfPage> Call);

    private static Refusal Radio(Type exception, Func<PdfPage, RadioOption[]> options) =>
        new(Kind.Radio, exception, "options", (d, p) => d.AddRadioButtonGroup("F", options(p)));

    private static Refusal Choice(params string?[] options) =>
        new(Kind.Choice, typeof(ArgumentNullException), "options",
            (d, p) => d.AddChoiceField(p, "F", Box(700), options!));

    private static readonly Dictionary<string, Refusal> Refusals = new(StringComparer.Ordinal)
    {
        ["text-value-null"] = new(Kind.Text, typeof(ArgumentNullException), "value",
            (d, p) => d.AddTextField(p, "F", Box(700), null!)),
        ["text-rect-null"] = new(Kind.Text, typeof(ArgumentNullException), "rect",
            (d, p) => d.AddTextField(p, "F", null!)),
        ["checkbox-rect-null"] = new(Kind.CheckBox, typeof(ArgumentNullException), "rect",
            (d, p) => d.AddCheckBox(p, "F", null!)),
        ["push-caption-null"] = new(Kind.Push, typeof(ArgumentNullException), "caption",
            (d, p) => d.AddPushButton(p, "F", Box(700), null!)),
        ["choice-null-first"] = Choice(null, "b"),
        ["choice-null-later"] = Choice("a", null),
        ["choice-null-only"] = Choice([null]),
        ["choice-null-with-selected"] = new(Kind.Choice, typeof(ArgumentNullException), "options",
            (d, p) => d.AddChoiceField(p, "F", Box(700), ["a", null!], "a")),
        ["radio-default-struct"] = Radio(typeof(ArgumentNullException), _ => new RadioOption[1]),
        ["radio-rect-null"] = Radio(typeof(ArgumentNullException), p => [new RadioOption(p, null!, "A")]),
        ["radio-page-null-first"] = Radio(typeof(ArgumentNullException), _ => [Button(null!, "A")]),
        ["radio-page-null-later"] = Radio(typeof(ArgumentNullException), p => [Button(p, "A"), Button(null!, "B")]),
        ["radio-export-null"] = Radio(typeof(ArgumentNullException), p => [Button(p, "A"), Button(p, null!)]),
        ["radio-export-off"] = Radio(typeof(ArgumentException), p => [Button(p, "A"), Button(p, "Off")]),
        ["radio-export-repeated"] = Radio(typeof(ArgumentException), p => [Button(p, "A"), Button(p, "A")]),
        ["radio-export-null-twice"] = Radio(typeof(ArgumentException), p => [Button(p, null!), Button(p, null!)]),
        // A null is reported at the call, also where the save would have met the empty value first.
        ["radio-empty-and-null-page"] = Radio(typeof(ArgumentNullException), _ => [Button(null!, "")]),
    };

    [Theory]
    [InlineData("Rect")]
    [InlineData("ExportValue")]
    [InlineData("Page")]
    public void The_message_names_the_index_of_the_button_with_the_null_member(string member)
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        var bad = member switch
        {
            "Rect" => new RadioOption(page, null!, "C"),
            "ExportValue" => new RadioOption(page, Box(600), null!),
            _ => new RadioOption(null!, Box(600), "C"),
        };

        var ex = Assert.Throws<ArgumentNullException>(
            () => doc.AddRadioButtonGroup("F", [Button(page, "A"), Button(page, "B"), bad]));

        Assert.StartsWith($"The button at index 2 has a null {member}.", ex.Message, StringComparison.Ordinal);
    }

    private static void AddValid(PdfDocument doc, PdfPage page, Kind kind)
    {
        switch (kind)
        {
            case Kind.Text: doc.AddTextField(page, "F", Box(700), "v"); break;
            case Kind.CheckBox: doc.AddCheckBox(page, "F", Box(700), true); break;
            case Kind.Choice: doc.AddChoiceField(page, "F", Box(700), ["a", "b"], "b"); break;
            case Kind.Radio: doc.AddRadioButtonGroup("F", [Button(page, "A")], "A"); break;
            default: doc.AddPushButton(page, "F", Box(700), "Go"); break;
        }
    }

    private static PdfDocument NewDocument() => new() { Timestamp = Pinned, DocumentId = PinnedId };

    private static byte[] Save(PdfDocument doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    public static TheoryData<string> RefusalNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Refusals.Keys)
            data.Add(name);
        return data;
    }

    [Theory]
    [MemberData(nameof(RefusalNames))]
    public void A_refused_call_leaves_the_fields_and_names_as_they_were(string id)
    {
        var refusal = Refusals[id];
        using var doc = NewDocument();
        var page = doc.AddPage();

        var ex = (ArgumentException)Assert.Throws(refusal.Exception, () => refusal.Call(doc, page));
        Assert.Equal(refusal.ParamName, ex.ParamName);

        AddValid(doc, page, refusal.Kind);
        doc.AddCheckBox(page, "G", Box(660));

        using var untouched = NewDocument();
        var other = untouched.AddPage();
        AddValid(untouched, other, refusal.Kind);
        untouched.AddCheckBox(other, "G", Box(660));

        Assert.Equal(Save(untouched), Save(doc));
    }

    [Fact]
    public void A_document_saved_after_refused_calls_passes_qpdf()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        Assert.Throws<ArgumentException>(() => doc.AddRadioButtonGroup("F", [Button(page, "Off")]));
        AddValid(doc, page, Kind.Radio);

        ConformanceAuditG1Support.QpdfChecks(Save(doc));
    }

    [Fact]
    public void A_taken_name_is_reported_before_a_null_or_bad_element()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        doc.AddCheckBox(page, "F", Box(700));

        Action[] calls =
        [
            () => doc.AddTextField(page, "F", Box(660), null!),
            () => doc.AddChoiceField(page, "F", Box(660), ["a", null!]),
            () => doc.AddRadioButtonGroup("F", [Button(null!, "A")]),
            () => doc.AddRadioButtonGroup("F", [Button(page, "Off")]),
        ];
        foreach (var call in calls)
        {
            var ex = Assert.Throws<ArgumentException>(call);
            Assert.Equal("name", ex.ParamName);
        }
    }

    [Theory]
    [InlineData("Text")]
    [InlineData("CheckBox")]
    [InlineData("Choice")]
    [InlineData("Radio")]
    [InlineData("Push")]
    public void A_name_already_added_is_refused(string kind)
    {
        var member = Enum.Parse<Kind>(kind);
        using var doc = NewDocument();
        var page = doc.AddPage();
        AddValid(doc, page, member);

        var ex = Assert.Throws<ArgumentException>(() => AddValid(doc, page, member));
        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Two_null_export_values_are_still_reported_as_repeated()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();

        var ex = Assert.Throws<ArgumentException>(
            () => doc.AddRadioButtonGroup("F", [Button(page, null!), Button(page, null!)]));
        Assert.Contains("Duplicate", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_export_value_replaced_before_the_save_is_saved()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        var options = new List<RadioOption> { Button(page, "A"), Button(page, "") };
        doc.AddRadioButtonGroup("F", options);
        options[1] = Button(page, "B");

        using var direct = NewDocument();
        var other = direct.AddPage();
        direct.AddRadioButtonGroup("F", [Button(other, "A"), Button(other, "B")]);

        Assert.Equal(Save(direct), Save(doc));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_empty_export_value_still_there_at_the_save_makes_it_throw(string? selected)
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        doc.AddRadioButtonGroup("F", [Button(page, "")], selected);

        var ex = Assert.Throws<ArgumentException>(() => Save(doc));
        Assert.Equal("value", ex.ParamName);
        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    // A list whose indexer throws, which the field's constructor reads.
    private sealed class NoIndexer(RadioOption only) : IReadOnlyList<RadioOption>
    {
        public RadioOption this[int index] => throw new NotSupportedException();

        public int Count => 1;

        public IEnumerator<RadioOption> GetEnumerator()
        {
            yield return only;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void A_list_whose_indexer_throws_leaves_the_name_free()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        Assert.Throws<NotSupportedException>(() => doc.AddRadioButtonGroup("F", new NoIndexer(Button(page, "A"))));

        AddValid(doc, page, Kind.Radio);

        Assert.NotEmpty(Save(doc));
    }

    // What the two "Do not change options after the call" paragraphs state.
    [Fact]
    public void A_null_option_added_after_the_call_makes_the_save_throw()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        var options = new List<string> { "a" };
        doc.AddChoiceField(page, "F", Box(700), options);
        options.Add(null!);

        Assert.Throws<NullReferenceException>(() => Save(doc));
        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    [Theory]
    [InlineData("rect")]
    [InlineData("page")]
    [InlineData("export")]
    [InlineData("empty")]
    public void A_bad_button_added_after_the_call_makes_the_save_throw(string fault)
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        var options = new List<RadioOption> { Button(page, "A") };
        doc.AddRadioButtonGroup("F", options);
        options.Add(fault switch
        {
            "rect" => new RadioOption(page, null!, "B"),
            "page" => Button(null!, "B"),
            "export" => Button(page, null!),
            _ => Button(page, ""),
        });

        Assert.ThrowsAny<Exception>(() => Save(doc));
        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    [Fact]
    public void An_Off_button_added_after_the_call_is_written()
    {
        using var doc = NewDocument();
        var page = doc.AddPage();
        var options = new List<RadioOption> { Button(page, "A") };
        doc.AddRadioButtonGroup("F", options);
        options.Add(Button(page, "Off"));

        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void Checking_a_long_option_list_allocates_in_proportion_to_it_at_most()
    {
        const int Count = 100_000;
        using var doc = NewDocument();
        var page = doc.AddPage();
        var choices = Enumerable.Range(0, Count).Select(i => "o" + i).ToArray();
        var buttons = Enumerable.Range(0, Count).Select(i => Button(page, "v" + i)).ToArray();

        // Call both once on a short list, so no first-call cost is measured.
        using (var warm = NewDocument())
        {
            var warmPage = warm.AddPage();
            warm.AddChoiceField(warmPage, "c", Box(700), ["a", "b"], "b");
            warm.AddRadioButtonGroup("r", [Button(warmPage, "v0"), Button(warmPage, "v1")]);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        doc.AddChoiceField(page, "c", Box(700), choices, choices[^1]);
        var choice = GC.GetAllocatedBytesForCurrentThread() - before;

        before = GC.GetAllocatedBytesForCurrentThread();
        doc.AddRadioButtonGroup("r", buttons);
        var radio = GC.GetAllocatedBytesForCurrentThread() - before;

        // A copy of the options would take 800,000 bytes. The limit is not tighter because a GC that
        // another test causes during the call adds to this thread's figure: a call that allocates
        // about 240 bytes has read 7,192.
        Assert.True(choice < 100_000, $"choice call allocated {choice} bytes");
        Assert.True(radio < Count * 100, $"radio call allocated {radio} bytes");
    }
}
