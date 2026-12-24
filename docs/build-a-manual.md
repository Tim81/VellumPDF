# Build a manual with the Layout API

This page recreates the user manual that
[`samples/VellumPdf.Samples.Manual`](https://github.com/Tim81/VellumPDF/tree/main/samples/VellumPdf.Samples.Manual)
writes: a PDF/A-2u file with a title page, a contents list, numbered chapters, tables, a figure, note
boxes, appendices and an index. It uses `VellumPdf.Layout` and the bundled fonts of
`VellumPdf.Fonts.Standard14`. Every code block is copied from the file of the sample named with it, and
a test compares the two.

To see the result first, run the sample from the root of the repository:

```shell
dotnet run --project samples/VellumPdf.Samples.Manual -c Release -f net10.0 -- manual.pdf
```

This needs the .NET SDK that `global.json` names (11.0.101 or a later 11.0.1xx) and, for `-f net10.0`,
the .NET 10 runtime. With SDK 11 alone, use `-f net11.0`.

## What you need

You need VellumPdf 2.4.0 or later. In a new console project:

```shell
dotnet add package VellumPdf.Layout
dotnet add package VellumPdf.Fonts.Standard14
```

These are the `using` lines of the file that draws most of the manual, `ManualWriter.cs`:

<!-- from ManualWriter.cs -->
```csharp
using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using LayoutDocument = VellumPdf.Layout.Document;
```

The last line gives the Layout `Document` a name of its own. The sample needs that because its namespace
starts with `VellumPdf`, where `Document` is a namespace. The other files also use `VellumPdf.Document`,
for the page size, the conformance level and the style of a page label, and `VellumPdf.Fonts`.

The code is in four classes. `ManualDocument` sets up the document, `ManualStyles` holds the text styles,
`FrontMatter` adds the pages before chapter 1, and `ManualWriter` has one short method for each kind of
thing in a chapter.

## 1. Set up the document

Start with the margins, in points. This is in `PageGeometry.cs`.

<!-- from PageGeometry.cs -->
```csharp
public static class PageGeometry
{
    /// <summary>The margin on the binding side: the left of a right-hand page.</summary>
    public const double Inner = 84;

    /// <summary>The margin on the outer edge.</summary>
    public const double Outer = 54;

    /// <summary>The margin above the running header.</summary>
    public const double Top = 70;

    /// <summary>The margin below the running footer.</summary>
    public const double Bottom = 70;

    /// <summary>The width of the text.</summary>
    public static double TextWidth => PageSize.A4.Width - Inner - Outer;
}
```

Set the page, the claim and the language before you add anything. This is in `ManualDocument.cs`.

<!-- from ManualDocument.cs -->
```csharp
var doc = new LayoutDocument
{
    PageSize = PageSize.A4,
    Margins = new EdgeInsets(PageGeometry.Top, PageGeometry.Outer, PageGeometry.Bottom, PageGeometry.Inner),
    MirrorMargins = true,
    Conformance = PdfConformance.PdfA2u,
    Tagged = true,
    Language = "en-US",
    Timestamp = timestamp ?? IssueDate,
    DocumentId = documentId ?? DefaultDocumentId(),
    // An error the layout would only report, such as a character with no glyph, stops the save.
    StrictDiagnostics = true,
    // Every level of a nested list is drawn, a long address breaks after a slash or a
    // hyphen, and the space next to a bold word or a link has the style it is written in.
    DrawNestedListLevels = true,
    BreakLongWordsAtPlaces = true,
    KeepSpacesInTheirRun = true,
};
doc.Info.Title = "Aerolith AL-5 User Manual";
doc.Info.Author = "Aerolith Appliances (a fictitious company)";
doc.Info.Subject = "Operating and maintenance instructions for the Aerolith AL-5 air purifier";
doc.Info.Keywords = "air purifier, user manual, sample document, PDF/A-2u";
```

`EdgeInsets` takes top, right, bottom, left. With `MirrorMargins`, left is the binding side, so the two
sides change places on a left-hand page.

`Timestamp` takes a `DateTimeOffset` and `DocumentId` 16 bytes. The sample has a fixed value for each,
`IssueDate` and `DefaultDocumentId()`, so that two runs write the same bytes. Leave both out if you do not
need that.

With `StrictDiagnostics`, `Save` refuses a document for which the layout reports an error, such as a
character the font has no glyph for. The three switches after it are off by default in 2.x, because they can
change where the lines and pages of an existing document break.

`KeepSpacesInTheirRun` gives the space between two runs the style of the run it is written in. Without it
the space takes the style of the text before it, so a space after a word in another font gets the width of
that font. In a document of your own it can also make a save fail that succeeded without it: a caption or a
block that takes a line more can stop fitting its page.

## 2. Embed the fonts and make the styles

PDF/A needs every font in the file. `UseTrueTypeFont` takes the bytes of a font and returns a handle,
which converts to the `FontReference` a `TextStyle` draws with. This is in `ManualStyles.cs`.

<!-- from ManualStyles.cs -->
```csharp
private static FontReference Load(LayoutDocument doc, Standard14 face) =>
    doc.UseTrueTypeFont(Standard14Substitutes.GetFontProgram(face));
```

For a font of your own, pass the bytes of its file.

A colour is a `ColorRgb` with three values from 0 to 1. These are the five colours:

<!-- from ManualStyles.cs -->
```csharp
public static readonly ColorRgb Brand = new(0.05, 0.36, 0.42);

/// <summary>A light tint of the brand colour for note boxes.</summary>
public static readonly ColorRgb Tint = new(0.90, 0.95, 0.96);

/// <summary>The shade of every second table row.</summary>
public static readonly ColorRgb Stripe = new(0.96, 0.97, 0.97);

/// <summary>The grey of rules, table borders and running text.</summary>
public static readonly ColorRgb Grey = new(0.45, 0.48, 0.50);

/// <summary>The colour of a link.</summary>
public static readonly ColorRgb LinkBlue = new(0.05, 0.25, 0.65);
```

There are no named styles yet (#292), so make one `TextStyle` for each kind of text and use it
everywhere. `ManualStyles` makes them in its constructor, which takes the document, and has a read-only
property for each:

<!-- from ManualStyles.cs -->
```csharp
var serif = Load(doc, Standard14.TimesRoman);
var serifBold = Load(doc, Standard14.TimesBold);
var serifItalic = Load(doc, Standard14.TimesItalic);
var sans = Load(doc, Standard14.Helvetica);
var sansBold = Load(doc, Standard14.HelveticaBold);
var mono = Load(doc, Standard14.Courier);

Body = new TextStyle { FontRef = serif, FontSize = 10, Leading = 13.5 };
Bold = new TextStyle { FontRef = serifBold, FontSize = 10, Leading = 13.5 };
Italic = new TextStyle { FontRef = serifItalic, FontSize = 10, Leading = 13.5 };
Code = new TextStyle { FontRef = mono, FontSize = 9, Leading = 13.5 };
Small = new TextStyle { FontRef = sans, FontSize = 8.5, Leading = 11, Color = Grey };
Chapter = new TextStyle { FontRef = sansBold, FontSize = 24, Leading = 29, Color = Brand };
Section = new TextStyle { FontRef = sansBold, FontSize = 14, Leading = 18, Color = Brand };
Subsection = new TextStyle { FontRef = sansBold, FontSize = 11.5, Leading = 15 };
Caption = new TextStyle { FontRef = sansBold, FontSize = 9, Leading = 12, Color = Brand };
TableHead = new TextStyle { FontRef = sansBold, FontSize = 9, Leading = 12, Color = new ColorRgb(1, 1, 1) };
TableBody = new TextStyle { FontRef = sans, FontSize = 9, Leading = 12 };
TableBold = new TextStyle { FontRef = sansBold, FontSize = 9, Leading = 12 };
TableCode = new TextStyle { FontRef = mono, FontSize = 8.5, Leading = 12 };
CodeBlock = new TextStyle { FontRef = mono, FontSize = 8.5, Leading = 11.5 };
TitleName = new TextStyle { FontRef = sansBold, FontSize = 44, Leading = 50, Color = Brand };
TitleKind = new TextStyle { FontRef = sans, FontSize = 20, Leading = 26, Color = Grey };
TitleLine = new TextStyle { FontRef = sans, FontSize = 11, Leading = 16 };
```

A link or a reference needs the same style in another colour. A `TextStyle` does not change after it is
made, so the sample copies it:

<!-- from ManualStyles.cs -->
```csharp
public static TextStyle Copy(TextStyle style, ColorRgb color, string? uri = null) => new()
{
    FontRef = style.FontRef,
    FallbackFonts = style.FallbackFonts,
    FontSize = style.FontSize,
    Leading = style.Leading,
    Color = color,
    LinkUri = uri,
};
```

## 3. Number the headings and the captions

The document counts, so the titles in your text hold no numbers. This is in `ManualDocument.cs`.

<!-- from ManualDocument.cs -->
```csharp
doc.HeadingNumbering = new HeadingNumbering();
doc.CaptionNumbering = new CaptionNumbering
{
    Tables = new CaptionCounter { Label = "Table", LabelSeparator = "\u00A0", Suffix = "." },
    Figures = new CaptionCounter { Label = "Figure", LabelSeparator = "\u00A0", Suffix = "." },
};
```

A heading of level 0 is a chapter and one of level 1 a section, so the second section of chapter 3 is
3.2. Set `Numbered = false` on a heading that takes no number. Step 6 does so for "Contents". The
appendices are numbered in letters, in step 14.

## 4. Add the running header and footer

A band has three zones: left, middle and right. `MirrorZones` swaps the outer two on a left-hand page,
with the `MirrorMargins` of step 1. `EdgeGap` keeps the rule 6 points from the text of the page. This is
in `ManualDocument.cs`.

<!-- from ManualDocument.cs -->
```csharp
doc.Header = new RunningBand(
    new BandZone("Aerolith AL-5", styles.Small), BandZone.Empty, new BandZone("{chapter}", styles.Small))
{
    ChapterToken = true,
    MirrorZones = true,
    Rule = new BandRule(BandRulePosition.Below, 0.5, ManualStyles.Grey) { EdgeGap = 6 },
};
doc.Footer = new RunningBand(
    new BandZone("User manual", styles.Small),
    BandZone.Empty,
    new BandZone("Page {page} of {rangepages}", styles.Small))
{
    RangePagesToken = true,
    MirrorZones = true,
    Rule = new BandRule(BandRulePosition.Above, 0.5, ManualStyles.Grey) { EdgeGap = 6 },
};
```

`{page}` prints the label of the page. A `PageLabelRange` sets how the labels look from a page on, and it
can carry bands of its own or none. The front matter has roman labels, and the title page has no band.
The body starts again at 1 on a right-hand page, and `{rangepages}` counts its pages alone.

The steps come together at the end of `ManualDocument.Build`, after the properties of step 1:

<!-- from ManualDocument.cs -->
```csharp
var styles = new ManualStyles(doc);
SetNumbering(doc);
SetBands(doc, styles);

// The front matter is numbered i, ii, iii, and the range that starts here draws no band. The
// body starts again at 1 where the first chapter begins and draws the document's bands, with
// its own page count.
doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoHeader = true, NoFooter = true };
FrontMatter.Write(doc, styles);
doc.Add(new PageBreak { Recto = true, PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });

WriteBody(new ManualWriter(doc, styles));
return doc;
```

`SetNumbering` holds the code of step 3 and `SetBands` the two bands above. `FrontMatter.Write` adds the
pages of steps 5 and 6, and `WriteBody` calls the chapters of step 7.

## 5. Place the title page and the colophon

An `AnchoredBlock` stands at a place on the page and takes no room in the flow of the text. The first one
hangs from the top of the content area and the second stands on the bottom. This is in `FrontMatter.cs`.

<!-- from FrontMatter.cs -->
```csharp
var head = new AnchoredBlock(PageGeometry.TextWidth)
{
    RelativeTo = AnchorFrame.ContentArea,
    Position = AnchorPosition.TopLeft,
    OffsetY = 120,
};
head.Add(new Paragraph("AEROLITH", s.TitleLine) { SpaceAfter = 6 });
head.Add(new Paragraph("AL-5", s.TitleName) { SpaceAfter = 4 });
head.Add(new Paragraph("Air purifier", s.TitleKind) { SpaceAfter = 18 });
head.Add(new LineSeparator
{
    Color = ManualStyles.Brand,
    LineWidth = 2.5,
    Margins = new EdgeInsets(0, 0, 0, 0),
    SpaceAfter = 18,
});
head.Add(new Paragraph("User manual", s.TitleKind));
doc.Add(head);

var foot = new AnchoredBlock(PageGeometry.TextWidth)
{
    RelativeTo = AnchorFrame.ContentArea,
    Position = AnchorPosition.BottomLeft,
};
foot.Add(new Paragraph("Models AL-5 and AL-5W", s.TitleLine) { SpaceAfter = 3 });
foot.Add(new Paragraph("Firmware 3.2 and later", s.TitleLine) { SpaceAfter = 3 });
foot.Add(new Paragraph("Edition 4, November 2026", s.TitleLine) { SpaceAfter = 90 });
foot.Add(new Paragraph(
    "Aerolith is a fictitious product. This manual is a sample document, built to show what a " +
    "long, structured PDF/A document looks like when it is made with the VellumPdf Layout API.",
    s.Small));
doc.Add(foot);
```

A `PageBreak` starts the next page, which is ii and has no band either. It holds the colophon. One run of
its last paragraph is a link, made by the `LinkUri` that `Copy` of step 2 sets. `ColophonAddress` is a
constant with a web address, and `ColophonLine` one with a sentence that holds this address.

<!-- from FrontMatter.cs -->
```csharp
doc.Add(new PageBreak());
var block = new AnchoredBlock(PageGeometry.TextWidth)
{
    RelativeTo = AnchorFrame.ContentArea,
    Position = AnchorPosition.BottomLeft,
};
block.Add(new Paragraph("Colophon", s.Subsection) { SpaceAfter = 6 });
block.Add(new Paragraph(
    "Copyright 2026 Aerolith Appliances, a fictitious company. All names, models, figures and " +
    "addresses in this manual are invented. Do not rely on them.", s.Small)
{ SpaceAfter = 6 });
block.Add(new Paragraph(
    "The text is set in Liberation Serif, Liberation Sans and Liberation Mono. The file " +
    "conforms to PDF/A-2u, so every font is embedded and all text can be searched and copied.",
    s.Small)
{ SpaceAfter = 6 });

// The one external link in the manual. Three runs share a line: the text before the
// address, the address as a link, and the text after it.
var line = ManualDocument.ColophonLine;
var at = line.IndexOf(ManualDocument.ColophonAddress, StringComparison.Ordinal);
var link = ManualStyles.Copy(s.Small, ManualStyles.LinkBlue, ManualDocument.ColophonAddress);
block.Add(new Paragraph(
[
    new TextRun(line[..at], s.Small),
    new TextRun(ManualDocument.ColophonAddress, link),
    new TextRun(line[(at + ManualDocument.ColophonAddress.Length)..], s.Small),
]));
doc.Add(block);
```

## 6. Add the contents

The contents start on a right-hand page, with the page label as their only band. Other bands need another
label range, and `ContinueNumbering` lets it go on counting from the page before, so the contents start
on page iii. `InContents = false` keeps the heading "Contents" out of its own list. This is in
`FrontMatter.cs`.

<!-- from FrontMatter.cs -->
```csharp
private static void Contents(LayoutDocument doc, ManualStyles s)
{
    doc.Add(new PageBreak
    {
        Recto = true,
        PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman)
        {
            ContinueNumbering = true,
            NoHeader = true,
            Footer = new RunningBand("{page}", s.Small),
        },
    });
    // This heading titles the list and is not a chapter, so it takes no number and no line.
    doc.Add(new Heading("Contents", s.Chapter)
    {
        Level = 0,
        Anchor = "contents",
        KeepWithNext = true,
        SpaceAfter = 10,
        Numbered = false,
        InContents = false,
    });
    doc.Add(new TableOfContents
    {
        Depth = 2,
        EntryStyle = s.Body,
        LevelStyles = [s.Bold, s.Body],
        IndentPerLevel = 18,
        EntrySpacing = 2.5,
    });
}
```

The `TableOfContents` prints the number, title and page of each heading, and links each line to its
heading. `Depth = 2` lists the chapters and the sections. From the second chapter on, the line of a
chapter stays on a page with the line of its first section.

## 7. Write the chapters

A chapter starts on a right-hand page and stays with the text after it. Its anchor is the name that
references use. This is in `ManualWriter.cs`, as are the blocks of steps 8 to 15. The class holds the
document, the styles, the index terms so far and the numbers of the appendices, which step 14 shows:

<!-- from ManualWriter.cs -->
```csharp
public sealed partial class ManualWriter(LayoutDocument doc, ManualStyles s)
{
    // The index entries so far: a term and the name of the section or of the word it is about.
    private readonly List<(string Term, string Anchor)> _index = [];
```

<!-- from ManualWriter.cs -->
```csharp
public void Chapter(string title, string name, string? language = null) => doc.Add(new Heading(title, s.Chapter)
{
    Level = 0,
    Anchor = name,
    Language = language,
    BreakBefore = PageBreakMode.Recto,
    KeepWithNext = true,
    SpaceAfter = 10,
});
```

A section also takes the terms it explains, for the index of step 15:

<!-- from ManualWriter.cs -->
```csharp
public void Section(string title, string name, string? language = null, string[]? index = null)
{
    foreach (var term in index ?? [])
        _index.Add((term, name));
    doc.Add(new Heading(title, s.Section)
    {
        Level = 1,
        Anchor = name,
        Language = language,
        KeepWithNext = true,
        Margins = new EdgeInsets(10, 0, 0, 0),
        SpaceAfter = 5,
    });
}
```

A subsection has no number:

<!-- from ManualWriter.cs -->
```csharp
public void Sub(string title) => doc.Add(new Heading(title, s.Subsection)
{
    Level = 2,
    Numbered = false,
    KeepWithNext = true,
    Margins = new EdgeInsets(4, 0, 0, 0),
    SpaceAfter = 4,
});
```

A paragraph is a list of runs, and each `TextRun` has a style. `SpaceAfter` is the gap below an element.
It is dropped at the end of a page.

<!-- from ManualWriter.cs -->
```csharp
public void P(string markup, string? language = null, bool keepWithNext = false, string[]? index = null)
{
    var runs = BodyRuns(markup);
    foreach (var term in index ?? [])
        AnchorTerm(runs, term);
    doc.Add(new Paragraph(runs)
    {
        Language = language,
        KeepWithNext = keepWithNext,
        MinLinesBeforeBreak = 2,
        MinLinesAfterBreak = 2,
        SpaceAfter = 6,
    });
}
```

The sample makes the runs from a small markup, `**bold**`, `*italic*` and `` `code` ``, so that a chapter
reads as text. A piece of markup that is not closed is refused.

<!-- from ManualWriter.cs -->
```csharp
private List<TextRun> BodyRuns(string markup) => Runs(OneLine(markup), s.Body, s.Bold, s.Italic, s.Code);

// The sample loads no sans italic, so italic in a cell is drawn as the rest of it.
private List<TextRun> CellRuns(string markup, TextStyle style) => Runs(markup, style, s.TableBold, style, s.TableCode);

// Turns the inline markup into runs. The text between two pieces of markup is plain.
private static List<TextRun> Runs(string markup, TextStyle plain, TextStyle bold, TextStyle italic, TextStyle code)
{
    var runs = new List<TextRun>();
    var at = 0;
    foreach (Match piece in Markup().Matches(markup))
    {
        Add(markup[at..piece.Index], plain);
        at = piece.Index + piece.Length;
        if (piece.Groups["name"].Success)
            runs.AddRange(Reference(piece.Groups["kind"].Value, piece.Groups["name"].Value, plain));
        Add(piece.Groups["bold"].Value, bold);
        Add(piece.Groups["italic"].Value, italic);
        Add(piece.Groups["code"].Value, code);
    }

    Add(markup[at..], plain);
    return runs;

    void Add(string text, TextStyle style)
    {
        if (text.Contains("[[") || text.Contains('*') || text.Contains('`'))
            throw new ArgumentException($"The markup is not closed, or not known, in \"{text}\".", nameof(markup));
        if (text.Length > 0)
            runs.Add(new TextRun(style == code ? text : BeforeUnit().Replace(text, "\u00A0"), style));
    }
}
```

<!-- from ManualWriter.cs -->
```csharp
// A wrapped source string reads as one line.
private static string OneLine(string text) => WhiteSpace().Replace(text.Trim(), " ");

[GeneratedRegex(@"\[\[(?<kind>\w+):(?<name>[\w-]+)\]\]|\*\*(?<bold>.+?)\*\*|\*(?<italic>.+?)\*|`(?<code>.+?)`")]
private static partial Regex Markup();

// The space between a number and its unit, which becomes a no-break space.
[GeneratedRegex(@"(?<=\d) (?=(cm|m|mm|µm|µg|kg|W|V|volt|Hz|hertz|GHz|ampère|dB|°C|percent)(?!\w))")]
private static partial Regex BeforeUnit();

[GeneratedRegex(@"\s+")]
private static partial Regex WhiteSpace();
```

This is how a chapter then looks, from `DailyUse.cs`:

<!-- from DailyUse.cs -->
```csharp
w.Section("Night mode", "night-mode", index: ["Night mode"]);
w.P("""
    Night mode runs the fan at its lowest useful speed, at most 20 percent, and dims every lamp. It
    keeps measuring. If the air quality becomes poor, the lamp shows it but the fan stays at its
    night speed. Switch to **Auto** if you want the unit to clean faster.
    """);
w.Callout("NOTE", """
    Night mode does not make the unit silent. At 20 dB(A) the sound is comparable to a quiet
    whisper at one metre distance.
    """);
```

The text of the manual is not on this page. It is in one file for each chapter: `Introduction.cs`,
`Safety.cs`, `Installation.cs`, `DailyUse.cs`, `Network.cs`, `Care.cs`, `Troubleshooting.cs`,
`Specifications.cs` and `Appendices.cs`. `ManualDocument.WriteBody` calls them in that order.

## 8. Refer to a section, a table or a page

Write the name of the target, as in `[[section:first-start]]`, and let the document print the number. A
section you add later then changes no reference. The save refuses a name that nothing has.

<!-- from ManualWriter.cs -->
```csharp
private static TextRun[] Reference(string kind, string name, TextStyle style)
{
    var link = ManualStyles.Copy(style, ManualStyles.LinkBlue);
    return kind switch
    {
        "section" =>
        [
            new TextRun("section ", style), TextRun.HeadingReference(name, link),
            new TextRun(", page ", style), TextRun.PageReference(name, link),
        ],
        "paragraaf" =>
        [
            new TextRun("paragraaf ", style), TextRun.HeadingReference(name, link),
            new TextRun(", pagina ", style), TextRun.PageReference(name, link),
        ],
        "appendix" =>
        [
            new TextRun("appendix ", style), TextRun.HeadingReference(name, link),
            new TextRun(", page ", style), TextRun.PageReference(name, link),
        ],
        "chapter" => [TextRun.HeadingReference(name, link)],
        "caption" => [TextRun.CaptionReference(name, link)],
        "number" => [TextRun.CaptionReference(name, link, includeLabel: false)],
        "page" => [TextRun.PageReference(name, link)],
        _ => throw new ArgumentException($"\"{kind}\" is no kind of reference (to \"{name}\").", nameof(kind)),
    };
}
```

A `HeadingReference` prints the number of a heading, a `CaptionReference` the label and number of a table
or figure, for example "Table 9", and a `PageReference` the page label. Each is a link already, so its
style sets none. For an appendix a `HeadingReference` prints the letter alone, so the sentence gives the
word "appendix".

With `includeLabel: false` a `CaptionReference` prints the number alone. The manual uses that where an
English sentence refers to a Dutch table, whose label is "Tabel": the sentence says "Table" itself.

## 9. Add a list

A `ListElement` has `ListStyle.Unordered` for bullets or `ListStyle.OrderedDecimal` for steps:

<!-- from ManualWriter.cs -->
```csharp
public void Bullets(params Item[] items) => AddList(ListStyle.Unordered, null, items);
```

<!-- from ManualWriter.cs -->
```csharp
public void Steps(params Item[] items) => AddList(ListStyle.OrderedDecimal, null, items);
```

An `Item` is a text with the items under it, in `Item.cs`:

<!-- from Item.cs -->
```csharp
public sealed record Item(string Text, params Item[] Children)
{
    /// <summary>An item without nested items.</summary>
    /// <param name="text">The text of the item.</param>
    public static implicit operator Item(string text) => new(text);
}
```

`AddChild` puts a `ListItem` under another one. `DrawNestedListLevels` of step 1 draws every level.

<!-- from ManualWriter.cs -->
```csharp
private void AddList(ListStyle style, string? language, Item[] items)
{
    var list = new ListElement(style) { DefaultStyle = s.Body, Indent = 20, SpaceAfter = 6 };
    foreach (var item in items)
        list.Add(ToListItem(item, language));
    doc.Add(list);
}

private ListItem ToListItem(Item item, string? language)
{
    var result = new ListItem(BodyRuns(item.Text)) { Language = language };
    foreach (var child in item.Children)
        result.AddChild(ToListItem(child, language));
    return result;
}
```

## 10. Add a table with a caption

`IsHeader` on the first row repeats it on every page the table covers. A cell takes a string, as in the
header, or a list of runs. Every other row is shaded, and one column can hold commands.

<!-- from ManualWriter.cs -->
```csharp
public void Table(
    double[] widths, string[] header, string[][] rows, string caption,
    string? name = null, int codeColumn = -1, string? language = null, string? label = null)
{
    var table = new TableElement
    {
        BorderColor = ManualStyles.Grey,
        BorderWidth = 0.4,
        SpaceAfter = 10,
        Anchor = name,
        Caption = new Caption(CellRuns(caption, s.Caption)) { Spacing = 4, Language = language, Label = label },
    };
    // The widths are points, so the proportions are scaled to the width of the text.
    var scale = PageGeometry.TextWidth / widths.Sum();
    table.SetColumnWidths([.. widths.Select(w => w * scale)]);
    AddHeaderRow(table, header, language);
    for (var i = 0; i < rows.Length; i++)
        AddBodyRow(table, rows[i], shaded: i % 2 == 1, codeColumn, language);
    doc.Add(table);
}

private void AddHeaderRow(TableElement table, string[] cells, string? language)
{
    var row = new Row { IsHeader = true, Background = ManualStyles.Brand };
    table.Add(row);
    foreach (var text in cells)
        row.AddCell(new Cell(text) { Style = s.TableHead, Padding = new EdgeInsets(4, 5, 4, 5), Language = language });
}

private void AddBodyRow(TableElement table, string[] cells, bool shaded, int codeColumn, string? language)
{
    var row = new Row { Background = shaded ? ManualStyles.Stripe : null };
    table.Add(row);
    for (var i = 0; i < cells.Length; i++)
    {
        var style = i == codeColumn ? s.TableCode : s.TableBody;
        row.AddCell(new Cell(CellRuns(cells[i], style))
        {
            Style = style,
            Padding = new EdgeInsets(3.5, 5, 3.5, 5),
            Language = language,
        });
    }
}
```

The runs of a cell come from `CellRuns` of step 7. `Label` replaces the word "Table" of step 3 for one
caption, and the count goes on. Without a label the caption takes the word of step 3. Step 16 sets a label.

## 11. Add a figure

The constructor takes the bytes of an image, here a PNG. `FitToPage` scales an image that is too tall
down until it and its caption fit one page. It never enlarges one.

<!-- from ManualWriter.cs -->
```csharp
public void FigurePage(byte[] png, string altText, string name, string caption) => doc.Add(new LayoutImage(png)
{
    FitToPage = true,
    AltText = altText,
    Anchor = name,
    Alignment = HorizontalAlignment.Center,
    BreakBefore = PageBreakMode.Page,
    Caption = new Caption(caption, s.Caption) { Spacing = 6, Alignment = HorizontalAlignment.Center },
});
```

The sample draws its picture in `DiagramImage.cs`. Any PNG of yours will do. `AltText` says what the
picture shows to a reader who cannot see it.

## 12. Add a note box and a command block

A `NoteBlock` is a shaded box. The label is the first run of its paragraph.

<!-- from ManualWriter.cs -->
```csharp
public void Callout(string label, string text, string? language = null)
{
    var block = new NoteBlock
    {
        Background = ManualStyles.Tint,
        Padding = new EdgeInsets(7, 9, 7, 9),
        KeepTogether = true,
        SpaceAfter = 8,
    };
    List<TextRun> runs = [new TextRun(label + " ", s.TableBold), .. CellRuns(OneLine(text), s.TableBody)];
    block.Add(new Paragraph(runs) { Language = language });
    doc.Add(block);
}
```

`Preformatted` keeps every space and line end, and turns a tab into spaces up to the next multiple of
`TabWidth`.

<!-- from ManualWriter.cs -->
```csharp
public void CommandBlock(string text) => doc.Add(new Preformatted(text, s.CodeBlock)
{
    KeepTogether = true,
    TabWidth = 8,
    SpaceAfter = 8,
});
```

## 13. Add lines with dot leaders

A `TabStop` at the right margin, with `TabAlignment.Right` and `TabLeader.Dots`, puts the text after the
tab at the margin and dots in between.

<!-- from ManualWriter.cs -->
```csharp
public void LeaderLines(params (string Left, string Right)[] lines)
{
    for (var i = 0; i < lines.Length; i++)
    {
        doc.Add(new Paragraph($"{lines[i].Left}\t{lines[i].Right}", s.Body)
        {
            TabStops = [new TabStop(PageGeometry.TextWidth, TabAlignment.Right, TabLeader.Dots)],
            SpaceAfter = i == lines.Length - 1 ? 8 : 2.5,
        });
    }
}
```

## 14. Add the appendices

The appendices are numbered A, B and C, apart from the chapters. A `HeadingNumbering` holds one count, so
a second one gives them their own. The writer has one object for all appendices, because a new object would
start at A again:

<!-- from ManualWriter.cs -->
```csharp
// The numbers of the appendices. The object is the count, so every appendix takes this one. The
// no-break space keeps the word and the letter on one line.
private readonly HeadingNumbering _appendices = new()
{
    Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal],
    Prefix = "Appendix\u00A0",
};
```

`Prefix` is the word in front of the number of a level-0 heading. The heading, its line in the contents and
its bookmark hold it. An appendix is a chapter that takes its number from this object:

<!-- from ManualWriter.cs -->
```csharp
public void Appendix(string title, string name, bool newPage = true)
{
    doc.Add(new Heading(title, s.Chapter)
    {
        Level = 0,
        Numbering = _appendices,
        Anchor = name,
        BreakBefore = newPage ? PageBreakMode.Recto : PageBreakMode.None,
        KeepWithNext = true,
        Margins = new EdgeInsets(newPage ? 0 : 18, 0, 0, 0),
        SpaceAfter = 10,
    });
}
```

A section of an appendix is an ordinary `Section` of step 7. It takes the count of the heading above it,
so the first one in appendix A is A.1. Refer to the appendix with `[[appendix:commands]]`, which prints
"appendix A, page 23".

## 15. Add the index

A term is registered with the name of the section that explains it, or with the word itself. For a word,
the run is cut in front of it and the second part gets an anchor, so the index prints the page of the word.

<!-- from ManualWriter.cs -->
```csharp
private void AnchorTerm(List<TextRun> runs, string term)
{
    var at = string.Concat(runs.Select(r => r.Text)).IndexOf(term, StringComparison.OrdinalIgnoreCase);
    if (at < 0)
        throw new ArgumentException($"The paragraph does not say the index term \"{term}\".", nameof(term));
    var i = 0;
    while (at >= runs[i].Text.Length)
        at -= runs[i++].Text.Length;
    var (text, style) = (runs[i].Text, runs[i].Style);
    var anchor = $"index-{_index.Count}";
    _index.Add((term, anchor));
    runs[i] = new TextRun(text[at..], style) { Anchor = anchor };
    if (at > 0)
        runs.Insert(i, new TextRun(text[..at], style));
}
```

An `IndexElement` sorts the terms and prints the pages. It comes last, after the heading of the appendix
"Index".

<!-- from ManualWriter.cs -->
```csharp
public void Index()
{
    var index = new IndexElement
    {
        EntryStyle = s.Body,
        EntrySpacing = 2.5,
        TermComparer = StringComparer.OrdinalIgnoreCase,
    };
    foreach (var term in _index.GroupBy(e => e.Term))
        index.Add(term.Key, [.. term.Select(e => e.Anchor)]);
    doc.Add(index);
}
```

## 16. Mark text in another language

Set `Language` on each heading, paragraph, list item, cell and caption that is not in the language of the
document. A list hands the language to each item:

<!-- from ManualWriter.cs -->
```csharp
public void BulletsIn(string language, params Item[] items) => AddList(ListStyle.Unordered, language, items);
```

Chapter 2 is in Dutch, so it passes `nl-NL` to each method, except for its English summary box, and "Tabel" as
the label of its two tables. This is in `Safety.cs`.

<!-- from Safety.cs -->
```csharp
w.Section("Lees dit eerst", "read-first", Dutch);
w.P($"""
    {Safety.FirstSentence} Bewaar de handleiding, zodat u er later iets in kunt opzoeken en zodat
    een volgende gebruiker haar ook kan lezen. Het apparaat is bedoeld voor gebruik binnenshuis in
    een woonomgeving. Gebruik het niet voor andere doeleinden dan in deze handleiding staan
    beschreven.
    """, Dutch);
```

## 17. Save and check

This is in `Program.cs`.

<!-- from Program.cs -->
```csharp
using var manual = ManualDocument.Build();
manual.Save(path);

Console.WriteLine($"Wrote {Path.GetFullPath(path)}");
foreach (var d in manual.Diagnostics)
    Console.WriteLine($"{d.Severity}: {d.Code}: {d.Message}");
```

`Save` refuses a document that breaks a rule it checks, and the message says why. What the layout met but
did not refuse is in `Diagnostics`: each `LayoutDiagnostic` has a `LayoutDiagnosticSeverity`, a
`LayoutDiagnosticCode` and a message. The manual has none.

Check the file with veraPDF as well:

```shell
verapdf --flavour 2u manual.pdf
```

## Limits

The [README of the sample](https://github.com/Tim81/VellumPDF/blob/main/samples/VellumPdf.Samples.Manual/README.md#what-it-cannot-do-yet)
lists what the Layout API cannot do yet for a document like this one.

## See also

- [Layout guide](layout-guide.md): fallback fonts, anchors and references, and bands in more detail.
