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
/// Each input is built twice: as a <see cref="Caption"/> on a holder, and as a
/// <see cref="Paragraph"/> in the same container with no caption (directly before a top-level
/// holder, or inside the anchored block that holds an image). Both documents are saved on the
/// document's own path, and the refused-or-saved answer, the exception type and the stage must
/// agree. The stage is read from a second save of the same document: the refusal repeated with
/// the same message means it came before any layout, and "cannot be saved again" means the layout
/// had started; any other second answer is its own stage, so a pair that differs there disagrees.
/// The message is not compared: a caption names itself where a paragraph names its run.
/// <para>The holders are the containers that can hold a captioned element, taken from the code:
/// the document's flow with a table before, a table after, a list and an image, and an
/// <see cref="AnchoredBlock"/> that holds an image, plain with one element, plain with two, and
/// artifact. A table or a list cannot sit in a block, and a cell or a list item holds text only.
/// A running band's logo ignores its image's caption.</para>
/// <para>The inputs are the refusals of <see cref="TextStyle"/> (sizes, leading, colour channels,
/// <c>Standard14</c> values, foreign fonts, fallback chains under each claim, links), of
/// <see cref="TextRun"/> (anchors, page references, null styles, empty text, unpaired surrogates)
/// and of the anchor registry, with both constructors. The test claims the rule for those inputs
/// and for no others. The disagreements it pins are the ones the remarks of <see cref="Caption"/>
/// state.</para>
/// </summary>
public sealed class CaptionRunDifferentialTests
{
    private const string Uri = "https://example.org/";

    private sealed record Input(
        string Name,
        Func<Document, TextStyle, (Caption Caption, Paragraph Paragraph)> Make,
        PdfConformance Claim = PdfConformance.None,
        string? Before = null,
        string? After = null,
        string? HolderAnchor = null,
        string? Headings = null);

    private static TextStyle St(
        double size = 10,
        ColorRgb? colour = null,
        string? uri = null,
        string? anchor = null,
        Standard14 font = Standard14.Courier,
        double leading = 0) =>
        new() { Font = font, FontSize = size, Color = colour ?? ColorRgb.Black, LinkUri = uri, LinkAnchor = anchor, Leading = leading };

    private static Func<Document, TextStyle, (Caption, Paragraph)> Text(string text, TextStyle? style) =>
        (_, _) => (new Caption(text, style), new Paragraph(text, style));

    private static Func<Document, TextStyle, (Caption, Paragraph)> Runs(Func<TextRun[]> runs) =>
        (_, _) => (new Caption(runs()), new Paragraph(runs()));

    private static Func<Document, TextStyle, (Caption, Paragraph)> RunsNullable(Func<IEnumerable<TextRun>> runs) =>
        (_, _) => (new Caption(runs()), new Paragraph(runs()));

    private static List<Input> Inputs(FontReference foreign, EmbeddedFontHandle foreignChain)
    {
        var list = new List<Input>();
        void S(string name, string text, TextStyle? style, bool ua = false, string? before = null) =>
            list.Add(new Input("S: " + name, Text(text, style), ua ? PdfConformance.PdfUA1 : PdfConformance.None, before));
        void R(string name, Func<TextRun[]> runs, bool ua = false, string? before = null, string? after = null, string? holder = null) =>
            list.Add(new Input("R: " + name, Runs(runs), ua ? PdfConformance.PdfUA1 : PdfConformance.None, before, after, holder));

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
        // A heading reference reads a number the document assigns, so these inputs add headings:
        // "before" numbers two headings ahead of the holder, "after" behind it, "none" sets no
        // HeadingNumbering, and "unnumbered" numbers a document whose heading h2 sets Numbered false.
        void H(string name, string anchor, string headings, bool title = false, bool ua = false, string? uri = null) =>
            list.Add(new Input(
                "R: " + name,
                Runs(() => [new TextRun("See ", St()), TextRun.HeadingReference(anchor, St(uri: uri), title)]),
                ua ? PdfConformance.PdfUA1 : PdfConformance.None,
                Headings: headings));
        H("heading reference to a heading before", "h2", "before");
        H("heading reference with the title", "h2", "before", title: true);
        H("heading reference to a heading after", "h2", "after");
        H("heading reference to a missing name", "nowhere", "before");
        H("heading reference with no HeadingNumbering", "h2", "none");
        H("heading reference to an unnumbered heading", "h2", "unnumbered");
        H("heading reference under UA-1", "h2", "before", ua: true);
        H("heading reference, style sets LinkUri", "h2", "before", uri: Uri);
        H("heading reference to a reserved name", "_vellum-x", "before");
        list.Add(new Input(
            "R: white space and a heading reference",
            Runs(() => [new TextRun("  ", St()), TextRun.HeadingReference("h2", St())]),
            PdfConformance.None,
            Headings: "before"));
        R("white space and a page reference", () => [new TextRun("  ", St()), TextRun.PageReference("here", St())], before: "here");
        R("null-style white space run beside a valid run", () => [new TextRun("CAPT", St()), new TextRun(" ", null!)]);
        list.Add(new Input("R: empty sequence", RunsNullable(() => []), PdfConformance.None));
        list.Add(new Input("R: null sequence", RunsNullable(() => null!), PdfConformance.None));
        list.Add(new Input("R: null run in the sequence", RunsNullable(() => new TextRun[] { null! }), PdfConformance.None));

        // Fallback chains and characters, which the document checks against its claim. The chain's
        // fonts come from the document that saves, except the one entry that comes from another.
        void F(string name, PdfConformance claim, Func<Document, TextStyle> style, string text = "CAPT", string? before = null, bool reference = false, bool heading = false) =>
            list.Add(new Input(
                "F: " + name,
                (d, _) =>
                {
                    var st = style(d);
                    if (heading)
                        return (new Caption([new TextRun("See ", st), TextRun.HeadingReference("h2", st, true)]), new Paragraph([new TextRun("See ", st), TextRun.HeadingReference("h2", st, true)]));
                    return reference
                        ? (new Caption([new TextRun("See ", st), TextRun.PageReference("here", st)]), new Paragraph([new TextRun("See ", st), TextRun.PageReference("here", st)]))
                        : (new Caption(text, st), new Paragraph(text, st));
                },
                claim,
                before,
                Headings: heading ? "before-symbol" : null));
        TextStyle Chain(Document d, Standard14 font = Standard14.Courier, bool embeddedPrimary = false) => new()
        {
            Font = font,
            FontRef = embeddedPrimary ? d.UseTrueTypeFont(FontReportSupport.DejaVuBytes) : font,
            FontSize = 10,
            FallbackFonts = [d.UseTrueTypeFont(FontReportSupport.DejaVuBytes)],
        };
        F("entry from another document", PdfConformance.None, d => new TextStyle { Font = Standard14.Courier, FontSize = 10, FallbackFonts = [foreignChain] });
        F("own entry", PdfConformance.None, d => Chain(d));
        F("Symbol primary with a chain", PdfConformance.None, d => Chain(d, Standard14.Symbol));
        F("Helvetica primary with a chain under PDF/A-2b", PdfConformance.PdfA2b, d => Chain(d, Standard14.Helvetica));
        F("own chain under PDF/A-2b", PdfConformance.PdfA2b, d => Chain(d, embeddedPrimary: true));
        F("character no font covers under PDF/A-2u", PdfConformance.PdfA2u, d => Chain(d, embeddedPrimary: true), "\u26B9");
        F("private use character under PDF/A-2a", PdfConformance.PdfA2a, d => Chain(d, embeddedPrimary: true), "\uE000");
        F("U+FEFF under PDF/A-2u", PdfConformance.PdfA2u, d => Chain(d, embeddedPrimary: true), "\uFEFF");
        F("page reference with a chain under PDF/A-2b", PdfConformance.PdfA2b, d => Chain(d, Standard14.Helvetica), before: "here", reference: true);
        F("heading reference with the title and a chain under PDF/A-2b", PdfConformance.PdfA2b, d => Chain(d, embeddedPrimary: true), heading: true);
        F("Helvetica primary with a chain under PDF/UA-1", PdfConformance.PdfUA1, d => Chain(d, Standard14.Helvetica));
        F("own chain under PDF/UA-1", PdfConformance.PdfUA1, d => Chain(d, embeddedPrimary: true));
        F("character no font covers under PDF/UA-1", PdfConformance.PdfUA1, d => Chain(d, embeddedPrimary: true), "⚹");
        F("U+FEFF under PDF/UA-1", PdfConformance.PdfUA1, d => Chain(d, embeddedPrimary: true), "﻿");
        F("entry from another document under PDF/UA-1", PdfConformance.PdfUA1, d => new TextStyle { FontRef = d.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10, FallbackFonts = [foreignChain] });
        F("unpaired high surrogate, embedded primary", PdfConformance.None, d => new TextStyle { FontRef = d.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10 }, "\uD800");
        F("unpaired low surrogate, Standard 14", PdfConformance.None, d => new TextStyle { Font = Standard14.Courier, FontSize = 10 }, "A\uDC00");
        return list;
    }

    private static (string Key, string Message) Outcome(Action<Document, TextStyle> build, PdfConformance claim)
    {
        using var doc = Doc();
        doc.Conformance = claim;
        if (claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a)
            doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");

        // Under a PDF/A claim every font is embedded, so the holder's text and the flow's use one.
        var body = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a
            ? new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10 }
            : Courier10;
        try
        {
            build(doc, body);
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

            var stage = second == e.Message ? "before-layout"
                : second.StartsWith("This document cannot be saved again", StringComparison.Ordinal) ? "after-layout"
                : "unclassified";
            return (e.GetType().Name + "@" + stage, e.Message);
        }
    }

    private static readonly string[] TopLevel = ["table-before", "table-after", "list", "image"];

    private static readonly string[] Holders = [.. TopLevel, "block-1", "block-2", "block-artifact"];

    private static LayoutImage Picture(Caption? cap, string? anchor) =>
        new(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10))) { Width = 50, Caption = cap, AltText = "A square", Anchor = anchor };

    // The holder with its caption, or, with a paragraph, the same holder without one and that
    // paragraph in the same container: before it at the top level, or inside the block.
    private static void AddHolder(Document d, string holder, TextStyle body, Caption? cap, Paragraph? inside, string? anchor)
    {
        if (holder.StartsWith("block", StringComparison.Ordinal))
        {
            var block = new AnchoredBlock(150) { IsArtifact = holder == "block-artifact", Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page };
            if (holder == "block-2") block.Add(new Paragraph("block text", body));
            if (inside is not null) block.Add(inside);
            block.Add(Picture(cap, anchor));
            d.Add(block);
            d.Add(new Paragraph("flow", body));
            return;
        }

        if (inside is not null) d.Add(inside);
        switch (holder)
        {
            case "table-before":
            case "table-after":
                var t = new TableElement
                {
                    DefaultCellStyle = body,
                    Caption = cap,
                    CaptionPlacement = holder == "table-after" ? CaptionPlacement.After : CaptionPlacement.Before,
                    Anchor = anchor,
                };
                t.SetColumnWidths(200);
                t.AddRow().AddCell("R01");
                d.Add(t);
                break;
            case "list":
                var l = new ListElement(ListStyle.Unordered) { DefaultStyle = body, Caption = cap, Anchor = anchor };
                l.Add("I01");
                d.Add(l);
                break;
            default:
                d.Add(Picture(cap, anchor));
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
        "F: unpaired high surrogate, embedded primary",
    ];

    [Fact]
    public void ACaptionsRunsAreRefusedAsAParagraphsRunsAre()
    {
        using var other = new Document();
        var foreign = other.LoadTrueTypeFont(DejaVuPath);
        var foreignChain = other.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var report = new StringBuilder();
        var agree = 0;
        var pinned = 0;
        var unexpectedNaming = new StringBuilder();
        var total = 0;
        var inputs = Inputs(foreign, foreignChain);
        foreach (var input in inputs)
            foreach (var holder in Holders)
            {
                void Elsewhere(Document d, TextStyle body, bool before)
                {
                    var name = before ? input.Before : input.After;
                    if (name is not null) d.Add(new Paragraph([new TextRun("target", body) { Anchor = name }]));
                    if (input.Headings is { } headings && headings != "after" == before)
                    {
                        d.Add(new Heading("Intro", body) { Level = 0, Anchor = "h1" });
                        d.Add(new Heading(headings == "before-symbol" ? "Sub ⚹" : "Sub", body) { Level = 1, Anchor = "h2", Numbered = headings != "unnumbered" });
                    }
                }

                void Number(Document d)
                {
                    if (input.Headings is not null and not "none") d.HeadingNumbering = new HeadingNumbering();
                }

                var caption = Outcome(
                    (d, body) =>
                    {
                        Number(d);
                        Elsewhere(d, body, true);
                        var (cap, _) = input.Make(d, body);
                        AddHolder(d, holder, body, cap, null, input.HolderAnchor);
                        Elsewhere(d, body, false);
                    },
                    input.Claim);
                var paragraph = Outcome(
                    (d, body) =>
                    {
                        Number(d);
                        Elsewhere(d, body, true);
                        var (_, para) = input.Make(d, body);
                        AddHolder(d, holder, body, null, para, input.HolderAnchor);
                        Elsewhere(d, body, false);
                    },
                    input.Claim);
                total++;
                if (caption.Key == paragraph.Key) agree++;
                else if (Known.TryGetValue(input.Name, out var known) && known == (caption.Key, paragraph.Key)) pinned++;
                else report.AppendLine($"{input.Name}\t{holder}\tcaption={caption.Key}\tparagraph={paragraph.Key}");
                var refused = caption.Key != "SAVED" && !caption.Key.StartsWith("BUILD:", StringComparison.Ordinal);
                if (refused && TopLevel.Contains(holder))
                {
                    var named = caption.Message.Contains("caption", StringComparison.OrdinalIgnoreCase);
                    if (named == NotNamed.Contains(input.Name))
                        unexpectedNaming.AppendLine($"{input.Name}\t{holder}\tnamed={named}\t{caption.Message}");
                }
            }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"caption run differential: {agree} of {total} agree, {pinned} pinned disagreements, {inputs.Count} inputs over {Holders.Length} holders");
        Assert.Equal(inputs.Count * Holders.Length, total);
        Assert.Equal("", report.ToString());
        Assert.Equal("", unexpectedNaming.ToString());
        Assert.Equal(Holders.Length * Known.Count, pinned);
    }
}
