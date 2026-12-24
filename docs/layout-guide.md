# VellumPdf Layout guide

`VellumPdf.Layout` is the high-level document builder — the element tree (paragraphs, tables,
lists, images) and pagination engine described in [`docs/architecture.md`](architecture.md).
Most applications only need this package; reach for [`VellumPdf.Kernel`](kernel-guide.md)
directly when you need a PDF operator, structure, or graphic effect this layer doesn't expose.

```csharp
using VellumPdf.Fonts;             // Standard14
using VellumPdf.Layout;            // Document
using VellumPdf.Layout.Core;       // TextStyle
using VellumPdf.Layout.Elements;   // Heading, Paragraph

using var doc = new Document();
doc.SetDefaultFont(new TextStyle { Font = Standard14.Helvetica, FontSize = 11 });
doc.Add(new Heading("Hello, world!"));
doc.Add(new Paragraph("Generated with VellumPdf — no native dependencies."));
doc.Save("hello.pdf");
```

`Document` also exposes `PageSize`, `Margins`, `Conformance`, `Tagged`, `SetHeader`/`SetFooter`,
`Encrypt(PdfEncryptionSettings)`, and `UseTrueTypeFont`/`LoadTrueTypeFont` for embedding a font.
For everyday reports, invoices, and letters this is the whole surface you need; the Kernel guide
covers the lower layer these types are built on.

`VellumPdf.Layout` is a **Stable** package — its entire public surface is in
`PublicAPI.Shipped.txt`, unlike the still-Preview `VellumPdf.Reader`.

---

## Capability table

Built from the public API files (`src/VellumPdf.Layout/PublicAPI.Shipped.txt` and
`PublicAPI.Unshipped.txt`, so features not yet released are included) and the test suite, not from
the roadmap prose — a row is only marked Supported where a test or a public member proves it. Also published
in [the package README](https://github.com/Tim81/VellumPDF/blob/main/src/VellumPdf.Layout/README.md#capabilities);
a guard test keeps the two copies byte-identical.

<!-- capability-table:layout:start -->
| Capability | Status | Target milestone / ISO reference |
| --- | --- | --- |
| Paragraph flow: wrapping, alignment (left/center/right/justify), mixed-style inline runs | ✅ Supported | — |
| Tables: rows, columns, row spanning, borders | ✅ Supported | — |
| Lists: ordered (decimal, and letters or Roman numerals in either case), unordered (bullet, disc, circle, square or no marker), nested two levels deep, or up to 100 with `Document.DrawNestedListLevels` | ✅ Supported | — |
| Preformatted text: spaces and tabs kept, wrap marked | ✅ Supported | — |
| Note block: a fill, a border and padding around paragraphs, split across pages, tagged Div | ✅ Supported | — |
| Keep with next, keep together, and a minimum of lines at a page break; a request the pages cannot hold is reported | ✅ Supported | — |
| Headers and footers with page-number templates, or of their own per page-label range | ✅ Supported | — |
| Images: JPEG, PNG (incl. interlaced and 16-bit), CCITT G4, TIFF-LZW | ✅ Supported | — |
| Font embedding and subsetting: TrueType (`glyf`) and OpenType/CFF | ✅ Supported | — |
| Links (URI) and document outline/bookmarks | ✅ Supported | — |
| Pie charts, including PDF/UA figure vs. decorative-artifact tagging | ✅ Supported | — |
| PDF/A conformance: 2a, 2b, 2u | ✅ Supported | ISO 19005-2 (PDF/A-2 profiles) |
| PDF/UA-1 accessibility tagging | ✅ Supported | ISO 14289-1 |
| Document metadata, XMP packet, document ID | ✅ Supported | — |
| CMYK / ICC output intents via `Document.UseCmykOutputIntent`/`SetPdfAOutputIntent` | ✅ Supported | delegates to Kernel; pass the profile of your printing condition, because the built-in CMYK one has no colour tables |
| Encryption via `Document.Encrypt` | ✅ Supported | ISO 32000-2 §7.6 (delegates to Kernel) |
| Captions on tables, lists and images | ✅ Supported | — |
| Tables of contents and indexes | ✅ Supported | — |
| Barcode symbols as a Layout element | ❌ Not yet (only an `IRenderer` extension seam exists) | no tracked milestone |
| Form elements with their own labels; build-time accessibility diagnostics | ⏳ Planned | v2.5 (#300, #304) |
| PDF/A-1 and PDF/A-4 | ⏳ Planned | v2.6 (#218, #222) |
| PDF/UA-2 element set, lists of figures and tables | ⏳ Planned | v2.12 (#293, #599) |
| Table header semantics | ⏳ Planned | v2.5 (#296) |
| Footnotes and endnotes | ⏳ Planned | v2.12 (#297) |
| Floats and hyphenation | ⏳ Planned | v2.11 (#308) |
| Multi-column flow | ⏳ Planned | v2.15 (#316) |
| Additional chart types beyond pie | ⏳ Planned | v2.15 (#318) |
| SVG import | ⏳ Planned | v2.15 (#324, epic) |
| Unicode bidi, right-to-left, and complex-script shaping | ⏳ Planned | v2.11 (#320; #323, epic) |
<!-- capability-table:layout:end -->

---

## Spaces between runs

A space between two words takes the style of the text before it, also when you write it at the start
of the next run. `Document.KeepSpacesInTheirRun = true` measures and draws it in the run that holds
it, which matters where the two runs differ in font or size, as after an inline command in a
monospaced font. It can change line breaks and page counts, can make a block too tall for its page,
and is off by default. A table cell
already works this way, and keeps every space it is given, where a paragraph draws one.

## Fallback fonts

`TextStyle.FallbackFonts` lists embedded fonts for the characters `FontRef` has no glyph for. Each
character is drawn by the first font of `FontRef`, then the list, whose cmap holds it; a character
no font holds is drawn by `FontRef` as glyph 0, or as `?` for a Standard 14 font.

```csharp
var text = doc.UseTrueTypeFont(File.ReadAllBytes("LiberationSans-Regular.ttf"));
var symbols = doc.UseTrueTypeFont(File.ReadAllBytes("DejaVuSans.ttf"));
var style = new TextStyle { FontRef = text, FallbackFonts = [symbols] };
doc.Add(new Paragraph("Sun ☉ and moon ☽", style));
```

Under a PDF/A or PDF/UA claim the save refuses a character no font of the chain covers, so a
document that claims conformance cannot silently write glyph 0. Every font in the list must come
from the document that saves the page, and a block of `Preformatted` text does not take a list. See
the remarks of `TextStyle.FallbackFonts` for each refusal and for when it is raised.

---

## Replacement text

A symbol drawn from a font's private use area has a shape and no meaning a reader knows. Give the
run the text to extract or speak instead:

```csharp
var symbols = doc.UseTrueTypeFont(File.ReadAllBytes("DejaVuSans.ttf"));
var style = new TextStyle { FontRef = symbols };
var glyph = new TextRun("\uF000", style) { ActualText = "Lilith" };
doc.Add(new Paragraph([glyph, new TextRun(" rises tonight.", style)]));
```

The page draws the character; a reader that honours `/ActualText` extracts "Lilith". `ExtractText`
of `VellumPdf.Reader` does not yet: it reads neither `/ActualText` nor Type0 fonts (#98). PDF/A-2a requires the entry for
every private-use character (ISO 19005-2, 6.2.11.7.3), and a save without it reports
`PrivateUseWithoutActualText`, and refuses the character in a style with `FallbackFonts` and in a
`Preformatted` block. In Layout, `TextRun.ActualText` is the one
place to set it: a table cell given as a string and a `Preformatted` block cannot carry one, so use a cell of runs, or a run in a paragraph. See the
member's remarks for the values it refuses.

In a tagged document Layout writes such an entry itself for a word too wide for its line, cut over
lines of one page. A reader that honours it extracts the word whole; the remarks of `Paragraph` say
which words get none.

---

## Anchors, links and page references

An `Anchor` names a place so a link or a page reference can point at it. `Paragraph`, `Heading`,
`ListElement`, `ListItem`, `TableElement`, `LayoutImage`, `NoteBlock` and `Preformatted` have one,
and so does a `TextRun`, which names the line its first word is drawn on. `LineSeparator` and
`PieChart` have none.
All of them share one namespace of names: 1 to 127 characters from `A-Z a-z 0-9 . _ - :`, each
held once in the document.

```csharp
var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 11 };
var link = new TextStyle { Font = Standard14.Helvetica, FontSize = 11, LinkAnchor = "tolerance" };

doc.Add(new Paragraph(
[
    new TextRun("The limit is explained on page ", style),
    TextRun.PageReference("tolerance", style),
    new TextRun(", see ", style),
    new TextRun("tolerances", link),
    new TextRun(".", style),
]));

doc.Add(new PageBreak());
doc.Add(new Paragraph(
[
    new TextRun("A long paragraph that runs over two pages, and somewhere in it the word ", style),
    new TextRun("tolerance", style) { Anchor = "tolerance" },
    new TextRun(" is defined.", style),
]));
```

The reference prints the page the word is on and the link opens the page at the top of its line,
even when the paragraph starts on an earlier page. A run that draws no word, an empty one for
example, names the line where the next word is drawn. A name that two places hold, a link to a name
nobody holds, and a run anchor in a table row that repeats as a header are refused when the
document is saved. A run anchor in a running band is refused earlier, by the `BandZone`
constructor, because a band can be drawn on many pages and a name has one destination.
`TextRun.Anchor` lists each refusal and says which of them leaves the document saveable.

Under a PDF/UA-1 claim a page, heading or caption reference is a `Reference` element that holds its
`Link`. A link of your own with `LinkAnchor` gets no `Reference` of its own, so use a reference run
for a cross-reference (ISO 14289-1, 7.9).

---

## Running headers and footers

`Document.Header` and `Document.Footer` are drawn on every page. A band holds a template with
`{page}` (the page's label once the document defines page-label ranges), `{pages}` (the page count)
and, when the band asks for them, `{chapter}` (`RunningBand.ChapterToken`) and `{rangepages}`
(`RunningBand.RangePagesToken`). A band can also be built from three zones with `BandZone`.

`RunningBand.Rule` draws a line along the band's top or bottom edge. `BandRule.EdgeGap` moves the
line that many points into the band from the edge its position names, which puts room between a
header's line and the text of the page:

```csharp
var rule = new BandRule(BandRulePosition.Below) { EdgeGap = 6 };
```

A zoned band with an automatic height grows by the gap. A header then starts the page's content
that much lower and a footer ends it that much higher, so a page holds less and the page count can
change. Where page-label ranges have bands, the tallest of the document's and the ranges' bands
sets the room. With
`RunningBand.Height` set, the content stays where it is and the gap comes out of the band, and the
save refuses a height that cannot hold the text, the line, its 1 point clearance and the gap. A
string band moves the line alone and checks nothing.

A page-label range, which `Document.PageLabel` starts at the first page and `PageBreak.PageLabel` at
a later one, can carry its own bands. Set `PageLabelRange.Header` or `PageLabelRange.Footer` to draw
a band of the range in place of the document's, or `NoHeader` or `NoFooter` to draw none. A range
that sets none of the four draws the document's bands, and each kind is decided on its own, so a
range that sets only a footer keeps the document's header. `{rangepages}` prints the number of pages
in the range the page is in, so a body whose pages restart at 1 can print "page 1 of 12" for its own
twelve pages.

```csharp
doc.Header = new RunningBand("The Book", style);

// A title page and a colophon with no bands, numbered i and ii.
doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoHeader = true, NoFooter = true };
doc.Add(new Paragraph("Title page"));
// ... more front matter

// The body, numbered from 1, with a footer that counts the body's own pages. The break comes after
// the front matter: on the first page it would replace the range above.
doc.Add(new PageBreak
{
    PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
    {
        Footer = new RunningBand("page {page} of {rangepages}", style) { RangePagesToken = true },
    },
});
```

Each range starts its numbers at `firstNumber`, 1 by default. To change bands inside one run of
numbers, set `ContinueNumbering` on the later range: its first page gets the number after that of
the page before it, in the range's own style and prefix. The blank page of a recto break takes a
number. With no range before, it is the page's own number. `Document.PageLabel` cannot continue,
and `firstNumber` other than 1 cannot be combined with it.

```csharp
doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoFooter = true };
// ... the title page and the colophon, i and ii
doc.Add(new PageBreak
{
    PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman)
    {
        ContinueNumbering = true,
        Footer = new RunningBand("{page}", style),
    },
});
// ... the contents, from iii
```

**Do not print** `{rangepages}` as the total next to `{page}` in a run of numbers that covers more
than one range: the second range would print a page number above its own total. No token gives the
total of such a run.

The text area is the same on every page. The height reserved for a header is the largest height of
the document's header and the header of every range, and the same holds for footers, so where a page
breaks never depends on its range. A band shorter than that is drawn from its own edge, a header from
the top margin down and a footer from the bottom margin up, and the rest is empty space between it
and the text. A range with no band leaves its space empty. A document that holds no range band
reserves what it always did.

---

## See also

- [Build a manual with the Layout API](build-a-manual.md): a long PDF/A-2u document, step by step.
- [Kernel guide](kernel-guide.md) — the lower-level API this package builds on.
- [Reader guide](reader-guide.md) — opening a PDF this library, or something else, already wrote.
- [Barcodes guide](barcodes-guide.md) — the standalone symbology package referenced above.
