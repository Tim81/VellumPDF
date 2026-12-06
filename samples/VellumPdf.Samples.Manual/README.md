# VellumPdf sample: a product manual

This project writes a user manual of about thirty pages for a made-up air purifier, the Aerolith AL-5.
It is a PDF/A-2u file built with the `VellumPdf.Layout` public API and nothing else: no `IRenderer`, no
`PdfCanvas` and no `PdfDocument`. The point is to show what a long, structured document looks like in
code, and to show where the Layout API stops short, so the gaps are visible while they can still be
closed.

## Run it

From the repository root:

```shell
dotnet run --project samples/VellumPdf.Samples.Manual -c Release -f net10.0 -- manual.pdf
```

The argument is the output path. Without it the file is `aerolith-al5-manual.pdf` in the current
directory. The `-f` is needed because the repository builds every project for net10.0 and net11.0
(`Directory.Build.props`), and `dotnet run` refuses to pick one; `-f net11.0` works too. The sample
keeps both targets because the Layout test project, which builds and checks it, runs on both. The
document date and the file identifier are fixed, so two runs, in separate processes, write the same
bytes.

## What the manual uses

| Feature | Where in the sample |
| --- | --- |
| PDF/A-2u, embedded Liberation fonts, tagged output | `ManualDocument.Build`, `ManualStyles` |
| Title page and colophon placed with `AnchoredBlock` | `FrontMatter` |
| Contents from the headings (`TableOfContents`) and an index from registered terms (`IndexElement`) | `FrontMatter`, `Appendices`, `ManualWriter.Index` |
| An index term said in a paragraph anchored at the word (`TextRun.Anchor`), the others at their heading | `ManualWriter.AnchorTerms` |
| Headings numbered by the document (`Document.HeadingNumbering`) and referenced by their number (`TextRun.HeadingReference`) | `ManualDocument.Build`, `ManualWriter.Runs` |
| Captions on tables and the figure (`Caption`) | `ManualWriter.Table`, `ManualWriter.FigurePage` |
| Note boxes (`NoteBlock`) | `ManualWriter.Callout` |
| Header and footer with three zones and a rule; footer count of the body's own pages (`{rangepages}`); no band on the title page and its reverse | `ManualDocument.Build` |
| Roman page labels for the front matter, decimal ones from chapter 1 | `ManualDocument.Build`, `FrontMatter` |
| Chapters that start on a right-hand page, mirrored margins | `ManualWriter.Chapter` |
| Headings with bookmarks and named destinations | `ManualWriter.AddHeading` |
| Paragraphs with bold, italic and monospace runs | `ManualWriter.Runs` |
| Bulleted, numbered and nested lists | `ManualWriter.Bullets`, `Steps`, `StepsWithNested` |
| Tables with a repeating header row and line breaks in cells | `ManualWriter.Table`, `Troubleshooting` |
| Command blocks with tab characters | `ManualWriter.CommandBlock`, `Network` |
| Tab stops with dot leaders | `ManualWriter.LeaderLine`, `Care` |
| Cross-references as links with the number and the page printed, in English and Dutch | `ManualWriter.Runs` |
| Runs, bold and linked, inside table cells | `ManualWriter.Table`, `ManualWriter.Callout` |
| Space after an element | `FrontMatter`, `ManualWriter.CommandBlock` |
| The bundled Liberation faces, registered from a Layout document | `ManualStyles` |
| An image generated in code, loaded from its bytes and fitted to the page with its caption | `DiagramImage`, `ManualWriter.FigurePage` |
| One chapter in Dutch, tagged with its own language | `Safety` |

## What it cannot do yet

The contents, the caption numbers, the appendix numbers and the gaps in the body each keep a
"Placeholder" note on the page where they first matter. The other items are named here only. The
list is not complete:

- A contents line that prints the heading's number (#809). The lines print the title and the page.
- Numbers for the captions and for references to them. The writer counts the tables and the figure
  and types "Table 3." into the text, and the sentence that points at the figure types "Figure 1"
  (#301).
- Appendices numbered A, B, C. The numbering of the document runs on past chapter 8, and a heading
  cannot restart it or change its format, so the appendix headings and their section numbers are
  typed (#286).
- Space below an element in the body. A bottom margin adds none, so the body's gaps are the top
  margin of the next element, and a note box, which has no margin, sits close under the element
  before it; the title page and colophon use `SpaceAfter` (#704).
- Setting `FitToPage`, the alt text or a caption on an image made by `LayoutImage.FromBytes`. Its
  properties are init-only and a factory result takes no initializer, so the sample passes the loaded
  image to the constructor, which takes a Kernel type. A Layout-only program still names eight
  Kernel types, which a test pins (#706).
- A language on a caption or on a contents line. The Dutch chapter's heading carries `nl-NL`, and
  its contents lines and its two table captions are tagged with the document's English.
- Named styles, so every element is given its style by hand (#292).

The comments in the code say where each workaround sits.

## The checks

`tests/VellumPdf.Layout.Tests/SampleManualTests.cs` builds the manual and checks it: veraPDF for
PDF/A-2u, `qpdf --check`, the named destinations and bookmarks, the page labels and the bands, the
title page's position, the Dutch passage and its language tag, the colophon, the captions in text and
in the tag tree, that every internal link lands on the heading it names and every printed number is
the number or the page label of that heading, byte-for-byte reproducibility, and that the compiled
sample names no renderer, canvas or `PdfDocument`.
