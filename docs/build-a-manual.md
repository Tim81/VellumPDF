# Build a manual with the Layout API

This page recreates the user manual that
[`samples/VellumPdf.Samples.Manual`](https://github.com/Tim81/VellumPDF/tree/main/samples/VellumPdf.Samples.Manual)
writes: a PDF/A-2u file with a title page, a contents list, numbered chapters, tables, a figure, note
boxes, an appendix with commands, and an index. It uses `VellumPdf.Layout` and the bundled fonts of
`VellumPdf.Fonts.Standard14`. Every code block is copied from the file of the sample named with it, and
a test compares the two.

To see the result first, run the sample from the repository root:

```shell
dotnet run --project samples/VellumPdf.Samples.Manual -c Release -f net10.0 -- manual.pdf
```

## 1. Set up the document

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
    // hyphen, and a block that fills a page exactly stays on it.
    DrawNestedListLevels = true,
    BreakLongWordsAtPlaces = true,
    FitExactHeights = true,
};
```

With `StrictDiagnostics`, `Save` refuses a document for which the layout reports an error, such as a
character the font has no glyph for. The last three switches are off by default in 2.x, because they can
change where the lines and pages of an existing document break.

`Timestamp` and `DocumentId` are fixed, so that two runs write the same bytes. Leave them out if you do
not need that.

## 2. Embed the fonts

PDF/A needs every font in the file. `UseTrueTypeFont` takes the bytes of a font and returns the
reference a `TextStyle` draws with. This is in `ManualStyles.cs`.

<!-- from ManualStyles.cs -->
```csharp
private static FontReference Load(LayoutDocument doc, Standard14 face) =>
    doc.UseTrueTypeFont(Standard14Substitutes.GetFontProgram(face));
```

For a font of your own, pass the bytes of its file. Make one `TextStyle` for each kind of text and use it
everywhere: there are no named styles yet (#292).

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
3.2. Set `Numbered = false` on a heading that takes no number, as the sample does for "Contents".

## 4. Add the running header and footer

A band has three zones. `MirrorZones` swaps the outer two on a left-hand page. This is in
`ManualDocument.cs`.

<!-- from ManualDocument.cs -->
```csharp
doc.Header = new RunningBand(
    new BandZone("Aerolith AL-5", styles.Header), BandZone.Empty, new BandZone("{chapter}", styles.Header))
{
    ChapterToken = true,
    MirrorZones = true,
    Rule = new BandRule(BandRulePosition.Below, 0.5, ManualStyles.Grey),
};
doc.Footer = new RunningBand(
    new BandZone("User manual", styles.Header),
    BandZone.Empty,
    new BandZone("Page {page} of {rangepages}", styles.Header))
{
    RangePagesToken = true,
    MirrorZones = true,
    Rule = new BandRule(BandRulePosition.Above, 0.5, ManualStyles.Grey),
};
```

The front matter has its own page labels and no header. The body starts again at 1 on a right-hand page,
and `{rangepages}` counts its pages alone.

<!-- from ManualDocument.cs -->
```csharp
doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoHeader = true, NoFooter = true };
FrontMatter.Write(doc, styles, new RunningBand("{page}", styles.Header));
doc.Add(new PageBreak { Recto = true, PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
```

## 5. Place the title page

An `AnchoredBlock` stands at a place on the page and takes no room in the flow of the text. This is in
`FrontMatter.cs`.

<!-- from FrontMatter.cs -->
```csharp
var head = new AnchoredBlock(width) { RelativeTo = AnchorFrame.ContentArea, Position = AnchorPosition.TopLeft, OffsetY = 120 };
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
```

## 6. Add the contents

One element prints the numbers, titles and pages of the headings, and links each line to its heading.
This is in `FrontMatter.cs`.

<!-- from FrontMatter.cs -->
```csharp
doc.Add(new TableOfContents
{
    Depth = 2,
    EntryStyle = s.Body,
    LevelStyles = [s.Bold, s.Body],
    IndentPerLevel = 18,
    EntrySpacing = 2.5,
});
```

## 7. Write the chapters

A chapter starts on a right-hand page and stays with the text after it. The anchor is the name that
links and references use. This is in `ManualWriter.cs`, as are the blocks of steps 8 to 12.

<!-- from ManualWriter.cs -->
```csharp
_doc.Add(new Heading(text, style)
{
    Level = level,
    Numbered = numbered,
    Anchor = anchor,
    Language = language,
    BreakBefore = breakBefore,
    KeepWithNext = true,
    Margins = margins,
    SpaceAfter = level == 0 ? 10 : 5,
});
```

A paragraph is a list of runs. The sample makes them from a small markup, so that a chapter reads as text.

<!-- from ManualWriter.cs -->
```csharp
_doc.Add(new Paragraph(AnchorTerms(runs, index))
{
    Language = language,
    KeepWithNext = keepWithNext,
    MinLinesBeforeBreak = 2,
    MinLinesAfterBreak = 2,
    Alignment = HorizontalAlignment.Left,
    SpaceAfter = 6,
});
```

`SpaceAfter` is the gap below an element. It is dropped at the end of a page.

## 8. Refer to a section, a table or a page

Name the anchor and let the document print the number. Each of these is one run of a paragraph.

<!-- from ManualWriter.cs -->
```csharp
new TextRun("section ", style), TextRun.HeadingReference($"sec-{key}", link),
new TextRun(", page ", style), TextRun.PageReference($"sec-{key}", link),
```

`link` is the text style in another colour. It sets no link of its own, because the reference is one
already. A reference to a table or a figure prints the label as well, for example "Table 9".

<!-- from ManualWriter.cs -->
```csharp
"t" => [TextRun.CaptionReference(key, link)],
```

## 9. Nest a list

`AddChild` puts an item under another one. `DrawNestedListLevels` of step 1 draws every level.

<!-- from ManualWriter.cs -->
```csharp
var result = new ListItem(Runs(item.Text, _s.Body)) { Language = language };
foreach (var child in item.Children)
    result.AddChild(ToListItem(child, language));
return result;
```

## 10. Add a table with a caption

`IsHeader` repeats a row on every page the table covers. The widths are points.

<!-- from ManualWriter.cs -->
```csharp
var table = new TableElement
{
    BorderColor = ManualStyles.Grey,
    BorderWidth = 0.4,
    SpaceAfter = 10,
    Anchor = anchor,
    Caption = caption is null ? null : new Caption(Runs(caption, _s.Caption)) { Spacing = 4 },
};
// The widths are points, so the proportions are scaled to the width of the text.
var scale = ContentWidth / widths.Sum();
table.SetColumnWidths([.. widths.Select(w => w * scale)]);
var head = new Row { IsHeader = true, Background = ManualStyles.Brand };
table.Add(head);
```

## 11. Add a figure

The constructor takes the bytes of an image, here a PNG. `FitToPage` scales it to a page and leaves room
for the caption.

<!-- from ManualWriter.cs -->
```csharp
_doc.Add(new LayoutImage(png)
{
    FitToPage = true,
    AltText = altText,
    Anchor = anchor,
    Alignment = HorizontalAlignment.Center,
    BreakBefore = PageBreakMode.Page,
    Caption = new Caption(Runs(caption, _s.Caption)) { Spacing = 6, Alignment = HorizontalAlignment.Center },
});
```

## 12. Add a note box and a command block

<!-- from ManualWriter.cs -->
```csharp
var block = new NoteBlock
{
    Background = ManualStyles.Tint,
    Padding = new EdgeInsets(7, 9, 7, 9),
    KeepTogether = true,
    SpaceAfter = 8,
};
block.Add(new Paragraph(runs) { Language = language });
_doc.Add(block);
```

`Preformatted` keeps the spaces and the tabs.

<!-- from ManualWriter.cs -->
```csharp
_doc.Add(new Preformatted(text, _s.CodeBlock)
{
    Anchor = anchor,
    KeepTogether = true,
    TabWidth = 8,
    SpaceAfter = 8,
});
```

## 13. Add the index

An index entry is a term and the anchors where the text says it. The element sorts the terms and prints
the pages. This is in `ManualWriter.cs`.

<!-- from ManualWriter.cs -->
```csharp
var index = new IndexElement
{
    EntryStyle = _s.Body,
    EntrySpacing = 2.5,
    TermComparer = StringComparer.OrdinalIgnoreCase,
};
```

Then `index.Add(term, anchors)` for each term. An anchor on a `TextRun` gives the page of that word.

## 14. Save and check

This is in `Program.cs`.

<!-- from Program.cs -->
```csharp
using var manual = ManualDocument.Build();
manual.Save(path);
```

`Save` refuses a document that breaks a rule it checks, and the message says why. Validate the file with
veraPDF as well, with its PDF/A-2u profile: the claim is yours, and an independent check is worth having.

## Limits

The [README of the sample](https://github.com/Tim81/VellumPDF/blob/main/samples/VellumPdf.Samples.Manual/README.md#what-it-cannot-do-yet)
lists what the Layout API cannot do yet for a document like this one.

## See also

- [Layout guide](layout-guide.md): fallback fonts, anchors and references, and bands in more detail.
