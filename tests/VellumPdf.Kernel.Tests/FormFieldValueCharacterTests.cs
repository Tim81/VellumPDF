// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Encryption;
using VellumPdf.Forms;
using VellumPdf.Signing;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A text field whose value holds a line break is written with the Multiline flag (#774), and a
/// control character in a value or caption is drawn as a space while the field keeps it (#782).
/// </summary>
public sealed class FormFieldValueCharacterTests
{
    private const int Multiline = 1 << 12;

    // U+0000 to U+001F, U+007F and U+0080 to U+009F.
    private static readonly char[] Controls =
        [.. Enumerable.Range(0, 0x20).Concat(Enumerable.Range(0x7F, 0x21)).Select(i => (char)i)];

    public static TheoryData<string> LineBreaks() => ["\n", "\r", "\r\n", "\u000B", "\u000C", "\u0085"];

    private static Scan.Parsed Saved(Action<PdfDocument, PdfPage> build, PdfConformance claim = PdfConformance.None)
    {
        var doc = NewDocument(claim);
        build(doc, doc.AddPage());
        return Scan.Parse(Save(doc));
    }

    private static long Flags(Scan.Parsed p, string name) =>
        long.Parse(Assert.IsType<Scan.PNum>(p.FieldNamed(name).Dict!["Ff"]).Raw);

    private static string Text(Scan.PDict field, string key) => Decode(Assert.IsType<Scan.PStr>(field[key]));

    private static byte[] Shown(Scan.Parsed p, string name) =>
        Assert.Single(ShownStrings(NormalAppearances(p, p.FieldNamed(name).Dict!).Single().Value));

    // ── #774 ────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(LineBreaks))]
    public void A_value_with_a_line_break_sets_the_multiline_flag_and_is_kept(string lineBreak)
    {
        var value = "a" + lineBreak + "b";

        var p = Saved((d, page) => d.AddTextField(page, "t", Box(700), value));

        Assert.Equal(Multiline, Flags(p, "t"));
        Assert.Equal(value, Text(p.FieldNamed("t").Dict!, "V"));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("a\tb")]
    [InlineData("a\u0001b")]
    [InlineData("a\u001Cb")]
    [InlineData("a\u0084b")]
    [InlineData("a\u0086b")]
    [InlineData("a\u007Fb")]
    public void A_value_without_a_line_break_leaves_the_multiline_flag_clear(string value)
    {
        var p = Saved((d, page) => d.AddTextField(page, "t", Box(700), value));

        Assert.Equal(0, Flags(p, "t"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_callers_options_object_is_not_changed(bool breakFirst)
    {
        var options = new FormFieldOptions { ReadOnly = true };

        var p = Saved((d, page) =>
        {
            d.AddTextField(page, "first", Box(700), breakFirst ? "a\nb" : "ab", options);
            d.AddTextField(page, "second", Box(660), breakFirst ? "ab" : "a\nb", options);
        });

        Assert.False(options.Multiline);
        Assert.Equal(breakFirst ? 1 | Multiline : 1, Flags(p, "first"));
        Assert.Equal(breakFirst ? 1 : 1 | Multiline, Flags(p, "second"));
    }

    [Fact]
    public void A_line_break_sets_no_flag_on_a_choice_field_or_a_push_button()
    {
        var p = Saved((d, page) =>
        {
            d.AddChoiceField(page, "c", Box(700), ["a\nb"], "a\nb");
            d.AddPushButton(page, "p", Box(660), "a\nb");
        });

        Assert.Equal(1 << 17, Flags(p, "c"));
        Assert.Equal(1 << 16, Flags(p, "p"));
    }

    [Theory]
    [InlineData("a\u2028b")]
    [InlineData("a\u2029b")]
    public void A_line_or_paragraph_separator_is_still_refused_at_the_save(string value)
    {
        var doc = NewDocument(PdfConformance.None);
        doc.AddTextField(doc.AddPage(), "t", Box(700), value);

        var ex = Assert.Throws<ArgumentException>(() => Save(doc));
        Assert.Equal("value", ex.ParamName);
    }

    [Fact]
    public void Looking_for_a_line_break_allocates_nothing_that_grows_with_the_value()
    {
        // With the Multiline option set the value is not searched, so that save is the baseline.
        static long Allocated(bool multiline)
        {
            var doc = NewDocument(PdfConformance.None);
            doc.AddTextField(
                doc.AddPage(), "t", Box(700), new string('x', 1_000_000),
                new FormFieldOptions { Multiline = multiline });
            using var ms = new MemoryStream(8_000_000);
            var before = GC.GetAllocatedBytesForCurrentThread();
            doc.Save(ms);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        _ = Allocated(false);
        _ = Allocated(true);

        // A copy of the value would be 2 MB.
        Assert.InRange(Allocated(false) - Allocated(true), -500_000, 500_000);
    }

    // ── #782 ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Every_control_character_is_drawn_as_one_space_and_kept_in_the_field()
    {
        Assert.Equal(65, Controls.Length);
        var value = string.Concat(Controls.Select(c => "a" + c));
        var drawn = System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("a ", 65)));

        var p = Saved((d, page) =>
        {
            d.AddTextField(page, "t", Box(700), value);
            d.AddChoiceField(page, "c", Box(660), ["ok", value], value);
            d.AddPushButton(page, "p", Box(620), value);
        });

        Assert.Equal(drawn, Shown(p, "t"));
        Assert.Equal(drawn, Shown(p, "c"));
        Assert.Equal(drawn, Shown(p, "p"));
        Assert.Equal(value, Text(p.FieldNamed("t").Dict!, "V"));
        Assert.Equal(value, Text(p.FieldNamed("c").Dict!, "V"));
        Assert.Equal(value, Text(p.Dict(p.FieldNamed("p").Dict!["MK"]), "CA"));
    }

    [Fact]
    public void A_carriage_return_and_line_feed_are_drawn_as_two_spaces()
    {
        var p = Saved((d, page) => d.AddTextField(page, "t", Box(700), "a\r\nb"));

        Assert.Equal("a  b"u8.ToArray(), Shown(p, "t"));
    }

    [Fact]
    public void The_characters_next_to_the_control_ranges_keep_their_bytes()
    {
        var p = Saved((d, page) => d.AddTextField(page, "t", Box(700), " ~\u00A0\u00AD€•"));

        Assert.Equal([0x20, 0x7E, 0xA0, 0xAD, 0x80, 0x95], Shown(p, "t"));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfUA1)]
    public void A_control_character_adds_no_veraPDF_failure(PdfConformance claim)
    {
        static byte[] File(PdfConformance claim, string value)
        {
            var doc = NewDocument(claim);
            var page = doc.AddPage();
            doc.AddTextField(page, "t", Box(700), value);
            doc.AddPushButton(page, "p", Box(660), value);
            return Save(FormTagging.ForUa1(doc, ("t", null), ("p", null)));
        }

        var controls = "a" + new string(Controls) + "b";

        Assert.Equal(Failed(claim, File(claim, "a b")), Failed(claim, File(claim, controls)));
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
    public async Task Every_save_path_writes_the_flag_and_the_spaces(PdfConformance claim, string path)
    {
        var doc = NewDocument(claim);
        doc.AddTextField(doc.AddPage(), "t", Box(700), "a\nb");
        FormTagging.ForUa1(doc, ("t", null));

        var p = Scan.Parse(await Write(doc, path));

        Assert.Equal(Multiline, Flags(p, "t"));
        Assert.Equal("a b"u8.ToArray(), Shown(p, "t"));
    }

    private static async Task<byte[]> Write(PdfDocument doc, string path)
    {
        using var ms = new MemoryStream();
        switch (path)
        {
            case "async":
                await doc.SaveAsync(ms, TestContext.Current.CancellationToken);
                return ms.ToArray();
            case "object streams":
                doc.UseObjectStreams = true;
                return Save(doc);
            case "linearized":
                doc.Linearize = true;
                return Save(doc);
            case "prepared":
                return doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
            case "signed":
                doc.Sign(ms, new PdfSignatureSettings { Certificate = Certificate.Value, SigningTime = Pinned });
                return ms.ToArray();
            case "encrypted":
                doc.Encrypt(new PdfEncryptionSettings { UserPassword = "u", OwnerPassword = "o" });
                return Decrypted(Save(doc));
            default:
                return Save(doc);
        }
    }

    private static byte[] Decrypted(byte[] encrypted)
    {
        using var dir = new TempDir();
        var input = dir.Path("in.pdf");
        var output = dir.Path("out.pdf");
        File.WriteAllBytes(input, encrypted);
        if (!ExternalTool.TryRun("qpdf", ["--password=u", "--decrypt", input, output], out var exit, out _, out var stderr, out _))
            OracleGate.Unavailable("qpdf");
        Assert.True(exit == 0, stderr);
        return File.ReadAllBytes(output);
    }
}
