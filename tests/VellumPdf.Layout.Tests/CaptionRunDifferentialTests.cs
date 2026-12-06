// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Checks that a caption's runs are refused for what a paragraph's runs are refused for (#295).
/// Each input is built twice: as a <see cref="Caption"/> on a table, a list or an image, and as a
/// <see cref="Paragraph"/> directly before the same holder with no caption. Both documents are
/// saved on the document's own path, and the refused-or-saved answer, the exception type and the
/// stage (before the layout, or after it started) must agree. The message is not compared: a
/// caption names itself where a paragraph names its run. The stage is read from a second save of
/// the same document: it repeats the refusal when the first came before any layout, and reports
/// that the document cannot be saved again when the layout had started.
/// <para>The inputs are the refusals of <see cref="TextStyle"/>, <see cref="TextRun"/>, the anchor
/// registry and the PDF/UA-1 link rules that a run reaches, with both constructors. The test
/// claims the rule for those inputs and for no others. The disagreements it pins are the ones the
/// remarks of <see cref="Caption"/> state.</para>
/// </summary>
public sealed class CaptionRunDifferentialTests
{
    private const string Uri = "https://example.org/";

    private sealed record Input(
        string Name,
        Func<(Caption Caption, Paragraph Paragraph)> Make,
        bool Ua = false,
        string? Before = null,
        string? After = null,
        string? HolderAnchor = null);

    private static TextStyle St(
        double size = 10,
        ColorRgb? colour = null,
        string? uri = null,
        string? anchor = null,
        Standard14 font = Standard14.Courier,
        double leading = 0) =>
        new() { Font = font, FontSize = size, Color = colour ?? ColorRgb.Black, LinkUri = uri, LinkAnchor = anchor, Leading = leading };

    private static Func<(Caption, Paragraph)> Text(string text, TextStyle? style) => () => (new Caption(text, style), new Paragraph(text, style));

    private static Func<(Caption, Paragraph)> Runs(Func<TextRun[]> runs) => () => (new Caption(runs()), new Paragraph(runs()));

    private static Func<(Caption, Paragraph)> RunsNullable(Func<IEnumerable<TextRun>> runs) => () => (new Caption(runs()), new Paragraph(runs()));

    private static List<Input> Inputs(FontReference foreign)
    {
        var list = new List<Input>();
        void S(string name, string text, TextStyle? style, bool ua = false, string? before = null) =>
            list.Add(new Input("S: " + name, Text(text, style), ua, before));
        void R(string name, Func<TextRun[]> runs, bool ua = false, string? before = null, string? after = null, string? holder = null) =>
            list.Add(new Input("R: " + name, Runs(runs), ua, before, after, holder));

        S("plain", "CAPT", St());
        S("null style", "CAPT", null);
        S("empty text", "", St());
        S("white space text", "  ", St());
        foreach (var size in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -10, 1e-9 })
            S($"size {size}", "CAPT", St(size));
        foreach (var leading in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -3 })
            S($"leading {leading}", "CAPT", St(leading: leading));
        foreach (var c in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 2 })
        {
            S($"red {c}", "CAPT", St(colour: new ColorRgb(c, 0, 0)));
            S($"blue {c}", "CAPT", St(colour: new ColorRgb(0, 0, c)));
        }

        S("Standard14 99", "CAPT", St(font: (Standard14)99));
        S("Standard14 -1", "CAPT", St(font: (Standard14)(-1)));
        S("foreign font", "CAPT", new TextStyle { FontRef = foreign, FontSize = 10 });
        S("LinkUri", "CAPT", St(uri: Uri));
        S("LinkUri under UA-1", "CAPT", St(uri: Uri), ua: true);
        S("LinkUri empty", "CAPT", St(uri: ""));
        S("LinkAnchor to a paragraph before", "CAPT", St(anchor: "here"), before: "here");
        S("LinkAnchor to a paragraph before, UA-1", "CAPT", St(anchor: "here"), ua: true, before: "here");
        S("LinkAnchor to a missing name", "CAPT", St(anchor: "nowhere"));
        S("LinkAnchor _vellum-x", "CAPT", St(anchor: "_vellum-x"));
        S("LinkAnchor empty", "CAPT", St(anchor: ""));
        S("both links", "CAPT", St(uri: Uri, anchor: "here"), before: "here");

        R("plain run", () => [new TextRun("CAPT", St())]);
        R("null style run", () => [new TextRun("CAPT", null!)]);
        R("empty text run", () => [new TextRun("", St())]);
        R("NaN size run", () => [new TextRun("CAPT", St(double.NaN))]);
        R("+inf size run", () => [new TextRun("CAPT", St(double.PositiveInfinity))]);
        R("foreign font run", () => [new TextRun("CAPT", new TextStyle { FontRef = foreign, FontSize = 10 })]);
        R("run LinkUri under UA-1", () => [new TextRun("CAPT", St(uri: Uri))], ua: true);
        R("run link to a missing name", () => [new TextRun("CAPT", St(anchor: "nowhere"))]);
        R("run link to a paragraph before", () => [new TextRun("CAPT", St(anchor: "here"))], before: "here");
        R("run link to a paragraph before, UA-1", () => [new TextRun("CAPT", St(anchor: "here"))], ua: true, before: "here");
        R("run sets both links", () => [new TextRun("CAPT", St(uri: Uri, anchor: "here"))], before: "here");
        R("run anchor", () => [new TextRun("CAPT", St()) { Anchor = "mine" }]);
        R("run anchor _vellum-x", () => [new TextRun("CAPT", St()) { Anchor = "_vellum-x" }]);
        R("run anchor empty", () => [new TextRun("CAPT", St()) { Anchor = "" }]);
        R("run anchor held by a paragraph before", () => [new TextRun("CAPT", St()) { Anchor = "dup" }], before: "dup");
        R("run anchor held by a paragraph after", () => [new TextRun("CAPT", St()) { Anchor = "dup" }], after: "dup");
        R("run anchor equals the holder's own anchor", () => [new TextRun("CAPT", St()) { Anchor = "dup" }], holder: "dup");
        R("same anchor on two runs", () => [new TextRun("CAPT", St()) { Anchor = "dup" }, new TextRun(" more", St()) { Anchor = "dup" }]);
        R("page reference to a missing name", () => [new TextRun("See ", St()), TextRun.PageReference("nowhere", St())]);
        R("page reference to a paragraph before", () => [new TextRun("See ", St()), TextRun.PageReference("here", St())], before: "here");
        R("page reference to a paragraph before, UA-1", () => [new TextRun("See ", St()), TextRun.PageReference("here", St())], ua: true, before: "here");
        R("page reference, style sets LinkUri", () => [new TextRun("See ", St()), TextRun.PageReference("here", St(uri: Uri))], before: "here");
        R("page reference, style sets LinkAnchor", () => [new TextRun("See ", St()), TextRun.PageReference("here", St(anchor: "here"))], before: "here");
        R("page reference to the run's own anchor", () => [new TextRun("CAPT", St()) { Anchor = "own" }, TextRun.PageReference("own", St())]);
        R("page reference to the holder's own anchor", () => [TextRun.PageReference("own", St())], holder: "own");
        list.Add(new Input("R: empty sequence", RunsNullable(() => []), false));
        list.Add(new Input("R: null sequence", RunsNullable(() => null!), false));
        list.Add(new Input("R: null run in the sequence", RunsNullable(() => new TextRun[] { null! }), false));
        return list;
    }

    private static (string Key, string Message) Outcome(Action<Document> build, bool ua)
    {
        using var doc = Doc();
        if (ua) doc.Conformance = PdfConformance.PdfUA1;
        try
        {
            build(doc);
        }
        catch (Exception e)
        {
            return ("BUILD:" + e.GetType().Name, e.Message);
        }

        try
        {
            Save(doc);
            return ("SAVED", "");
        }
        catch (Exception e)
        {
            string second;
            try
            {
                Save(doc);
                second = "SAVED";
            }
            catch (Exception e2)
            {
                second = e2.Message;
            }

            var after = second.StartsWith("This document cannot be saved again", StringComparison.Ordinal);
            return (e.GetType().Name + (after ? "@after-layout" : "@before-layout"), e.Message);
        }
    }

    private static readonly string[] Holders = ["table-before", "table-after", "list", "image"];

    private static void AddHolder(Document d, string holder, Caption? cap, string? anchor)
    {
        switch (holder)
        {
            case "table-before":
            case "table-after":
                var t = new TableElement
                {
                    DefaultCellStyle = Courier10,
                    Caption = cap,
                    CaptionPlacement = holder == "table-after" ? CaptionPlacement.After : CaptionPlacement.Before,
                    Anchor = anchor,
                };
                t.SetColumnWidths(200);
                t.AddRow().AddCell("R01");
                d.Add(t);
                break;
            case "list":
                var l = new ListElement(ListStyle.Unordered) { DefaultStyle = Courier10, Caption = cap, Anchor = anchor };
                l.Add("I01");
                d.Add(l);
                break;
            default:
                d.Add(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10))) { Width = 50, Caption = cap, AltText = "A square", Anchor = anchor });
                break;
        }
    }

    // The disagreements, each traced to the source. The key is the input name; the value is what the
    // caption does and what the paragraph does, as the test prints them, for every holder.
    private static readonly Dictionary<string, (string Caption, string Paragraph)> Known = new()
    {
        ["S: empty text"] = ("BUILD:ArgumentException", "SAVED"),
        ["S: white space text"] = ("BUILD:ArgumentException", "SAVED"),
        ["R: empty text run"] = ("BUILD:ArgumentException", "SAVED"),
        ["R: empty sequence"] = ("BUILD:ArgumentException", "SAVED"),
    };

    // Refused by the document's own path without naming the caption: the message carries what the
    // refusing member reports and not the caption's label.
    private static readonly HashSet<string> NotNamed =
    [
        "S: Standard14 99",
        "S: Standard14 -1",
        "S: foreign font",
        "R: null style run",
        "R: foreign font run",
    ];

    [Fact]
    public void ACaptionsRunsAreRefusedAsAParagraphsRunsAre()
    {
        using var other = new Document();
        var foreign = other.LoadTrueTypeFont(DejaVuPath);
        var report = new StringBuilder();
        var agree = 0;
        var pinned = 0;
        var unexpectedNaming = new StringBuilder();
        var total = 0;
        foreach (var input in Inputs(foreign))
            foreach (var holder in Holders)
            {
                var caption = Outcome(d =>
                {
                    if (input.Before is not null) d.Add(new Paragraph([new TextRun("target", Courier10) { Anchor = input.Before }]));
                    var (cap, _) = input.Make();
                    AddHolder(d, holder, cap, input.HolderAnchor);
                    if (input.After is not null) d.Add(new Paragraph([new TextRun("target", Courier10) { Anchor = input.After }]));
                }, input.Ua);
                var paragraph = Outcome(d =>
                {
                    if (input.Before is not null) d.Add(new Paragraph([new TextRun("target", Courier10) { Anchor = input.Before }]));
                    var (_, para) = input.Make();
                    d.Add(para);
                    AddHolder(d, holder, null, input.HolderAnchor);
                    if (input.After is not null) d.Add(new Paragraph([new TextRun("target", Courier10) { Anchor = input.After }]));
                }, input.Ua);
                total++;
                if (caption.Key == paragraph.Key) agree++;
                else if (Known.TryGetValue(input.Name, out var known) && known == (caption.Key, paragraph.Key)) pinned++;
                else report.AppendLine($"{input.Name}\t{holder}\tcaption={caption.Key}\tparagraph={paragraph.Key}");
                var refused = caption.Key != "SAVED" && !caption.Key.StartsWith("BUILD:", StringComparison.Ordinal);
                if (refused)
                {
                    var named = caption.Message.Contains("caption", StringComparison.OrdinalIgnoreCase);
                    if (named == NotNamed.Contains(input.Name)) unexpectedNaming.AppendLine($"{input.Name}\t{holder}\tnamed={named}\t{caption.Message}");
                }
            }

        TestContext.Current.TestOutputHelper?.WriteLine($"caption run differential: {agree} of {total} agree, {pinned} pinned disagreements");
        Assert.Equal(256, total);
        Assert.Equal("", report.ToString());
        Assert.Equal("", unexpectedNaming.ToString());
        Assert.Equal(4 * Known.Count, pinned);
    }
}
