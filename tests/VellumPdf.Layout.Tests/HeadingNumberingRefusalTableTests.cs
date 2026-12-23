// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The refusal table of <see cref="HeadingNumbering"/> (#301), checked cell by cell. Each row of
/// <see cref="Rows"/> is one source and defect of that table, and the rows below it are the
/// table's conditions: the font of the style, the claim, whether
/// <see cref="Document.StrictDiagnostics"/> is on, and the element that holds the reference. The
/// expected outcome of a cell comes from the table's wording, written out in
/// <see cref="ForReference"/> and <see cref="ForHeading"/>, never read from the code under test.
/// When a row of the table changes, change the matching rule here. The table covers a reference in
/// content the document lays out and draws with its own renderers. The hosts outside that (a
/// renderer of yours, a renderer that skips a part, a list level the document does not draw) are
/// not asserted by the table's contract; <see cref="PinnedToday_outsideTheTable_notAContract"/> pins
/// what they do now and is not a contract.
/// </summary>
public sealed class HeadingNumberingRefusalTableTests
{
    private const char Snow = '☃';
    private static readonly TextStyle Helvetica = new() { Font = Standard14.Helvetica, FontSize = 12 };

    private static readonly string[] Fonts = ["Std14", "Emb", "ChainLacks", "ChainCovers", "StdChain"];

    // Every host the code distinguishes (the hosts table of the review of #797), each a place a
    // reference can sit. "customtbl" is the control for "custom": a TableRenderer, not a
    // ParagraphRenderer, in the same wrapper. "list3off" is a level-3 item with
    // DrawNestedListLevels unset, "list3" the same with it set.
    private static readonly string[] Hosts =
        ["para", "cell", "cellhdr", "list1", "list2", "list3", "list3off", "list101", "noteblock", "block", "blockart", "custom", "customtbl",
         "bare", "barelist1", "barelist3", "baretbl", "bareskippara", "bareskiptbl", "bareskiplist"];

    // A ParagraphRenderer, ListRenderer or TableRenderer added with Document.Add(IRenderer): the
    // walk reads it as its element, so each equals the element host it is mapped to here.
    private static string ElementHost(string host) => host switch
    {
        "bare" => "para",
        "barelist1" => "list1",
        "barelist3" => "list3",
        "baretbl" => "cell",
        _ => host,
    };

    // The hosts that take every row of the table as a paragraph does, bar the one cell difference
    // (a title's U+2003, which a cell reads as itself).
    private static readonly string[] LikeParagraph = ["para", "cell", "cellhdr", "list1", "list2", "noteblock", "block"];
    private static readonly string[] EmbeddedFonts = ["Emb", "ChainCovers"];
    private static readonly PdfConformance[] Claims =
        [PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a, PdfConformance.PdfUA1];

    // Free: the cell is not asserted.
    private enum Kind { Saved, Before, After, Free }

    // A renderer of yours, of a type the walk has no case for. Pins today's behaviour; not a contract.
    private sealed class Wrap(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    /// <param name="Kind">Saved, refused before any layout (the retry repeats the message), or after
    /// it (the retry says the document cannot be saved again).</param>
    /// <param name="Exception">The exception type of the first attempt.</param>
    /// <param name="Any">Text of which the message holds at least one.</param>
    private sealed record Expect(Kind Kind, Type? Exception = null, params string[] Any);

    private sealed record Setting(string Font, PdfConformance Claim, bool Strict, string Host)
    {
        public bool PdfA => Claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;
        public override string ToString() => $"{Font}/{Claim}/{(Strict ? "strict" : "lax")}/{Host}";
    }

    /// <summary>What a row's document holds and what its defect is.</summary>
    private sealed record Props(
        bool Snow = false, bool Surrogate = false, bool HelveticaHeading = false, bool ForeignFont = false,
        bool ForeignChain = false, string? Anchor = null);

    private sealed record Row(
        string Id, string[] Fonts, string[] Hosts, Func<Setting, bool, Document> Make, Func<Setting, Expect> Expected,
        bool Strict = true);

    private static Document NewDoc(Setting s, HeadingNumbering? numbering)
    {
        var doc = FontReportSupport.NewDocument(s.Claim);
        doc.PageSize = new PdfRectangle(0, 0, 600, 700);
        doc.Margins = new EdgeInsets(30);
        doc.StrictDiagnostics = s.Strict;
        if (s.Claim != PdfConformance.None)
        {
            doc.Language = "en";
            doc.Info.Title = "Refusal table";
            if (s.Claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1) doc.Tagged = true;
        }

        doc.HeadingNumbering = numbering;
        doc.DrawNestedListLevels = s.Host is "list3" or "list101" or "barelist3";
        return doc;
    }

    private static string FontFile(string name) => Path.Combine(FontReportSupport.FontsDir, name + ".ttf");

    private static TextStyle StyleOf(Document doc, string font)
    {
        switch (font)
        {
            case "Std14":
                return Helvetica;
            case "Emb":
                return new TextStyle { FontRef = doc.UseTrueTypeFont(File.ReadAllBytes(FontFile("LiberationSans-Regular"))), FontSize = 12 };
            case "ChainLacks":
                var sans = doc.UseTrueTypeFont(File.ReadAllBytes(FontFile("LiberationSans-Regular")));
                return new TextStyle { FontRef = sans, FontSize = 12, FallbackFonts = [sans] };
            case "Synthetic":
                // A font that covers only the characters of the label and lacks U+2003.
                var synthetic = doc.UseTrueTypeFont(FontReportSupport.SyntheticOutlineFont("SynLabel", ' ', '.', '1', 'A', 'B'));
                return new TextStyle { FontRef = synthetic, FontSize = 12, FallbackFonts = [synthetic] };
            case "ChainCovers":
                return new TextStyle
                {
                    FontRef = doc.UseTrueTypeFont(File.ReadAllBytes(FontFile("LiberationSans-Regular"))),
                    FontSize = 12,
                    FallbackFonts = [doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes)],
                };
            default:
                return new TextStyle
                {
                    Font = Standard14.Helvetica,
                    FontSize = 12,
                    FallbackFonts = [doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes)],
                };
        }
    }

    private static TextStyle Copy(
        TextStyle s, double? size = null, ColorRgb? colour = null, string? uri = null, string? anchor = null,
        EmbeddedFontHandle[]? chain = null) => new()
        {
            FontRef = s.FontRef,
            FontSize = size ?? s.FontSize,
            Color = colour ?? s.Color,
            LinkUri = uri ?? s.LinkUri,
            LinkAnchor = anchor ?? s.LinkAnchor,
            FallbackFonts = chain ?? s.FallbackFonts,
        };

    private static TextStyle DejaVu(Document doc) => new() { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 };

    // A handle another document embedded, under a resource name this document does not define: the
    // other document embeds five fonts first, so the handle is its sixth, and none of the document's
    // own fonts is the sixth.
    private static EmbeddedFontHandle Foreign()
    {
        var other = new Document();
        foreach (var name in new[] { "LiberationMono-Regular", "LiberationSerif-Regular", "LiberationMono-Bold", "LiberationSerif-Bold", "LiberationSans-Bold" })
            other.UseTrueTypeFont(File.ReadAllBytes(FontFile(name)));
        return other.UseTrueTypeFont(File.ReadAllBytes(FontFile("LiberationSans-Italic")));
    }

    private static void Place(Document doc, string host, TextRun run)
    {
        var wrap = DejaVu(doc);
        switch (host)
        {
            case "para":
                doc.Add(new Paragraph([run]));
                break;
            case "cell":
                var table = new Elements.Table.TableElement();
                table.AddRow().AddCell(new Elements.Table.Cell([run]));
                doc.Add(table);
                break;
            case "cellhdr":
                var withHeader = new Elements.Table.TableElement();
                withHeader.AddHeaderRow().AddCell(new Elements.Table.Cell([run]));
                withHeader.AddRow().AddCell(new Elements.Table.Cell([new TextRun("body", wrap)]));
                doc.Add(withHeader);
                break;
            case "list1":
                doc.Add(new ListElement { DefaultStyle = wrap }.Add(new ListItem([run])));
                break;
            case "heading":
                doc.Add(new Heading([new TextRun("x", wrap), run]));
                break;
            case "noteblock":
                doc.Add(new NoteBlock().Add(new Paragraph([run])));
                break;
            case "block":
                doc.Add(new AnchoredBlock(300).Add(new Paragraph([run])));
                break;
            case "blockart":
                doc.Add(new AnchoredBlock(300) { IsArtifact = true }.Add(new Paragraph([run])));
                break;
            case "bare":
                doc.Add((IRenderer)new ParagraphRenderer(new Paragraph([run])));
                break;
            case "barelist1":
                doc.Add(new ListRenderer(new ListElement { DefaultStyle = wrap }.Add(new ListItem([run]))));
                break;
            case "barelist3":
                var deep = new ListItem([run]);
                for (var level = 2; level >= 1; level--) deep = new ListItem("x", wrap).AddChild(deep);
                doc.Add(new ListRenderer(new ListElement { DefaultStyle = wrap }.Add(deep)));
                break;
            case "baretbl":
                var bare = new Elements.Table.TableElement();
                bare.AddRow().AddCell(new Elements.Table.Cell([run]));
                doc.Add(new TableRenderer(bare));
                break;
            case "bareskippara":
                var longRuns = new List<TextRun> { run };
                for (var i = 0; i < 60; i++) longRuns.Add(new TextRun(" word", wrap));
                doc.Add((IRenderer)new ParagraphRenderer(new Paragraph(longRuns), startLine: 1));
                break;
            case "bareskiptbl":
                var skipTable = new Elements.Table.TableElement();
                skipTable.AddRow().AddCell(new Elements.Table.Cell([run]));
                skipTable.AddRow().AddCell(new Elements.Table.Cell([new TextRun("second row", wrap)]));
                doc.Add(new TableRenderer(skipTable, startRow: 1));
                break;
            case "bareskiplist":
                doc.Add(new ListRenderer(new ListElement { DefaultStyle = wrap }
                    .Add(new ListItem([run])).Add(new ListItem("second item", wrap)), startItem: 1));
                break;
            case "custom":
                doc.Add(new Wrap(new ParagraphRenderer(new Paragraph([run]))));
                break;
            case "customtbl":
                var held = new Elements.Table.TableElement();
                held.AddRow().AddCell(new Elements.Table.Cell([run]));
                doc.Add(new Wrap(new TableRenderer(held)));
                break;
            default:
                var node = new ListItem([run]);
                for (var level = (host == "list2" ? 2 : host is "list3" or "list3off" ? 3 : 101) - 1; level >= 1; level--)
                    node = new ListItem("x", wrap).AddChild(node);
                doc.Add(new ListElement { DefaultStyle = wrap }.Add(node));
                break;
        }
    }

    // Heading "a" at level 0 and heading "h" at level 1, so the label of "h" is 1<separator>1.
    private static Document Label(
        Setting s, bool noReference, HeadingNumbering? numbering, bool helveticaHeading, string title, bool includeTitle,
        string anchor = "h", Func<TextStyle, TextStyle>? alter = null)
    {
        var doc = NewDoc(s, numbering);
        var headingStyle = helveticaHeading ? Helvetica : DejaVu(doc);
        doc.Add(new Heading("First", headingStyle) { Anchor = "a" });
        doc.Add(new Heading(title, headingStyle) { Level = 1, Anchor = "h" });
        var style = StyleOf(doc, s.Font);
        if (alter is not null) style = alter(style);
        if (!noReference) Place(doc, s.Host, TextRun.HeadingReference(anchor, style, includeTitle));
        return doc;
    }

    private static HeadingNumbering Num(string separator = ".", string titleSeparator = " ", string suffix = "") =>
        new() { Separator = separator, TitleSeparator = titleSeparator, Suffix = suffix };

    // ── The expectations: one function for each family of rows, in the order the table gives ──

    // A renderer that skips the part holding the reference (startLine, startRow or startItem of 1):
    // the save reads the reference but never draws it, so only the rows refused before the layout are
    // asserted; every other cell is left free. Pins today's behaviour; not a contract.
    private static Expect ForReference(string id, Props p, Setting s)
    {
        if (!s.Host.StartsWith("bareskip", StringComparison.Ordinal)) return ForReferenceRead(id, p, s);
        var read = ForReferenceRead(id, p, s with { Host = s.Host switch { "bareskippara" => "para", "bareskiptbl" => "cell", _ => "list1" } });
        return read.Kind == Kind.Before ? read : new(Kind.Free);
    }

    private static Expect ForReferenceRead(string id, Props p, Setting s)
    {
        s = s with { Host = ElementHost(s.Host) };
        if (s.Claim == PdfConformance.PdfUA1 && id == "A-reserved-generated")
            return new(Kind.Before, typeof(InvalidOperationException), "which a PDF/UA-1 claim refuses");

        // A reference an artifact block holds is refused by the block, ahead of the table.
        if (s.Host == "blockart")
            return new(Kind.Before, typeof(InvalidOperationException), "is an artifact and holds a page reference");

        // A renderer of yours is not read before the layout. Pins today's behaviour; not a contract.
        if (s.Host is "custom" or "customtbl") return ForCustomRenderer(id, p, s);

        // A link in a table cell is still refused under PDF/UA-1; the other hosts tag it (#550).
        if (s.Claim == PdfConformance.PdfUA1 && s.Host is "cell" or "cellhdr")
            return new(Kind.Before, typeof(InvalidOperationException), "which a PDF/UA-1 claim refuses");
        var claimed = s.Claim != PdfConformance.None;
        switch (p.Anchor)
        {
            case "reserved": return new(Kind.Before, typeof(InvalidOperationException), "starts with \"_vellum-\"");
            case "nonum": return new(Kind.Before, typeof(InvalidOperationException), "has no HeadingNumbering");
            case "inheading": return new(Kind.Before, typeof(InvalidOperationException), "inside a heading");
            case "linkstyle": return new(Kind.Before, typeof(InvalidOperationException), "is given a style that sets");
        }

        var read = s.Host is not ("list101" or "list3off");
        var late = p.Anchor == "late";
        if (s.Font == "StdChain" && claimed && read && !(late && s.Host == "list3"))
            return new(Kind.Before, typeof(InvalidOperationException), "gives a style a fallback chain and sets its FontRef");
        if (late)
            return new(Kind.Before, typeof(InvalidOperationException),
                "not on a heading's own Anchor", "Numbered set to false", "no element holds an anchor of that name");
        if (p.ForeignChain && read) return new(Kind.Before, typeof(ArgumentException), "that another document embedded");
        if (p.Snow && s.Font == "ChainLacks" && claimed && read)
            return new(Kind.Before, typeof(InvalidOperationException), "the label of the heading reference");
        if (p.ForeignFont && LikeParagraph.Contains(s.Host))
            return new(Kind.After, typeof(ArgumentException), "belongs to a different document");
        if (p.Surrogate && s.Font is "Emb" or "ChainLacks" or "ChainCovers" && read)
            return new(Kind.After, typeof(ArgumentException));

        // A level-3 item with a foreign font is not drawn; the table says not to rely on it.
        if (s.Host == "list3" && p.ForeignFont) return new(Kind.Free);
        if (s.Strict && ReportsDiagnostic(id, p, s))
            return new(Kind.After, typeof(InvalidOperationException), "StrictDiagnostics refused the save");
        return new(Kind.Saved);
    }

    // The diagnostics the layout reports for the document of a row: a list past the depth it draws,
    // a Standard 14 font under a PDF/A claim, a character the font cannot encode or has no glyph
    // for, and the same for the Helvetica heading of the title rows.
    private static bool ReportsDiagnostic(string id, Props p, Setting s) =>
        s.Host is "list101" or "list3off"
        || (s.Claim != PdfConformance.None && s.Font == "Std14")
        || (p.Snow && s.Font is "Std14" or "Emb" or "ChainLacks")
        || p.HelveticaHeading
        || (id == "L-title-emsp" && s is { Host: "cell" or "cellhdr", Font: "Std14", Claim: PdfConformance.None });

    // What a reference in a renderer of yours does today. Pins today's behaviour; not a contract.
    private static Expect ForCustomRenderer(string id, Props p, Setting s)
    {
        if (s.Font == "StdChain" && s.Claim != PdfConformance.None)
            return new(Kind.After, typeof(InvalidOperationException), "gives a style a fallback chain and sets its FontRef");
        if (p.ForeignChain) return new(Kind.After, typeof(ArgumentException), "gives its style a fallback font");
        if (s.Claim == PdfConformance.PdfUA1 && s.Host == "customtbl")
            return new(Kind.After, typeof(InvalidOperationException), "A link in a table cell to the anchor");
        if (id is "A-unknown" or "A-reserved" or "A-reserved-nonum")
            return new(
                Kind.After, typeof(InvalidOperationException),
                s.Host == "customtbl" ? "A link in a table cell names the anchor" : "A link in a run of text names the anchor");
        return new(Kind.After, typeof(InvalidOperationException), "was laid out by a renderer the document did not find it in");
    }

    private static Expect ForHeading(string id, Setting s)
    {
        var claimed = s.Claim != PdfConformance.None;
        if (s.Font == "StdChain" && claimed)
            return new(Kind.Before, typeof(InvalidOperationException), "gives a style a fallback chain and sets its FontRef");
        switch (id)
        {
            case "N-first-size-nan": return new(Kind.Before, typeof(InvalidOperationException), "a font size of NaN");
            case "N-first-colour-nan": return new(Kind.Before, typeof(InvalidOperationException), "a text colour whose red channel is NaN");
            case "N-first-undef-std14": return new(Kind.Before, typeof(InvalidOperationException), "the undefined Standard-14 value 99");
            case "N-first-foreign-font":
            case "N-first-foreign-font-text":
                return new(Kind.Before, typeof(InvalidOperationException), "belongs to a different document");
        }

        var snow = id is "N-sep-undraw" or "N-tsep-undraw" or "N-suffix-undraw";
        if (snow && s.Font == "ChainLacks" && claimed)
            return new(Kind.Before, typeof(InvalidOperationException), "the number drawn before its text");
        if (s.Strict && ((claimed && s.Font == "Std14") || (snow && s.Font is "Std14" or "Emb" or "ChainLacks")))
            return new(Kind.After, typeof(InvalidOperationException), "StrictDiagnostics refused the save");
        return new(Kind.Saved);
    }

    // ── The rows ─────────────────────────────────────────────────────────────

    private static readonly Dictionary<string, Row> Table = BuildTable();

    private static Dictionary<string, Row> BuildTable()
    {
        var rows = new Dictionary<string, Row>();

        void Ref(string id, Props p, Func<Setting, bool, Document> make, string[]? fonts = null, string[]? hosts = null) =>
            rows[id] = new Row(id, fonts ?? Fonts, hosts ?? Hosts, make, s => ForReference(id, p, s));

        // The label's own text: the separators, the title, the suffix that a label does not print.
        Ref("L-ctl-number", new(), (s, n) => Label(s, n, Num(), false, "Second", false));
        Ref("L-ctl-title", new(), (s, n) => Label(s, n, Num(), false, "Second", true));
        Ref("L-sep-undraw", new(Snow: true), (s, n) => Label(s, n, Num(separator: "" + Snow), false, "Second", false));
        Ref("L-sep-undraw-title", new(Snow: true), (s, n) => Label(s, n, Num(separator: "" + Snow), false, "Second", true));
        Ref("L-tsep-undraw-title", new(Snow: true), (s, n) => Label(s, n, Num(titleSeparator: "" + Snow), false, "Second", true));
        Ref("L-tsep-undraw-number", new(), (s, n) => Label(s, n, Num(titleSeparator: "" + Snow), false, "Second", false));
        Ref("L-suffix-undraw-number", new(), (s, n) => Label(s, n, Num(suffix: "" + Snow), false, "Second", false));
        Ref("L-suffix-undraw-title", new(), (s, n) => Label(s, n, Num(suffix: "" + Snow), false, "Second", true));
        Ref("L-title-undraw", new(Snow: true), (s, n) => Label(s, n, Num(), false, "A" + Snow, true));
        Ref("L-title-undraw-number", new(), (s, n) => Label(s, n, Num(), false, "A" + Snow, false));
        Ref("L-title-emsp", new(), (s, n) => Label(s, n, Num(), false, "A B", true));
        Ref("L-title-ctrl", new(), (s, n) => Label(s, n, Num(), false, "A\tB", true));

        // U+2003 in a title: a paragraph and a list item (level 3 with the setting on included) read
        // it as a space, a table cell as itself, and the font covers neither it nor any fallback, so
        // only the cell is refused under PDF/A. The row's population is the Synthetic font, the five
        // claims and strict off; the cell's refusal is under the three PDF/A claims.
        rows["L-title-emsp-synthetic"] = new Row(
            "L-title-emsp-synthetic", ["Synthetic"], [.. LikeParagraph, "list3"],
            (s, n) => Label(s, n, Num(), false, "A B", true),
            s => s.Claim == PdfConformance.PdfUA1 && s.Host is "cell" or "cellhdr"
                ? new(Kind.Before, typeof(InvalidOperationException), "which a PDF/UA-1 claim refuses")
                : s is { Host: "cell" or "cellhdr" } && s.PdfA
                    ? new(Kind.Before, typeof(InvalidOperationException), "the label of the heading reference")
                    : new(Kind.Saved),
            Strict: false);

        // The six shapes of unpaired surrogate the accessors test, in a title, in a Helvetica heading
        // so that the heading alone saves.
        var surrogate = new Props(Surrogate: true, HelveticaHeading: true);
        Ref("L-title-surr-high", surrogate, (s, n) => Label(s, n, Num(), true, "A\uD800", true));
        Ref("L-title-surr-low", surrogate, (s, n) => Label(s, n, Num(), true, "A\uDC00B", true));
        Ref("L-title-surr-reversed", surrogate, (s, n) => Label(s, n, Num(), true, "\uDE00\uD83D", true));
        // The valid pair in front is U+1F600, which the chain of ChainLacks does not cover, so that
        // style is refused for it before the layout reaches the lone surrogate.
        Ref("L-title-surr-pair-then-low", surrogate with { Snow = true }, (s, n) => Label(s, n, Num(), true, "😀\uDC00", true));
        Ref("L-title-surr-pair-then-high", surrogate with { Snow = true }, (s, n) => Label(s, n, Num(), true, "\uD83D\uDE00\uD800", true));
        Ref("L-title-surr-high-letter", surrogate, (s, n) => Label(s, n, Num(), true, "A\uD800B", true));
        Ref("L-title-surr-number-only", new(HelveticaHeading: true), (s, n) => Label(s, n, Num(), true, "A\uD800", false));

        // The reference's own style: a handle another document made.
        Ref("L-refstyle-foreignfont", new(ForeignFont: true),
            (s, n) => { var f = Foreign(); return Label(s, n, Num(), false, "Second", false, alter: _ => new TextStyle { FontRef = f, FontSize = 12 }); },
            EmbeddedFonts);
        Ref("L-refstyle-foreignchain", new(ForeignChain: true),
            (s, n) => { var f = Foreign(); return Label(s, n, Num(), false, "Second", false, alter: t => Copy(t, chain: [f])); },
            EmbeddedFonts);

        // The anchor.
        Ref("A-ok", new(), (s, n) => Label(s, n, Num(), false, "Second", false));
        Ref("A-reserved", new(Anchor: "reserved"), (s, n) => Label(s, n, Num(), false, "Second", false, "_vellum-toc-0"));
        Ref("A-reserved-nonum", new(Anchor: "reserved"), (s, n) => Label(s, n, null, false, "Second", false, "_vellum-toc-0"));
        Ref("A-reserved-generated", new(Anchor: "reserved"), (s, n) =>
        {
            // The name the table of contents gives the heading it generates a destination for.
            var doc = NewDoc(s, Num());
            doc.Add(new TableOfContents());
            doc.Add(new Heading("Gen", DejaVu(doc)));
            Place(doc, s.Host, TextRun.HeadingReference("_vellum-toc-1", StyleOf(doc, s.Font), true));
            return doc;
        });
        Ref("A-nonum", new(Anchor: "nonum"), (s, n) => Label(s, n, null, false, "Second", false));
        Ref("A-linkstyle-uri", new(Anchor: "linkstyle"),
            (s, n) => Label(s, n, Num(), false, "Second", false, alter: t => Copy(t, uri: "https://example.com/")));
        Ref("A-linkstyle-anchor", new(Anchor: "linkstyle"), (s, n) => Label(s, n, Num(), false, "Second", false, alter: t => Copy(t, anchor: "a")));
        Ref("A-unknown", new(Anchor: "late"), (s, n) => Label(s, n, Num(), false, "Second", false, "nope"));
        Ref("A-nonheading", new(Anchor: "late"), (s, n) =>
        {
            var doc = NewDoc(s, Num());
            doc.Add(new Heading("First", DejaVu(doc)));
            doc.Add(new Paragraph("target", DejaVu(doc)) { Anchor = "p" });
            Place(doc, s.Host, TextRun.HeadingReference("p", StyleOf(doc, s.Font)));
            return doc;
        });
        Ref("A-runanchor", new(Anchor: "late"), (s, n) =>
        {
            var doc = NewDoc(s, Num());
            doc.Add(new Heading([new TextRun("x", DejaVu(doc)) { Anchor = "r" }]));
            Place(doc, s.Host, TextRun.HeadingReference("r", StyleOf(doc, s.Font)));
            return doc;
        });
        Ref("A-unnumbered", new(Anchor: "late"), (s, n) =>
        {
            var doc = NewDoc(s, Num());
            doc.Add(new Heading("First", DejaVu(doc)));
            doc.Add(new Heading("Un", DejaVu(doc)) { Anchor = "u", Numbered = false });
            Place(doc, s.Host, TextRun.HeadingReference("u", StyleOf(doc, s.Font)));
            return doc;
        });
        Ref("A-inheading", new(Anchor: "inheading"), (s, n) =>
        {
            var doc = NewDoc(s, Num());
            doc.Add(new Heading("First", DejaVu(doc)) { Anchor = "a" });
            Place(doc, "heading", TextRun.HeadingReference("a", StyleOf(doc, s.Font)));
            return doc;
        }, hosts: ["heading"]);
        Ref("A-inheading-reserved", new(Anchor: "reserved"), (s, n) =>
        {
            var doc = NewDoc(s, Num());
            doc.Add(new Heading("First", DejaVu(doc)) { Anchor = "a" });
            Place(doc, "heading", TextRun.HeadingReference("_vellum-x", StyleOf(doc, s.Font)));
            return doc;
        }, hosts: ["heading"]);

        // The number: the text of the separators in the heading's own style, and the style of the first run.
        void Head(string id, Func<Setting, Document> make, string[]? fonts = null) =>
            rows[id] = new Row(id, fonts ?? Fonts, ["heading"], (s, _) => make(s), s => ForHeading(id, s));

        Document Heads(Setting s, HeadingNumbering numbering)
        {
            var doc = NewDoc(s, numbering);
            var style = StyleOf(doc, s.Font);
            doc.Add(new Heading("A", style));
            doc.Add(new Heading("B", style) { Level = 1 });
            return doc;
        }

        Document FirstRun(Setting s, Func<TextStyle, (TextStyle First, string Text)> make)
        {
            var doc = NewDoc(s, Num());
            var style = StyleOf(doc, s.Font);
            var (first, text) = make(style);
            doc.Add(new Heading([new TextRun(text, first), new TextRun("Title", style)]));
            return doc;
        }

        Head("N-ctl", s => Heads(s, Num()));
        Head("N-sep-undraw", s => Heads(s, Num(separator: "" + Snow)));
        Head("N-tsep-undraw", s => Heads(s, Num(titleSeparator: "" + Snow)));
        Head("N-suffix-undraw", s => Heads(s, Num(suffix: "" + Snow)));
        Head("N-first-empty", s => FirstRun(s, t => (t, "")));
        Head("N-first-space", s => FirstRun(s, t => (t, " ")));
        Head("N-first-link", s => FirstRun(s, t => (Copy(t, uri: "https://example.com/"), "")));
        Head("N-first-size-nan", s => FirstRun(s, t => (Copy(t, size: double.NaN), "")));
        Head("N-first-colour-nan", s => FirstRun(s, t => (Copy(t, colour: new ColorRgb(double.NaN, 0, 0)), "")));
        Head("N-first-undef-std14", s => FirstRun(s, _ => (new TextStyle { Font = (Standard14)99, FontSize = 12 }, "")), ["Std14"]);
        Head("N-first-foreign-font", s => FirstRun(s, _ => (new TextStyle { FontRef = Foreign(), FontSize = 12 }, "")), EmbeddedFonts);
        Head("N-first-foreign-font-text", s => FirstRun(s, _ => (new TextStyle { FontRef = Foreign(), FontSize = 12 }, "T")), EmbeddedFonts);
        return rows;
    }

    private const string Accessors = "C-accessors";

    public static TheoryData<string> Rows() => [Accessors, .. Table.Keys];

    // Separator, Suffix and TitleSeparator refuse null and an unpaired surrogate themselves, whatever
    // the document: the accessor takes none. A surrogate pair, however placed, is accepted.
    private static void CheckAccessors()
    {
        (string Name, string? Text, Type? Exception)[] shapes =
        [
            ("high then letter", "A\uD800B", typeof(ArgumentException)),
            ("low", "A\uDC00B", typeof(ArgumentException)),
            ("reversed pair", "\uDE00\uD83D", typeof(ArgumentException)),
            ("pair then low", "😀\uDC00", typeof(ArgumentException)),
            ("pair then high", "😀\uD800", typeof(ArgumentException)),
            ("high at the end", "A\uD800", typeof(ArgumentException)),
            ("valid pair", "😀", null),
            ("empty", "", null),
            ("null", null, typeof(ArgumentNullException)),
        ];
        foreach (var source in new[] { "Separator", "Suffix", "TitleSeparator" })
            foreach (var (name, text, exception) in shapes)
            {
                var thrown = Record.Exception(() => _ = source switch
                {
                    "Separator" => new HeadingNumbering { Separator = text! },
                    "Suffix" => new HeadingNumbering { Suffix = text! },
                    _ => new HeadingNumbering { TitleSeparator = text! },
                });
                Assert.True(
                    thrown?.GetType() == exception,
                    $"{source}, {name}: expected {exception?.Name ?? "no exception"}, got {thrown?.GetType().Name ?? "none"}");
            }
    }

    public static TheoryData<string, char, bool> ControlCases()
    {
        var data = new TheoryData<string, char, bool>();
        foreach (var property in new[] { "Separator", "TitleSeparator", "Suffix" })
            foreach (var c in new[] { '\u0000', '\u0009', '\u000A', '\u001F', '\u007F', '\u0085', '\u009F' })
                foreach (var middle in new[] { false, true })
                    data.Add(property, c, middle);
        return data;
    }

    private static string SetText(string property, string value) => property switch
    {
        "Separator" => new HeadingNumbering { Separator = value }.Separator,
        "TitleSeparator" => new HeadingNumbering { TitleSeparator = value }.TitleSeparator,
        _ => new HeadingNumbering { Suffix = value }.Suffix,
    };

    [Theory]
    [MemberData(nameof(ControlCases))]
    public void TheAccessorsRefuseAControlCharacter(string property, char c, bool middle)
    {
        var value = middle ? "ab" + c + "d" : c + "ab";
        var index = middle ? 2 : 0;
        var ex = Assert.Throws<ArgumentException>(() => SetText(property, value));
        Assert.Equal("value", ex.ParamName);
        Assert.Contains($"U+{(int)c:X4} at index {index}", ex.Message);
    }

    [Theory]
    [InlineData("Separator")]
    [InlineData("TitleSeparator")]
    [InlineData("Suffix")]
    public void TheAccessorsKeepWhatIsNotAControlCharacter(string property)
    {
        foreach (var value in new[] { " ", "~", " ", "¡", " ", "a😀b", "" })
            Assert.Equal(value, SetText(property, value));
    }

    [Theory]
    [InlineData("Separator")]
    [InlineData("TitleSeparator")]
    [InlineData("Suffix")]
    public void TheSurrogateRefusalKeepsItsMessageAndComesFirst(string property)
    {
        var ex = Assert.Throws<ArgumentException>(() => SetText(property, "a\uD800b"));
        Assert.Equal("The text holds an unpaired surrogate, U+D800 at index 1. (Parameter 'value')", ex.Message);
        // A control character before the surrogate does not change which refusal is raised.
        var both = Assert.Throws<ArgumentException>(() => SetText(property, "\t\uD800"));
        Assert.Equal("The text holds an unpaired surrogate, U+D800 at index 1. (Parameter 'value')", both.Message);
        var nul = Assert.Throws<ArgumentNullException>(() => SetText(property, null!));
        Assert.Equal("value", nul.ParamName);
    }

    // ── The run ──────────────────────────────────────────────────────────────

    private static (Kind Kind, Exception? First) Outcome(Document doc)
    {
        Exception? first;
        try
        {
            using var stream = new MemoryStream();
            doc.Save(stream);
            return (Kind.Saved, null);
        }
        catch (Exception e)
        {
            first = e;
        }

        try
        {
            using var stream = new MemoryStream();
            doc.Save(stream);
            return (Kind.Saved, first);
        }
        catch (Exception retry)
        {
            var again = retry.Message.Contains("cannot be saved again", StringComparison.Ordinal);
            return (again ? Kind.After : Kind.Before, first);
        }
    }

    // The hosts outside the table's contract. Pins today's behaviour; not a contract. See
    // PinnedToday_outsideTheTable_notAContract.
    private static readonly string[] Pinned =
        ["custom", "customtbl", "list3off", "list101", "bareskippara", "bareskiptbl", "bareskiplist"];

    // Every cell of a row: each font, each claim, each host, with StrictDiagnostics off and on.
    private static IEnumerable<Setting> Settings(Row row, bool pinned = false)
    {
        foreach (var font in row.Fonts)
            foreach (var claim in Claims)
                foreach (var host in row.Hosts.Where(h => Pinned.Contains(h) == pinned))
                {
                    yield return new Setting(font, claim, false, host);
                    if (row.Strict) yield return new Setting(font, claim, true, host);
                }
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void EveryCellOfTheRow_givesWhatTheTableSays(string id)
    {
        if (id == Accessors)
        {
            CheckAccessors();
            return;
        }

        CheckRow(id, false);
    }

    // Pins today's behaviour for a reference in a renderer of yours, in a part a renderer skips, and
    // at a list level the document does not draw; not a contract (see HeadingNumbering). A change
    // here is a decision, not a regression.
    public static TheoryData<string> PinnedRows() =>
        [.. Table.Where(r => r.Value.Hosts.Any(Pinned.Contains)).Select(r => r.Key)];

    // Mirrors the scope sentence of the HeadingNumbering remarks.
    [Fact]
    public void TheTwoTheoriesRunExactlyTheHostsTheRuleNames()
    {
        string[] covered =
            ["para", "cell", "cellhdr", "list1", "list2", "list3", "noteblock", "block", "blockart",
             "bare", "barelist1", "barelist3", "baretbl"];
        string[] outside =
            ["custom", "customtbl", "list3off", "list101", "bareskippara", "bareskiptbl", "bareskiplist"];
        Assert.Equal(covered.Order(), Hosts.Except(Pinned).Order());
        Assert.Equal(outside.Order(), Pinned.Order());
        Assert.Empty(Pinned.Except(Hosts));
    }

    [Theory]
    [MemberData(nameof(PinnedRows))]
    public void PinnedToday_outsideTheTable_notAContract(string id) => CheckRow(id, true);

    private static void CheckRow(string id, bool pinned)
    {
        var row = Table[id];
        var wrong = new List<string>();
        var cells = 0;
        var refused = 0;
        foreach (var setting in Settings(row, pinned))
        {
            cells++;
            var expected = row.Expected(setting);
            if (expected.Kind == Kind.Free) continue;
            using var doc = row.Make(setting, false);
            var (kind, thrown) = Outcome(doc);
            if (kind != Kind.Saved) refused++;
            var message = thrown?.Message ?? "";
            var ok = kind == expected.Kind
                && (expected.Exception is null || thrown?.GetType() == expected.Exception)
                && (expected.Any.Length == 0 || expected.Any.Any(a => message.Contains(a, StringComparison.Ordinal)));
            if (!ok)
                wrong.Add($"{setting}: expected {expected.Kind} {expected.Exception?.Name} [{string.Join(" | ", expected.Any)}], "
                    + $"got {kind} {thrown?.GetType().Name} {message[..Math.Min(message.Length, 100)]}");
        }

        Assert.True(pinned || cells > 0);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {cells} cells of {id} differ:\n" + string.Join("\n", wrong.Take(12)));

        // The fixture holds the defect: a row whose expectation is a refusal somewhere refused somewhere.
        var anyRefusal = Settings(row, pinned).Any(s => row.Expected(s).Kind is Kind.Before or Kind.After);
        Assert.Equal(anyRefusal, refused > 0);
    }

    // Which refusal is raised when one reference meets two: the first in the table's order. The
    // context adds one defect to the reference, the anchor adds the other.
    public static TheoryData<string> OrderContexts() =>
        ["none", "nonum", "inheading", "linkuri", "linkanchor", "ua1", "ua1+inheading", "ua1+nonum", "chainlabel"];

    [Theory]
    [MemberData(nameof(OrderContexts))]
    public void WhenAReferenceMeetsTwoRefusals_theFirstInTheTablesOrderIsRaised(string context)
    {
        // The order of the table, as the substring each refusal's message holds.
        string[] order =
        [
            "which a PDF/UA-1 claim refuses", "starts with \"_vellum-\"", "has no HeadingNumbering", "inside a heading",
            "is given a style that sets", "not on a heading's own Anchor", "Numbered set to false",
            "no element holds an anchor of that name", "the label of the heading reference",
        ];
        var contextDefects = context switch
        {
            "none" => Array.Empty<int>(),
            "nonum" => [2],
            "inheading" => [3],
            "linkuri" or "linkanchor" => [4],
            "ua1" => [0],
            "ua1+inheading" => [3],
            "ua1+nonum" => [0, 2],
            _ => [8],
        };
        var anchors = new Dictionary<string, (string Name, int Defect)>
        {
            ["reserved"] = ("_vellum-x", 1),
            ["unknown"] = ("nope", 7),
            ["nonheading"] = ("p", 5),
            ["unnumbered"] = ("u", 6),
            ["ok"] = ("h", -1),
        };
        foreach (var (key, (name, defect)) in anchors)
        {
            var claim = context.StartsWith("ua1", StringComparison.Ordinal) ? PdfConformance.PdfUA1
                : context == "chainlabel" ? PdfConformance.PdfA2b : PdfConformance.None;
            var font = context == "chainlabel" ? "ChainLacks" : claim == PdfConformance.None ? "Std14" : "Emb";
            // Under PDF/UA-1 a table cell is where a reference is still refused for the claim.
            var host = context.EndsWith("inheading", StringComparison.Ordinal) ? "heading"
                : context.StartsWith("ua1", StringComparison.Ordinal) ? "cell" : "para";
            var setting = new Setting(font, claim, false, host);
            using var doc = NewDoc(setting, context.EndsWith("nonum", StringComparison.Ordinal) ? null
                : context == "chainlabel" ? Num(separator: "" + Snow) : Num());
            var plain = DejaVu(doc);
            doc.Add(new Heading("First", plain) { Anchor = "a" });
            doc.Add(new Heading("Second", plain) { Level = 1, Anchor = "h" });
            doc.Add(new Paragraph("target", plain) { Anchor = "p" });
            doc.Add(new Heading("Un", plain) { Anchor = "u", Numbered = false });
            var style = StyleOf(doc, font);
            if (context == "linkuri") style = Copy(style, uri: "https://example.com/");
            if (context == "linkanchor") style = Copy(style, anchor: "a");
            Place(doc, host, TextRun.HeadingReference(name, style));

            var expected = contextDefects.Append(defect).Where(d => d >= 0).DefaultIfEmpty(-1).Min();
            var (kind, thrown) = Outcome(doc);
            if (expected < 0)
            {
                Assert.True(kind == Kind.Saved, $"{context} with the {key} anchor: expected a save, got {kind}");
                continue;
            }

            Assert.True(kind == Kind.Before, $"{context} with the {key} anchor: expected a refusal before layout, got {kind}");
            Assert.Contains(order[expected], thrown!.Message, StringComparison.Ordinal);
        }
    }
}
