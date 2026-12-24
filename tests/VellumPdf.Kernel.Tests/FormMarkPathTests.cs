// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Under a PDF/A or PDF/UA-1 claim the button marks are paths and an appearance with nothing to show
/// selects no font, so those files meet the font rules (#671) without a form font.
/// </summary>
public sealed class FormMarkPathTests
{
    public static TheoryData<PdfConformance> Claimed() => new(ClaimsWithAnOracle);

    // ── Known answers ───────────────────────────────────────────────────────────────────────

    private static readonly string TickOf20By20 = string.Join(
        '\n',
        "q", "0 g", "6.82 8.14 m", "8.56 9.16 l", "10.12 6.7 l", "15.64 12.28 l", "16.18 11.74 l", "10.42 4 l",
        "h", "f", "Q", "");

    private static readonly string DotOf20By20 = string.Join(
        '\n',
        "q", "0 g", "15.484 8.164 m",
        "15.484 10.557 13.545 12.496 11.152 12.496 c",
        "8.759 12.496 6.82 10.557 6.82 8.164 c",
        "6.82 5.771 8.759 3.832 11.152 3.832 c",
        "13.545 3.832 15.484 5.771 15.484 8.164 c",
        "f", "Q", "");

    // The documents here have no form font, which NewDocument of the audit support class would give them.
    private static PdfDocument NewDocument(PdfConformance claim)
    {
        var doc = new PdfDocument
        {
            Conformance = claim,
            Timestamp = Pinned,
            DocumentId = PinnedId,
            Language = "en-US",
        };
        doc.Info.Title = "Form marks";
        return doc;
    }

    private static PdfRectangle Small(double y) => new(72, y, 92, y + 20);

    private static PdfDocument Buttons(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        doc.AddCheckBox(page, "check", Small(700), true);
        doc.AddRadioButtonGroup("radio", [new RadioOption(page, Small(660), "A")], "A");
        return FormTagging.ForUa1(doc, ("check", null), ("radio", "A"));
    }

    private static Scan.Obj RadioButton(Scan.Parsed p) =>
        p.Get(((Scan.PRef)p.Arr(p.FieldNamed("radio").Dict!["Kids"])[0]!).Number);

    private static string Text(Scan.Obj stream) => Encoding.Latin1.GetString(StreamBytes(stream));

    [Theory]
    [MemberData(nameof(Claimed))]
    public void UnderAClaim_TheMarksAreThesePathsAndNameNoFont(PdfConformance claim)
    {
        var p = Scan.Parse(Save(Buttons(claim)));

        var check = NormalAppearances(p, p.FieldNamed("check").Dict!);
        var radio = NormalAppearances(p, RadioButton(p).Dict!);

        Assert.Equal(TickOf20By20, Text(check["Yes"]));
        Assert.Equal(DotOf20By20, Text(radio["A"]));
        Assert.All(
            new[] { check["Yes"], check["Off"], radio["A"], radio["Off"] },
            s => Assert.Empty(p.Dict(s.Dict!["Resources"]).Entries));
    }

    [Theory]
    [MemberData(nameof(Claimed))]
    public void UnderAClaim_TheFormHoldsNoZapfDingbats(PdfConformance claim)
    {
        var p = Scan.Parse(Save(Buttons(claim)));

        var fonts = p.Dict(p.Dict(p.AcroForm()["DR"])["Font"]);
        Assert.Equal(["Helv"], fonts.Entries.Select(e => e.Key).ToArray());
        Assert.DoesNotContain(p.Objects, o => o.Dict?["BaseFont"] is Scan.PName { Text: "ZapfDingbats" });
        Assert.False(p.FieldNamed("radio").Dict!.Has("DA"));
        // The caption a viewer may use to draw the mark again is left as it was.
        Assert.Equal("4", Decode(Assert.IsType<Scan.PStr>(p.Dict(p.FieldNamed("check").Dict!["MK"])["CA"])));
        Assert.Equal("l", Decode(Assert.IsType<Scan.PStr>(p.Dict(RadioButton(p).Dict!["MK"])["CA"])));
    }

    // The first point of each path in a 200 by 20 button. A size written as 0 is 0.8 of the lower
    // side, a negative one is its magnitude for a check box and as 0 for a radio button (#781), and
    // 30 is over the height.
    [Theory]
    [InlineData(0.0, "95.76 7.52 m", "107.312 7.552 m")]
    [InlineData(0.0004, "95.76 7.52 m", "107.312 7.552 m")]
    [InlineData(-12.0, "96.82 8.14 m", "107.312 7.552 m")]
    [InlineData(30.0, "92.05 11.35 m", "113.71 11.41 m")]
    public void UnderAClaim_AMarkHasTheSizeItsCharacterHad(double size, string tick, string dot) =>
        AssertFirstPoints(Box(700), Box(660), size, tick, dot);

    // A mark of 30 points in a 10 by 10 button: its origin would be left of and below the box, and
    // is held one point inside each edge.
    [Fact]
    public void UnderAClaim_AMarkLargerThanItsBoxStartsFromOnePointInside() =>
        AssertFirstPoints(new(72, 700, 82, 710), new(72, 660, 82, 670), 30, "2.05 11.35 m", "23.71 11.41 m");

    private static void AssertFirstPoints(
        PdfRectangle checkBox, PdfRectangle radioBox, double size, string tick, string dot)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        var options = new FormFieldOptions { FontSize = size };
        doc.AddCheckBox(page, "check", checkBox, true, options);
        doc.AddRadioButtonGroup("radio", [new RadioOption(page, radioBox, "A")], "A", options);
        var p = Scan.Parse(Save(doc));

        var check = NormalAppearances(p, p.FieldNamed("check").Dict!)["Yes"];
        var radio = NormalAppearances(p, RadioButton(p).Dict!)["A"];

        Assert.StartsWith("q\n0 g\n" + tick + "\n", Text(check), StringComparison.Ordinal);
        Assert.StartsWith("q\n0 g\n" + dot + "\n", Text(radio), StringComparison.Ordinal);
    }

    // What counts is the string that is drawn: an empty first option shows nothing, and a space is
    // a character.
    [Theory]
    [InlineData("choice", "", 0)]
    [InlineData("choice", " ", 1)]
    [InlineData("push", " ", 1)]
    public void UnderAClaim_TheDrawnStringDecidesWhetherAFontIsSelected(string kind, string drawn, int fonts)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        if (kind == "choice")
            doc.AddChoiceField(page, "f", Box(700), [drawn, "x"]);
        else
            doc.AddPushButton(page, "f", Box(700), drawn);
        if (fonts > 0)
            TestFormFont.WhenClaimed(doc);
        var p = Scan.Parse(Save(doc));

        var stream = NormalAppearances(p, p.FieldNamed("f").Dict!).Single().Value;

        Assert.Equal(fonts, FontsSelected(stream).Count);
        Assert.Equal(fonts, ShownStrings(stream).Count);
    }

    // ── An appearance with nothing to show ──────────────────────────────────────────────────

    public static TheoryData<PdfConformance, string> EmptyCells()
    {
        var data = new TheoryData<PdfConformance, string>();
        foreach (var claim in Claims)
            foreach (var kind in new[] { "text", "choice without options", "push" })
                data.Add(claim, kind);
        return data;
    }

    private static PdfDocument Empty(PdfConformance claim, string kind)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        switch (kind)
        {
            case "text":
                doc.AddTextField(page, "f", Box(700));
                break;
            case "choice without options":
                doc.AddChoiceField(page, "f", Box(700), []);
                break;
            default:
                doc.AddPushButton(page, "f", Box(700), "");
                break;
        }

        return FormTagging.ForUa1(doc, ("f", null));
    }

    [Theory]
    [MemberData(nameof(EmptyCells))]
    public void AnEmptyAppearanceSelectsAFontWithoutAClaimOnly(PdfConformance claim, string kind)
    {
        var p = Scan.Parse(Save(Empty(claim, kind)));

        var stream = NormalAppearances(p, p.FieldNamed("f").Dict!).Single().Value;

        var claimed = claim != PdfConformance.None;
        Assert.Equal(claimed ? 0 : 1, FontsSelected(stream).Count);
        Assert.Equal(claimed ? 0 : 1, ShownStrings(stream).Count);
        Assert.Equal(!claimed, p.Dict(stream.Dict!["Resources"]).Has("Font"));
        // A viewer replaces what is between these when the field is filled in (ISO 32000-2, 12.7.4.3).
        Assert.Equal(kind != "push", Text(stream).Contains("/Tx BMC\nq\n", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Claimed))]
    public void UnderAClaim_ASpaceIsShownWithTheFont(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        doc.AddTextField(page, "f", Box(700), " ");
        TestFormFont.WhenClaimed(doc);
        var p = Scan.Parse(Save(FormTagging.ForUa1(doc, ("f", null))));

        var stream = NormalAppearances(p, p.FieldNamed("f").Dict!).Single().Value;

        Assert.Equal("Helv", Assert.Single(FontsSelected(stream)).Font);
        Assert.Equal(" ", Encoding.Latin1.GetString(Assert.Single(ShownStrings(stream))));
    }

    // ── veraPDF ─────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Claimed))]
    public void UnderAClaim_AFormOfButtonsAndBlankFieldsPassesVeraPdf(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        var page = doc.AddPage();
        doc.AddTextField(page, "text", Box(700));
        doc.AddCheckBox(page, "on", Small(660), true);
        doc.AddCheckBox(page, "off", Small(620));
        doc.AddRadioButtonGroup("selected", [new RadioOption(page, Small(580), "A")], "A");
        doc.AddRadioButtonGroup("none", [new RadioOption(page, Small(540), "A")]);
        doc.AddChoiceField(page, "choice", Box(500), []);
        doc.AddPushButton(page, "push", Box(460), "");
        FormTagging.ForUa1(
            doc, ("text", null), ("on", null), ("off", null), ("selected", "A"), ("none", "A"), ("choice", null), ("push", null));
        var bytes = Save(doc);

        Assert.Equal(7, Scan.Parse(bytes).Widgets().Count);
        Assert.Empty(Failed(claim, bytes));
    }

    // ── What a renderer draws ───────────────────────────────────────────────────────────────

    // The dark pixels of a 20 by 20 button whose lower left corner is (72, 700), at 720 dpi: the
    // box of them in points from that corner.
    private static (double Left, double Bottom, double Right, double Top)? Ink(byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("mark.pdf");
        File.WriteAllBytes(path, pdf);
        ExternalTool.TryRun(
            "pdftoppm",
            ["-r", "720", "-gray", "-singlefile", path, dir.Path("page")],
            out var exit, out _, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);

        var image = File.ReadAllBytes(dir.Path("page.pgm"));
        var header = Encoding.ASCII.GetString(image, 0, 32).Split((char[])['\n', ' '], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("P5", header[0]);
        var width = int.Parse(header[1], CultureInfo.InvariantCulture);
        var height = int.Parse(header[2], CultureInfo.InvariantCulture);
        var first = image.Length - width * height;

        int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;
        for (var y = height - 7200; y < height - 7000; y++)
            for (var x = 720; x < 920; x++)
            {
                if (image[first + y * width + x] >= 128)
                    continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }

        if (right < 0)
            return null;
        return ((left - 720) / 10.0, (height - 7000 - (bottom + 1)) / 10.0, (right + 1 - 720) / 10.0, (height - 7000 - top) / 10.0);
    }

    private static byte[] OneButton(bool radio, bool on)
    {
        var doc = NewDocument(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        if (radio)
            doc.AddRadioButtonGroup("b", [new RadioOption(page, Small(700), "A")], on ? "A" : null);
        else
            doc.AddCheckBox(page, "b", Small(700), on);
        return Save(doc);
    }

    // The bounds are those of the paths above, to a quarter of a point. A button that is off draws nothing.
    [Theory]
    [InlineData(false, 6.82, 4.0, 16.18, 12.28)]
    [InlineData(true, 6.82, 3.832, 15.484, 12.496)]
    public void AMarkIsDrawnInItsPlaceWhenOnAndNotWhenOff(bool radio, double left, double bottom, double right, double top)
    {
        var ink = Ink(OneButton(radio, on: true));

        Assert.NotNull(ink);
        Assert.InRange(ink.Value.Left, left - 0.25, left + 0.25);
        Assert.InRange(ink.Value.Bottom, bottom - 0.25, bottom + 0.25);
        Assert.InRange(ink.Value.Right, right - 0.25, right + 0.25);
        Assert.InRange(ink.Value.Top, top - 0.25, top + 0.25);
        Assert.Null(Ink(OneButton(radio, on: false)));
    }
}
