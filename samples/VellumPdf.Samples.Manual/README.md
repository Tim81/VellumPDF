# VellumPdf sample: a product manual

This project writes a user manual of about thirty pages for a made-up air purifier, the Aerolith AL-5.
It is a PDF/A-2u file built with the public API of `VellumPdf.Layout` and the fonts of
`VellumPdf.Fonts.Standard14`. It uses no `IRenderer`, no `PdfCanvas` and no `PdfDocument`.
[Build a manual with the Layout API](../../docs/build-a-manual.md) recreates it step by step.

## Run it

From the repository root:

```shell
dotnet run --project samples/VellumPdf.Samples.Manual -c Release -f net10.0 -- manual.pdf
```

This needs the .NET SDK that `global.json` names (11.0.101 or a later 11.0.1xx) and, for `-f net10.0`,
the .NET 10 runtime. With SDK 11 alone, use `-f net11.0`.

The argument is the output path. Without it the file is `aerolith-al5-manual.pdf` in the current
directory. The `-f` is needed because the repository builds every project for net10.0 and net11.0
(`Directory.Build.props`), and `dotnet run` refuses to pick one. The sample keeps both targets because
the Layout test project, which builds and checks it, runs on both. The document date and the file
identifier are fixed, so two runs, in separate processes, write the same bytes.

## What the manual uses

| Feature | Where in the sample |
| --- | --- |
| PDF/A-2u, tagged output, and a save that refuses a layout error (`StrictDiagnostics`) | `ManualDocument.Build` |
| The bundled Liberation fonts, embedded | `ManualStyles` |
| Title page and colophon placed with `AnchoredBlock` | `FrontMatter` |
| Contents with the number, title and page of each heading (`TableOfContents`) | `FrontMatter` |
| Index from registered terms (`IndexElement`), with an anchor on the word itself (`TextRun.Anchor`) | `ManualWriter.Index`, `ManualWriter.AnchorTerm` |
| Numbered headings, tables and figure (`HeadingNumbering`, `CaptionNumbering`) | `ManualDocument.SetNumbering` |
| References that print the number or the page and link to it, in English and Dutch | `ManualWriter.Reference` |
| Header and footer with three zones and a rule that keeps a distance from the text (`BandRule.EdgeGap`), a page count of the body alone, and none on the title page | `ManualDocument.SetBands` |
| Roman page labels for the front matter, which go on counting where the bands change (`ContinueNumbering`), and decimal ones from chapter 1 | `ManualDocument.Build`, `FrontMatter.Contents` |
| Chapters that start on a right-hand page, mirrored margins | `ManualWriter.Chapter` |
| Bulleted and numbered lists, nested up to three levels | `ManualWriter.Bullets`, `ManualWriter.Steps`, `Troubleshooting` |
| Tables with a caption, a repeating header row, and bold and linked runs in cells | `ManualWriter.Table` |
| Long addresses that break after a slash or a hyphen (`BreakLongWordsAtPlaces`) | `Network` |
| Spaces next to a bold word or a link in the style they are written in (`KeepSpacesInTheirRun`) | `ManualDocument.Build` |
| Note boxes (`NoteBlock`) | `ManualWriter.Callout` |
| Command blocks with tab characters (`Preformatted`) | `ManualWriter.CommandBlock` |
| Tab stops with dot leaders | `ManualWriter.LeaderLines` |
| An image loaded from its bytes and fitted to the page with its caption | `ManualWriter.FigurePage` |
| One chapter in Dutch, tagged with its own language | `Safety` |

A reference is one run. This is how the inline markup of the chapters becomes one:

<!-- from ManualWriter.cs -->
```csharp
"chapter" => [TextRun.HeadingReference(name, link)],
"caption" => [TextRun.CaptionReference(name, link)],
"number" => [TextRun.CaptionReference(name, link, includeLabel: false)],
"page" => [TextRun.PageReference(name, link)],
```

## What it cannot do yet

The manual meets these limits, among others:

- A bottom margin adds no space under a paragraph, a heading, a list, a command block or a table. The
  sample uses `SpaceAfter` (#704).
- There are no named styles, so every element is given its style (#292). A `TextStyle` cannot be copied
  with one value changed, so `ManualStyles.Copy` copies each member for a link or another colour (#709).
- The column widths of a table are points and not shares of the width. The sample scales its shares to the
  width of the text, which it works out from the page size and the margins (#317).
- A program that uses Layout alone still names seven types of the Kernel package, such as
  `PdfConformance` and `PageSize`. A test pins the list (#706).
- The heading numbers cannot start again in letters, so the sample puts "Appendix A" and "A.1" in
  the titles. A reference cannot print the letter either, because a `HeadingReference` needs a heading
  with a number. The text refers to an appendix by its page (#286).
- A language belongs to a whole paragraph, heading, list item, cell or caption. A Dutch word inside
  an English paragraph cannot be marked (#584). A line of the contents has no language, so those of
  the Dutch chapter are tagged as English (#814). The sample does not use `Caption.Language` and
  `Caption.Label` yet, so its Dutch captions are tagged as English and its tables are labelled
  "Table". The Dutch text types the word "Tabel" itself and takes only the number from the reference.
  The chapter title in the running header (#962) and the bookmarks (#963) declare no language either.
- There is no list of figures or tables (#599).
- The contents and the index are tagged as paragraphs and not as a table of contents and an index
  (#848).
- The items of a nested list are tagged as items of the one list, not of a list inside an item (#973).
- The header row that a table repeats on its next page is tagged as another row (#582).
- A command block is tagged as a paragraph and not as code (#663).

## The checks

`tests/VellumPdf.Layout.Tests/SampleManualTests.cs` builds the manual and checks it: veraPDF for
PDF/A-2u, `qpdf --check`, the named destinations and bookmarks, the page labels and the bands, the
title page's position, the Dutch passage and its language tag, the colophon, the captions in text and
in the tag tree, the levels of a nested list, and that two runs give the same bytes. Every internal link
must land on the heading, table or figure it names, and every printed number must be the number or the
page label of that place. The compiled sample may name no renderer, canvas or `PdfDocument`, and the
code blocks above and in the documentation page must stand in the sample's files. The documentation page
must name every type of Layout that the compiled sample uses.
