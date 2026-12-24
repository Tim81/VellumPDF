# Changelog

All notable changes to VellumPdf will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- **Appendices can be numbered in a run of their own (#1055).** `Heading.Numbering` puts a level-0
  heading in a run apart from `Document.HeadingNumbering`, and the headings below it follow.
  `HeadingNumbering.Prefix` is drawn before the number at level 0, in the heading, the contents line
  and the bookmark, so the headings read "Appendix A", "A.1", "Appendix B". A heading reference
  prints the number alone. Both are off by default. On a numbered heading, the save
  refuses `Numbering` at level 1 to 5 or without `Document.HeadingNumbering`.

- **A word of its own for one caption: `Caption.Label` (#1056).** It replaces the counter's
  `Label` for that caption, so a Dutch chapter can read "Tabel 2" between "Table 1" and "Table 3":
  the count stays one per kind of element. An empty string draws the number alone. A caption
  reference prints the same word. The word is in the caption's `Language`, and a reference in text
  of another language declares it (ISO 14289-1, 7.2). Where the caption sets `Language`, a
  paragraph of only such a reference is not reported as `MissingDocumentLanguage`. A numbered
  caption with no `Language` draws a number with no language declared, so it is reported also when
  its own runs are such references. The `init`
  accessor refuses white space only, a control character and half a surrogate pair. A file that
  does not set the property keeps its bytes.

- **A language for a caption: `Caption.Language` (#813).** In a tagged document the value is
  written as `/Lang` on the `P` inside the `Caption` element (ISO 32000-1, 14.9.2.3). A counter's
  word, such as "Table", stays in the document's language: where the two differ and the counter
  gives the word, the number drawn before the caption's text is written in a `Span` that declares
  `Document.Language`. A caption reference that prints the counter's word does not take this language. A PDF/UA-1
  document with no `Document.Language` no longer reports the text of such a caption as
  `MissingDocumentLanguage`. The `init` accessor refuses a value that is not a well-formed language
  tag (BCP 47: RFC 5646, section 2.1), such as `en_US` or `en-1`. The older `Language` members
  accept every value. Under PDF/A-2a and PDF/UA-1 the save reports one that is not a tag by RFC
  3066 as `LanguageNotATag`; `en-1` is a tag by that grammar and is not reported. Null, an empty
  string and white space write nothing, and a file that does not set the property keeps its bytes.

- **`Document.KeepSpacesInTheirRun` draws the space between two words in the run it is written in
  (#1039).** With `"help"` in one run and `" to"` in the next, the space otherwise takes the style
  of `"help"`. With the setting on it takes the second run's font, size, colour and link. Off by
  default, so no file changes. **Setting it can change line breaks and page counts, and can make a
  save fail that succeeded without it.**

  It holds for paragraphs, headings, list items, note blocks and captions. Contents lines, index
  lines and table cells do not change, except that in a contents title the space after a run with
  `ActualText` is no longer in that run's string. A run of spaces alone is then drawn text, with its
  own font, leading and colour, so give it an embedded font under a PDF/A or PDF/UA claim.
  `LayoutContext.KeepSpacesInTheirRun` carries the value to a renderer of yours. 3.0 is planned to
  do this always.

- **A page-label range can go on from the page before (#1048).** With
  `PageLabelRange.ContinueNumbering`, the first page of a range gets the number after that of the
  page before it, so a change of bands inside one run of numbers no longer needs a typed
  `firstNumber`. The range keeps its own style, prefix and bands. `{page}`, page references, the
  contents, the index and `/PageLabels` show the same number. The property is refused with a
  `firstNumber` other than 1 and, by the save, on `Document.PageLabel`; the save also refuses a
  continued number that cannot be written. A document that does not set it keeps its bytes.

- **A running band's rule can stand off the page's content (#1040).** `BandRule.EdgeGap` is the
  distance in points between the line and the band edge that the rule's position names: a header's
  `Below` line moves up into the band, a footer's `Above` line moves down. On a zoned band an
  automatic height grows by the gap: a header then starts the page's content that much lower and a
  footer ends it that much higher, so a page holds less and the page count can change. Where
  page-label ranges have bands, the tallest of the document's and the ranges' bands sets the room. A set `Height` keeps the content
  where it is and takes the gap from the band, and the save refuses one that cannot hold the text,
  the line, its 1 point clearance and the gap. A string band moves the line alone. The default, 0,
  keeps every byte.

- **A form takes an embedded font (#671).** `PdfDocument.SetFormFont(byte[])` sets the TrueType
  font that draws text field values, choice field options and push button captions. The program is
  written whole, once, as a simple TrueType font with WinAnsiEncoding, so a viewer can draw what is
  typed later; with Liberation Sans that adds about 200 KB. The method refuses a font with CFF
  outlines, without a Windows Unicode `cmap` subtable, whose `loca` ranges do not fit `glyf` or whose
  composite glyphs name a missing glyph or form a cycle; the contents of a glyph are not read. The
  save refuses a shown character the font has no glyph for, under a claim a font whose `fsType`
  forbids embedding, and under PDF/A a font whose PostScript name cannot be written. With a form
  font a character outside WinAnsiEncoding is refused before anything is written, and the message
  for such a character no longer advises an embedded font, which does not lift the refusal. With a
  form font the button marks are drawn as paths, with or without a claim. A document that does not
  call it and claims nothing keeps its bytes.

- **A word cut over lines reads as one word (#602).** In a tagged document, a word wider than its
  line, cut over two or more lines of one page in a paragraph or a table cell, is written inside one
  `Span` with the whole word as `/ActualText` (ISO 32000-1, 14.9.4). Only the `Span` operators are
  added; every glyph, show string and position is as before. Text written without spaces, such as
  Chinese, Japanese or Thai, is one word to the wrap and becomes one `Span`. No `Span` is written
  for a word that goes on to another page, that holds a private-use or control character, U+FEFF
  or U+FFFE, that is longer than 16,381 UTF-16 code units with the space after
  it, that changes link, or that holds a run with `ActualText`; for a linked word under PDF/UA-1
  with a piece of no width; or in a table cell that holds control characters and is laid out
  unbroken.

- **Replacement text for a run: `TextRun.ActualText` (#602).** A run that draws a symbol, such as a
  character from a font's private use area, can name the text a reader extracts or speaks instead.
  The page draws `Text` as before; the run is written inside a `Span` marked-content sequence with
  `/ActualText` (ISO 32000-1, 14.9.4), in tagged and untagged files. In a run that has one, a
  character in the private use area has the entry ISO 19005-2, 6.2.11.7.3 asks for under PDF/A-2a,
  and a fallback chain accepts it. The heading's bookmark, a band's `{chapter}` and a link's
  description take the replacement, and a table of contents line and a heading reference with a
  title write it on the title they print. `ExtractText` of `VellumPdf.Reader` reads neither
  `/ActualText` nor Type0 fonts (#98). A `BandZone` refuses a run that has one and holds a `{page}`, `{pages}`, `{chapter}` or
  `{rangepages}` token. The `init` accessor refuses an empty string, a private-use or
  control character, U+FEFF, U+FFFE, an unpaired surrogate, more than 16,381 UTF-16 code units, and
  a run that draws no character. A run with a replacement is not kerned with its neighbours.
  A character in the private use area with no `ActualText` still fails 6.2.11.7.3 under PDF/A-2a.

- **A report of private-use text without `ActualText`: `PrivateUseWithoutActualText` (607, #602).**
  Under PDF/A-2a, a private-use character that Layout draws in an embedded font with no replacement
  is now an Error diagnostic that names the character, the string and the element. The file saves as
  before; `StrictDiagnostics` refuses it. A later major version will refuse the save. Only Layout
  reports it: text you draw on a `PdfCanvas` is not read. A character the font has no glyph for is
  listed as `NotdefGlyph` and not here.

- **A structure element can hold marked content, links and form fields together (#604, #569).**
  `PdfStructElem` had one content slot: an `Mcid` made it a leaf, and a grouping element could hold
  only other elements. Four members add what ISO 32000-1, 14.7.4 allows. `AddMarkedContent(page, mcid)`
  adds a marked-content kid, `AddLinkReference(page, link)` an object reference to a link annotation
  that was registered on `page`, and `AddFormFieldReference(name)` or `AddFormFieldReference(name,
  exportValue)` one to the widget of a field, or of one radio button. `/K` is an array in the order the
  kids were added, so `P > [MCID, Link > [MCID, OBJR], MCID]` is one element tree. A marked-content kid
  on a page other than the element's `/Pg` is written as a marked-content reference dictionary, an
  object reference always carries its own page, and each annotation that an element references gets a
  `/StructParent` key that follows the page keys, so `ParentTreeNextKey` is above every key of the
  number tree. `PdfLinkAnnotation.Contents` writes the `/Contents` that ISO 14289-1, 7.18.5 asks of a
  link; it takes at most 16,382 characters, the bound of a page-label prefix. A document that uses
  none of these members keeps its bytes, and so does a widget that no element references: the Kernel
  tags no widget by itself. A linearized file that holds a referenced link keeps that link in its
  page's section, so the hint table matches the file.
  **A bad kid is refused at the call or at save.**
  - At the call: a null argument (`ArgumentNullException`); a page built with the `PdfPage`
    constructor, an empty field name or export value, an MCID outside 0 to 1,000,000, a kid added
    twice, and a lone surrogate or more than 16,382 characters in `Contents` (`ArgumentException` or
    `ArgumentOutOfRangeException`); a kid added to an element whose `Mcid` is 0 or more, a link
    reference on an element that is not `Link` and a field reference on one that is not `Form`
    (`InvalidOperationException`).
  - At `Save`, `SaveAsync` and `PrepareForSigning`, for a tagged document, with an
    `InvalidOperationException` raised before anything is written: a page of another document; a link
    not registered once on its page; a field reference that does not name one widget on a page of the
    document; an annotation or a (page, MCID) claimed by two elements; an element that holds one of
    the new kids and is reached by more than one path or is its own ancestor; an `Mcid` set after kids
    were added; under a PDF/A or PDF/UA claim, a `Form` element that holds a field reference and
    another kid, or marked content and no field reference (ISO 32000-1, Table 340); and under
    PDF/UA-1 a referenced link without `Contents`. The message names a structure element type,
    except the one for a cycle that no element with such a kid is on; not every one names a kid.
  - On the same document, a link not registered, a field not added and an `Mcid` set after kids can
    be fixed. For the rest the structure is built again, because no member removes a kid.

  Tagging a widget clears veraPDF's 7.18.4-1 for every field kind. A PDF/UA-1 field on a page also
  needs a `Description` or its `Form` element an `AltText`, and the save refuses it without one (#777,
  below). A field that shows text is refused without
  a form font (#671, below). There is no `AddSignatureFieldReference` yet.

- **A form field takes a description, written as `/TU` (#777).** `FormFieldOptions.Description`
  writes the alternative field name of ISO 32000-2, Table 226 on the field, under any claim. A radio
  group has one, on the field that holds the buttons; a push button's caption is not copied into it.
  A field without a description keeps its bytes. A value that counts as having nothing visible (empty, or only
  white space, control and format characters), one that holds U+001B or an unpaired surrogate, and one
  longer than 16,382 characters throw `ArgumentException` from the initializer. A PDF/UA-1 widget
  also needs a `Form` element that references it, and a field that shows text a form font (#671).

- **A form field that is not tagged and described is refused under PDF/UA-1 (#777).** `Save`,
  `SaveAsync`, `PrepareForSigning` and `Sign` throw `InvalidOperationException` for a widget on one of the document's pages
  that no `Form` element references, or that has neither `FormFieldOptions.Description` nor that
  element's `AltText` (ISO 14289-1, 7.18.1 and 7.18.4). A widget whose rectangle misses the page box or
  only touches it is exempt. The message names the field and the page and says what to set. Nothing is
  written. On the same document you can register the element, set its `AltText` or set `Conformance` to
  `None`; a `Description` is set when the field is added, so it needs a new document.
  - **Attention:** every form field inside the page box that was saved under this claim before needs a
    `Form` element and a description now. Those files failed 7.18. Other claims, and no claim, are unchanged.
  - **Deliberate output change:** under PDF/UA-1, on a page whose box has 0 0 inside it, the invisible
    signature widget and the document time-stamp widget of PAdES B-LTA sit on the box's lower-left
    corner. They were at 0 0 and failed 7.18.

- **A `LayoutImage` that loads takes its settings in an object initializer (#812).**
  `new LayoutImage(bytes) { AltText = "...", FitToPage = true }` loads the image and sets the
  init-only settings, which the result of `FromBytes`, `FromFile` and `FromStream` cannot take. Nine
  constructors match the nine factory overloads (bytes, path or stream, with no options,
  `ImageLoadOptions` or `GifLoadOptions`). The factories now call them, so a constructor and its
  factory give the same image, the same saved bytes and the same refusals. A Layout-only program no
  longer has to build a `PdfImageXObject` to configure an image.
  **Attention, source break:** the new constructors take one `byte[]`, `string` or `Stream`, as the
  `PdfImageXObject` constructor takes one image, so `new LayoutImage(null)`, `new LayoutImage(null!)`,
  `new LayoutImage(default)`, `new LayoutImage(default!)` and the target-typed `new(null!)` and
  `new(default)` no longer compile (CS0121, ambiguous). Each of those calls threw
  `ArgumentNullException` before; cast the argument, as in `new LayoutImage((PdfImageXObject)null!)`,
  or name it, as `new LayoutImage(image: null!)` still compiles. A call with a `PdfImageXObject`
  argument compiles as before, but an argument of a type that converts implicitly to
  `PdfImageXObject` and to `byte[]`, `string` or `Stream` is ambiguous too. A call bound at run time
  with a null argument, through `Activator.CreateInstance` or `dynamic`, now throws `AmbiguousMatchException` or
  `RuntimeBinderException` instead of `ArgumentNullException`, and code that expects `LayoutImage` to
  have one public constructor finds ten.

- **A document can number the captions of its images, tables and lists (#301).**
  `Document.CaptionNumbering` takes a `CaptionNumbering` whose `Figures`, `Tables` and `Lists` each
  hold a `CaptionCounter`, or `null` to number none of that kind. A counter sets `Label`,
  `LabelSeparator`, `Format` (a `NumberingFormat`), `Start`, `Suffix` and `TextSeparator`, so
  `Label = "Figuur"` and `Suffix = ":"` draw `Figuur 3: text`. The number is the first run of the
  caption's own paragraph, so a tagged document still has one `Caption` holding one `P`, and
  `Caption.Text` stays the caller's text. `Caption.Numbered` set to false leaves one caption out.
  A placement is counted when its element has a caption, the caption is `Numbered`, the counter
  of its kind is set, the placement draws its caption, and it is not an image in an `IsArtifact`
  block. Counts run in the order the elements were added. A table that a `TableRenderer` starts after
  its first row, with the caption before it, and a list that a `ListRenderer` starts after its
  first item, draw no caption and take no number.
  - `CaptionCounter.ChapterLevel` (0 to 5, default `null`) puts the heading number through
    `ChapterLevel` in front of the count and starts the count again after each numbered heading up
    to that level: with `ChapterLevel = 0` the third figure of chapter 2 reads `Figuur 2.3: text`.
    `ChapterSeparator` (default `.`) sits between the chapter part and the count. A level no
    numbered heading has reached since its parent is written `0`, as a heading number writes it,
    and a heading with `Numbered = false` changes neither.
  - `TextRun.CaptionReference(anchor, style, includeLabel = true)` prints the number of the caption
    of the table, list or image whose `Anchor` is `anchor`, and links to it: `Figuur 2.3`, or `2.3`
    with `includeLabel` false. It leaves out the counter's `Suffix` and `TextSeparator`, is fixed
    before the layout, and does not change with the pagination. For a reference in content the
    document lays out with its own renderers, the save refuses it, before any layout, when the document sets no `CaptionNumbering`, inside a `Heading`, in a style that sets a link,
    when the anchor is held by anything but a table, list or image (a paragraph in an anchored block
    is refused; an image in a block that is not an artifact is accepted), and when the element's kind has no
    counter, or the element has no caption, a caption with `Numbered` false, or a placement that
    draws no caption. A reference in a renderer of your own is not covered; see `Document.Add(IRenderer)`.
    A `BandZone` refuses it when it is built.
  - **Refused before any layout** (`InvalidOperationException`, so the document can be saved
    again): a `ChapterLevel` on any counter when the document sets no `HeadingNumbering`, whether
    or not a caption is counted; one counted `Caption` held by two elements or drawn by two
    placements, a Roman count above 3999, and a counted caption whose first run has no style or a
    style the number cannot be drawn in. A string in a counter that is null or holds an unpaired
    surrogate or a control character (`ChapterSeparator` too), a `Format` `NumberingFormat`
    does not name, a `Start` below 1 and a `ChapterLevel` outside 0 to 5 are refused where they
    are set.
  - A document that does not set `CaptionNumbering` saves the bytes it saved before; a test pins
    that for a population of captioned documents, and for a document that sets it with no counted
    placement.
- **A running band reports a brace token it does not replace (#598).** A band's text holds
  `{total}`, `{Page}` or `{ page }`, and it is drawn as written. A save now lists each such token
  once per band, kind and token in `Document.Diagnostics` as `LayoutDiagnosticCode.UnknownBandToken`,
  however many pages draw it and whether or not any does, naming the band and the token. A token is
  `{`, optional spaces, ASCII letters, digits or `_`, optional spaces and `}`; `{`, `{}` and `{a b}`
  are not tokens. With `Document.StrictDiagnostics` the save throws `InvalidOperationException`
  before any layout. A default save still draws the token as written. `{chapter}` and
  `{rangepages}` are reported in a band that does not set `ChapterToken` or `RangePagesToken`.
- **A table, a list and an image can hold a `Caption` (#295).** `TableElement.Caption`,
  `ListElement.Caption` and `LayoutImage.Caption` take a `Caption`, which holds runs as a paragraph
  does and has a `Spacing` gap (6 points by default) and an `Alignment`. Each element has a
  `CaptionPlacement`: a table takes `Before` or `After`, a list `Before`, an image `After`. The
  renderers lay the caption out, keep it with the element and draw it, so a renderer of yours that
  forwards to `TableRenderer`, `ListRenderer` or `LayoutImageRenderer` draws it too.
  - **Tagging.** A tagged document holds the caption as `Caption > P`: the first or last child of the
    `Table` (ISO 32000-1, Table 337), the first child of the `L` (Table 336), and, for an image, the
    last child of a `Div` that holds the `Figure` first (ISO 32000-2, Table 372; #811). An
    untagged document draws the same text and writes no structure.
  - **A caption is kept with what it describes.** It is not left alone at the bottom or top of a
    page: a table or list that moves to the next page takes its caption with it, and when a caption
    placed after a table does not fit under the last row, that row moves with it. A table or list
    that splits shows the caption once, in the first part when placed before and in the last part
    when placed after. `FitToPage` scales an image to the room it is offered less the
    caption's height and its gap: the content height of a page at the top level, and in an anchored
    block the page's height less what the elements above the image take.
  - **Refused where it is set.** The `init` accessors throw `ArgumentException` for a caption whose
    text is empty or only white space by `char.IsWhiteSpace` (a caption holding a page or heading reference is
    accepted), for `After` on a list (ISO 32000-1, 14.8.4.3.3, Table 336 says a list's children
    should be an optional caption followed by the items) and for `Before` on an image. They throw
    `ArgumentOutOfRangeException` for a placement or a `Caption.Alignment` the enumeration does not
    name and for a `Spacing` that is not finite or is negative. Do not pass a caption of only
    characters that are not white space and show nothing, such as U+200B: it is accepted today and a
    later major version may refuse it.
  - **Refused by the save.** In the document's flow, `InvalidOperationException` when the element's renderer, given an empty
    page less the caption's lines and gap (off the top before the element, off the bottom after it),
    would place nothing of the element, or only part of a list's first entry. Below other content
    the element moves to the next page instead. The `Caption` remarks give the rule once, with the table rows held
    with the caption; they do not promise which message a refusal gives. A list without a caption keeps
    its layout and its `ListEntryPartDropped` report. The refusal comes from the layout, so the
    document cannot be saved again afterwards.
  - The pre-layout walk reads a caption's runs as a paragraph's: a page, heading or caption reference
    in a caption resolves, and a run anchor in a caption can be linked to. A document with no caption saves to the bytes it saved to before.
- **`Document.HeadingNumbering` numbers headings automatically, and `TextRun.HeadingReference` prints
  a heading's number (#301).** A heading at level `L` gets `L + 1` parts joined by `Separator`
  (`1`, `1.1`, `1.1.1`); a part restarts at `Start` after a shallower heading. Each level has its own
  `NumberingFormat` (decimal, upper or lower Roman, upper or lower letters; letters run `Z`,
  `AA`, `AB`, which differs from the repeated letters of a page label from 28 on). The number is
  drawn in front of the text in the heading's own structure element and marked-content sequence, and
  starts the outline title unless `Heading.BookmarkTitle` is set; `{chapter}` keeps the title without
  it. `Heading.Numbered = false` leaves a heading out without advancing a counter. Numbers are
  assigned in the walk before any layout and recomputed on every save, never stored in the heading,
  so a retry after a refusal and a heading added twice both come out right. A document without
  `HeadingNumbering` saves to the same bytes as before.
  - **The save refuses, before any layout, with `InvalidOperationException` naming the heading:** a
    numbered heading at a level below 0 or above 5 (a heading with `Numbered = false` is not read
    at any level), a Roman part above 3999, and a numbered heading whose first run has a style with
    a font size or colour channel that is not finite, a `Standard14` value the enumeration does not
    name, or an embedded font another document made, because the number is drawn in that style even
    when the run draws no text. Under `PdfConformance.PdfUA1` it also refuses any heading, numbered
    or not, whose tag skips a level below the previous heading's, and a first heading whose tag is
    not `H1` (ISO 14289-1, 7.4.2). Outside PDF/UA-1 a skipped level composes with `0` (`1.0.1`).
  - **Once the number's style is accepted, its text is refused or reported as a run of the same text
    in that style would be, at the same point of the save.** `Separator`, `Suffix` and
    `TitleSeparator` refuse null, an unpaired surrogate and a control character in their `init`
    accessor, as `BandZone` does for a run. The table in the remarks of `HeadingNumbering` gives the other refusals of
    the number's text, with its exception and whether the save raises it before or after the layout.
  - **`TextRun.HeadingReference(anchor, style, includeTitle)`** prints the number, with the title
    when asked, links to the heading as a page reference does, and, in content the table covers, resolves before any layout. Its
    refusals, which differ in exception and in when the save raises them, are in the same table:
    a name that starts with `_vellum-`, a document with no `HeadingNumbering`,
    an anchor that is not a heading's own or whose heading has `Numbered = false`, a reference
    inside a heading, a style that sets a link, and what the style's fonts and fallback chain
    refuse for the label or the printed title. The table covers a reference in content
    the document lays out and draws with its own renderers; for a reference in a renderer of yours,
    or in content a renderer skips or does not draw, do not rely on whether the save refuses it. One
    in an `AnchoredBlock` with `IsArtifact` is refused by the block before any layout.
- **`AnchoredBlock` places paragraphs, line separators and images against the page or the content
  area instead of in the flow (#313).** `Document.Add(AnchoredBlock)` takes a block with a width, a
  frame (`RelativeTo`: `AnchorFrame.Page` or `AnchorFrame.ContentArea`), one of nine `AnchorPosition`
  values, and an `OffsetX` and `OffsetY` that move it inward from the edge it is aligned to. The
  block takes no space in the flow, so a title page or a colophon no longer needs a top margin to
  reach its place. Whether the box lies on the page is stated once, in the remarks of
  `AnchoredBlock`.
  - **The block is on the page the flow has reached when it is added.** The gap the element before
    it asked for is spent first, so a gap that does not fit moves the block to the next page with
    the element after it, and a keep run that has moved takes the block with it. A paragraph that
    asks `KeepWithNext` stays with the next element that is not a block. The block counts as placed
    on its page, so a page that holds only blocks is not blank: a `PageBreak`, or a break before the
    next element, starts a second page after the block, where the same document without it has one.
    The block is drawn on top of what the page holds; flow content added after it, and the running
    header and footer, are drawn over it. Overlap with flow text is allowed, and covered text
    remains real content.
  - **Real content is the default.** It sits in reading order where the block was added, whatever
    its position on the page. A paragraph or an image is tagged as in the flow, a line separator is
    an artifact as it is in the flow, a block with more than one element is one `Div`, which is in
    the structure tree when at least one of its elements is tagged, and no `Placement` attribute is
    written (ISO 32000-2, 14.8.5.4.2 states a `Block` default for a block-level element such as a
    paragraph, and none for a `Div`). `IsArtifact`
    draws the block as one generic artifact instead, with no marked-content
    id and no structure element inside it.
  - **The save refuses** (`InvalidOperationException` naming the block) a box with any part
    outside the page, an empty block, an element that does not fit in the room the page has left
    under the elements above it in the block, a tab stop beyond the paragraph's width, and an
    artifact block that holds a link, an anchor or a page reference, in an untagged document as well
    as a tagged one. Which of these leave the document saveable once the block is changed and which
    do not is listed once, in the remarks of `AnchoredBlock`.
  - **New members refuse bad values where they are set:** a width that is not finite or not above
    zero, an offset that is not finite or is negative, a value the two enumerations do not name,
    and an element that sets a page break, a keep request or a line count (`ArgumentException`).
  - **Not covered:** the bleed box, repetition on every page, drawing behind the flow and floats.
    `LayoutElementKind.AnchoredBlock` (15) names the block in `Document.Diagnostics`.
- **`TableOfContents` and `IndexElement` generate a table of contents and an index (#294).**
  `Document.Add(new TableOfContents { Depth = 2 })` lists the document's `Heading` elements, one
  line each: the title, a dot leader and the label of the heading's page, both title and label
  linking to the heading. A line stays on one page. The labels come from the same layout passes a
  `TextRun.PageReference` takes, so a page-label range shows its own label. `Depth` is 1 to 6
  (default 3) and lists levels 0 to `Depth - 1`; `Heading.InContents = false` leaves a heading out,
  and a negative level is never listed. `IndentPerLevel`, `Leader`, `EntryStyle`, `LevelStyles`,
  `EntrySpacing`, `SpaceAfter` and `BreakBefore` shape it. A heading with no `Anchor` is given a
  named destination whose name starts with `_vellum-`.
  `IndexElement` is built from explicit `IndexEntry(term, anchors)` values. It prints one line per
  term with each distinct page label once, in ascending page order, each linking to the first anchor
  of that term on that page. Terms sort ordinally unless `TermComparer` is set.
  - **The save refuses, before any layout, with `InvalidOperationException` naming the element**: an
    empty index or a table that lists no heading, a listed heading with an empty title, an
    `EntryStyle` that sets a link, an indent that leaves a line no width, an index anchor no element
    holds, and a document that claims PDF/UA-1. The PDF/UA-1 refusal is there because the lines'
    links would be untagged (ISO 14289-1, 7.18.5) and the library does not write `TOC`, `TOCI` or
    `Link` structure yet; that is planned for v2.5. A label that prints as an empty string
    (a page-label range with no style and no prefix) in the table or the index, and a line taller
    than a page, are refused after the layout has started, as a page reference to such a page is;
    the message names the index term, or for a table of contents the heading, as the
    `TableOfContents` remarks say.
  - **A name that starts with `_vellum-` is refused on any anchor, in every document**:
    `Paragraph.Anchor` and the other element anchors, `TextRun.Anchor`, `TextStyle.LinkAnchor`,
    `TextRun.PageReference`, `TextRun.HeadingReference` and an index entry's anchors. It can break a document that used such a
    name before; rename the anchor.
  - **Tagged documents:** under PDF/A-2a each line is a `P` with one marked-content sequence and the
    leader is an artifact outside it. No `TOC`, `TOCI`, `Reference` or `Link` element is written.
  - New `LayoutElementKind.TableOfContents` (13) and `LayoutElementKind.Index` (14). Documents with
    neither element are laid out as before.

- **`TextStyle.FallbackFonts` draws each character in the first font that has a glyph for it
  (#601).** The list holds embedded fonts, tried in order after `FontRef`. A character `FontRef`
  covers is drawn by it, and the characters around a symbol it lacks stay in `FontRef`. The pieces
  follow each other on the line without a repositioning (except after a moved space in a PDF/A-2a
  file outside running bands, see #588), a word that mixes fonts is one word for the line breaks,
  and every width is the sum of the pieces' widths, so alignment, justification, column widths and
  link rectangles follow it. It works in paragraphs, headings, list items and markers, table cells,
  running bands and page references. Each font writes its own ToUnicode map, so text extraction
  returns the characters. A style with no list measures and draws as before and saves to the same
  bytes.
  - **The accessor refuses a null list (`ArgumentNullException`), a null entry and more than 64
    entries (`ArgumentException`)**, with `ParamName` `value`, and keeps a copy.
  - **The save refuses, before any layout, what the elements alone decide**, so the document can be
    saved once the style is changed: an entry another document embedded (`ArgumentException`,
    `ParamName` `FallbackFonts`), a `FontRef` that is Symbol, ZapfDingbats or a Standard-14 value the
    enumeration does not name, and under a PDF/A or PDF/UA claim a Standard 14 `FontRef`, a character
    no font of the chain covers (ISO 19005-2, 6.2.11.8; ISO 14289-1, 7.21.8), U+0000, U+FEFF or
    U+FFFE under PDF/A-2u, PDF/A-2a and PDF/UA-1 (6.2.11.7.2; 7.21.7), and a private-use character
    without an `ActualText` under PDF/A-2a (6.2.11.7.3). The styles of a string band and of each run of a zoned band are
    read before the layout too, on the document or on a page-label range, and so are the items of a
    list below its second level, with `DrawNestedListLevels` on. Which lists and which items it
    reads, and what it does past the limits of the walk, is stated once on
    `TextStyle.FallbackFonts`. Running-band text and the label of a page reference are checked as
    they are drawn, after which the document cannot be saved again. Without a claim, a character no
    font covers is drawn as before and reported as `NotdefGlyph` or `UnencodableCharacter`, with the
    fallback fonts named in the message.
  - **`new Preformatted(text, style)` refuses a style that holds a list** with `ArgumentException`,
    `ParamName` `style`, because the block draws in the style's own font.
  - **`TextStyle.MeasureString` follows the list** and keeps its two exceptions: a null text throws
    `NullReferenceException`, and an unpaired surrogate on an embedded `FontRef` throws
    `ArgumentException` with `ParamName` `s`.
  - **Not covered:** a combining mark whose base comes from another font is placed for that base;
    line height and a zoned band's text box come from `FontRef`, so a fallback font with a taller
    ascent is placed on the primary's baseline; the list takes embedded fonts only, because the
    library does not embed the Standard 14 fonts and an unembedded font fails ISO 19005-2,
    6.2.11.4.1 and ISO 14289-1, 7.21.4.1 under a claim.
- **`TextRun.Anchor` names the line a run is drawn on (#719).** An index entry points at a word,
  not at the paragraph that holds it, and until now a link or a page reference could only name an
  element. The name shares one namespace with the anchors of elements, so `TextStyle.LinkAnchor` and
  `TextRun.PageReference` resolve to it as they do to an element's, in the passes that measure the
  document as well as in the one that draws it. The destination is on the page of the line that holds
  the run's first word character, at that line's top edge, so a run on the first line of a paragraph
  writes the destination the paragraph's own `Anchor` writes, and a page reference prints the page of
  the word and not the page the paragraph starts on. A run that wraps, or a paragraph that splits,
  is written once, for the line the first character lands on. A paragraph, heading, list item at
  any level, note block paragraph and table cell can hold one.
  - **A run that draws no word is a marker.** Its text is empty or holds only white space, line
    breaks or tabs, and it lands on the line where the next word character is drawn, or on the last
    line of its element or cell when none follows. A run of no-break spaces draws a word and is not a
    marker.
  - **Refused with `ArgumentException`:** a name outside the rule of `Paragraph.Anchor`, from the
    `init` accessor, and any run with an anchor in a `BandZone`, from its constructor, because a band
    can be drawn on many pages and a name has one destination (a run that also sets a link gets the
    message for the link).
  - **A name is registered once.** The save records each run in the element it finds it in, and the
    destination, the page a page reference prints and the target of a link are the first line that
    element draws the run on, by the document or by a renderer of yours. A copy of the run in another
    element is ignored. `TextRun.Anchor` states the rule.
  - **Refused by the save before any layout, so the document can be saved once it is fixed:** a name
    held by two runs or by a run and an element, one run instance added in two places, and a run in a
    table row that repeats as a header, because it would be drawn on every page.
  - **Refused after the layout, and the document cannot be saved again:** a run whose line no
    renderer draws, neither the document's nor one of yours, such as one in an item below the
    second level of a list that does not draw it, on a line before the start line of a
    `ParagraphRenderer` you built, in a cell that a row span pushes past the last column, or on a
    list line that the drawing leaves out. A run in an element that the document does not hold and a
    renderer of yours draws (a paragraph, a table or a list) is ignored, also when the document
    places a piece of that element itself, such as the overflow your renderer hands back.
  - An anchor changes no measurement, wrapping or content stream: a document with no run anchor
    saves the bytes it saved before, and one with them differs only in its named destinations.

- **A header and a footer per page-label range, and `{rangepages}` (#789).** A `PageLabelRange`
  can carry its own `Header` and `Footer` for the pages of the range, or say it has none with
  `NoHeader` and `NoFooter`. A range that sets none of the four draws the document's bands, each
  kind decided on its own. `RunningBand.RangePagesToken` switches on `{rangepages}`, the number of
  pages in the page-label range the page is in, in a string band and in a zone. A body that
  restarts its numbers at 1 can print "page 1 of 12" for its own twelve pages, which `{pages}`
  cannot.
  - **One text area.** The height reserved for a header is the largest height of the document's
    header and every range's header, and the same for a footer, so where a page breaks never
    depends on its range. A band shorter than the reserve is drawn from its own edge, and a range
    with no band leaves the space empty. A document with no range band reads the reserve as it
    always did; 1,040 generated documents of that kind saved the same bytes, raised the same
    exceptions and reported the same diagnostics as before.
  - **What a range's pages are.** From the page the range starts on to the page before the next
    range starts. The blank page a recto break inserts belongs to the range before the break and is
    counted there, as `{pages}` counts it, and draws no band. The pages before the first range are
    a range of their own, and a document with no range prints what `{pages}` prints. A
    `PageLabelRange` used at two breaks is two ranges, each counting its own pages. The count is
    read from the last counting pass, so a page reference that moves the start of a range moves the
    count with it.
  - **What is refused.** Setting `NoHeader` with `Header`, or `NoFooter` with `Footer`, throws
    `ArgumentException` from the setter that runs second. The setter also refuses what `BandZone`
    refuses for a run: a null template or one with an unpaired surrogate throws `ArgumentException`,
    and an undefined `Standard14` value, a font size that is not a finite number of at least 5e-6, a
    colour channel outside 0 to 1 and a height that is not a finite number of at least 5e-6 throw
    `ArgumentOutOfRangeException`. Before any layout, the save refuses a zoned range band whose logos
    do not fit, a Standard 14 font that draws text under a PDF/A or PDF/UA claim, and a URI link on a band
    with a template that is not only white space under a PDF/UA-1 claim, each with `InvalidOperationException` naming the range, and a
    document header or footer whose height is negative or not a finite number while a range sets a
    band of that kind, with `ArgumentException`. The document can be saved once it is fixed. Two
    refusals need the text and come after the layout, so the document cannot be saved again: a band
    in an embedded font that another document made (`ArgumentException`, `ParamName` `handle`), and a
    chapter title with an unpaired surrogate measured in an embedded font (the encoder's
    `ArgumentException`, `ParamName` `s`).
  - **Tokens are opt-in.** Without `RangePagesToken` a template that holds the text
    `{rangepages}` prints it as it always did, and `RunningBand.Resolve` leaves the token as
    written.
  - **Reports.** A cut range band is reported once per band and kind, named by its range, as one
    item of `Document.Diagnostics` and one `Document.BandTruncations` entry. A band object the
    document and a range, or two ranges, use as the same kind (both headers or both footers) is one
    band and is reported once: as the document's when the document uses it, otherwise named by the
    first range that holds it. One object used as a header in one place and as a
    footer in another is reported once for each, as the document's own header and footer already
    were. The reports are in a fixed order: the document's header, its footer, then the range bands
    in the order the ranges are set (`Document.PageLabel` first, then the breaks in the order they
    were added, not the order of the pages they label), a range's header before its footer.
  - A range whose band uses an embedded font can be used only in the document that owns the font.

- **`Document.DrawNestedListLevels` draws every level of a list (#483).** Off by default, which
  draws two levels as 2.3 does and reports the items below them (see below). With it set, a list
  that the document lays out with the new layout draws every level of `ListItem.Children` to
  `ListItem.MaxNestingDepth` (100), each as one `LI` of its own under the `L` of the list, which is
  one `L` also when split over pages (#285), in the order the list reads. An ordered list
  marks each level with its own style and restarts at 1 under each parent. An unordered list
  cycles bullet, white bullet and black small square, so level 4 is a bullet again. The marker of
  level n starts n - 1 indents in and its text n indents in, or at the marker's right edge when
  that is further, and the gutter rules of `ListElement.Indent` apply at each level. Every
  decision such a list takes sees every level: its size, which entries fit a page, anchors and
  pagination. The setting travels on the new
  `LayoutContext.DrawNestedListLevels`, which `WithArea` copies. A list renderer keeps the value
  it was first laid out with and refuses the other.
  - **What the setting refuses, in a list laid out with the new layout.** `AddChild` still throws
    nothing. The save is refused with `InvalidOperationException` naming the item and its level
    for an item that is its own ancestor, a chain below level 100, and more than 100,000 items
    below the second level of one list. An item below the second level with a null text or a null
    child, a size or colour that is not finite, an unpaired surrogate in an embedded font, or a
    position that is not finite is refused with the exception it gets at the first two levels, and
    so is a second-level item given a null child. An anchor held by an item the list draws twice is
    refused as one held by two elements is; `ListItem.Anchor` says when. A page reference below
    the second level prints a label that can move its target, and a pagination that then does
    not settle is refused as it is at the first level; with the setting off the same document
    saves.
  - **A list laid out as its twin** (a list a renderer of yours holds; one that holds an entry no
    page holds, at any level; one whose layout with every level would take it past the
    continuation limit; and every list of a document that holds a renderer of yours, an entry in a
    font it cannot draw, or an element near the continuation limit) draws two levels with the
    setting on or off and looks one level below the second for second-level items that hold
    children. The list itself refuses nothing below them. Which items the save reads for a
    fallback chain is stated on `TextStyle.FallbackFonts`. `ListItem.Anchor` says which anchor and
    link checks apply to it, and when.
  - **Reported with the setting off, and by a twin with it on:** those items are reported once as
    the new `NestedListLevelsNotDrawn` (209), counted per second-level item, which strict mode
    refuses; with the setting on the message names why the list was laid out as before. A loop or
    a deep chain is not read. When an anchor on an item below the second level, or a link to it, is
    refused is stated once on `ListItem.Anchor`: it depends on what the check needs and on whether
    the document knows before the layout that the list is a twin.
  - `ListRenderer`'s start item counts every level in a list laid out with the new layout.
    `docs/layout-guide.md` and the Layout README state the depth.
  - The setting is off by default; a 3.0 release makes it the default (#771).

- **`Document.FitExactHeights` keeps content that fills its room exactly on the page (#847).**
  Heights are doubles, so seven lines with a leading of a seventh of the content height can compute
  as 6.999999999999999 lines, and the seventh moves to a new page. With the setting on, a height up
  to 0.000000001 pt over its room fits: in paragraphs, headings, preformatted blocks, list items
  (also where the marker is drawn as a path), note blocks, anchored blocks, tables of contents,
  indexes, pie charts, line separators, images and barcodes. The space after an element is tested
  the same way, so a line separator with no thickness or an anchored block stays on a page that the
  space fills. Inside an anchored block, a line separator with no thickness is placed after elements
  that fill the page. Off by default, and a document that leaves it off is laid out as before.
  Turning it on can change page breaks and page counts. Tables allow 0.001 pt with either value. The
  setting travels on the new `LayoutContext.FitExactHeights`, which `WithArea` copies; a renderer of
  yours that builds its own context has to pass it on. 3.0 is planned to fit such content always.

- **A list can be numbered in uppercase letters or Roman numerals, or marked with a disc, circle,
  square or nothing (#302).** `ListStyle.OrderedUpperAlpha`
  draws A., B. to Z., then AA., and `ListStyle.OrderedUpperRoman` draws I., II., III. Under
  `PdfConformance.PdfUA1` their `L` carries `/ListNumbering /UpperAlpha` or `/UpperRoman`.
  `UnorderedDisc`, `UnorderedCircle` and `UnorderedSquare` mark every level with one shape, drawn as
  the character where a font of the item has it and as a path where none does, and `UnorderedNone`
  draws no marker. Under PDF/UA-1 their `L` says `Disc`, `Circle`, `Square` or `None`. In a tagged
  file a path marker is an artifact, and its item has no `Lbl`. A path marker takes no link from
  `LinkUri` or `LinkAnchor`, while the item's text keeps it.
  **Deliberate output change:** the values 4 to 9 cast to `ListStyle` drew bullets and now name
  these six styles. Such a list can then take a different number of pages, and one near the limit
  of 50,000 page continuations can be refused.

- **`Document.BreakLongWordsAtPlaces` cuts a web address or a path after a slash or hyphen
  (#594).** Off by default, a word wider than its line is cut at the character that does not fit, as
  2.3 does. With it set, such a word is cut after the last `/`, `\` or `-` that leaves the line no
  wider than its width, so `https://example.org/a/b/c` ends a line at a segment and a Windows path
  at a folder. It applies to paragraphs, headings, list items, the paragraphs of a `NoteBlock` and
  table cells given as a string or as runs. A word with no such place that fits is cut at the
  character, and a word that fits is never cut. No hyphen or other glyph is added at the cut.
  Following UAX #14, a `-` before a digit and a `/` or `\` before a digit that follows a digit
  (`1/2`) are cut at only when no other such place fits. `?`, `&`, `=`, `.`, `_` and `#` are not
  places. A link on the word gets one rectangle per piece.
  - **The value travels on the new `LayoutContext.BreakLongWordsAtPlaces`.** The document sets it on
    every context it hands out. A renderer of yours that lays a built-in renderer out passes it on by
    deriving the child's context with `WithArea`, on any thread or task; a context built with
    `new LayoutContext(area)` has it false. A paragraph or table renderer keeps the value it first
    wrapped text with, and so does every piece a paragraph, a table or a list splits into: laying
    one out again with the other value throws `InvalidOperationException` from that call, and so
    from the save. A list instance builds its entries again for each save, so it follows each
    document and is refused only within one save. `Preformatted` does not read the value and cuts at
    the character. A wrap that takes no context cuts at the character.
  - **A program that never sets either property saves to the same bytes as before, with the same
    verdicts.** The value is not read from the thread, a task or an earlier save.
  - **Turning it on can make a save fail that succeeded.** A cut after a place ends a line earlier,
    so a text takes the same lines or more. A single element that then needs more than 50,000 page
    continuations is refused, as is a table whose repeated header rows or row-span group no longer
    fit a page, and any other element that becomes too tall for a page. The throws are
    `InvalidOperationException` from `Save`, `SaveAsync` and the `Sign` methods, not from the
    setter. A value set on the document after a save is never used. Issue #750 tracks making the
    cut the default.
  - In an untagged document text extraction returns the pieces as written, with the extractor's
    line separator between them. In a tagged one an address cut over lines of one page is one `Span`
    with `ActualText` (#602).
- **A running header or footer holds a left, a centre and a right zone (#365).** A book-style band
  puts a title at the left, a chapter at the centre and a page number at the right on one line.
  `new RunningBand(left, center, right)` takes three `BandZone` values, each one holding styled
  `TextRun`s, a logo made with `BandZone.Logo(LayoutImage)`, or nothing (`BandZone.Empty`). Every
  run resolves `{page}`, `{pages}` and, with `ChapterToken`, `{chapter}`, through the scan a string
  band's template gets, so a band that holds `{pages}` makes the passes a string band makes. The
  zones stand at the content box's left edge, centre and right edge, and all the text sits on one
  baseline: the largest ascent and descent of the band's fonts, taken from their bounding boxes,
  make a text box that is centred in what the rule leaves of the band. A logo is as tall as the
  band less the rule, is drawn as an artifact in a tagged document, and has no alternative text.
  `Rule` takes a `BandRule` along the band's top or bottom edge, inside the band, across the
  content width, on every page that has the band (a blank page a recto break inserts has neither
  band nor rule); it also works on a string band. The rule keeps 1 point clear of the text box and
  the logos, and a band too short for its text box plus the rule is refused by the save. With
  `Document.MirrorMargins` set, `MirrorZones` swaps the left and right zones on
  even pages, counted by physical page, so the first page of a decimal body that follows three
  roman pages swaps. Zones that would overlap are cut and not overprinted: a logo is kept whole,
  then the right zone, the left and the centre take what is left with `ZoneGap` points (6 by
  default) to their neighbours. A zone is cut as one text at the last literal space that fits, in
  any run (not a space at its start, and only the first of a run of spaces), and a page number,
  page count or chapter title is drawn whole or not at all, so a zone that cannot show a number
  leaves it out. The cut is reported through `Document.BandTruncations` and the
  `BandTruncated` diagnostic as a string band's cut is. The save refuses logos that cannot stand
  side by side or would be written with no area, and a height below the text box plus the rule,
  with an `InvalidOperationException` naming the band. What the zone alone decides is refused when
  it is built: a null zone, run or style, a page reference, a link, an undefined `Standard14` value,
  an unpaired surrogate, a font size below 5e-6, a colour channel outside 0 to 1, an image with no
  area, a rule width that is negative or not finite, and a zoned band's height below its text box.
  A font handle from another document is refused by the save. A document that sets no zone and no
  rule saves to the same bytes as before.
  **Attention, source break:** the new constructor takes three parameters, as the string constructor
  does, so `new RunningBand(default, default, default)` and `new RunningBand(null!, null, default)`
  no longer compile (CS0121, ambiguous). Callers that are already compiled are unaffected, and a call
  whose first argument has a type compiles as before.

- **`NoteBlock` sets paragraphs apart with a background, a border and padding (#703).** A note, a
  warning or a tip no longer has to be a one-cell table that the structure tree calls a table. A
  `NoteBlock` holds paragraphs, so a bold lead-in run, a link and a page reference work in it as
  they do in a paragraph, and `Document.Add(NoteBlock)` places it. `Background`, `BorderColor`,
  `BorderWidth` and `Padding` draw the box, inside the content width, with the text starting at
  the left edge plus the border plus the left padding. A block that splits across pages holds a
  whole box on every page it reaches: the background, all four borders and the top and bottom
  padding. The paragraphs are laid out line by line in the page's room less those insets and split
  wherever it ends, so a tall padding leaves little room on each page. The save refuses a block as
  too tall only when an empty page cannot hold the two insets plus one line of the tallest line
  the block holds, or when the border and padding leave no width. `BreakBefore`, `KeepWithNext`,
  `KeepTogether`, `Anchor` and `SpaceAfter` read as on the other elements. A paragraph inside
  keeps its own `SpaceAfter`, which spaces the paragraphs, its anchor and its language. It sets no
  page break, keep request, line count or margin, and the block's padding does the indenting: a
  paragraph that sets one of them is refused when it is added, with an `ArgumentException` naming
  the property. A paragraph with no text is a blank line. In a tagged document the block is one
  `Div` structure element in every file, with the paragraphs as its children; the background and
  border are an artifact. It is never tagged as a table or as `Note`. A negative or non-finite
  `BorderWidth` or padding edge, and a colour channel that is not a finite number from 0 to 1,
  throw `ArgumentOutOfRangeException` from the setter, and a null paragraph throws
  `ArgumentNullException`. A block with no paragraph is refused by the save before any layout.
  Lists, tables, headings and preformatted text cannot be added to a block. A document that does
  not use the block saves to the same bytes as before.

- **`LayoutImage.FromBytes`, `FromFile` and `FromStream` load an image from its signature (#291).**
  A caller adds a picture without naming a Kernel type or knowing its format. The factories read
  the format from the first bytes (PNG, JPEG, TIFF, BMP, GIF, JBIG2 with its file header, and
  JPEG 2000 as a JP2 file or a bare codestream) and call the loader a caller would have called, so
  the document saves to the same bytes as one built with that loader. A JPEG is passed through as
  `/DCTDecode`. CCITT data and JBIG2 in its embedded form have no signature and still go through
  `CcittImageLoader` and `Jbig2ImageLoader`. Each factory also takes `ImageLoadOptions` or
  `GifLoadOptions`, which go to the loader as an explicit call would pass them; what a loader does
  with each member is that loader's behaviour. Options for a loader that takes none (any
  `ImageLoadOptions` other than the default for JPEG, BMP and GIF, and any `GifLoadOptions` other
  than the default for every other format) are refused with `ArgumentException`, and a member
  that is not a defined enumeration value is refused with `ArgumentOutOfRangeException`. Empty
  data and data with an unknown signature are refused at the call, and the message for an unknown
  signature names the first bytes in hex. What a loader refuses keeps its exception type and
  message. A stream is read from its current position to its end, need not be seekable, and is
  left open; a stream or file over a fixed bound is refused with `InvalidDataException`, and
  `FromBytes` has no bound. A TIFF can still make its loader allocate far more than the file
  holds (#534), and the factories reach the same code.
- **`SpaceAfter` sets the gap after a block element (#700).** `Paragraph`, `Heading`,
  `ListElement`, `Preformatted`, `TableElement`, `LayoutImage`, `LineSeparator` and `PieChart` take
  a `SpaceAfter` in points, so a caller sets the gap between two elements once, on the first,
  instead of putting a top margin on whatever follows. The bottom margin of a paragraph, heading,
  list, table or preformatted block still adds no space; on an image, separator or chart it
  already does, and the gap adds to it. The gap never carries over to another page: it is spent
  when it fits in what is left of the page, and otherwise dropped, with the next element starting
  at the top of the next page. After the last element it adds no space and no page. Under
  `KeepWithNext` the gap lies between the kept elements and counts when the document decides
  whether they hold. A value that is not finite or is below zero throws
  `ArgumentOutOfRangeException` from the setter. A document that sets none saves to the same bytes
  as before. 3.0 honours `Margins.Bottom` and removes this property (#704).
- **`Standard14Substitutes.GetFontProgram` returns a bundled Liberation font (#702).** A Layout
  `Document` exposes no `PdfDocument` for `EmbedStandard14Font` to extend, so a program built on
  one could not call it.
  `doc.UseTrueTypeFont(Standard14Substitutes.GetFontProgram(Standard14.TimesRoman))` now
  registers the face and returns the handle for `TextStyle.FontRef`. Each call returns a new
  array. Symbol, ZapfDingbats and a value the enumeration does not name throw
  `NotSupportedException` at the call, as `EmbedStandard14Font` does. Registering the same bytes
  twice returns the handle the document already holds, so the document embeds one subset. A
  document that does not call it saves to the same bytes as before.

- **A sample manual built with the Layout API alone.** `samples/VellumPdf.Samples.Manual` is a console
  project, in the solution and never packed, that writes the user manual of a made-up product as a
  PDF/A-2u file. The library numbers its headings, appendices, tables and figure, prints and links the contents, the
  index and every reference, and draws the note boxes, the nested lists and the running bands of each
  part. Its README lists what the Layout API cannot do yet for such a document. The new page
  `docs/build-a-manual.md` recreates the manual step by step. A test compares its code with the
  sample's, and another fails when the page does not name a type of Layout that the sample uses. `SampleManualTests` in the Layout test project builds the manual and checks it with veraPDF,
  qpdf and pdftotext, and fails if the compiled sample names `IRenderer`, `PdfCanvas` or `PdfDocument`.
  The sample assembly is left out of the coverage scope. There is no change to any package.

- **Keep with next, keep together, and a minimum of lines at a page break (#306).** A heading can
  stay on the page of the text after it, an element can move whole to the next page instead of
  splitting, and a paragraph can keep a number of lines on each side of a break. All of it is opt-in:
  a document that sets none of the new members saves to the same bytes as before.
  - `KeepWithNext` on `Paragraph`, `Heading`, `TableElement`, `ListElement` and `LayoutImage`.
    `KeepTogether` on the same types except the image, which does not split.
    `Paragraph.MinLinesBeforeBreak` and `MinLinesAfterBreak`, 1 by default. A count below 1 throws
    `ArgumentOutOfRangeException` from the `init` accessor. There is no upper bound: a count above
    the paragraph's line count moves the whole paragraph to the next page when it would split
    below the top of a page, and splits it where the page ends, with a warning, at the top of one.
    The two counts are named for what they do, because the traditions that define "widow" and
    "orphan" define them the opposite way round.
  - Consecutive top-level elements with `KeepWithNext`, and the element after them, form a group.
    When that element's first piece would start on a later page than the page the run ends on, the
    whole run moves to the next page. A `PageBreak`, or an element with `BreakBefore` set, ends the
    group. The next element is placed by its own rules, so its line counts and `KeepTogether`
    decide what counts as a first piece that fits. A paragraph that splits keeps only its last
    piece with the element after it.
  - A request is dropped, not thrown, when honouring it would leave a page empty or cannot be done
    on an empty page: a run that starts at the top of a page, a group that does not hold from the
    top of the next page either, a `KeepTogether` element that does not fit on an empty page, a
    paragraph whose line counts cannot be met at the top of a page. When two requests conflict,
    `KeepWithNext` is dropped first, then `KeepTogether`, then the line counts. The save lists each
    one as a new warning, `LayoutDiagnosticCode.KeepWithNextRelaxed` (801), `KeepTogetherRelaxed`
    (802) or `MinLinesRelaxed` (803), with the element kind, its position and the page. They are
    warnings, so `StrictDiagnostics` still saves. A `KeepTogether` element is reported whenever it
    splits, including when a line count first moved it to the top of the next page and it does not
    fit there.
  - The line counts are read for a paragraph added to the document, as a `Paragraph` or as a
    `ParagraphRenderer`. A custom `IRenderer` that wraps a `ParagraphRenderer`, and a call to
    `ParagraphRenderer.Layout` that you make yourself, ignore them and place as many lines as fit,
    so setting them there cannot make a save throw.
  - Anchors, outline entries, page-label ranges and mirrored margins follow the page an element is
    finally placed on, and an element moved to the next page takes that page's margins.
  - **Attention:** to decide where a group goes, the document lays out the group and the element
    after it once more before it places any of them, and again from the next page when the group
    does not hold where it stands below the top of a page (at a page top that second pass is
    skipped), so a document that flags many elements makes more layout calls.
    A custom `IRenderer` that is the element after a group can be laid out ahead of the elements
    before it, and with areas on pages it does not end up on. A `Full` result is still drawn after
    the last `Layout` call on that instance; see `IRenderer.Layout`.

- **`{chapter}` in a running band (#603).** `RunningBand.ChapterToken` turns on a `{chapter}`
  token that prints the title of the chapter the page is in, so a header can read "Hoofdstuk 2:
  Ontwikkeling" on the pages of that chapter. It is `false` by default: a template that holds
  `{chapter}` without it prints that text as it always did, and a document that does not set the
  property saves to the same bytes.
  - A chapter is a level-0 `Heading`. A page shows the first one whose first line is on the page,
    else the last one drawn on an earlier page, else no text where the token stands; the rest of
    the template is drawn as written. A heading that splits over a page break counts on the page
    it starts on. A page where the next chapter starts partway down shows that next chapter, and
    the blank page a recto break inserts has no band, so it shows no title. The title is the
    heading's `BookmarkTitle` when set, otherwise its text, with a run's `ActualText` in that run's
    place. A tab, line break, form feed or other control white space in it is drawn as a space.
  - The save refuses a title with an unpaired surrogate when the band's font is embedded
    (`ArgumentException`), and a template that repeats `{chapter}` until the text passes
    `int.MaxValue` characters (`InvalidOperationException`).
  - Headings of other levels and anything a custom `IRenderer` draws start no chapter.
  - The save follows chapters only when a band sets the property and holds the token, and only in
    the drawing pass, so the page count and the number of layout runs do not change. A title wider
    than the band is cut and reported as `BandTruncated`, like any band text.
  - `RunningBand.Resolve(int, int)` knows no headings and leaves `{chapter}` as given.

- **`Document.MirrorMargins` for double-sided print (#608).** With it set, `Margins.Left` is the
  inside margin and `Margins.Right` the outside one. The inside margin is on the left of a
  right-hand page (an odd physical page number, page 1 first) and on the right of a left-hand
  page; top and bottom do not change. The default is `false`, where every page keeps `Margins`
  as before and a document that does not set it saves to the same bytes.
  - The content box has the same width on every page, so a paragraph wraps the same way on a
    right-hand and a left-hand page and only its left edge moves. Nothing new is refused: the
    margins a save refuses are the ones it refuses without the property, with the same exceptions.
  - A header or footer aligned `Left` or `Right` swaps sides on a left-hand page, so a page number
    aligned right stays on the outside edge. `Center` centres in that page's content box. A band is
    drawn as left unless it asks for center or right, so `Justify` and a value the enumeration does
    not name swap too. Body alignment never swaps.
  - The side follows the page's position in the file, not its page label, and the blank page a
    recto break inserts counts. The first page is always right-hand.
  - A custom `IRenderer` is offered the content area of the page it lands on, so when `Left` and
    `Right` differ its `Area.X` differs between pages. One that keeps an X from an earlier `Layout`
    call must not reuse it.
- **A PDF/UA-1 claim now reports a table that is not a regular grid (#900).**
  `LayoutDiagnosticCode.IrregularTable` (303) names a `Table` element that
  veraPDF 1.30.4 refuses under its rule 7.2-15, 7.2-42 or 7.2-43: a cell that overlaps another, or
  rows that fill different numbers of columns. It also names a page break inside the `RowSpan` of a
  header cell, which leaves the cells below drawn under the wrong column (#877). The message names the row and says what to change, and names the rule where the validator refuses
  the file. The text of
  ISO 14289-1 has no rule for this, so the item is a warning with no `Clause`, `StrictDiagnostics`
  saves the file, and the bytes are unchanged. A `Table` element gets one item, for its first fault. A structure tree you build yourself is not checked.
- **`LayoutDiagnosticCode.SurplusCell` (302) lists a table cell that is not drawn because it got
  no column (#487).** The XML documentation of the code states the rule under which a row loses no
  cell. The item is listed for a cell that holds text or has a background of its own, and names the row and the cell.
  It has error severity, so `Document.StrictDiagnostics` now refuses a save that used to leave the
  cell out. Without strict mode the file's bytes are unchanged. A row that no page draws for
  another reason is not listed.
- **`LayoutDiagnosticCode.CellWhiteSpaceDropped` (301).** A table cell was wrapped at spaces alone
  and sized from its whole text, and its tabs and line breaks were left out of what is drawn,
  because reading its line breaks, or its other control white space as spaces, would have left a
  repeated header row or rows joined by a `RowSpan` no room on a page, or would have taken the table
  more page continuations than one element may take. A warning, so `StrictDiagnostics` saves: the
  text stays, and the words those characters separated run together in the drawing and in
  extracted text.
  `Count` is the number of pages on which the cell was drawn from its first line, so a repeated
  header row counts once per page and any other cell counts once, however many pages a cut row
  spans. See the entry for #611 under Fixed.

- **`Preformatted`, a block that keeps every space and tab (#591).** `Document.Add(Preformatted)`
  draws text whose spacing is its meaning: command blocks, configuration, ASCII tables. The default
  style is Courier at 10 pt. `Document.SetDefaultFont` does not apply.
  - A line ends at CR LF, a lone CR or a lone LF. Every space is kept, leading, repeated and
    trailing. A tab becomes the spaces that reach the next stop, `TabWidth` columns apart (1 to 32,
    default 8), counting extended grapheme clusters, so the content stream holds no tab byte. In a
    monospace font, for text of one character per column, the columns line up and
    `pdftotext -fixed` returns them. A zero-width character that forms a cluster of its own, such as
    a combining mark at the start of a line or after a tab, shifts the columns after it. `-layout`
    collapses runs of spaces, so it is not an exact oracle.
  - A line wider than the content box is split into segments, each but the last followed by a hook
    drawn as an artifact, so it enters neither the structure tree nor extracted text. No character
    is dropped. The save lists the wrapped lines as the new `LayoutDiagnosticCode.PreformattedLineWrapped`
    (104, a warning, so `StrictDiagnostics` still saves). New `LayoutElementKind.Preformatted` (11).
  - The constructor throws `ArgumentException` for control characters other than tab, CR and LF,
    for U+2028 and U+2029, and for an unpaired surrogate. It also refuses a style with a font size
    below 0.000005 or above 1e30 (the ceiling keeps every number the block writes far inside the
    ±3.403 × 10^38 range of ISO 32000-1, Annex C, Table C.1, which ISO 19005-2, 6.1.13 applies) or
    not finite, a non-finite leading, a colour channel outside 0 to 1, a Standard-14 value the
    enumeration does not name, Symbol, ZapfDingbats, or a `LinkUri`.
  - Before any layout, the save throws `InvalidOperationException` when the content box cannot
    hold one line. Under a PDF/A or PDF/UA-1 claim it also throws when the font is not embedded or
    has no glyph for a character, and, under PDF/A-2a, PDF/A-2u and PDF/UA-1, for U+FEFF and
    U+FFFE. These refusals leave the document saveable once the named setting is changed.
  - With no claim, a character the embedded font lacks is drawn as glyph 0 and listed as
    `NotdefGlyph` (102), as for a paragraph, so `StrictDiagnostics` refuses that save.
  - In a tagged document the block is one `P` structure element, with marked content on each page it
    is on. Nothing in the character stream separates two lines. Documents without the element save
    to the same bytes as before.

- **`Preformatted.KeepTogether` and `KeepWithNext`, a code block can stay on one page (#701).** The
  members behave as they do on `Paragraph` and `Heading`. A block that would split below the top of
  a page moves to the next page when it fits there, and `KeepWithNext` keeps the block's last piece
  on the page the next element starts on.
  - A block that does not fit an empty page, or already starts at the top of one, splits between
    lines as before and the save lists `KeepTogetherRelaxed`, a warning. A `KeepWithNext` request the
    pages cannot hold is dropped and listed as `KeepWithNextRelaxed`.
  - Nothing is refused. A block with neither flag saves to the same bytes as before.

- **`Preformatted.Anchor`, a code block can be a link target (#693).** The property has the name
  rule, the refusals and the named destination of `Paragraph.Anchor`: a name of 1 to 127
  characters from `A-Z a-z 0-9 . _ - :` is accepted, any other name throws `ArgumentException` from
  the `init` accessor, and the save adds `[page /XYZ 0 top null]` to the `/Names` `/Dests` tree at
  the top of the block's first line, below its top margin. A block that splits across pages reports the anchor
  from its first piece only, so the destination is on the page the first line is on.
  - A name held by a `Preformatted` and by another element of any kind is refused like a name held
    by two paragraphs: the save throws `InvalidOperationException` before any layout, naming both
    elements, and the document stays saveable.
  - A block with no anchor saves to the same bytes as before.

- **Page labels and anchors (#262, Layout).** A document can set the page numbers a viewer shows,
  and name places that other documents and links can open it at.
  - `PageLabelRange(style, prefix, firstNumber)` describes a run of pages: decimal, upper or lower
    case Roman numerals, or upper or lower case letters, with an optional prefix and a first
    number. `Document.PageLabel` starts a range at the first page and `PageBreak.PageLabel` at the
    page the next element lands on. The save writes them as the catalog's `/PageLabels` number
    tree. When no range starts at the first page it adds a decimal one there, because ISO 32000-2,
    12.4.2 requires a value for page index 0. When two ranges land on one page the later one
    applies, and `Document.PageLabel` counts as the earliest.
  - `{page}` in a running band prints the page's label once any range exists (`iv`, `A-9`).
    `{pages}` stays the number of pages, and a document with no range prints the decimal number
    as before and writes no `/PageLabels`. A label is copied as it is and never scanned for
    tokens.
  - `Anchor` on `Paragraph`, `Heading`, `TableElement`, `ListElement`, `ListItem` and `LayoutImage`
    adds a named destination, `[page /XYZ 0 top null]`, to the `/Names` `/Dests` tree at the
    element's first placed line, whether or not a link refers to it, so `file.pdf#nameddest=name`
    opens there. A name is 1 to 127 characters from `A-Z a-z 0-9 . _ - :`; any other name throws
    `ArgumentException` from the `init` accessor, and so does a bad `PageLabelRange` argument from
    its constructor.
  - The save throws `InvalidOperationException` before any layout, leaving the document saveable,
    for an anchor held by two elements and for a labelled `PageBreak` with no element after it.
    It throws after the layout, leaving the document unsaveable, for an anchor on content the
    renderer never draws, such as a list item below the second level.
  - A custom `IRenderer` reports no anchor of its own and cannot start a range; put a labelled `PageBreak`
    before it.
  - Nothing changes for a document that uses none of these members. Nine documents (bands,
    headings, lists, tables, breaks, PDF/A-2u, tagged) saved to identical bytes before and after.

- **`Heading` and `ListItem` take runs (#367).** `new Heading(IEnumerable<TextRun>)` and
  `new ListItem(IEnumerable<TextRun>)` build the element from runs in their own styles, as a
  `Paragraph` does, so one word of a heading can be bold and one run of a list item can be a link.
  `Heading.Runs` and `ListItem.Runs` return the runs.
  - A tagged document gets one `Hn` structure element and one marked-content sequence per heading,
    one for each page when it splits, whatever the number of runs. `Heading.Text` is the
    concatenation of the run texts and is the outline title unless `BookmarkTitle` is set;
    `Heading.Style` is the first run's style.
  - A run is a link only through its own style's `LinkUri` or `LinkAnchor`, or as a
    `TextRun.PageReference`. The annotation covers that run and a space
    that opens the next run, as in a `Paragraph`. On a list item, `ListItem.Style` styles the
    marker and the children that set no style of their own, not the item's runs.
  - A null sequence and a null run throw `ArgumentNullException`, and a run with a null style
    throws `ArgumentException`, from the constructor. An empty sequence is accepted, as an empty
    string is.
  - A run that draws no text, because it is empty or holds only white space, has its style
    unchecked by the save, as in a `Paragraph`.
  - Per-run language is not written: `Heading.Language` and `ListItem.Language` still apply to
    the whole element.
  - The string constructors are unchanged, and a document built with them saves to the same bytes.

- **A table cell takes runs (#692).** `new Cell(IEnumerable<TextRun>)` builds a cell from runs in
  their own styles, next to `new Cell(string)`, so one word of a cell can be bold and one run can
  be a link. `Cell.Runs` returns the runs, or null for a cell built from a string, and
  `Cell.Content` is their text joined.
  - The runs are read as one string. Line ends, other white-space control characters and the
    break points between words are those of a string cell, and a run boundary inside a word draws
    no space. A cell of runs that share one `TextStyle` instance and hold text draws the text,
    positions and operators of the string cell of the same text and style.
  - Each line is as tall as the largest leading among the runs that hold text, and the first
    baseline lies one largest font size of those runs below the top of the cell's content,
    padding included. A run that holds only a line end or white space counts. `Cell.Style` and
    `TableElement.DefaultCellStyle` do not style a run; when no run holds text the cell takes
    them, as the string cell of the empty string.
  - A run is a link through its own `LinkUri`, over the width its text is drawn at on each line
    it is on and cut to the cell. A run cell's own `Style.LinkUri` does not link it. Links in a cell are
    tagged under a PDF/UA-1 claim only (see #550).
  - A null sequence and a null run throw `ArgumentNullException`, and a run with a null style
    throws `ArgumentException`, from the constructor. So does a run that holds text and has a
    colour channel that is not finite or lies outside 0 to 1, with `ArgumentOutOfRangeException`
    (ISO 32000-2, 8.6.4.3). An empty sequence builds an empty cell. `Cell.Runs` is read-only.
  - The continuation limit counts the characters of every run, and a cell that would reach it is
    read unbroken from its runs as a string cell is.
  - The string constructor and a table of string cells are unchanged, and save to the same bytes.

- **`Document.Timestamp` and `Document.DocumentId` (#597).** The Layout `Document` now forwards the
  two pins that `PdfDocument` already had. `Timestamp` sets the instant written as the XMP creation
  and modification date and mixed into the derived file identifier; with it pinned, two documents
  built by the same calls save to the same bytes on one library build, one runtime and one
  operating system, unless the instant is before 1970 and `DocumentId` is null: the derived
  identifier then follows the current culture's minus sign, and pinning `DocumentId` as well
  removes the dependence. `DocumentId` sets both strings of the trailer `/ID`; a value that is not 16 bytes
  is refused by the setter with `ArgumentException`. An encrypted document is never reproducible,
  and a signature takes its time from `PdfSignatureSettings.SigningTime`. Nothing changes for a
  document that leaves both unset.
- **`Heading.BookmarkExpanded` and a four-argument `DrawContext.AddOutlineEntry` (#609).** A
  heading's bookmark can now be written closed: `BookmarkExpanded = false` gives the entry a
  negative `/Count` (ISO 32000-2:2020, 12.3.3, Table 151). The value only takes effect when later
  bookmarks nest under the entry; an entry without children has no `/Count`, so the file is the
  same as with `true`. The new `AddOutlineEntry(title, level, layoutY, expanded)` overload refuses
  a null title (`ArgumentNullException`) and a position that maps to a non-finite destination
  (`ArgumentOutOfRangeException`) at the call. The three-argument overload is unchanged and writes
  an open entry.

- **`Document.Diagnostics` and `Document.StrictDiagnostics` (#607).** One channel for what a save
  keeps while it loses, misplaces or substitutes content, and an opt-in switch that turns each
  report into a refusal.
  - `Diagnostics` lists `LayoutDiagnostic` items (`Code`, `Severity`, `Message`, `Clause`,
    `ElementKind`, `ElementIndex`, `PageNumber`, `Count`), one per code and subject, replaced by
    each save that succeeds. It is a read-only view.
  - The codes are `NullTextRunStyle` (a `TextRun` with a null style that yields no word),
    `UnencodableCharacter` (a character written as `?`, one item per character with its count,
    mirroring `TextEncodingWarnings`), `NullGrandchildText` and `NullGrandchild` (a null text or a
    null child below the second level of a list), `BandTruncated` (mirroring `BandTruncations`) and
    `DiagnosticsDropped`.
  - A save stores at most 1,000 distinct items. When it drops any, the list ends with
    `DiagnosticsDropped`, whose `Count` is the number of occurrences dropped.
  - `TextEncodingWarnings` and `BandTruncations` keep their content and order.
  - With `StrictDiagnostics = true`, a save that would report an error item throws
    `InvalidOperationException` after the layout and before anything is written. That holds for
    every save overload and for signing. An existing file at the path keeps its bytes, and a file
    the save created is removed.
  - The switch is off by default. No document that saved on 2.3.3 stops saving, and the bytes of a
    saved document do not change. 3.0 refuses every error item (#614).

  **Attention:**
  - A running band cut to fit is now an error, so the earlier documentation that called it "not an
    error" no longer holds, and strict mode refuses it.
  - Strict mode runs after the layout and before the write. A refusal that only the write raises,
    such as a signature page past the last page, and a cancellation seen after the layout started,
    give way to the strict refusal when the switch is on.
  - A save now walks the list items below the second level to look for nulls. It visits each
    item once, however many lists and second-level items reach it, so the work is linear in the
    items and child links you built there. A null text or null child is counted once in the save,
    under the first list the document draws, in drawing order, that reaches it. A list that
    starts at a later item, or that your own renderer lays out and does not draw, takes no part.
  - The marker the library draws on a list item, such as the nested bullet in a Standard 14 font,
    is not listed as an unencodable character when the document draws the list. A list that your
    own renderer draws through a `DrawContext` you built can still list it.
- **`PdfCanvas.NotdefGlyphs`, `PdfDocument.NotdefGlyphs` and `NotdefGlyphWarning` (#592).** A
  character an embedded font has no glyph for is written as glyph 0, and until now nothing said
  so. `PdfCanvas.NotdefGlyphs` lists each glyph 0 the canvas writes, one entry per character and
  font resource in order of first occurrence, with a `Count`; `PdfDocument.NotdefGlyphs` gathers
  the lists of the pages whose canvas was finished. `Character` is null for glyph ids passed to
  `PdfCanvas.ShowGlyphs`, because the canvas sees ids and not text. Each list holds at most 1,000
  entries, and `NotdefGlyphsDropped` counts the rest. `TextEncodingWarnings` is unchanged and does
  not list glyph 0.
- **`LayoutDiagnosticCode.NotdefGlyph` (#592).** The layout reports each character and font
  that was written as glyph 0, with the count, in `Document.Diagnostics`: built-in elements, list
  markers and running bands name the character, and a custom renderer that passes glyph ids is
  reported with the character unknown. The clause is ISO 19005-2:2011, 6.2.11.8 under a PDF/A
  claim and ISO 14289-1:2014, 7.21.8 under PDF/UA-1; it is null with no claim. The save still
  succeeds. `StrictDiagnostics` refuses it.
- **`PdfCanvas` writes marked content with a property list (#605).** Three members, each closed with
  `EndMarkedContent`:
  - `BeginMarkedContent(tag, lang, actualText)` opens a sequence with an MCID and returns it.
  - `BeginSpanMarkedContent(lang, actualText)` opens a `Span` sequence with no MCID, for a change
    of language or replacement text inside other content.
  - `BeginArtifactMarkedContent(type, subtype, bbox, attached)` writes an artifact's `Type`,
    `Subtype`, `BBox` and `Attached`, with the new `PdfArtifactType`, `PdfArtifactSubtype` and
    `PdfPageEdges`. With nothing to say it writes `/Artifact BMC`.

  Printable ASCII is written as it stands, and other `ActualText` as UTF-16BE. `lang` has to be
  a well-formed language tag of RFC 5646. The new members refuse a call inside a path, and the
  MCID one refuses a call while another sequence with an MCID is open. Under `PdfA2b`, `PdfA2u`
  and `PdfA2a` the save refuses a tag over 127 bytes, a `Lang` or `ActualText` string over 32,767
  bytes and a `BBox` number that is written beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13). The
  existing members write the same bytes and refuse nothing new. Layout does not call the new members.

  **Attention, source break:** `BeginMarkedContent` and `BeginArtifactMarkedContent` now have two
  overloads each. A call written for the old ones binds as before, but a method group with no
  target type, as after `var` or `Delegate d =`, no longer compiles (CS8917), `GetMethod` by name
  alone throws `AmbiguousMatchException`, and an XML `cref` without a parameter list is ambiguous
  (CS0419). An extension method of your own under either name is no longer called where the new
  member accepts its arguments.
- **`LayoutDiagnosticCode.UnembeddedFont` (#593).** While `Document.Conformance` is not `None`,
  each paragraph, heading, list, table cell or running band that selects a named Standard 14 font
  is reported once per element and font, with the number of font operators it wrote. A list,
  table, heading, paragraph or running band without a style of its own reaches this, because
  `SetDefaultFont` still applies only to `Document.Add(string)`. The clause is ISO
  19005-2:2011, 6.2.11.4.1 or ISO 14289-1:2014, 7.21.4.1. The save still succeeds, and
  `StrictDiagnostics` refuses it.

  **Attention:** the report follows the font operator, so an empty table cell in Helvetica is
  reported. That matches veraPDF, which fails 6.2.11.4.1 on it, while ISO 14289-1, 7.21.4.1,
  counts a font as used only when a glyph is referenced. The human-readable text of a
  one-dimensional barcode, set in `Barcode1D.TextFont` (Helvetica by default), selects its font
  without the diagnostics channel and is not reported.
- **Preflight reports revocation data that a signature carries unsigned (#796).** ISO 19005-2,
  Annex B.1 requires revocation information in the signature to be a signed attribute. The new
  `ISO19005-2:B.1-revocation` finding (PDF/A-2b, 2u and 2a) fires when a signer of the CMS holds
  `adbe-revocationInfoArchival` as an unsigned attribute. Other attributes and the CMS `crls` set
  are not checked, and a DSS dictionary is not read. veraPDF has no such check.
- **Internal name tree and number tree writers (#241).** `NameTreeWriter` and `NumberTreeWriter`
  in `VellumPdf.Kernel` build the structures ISO 32000-2, 7.9.6 and 7.9.7 define, which the
  catalog's `/Names` and `/PageLabels` entries, and later named destinations and embedded files,
  will hang from. They are `internal`, so they add no public API. `PdfDocument` calls them through
  the named-destination and page-label members below, and a document that uses neither writes
  no tree. Up to 64 entries make a root that holds `/Names` (`/Nums`) itself; more are cut
  into evenly sized leaves of at most 64 entries under groups of at most 64 kids, so 100,000
  entries are three levels deep. Keys sort by unsigned byte value, and `/Limits` sit on every
  node except the root, which both editions of the standard require. A duplicate key, a null key or
  value, a name-tree key over 32,767 bytes, a number-tree key outside the 32-bit signed range, and a
  stream value that is direct, or nested inside a direct array or dictionary value, are refused. An empty tree is written as a root with an empty array.
  `qpdf` 12.4.2 `--check` orders name-tree keys after converting them to UTF-8 rather than byte by
  byte, so it reports a tree in correct byte order as unsorted for some keys outside printable
  ASCII; the tests check that range by reading the file back instead.
- **Internal tables for named destinations and page labels (#262, part 1).** `NamedDestinationTable`
  and `PageLabelTable` in `VellumPdf.Kernel` turn names and label ranges into the `/Dests` name tree
  and the `/PageLabels` number tree (ISO 32000-2, 12.3.2.4 and 12.4.2), using the tree writers above,
  and `PageLabelFormatter` computes the label a page shows. They are `internal`; the next entry
  makes them reachable through `PdfDocument`. A destination name is 1 to
  127 characters from `A-Z a-z 0-9 . _ - :`; each value is an
  indirect `[page /XYZ left top null]` array. A table with no range at page 0 gets a decimal one there,
  because 12.4.2 requires a value for page index 0. Letters repeat (27 is `AA`, 53 is `AAA`) rather than
  counting in base 26, as Table 161 describes, and Roman numerals above 3999 add one `M` per thousand,
  a choice of this library because 12.4.2 sets no rule there. An empty table builds nothing and leaves
  the object numbers alone. A bad name, a duplicate, a coordinate that is not finite or lies beyond
  ±3.403 × 10^38 (the real range of ISO 32000-1, Table C.1), a first number below 1, an unpaired
  surrogate in a prefix and a prefix over 16,382 characters (written as UTF-16BE with a byte order
  mark, 2 + 2n bytes, so 16,382 characters are 32,766 bytes within the 32,767 bytes of ISO 19005-2,
  6.1.13) are refused. A whole coordinate inside the 32-bit integer range is written as an
  integer, and a whole one outside it as a real, as `PdfReal` does since #646.
- **Named destinations, links by name and page labels on `PdfDocument` (#262, part 2).**
  `AddNamedDestination(name, page, left, top)` names a point on a page; a save writes the names
  into the catalog's `/Names` tree under `/Dests` (ISO 32000-2, 12.3.2.4), so an outside reference
  such as `#nameddest=chap-1` finds the point and a link to it keeps working when the pages are
  reordered. `PdfLinkAnnotation.DestName` makes a link write `/Dest (name)` instead of a page
  reference. `AddPageLabelRange(startPageIndex, style, prefix, firstNumber)` starts a range of
  page labels with the new `PdfPageLabelStyle` (`None`, `Decimal`, `UpperRoman`, `LowerRoman`,
  `UpperLetters`, `LowerLetters`); a save writes them as `/PageLabels` (12.4.2). Both save paths,
  `Save` and `PrepareForSigning`, write the same trees, so a signed document and its extensions
  keep them. A name has 1 to 127 characters from `A-Z a-z 0-9 . _ - :`. These are refused at
  the call: a repeated name or a second range at the same start (`ArgumentException`); a page
  that this document's `AddPage` did not return (`ArgumentException`); a prefix with an unpaired
  surrogate or over 16,382 characters (`ArgumentException`, `ParamName` `prefix`); a null name or
  page (`ArgumentNullException`); a coordinate that is NaN, infinite or beyond
  ±3.403 × 10^38 (the real range of ISO 32000-1, Table C.1), a negative start index, a first number
  below 1 or an undefined style (`ArgumentOutOfRangeException` for these four); a call after the
  document was written (`InvalidOperationException`) or disposed (`ObjectDisposedException`); a
  `DestName` outside the rule (`ArgumentException`, from the initializer); and a link that sets
  `DestName` together with `Uri` (`ArgumentException` from `RegisterLinkAnnotation`, because
  ISO 32000-2, Table 176 does not permit `Dest` beside `A`) or with `DestPage` (the same
  exception, because both fill `Dest`).
  `Save`, `SaveAsync`, `PrepareForSigning`, `Sign` and `SignAsync` refuse, with
  `InvalidOperationException` and before anything is written, a link on one of the document's
  pages whose `DestName` no destination carries, and a label range that starts at or after the page
  count; the document stays usable, so adding the destination or the page and saving again
  succeeds. `DocumentRenderer.Render` raises the same refusal after its layout, and the layout's
  pages stay in the kernel document: fix it and call `PdfDocument.Save`, because a second `Render`
  lays them out again. A `Uri` together with `DestPage` still writes only the `/A` action; the
  docs now say so, and 3.0 will refuse the pair. A document that uses none of the new members writes the same bytes as
  before. With no range at page 0 the save adds a decimal one there, as 12.4.2 requires.
- **`GifLoadOptions` and `GifImageLoader.Load(byte[], GifLoadOptions)` (#498).** One property,
  `PlaceOnLogicalScreen`, default `false`. With it set the loader refuses what section 20.a rules
  out ("Each image must fit within the boundaries of the Logical Screen"): a screen with a width
  or height of 0, a frame whose far edge lies beyond the screen, and a screen of more than 100
  million pixels each throw `InvalidDataException`, and none falls back to the frame's own size.
  The option also refuses what the default path lets pass, each with `InvalidDataException`
  naming the rule and the GIF89a section: a pixel whose colour index is past the active colour
  table (22.a), image data that decodes more pixels than the descriptor declares or ends without
  an End of Information code (22.a, Appendix F; the code is read at the decoder's current width,
  and one bit narrower only where the table entry added for the last data code widened it, which
  is how `GifEncoder` writes it), image data not ended by a Block Terminator (22.c),
  a Graphic Control Extension that is not one sub-block with a Block Size of 4, or a second one
  before the same graphic-rendering block (23.a, 23.c.iii), and a top-level block that is not an
  extension, an image descriptor or the trailer (Appendix B). The canvas is the screen's size at
  4 bytes a pixel, so a 42-byte file can cost about 400 MB (the 100-million-pixel limit); do not
  enable it for untrusted files without checking the screen size in bytes 6 to 9 first. Do not rely on the default being `false`: 3.0
  may place the frame by default. A null `gifBytes` now throws `ArgumentNullException` where
  2.3.3 threw `NullReferenceException`.
- **The boundaries Layout documents are now pinned as tests.** `BoundaryContractTests` holds 67
  cases (5 facts and 62 theory rows), taken from the probes that produced the sentences in #542:
  which null argument decides when two are null on `DrawContext` and `RendererContext`, that an
  outline entry's save refuses the flipped Y, that a foreign page drops a link annotation while
  keeping the outline entry, that the five `Document.Add` overloads that carry a `TextStyle` defer a
  non-finite font size (NaN, positive and negative infinity) and an unnamed `Standard14` value to
  the save, where a nested list's indent is refused (451.2799 saves, 451.28 throws, and the boundary
  moves with the list's margins), how a heading's level places its bookmark (level 0 is always a
  top-level entry, and any other level hangs under the most recent earlier entry at exactly one
  level below it, or at the top level when there is none), and that Symbol and ZapfDingbats measure
  every non-surrogate Basic Multilingual Plane character as zero at every size probed.

  Documentation goes stale silently: #542's review rounds kept re-measuring partitions an earlier
  round had already settled, because nothing held the figures. A boundary a test asserts fails
  loudly instead. A refusal is asserted by exception type, `ParamName` or a fragment of the message,
  an acceptance by the save completing or the call returning, and a placement by the bytes written.
  The placement cases carry controls: a Helvetica line beside the Symbol one, and a default indent
  beside the infinite one. They catch a change that always places the line at the Symbol position or
  always drops the item text.
- **The bytes of the document catalog are now pinned as tests (#606).** `CatalogGoldenTests` holds
  63 cases that pin what `PdfDocument.Save` and `PdfDocument.PrepareForSigning` write for the
  catalog. Each configuration (11 on `Save`, 9
  on the signing path) is pinned by the SHA-256 of the whole file, and each classic-xref one also by
  the exact text of the catalog object. The hash is taken after inflating every `/FlateDecode`
  stream and masking byte offsets and the contents of every hint stream and
  cross-reference stream, so it does not move when the compressor's output does; the
  catalog text is not normalised. The tests pin that `Save` writes `/AcroForm` after
  `/StructTreeRoot` and before `/OutputIntents`, and only for a document with form fields, that the
  signing path writes it straight after `/Metadata`, and that the two paths number the
  output-intent object differently when a document has an outline and a PDF/A claim. A catalog
  holding every optional key and one holding only `/Lang` cover the key order and the `/Lang`
  condition. Every file also goes through `qpdf --check`. Tests only.
- **`TableElement.Add(Row)` gives a row a background (#543).** `Row.Background` could not take
  effect before: it is `init`-only, and `AddRow` and `AddHeaderRow` build their own rows without
  one. `Add(Row)` appends a row you built with `new Row { Background = ... }` and returns it. Each
  cell the row draws is filled with the colour, ahead of its border and text, unless the cell has
  a `Background` of its own; a row that repeats as a header repeats its fill, and a cell that
  spans rows is filled with the colour of the row it starts in. The call refuses a null row
  (`ArgumentNullException`) and a background channel that is not finite or lies outside 0 to 1
  (`ArgumentOutOfRangeException`, `ParamName` `row`), ISO 32000-2:2020, 8.6.4.3, and leaves the
  table unchanged. `AddRow` and `AddHeaderRow` are unchanged: a table built with them
  is saved as before.

- **`PageBreak`, `BreakBefore` and a blank page before a recto chapter (#311).** A document can now
  start an element on a new page without a custom renderer. `Document.Add(PageBreak)` ends the
  current page, and `new PageBreak { Recto = true }` starts the next element on a right-hand
  (odd-numbered) page, adding one blank page first when the next page would be an even one.
  `Paragraph`, `Heading`, `TableElement`, `ListElement` and `LayoutImage` also take
  `BreakBefore` (`PageBreakMode.None`, `Page` or `Recto`). Page 1 is a right-hand page and parity
  is the physical position in the document, never a page label.
  - A break adds no page when it is the first element, follows another break, or ends a page with
    nothing laid out on it (an element of zero height still counts as laid out); where two breaks
    meet, the stronger one applies. A break with nothing after it is dropped, so there is no
    trailing blank page. A document of breaks alone is treated like an empty one: a save throws
    `InvalidOperationException` saying it has no pages, before the destination is checked, and the
    document can still be saved once an element is added.
  - The blank page has no header or footer and no content, and it counts in `{page}`, `{pages}`
    and the page tree. In a tagged document no structure element refers to it.
  - `BreakBefore` is read from a top-level element added with its own `Document.Add` overload, or
    from the public renderer of a paragraph, table, list or image added with
    `Document.Add(IRenderer)` or `DocumentRenderer.Add`. It is ignored for an element a renderer of your own wraps, for the
    overflow pieces of a split element, and for the paragraph a heading draws with. A renderer you
    wrote yourself cannot ask for a break.
  - An undefined `PageBreakMode` throws `ArgumentOutOfRangeException` from the `init` accessor, and
    a null `PageBreak` throws `ArgumentNullException` from `Document.Add`.
  - A document that uses no break saves byte for byte as before. A form feed (U+000C) in text does
    not start a page: a paragraph, a heading and a list item draw it as a space, and a table cell
    and a running band wrote it to the font as it was until #611 made them draw it as a space too.
    A custom renderer that returns a zero-height `Partial` still forces a page.

- **Tab stops with leaders (#298).** `Paragraph.TabStops` takes a list of `TabStop` values, and a
  tab character in the text then places the text after it at the first stop to the right of the end
  of the text before it. A `TabStop` has a position in points from the paragraph's left content
  edge, a `TabAlignment` (`Left`, `Right`, `Center` or `Decimal`) and a `TabLeader` (`None`,
  `Dots`, `Dashes` or `Rule`). A decimal stop lines up on `DecimalCharacter`, a full stop unless
  you set it, so a Dutch figure column sets a comma.
  - A leader is a stroked line, not text, so a text extractor does not print it. It fills the space
    between the two texts, a quarter of the font size clear of each, and is left out when shorter
    than half the font size. Dots are zero-length dashes with round caps, on a grid anchored at the
    content edge so the dots of consecutive lines line up. In a tagged document the leader is an
    artifact outside the paragraph's structure element.
  - The text before a tab is followed by one space, so extracted text keeps `Inleiding 12` apart.
  - Text that would start left of the end of the text before it starts there instead. A tab with no
    stop to its right is one space, whether or not text comes straight before it. Text at a right,
    centre or decimal stop that does not fit after the text before the tab is placed at the same
    stop on the next line when it fits there, its leader running from the left edge; when it fits
    at its stop nowhere, the line does not end and the text is ordinary text from the pen, so a
    centred `1` at the right edge draws as `Inleiding 1`. Text at a left stop wraps word by word
    from the stop. A line with a tab at a stop starts at the left edge and is not justified,
    whatever the paragraph's alignment.
  - `TabStop` refuses a position that is not a finite number of zero or more, and an undefined
    alignment or leader, with `ArgumentOutOfRangeException`. `DecimalCharacter` refuses white space,
    a control character and a surrogate with `ArgumentException`. `TabStops` refuses a null stop and
    positions that do not strictly increase.
  - The save refuses, with `InvalidOperationException` before any layout, a stop beyond the
    paragraph's content width, and a leader in a paragraph with a run whose font size is zero or
    less, or so small that the leader's line width or dash lengths would be written as `0`. The
    document can be saved again once the page or the margins change, which cures a stop beyond the
    width. A leader-size refusal is cured by building the paragraph again with a larger size or
    stops without a leader, because a run's size cannot change after it is built. A
    `ParagraphRenderer` that a renderer of your own lays out raises the leader-size refusal from
    `Layout`.
  - A `ParagraphRenderer` that a renderer of your own lays out in an area narrower than a stop
    treats that stop as absent and, when a styled run of the paragraph holds a tab, reports the new
    `LayoutDiagnosticCode.TabStopBeyondWidth` (106, severity `Error`), which `StrictDiagnostics`
    refuses.
  - A paragraph with no stops, or an empty list, is drawn exactly as before: a tab is a space.

- **`LayoutImage.FitToPage` scales an image down to a page's content height (#471).** An image with
  no `Width` takes the full width of the content box, and its height follows from its proportions,
  so when the content box is wider than it is tall, a square image was taller than the box and the
  save threw. With `FitToPage` set, both extents are multiplied by the one factor that makes the
  height equal the content height of a fresh page, less the image's margins. It is `false` by
  default, and a document that does not set it saves to the same bytes.
  - The image is sized first as it is without the member, from `Width`, `Height`, its proportions
    and the clamp to the content width. An explicit `Height` is scaled along with the width it was
    stretched to, so the proportions the other members produced are kept. An image is never
    enlarged: one that fits keeps its size.
  - The height it is fitted to is that of a fresh page, less the image's `Margins`, and a running
    header or footer shortens it. An image too tall for the space left on the current page still
    moves to the next page, at the size it has there. Mirrored margins move the image and do not
    change its size.
  - The save throws `InvalidOperationException` when the scale takes the width or the height under
    0.000005 pt, as it does for any image extent that would be written as zero. Nothing else is
    refused.
  - A `LayoutImageRenderer` that you lay out with a `LayoutContext` built through the public
    constructor fits the image to the area that context offers.
  - A renderer of yours that wraps a `LayoutImageRenderer` and calls `WithArea` with a smaller area
    still gets the image fitted to the page, because that method keeps the document's fresh page.
    An image that fits the page and not that area is refused as too tall, and that message has
    no closing reason. Pass the context you were given on unchanged to get the document's behaviour.
  - For an image the document lays out, the exception for one too tall for a page keeps its type
    and its first sentence, and now ends with the axis and both numbers: `LayoutImage.Height 401pt
    exceeds the 400pt content height.`, or, for a height derived from the width, the derived
    height, the content height and, when the member is unset, a pointer to `FitToPage`. When the
    image has a non-zero top or bottom margin the content height is the one left inside them, and
    the sentence says so. This applies with or without the member. The files that save are
    unchanged.

- **Links to anchors, and page references (#299, #692).** A style can link to a named anchor, and a
  run can print the page label of the page an anchor lands on, forward references included. A
  document that uses neither, and sets no `LinkUri` on a cell or band style (see Changed), saves to
  the same bytes as before.
  - `TextStyle.LinkAnchor` makes the text in that style a link to the anchor of that name. The link
    is a `/Dest (name)` on the annotation, not a GoTo action. It works in a paragraph, a heading, a
    list item (the marker too, as `LinkUri` does; #302 gives the exceptions), a string cell, a run of a cell built from runs
    and a running band. A name no element holds, a style that sets both links, and a `Preformatted`
    with the property are refused: the first two from the save before any layout (in a renderer of
    yours, where the link registers, after the layout started), the last from the constructor with
    `ArgumentException`.
  - `TextRun.PageReference(anchor, style)` prints the label of the page where the element holding
    `anchor` starts, as `{page}` prints it in a band: the decimal number, or the prefix and numeral
    of the page's label range. `Text` stays empty, so the label is in no `Paragraph.Text`, heading
    text, outline title or `{chapter}`. The run is always a link to its anchor. It works in a
    paragraph, a heading, a list item and a run cell. The label is resolved by laying the document
    out until the labels stop changing (at most five measuring passes, then the drawing pass), so a
    forward reference needs no second pass from the caller. Pagination that does not settle is
    refused once the layout has started: when the labels of a pass are those of a pass two or more
    back, or are still changing after five measuring passes.
  - A link to an anchor in a running band under a PDF/UA-1 claim is refused before layout, naming
    the band: the link would be untagged. PDF/A-2a and PDF/A-2u save it.
  - **Attention:** once a document holds a page reference, the drawing pass is compared with the
    last measuring run, which no document did before. A renderer of yours that answers differently
    the later time, or a `Header` or `Footer` replaced while the document renders, then makes the
    save throw "Pagination changed between ...". Documents without a reference are not compared and
    behave as before. A reference held by a renderer the document did not add cannot be resolved and
    is refused after the layout, naming the anchor.
  - New diagnostic `LayoutDiagnosticCode.LinkNotWritten` (701), an error, for a link the document
    leaves out; see the entry under Changed.

### Changed

- **A line break in a table cell can make a later element pass the continuation limit (#679, #613).**
  A cell now ends a line at a line break and reads a tab as a space, so what follows the table can
  start lower than in 2.3.3. A single paragraph, heading, list or table after it that by itself fills
  about 50,000 pages, the most one element may take, can then need more than that and is refused:
  `Save` throws `InvalidOperationException`, and that `Document` cannot be saved again. 2.3.3 saved
  it. Build the document again with that element split into two.

- **A table of contents line stays on the page of a deeper line after it (#1041).** A page no longer
  ends between a chapter's line and the first section under it, where an empty page holds them: the
  lines of such a group start the next page together. The table's first run is not kept, so this
  rule never takes the lines away from a heading above the table; set `KeepWithNext` on that
  heading to keep the first line with it. To start those lines on a new page, set `BreakBefore` on
  the heading, or on the table when nothing stands above it. This changes against 2.4.0-preview.1:
  a list whose page ended inside a later group now ends it earlier, which can add a page and change
  the page labels. A list can now settle differently. No stable release has `TableOfContents`.

- **The XMP packet header writes `begin` as the one character U+FEFF (#742).** The header held the three
  characters U+00EF U+00BB U+00BF and so wrote the bytes C3 AF C2 BB C2 BF; ISO 16684-1, 7.3.2 gives the
  header as exactly `<?xpacket begin="` U+FEFF `" id="W5M0MpCehiHzreSzNTczkc9d"?>`, which UTF-8 writes as
  EF BB BF, and ISO 32000-2, 14.3.2 makes the metadata stream follow ISO 16684-1. `PdfDocument.Save` and
  `PrepareForSigning` write the packet under every conformance claim and under none, so this is a deliberate
  output change in every saved document: the packet is 3 bytes shorter. In an unencrypted document that
  moves every later offset (cross-reference entries, `startxref`, `/Prev`, the offsets in a linearized
  file) and changes a hash of a whole file. In an AES-encrypted document the padding usually absorbs the 3
  bytes, so the metadata stream often keeps its length and the offsets stay, but the encrypted bytes and
  so the file hash still change. Nothing else in the packet changes.
- **A `/Lang` in printable ASCII is written as a plain literal string (#844).** The catalog `/Lang` and a
  structure element's were UTF-16BE with a byte order mark whatever the value, so `en` was the bytes
  `FE FF 00 65 00 6E`. A value made only of U+0020 to U+007E is now written as it stands, `(en)`, and any
  other value keeps the UTF-16BE form. Both forms decode to the same text. This changes the bytes of every
  saved document that has such a language.
- **The enumeration `HeadingNumberFormat` is now `NumberingFormat`.** It was renamed from the name
  2.4.0-preview.1 shipped, because figure, table and list counters will share it. The members and their values are
  unchanged; a caller of the preview replaces the type name. `HeadingNumbering.Formats` is now an
  `IReadOnlyList<NumberingFormat>`.
- **A table of contents line prints the number its heading draws (#809).** With
  `Document.HeadingNumbering` set, a line starts with the number, its suffix and the title separator,
  then the title, all in one link: `1.1. Scope ..... 1` with `Suffix = "."`. A heading with `Numbered = false` has no
  number, so its line has none. The heading that titles the table is numbered like any other; set
  `Numbered = false` on it. Do not put the number in `BookmarkTitle`: the line prints the
  `BookmarkTitle` after the number. The outline and `{chapter}` are unchanged. A document without
  `HeadingNumbering` writes the same bytes as before. A listed heading with an empty or white-space
  title is still refused; its message no longer says the line would print nothing.
- **Under PDF/UA-1, a link in a paragraph, heading, list, table, caption or note is now tagged (#550).** Each
  such link, in an anchored block too, is a `Link` structure element that holds its text and an object
  reference to its annotation, and the annotation has `/Contents` and `/StructParent` (ISO 14289-1,
  7.18.1 and 7.18.5; ISO 32000-1, 14.8.4.4.2). The description is the linked text, with a run's
  `ActualText` in its place, or the URI or anchor name when that text is blank; white space and control characters become single spaces. A link to an
  anchor, a page reference, and a heading or caption reference in these places are now accepted under
  the claim, except a heading or caption reference inside a heading, which every document refuses.
  Under the claim a page, heading or caption reference is a `Reference` element that holds its `Link`
  (ISO 14289-1, 7.9; #954), one element also where a page end splits the label; a header row that
  repeats holds one on each page. A link of yours to the same anchor directly before or after it,
  or with only white space between, is in the same `Link` and `Reference`. A link you write yourself
  gets no `Reference`, because the library cannot tell whether it cites a place: use
  `TextRun.PageReference`, `HeadingReference` or `CaptionReference` for a cross-reference. A label that
  lies wholly outside its table cell gets neither element.
  **Attention:** a PDF/UA-1 file with links changes. A link is one annotation per page, where it was one
  per styled piece of each line, and a link over more than one line has `/QuadPoints`. A reader that
  ignores `/QuadPoints` makes the whole rectangle around those lines clickable. A link that draws
  nothing with a width gets no annotation. In a table cell the annotation and the `Link` cover what is
  inside the cell, and a string cell that links, whose link was left out under the claim before, now
  has one, so such a document that strict mode refused for it now saves. The link of a string cell
  whose text and `LinkUri` are both blank (empty, or only white space and control characters) is still
  left out, and each line the cell draws inside itself, with a width, counts in `LinkNotWritten` (701). A cell whose text is empty,
  or only ordinary spaces, tabs and line breaks, draws no line and reports nothing, and neither does a
  cell of only spaces, no-break spaces aside, whose `LinkUri` is not blank. Under
  PDF/UA-1 only, a link of text or of a cell run that covers something on the page, and whose text and
  `LinkUri` are both blank, is refused with
  `InvalidOperationException` while it is drawn, and the document cannot be saved again: give it text
  or a `LinkUri` that is not blank, or remove it. Such a link that lies
  wholly outside the page is exempt (ISO 14289-1, 7.18.1), and one that only touches its edge counts as outside; it saves as
  an untagged annotation. A run of only spaces, no-break spaces aside, is no link and is not refused.
  A `Link` takes the `Language` of its element, or of its cell, except one that holds only a title
  label or a caption reference with its word (#957, #1056); veraPDF 7.2-24 asks for a language on a `Link` when the
  document sets no `Language`. The report of a missing language (604) counts a text that is only a page, heading or caption reference, unless it
  is a title label whose heading has a well-formed `Language` (#957), or prints the own `Label` of a
  caption with a `Language` (#1056).
  Running bands, the table of contents and the index are unchanged; the next entry says what happens to
  the links this one does not tag. Files under no claim and under PDF/A keep their bytes.
- **Under PDF/A-2, a save refuses a link whose flags the claim forbids (#613, item U6).**
  **Attention:** `Save`, `SaveAsync` and `PrepareForSigning` now throw `InvalidOperationException`,
  before anything is written, under PDF/A-2a, 2b or 2u, for a link from
  `PdfDocument.RegisterLinkAnnotation` whose `Flags` break ISO 19005-2, 6.3.2, where 2.3.4 wrote a file
  that did not comply. The clause requires `Print` set and `Hidden`, `Invisible`, `ToggleNoView` and
  `NoView` clear. Leave `Flags` at its default, or set `Conformance` to `None`. `Flags` is set when a
  link is created, so another value needs a new document. Without a PDF/A claim nothing changes, and
  PDF/UA-1 still exempts a hidden link.
- **Under PDF/UA-1, a save refuses a link annotation that no `Link` element references (#745).**
  **Attention:** `Save`, `SaveAsync` and `PrepareForSigning` now throw `InvalidOperationException`,
  before anything is written, for a link that does not meet ISO 14289-1, 7.18.5, where 2.3.4 wrote the
  file. This covers a link from `PdfDocument.RegisterLinkAnnotation` that no registered `Link` element
  references with `AddLinkReference`. A link with `Hidden` set, or
  whose rectangle misses the page, is exempt (7.18.1) and saves as before; a rectangle that only touches the page
  counts as missing it, which is the library's reading of the clause. The message
  names the page and the rectangle and says what to do. A link that has `Contents` can be referenced and
  the document saved again; `Contents` is set when a link is created, so a link without it needs a new
  document. A custom renderer's `DrawContext.AddUriLinkAnnotation` is not refused: under this claim
  it now adds a `Link` element at the root of the structure tree and writes the URI, cleaned, as the
  annotation's `/Contents`. That element comes before one the renderer registers afterwards. A blank
  URI leaves no description and is refused.
- **The words a reference shows are declared in their own language (#957; ISO 14289-1, 7.2).** In a
  tagged document the label of a `TextRun.HeadingReference` with the title is in the heading's
  `Language`, or in the document's when the heading has none, and the label of a
  `TextRun.CaptionReference` that prints the counter's word is in the document's (a caption's own
  word is in the caption's: #1056). Where the element
  that holds the label has another language, the label declares its own, on a `Span` sequence, or
  under PDF/UA-1 on a `Link` that holds only the label. A label of numbers alone declares nothing,
  and a value that is not a language tag by RFC 5646 is not declared. A word cut over lines that runs
  from the label into a link of your own with the same target gets no `ActualText` when their
  languages differ. **Attention:** a title label changes the file against 2.4.0-preview.1, which has
  no `CaptionReference`. No stable release has `HeadingReference` or `CaptionReference`. A file in which no heading and no element
  round such a reference has a `Language` keeps its bytes.
- **The release workflow checks the release notes before it pushes to NuGet (#1054).** A tag whose
  CHANGELOG section is missing, blank or over 125,000 characters now stops the job before anything
  is built or published, and the release no longer falls back to generated notes.
- **CI retries the veraPDF image pull.** The `build` job pulls the same `verapdf/cli` tag up to
  seven times, stops a try after 40 seconds, pauses 9 minutes 45 seconds in all, and logs one short
  line for each failed try. A single refusal from Docker Hub ended a job before any test ran.
- **CI's `build` job runs as two legs, `net10.0` and `net11.0` (#915).** Each leg runs on its own
  runner, builds the whole solution, tests its own framework and applies the oracle invocation
  floors and the coverage gate to that run. The clean-room check, the vulnerable-package scan and
  the package steps run in the `net10.0` leg. The floors and thresholds are unchanged. The coverage
  gate no longer merges the two frameworks' reports, so its 29,000-line minimum applies to each
  leg. Each leg's time limit is 45 minutes, in place of the 90 of #801 below. Two runs measured
  16m48s and 20m47s for `net10.0`, and 14m50s and 22m53s for `net11.0`.
- **CI's `build` job limit rises from 60 to 90 minutes (#801).** Twenty-three runs between
  2026-11-30 and 2026-12-02 measured the job at up to 60.3 minutes, the Test step at up to 49.7 and
  the poppler install at up to 13.2, and two of them were cancelled at 60 minutes after every test
  had passed. 90 is a stopgap: #801 is where the job's time is cut and the limit is set again.
- **CI installs poppler from pinned `.deb` files, runs veraPDF in one container, caps coverage hits
  and checks format in its own job (#801).** The poppler and font packages download from the dated
  snapshot by URL and are checked against pinned SHA-256 values, so no `apt-get update` runs. The
  veraPDF shim does `docker exec` into one long-lived container with a lighter JVM setting. The
  Test step passes `--coverlet-single-hit`. `dotnet format --verify-no-changes` is a separate
  `format` job. The 90-minute limit above is unchanged here.
- **`LinkUri` in the style of a table cell or running band now draws a link (#475).** A string cell
  given the style through `Cell.Style` or `TableElement.DefaultCellStyle` gets one `/Link`
  annotation per line it draws, over the width `TextStyle.MeasureString` gives the line and cut to
  the cell. A running band given the style gets one per page over the text it draws, none over a
  band of only white space. Both were dropped without a word before, so a document that sets the
  style on a cell or band changes: it gains these annotations and nothing else. A cell built from
  runs is still linked by its runs' styles only. In a tagged PDF/UA-1 document a string cell's link
  is tagged (see the #550 entry above). A style set on a band of a PDF/UA-1 document keeps its
  earlier output, no link, and the save now reports `LinkNotWritten` (701) once per band kind with
  the count of pages; strict mode refuses it. A context
  built with no page, and, without a PDF/UA-1 claim, a rectangle that would be written with a value
  that is not finite, write no cell or band link and report nothing; under the claim a string cell
  placed there throws `ArgumentException`. A paragraph link keeps throwing `ArgumentNullException`
  for a context with no page.

- **The exception for an image too tall for a page now ends with a reason (#471).** For a
  `LayoutImage` that the document lays out, with or without `FitToPage`, `Save` throws the same
  `InvalidOperationException` with the same first sentence, and appends the axis and both numbers.
  Code that matches the whole message must match its start instead. No document that saves changes.

- **A paragraph that runs over many pages no longer re-measures all its lines on every page.**
  `ParagraphRenderer.Layout` walked every line of the paragraph for its line height on each
  page. The height is now taken once, when the text is wrapped, and every page of the split
  reuses it. Output is unchanged: the same documents produce the same bytes. On a paragraph made of
  the word `W` repeated, one word per line and one line per page, on a 40 x 34.4 pt page in a
  Release build, 10,000 pages went from 607 ms to 209 ms and 50,000 pages from 11.4 s to 0.9 s.
  Those are single runs on a shared machine, and the figures move with its load. A heading
  and a list item that run over many pages gain the same way. Allocation measured the same.

- **`Save` and the signing path build the document catalog in one place (#606).** Both used to
  assemble it in separate blocks of `PdfDocument` that disagreed on key order and on where the
  output-intent objects are numbered. One private builder now writes the keys, and each path
  passes in the references it has already reserved, so no output changes: the 63 catalog golden
  cases of #626 pass with their expected values untouched. The builder is where the catalog
  parts that later issues add will go.

- **Every package now targets `net10.0` and `net11.0`, built with the .NET 11 SDK (`global.json`
  pins 11.0.100, latest patch).** The seven library nupkgs carry `lib/net10.0` and `lib/net11.0`;
  the `VellumPdf.Cli` tool package carries `tools/net10.0/any` and `tools/net11.0/any`. The public
  API files are shared by both frameworks and no source file branches on the target framework. The
  language version is now pinned to C# 14 rather than following the SDK. Both runtimes reach end of
  support on 2028-11-14, and VellumPdf keeps both targets until that date. `VellumPdf.Signing` takes
  `System.Security.Cryptography.Pkcs` 10.0.14 on `net10.0` and 11.0.0 on `net11.0`, so a `net10.0`
  consumer does not pick up the 11.0.0 package's `System.Formats.Asn1` 11 dependency. Contributors
  need the .NET 10 runtime installed beside the 11.0 SDK to run the `net10.0` test assemblies.
- **The native `vellum-preflight` binaries on the GitHub Release are published from `net10.0`.**
  Publishing a multi-targeted executable needs an explicit `-f`, and the LTS target is the one
  chosen.
- **CI gates run per target framework.** Each test project runs on both frameworks and writes its
  coverage report to `<project>/<tfm>_<arch>/` (`--results-directory-layout per-module`). The
  coverage gate requires exactly one report in each of the 14 expected directories, checks every
  report against the assemblies its project must instrument, applies the assembly-name,
  per-assembly-floor, valid-line and 84% threshold checks to each framework and the assembly-name,
  per-assembly-floor, valid-line, 84% threshold and total-line checks to the merge, and fails on a
  report anywhere else. The oracle invocation floors are checked per framework, and a framework
  whose runs logged nothing fails; the verapdf and qpdf floors are now 279 and 51, 90% of the
  counts the first Linux CI run measured. A new Pack-time check fails the build if the `net10.0`
  package group of `VellumPdf.Signing` names a Pkcs version outside 10.x. The job timeout stayed at
  60 minutes then: the first CI run on both frameworks took 29 minutes, 23 of them in the Test step.
  The per-package README is now attached
  with remove-then-include, because an update matches nothing in the outer build that packs a
  multi-targeted project.

- **CI's oracles move to veraPDF 1.30.4 and qpdf 12.4.2.** `VERAPDF_TAG` was v1.30.2 and
  `QPDF_VERSION` was 12.4.1 (#230); the qpdf checksum moves with it. The veraPDF release notes
  for 1.30.3 and 1.30.4 list changes that can move a verdict on the PDF/A-2a, 2b, 2u and PDF/UA-1
  flavours this suite runs: a fix to AES-256 revision 6 password hashing that could reject valid
  passwords, the PDF 1.7 table-header-scope algorithm restored for PDF/UA-1, PDF/UA-1 rule 7.18.1-3
  now limited to Widget annotations tied to form fields, and a fix to the missing-parent-element
  rule. The qpdf 12.4.2 notes say linearized output may differ for some rare files. A local Release
  run on Windows, using the Windows builds of veraPDF 1.30.4 and qpdf 12.4.2 with
  `REQUIRE_ORACLES=1`, had no failures: Conformance 1325 of 1325, Kernel 1525 of 1525, Layout 412
  of 412, Barcodes 1051 of 1051, Cli 908 of 908, TestSupport 17 of 17, and Reader 1857 passed
  with 12 skipped, the same count as under veraPDF 1.30.2 and qpdf 12.4.1. The R6 fix means the
  comments and `Assets/README.md` that describe veraPDF refusing about one in ten freshly built R6
  files now attribute that to 1.30.2. Statements elsewhere that a behaviour was measured on
  veraPDF 1.30.2 or qpdf 12.4.1 are left as written, since they record what was measured then,
  except two that were re-measured on 1.30.4 and came out the same: the language-tag table in
  `docs/conformance-divergences.md` and the profile clause counts in `eng/clause-coverage.py`.

- **The roadmap table is generated from a snapshot of the GitHub milestones (#369).** The block was
  copied by hand into the root README and the eight package READMEs, and had drifted twice.
  `eng/generate-roadmap.py` now renders it between `roadmap:begin` and `roadmap:end` markers in all
  nine files from `eng/roadmap/milestones.json`, using each milestone's description as the row text.
  `--check` compares the files with the snapshot offline, requires exactly one marker pair per
  file, and runs in the new `docs-roadmap.yml` workflow on pull requests. `--refresh` pulls titles,
  descriptions and the latest release tag from GitHub and regenerates; it exits 1 if an open
  milestone is missing from the snapshot, which needs a track added by hand. `--drift` reports a
  snapshot that no longer matches the live milestones, weekly and on demand, never on a pull
  request. The table follows the 2026-11-19 renumbering: v2.4 is hardening and navigable
  documents, v2.5 is accessible documents, extraction and Reader graduation, and the former v2.5
  to v2.13 are v2.6 to v2.14. The separate Layout track is gone: the open work of the Layout A to G
  milestones moved to the version milestones, so the table is one 2.x line, now through v2.15
  (Layout composition), followed by the editing milestones.
- **The package READMEs link to the docs by absolute URL.** The roadmap block's links to
  `docs/pdf20-conformance.md`, the Reader guide and the Layout guide were `../../docs/...`, which
  rendered with an empty href on the nuget.org page for Reader 2.3.3 (observed in review); they now
  point at `https://github.com/Tim81/VellumPDF/blob/main/docs/`. This fixes those three links on
  the package pages. Other links in the package READMEs are
  unchanged.
- **Milestone references corrected after the renumbering.** Swept: `v2.N` and bare `2.N` mentions
  and `Layout [A-I]` mentions in `*.md` outside `CHANGELOG.md`, `docs/iso` and
  `docs/pdf20-conformance.md`, and in `src/**/*.cs`; each hit was read for whether it names a
  milestone, a release or neither. Changed: `docs/architecture.md`, `docs/layout-guide.md`,
  `docs/reader-guide.md`, the Layout and Reader READMEs (capability tables: PDF/A-1 and PDF/A-4
  are v2.6, the ISO/TS extensions v2.7, Reader graduation v2.5, signature verification v2.14,
  widow and orphan control v2.4, table header semantics v2.5),
  and comments in `PdfReadPage.cs`, `PdfReaderDiagnostic.cs` and `PdfImageColorSpace.cs`. The
  Reader README and `docs/architecture.md` now say that image extraction and text extraction from
  simple fonts shipped in 2.3.2.
  Released CHANGELOG sections are unchanged.

- **Layout places every element through one loop, and a renderer can report where it landed
  (#288).** The page-counting pass and the drawing pass used to be two copies of the same branching
  (`CountPlaceRenderer` and `PlaceRenderer`). One routine now runs both, so the too-tall refusal,
  the 50,000-continuation cap and every later placement rule exist once. This is an internal
  change with no output change: the normalised bytes, the order and areas of every `Layout` call,
  the exception types and messages, and the pages a caller-owned `PdfDocument` holds after a
  caught `Render` exception are pinned by tests recorded on the commit before the change, and a
  document without a running band still runs one pass. A running band still adds one counting
  pass. New internals: `IPlacementSource`, which an internal renderer implements explicitly to
  report a target and the box it was placed in (only headings report so far, and a heading split
  across pages reports from the piece that holds its first line); `PaginationPlan`, built from
  those reports; and `IPlanDependent`, a renderer whose text depends on the plan, resolved over
  at most five counting runs before the drawing pass. No public renderer is such a dependent yet,
  so no existing document reaches the five-run limit or the check that the drawing pass paginates
  as the counting runs did. Removed with no effect on output: `DocumentRenderer.PendingBookmarks`
  and the internal `BookmarkEntry`, which nothing wrote or read.

### Fixed

- **`RegisterLinkAnnotation` refuses a null annotation on a page of the document (#613, item 33).** It
  was stored, and the save then threw `NullReferenceException` after it had marked the document
  written. The call now throws `ArgumentNullException` and stores nothing, so the document can still be
  saved.

- **A refusal for a character that no font of a fallback chain covers, raised while a page-label
  range's header or footer is drawn, names that range (#613).** It said "Header band" or "Footer
  band", also in a document with no band of its own. A band that two ranges hold is named after the
  first.

- **A structure element under two parents is refused with a message that says so (#613, items 11 and 24).** A tagged
  document whose tree holds one `PdfStructElem` under two parents, or twice under one, failed with `Object N was
  reserved but never assigned a value`, or with a message about a duplicate MCID. `Save`, `SaveAsync` and
  `PrepareForSigning` now throw `InvalidOperationException` before anything is written, naming the element's type
  and its `AltText` where set (ISO 32000-2, 14.7.2, Table 355; ISO 32000-1, 14.7.2, Table 323, `/P`), and the
  document is unchanged. A tree that also holds a null child or a cycle, with no marked content or reference on or below
  the shared element, keeps the exception and message of that fault, now also raised before anything is written, so the
  document stays usable. So does a tree with a cycle and no element under two parents. No document that saved before is refused, and no bytes change.

- **A little-endian 16-bit TIFF with Predictor 2 decodes to its sample values (#613, item 14).**
  The running sum was taken with the two bytes of each sample in the wrong order, so a carry from
  the low byte into the high byte was lost, and one out of the high byte was added to the low byte,
  without an error. Only these files can get other image bytes; `MM` files, 8-bit images and images
  without the predictor keep theirs.

- **A long text is no longer refused at the continuation limit for where its words split (#687).** #562 and
  #590 changed where a word ends, so a paragraph, heading or list near the limit of 50,000 page
  continuations could take more pages than the limit where it took fewer on 2.3.3. Such an element
  that you add to the document is now placed with words split as 2.3.3 split them. Any other
  element keeps this version's split: the second layout is made only for a text of more than 50,000
  lines that is refused with the first.
  - Saved again: what 2.3.3 saved and this version refused at the limit because of how the long
    text itself splits. A text that starts lower behind a table is not covered; see Changed.
  - Saved now that 2.3.x refused: a text that fits within the limit with this version's split, and a text with members 2.3.3 did not have that fits with 2.3.3's split.
  - Still refused: a text that neither split fits, and a long paragraph or list that a renderer of
    yours lays out, that starts at a line or item other than 0, or that is a piece a `Layout`
    returned, where only 2.3.3's split fits.
    The message is unchanged.

- **`PdfPreflight` reads the language of an element through a nested marked-content sequence.** A
  sequence with no MCID of its own, such as a `Span` with `/ActualText` inside a paragraph, is part
  of the element of the sequence round it. Where only that structure element states the language, a
  `PdfUA1` check reported 7.2-30, 7.2-31, 7.2-32 or 7.2-34 for it (ISO 14289-1, 7.2; ISO
  32000-1, 14.9.2.3). A file from any producer no longer gets these findings for such a sequence,
  and `IsCompliant` can turn from `false` to `true` (#602).

- **A table that a page end splits is one `Table` in a tagged file (#285).** It was one `Table` for each
  page. A row cut between its lines is one `TR`, with one `TH` or `TD` for each cell and one `P` that
  has content on every page. A repeated header row is still a `TR` of its own on each page (#582).
  A `Table` over several pages has no `/BBox`, which ISO 32000-1, Table 344 gives to an element on
  a single page (#587).
  - **Output change** for tagged files in which a table splits. A row that draws a cell of its own
    gets an empty `TD`, one for each stretch of columns that no cell and no span covers, so that rows of different
    widths on different pages do not make the one table irregular under PDF/UA-1.
  - `IrregularTable` (303) reports such a table once, not once for each page, and no longer reports
    rows that the empty cells fill. A page end inside a header cell's `RowSpan` is still reported,
    with a message of its own: the cells there are still drawn under the wrong column (#877). The
    structure tree keeps them in the column their author gave them, with an empty `TD` in the column
    the header cell holds, when every cell of the rows the span reaches, and of the rows a data
    cell's `RowSpan` joins to them, fits the columns free there.
- **A paragraph, heading, preformatted block or list that splits over pages is one structure element
  (#285).** A tagged file held one `P`, `Hn` or `L` for each page it was on, so a reader of the
  structure saw several paragraphs or lists where there is one. A split list is one `L`, and an item
  that the page end cuts is one `LI` with one `LBody` and one `P`. The element now holds the marked
  content of every page the text is on, and stands where its first part was drawn. A paragraph of a
  note block that splits is one `P` of the block's `Div`. A tagged file in which one of these splits
  has a different structure tree, and so different bytes. Its pages are drawn as before. An
  untagged file, and a tagged file in which none splits, is unchanged.

- **Under a PDF/A or PDF/UA-1 claim, check boxes, radio buttons and empty fields meet the font
  rules (#671).** The check mark and the radio dot are drawn as paths, so the form holds no
  ZapfDingbats and `/DR` has no `ZaDb` entry. A radio group has no `/DA`, as a check box has none:
  the string is for variable text and has to select a font (ISO 32000-1, 12.7.3.3). A text field
  with an empty value, a choice field with no options or whose shown option is the empty string,
  and a push button with an empty caption get an appearance with no font operator.
  - **Deliberate output change:** every file under a claim that has a text field, check box, radio
    group, choice field or push button. The ZapfDingbats object is gone, so the objects written
    after it have other numbers. A file without a claim is written as before.

- **Under a PDF/A or PDF/UA-1 claim, a form field that shows text is refused without a form font
  (#671).** Its appearance used Helvetica, which is not embedded (ISO 19005-2, 6.2.11.4.1; ISO
  14289-1, 7.21.4.1), and the save wrote the file under the claim. `Save`, `SaveAsync`,
  `PrepareForSigning` and `Sign` now throw `InvalidOperationException` before anything is written,
  and the message says what to do: call `PdfDocument.SetFormFont`, or remove the claim. A space is
  shown text. A check box, a radio group, an empty text field, a choice field with no options or
  whose shown option is the empty string and a push button with an empty caption save as before,
  as does a field on a page of another document.

- **A strict refusal names its reason when warnings filled the diagnostic channel.** With 1,000
  warnings stored, a later error was counted and dropped, and `StrictDiagnostics` refused the save
  saying only how many error reports were dropped. The message now gives the first of them as it
  gives a stored item: code, clause where there is one, element, page and text. `Diagnostics` still
  stores at most 1,000 items and does not list it.

- **A strict refusal says when the document cannot be saved again.** For an error found once the
  layout had started, the message now ends by saying so and telling the caller to correct the cause
  in a new `Document`, or to leave the switch off, which accepts the defect. A refusal made before the
  layout (an unknown band token or, under a claim, a missing title, a missing language, a `Language`
  that is not a language tag, or a heading level out of order) leaves the document saveable, and its
  message is unchanged.

- **Preflight reads the header cells of a table once (#879).** Under PDF/UA-1 the `7.5` rule walked
  the whole `Table` again for every `TD` in it, so the time grew with the square of the number of
  cells. The findings are the same.
- **A refused radio group no longer reserves its name (#830).** `AddRadioButtonGroup` reserved the
  field name before it checked the export values, so after it refused an `Off` or repeated value, a
  corrected call with the same name was refused too. The checks now run first. The exceptions are
  the same ones.
- **A null form input is refused at the call (#669).** A null `value` of `AddTextField`, a null
  option of `AddChoiceField`, and a radio button with a null `Page`, `Rect` or `ExportValue` were
  accepted, and the save then threw and left the document unusable. The call now throws
  `ArgumentNullException` (`ParamName` `value` or `options`). The document stays usable.
  **Attention:** an option list that holds a null at the call is refused even if the caller replaced
  the null before saving, which used to save. The same holds for the options of a radio group, a
  `default` `RadioOption` included. `Off` and a repeated export value are reported first, and two
  null export values count as repeated (`ArgumentException`).
- **A field name with a period is refused (#772).** `AddTextField`, `AddCheckBox`, `AddChoiceField`,
  `AddRadioButtonGroup` and `AddPushButton` wrote `a.b` to `/T`, though ISO 32000-2, 12.7.4.2 says a
  partial name shall not contain a period, and a reader takes `a.b` for the child `b` of a field `a`
  that does not exist. Each now throws `ArgumentException` (`ParamName` `name`) at the call. A name
  without a period writes the same bytes.
- **A choice field's value is one of its options (#775).** `AddChoiceField` wrote a `selected`
  that is not one of `options` to `/V`, and `/V ()` when there were no options, though ISO 32000-2, 12.7.5.4 makes `/V` the
  item as the `/Opt` array gives it, with null as the default. A `selected` that is not one of
  `options` now throws `ArgumentException` (`ParamName` `selected`) at the call. A field with no
  options and no selection writes no `/V`. A `selected` that is an option, or null with options,
  writes the same bytes.
- **A text field whose value has a line break is multi-line (#774).** `AddTextField` wrote U+000A,
  U+000B, U+000C, U+000D or U+0085 to `/V` of a field with the Multiline flag clear, though ISO
  32000-2, Table 231 restricts the text of such a field to a single line. The save now sets
  `/Ff` bit 13 for that field. No input is newly refused, `/V` is unchanged, and the
  `FormFieldOptions` passed in is not modified.
  **Attention:** such a field is now multi-line for editing. The appearance still draws one line
  (#715).
- **A control character in a value or caption is drawn as a space (#782).** The appearance of a
  text value, selected option or push button caption copied U+0000 to U+001F, U+007F and U+0080
  to U+009F as bytes, which WinAnsiEncoding draws as nothing or as another character (U+0080 as
  the euro sign, U+007F as a bullet). Each is now drawn as one space, so CRLF is two. This is a
  deliberate change to the appearance stream of a value or caption that holds one; `/V` and
  `/MK /CA` keep the characters. A euro sign passed as U+20AC draws as before.
- **A field rectangle given by its other two corners shows its appearance (#780).** The `Add*` form
  methods wrote a `BBox` of negative width or height for such a rectangle, and the value, caption
  or mark lay outside it. The appearance now takes the absolute width and height; `Rect` is written as given.
  - **Deliberate output change:** the appearances of a field whose rectangle has a corner pair
    swapped. This fix changes no byte for a rectangle given as lower left and upper right.
- **A field font size of zero or below shows the value (#781).** The appearance was drawn at the
  size as given, so the text did not show. A size written as 0 now draws at a size taken from the
  rectangle, and a negative size at its magnitude. The default appearance string (`DA`) keeps the
  size as given. A radio button already chose a size for a size at or below zero and still does.
  - **Deliberate output change:** the appearance of a text field, choice field, push button or check
    box with a non-zero area and a size written as 0 or below, and of a radio button with a positive
    size that is written as 0, with or without an area.
- **A push button under a PDF/A claim has an appearance subdictionary (#776).** ISO 19005-2, 6.3.3
  requires one for a widget whose field type is `Btn`. The button's one appearance is now the state
  `Off` of `/N`, and `/AS` names it.
  - **Deliberate output change:** push buttons under PDF/A-2b, 2u and 2a. Under no claim and under
    PDF/UA-1 they are written as before.

- **The running header and footer of a PDF/UA-1 file say which they are (#303).** Each artifact that
  Layout draws for a band is now `/Artifact <</Type /Pagination /Subtype /Header>> BDC`, or `/Footer`,
  where it was `/Artifact BMC` (ISO 14289-1, 7.8). That covers string and zoned bands, their rules and
  logos, and the bands of a page-label range.

  **Attention, output change:** a tagged PDF/UA-1 file that draws a band has other bytes than
  before, 39 more bytes of content for each of these artifacts. Files under another claim or none,
  and UA-1 files with no band, keep their content streams. The other artifacts Layout writes
  (leaders, table borders, note-block boxes and so on) stay bare, and a header that a custom
  renderer draws is not typed. No public member is added.
- **The `L` of an ordered list carries `ListNumbering` under PDF/UA-1 (#515).** ISO 14289-1, 7.6
  requires an explicit `ListNumbering` attribute on the `L` of an ordered list, and a save under
  `PdfConformance.PdfUA1` wrote none, so a reader took the list for unnumbered. The `L` of a
  `ListStyle.OrderedDecimal`, `OrderedAlpha` or `OrderedRoman` list now has
  `/A << /O /List /ListNumbering /Decimal >>` (`/LowerAlpha` and `/LowerRoman` for the other two),
  once on a list that splits over pages, which is one `L` (#285). `LowerAlpha` stands for the
  alphabet of the `/Lang` in effect (ISO 32000-1, 14.8.5.5), and `OrderedAlpha` always draws a to
  z. An unordered list, and a
  save under any other claim or none, writes the same bytes as before. In the PDF 1.7 files of
  PDF/A-2a, 2b and 2u the attribute is optional (ISO 32000-1, 14.8.5.5). A file with no claim is
  PDF 2.0, where ISO 32000-2, 14.8.5.5 takes an ordered list without it in a tagged file as
  unordered. Writing it in every tagged save is left to 3.0 (#836).
  New in Kernel: `PdfStructElem.ListNumbering` takes one of the nine names of Table 347 and refuses
  any other with `ArgumentException`, and refuses an element that is not an `L` with
  `InvalidOperationException`, both at the call.
- **A radio group's selected value names a button (#783).** `AddRadioButtonGroup` wrote a
  `selectedExportValue` that no button has as the parent's `/V` with every `/AS` `/Off`, though ISO
  32000-2, 12.7.5.2.4 says the value of `/V` shall also be the value of `/AS`. It now throws
  `ArgumentException` (`ParamName` `selectedExportValue`) at the call, `Off` included, except that a
  group with a button whose own export value is `Off` is refused with `ParamName` `options`, as before.
  An export value and null write the same bytes as before, apart from the flag in the next entry.
- **A radio group with no button on no longer sets NoToggleToOff (#773).** `AddRadioButtonGroup` with
  a null `selectedExportValue` set NoToggleToOff (bit 15) with every button off, though ISO
  32000-2, Table 229 says a set NoToggleToOff means exactly one button shall be on at all times. It now
  clears bit 15 for that group, so a reader may switch the selection off again; every other `/Ff` bit
  is unchanged, and `/V` and every `/AS` stay `/Off`. A group with a selection keeps its bytes.
- **The anchor of a table or list a renderer starts past its first row or item is placed (#825).**
  `new TableRenderer(table, 2)` and `new ListRenderer(list, 2)` draw from that row or item, but
  reported no destination for the element's `Anchor`, so the save refused it as never placed, and a
  `TextRun.PageReference`, `TextRun.CaptionReference` (to a caption placed after the rows) or link to it
  could not be saved. A renderer the document is given, and the pieces the document splits from
  it, now place the anchor: the first piece reports it at the first row or item it draws, and the
  overflow pieces after it report nothing. For a start past the first row or item, the document drops
  the report of a renderer it was not given, such as one inside a custom `IRenderer` of yours,
  wherever it stands among the document's own renderers of the element, so the destination and the
  printed page reference stay with the renderer the document was given, as before. A piece you split
  off such a renderer yourself and add is refused as never placed, as before. At start 0 nothing
  changed: a renderer inside one of yours still places the destination. Documents with an inner
  renderer started at 2, in the cases the tests cover (a table of 5 or 60 rows or a list of 5 or 80
  items, one table row or list item cut across pages, and the 60-row table or 80-item list standing
  before a placed renderer of the same element), save the bytes the commit before this fix wrote. A
  negative table start and a start past the last item are still refused. The
  refusal for an anchor no drawn piece holds no longer says the layout does not draw the element.
  `TableRenderer`, `ListRenderer`, `TableElement.Anchor` and `ListElement.Anchor` now say which row
  or item the anchor names.

- **A span over a whole row no longer claims that row in the structure tree (#489).** A row that
  draws no cell has no `TR`, but `/RowSpan` counted it, and veraPDF could fail the PDF/UA-1 column
  check on such a table. `/RowSpan` is now the number of `TR` elements the cell covers, and is left
  out when that is one (ISO 32000-1 and ISO 32000-2, 14.8.5.7).
  **Deliberate output change:** in every tagged document, with or without a claim, a table with such
  a span writes a smaller `/RowSpan` or none. veraPDF's PDF/A-2a profile passed the shapes tested
  before this change and passes them after it.
  The painted page is the same: the cell keeps its height, and a reader of the structure is told it
  covers fewer rows.

- **A figure and a table in a tagged file carry their bounding box (#587).** ISO 32000-1, Table 344,
  requires `BBox` for a figure or table that appears in its entirety on one page, and Layout wrote none.
  **Deliberate output change:** in a tagged file, with or without a claim, the `Figure` element of a
  `LayoutImage`, a `PieChart` and a barcode now has a `/A` entry with a Layout `/BBox`. A barcode's box
  takes in its printed text, down to the foot of the font's bounding box. A stroked pie's box takes
  in the stroke and the miter tips of its narrow wedges. A figure drawn
  under a transform from your own `PdfCanvas.Concat` call gets none, and so does a table. A `Table`
  element that lies on one page takes the box of its cells and of its caption, without borders and
  backgrounds, and one that continues on another page carries none (#285). The box grows where a cell line's advance width, or the height of the font bounding
  box of a cell or caption line, reaches past them, fallback fonts included. Ink leaning past an
  advance width, the width of Symbol or ZapfDingbats text (measured as 0, #470) and the width of a
  caption line are not counted. The new
  `PdfStructElem.BoundingBox` sets the box on an element of your own; its setter refuses a number that
  is not finite and a box with its edges the wrong way round with `ArgumentException`.

- **Two different fonts no longer share a subset tag in a file written as PDF 1.7 (#754).**
  ISO 32000-1, 9.6.4, says different subsets in one file have different tags, but the tag was a hash of
  the glyph ids alone, so Liberation Sans, Sans Bold, Serif and Mono Bold drawing "Hello" under a
  PDF/A-2 claim shared one. Under any `Conformance` claim, which writes `%PDF-1.7`, the first embedded
  font keeps its tag and a later font whose tag is already in the file gets one derived from the
  same glyph ids, the SHA-256 of its font program and a counter, until the tag is new. `Save`,
  `SaveAsync`, a linearized save and `PrepareForSigning` choose the same tags. A CFF program's own
  font name takes the same tag as `/BaseFont`; the name after the plus sign is whatever each already
  had. The tag stays six capitals and is the same on every save. A file with no claim is written
  as `%PDF-2.0`, where ISO 32000-2, 9.9.2, asks for different tags only for subsets of the same
  font, and keeps its bytes: Liberation Sans with Sans Bold, and all four faces, hash the same as
  before this change, and so does a PDF/A-2b file with one font. A file under any claim (PDF/A-2 or PDF/UA-1)
  with two or more fonts that shared a tag changes: the later fonts' tags and the bytes that carry
  them.

- **A font is now marked Symbolic when a character asked for reaches a glyph outside the Adobe
  standard Latin set (#753).**
  ISO 32000-1 and ISO 32000-2, 9.8.2, require the Symbolic flag and a clear Nonsymbolic flag when a
  font holds any glyph outside the set (clause D.2 of ISO 32000-1, Table D.2 of ISO 32000-2), but
  `BuildFontDescriptor` wrote `/Flags 32` for every embedded font. The test is on glyphs: a glyph
  is in the set when a character of the set maps to the same glyph id in the font's cmap, so Source
  Sans 3 drawing U+03BC with the glyph of U+00B5, or U+2010 with that of U+002D, stays at 32. A
  subset that shows a character whose glyph no character of the set reaches (Greek omega in DejaVu, a
  snowman, an emoji, Latin Extended-B) now writes bit 3 and clears bit 6, so `/Flags` is 4 plus the
  FixedPitch and Italic bits. For example, an unordered list with a second level in
  DejaVu Sans now writes `/Flags 4`, with or without a claim, because its bullet U+25E6 is outside
  the set. A character counts once `GetGlyphId` or a measurement that registers
  has asked for it, drawn or not. A character the font lacks (glyph 0) does not count, nor do the
  components a composite glyph pulls in, nor the glyphs of a CFF subset that no character asked
  for, which it blanks. In a program embedded whole (a CID-keyed CFF, one that does not parse, or a font that forbids subsetting)
  the glyphs its cmap reaches count, and a glyph no cmap entry reaches does not. The set is the 229
  characters, which is not WinAnsiEncoding, plus U+00A0 and U+00AD, which this library counts as
  members: ISO 32000-2, D.2, notes 6 and 5, say Windows Code Page 1252 associates codes 240 and 255
  (octal), the duplicate codes of the space and the hyphen, with the no-break space and the soft
  hyphen. A subset of set glyphs only keeps its bytes:
  Latin-only DejaVu and Source Sans 3 fixtures under all five claims, and the soft hyphen and the
  narrow no-break space stand-in, hash the same as before this change. veraPDF 1.30.4 accepts the changed
  fixtures under 2b, 2u, 2a and UA-1.
- **A font that forbids subsetting is embedded whole (#267).** When bit 0x0100 of a font's OS/2
  `fsType` is set, in a table of version 2 or later, the file now holds every glyph and the font's
  name has no subset tag. Such a font makes a larger file: a page showing "Hello" in DejaVu Sans with
  the bit set grew from 74,881 to 387,099 bytes. Its `/Flags` is judged on every glyph its cmap
  reaches, as for any font embedded whole (#753).
- **A restricted or bitmap-only font is reported under a PDF/A or PDF/UA claim (#267).**
  `LayoutDiagnosticCode.FontEmbeddingRestricted` (606) is an error for a font a page uses whose OS/2
  `fsType` states Restricted License embedding (bits 0 to 3 equal to 2) or bitmap-only embedding (bit
  0x0200, version 2 or later). The font is still embedded, and `StrictDiagnostics` refuses the save.
  The new `EmbeddedFontHandle.EmbeddingRestrictions` gives the same facts, to Kernel callers too. A
  later major version refuses such a font under a claim.

- **A name the library cannot write as a valid PDF name is refused (#740).** A name that holds the
  null character is refused under every claim (ISO 32000-2, 7.3.5): at the call for a resource name
  (`RegisterImageXObject`, `RegisterIccBasedColorSpace`, the `PdfCanvas` members that take one, and
  the `PdfFontResource` constructor), a marked-content tag, a `TableHeaderScope` and the
  PostScript name of a font handed to `UseTrueTypeFont`. Under `PdfA2b`, `PdfA2u` and `PdfA2a` the
  save also refuses an image or colour-space resource name, a marked-content tag and a
  `TableHeaderScope` longer than 127 bytes (ISO 19005-2, 6.1.13), and an embedded font name that is,
  with the subset tag the file carries, longer than 127 bytes, holds a character above U+00FF, or is
  written as bytes that are not valid UTF-8 (6.1.8; ISO 32000-1, 9.6.3). A font name whose
  UTF-8 text holds a character from U+0080 to U+00FF (lead byte C2 or C3) is not refused, though
  veraPDF 1.30.4 fails 6.1.8-1 on it. A name
  written as the same bytes as another name in one dictionary is refused at the second use under
  every claim (ISO 32000-2, 7.3.7): the image and colour-space names of a page, and the
  `PdfFontResource` names one `PdfCanvas` is given. A character above U+00FF is written as the
  closest Latin-1 byte or `?`, so two such names can be one key. With no claim every other name
  keeps its bytes; the member documentation says so and names 3.0. Radio export values have their
  own entry below.

- **A radio export value that cannot be a name is kept in `/Opt` (#740).** `AddRadioButtonGroup`
  wrote each export value as the name of a button's on state. A character above U+00FF became
  another byte or `?`, so two buttons could share one name; U+0000 gave a file `qpdf --check`
  rejects; and under a PDF/A claim a value over 127 bytes failed ISO 19005-2, 6.1.13. A group that holds U+0000 or a
  character above U+00FF, or under PDF/A-2b, 2u or 2a a value over 127 bytes, now lists its export
  values in the field's `/Opt` array and names each on state by the button's position from 0
  (ISO 32000-2, Table 230). Other groups keep their bytes. **Attention:** the whole group is
  renumbered, `/V` included. With `"A"` and `"\u6F22"` and `A` selected, `/V /A` becomes `/V /0`.
  A program that reads `/V` without `/Opt` now gets the position, and `/Opt` holds the export
  values (ISO 32000-2, 12.7.5.2.3). If
  the selected value has left the list by the save, such a group is written with no button on.

- **A PDF/A-2 save keeps every string within 32,767 bytes and refuses more than 8,388,607 indirect
  objects (#666).** ISO 19005-2, 6.1.13 sets both limits, and until now a claimed file could break
  them. Under `PdfA2b`, `PdfA2u` and `PdfA2a`:
  - A string that a `PdfCanvas` or Layout shows over the limit is written as several `Tj` operators,
    which draw the same. Content bytes set directly on a page are not read or divided.
  - A document information entry, outline title or `AltText` of Latin text that is over the limit
    only as UTF-16 is written one byte a character.
  - The save throws `InvalidOperationException` before it writes anything for any other document
    information entry, language, output intent string, outline title, link URI (as
    percent-encoded), form field name, value, choice, caption or export value, structure element
    `AltText` or `Language`, or signature name, reason, location or contact over the limit.
  - More than 8,388,607 indirect objects are refused too, by the save and `PrepareForSigning`;
    objects that the signing package adds afterwards are not counted. The document cannot be saved
    again after this refusal.

  Layout finds a string over the limit after it has laid out the pages, so that `Document` cannot be
  saved again. Files without a claim, PDF/UA-1 files and claimed files within the limits keep their
  bytes. **Deliberate change: files that 2.3 wrote are refused under a PDF/A claim.** A save that
  fails while it builds the objects, with or without a claim, now leaves the stream empty, where it
  held the file header.

- **A PDF/A-2 save refuses a real, a page size, a `q` nesting depth or a resource name over a limit
  (#666).** ISO 19005-2, 6.1.13 limits them, and a file over a limit does not comply with its claim.
  Under `PdfA2b`, `PdfA2u` and `PdfA2a` the save now throws `InvalidOperationException`, before it
  writes anything, for:
  - a number of magnitude above 3.403 × 10^38 that a `PdfCanvas` writes (operands, gradients,
    opacity) or that a page, link, outline entry, form field or `PdfStructElem.BoundingBox` holds;
  - a page width or height under 3 or over 14,400 units (`PdfDocument.AddPage`, `Document.PageSize`);
  - `q` nested more than 28 deep on a canvas;
  - a resource name over 127 bytes that a canvas writes in content, or a font name given to
    `SetFont`, which stays on the page when the page is drawn again.

  Numbers are judged as written. The message names the input, the value, the limit, the claim and
  what to do. Layout checks `PageSize` before it lays out, so that `Document` can be corrected and
  saved. With no claim and under PDF/UA-1 nothing changes. Content bytes set directly on a page are
  not read. The save's earlier refusals
  of a long name, a long property-list string and an artifact's `BBox` now name the claim and what to
  do, and the page where the value is on one. Their exception types and `ParamName` are unchanged.
  **Deliberate change: files that 2.3 wrote are refused under a PDF/A claim.**

- **An outline entry for a page the document does not hold is refused (#737).** An entry whose
  `DestPage` came from another document, or from `new PdfPage`, saved without error and was written as
  `/Dest [ null /XYZ 0 0 null ]`, though ISO 32000-1 and -2, 12.3.2.2, make the first element an
  indirect reference to a page object. `AddOutlineEntry` now throws `ArgumentException` (`ParamName`
  `entry`) and adds nothing, so the document saves as if the call had never been made. A null `DestPage`
  is not refused there, and the save still throws `ArgumentNullException`. `DrawContext.AddOutlineEntry`
  on a context built with a page of another document throws the same exception; it used to save the
  `/Dest [null` entry.

- **Refused navigation and structure calls say why (#737, #740, #604, #569).** The messages for an
  outline entry's page, for `AddNamedDestination`, `AddMarkedContent`, `AddLinkReference`,
  `AddFormFieldReference` and `ListNumbering`, for a field reference that names no widget, for a name
  with the null character and for two names that are one dictionary key now give the reason and what
  to pass instead, and cut long names after 40 characters. Exception types and the call that throws
  are unchanged.

- **A form field or structure element on another document's page no longer damages that document
  (#851).** A field added with a page of another document put its widget's object number into that
  page's `/Annots` when the field's document was saved, so a later save of the other document
  referred to an object it did not hold, or to an unrelated one. A tagged document also wrote its own
  parent-tree key to the page's `/StructParents` for a structure element on it. Neither document's save now writes to
  the other's page. The field is still accepted and is on no page of its own document. A structure
  element with an `Mcid` of 0 or more on a page the document does not hold was written without
  `/Pg`; `Save`, `SaveAsync` and `PrepareForSigning` of a tagged document now throw
  `InvalidOperationException` before writing. The message names the element, says whether its page
  belongs to another document or to none, why that is refused and what to change. That includes
  content a built-in renderer draws through a `DrawContext` built on such a page, for instance to
  measure it: pass a scratch document as the context's `document`. An element without
  an `Mcid` on such a page no longer gets a parent-tree key.

- **A PDF/A-2a or PDF/UA-1 save reports a `Language` that is not a language tag (#749).** ISO
  32000-1, 14.9.2.2 allows the empty string or a Language-Tag "as defined in RFC 3066", and the
  PDF 1.7 file of either claim rests on it. A value of `Document.Language`, `Paragraph.Language`,
  `Heading.Language`, `ListItem.Language` or `Cell.Language` that is not one, such as `not a tag`,
  `en_US` or `en-`, is listed in `Document.Diagnostics` as the new
  `LayoutDiagnosticCode.LanguageNotATag` (605), an error that names the value (cut after 40
  characters), the element and the clause, and `StrictDiagnostics` refuses the save before any
  layout. One item stands for one element and one value, and its `Count` is the number of places in
  the element that hold the value. The check is the grammar of RFC 3066, section 2.1 and nothing else: a first subtag of 1 to
  8 ASCII letters, then subtags of 1 to 8 ASCII letters or digits after a hyphen, in either case,
  with no registry lookup. It runs only under a claim: a save without one is PDF 2.0, where ISO
  32000-2, 14.9.2.2 names BCP 47, and nothing is checked. A paragraph of an artifact `AnchoredBlock`,
  and an item below the second list level while `DrawNestedListLevels` is off, write no `/Lang` and
  are not reported. The report runs before layout, which is where a list falls back to two levels,
  so with `DrawNestedListLevels` on it reads every level: a value below the second level of a list
  the layout then draws as two levels is reported, and strict mode refuses it, though no `/Lang`
  holds it. The value is read after trimming, and a value that
  trims to nothing writes no `/Lang` and is not reported. Without strict mode the file is
  byte-identical to what the same document saved before this change for six documents, pinned by
  SHA-256. Documents with a list item that is its own child, two items that are each other's child,
  a chain of 100,000 items and 40 levels of shared children, saved under both claims with nested
  levels off and on, save what they saved before (or throw the same refusal), pinned the same way:
  the report reads item languages with its own stack and expands each item once. A grid of valid
  and malformed values runs under both claims. The Kernel's
  `PdfDocument.Language` says the same and that 3.0 refuses it.

- **A PDF/UA-1 save reports a missing title and a missing language (#748).** A document that claims
  PDF/UA-1 with `Info.Title` null or empty has no `dc:title` (ISO 14289-1, 7.1), and one with no
  catalog `/Lang` (`Language` null, empty or white space) leaves text without a declared language,
  which 7.2 asks for. The save lists each as an error,
  `LayoutDiagnosticCode.MissingDocumentTitle` (603) and `MissingDocumentLanguage` (604), with the
  clause in the message, and `StrictDiagnostics` refuses the save before any layout. A title of only
  white space is written to `dc:title` as given, so it is not reported as missing. Clause 7.2 reads
  "Natural language shall be declared as discussed in ISO 32000-1:2008, 14.9.2 and/or as described
  in ISO 32000-1:2008, 7.9.2", so the language is reported when no catalog `/Lang` is written and
  the save writes text with no language declared on itself or on an enclosing element. That is text
  by what the save writes: a paragraph, heading, list item or cell with no `Language`, a list marker
  written as characters (a path marker of the shape styles, and `UnorderedNone`, write none, #302),
  the outline entry of every heading, the text of a running
  band, a preformatted block, a caption, the alternate text of an image or a chart, and a written
  title or subject, whose `x-default` entries name no language. A document with a title and no
  `/Lang` is reported even when every paragraph declares one. veraPDF refuses these files by its
  rule 7.2-34 (content), 7.2-2 (bookmarks), 7.2-22 (a Figure's alternate text) or 7.2-33 (title and subject). Without strict mode the
  file is byte-identical to what the same document saved before this change for seven documents,
  pinned by SHA-256. The Kernel's `PdfDocument.Conformance` says the same in its new "Do not"
  paragraph, and that 3.0 refuses it.

- **A PDF/UA-1 save reports a heading level that breaks ISO 14289-1, 7.4.2 (#767).** A first heading
  whose tag is not H1, or a heading whose tag is more than one level below the previous heading's
  tag (every level from 5 up, and every negative level, is H6), is listed in `Document.Diagnostics`
  as the new `LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa` (702), an error that names the
  heading's text (cut after 40 characters), its level and the tag, and `StrictDiagnostics` refuses
  the save before any layout. Without strict mode the file is byte-identical to what the same
  document saved before this change for five level sequences, pinned by SHA-256. Only a `Heading`
  added with `Document.Add` is read, in the order added: no other element holds one. With
  `HeadingNumbering` set, the walk that already refused these two defects still throws first, so
  nothing is reported twice. PDF/A-2a and an unclaimed document report nothing.

- **A signed PDF/A-2 file no longer carries a signature `/Contents` over 32767 bytes (#795).**
  ISO 19005-2, 6.1.13 allows no string longer than 32767 bytes and names no exemption for a
  signature `/Contents`, but a timestamped signature (B-T, B-LT, B-LTA) reserved 32768 bytes on the
  default size, and so did the B-LTA document timestamp, so a file that claimed 2a, 2b or 2u failed
  its own claim. Under a PDF/A-2 `Conformance` both reserves are now 32767. An explicit
  `EstimatedSignatureSizeBytes` above 32767 is refused with `ArgumentOutOfRangeException`
  (`ParamName` `options`) from `Sign` and `SignAsync`, before anything is written, and a signature
  that overflows a 32767-byte reserve says the reserve cannot be raised further. Without a PDF/A-2 claim the
  output is unchanged: B-B, B-T, B-LT and B-LTA over a fixed certificate and test TSA were
  byte-identical to the previous commit. `NumericLimitsRule` no longer exempts a signature
  `/Contents`, so `PdfPreflight` reports a 32768-byte one and passes a 32767-byte one.

- **Text strings and XMP text no longer reach the file in a form ISO 32000-2 or XML 1.0 forbids
  (#738, #670, #668, #778, #741).** `PdfLiteralString.FromUnicode`, which writes the document
  information, outline titles, page-label prefixes, `/Alt` and, until #844, every `/Lang`, wrote an unpaired surrogate
  as the bare code unit, so `Info.Title = "a" + U+D800 + "b"` gave the bytes `FE FF 00 61 D8 00 00
  62`, which a strict UTF-16BE decoder rejects. It now writes U+FFFD, as `FromTextString` does since
  #625. A text string holding a code that PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B,
  U+000C, U+000E to U+0017; ISO 32000-2, Table D.3) was written as that one byte; it now takes the
  UTF-16BE form, so every string written through `FromTextString` changes if it holds such a code,
  whichever entry it is for. The XMP packet now drops U+FFFE and U+FFFF, which the XML
  1.0 `Char` production excludes, from every Info string and from `Document.Language`; an
  `XmlReader` with character checking on rejected the old packet at the character. The form writer
  already called `FromTextString` on this base (#646), so #668 needed no code change; its
  byte-order-mark and control-code rows are in the new grid. Strings without those characters keep
  their bytes: 63 documents covering Info, `/Lang`, outlines, page labels, `/Alt`, form strings,
  signature strings and output intents hash the same as on 57ac17d5. A page-label prefix with an
  unpaired surrogate is still refused. Every other public member that reaches these writers now
  documents what is substituted or dropped and that 3.0 will refuse it.
- **JPEG and JPEG 2000 data that DCTDecode and JPXDecode cannot carry is refused, and a JP2 colour
  specification is no longer overridden by a device name (#763).** `JpegImageLoader` chose
  `/DeviceRGB` for every component count other than 1 and 4 and accepted every frame type and
  precision, and `JpxImageLoader` wrote a device name from the channel count whatever the `colr`
  box or the count said. ISO 32000-2, 7.4.8, gives DCTDecode data one, three or four components of
  a byte each, and 7.4.9 says a `ColorSpace` that is present replaces the colour specification in
  the JPEG 2000 data and that the ordinary colour channels shall match its components. `Load` now
  throws `InvalidDataException` for a JPEG frame with a component count other than 1, 3 or 4, a
  precision other than 8, or a frame type other than SOF0, SOF1 and SOF2, which also covers a
  JPEG strip of a TIFF. It throws for a bare JPEG 2000 codestream, or a JP2 file with no `jp2h`
  box, of a channel count other than 1, 3 or 4. For a JP2 file with a `jp2h` box it counts the
  colour channels as the `JpxImageLoader` documentation defines them (ISO/IEC 15444-1, I.5.3.6),
  and throws unless the device name it would write has exactly that many components. So two
  channels or three beside greyscale, one beside sRGB, and two or five with no `colr` box and no
  `cdef` box are refused, while a greyscale file whose `cdef` box marks one colour and one opacity
  channel is written as `/DeviceGray`, and so is an RGB file of five channels whose `cdef` box marks
  three colour channels. A file with a `pclr` box, or a JPX file (a brand, or a compatible brand, of `jpx ` or `jpxb`) with a
  `cmap` box and no `pclr` box, is not checked against its channel count, because those boxes change
  what the channels are; in a JP2 file a `cmap` box without `pclr` is not allowed and the file is
  judged by its channel count. Which `ColorSpace` name, if any, a JP2 or JPX image is written with
  is decided by the rule in the `JpxImageLoader` class summary, and where that rule gives no name
  the image is written with no `ColorSpace`, also when it was written with a device name before. A lone ICC
  profile whose header fails the version, device class or colour-space test of `IccProfileRule` keeps
  the device name where that name fits the colour channels; the class summary states the rule. The
  image is refused where the rule finds no colour space or name with as many components as the
  colour channels. ISO/IEC 15444-1:2024, Annex I, ties the channel count to the colours of the
  colour space only inside the `cdef` box.
  A JP2 file none of whose readable `colr` boxes is an allowed colour specification is refused,
  whatever its channels and `ColorSpace` are, with the boxes named in the message: 7.4.9 limits
  the data to the JPX baseline set of features other than enumerated colour space 19 (CIEJab) and
  ISO/IEC 15444-2:2004, M.9.2.4, asks of that set a colour specification from its list, so no
  `ColorSpace` makes such a file valid. A colour specification is allowed when it is an ICC profile
  (method 2 or 3), CMYK (12), or an enumerated space of that list other than CIEJab: sRGB (16),
  greyscale (17), CIELab (14), sYCC (18), e-sRGB (20), ROMM-RGB (21) and e-sYCC (24). The refused
  enumerated values are 0 to 11, 13, 15, 19, 22, 23 and every value above 24, reserved ones
  included, and the refused methods are any other than 1, 2 and 3, so a lone vendor box, two
  reserved values, and a vendor box beside CIEJab are refused. One allowed box is enough: a file
  with a vendor box beside an ICC profile, or two or more `colr` boxes of which one is allowed and
  none a device space, keeps the device name it had. A `colr` box whose contents are under 4 bytes
  counts toward the number of boxes and names no space, so beside one
  non-device box the device name stays; a method 1 box of 4 to 6 bytes does the same, and a
  file with only such boxes is not refused for them. A box of exactly 3 bytes with method 1, 2 or 3
  is an allowed colour specification, as at 2.3.3 (the class summary on `JpxImageLoader` states
  which fields of a short box are read). A JP2 file with no `colr` box is not refused for the absence. A Layout
  save under a PDF/A-2 claim reports as the new `LayoutDiagnosticCode.JpxImageNotAllowedByPdfA`
  (501), an error that `StrictDiagnostics` refuses, a JP2 file that ISO 19005-2, 6.2.8.3, does not
  allow: more than one colour specification and not exactly one with an APPROX of 1, a colour
  specification whose METH is not 1, 2 or 3, colour channels of different bit depth, or a number of
  colour channels other than 1, 3 or 4 for a file written with no `ColorSpace`. 7.4.9 requires none
  of those four. It does limit bits per sample to 1 through 38, so a JP2 file (or a bare codestream)
  is refused in every document when every reading of its channels that the name fits has a colour
  channel deeper than that (the `JpxImageLoader` documentation states the readings); a file with a
  palette is not read for it. A JP2 file whose `bpcc` box has a number of entries other than the
  channel count is refused too, longer or shorter and whatever depths the entries hold: ISO/IEC
  15444-1, I.5.3.2, gives one entry per channel, and 7.4.9 requires JPX file structures in a PDF
  file to conform to that specification. The depths are read from the `bpcc` box, else from the
  codestream where the loader takes the dimensions from it, else from the `ihdr` box, which gives
  none when its BPC is 255 and the file has no `bpcc` box. The report follows the clause, not
  veraPDF, which checks APPROX and METH only without a `ColorSpace` and also fails a sign-only
  difference and an opacity channel of another depth. It names the image by its size and the clause
  and quotes no alternative text; without a claim nothing changes.
  **Deliberate output changes and new refusals:** those inputs, and the new diagnostic under a
  PDF/A-2 claim; every other JPEG (SOF0 to SOF2, 8-bit, 1, 3 or 4 components) writes the same bytes
  as before, and a JP2 or JPX image is written with the name, or with no `ColorSpace`, that the
  `JpxImageLoader` rule gives. A `cdef` box that leaves a channel undescribed has two readings of
  its colour channels, and a file whose channels are checked is kept only under a reading whose
  colour-channel count the file's colour space has and whose colour channels are all 1 to 38 bits deep (as the
  `JpxImageLoader` documentation states); it is refused when no reading passes both checks, with a
  message that names, for each reading, only the checks it fails. A reading with no colour channel
  fails the name check under every colour specification, so a file with a lone ICC profile whose
  component count the loader cannot read is no longer kept under such a reading, and is refused when
  no other reading passes. A JP2 file with a palette is not compared with its channel count and its
  depths are not read, but the refusals above for its colour specifications and for the entry count
  of its `bpcc` box apply to it.

- **A JPEG 2000 codestream whose Rsiz requires a capability outside the JPX baseline is refused
  (#770).** ISO 32000-2, 7.4.9, limits the data of an image XObject to the JPX baseline set of
  features, and `JpxImageLoader` never read the `Rsiz` field of the SIZ marker, so such a codestream
  was wrapped and written. ISO/IEC 15444-2:2004, M.9.2.3, defines that set as Part 1 plus only the
  irreversible decorrelation and non-linearity extensions. `Load` now throws `InvalidDataException`
  naming `Rsiz`, when bit 15 (Part 2 capabilities) is set together with any of bits 0, 1, 4, 5, 6,
  7, 10 or 11, the capabilities that Table A.2 of that part says are required to decode, and when
  bit 14 is set (extended capabilities through a CAP marker; ISO/IEC 15444-1, Table A.10). Bit 15
  alone, the "useful" bits 2, 3 and 9, and bit 8 (multiple component transformation) pass: the
  baseline allows the irreversible decorrelation, and its limits on the MCC and MCO marker segments
  are not checked. The field is read in three cases: a bare codestream, the `jp2c` box of a JP2
  file whose codestream starts with SOC and SIZ, and a JP2 file whose dimensions the loader takes
  from the codestream because it has no `jp2h` box or no usable `ihdr` box (absent, or with a height
  or width of 0). A JP2 file with a usable `ihdr` box and a codestream that does not start with SOC
  and SIZ is not examined.
  **Deliberate new refusal:** a codestream whose `Rsiz` has bit 14 set, or bit 15 together with one
  of the listed required bits; every other codestream writes the same bytes as before.

- **A TIFF with associated alpha is written with a black Matte on its soft mask (#764).** TIFF
  6.0 says `ExtraSamples` 1 holds colour samples already multiplied by alpha, which is the
  pre-blending of ISO 32000-2, 11.6.5.2, with a black matte, and a soft-mask image with no
  `Matte` says its image data are not pre-blended. `TiffImageLoader` read the tag and dropped it,
  so a reader composited the multiplied samples a second time and the image came out darker than
  the source. The soft mask now carries `/Matte [0 0 0]` and the samples are written as they were.
  **Deliberate output change:** the soft-mask dictionary of an RGBA TIFF whose `ExtraSamples` is 1
  and whose alpha is not 255 everywhere (8-bit, and 16-bit under either `ImageBitDepth`); a TIFF
  with `ExtraSamples` 2 or none, and one whose alpha is opaque throughout, write the same bytes as
  before.

- **A PNG colour key is masked to the bit depth before it is written (#768).** The PNG
  specification stores a grey or RGB `tRNS` key as 16-bit words whatever the depth and has a
  decoder mask the bits above the depth to 0. `PngImageLoader` rescaled the raw word, so a valid
  PNG whose key held stray high bits was written with a `Mask` entry above
  2^BitsPerComponent - 1, which ISO 32000-2, 8.9.6.4, forbids, and a reader then painted the pixel
  the PNG marks transparent. The word is now masked to the depth first. **Deliberate output
  change:** the `Mask` array of a PNG whose `tRNS` word has bits above the depth (for example grey
  8-bit with `01 10`, now `[16 16]`); a PNG whose key bits above the depth are zero, a 16-bit PNG
  and a PNG with no key write the same bytes as before.

- **The JPEG 2000 rule counts colour channels, as ISO 19005-2 6.2.8.3 does (#792).** `Jpeg2000Rule`
  reported 6.2.8.3-1 for a JP2 file with a component count other than 1, 3 or 4 and 6.2.8.3-5 for
  any two components of different depths, which is what veraPDF does. The clause limits the colour
  channels. The rule now numbers the channels as ISO/IEC 15444-2 M.5.1.2 does (through the component
  mapping box when the file has a palette, a palette channel having its column's depth) and takes
  the colour channels from the channel definition (`cdef`) box: a channel is colour when any
  description of it has type 0, and every channel is colour when the file has no such box. In a
  JPX file the first compositing layer header and the codestream header can replace boxes of the
  `jp2h`; the class remarks of `Jpeg2000Rule` say which boxes, and when.
  One table in the class remarks of `Jpeg2000Rule` covers seven boxes, the ones whose contents
  decide which channels the rule counts and how deep they are: `ihdr`, `bpcc`, `pclr`, `cmap`,
  `cdef`, `opct` and `creg`. Each row gives a requirement of the clause it cites, or says it is a
  definition or a reading, where it applies, and what failing it does, and each row has a test.
  The class remarks also list what the rule does not follow.
  Tests 2 to 4 read the `colr` boxes of the `jp2h` whose contents hold METH, PREC, APPROX and at
  least one byte of METHDAT (15444-2 M.11.7.2: its length may not be 0), so a `colr` box whose
  contents are 3 bytes or fewer is no longer counted. Tests 2, 3 and 4 already ran whether or not
  the image dictionary has `/ColorSpace`; the parity tests now pin that for two APPROX 0 boxes, METH
  4 and CIEJab against veraPDF, which skips them when it does.
  **This changes what preflight reports, not what any save writes. Findings disappear and also
  appear.** Over 359 generated variants, each run with and without `/ColorSpace` and through the
  image loader, 171 variants differ from main in at least one run. In the direct runs 125 lose a
  finding, 42 gain one and one goes from 6.2.8.3-1 to 6.2.8.3-5; three differ in the loader run
  only. The loader re-emits the signature, File Type, `jp2h` and first codestream box and drops the
  other top-level boxes, so a compositing layer header and a codestream header are not in the file
  it writes, and its run reads the `jp2h` alone. Among the variants that gain a finding are files
  with two colour channels and an opacity channel, an opacity channel alone, a palette of two or
  five columns, palette columns of 16, 16 and 8 bits, a 39-bit column, an Opacity box of type 0 on
  one channel, an opacity channel described for two colours, and a codestream header that carries
  its own palette, `ihdr` or `bpcc`. Among those that lose one are grey plus opacity, grey 8-bit
  plus opacity of another depth, RGB plus a 16-bit opacity channel, palette files whose channels
  main counted as components, and files with a `cdef` that repeats a type and association pair,
  has a reserved type, leaves a channel undescribed or declares a count its bytes do not hold, an
  `ihdr` that is not the first box of `jp2h` or not 14 bytes, or an Opacity box of a reserved
  type. Where veraPDF disagrees, `ConformanceCatalog` and `docs/conformance-divergences.md` (row
  D7) say so.
- **Preflight reads the description of a form field as veraPDF does (#881).** Rule
  `ISO14289-1:7.18.1-3` reported the widgets of a radio group whose `/TU` is on the field. It also
  accepted an `/Alt` or `/TU` that is empty (a byte order mark alone included) or is not a string,
  and reports those now. For a widget without `/T` it reads the `/TU` of the `/Parent`. A widget with neither is still
  asked for a description, which veraPDF does not do.
- **A nested unordered list marker is no longer drawn as `?` in a Standard 14 font (#545).** The
  white bullet, U+25E6, is not in WinAnsiEncoding, so a Standard 14 font wrote it as `?` and
  recorded one `TextEncodingWarning` per marker. A marker is now the first of its level's
  characters that the item's font encodes: the white bullet gives way to the en dash and the black
  small square to the bullet, and a character that no stand-in encodes keeps the level's own. An
  embedded font is asked for a glyph, so one that has the white bullet draws it as before.
  Symbol and ZapfDingbats keep `?` and its warning: `PdfCanvas.ShowText` writes every Standard 14
  font through WinAnsiEncoding, and these two read the byte through their built-in encodings
  (ISO 32000-2, Tables D.5 and D.6), where the WinAnsi bytes of the bullet and the en dash are not
  defined, so no marker is one they draw as itself. **Deliberate output change:** a document with
  an item nested under an unordered list writes the en dash (0x96) where it wrote `?` (0x3F) in
  one of the twelve other Standard 14 fonts, and in an embedded font that has no glyph for U+25E6
  it writes the en dash where it wrote .notdef. A position moves only where the text of the
  nested item follows the marker: the gutter is the larger of two indents and the indent plus the
  marker's width, so when the indent is smaller than the wider of the two markers, and the two
  differ in width (Helvetica-Bold at 9 pt and an indent of 5 points is one such case), the text
  of the item starts at the other marker's right edge. A list whose font has the white bullet,
  Symbol and ZapfDingbats, and every ordered list, keep their bytes. This is the only change to a
  document that leaves `Document.DrawNestedListLevels` off, besides the report above.

- **A text with U+FEFF no longer gets a ToUnicode value that PDF/A-2u, PDF/A-2a and PDF/UA-1
  forbid (#752).** ISO 19005-2, 6.2.11.7.2, and ISO 14289-1, 7.21.7, allow no ToUnicode value of
  U+0000, U+FEFF or U+FFFE, and veraPDF failed rules 6.2.11.7.2-2 and 7.21.7-2 on a Kernel or Layout
  file whose font had a glyph for U+FEFF, as DejaVu Sans and Source Sans 3 do. Under those three
  claims a glyph that only U+FEFF reaches is now named U+2060, the word joiner, which UAX #14 puts in
  the same line-break class and calls the preferred character for invisible glue, and a glyph that
  only U+FFFE or U+0000 reaches is named U+FFFD, as glyph 0 already is. A glyph that another
  character used in the document also reaches keeps that character's entry, a character the font
  maps but the document never uses does not count, and when several of the three characters share
  a glyph it gets one entry, for the lowest, so U+0000 with U+FEFF gives U+FFFD. Drawing is unchanged;
  **text extraction now returns U+2060** where the text held U+FEFF. A Layout save lists each such
  character as the new `LayoutDiagnosticCode.ToUnicodeValueSubstituted` (602), a warning that
  `StrictDiagnostics` saves. **Deliberate output change:** the ToUnicode stream of a PDF/A-2u,
  PDF/A-2a or PDF/UA-1 file that draws such a character; no claim and PDF/A-2b write the same bytes
  as before, and so does any text without the character. `Preformatted` keeps refusing U+FEFF and
  U+FFFE under these claims, and now asks the predicate the writer uses.

- **Preflight counts a text that is only a byte order mark as empty (#889).** It accepted such a
  value for the `/Alt` of a Figure or Formula, the `/Contents`, own `/Alt` or structure `/Alt` of an
  annotation, the `/Name` of an optional content configuration, and the `/F` and `/UF` of an embedded file. It
  reports them now, as veraPDF does under PDF/UA-1, and under PDF/A-2b for the configuration name.
  The library writes such a value for an empty `AltText` on a Figure or Formula.

- **`Preformatted` refuses a private-use character under PDF/A-2a (#785).** The save throws
  `InvalidOperationException` before any layout, naming the character, its index and its line. The
  private-use ranges are U+E000 to U+F8FF, U+F0000 to U+FFFFD and U+100000 to U+10FFFD. ISO
  19005-2:2011, 6.2.11.7.3 asks for an `/ActualText` entry for such a character at Level A, and a
  `Preformatted` block cannot carry one: use a `TextRun` with `ActualText` in a `Paragraph`. 2.4.0-preview.1 saved such a block. The refusal comes before layout, so the
  same document saves once `Conformance` is set to `PdfA2u`.

- **Saving a tagged document no longer walks the whole structure tree once per page (#728).** The
  save built each page's parent-tree array with a walk over every element, so the time grew with
  pages times elements, and from 500 pages up doubling the pages of a tagged table more than
  doubled the save. One
  walk now sorts the leaves into per-page lists in the order the old walks met them, and the saved
  bytes are unchanged.
- **Subsetting a CFF font no longer re-reads an INDEX's offset array for every glyph and
  subroutine it copies (#729).** The offsets of each INDEX are read once per subset instead, so
  the work grows with the glyphs kept rather than with the glyphs kept times the glyphs in the
  font. The subset bytes are unchanged.

- **A list indent that leaves an entry no text width kept the marker and discarded the text
  (#476).** `ParagraphRenderer` drops a paragraph whose width is zero or less, while the marker's
  own paragraph has no margin, so a flat list whose `Indent` reached the list's area width saved as
  a column of markers. A nested child lost its text from half that width, because the child gutter
  is twice the indent, and nothing reported it. An entry whose gutter would leave its text no width
  now gets one, so the text is drawn: the width of its widest word, or all the room right of its
  marker's inset when the word is wider. The content starts at the area's right edge less that
  width, and it can overprint the marker, which is never moved.
  - **Deliberate output change**, only where the text width was zero or less: a flat list with an
    `Indent` at or above the area width (positive infinity included), and a nested child whose
    gutter is at or above it, which is an indent of half the area width or more. The item text is
    now in the content stream. These keep their output: a width that is positive but short of the
    widest word, so that a word is broken a glyph a line; an entry with no word that measures
    wider than zero (white space only, font size 0, Symbol and ZapfDingbats), whose text is still
    discarded; an entry with a run that holds text and has a non-finite font size or colour
    channel, whose text is still discarded and which still saves, because a width would have made
    the layout read that style and refuse it; and every entry of a list that is laid out as it was
    before the clamp, which the #685 entry below lists. A nested list whose indent reaches the
    area width still throws `InvalidOperationException`, with the same message.
  - The clamp applies to a list the document lays out itself. A list that a renderer of yours lays
    out through the context it was given, through `LayoutContext.WithArea` or through the public
    `LayoutContext` constructor is laid out as it was: no gutter is narrowed and no entry moves
    (#685), so the list itself saves, or is refused for the continuation limit, with the bytes and
    the message it had, and it reports nothing unless the document lays every list out as it was
    (below). Which items that layout reads is the rule of #691 below.
    `ListRenderer.Layout`, `IRenderer.Layout` and the `LayoutContext` constructor and
    `WithArea` say so, with a "Do not rely on" paragraph: 3.0 lays a list out one way.
  - An entry whose marker has no room at the top of a page is still refused: the save throws the
    same "An element is too tall" `InvalidOperationException`. That entry fits no page, so its list
    is placed as it was before (#685 below). The page-continuation limit is refused with its own
    message, which begins "A single element needed more than 50000 page continuations".
  - A list whose layout, with clamped text or with moved entries (see #685 below), would pass the
    50,000 page continuations one element may take is placed as it was before both, so a list that
    saved still saves, and a list refused at that limit is still refused with the same message.
    A list of 50,000 units or fewer, the sum over its entries of the larger of one and the entry's
    wrapped lines, cannot reach the limit and is not probed. A larger one is laid out twice without
    drawing, as it was and as it is now, and the new layout is kept only where neither reaches the
    limit. The new `LayoutDiagnosticCode.ListIndentClampSkipped` (207, severity `Error`) reports
    a list placed that way only when it left something as it was that the clamp or the moving
    would have changed. Its XML doc states the rule, the `Count` and the exceptions. A list that
    left nothing does not report it, so under `StrictDiagnostics` such a list does not make the
    save refuse. The text of the entries the clamp would have narrowed is not drawn. The
    message of a 207 names every cause that applied: the continuation limit, or any of a renderer
    of yours, a font the document cannot draw, and an element after a list that comes near the
    limit.
  - A new `LayoutDiagnosticCode.ListIndentClamped` (203, severity `Error`) reports a clamped list
    once, with the number of clamped entries as `Count`. `StrictDiagnostics` refuses it, and the
    default saves. A list is reported when the document draws it from its first entry; a
    `ListRenderer` you build to start at a later entry clamps and reports nothing.
  - `ListElement.Indent` carries a "Do not pass" paragraph for an indent that leaves an entry's text
    no width: 3.0 will refuse it.

- **A list entry whose marker or text did not fit what was left of a page lost that part (#685).**
  `ListRenderer` placed an entry when either its marker or its text was placed. An entry whose
  marker fitted the rest of a page and whose text did not was drawn there with the text missing,
  and one whose text fitted and whose marker did not was drawn with the marker missing, or with it
  overprinting the line above; nothing reported either. An entry is now placed when both parts
  are: otherwise it moves whole to the next page, as it already did when neither fitted, provided
  a page of its own holds both. A marker that wrapped into more lines than the room left counts
  as not placed. Text that has no width, which `ListElement.Indent` describes, is not a part that
  did not fit.
  - **Deliberate output change**, for a document with such an entry that is not at the top of a
    page, and that holds no renderer of yours (below). The text that was missing is drawn, or the
    same text is drawn at other positions. A moved entry also changes where a keep run ends and
    what is drawn, so the `Count` or the items of an `UnembeddedFont` (601) report can change, and
    a `KeepWithNextRelaxed` (801) or `KeepTogetherRelaxed` (802) report can appear or go.
  - **A list that holds an entry no page holds is placed as it was before, whole.** An entry no
    page holds is one whose marker has a line taller than a page, or whose text, at the width the
    clamp of #476 would give it, has one. No entry of such a list is clamped or moved, so each is
    where it fell and shows the lines that fit, and the new
    `LayoutDiagnosticCode.ListEntryPartDropped` (208, severity `Error`) reports each of them, with
    `Count` the number of such entries in the pieces drawn. `StrictDiagnostics` refuses it, and the
    default saves. Other lists in the document keep both fixes.
  - **Deliberate output change, text a list laid out as it was no longer shows after something
    ahead of it moved.** A list laid out as it was before the clamp and the moving of entries
    starts where the lists ahead of it, which keep both fixes, leave the cursor, and that can
    differ from where it started. An entry it places at a page bottom then shows the lines its new
    start allows, so a document can show fewer lines than before. It happens to a list that holds
    an entry no page holds, which reports 208, and to a list the continuation limit sends back,
    which reports 207 when it left as it was an entry that the clamp or the moving would have
    changed. A document that holds a renderer of yours lays every list out as it was (below), so
    no list ahead of one keeps the fixes.
  - **A document that holds an entry in a font it cannot draw lays every list out as it was before
    the clamp and the moving of entries.** A handle that another document returned, or a
    `Standard14` value the enumeration does not name, makes the save throw where an entry's text or
    marker is drawn, and 2.3.3 saved when that text fell where it did not fit and was dropped.
    Clamping or moving an entry changes where everything after it falls, so a document could flip
    from saving to throwing, or the reverse, without any list touching the entry. The rule is
    therefore per document: when any list the document holds has such an entry, at any depth, no
    list of the document is clamped or moved. The save gives what it gave before this change: the
    same bytes, or the same exception and message. `StrictDiagnostics` refuses it where a list
    reports 207 or 208. `ListIndentClampSkipped` (207) reports a list the document placed this way
    as that code describes. `ListEntryPartDropped` (208) reports an entry left with a part
    missing.
  - **A document that holds a renderer of yours lays every list out as it was before the clamp
    and the moving of entries.** That is any renderer that is not one of the library's own, added
    with `Document.Add(IRenderer)` or `DocumentRenderer.Add(IRenderer)`, wherever it sits and
    whether or not it holds a list. A `ListRenderer`, `ParagraphRenderer`, `TableRenderer` or
    another renderer the library ships is its own, and so is the barcode renderer. The library
    cannot read where such a renderer starts or what it lays out, and a list that moved ahead of it
    can change whether the document saves, so the document decides once, from the elements added
    to it and before it lays anything out. Every pass of one save, a header or footer's
    page-counting pass included, therefore lays each list out the same way. These documents save
    as they did before this change: the same bytes, or the same exception and message.
    `StrictDiagnostics` refuses one where a list reports 207 or 208.
    `ListIndentClampSkipped` (207) is reported as for the font (above), and names the renderer.
    `ListRenderer.Layout` says so, with a "Do not rely on" sentence: 3.0 lays a list out one way.
  - **A document with an element after a list that can need about as many page continuations as
    the limit allows lays every list out as it was before the clamp and the moving of entries.**
    An element that needs that many saves or is refused according to where it starts, and a moved
    entry changes where, so a paragraph after such a list could be refused where 2.3.3 saved it,
    or saved where 2.3.3 refused it. The document reads the element's size, and not its layout: a
    paragraph, heading, table or list counts when its characters, with one for each table row and
    each list item that holds none, come to 49,999 or more, and so does preformatted text, with
    each tab counted as its `TabWidth` because a tab can become that many columns and lines. A
    page break, an image, a separator and a chart never count. The same report applies as for the
    font (above). A renderer of yours is not read for its size; it makes the document lay every
    list out as it was (above).
  - A list that a renderer of yours holds reports nothing: neither 207 nor 208, because the
    document did not place it, and nor do its pieces, including a piece the document calls itself
    when your renderer returns the list's own result. The bytes are those of the list laid out as
    it was.
  - Moving entries adds pages, so the continuation bound now covers every list, not only a list
    with a clamped entry, and a list that would pass the limit because of moved entries is placed
    as it was before, and reports `ListIndentClampSkipped` (207) as that code describes.

- **A `ListRenderer` lays a list out from the items it holds in the save that lays it out
  (#691).** 2.3.3 built a list's entries once, at the first layout a renderer made and at that
  layout's width, and kept them for every later one: another save, another document, a layout of
  yours before the save, a renderer of yours that held the list. A paragraph that answers `Nothing`
  keeps where its last layout put its lines, and its `Draw` reads that. A renderer reused for a
  second document therefore drew an entry's lines from the first document at a place where its
  layout in the second placed nothing, and an item added since was never laid out. The entries are
  now built for each save and each kind of call, from the items the list holds then. The kinds are
  the document's own calls and the calls a renderer of yours makes. A piece a split returned is the
  one exception: it keeps the entries of the layout that made it. `ListRenderer.Layout` states the
  rule, and `IRenderer.Layout` and `ListElement` point to it.
  - **Deliberate output change.** A renderer reused for another save, laid out by you before the
    save, or holding a list that changed since draws what a new renderer for the same list draws:
    the item or child added since, the width of this save, the clamp and the moved entries of
    #476 and #685, and the reports of 203, 207 and 208 that go with them. A renderer that the
    document places and a renderer of yours also holds reads two sets of entries, each at its first
    width, where 2.3.3 read one.
  - **Deliberate refusal change.** A reused renderer is refused for what its list holds now, as a
    new one is: an item added since with a null text or child, or a size or colour the layout
    refuses, makes the save throw, where 2.3.3 saved without ever reading it. So does an item in a
    `Standard14` value the enumeration does not name, and a child added to an item of a list whose
    indent leaves its text no width ("An element is too tall to fit on a single page", which a new
    list of that shape is refused with on 2.3.3 too). With `StrictDiagnostics` a reused list is
    refused for 207 and 208 as a new one is.
  - **A save that was refused now saves.** An item with an `Anchor` added since was never in the
    entries, so the save threw "never placed". The anchor is placed now. A document with an item in
    a `Standard14` value the enumeration does not name was refused with `IndexOutOfRangeException`
    when a paragraph that placed nothing drew an earlier layout's lines in that font. It saves now,
    and the file writes no font resource for that value. 3.0 refuses such a value where it is set
    (#696). More generally, a document refused only because a reused list renderer drew an earlier
    layout's lines saves as a new renderer's save does.
  - A context that a renderer of yours kept from an earlier save is a renderer's call in the next
    one, not the document's: the list reads the entries of the renderer's kind.
  - **A child whose layout answers `Nothing` draws nothing.** `ListRenderer.Draw` lays each
    marker and text out again, and a paragraph that places nothing there no longer draws the
    lines of an earlier layout, in the same save as well as in a later one. That removes lines a
    document drew at a place where the layout placed nothing, and the substitution reports (601)
    of those lines. A paragraph, a table or a wrapper of yours that a renderer reuses drew the same
    bytes as a new one in the cases measured.
  - Residual cost: a list builds its entries for each save and each kind of call, and once more in
    a save that places it as its twin after it built them (an entry fits no page, or the
    continuation limit chose the twin). A list that the document places and a renderer of yours
    also holds, and a renderer reused for several saves, therefore build more than once. The cost
    is linear in the builds and has no other effect on the output.

- **An element exactly as tall as the content area is placed at the top of a page (#549).** At the
  top of a page the document offered the height from the cursor to the bottom of the content area,
  `(Y + H) - Y`, while the retry after a `Nothing` offered the content area's own height `H`. The
  two can differ by one rounding step. On A4 with a 72 pt bottom, left and right margin, a top
  margin of 440.16 pt gives a first offer 5.7e-14 pt below `H`, so a renderer that needs exactly
  `H` returned `Nothing`, succeeded on the retry, had that result discarded, and was offered the
  short box again until it reached the 50,000-continuation limit. A `LayoutImage` with
  `Height = H` did the same. The first call at the top of a page is now offered the larger of
  `H` and `(Y + H) - Y`; the retry and every mid-page offer are unchanged.
  - **Deliberate output changes**, only where `(Y + H) - Y` is below `H`. The rule: an element whose
    whole height, or whose last line, needs exactly `H` now saves where it threw the
    continuation-limit `InvalidOperationException`, or keeps that last line on the page where it was
    split. Measured at a top margin of 440.16 pt as examples, not as the class: a custom renderer, a
    `LayoutImage` with `Height = H`, and a one-line paragraph, heading, line separator, one-item
    list and preformatted block each of height `H` threw and now save on one page, and a paragraph
    of ten lines with leading `H / 10` was split across two pages and now stays on one. Some exact
    fills still split, as they did before: the paragraph fits `floor(area height / leading)` lines,
    so seven lines with leading `H / 7` at a top margin of 472.71 pt, where `H / leading` comes out
    just under 7, fit six. Where the two heights are equal, or `(Y + H) - Y` is the larger, the
    first offer is the one it was and the bytes do not change.
  - With a `NaN` or `-Infinity` left or right margin and a footer, a custom renderer exactly `H`
    tall used to throw the continuation-limit `InvalidOperationException`. It now throws
    `ArgumentException` from the band draw, and without a footer it saves. The save does not refuse
    such a margin, before or after this change, so the outcome depends on the side and the element,
    as the `Document.Margins` remarks describe.
  - **Attention:** a custom `IRenderer` that returns `Nothing` for exactly `H` but fits the
    one-step-shorter `(Y + H) - Y` is not supported. On a geometry where `(Y + H) - Y` is below `H`,
    such a renderer was placed at the top of a page and now is refused at the save with
    `InvalidOperationException`, "An element is too tall to fit on a single page". A renderer that
    returns `Nothing` from a height lower than `H`, measured at one step, 1e-9, 1 and 100 pt below
    `H`, behaves as it did, both alone on a page and after a paragraph. The documentation of
    `IRenderer.Layout` and `LayoutContext.Area` states the boundary.
  - An element that needs the larger `(Y + H) - Y` is still placed at the top of a page and still
    refused after other content, as before: the retry offers `H`.
- **A run in the font of the run before it, at another size, is drawn at its own size (#664).**
  The font operator was skipped whenever the face matched the one in force, so a 20 pt run after a
  10 pt run in the same font was drawn at 10 pt while the line was measured with the 20 pt width.
  The operator is now written when the size differs as well, and a size is compared as the number
  the file holds, so two sizes that write the same number write one operator. A cell
  and a running band hold one style each, so only paragraph, heading and list text can change.
  **Deliberate output change:** a paragraph, heading or list item with a run in the same font as
  the run before it and a different size gains a `Tf` for that run, and the run is drawn at its
  own size. Every other document keeps its bytes. Under a PDF/A or PDF/UA claim the report of a
  non-embedded font counts one entry per `Tf` written, so the extra `Tf` is counted.
- **A justified line in an embedded font draws every space it measures (#665).** The line width
  counted a leading space and every space of a run of spaces after the first, but the drawing
  skipped them, so a line that opened with a tab at a stop, or held two tabs in a row, ended short
  of the right edge by each space it dropped and drew its words closer together than the same text
  without the tab. Each space is now shown as a glyph of its own and advanced by its width. A space
  between two words takes one share of the slack, as `Tw` gives it on a Standard 14 line, and the
  line ends at the right edge. A space that ends the line takes half a share, where `Tw` gives it a
  whole one; that is unchanged. A link run that opens the line at a tab stop now covers the spaces
  drawn; it got no annotation before. A link on a run of only spaces or tabs that does not open a
  line still gets none, because those spaces are drawn in the style of the run before them, and
  neither does a link on a leading tab with no stop to its right, since the space is dropped at the
  start of a line. **Deliberate output change:** a justified embedded-font line that holds a leading
  space, or two spaces in a row (reachable through tab stops), is drawn with those spaces and a
  different spread. Every other document keeps its bytes.
- **A tab, a line break or a form feed in a table cell or a running band no longer reaches glyph
  lookup (#611, #613).** A cell split its text on spaces only, so a tab was written as glyph 0
  in an embedded font (the ToUnicode map held `<0000> <0009>`, and veraPDF failed PDF/A-2u clause
  6.2.11.8) and as a raw 0x09 byte in a Standard 14 font, and a line feed was one line holding glyph
  0, or a string-escaped `\n`. A cell now reads its text by one rule. A carriage return and line
  feed pair, a lone carriage return and a lone line feed each end a line. An empty line between two
  of them is a blank line, and so is the one after a trailing break: `a<LF>` is two lines in a cell
  where a paragraph draws one. Runs of spaces are kept as written, where a paragraph collapses them.
  Every other white-space control character (a tab, a form feed, a line tabulation, a next-line
  character, U+2028 and U+2029) is one space. The no-break spaces and the other Unicode space
  separators, such as U+2003, are written as before, where a paragraph reads the separators as
  spaces. An automatically sized column takes its minimum width from the widest word and its
  maximum from the widest line, each line measured by itself where 2.3.3 measured the whole text.
  The width the column is given is shared out as before, and can be more than the maximum or less
  than the minimum.
  A running band draws each tab, line feed, carriage return and form feed as one space, in its
  template and in the text a page label prints for `{page}`, so a CR LF pair is two spaces, the
  form feed of #613 item 34 is a space there too, and a band's text is measured and cut as drawn.
  **Deliberate output changes:**
  - `A<TAB>B` in a cell of a table the document lays out is `(A B)` in Standard 14 and a space
    glyph between the two letters in an embedded font (glyph 3 in DejaVu Sans), with no `<0000>`
    entry in the ToUnicode map. A table that a renderer of yours holds is the next item.
  - `line1<LF>line2` is two show strings, the second one leading lower, in a row 14.4 + 14.4 + 8 pt
    tall at 12 pt, where it was one. A table whose cell holds a line break gets taller rows and
    different automatic column widths. A table that holds none of tab, carriage return, line feed,
    form feed, line tabulation, next-line character, U+2028 and U+2029 saves to the same bytes as
    before, and is refused where it was refused. Random tables whose texts include U+0001,
    U+007F, no-break spaces and U+2003 matched the build before this change in both, 20,000 in
    Helvetica and 4,000 in DejaVu Sans.
  - A band template measured a tab, a line feed, a carriage return or a form feed at its font's
    width for that character, zero in Helvetica, and now measures each as one space. A band that
    fit can therefore be cut: `A` followed by 120 tabs and `B` in Helvetica 10 on a 300 pt page
    saved with no truncation, and now draws 1 of its 122 characters and reports `BandTruncated`,
    which `StrictDiagnostics` refuses. A centred band that holds a tab is placed by that width
    too: it moves by half the difference between the width its font gave the tab and the width of
    a space, and a right-aligned one by the whole difference. `Page {page}<TAB>of {total}` at 8 pt
    in Helvetica, where the tab measured 0, starts 1.112 pt further left centred and 2.224 pt
    further left right-aligned. In DejaVu Sans, where the glyph 0 the tab was written as is wider
    than a space, it starts 1.128 pt and 2.256 pt further right. A left-aligned band does not
    move.
  - **A table that is refused when every cell is measured as one line stays refused.** That is how
    2.3.3 measured a table. Reading a cell's line breaks can leave a column wider or narrower
    than that measurement does, and so tip a `RowSpan` group the other way. Such a table is
    refused here with the message of the one-line measurement, though every header and group has
    room with its breaks read. The cells give up their breaks only to save a table that
    measurement saves. A release that measures the columns a `RowSpan` occupies as they are
    drawn can save some of these tables.
  - **A table whose breaks would take more than 50,000 page continuations is laid out with every
    cell unbroken.** One element may take at most 50,000 page continuations, and reading a cell's
    line feeds as breaks can take a table past that where measuring each cell as one line does
    not. The table reports an upper bound on its continuations to the document, over both ways of
    laying it out: with its breaks read, and with every cell unbroken. When that bound could reach
    the limit, the document places the table without drawing in each way, and the verdict is kept
    for each place the table starts, so each start is tried once however many passes and keep
    rules ask. When the unbroken layout reaches the limit the table is refused with the message
    that layout gives, as it was in 2.3.3, though its breaks would take fewer pages; when the
    layout that reads the breaks would, every cell that holds control white space is laid out
    unbroken from the first page, as the table was measured before breaks were honoured, and the
    save lists each as `CellWhiteSpaceDropped`. The table then saves in the pages that measurement
    takes, or is refused with the limit's message when that takes more. One cell of 2,350,047
    two-letter words joined by LF, on a 2000 x 600 pt page in a 1900 pt column, keeps its breaks,
    in 50,001 pages; one of 2,350,048 is laid out unbroken, in 295, and one of 2,500,000 in 314.
  - **A table is laid out with its breaks read only where the document lays it out.** A
    `TableRenderer` that a renderer of yours holds and forwards `Layout` to, or that you lay out
    with a `LayoutContext` you build or narrow with `WithArea`, reads every cell unbroken and
    reports nothing, as the table did before breaks were honoured, so its pages and what it refuses
    for room or for the continuation limit are those of that layout and not of the document's,
    however many lines its cells hold. Such a renderer's `Draw` must forward to the same table.
    `IRenderer.Layout`, `TableRenderer.Layout` and `TableElement` say so.
    **Deliberate output change:** that table leaves each tab, line break and other control
    white-space character out of what it draws, where a table laid out before wrote glyph 0, a raw
    control byte, `?` or the font's own glyph for it. `A<TAB>B` is `(AB)`, a DejaVu Sans cell
    holds no glyph 0 and no `<0000>` entry in the ToUnicode map, and the save lists no
    `NotdefGlyph` or `UnencodableCharacter` for it. The table does not read the character as a
    space, because that would draw it wider than the layout measured it.
  - **`StrictDiagnostics` does not refuse a control white-space character in a cell or in a
    running band.** A tab, a line break or another control white-space character there reaches
    no font, so the save lists no `NotdefGlyph` (102) or `UnencodableCharacter` (103) for it, in
    a table the document lays out, in one a renderer of yours holds, in a band template and in
    the text a page label prints. A document whose only error items were those reports saves
    with the switch on. A control character that is not white space, such as U+0001, is reported
    as before. Any other error item still refuses the document, and with the switch off nothing
    a table refuses changes.
  - **A repeated header row, or rows joined by a `RowSpan`, keep the one-line layout of their cells
    when reading the cells' breaks would leave them no room on a page.** Those rows are never cut
    between their lines, so reading the breaks would turn a table that saved into a too-tall
    refusal. The cause is a line break, or any other control white space, which a cell reads as a
    space where 2.3.3 measured the character at its own width: a tab can tip a table that has no
    line break in it. A cell of such rows is then wrapped at spaces alone and sized from its whole
    text, as 2.3.3 did, with each tab and break measured at the width its font gives it and then
    left out of what is drawn, so no line is wider than it was measured. The words they separated
    run together, in the drawing and in extracted text. The save lists the cell as the new
    `LayoutDiagnosticCode.CellWhiteSpaceDropped` (301, a warning, so `StrictDiagnostics` still
    saves). A header of 60 two-letter lines stays inside its cell in a 100pt column, and
    `pdftotext -raw` returns all 120 letters in order. A header row of 46 two-letter lines, 560pt
    tall, keeps its lines on a 580pt page above a 20pt row, where a line fits in the 20pt left;
    one of 47 is 572pt, fits the page alone, but leaves the row 8pt, so it falls back. The XML
    documentation of `Cell.Content` states when a header or a group has no room, which cells
    fall back and in what order, and what a renderer laid out without the document does. A header
    or a group that still has no room once those cells have given up their breaks makes every
    cell in an automatic column that holds control white space give up its breaks as well, because
    the width of every column follows from those cells. With those cells unbroken the columns are
    as wide as 2.3.3 made them, and each header or group that still had no room is as tall as
    2.3.3 made it; a group that fits keeps its breaks. In a table with two 100pt
    columns and an automatic one, a group of two rows is 424pt tall on a page that leaves 280pt
    while a cell of the automatic column in a third row keeps its line break, and 100pt without it.
    A span declared in a header row makes no group of the data rows under it, because a page may
    end between them, so each of those rows is judged by its own height; a span declared in a data
    row is a group.
  - **Every group is judged in order, and the decision keeps what each cell measures.** A table
    that gives up cells in several groups keeps each cell's widest word and widest line per mode
    and its line count with the interval of column widths it holds over, a word broken at its
    characters included. To decide whether a step that gives up cells in an automatic column
    moves a column, it raises the widths kept for the pass by what the step's cells contribute,
    and measures the table again when a cell would contribute less. A step that gives up only
    cells in the group's own rows, and leaves every column width as it was, does not end the
    pass. A step that does move a column, or reaches a row outside the group, ends it, and the
    next pass measures the whole table from what the cells measured. A table resolves its grid
    once for all its pages. No limit on the number of measurements applies, so a group is judged
    on the heights the groups before it leave whatever their number. Measured in Release on
    net10.0, one run each, against 2.3.3 on the same tables: 400 groups that each change the
    width the next is judged by took 1.2s and 68MB, where 2.3.3 took 6.3s and 3,022MB; 1,000
    groups that each widen an automatic column took 2.0s and 378MB, where 2.3.3 took 49.2s and
    48,489MB; 6,400 groups that give up a cell in a shared automatic column took 1.9s and 498MB,
    where 2.3.3 took 12.4s and 9,319MB. The cost of groups that each widen an automatic column
    still grows with the square of their number: each such step ends the pass and the next pass
    visits every cell again (1,000 groups allocate 6.5 times what 400 do).
- **`/FontBBox` of an embedded font is the font's own bounding box (#596).** The descriptor of every
  embedded TrueType and OpenType font held `[0, hhea descender, 1000 * 1000 / unitsPerEm, hhea
  ascender]`: a zero for xMin and a constant for xMax, so DejaVu Sans, Liberation Sans and Liberation
  Mono all carried a box 488 units wide although their glyphs reach well past it. It is now the
  `head` table's xMin, yMin, xMax and yMax, scaled to 1000 units per em and rounded away from the
  glyphs (down for the two minima, up for the two maxima), because ISO 32000-2, 9.8.1, Table 120
  asks for the smallest rectangle that encloses every glyph. Rounding to nearest would put DejaVu's
  xMax, 1793.46, inside the outline. A subset keeps the whole font's box, and so does a CFF
  program. **Deliberate output change:** DejaVu Sans `[0 -236 488 928]` becomes `[-1021 -463 1794
  1233]`, Liberation Sans Regular `[0 -212 488 905]` becomes `[-544 -304 1302 980]`, Liberation Mono
  Regular `[0 -300 488 833]` becomes `[-482 -301 743 981]`, and Source Sans 3 ExtraLight
  `[0 -326 1000 1000]` becomes `[-590 -288 2160 934]`. This fix changes only that array in a
  document with an embedded font: it leaves the content streams, `/W` and the ToUnicode map as they
  were, and the font program too (the entries for #612, #632 and `/Length1` below describe what
  changes there). A document without an embedded font keeps its bytes. A font whose `head.unitsPerEm` is 0
  is still refused when the descriptor is built, with the same `ArgumentException`, and a box the
  font states with its minima above its maxima is written as read.
- **A variable font embeds as its default instance, without its variation tables (#612).** The
  embedded program kept every table of the source font except `glyf` and `loca`, so a font with an
  `fvar` table carried `avar`, `cvar`, `fvar`, `gvar`, `HVAR`, `MVAR`, `VVAR` and `STAT` next to a
  `glyf` table whose unused glyphs the subsetter had emptied, and the `gvar` no longer matched the
  outlines. When the source font has `fvar`, the program now omits those eight tables, on both the
  glyf path (`/FontFile2`) and the CFF path (`/FontFile3`); the `glyf`, `hmtx`, `OS/2` and `hhea`
  tables it keeps are the default instance's, so outlines, `/W` and the descriptor are unchanged.
  The rule keys on `fvar`: a font without it keeps every table it has, a stray `gvar` or `STAT`
  included. **Deliberate output change:** the font program stream of a document that embeds a
  variable font gets shorter, and its `head.checkSumAdjustment` and every later offset follow;
  nothing else in that document changes. This fix changes no document whose fonts have no `fvar`,
  which is every font in the repository; the #632 entry below changes their programs for another
  reason. **Attention:** only the default instance can be drawn, as before, and the documentation of
  `UseTrueTypeFont` and `BuildFontFileStream` now says so. An OpenType CFF font that cannot be
  subset here (CID-keyed, or one whose `CFF ` table does not parse) is embedded whole and keeps its
  variation tables. A variable font whose outlines are in a `CFF2` table has no `CFF ` table: it
  loads, and the save throws `InvalidOperationException` ("Font is missing required table 'CFF '."),
  as it did before. `GSUB`, `GPOS` and `GDEF` stay in every program; PDF processors do not read them
  to draw.
- **An embedded TrueType program no longer carries a `cmap` table (#632).** Every glyf font is
  written as a Type 0 font whose CIDFontType2 descendant maps codes to glyphs through
  `/CIDToGIDMap`, and ISO 32000-2, 9.9.1 says that for a CIDFont dictionary the `cmap` table "is
  not needed and shall not be present". The embedded `/FontFile2` program kept the source font's
  table anyway: for a five-letter line, the DejaVu Sans program is 5,932 bytes smaller without it and
  the Liberation Sans one 1,704. It is left out now, and the table directory, the per-table
  checksums and `head.checkSumAdjustment` follow. This is one more clause in the rule
  that decides which source tables are copied (#612), on the glyf path only: an OpenType CFF
  program written as `/FontFile3` keeps its `cmap`, because Table 124 requires it there.
  **Deliberate output change:** the `/FontFile2` stream of every document that embeds a glyf font
  through `UseTrueTypeFont`, `LoadTrueTypeFont`, `EmbedStandard14Font` (the Liberation substitutes)
  or `PrepareForSigning` is smaller, and its offsets and the cross-reference follow. Against the
  2.3.3 bytes, DejaVu Sans and Liberation Sans programs for the same text differ in the `cmap`
  table and in the four bytes of `head.checkSumAdjustment`, and in no other table. This fix leaves
  a CFF program's bytes alone, and a document without an embedded font keeps its bytes. A font with
  no `cmap` table was and stays refused when it is loaded. veraPDF 1.30.4 reported no failed rule
  (PDF/A-2u and PDF/UA-1) for the new programs, `qpdf --check` found no error, `pdftotext` returned
  the text, and a 150 dpi `pdftoppm` (poppler 26.08.0) render of the same text was pixel-equal to
  the 2.3.3 render for DejaVu Sans, Liberation Sans, Liberation Mono and Source Sans 3.
- **A TrueType font program stream carries `/Length1` (#656).** ISO 32000-2, Table 125 (physical page 368)
  lists `/Length1` as required for a TrueType font program, and the `/FontFile2` stream had none.
  It now holds the length in bytes of the whole program after decoding. **Deliberate output
  change:** every `/FontFile2` stream the Kernel writes gains `/Length1 <n>`, so the stream
  dictionary, the offsets and the cross-reference move; the program bytes do not change. An
  OpenType CFF program is a `/FontFile3` stream and carries no `/Length1`, as before.
- **The ToUnicode map no longer lists a code point against glyph 0 (#592).** A font whose
  subset used glyph 0 wrote one `<0000> <...>` line per missing character. On a test file with
  U+26B9 and U+1F31F, pdftotext (poppler 26.08) extracted U+1F31F for both. The map now has one
  entry for glyph 0, `<0000> <FFFD>`, and no other. The entry exists because glyph 0 is itself
  what ISO 19005-2, 6.2.11.8, and ISO 14289-1, 7.21.8, refuse, and U+FFFD satisfies the value
  rule of 7.21.7. A document in which no character was mapped to glyph 0, drawn or only
  measured, is unchanged. One in which a character was mapped to it changes only in that
  stream, and the content stream still shows glyph 0. Glyph ids passed straight to
  `PdfCanvas.ShowGlyphs` add no entry.

  **Attention:** the file still references `.notdef`, so veraPDF still fails ISO 19005-2,
  6.2.11.8 and ISO 14289-1, 7.21.8. The reports above are how to find it.

- **A link on a justified line in an embedded font sat away from its text (#551).** The line is
  drawn word by word, with the stretch added after each gap, but the link rectangle was placed and
  sized from the unstretched widths, so it started left of the linked words (by the stretch of every
  gap before them) and could lie over other text. The rectangle now starts at the x where the linked
  run's first glyph is drawn and ends at the x where the text that follows it on the line starts, or
  where its own last glyph ends when it closes the line. A space that closes the run is inside the
  rectangle, with the stretch after it, as on a standard-14 line. A link run that
  draws no glyph gets no annotation. A link run that opens the line at a tab stop covers the space
  the tab is drawn as, in a standard-14 or an embedded face. A link on a run of only spaces or tabs
  that does not open a line gets none, and neither does a link on a leading tab with no stop to
  its right, because the space is dropped at the start of a line. This is a deliberate output
  change for one class of input: a justified line, other than the last of its paragraph, that holds
  an embedded-font run and a `LinkUri` run. A standard-14 link on such a mixed line moves the same
  way, and so does the link in a justified `Heading` built from runs. Left, centred and right
  lines, the last line of a justified paragraph, a line with no link and a line in standard-14
  fonts only save the same bytes as before.
  `TextStyle.LinkUri` now states the rule once for both kinds of face.
- **A long running-band template costs what fits the content width, not the template's length, on
  every page (#518).** `RunningBand.Resolve` built the whole substituted text for each band on each
  page, and the fitting walk then used the first few dozen characters of it. A save now scans each
  template once and produces the text as the walk reads it, so a page costs the characters that
  fit the content width plus one character of look-ahead, two when that character is a high
  surrogate and more text follows. The cut at a word boundary then drops some of those from what
  is drawn, so a page can produce more than it draws: `{page}/{pages} ` followed by 200 `x`, on
  a 40-page document in Helvetica 10 on a 200 pt page with 20 pt margins, produces 33 characters
  on every page and draws 4 on page 1. On a 60,000-word paragraph that saves as 600 pages of
  200 x 300 pt with a footer in Helvetica 10, `Save` allocated about 277 MB with a
  100,000-character template against about 37 MB with a 200-character one; it now allocates about
  37 MB with either. Repeated saves of one document in one process vary by about 0.5 MB, on main
  as here. Those are allocation counts on one machine and one fixture, not timings.
  - Output is byte-identical for every band measured: `{page}`, `{pages}`, both and neither;
    truncated bands with the same `BandTruncations` (page, characters drawn, characters resolved);
    Symbol and ZapfDingbats bands; tagged and untagged documents; blank recto pages. A null
    template still throws `ArgumentNullException` named `template` from the save, where the band is
    first drawn.
  - The public `RunningBand.Resolve` is unchanged. It still builds the whole text, so calling it
    costs the template's length; the save no longer calls it.
  - A template whose characters measure zero is drawn in full and costs its whole length on every
    page, as before. The documentation of `RunningBand.Template` now says so.
  - The save's resolver reads the tokens it substitutes from one internal table. A later token
    is a new enum member, a row in that table and a value in `BandText.Reset`, plus a pass in the
    public `RunningBand.Resolve`, which still scans the template on its own; a test fails when
    `Resolve` leaves a token the table lists.
- **On .NET 10 an empty stream was written as `/FlateDecode` with no data (#640).** `PdfStream`
  compressed through `ZLibStream`, which on .NET 10.0.15 writes nothing for empty input, so an empty
  page's `/Contents` came out as `/Filter /FlateDecode /Length 0` with an empty body, which is not
  an RFC 1950 stream (no header, no Adler-32). .NET 11.0.0 writes the 8 bytes of an empty zlib
  stream, and so does `PdfStream` now on both: `78 9C 03 00 00 00 00 01`. This is a deliberate
  output change on net10.0 only: every saved document that holds an empty unencrypted `PdfStream`
  gains 8 bytes for it, which moves the `/Length`, the body and every later offset. An
  AES-256-encrypted document with an empty page saves the same 2,002 bytes and `/Length 32` as
  before, because the body is encrypted; only the decrypted plaintext changes. net11.0 output is
  byte-identical, and a stream of one byte or more is unchanged on both. qpdf 12.4.2 `--check`,
  `pdftotext` (poppler) and veraPDF 1.30.4 (PDF/A-2u) accepted the empty body, so only the bytes
  show it in those tools. `Document.Timestamp` no longer lists this runtime difference among the
  cases where output can differ.
- **A deep structure tree saves instead of ending the process (#638).** A tagged document whose
  structure tree was deeper than the calling thread's stack allowed overflowed the stack inside
  `Save`, and .NET cannot catch that. The six walks that number the tree, order its pages, derive
  each element's `/Pg` and check its types no longer recurse, so the depth of the tree is not limited
  by `Save`, `SaveAsync` or `PrepareForSigning`. Where each element has one parent, the walks take
  time and memory in proportion to the number of elements; `Linearize` takes longer than that on a
  very large tree, because the linearization planner searches a list once for each object.
  The page of a grouping element is now found in one pass over the tree rather than by walking the
  subtree of every element, which made a chain's cost grow with the square of its depth. A
  duplicate MCID, an MCID above the supported maximum and a non-standard type are refused with the
  same exception and message as on 2.3.3, a shared element has a new message (#613, above), the cycle
  and null-child refusals stay as #521 introduced them, and a tree that saved before saves to the same
  bytes. **Attention**: a tree deeper than the stack allowed ended the
  process on 2.3.3 and now saves; the file is valid, but a reader that walks the structure tree
  recursively can fail on it, so do not build a tree deeper than your readers can walk (ISO 32000-2
  Annex C, Table C.1, "Nested objects").
- **A whole number outside the 32-bit range is written as a real token, not an integer token
  (#639).** `PdfReal`, every `PdfCanvas` operand, and the numbers in the AcroForm appearance
  streams and `/DA` strings all wrote `2147483648` for 2147483648.0. ISO 32000-1, Table C.1 gives
  2,147,483,647 as the largest integer (ISO 32000-2, Table C.1 says only that integers "can often
  be expressed within 32 bits"), and ISO 19005-2, 6.1.13 fails a PDF/A file with an integer outside
  that range. From 2^63 up, `qpdf --check` reported "overflow/underflow converting
  9223372036854780000 to 64-bit integer" and treated the object as null, so a link annotation or a
  content stream was dropped. One internal formatter now formats all three, and when the rounded
  text has no decimal point and is not a 32-bit integer it appends `.0`. **Deliberate output
  change:** 2147483648 is written as `2147483648.0`, -2147483649 as `-2147483649.0` and 3e9 as
  `3000000000.0`; 2147483647, -2147483648, 3, 0.5 and `-0` keep their 2.3.3 bytes, and so does
  every document that holds no such number. `SaveDecrypted` writes a read-back real of that size
  the same way. A magnitude above 3.403 × 10^38 is now a valid real token, but it is still outside
  the real range of ISO 19005-2, 6.1.13, so the XML documentation of `PdfReal`, `PdfCanvas`,
  `PdfRectangle` and the destination coordinates of links and outline entries says not to pass it.
- **`AddTextField`, `AddCheckBox`, `AddChoiceField`, `AddRadioButtonGroup` and `AddPushButton` write
  names, values, options and captions as PDF text strings (#641).** The field dictionary used its
  own encoder: a string with no character above U+00FF became Latin-1 bytes, which a reader
  decodes differently where PDFDocEncoding differs (ISO 32000-2, Table D.3). **Deliberate output
  change:** a string containing U+0018 to U+001F, U+007F, U+0080 to U+00A0 or U+00AD, or starting
  with U+00FE U+00FF or U+00EF U+00BB U+00BF, is now UTF-16BE with a byte order mark and decodes
  as passed, except that U+001B is written as it stands and a reader takes it for the start of a
  language escape sequence (ISO 32000-2, 7.9.2.2.2), so do not pass it. A lone surrogate is
  written as U+FFFD, where it used to be written alone. Strings with only printable ASCII, U+00A1
  to U+00FF except U+00AD, or U+0000 to U+0017, that do not start with a byte order mark, and
  strings with a character above U+00FF that are well formed, keep their bytes. The appearance stream
  draws WinAnsiEncoding bytes; what it draws for a control character, U+0080 among them, is in the
  entry for #782. The XML documentation lists the exceptions `Save`, `SaveAsync` and
  `PrepareForSigning` raise for a drawn value outside WinAnsiEncoding.

- **An embedded font's ToUnicode map ends every line with a line feed on every operating system
  (#630).** It was written with `StringBuilder.AppendLine`, so on Windows each line ended with a
  carriage return and a line feed, and the same document saved to different bytes on Windows and
  Linux. Deliberate output change: on Windows only, a document with an embedded TrueType or
  OpenType font has a ToUnicode stream with one byte less per line, which is 18 bytes for the text
  `Hello` in DejaVu Sans (398 bytes inflated before, 380 after). The compressed length and every
  later byte offset follow. Linux output is unchanged, and so is a document without an embedded
  font. For a one-page Kernel document that draws `Hello` in DejaVu Sans or in Source Sans 3, with
  the time and identifier pinned, the whole file saved by 2.3.3 on Linux, by this build on Linux
  and by this build on Windows has one SHA-256. A ToUnicode CMap is a stream
  body, so the end-of-line rules of ISO 32000-2:2020, 7.2.3 do not cover it; it follows 9.10.3 and
  9.7.5.4, which point to Adobe Technical Note #5014, and that note calls a CMap file an ASCII text
  file in a subset and extension of PostScript. The PostScript language reference that defines its
  line ends is not held, so this entry does not claim the old form was invalid, and 2.3.3 already
  wrote line feeds on Linux. The build now refuses the framework calls that write or read the
  platform line end (`StringBuilder.AppendLine`, `Environment.NewLine`, `TextWriter.WriteLine`
  and `TextWriter.NewLine`, `Console.WriteLine`, the parameterless `String.ReplaceLineEndings`,
  `File.WriteAllLines` and `File.AppendAllLines`, `XNode.ToString`, and the `Save` overloads of
  `XDocument`, `XElement` and `XmlDocument` that do not take an `XmlWriter`) in every library
  project except the command-line tool. A literal CR LF in a string, an `XmlWriter` that indents
  without setting `NewLineChars`, and any call not on that list are not caught by the build.
- **The Kernel's `DocumentId` summary and `docs/kernel-guide.md` section 9 described the derived
  identifier wrongly (#597).** They said it comes from the page content, which it never did: it
  comes from the title, the producer, the page count and the time. They also said the bytes of two
  identical saves differ, where they depend on when the document is saved.
- **A heading that splits across pages gets its bookmark where it starts (#464).** The split
  piece, on the page where the heading starts, now carries the box it was placed in, so the
  bookmark's `/XYZ` top is where the heading starts instead of the top of the page. Deliberate
  output change: only that top value changes, and only for a heading whose split piece does not
  start at layout y 0. That includes a split piece that starts above y 0, through a negative
  margin, whose top moves from the page height to a value above it. The byte offsets that follow
  the value move with it.

- **`PdfCanvas` refuses NaN and infinity in every operand it writes (#519).** Every content-stream
  operator that writes a number now throws `ArgumentException` for `NaN` or infinity, with the same
  message as `PdfReal`, instead of writing `NaN 0 0 rg`, which is not a PDF number (ISO 32000-2
  7.3.3). `SetFont` and `SetFontByName` check the size before writing the font name, and
  `SetFillAlpha` registers no graphics state for a refused value. The same guard refuses an element
  margin (`Paragraph`, `Heading`, `ListElement`, `TableElement`, `LayoutImage`, `PieChart`) that
  would be written as `NaN` or infinity. **Attention**: a caller that passed a non-finite value to a
  `PdfCanvas` method used to get a file with an invalid content stream and now gets the exception.
  `ParamName` is null where `PdfReal` reports `value`, and the message formats the value with the
  invariant culture, so positive infinity prints `Infinity`. `AppendArc` refuses a
  non-finite centre only when it draws an arc: with a zero radius, a `NaN` or positive-infinite
  radius, or a zero or non-finite sweep, it returns without drawing and without throwing. A negative
  radius, negative infinity included, throws `ArgumentOutOfRangeException` (`radius`).

- **A null name, font or text passed to `PdfCanvas` is refused before anything is written (#843).**
  `BeginMarkedContent`, `SetFillColorSpace`, `SetStrokeColorSpace`, `SetFontByName` and `DoXObject`
  threw `ArgumentNullException` after writing the `/` of the name, which corrupted the next operator
  drawn. `BeginMarkedContent` also used up an MCID, and `SetFontByName` cleared the current font.
  They now throw it before writing or changing anything, with `ParamName` `tag` or `resourceName`.
  `SetFont`, `ShowText` and `ShowTextAligned` threw `NullReferenceException` for a null font or text
  and now throw `ArgumentNullException`. For `ShowTextAligned` that is when a measurable font is
  set; without one it still throws `InvalidOperationException`. A call without a null argument
  writes the same bytes.

- **A non-finite number is mostly not checked before the layout.** An inset, indent, colour channel
  or band height of `NaN` or infinity is accepted by the member that holds it, and the layout runs
  as it did on 2.3.3. The save throws only where the value is written: `PdfCanvas`, and `PdfReal`
  for a bookmark or a link rectangle, throw `ArgumentException`. Otherwise the result depends on the
  content: drawn, wrapped after every word, placed off the page, not drawn, or refused as too tall
  or after 50,000 page continuations. A saved file that lost content this way is kept (#484). A few
  checks run in the layout and name the element, each inside the element's own `Layout` call and in
  document order, so an earlier element that is too tall is reported first: the font size and colour
  of a paragraph run, heading or list item, the font size of a table cell, a line separator's width,
  margins and colour, a table cell's padding, a table's border width when it is not finite, an image
  extent that is zero or not finite, and a `ColSpan` below one. Three run where the value is
  written, because a table or band that is laid out and not drawn writes no invalid token: a table
  cell's text colour, a negative table border width and a running band's font size. These raise
  `InvalidOperationException`. **Attention**: a `catch` of `ArgumentException` around a save does not
  see them. The XML doc of each member says not to pass such a value and that 3.0 refuses it, and
  the diagnostics channel (#607) will report it. The entries below refer to this paragraph.

- **A non-finite colour channel no longer reaches the content stream (#509).** A `ColorRgb` with a
  `NaN` or infinite channel on a text style, running band, table cell or border, line separator or
  pie slice is refused where the colour is written, by `PdfCanvas` with `ArgumentException`, or by
  the layout or the table cell with `InvalidOperationException` for the elements named in the
  paragraph on non-finite numbers. A colour that is never written still saves. A finite channel
  outside 0 to 1 is not refused and is documented as a boundary for 3.0 (#484).

- **A `NaN` or negative-infinity `Document.Margins` inset is no longer written as a token (#502).**
  Where the layout would write the value, the canvas refuses it with `ArgumentException`; otherwise
  the document saves as on 2.3.3. Positive infinity is still refused by the existing margin sum
  check (`ArgumentException`, parameter `margins`). A finite negative inset is not refused and is
  documented as a boundary for 3.0.

- **A footer at negative infinity no longer saves invalid output (#520).** A footer with
  `Height = double.NegativeInfinity` saved `NaN` in a text matrix; `PdfCanvas` now refuses it with
  `ArgumentException`. Other non-finite heights behave as on 2.3.3.

- **A `NaN` or negative-infinity `ListElement.Indent` no longer reaches the content stream (#532).**
  Where a nested child's marker, or a flat item whose longest word does not fit beside its marker,
  takes the indent as its left inset, `PdfCanvas` refuses the value with `ArgumentException`. A
  flat list whose items fit saves with negative infinity, and an empty list saves with either value.
  A finite negative indent still renders.

- **A negative line width is refused (#557).** ISO 32000-2, 8.4.3.2 requires a non-negative line
  width, and `LineSeparator.LineWidth` and `TableElement.BorderWidth` wrote `-3 w`. A negative
  `LineWidth` is now refused when the separator is laid out, and a negative `BorderWidth` where a
  cell border is drawn, each with `InvalidOperationException` naming the element, the width and the
  clause. Zero is accepted. **Attention**: a negative `LineWidth` or `BorderWidth` saved on 2.3.3
  and now throws.

- **Pie slice totals, pie start angles and explicit table widths no longer overflow into wrong
  output (#546).** A `PieChart.StartAngle` of 1e12 or more in magnitude is reduced to a turn with an
  exact remainder before any sweep is added, so wedges no longer overlap or collapse; a smaller
  angle is unchanged. Slice totals that sum to infinity still save with an empty chart, and explicit
  column widths that sum to infinity still save with every explicit column at width 0, as on 2.3.3.
  An auto column keeps its content width, and cells that start at the same x are drawn on top of
  one another. `PieChart.Slices` and `ColWidths` say not to pass them, and 3.0
  refuses them (#484).

- **Justified text in a standard-14 font reaches the right edge, and a multi-style line no longer
  overprints (#548, #555).** The word spacing was divided by a count that included both neighbours
  of every space, so half the slack was distributed. It is now divided by the number of spaces the
  line draws. Each fragment on a line with more than one `TextStyle` starts where the previous one
  is drawn to end, and a `LinkUri` rectangle covers the drawn position and width. This is a
  deliberate output change for justified standard-14 text; a line that is not justified is
  unchanged. A justified line that holds `Symbol` or `ZapfDingbats` text keeps the old divisor,
  because those fonts measure every glyph as zero (#470).

- **The last item a list draws on a page keeps all its lines (#556).** `ListRenderer.Draw` offered
  the last item on a page a height one rounding step short of the layout pass, so its last line was
  dropped. The draw pass now offers the height the layout pass recorded. This is a deliberate output
  change: a list item that lost a line on 2.3.3 draws it.

- **A null argument is refused by the call that took it, with `ArgumentNullException` (#523, #531,
  #547).** Across the Kernel object model and Layout's element types, a null that 2.3.3 stored and
  later dereferenced as `NullReferenceException` from `Save` or a renderer is refused by the call
  that took it, naming the parameter, and a null inside a sequence names its index. The XML doc of
  each member lists what it refuses. Where 2.3.3 stored the null and failed only when it was used,
  the null is stored again and refused at that point, so a shape that saved still saves (#484); the
  member says not to pass it and that 3.0 refuses it at the call. **Attention**: code that caught
  the later `NullReferenceException` now gets `ArgumentNullException`.
  `new Paragraph((IEnumerable<TextRun>)null)` reports `ParamName` `runs` where it reported `source`.

- **An embedded font handle from another `Document` is refused when the saving document defines no
  font under its resource name (#544).** A handle's resource name (`TT1`) is local to the document
  that issued it, so a foreign handle wrote a page naming a font its resources did not define, or
  quietly used a different font of the same name. `PdfDocument.Save`, `SaveAsync` and
  `PrepareForSigning` now throw `ArgumentException` (parameter `handle`) before anything is written,
  and the registering call never does, because a later `UseTrueTypeFont` call may define the name.
  When the saving document defines that name with the same font program, the glyphs the foreign
  handle registered are now added to the subset, so its text extracts correctly; this is a
  deliberate output change. **Attention**: a foreign handle whose name the saving document defines
  for a different font program still saves with that font's glyphs, and nothing reports it yet
  (#607). The rule is stated once, on `PdfDocument.RegisterEmbeddedFontUsage`, which also says not to
  pass a foreign handle and that 3.0 refuses it.

- **A cycle in a structure tree, array, dictionary or stream is refused instead of overflowing the
  stack (#521).** `PdfArray.WriteTo`, `PdfDictionary.WriteTo` and the stream `WriteTo` throw
  `InvalidOperationException` for a container that contains itself, and `Save` does for a tagged
  document whose structure tree reaches a cyclic `PdfStructElem`. `PdfStructElem.AddChild` still
  accepts such a child, and an untagged document saves as before. A deep acyclic structure and an
  object placed twice side by side are not cycles. **Attention**: these cases ended the process
  with `StackOverflowException` on 2.3.3. `ListItem.AddChild` is unchanged and is closed with #483.

- **A `Document` that failed to save no longer silently appends a second layout on the next save
  (#530).** Save checks that do not depend on the layout now run before it: a null destination, a
  disposed document, an unwritable stream, `UseObjectStreams` with `Encrypt`, a PDF/A conformance
  with `Encrypt`, `Encrypt` with `Sign`, a negative `SignaturePage`, and an
  `EstimatedSignatureSizeBytes` that is negative or above 536,870,894. `PdfDocument.SaveAsync` and
  `DocumentRenderer.Render` check the destination first too; `Render` does not for a linearized
  kernel document, and `SaveAsync` still does. A refusal at one of these leaves the
  document untouched, and a retry saves it once; 2.3.3 laid it out a second time and wrote doubled
  pages, a deliberate output change. A save that throws once its layout has started, including a
  `SaveAsync` cancelled after the layout, leaves the document unusable, and every later save throws
  `InvalidOperationException` asking for a new `Document`. A call with two or more defects is
  refused as before, but which defect's exception is reported may differ from 2.3.3: a save
  precondition is reported before a layout defect, and an already-cancelled token before both. In a
  document with nothing added the page geometry and bands are checked before the preconditions,
  but not before the token. The path checks of `SaveAsync(string)` are the exception: they run at
  the open, before the token is looked at.
  **Attention**: retrying the same `Document` after a failed layout used to save, with pages doubled
  or lines broken at the first attempt's width, and now throws; build a new `Document`.
  **Attention**: a linearized `PdfDocument.Save` or `DocumentRenderer.Render` does not check the
  destination up front. The document is serialised in memory and the stream's own `Write` decides,
  as on 2.3.3, so whatever the stream's own `Write` throws, for example `ObjectDisposedException`
  for a closed `MemoryStream` and `NotSupportedException` for a read-only one, comes after
  serialisation, the document counts as written, and a retry throws
  `InvalidOperationException`. A non-linearized `Save` to a stream that cannot be written to
  reports `destination` where it reported `stream`.
  **Attention**: a bad `EstimatedSignatureSizeBytes` throws `ArgumentOutOfRangeException` with
  `ParamName` `options` before any page is added, where 2.3.3 threw it with `ParamName` `count`, or
  threw `OutOfMemoryException` for sizes up to 2^30 - 1.

- **A failed `Save(string)` or `SaveAsync(string)` no longer destroys the file that was already
  there (#508).** Both used to truncate the path before the layout ran. They now open the target
  first without emptying it, build the PDF in memory, and empty the file and copy the bytes in only
  once the PDF is built. A failure at layout or while building the PDF leaves the previous file
  unchanged and creates nothing at a new path. The file is rewritten in place, so permissions,
  owner, hard links and symbolic links are kept, and a failed save deletes only a file it created.
  **Attention**: the final copy is not atomic. A full disk, a crash or a cancellation during it can
  leave the file truncated or incomplete. The PDF is held in memory until it is copied, which
  2.3.3's `Save(string)` did not do; pass a `FileStream` to `Save(Stream)` to avoid that. The file
  is held open with `FileShare.None` until the save returns, an advisory lock on Linux and macOS.

- **`Jbig2ImageLoader` embeds the first page of a multi-page stream (#570).** A PDF image is one
  page, so the loader embeds the page the first page-information segment names, with the segments
  of no page, under `Passthrough` and `DecodeToRaster`. This is a deliberate output change:
  `Passthrough` embedded every page's segments and `DecodeToRaster` composited every page into one
  raster on 2.3.3. A segment of unknown length is dropped under `Passthrough`, as on 2.3.3, and
  ends what is read of the stream; nothing reports it yet (#607). Do not pass a multi-page stream;
  3.0 refuses it. **Attention**: only the 8-byte ID string is stripped, as on 2.3.3, so a file with
  the T.88 Annex D file header whose bytes after the ID string do not read as segments throws
  `InvalidDataException` in both modes. `DecodeToRaster` stores the decoded bits unchanged as
  `/DeviceGray`, while T.88 (5.6, NOTE 1) gives 1 as black, so its raster renders as a negative, as
  on 2.3.3. `Jbig2ImageLoader.Load(bytes, null)` throws `ArgumentNullException` (`options`) where it
  threw `NullReferenceException`.

- **A paragraph no longer wraps at U+202F NARROW NO-BREAK SPACE or U+2007 FIGURE SPACE (#562).**
  With U+00A0 these are the white-space characters in UAX #14's GL class, but only U+00A0 was kept,
  so `Pourquoi ?` could wrap before the `?`. Paragraphs, headings and list items now treat all three
  as part of a word; tables are unchanged. This is a deliberate output change: standard-14 text
  shows U+202F and U+2007 as a U+00A0 space with no `TextEncodingWarning`, where it drew `?` with
  one, in paragraphs, table cells and bands, and an embedded font that lacks the glyph for U+202F
  falls back to the glyph of U+00A0, then of a plain space, instead of glyph 0, the missing-glyph
  box. **Attention**: the fallback space is as wide as U+00A0, wider than a real narrow space.
- **`ReconstructionAllocationTests` no longer fails on a stray allocation on the measuring thread
  (test-only change).** `Open_WithReconstruction_OffCostsTheSameForAnyRun` compared two single
  `GC.GetAllocatedBytesForCurrentThread` readings for exact equality and failed on CI's Linux runner
  (net10.0) with 1520 against 8808 bytes. With reconstruction off, `PdfReader.Open` costs the same
  for a 512-byte and a 262,144-byte run, but the figure the runtime adds on the thread is not
  constant: in 3,000 readings on one machine it took three values (744, 912 and 936 bytes)
  and, once, 17,320. The class's `Measure` helper now takes the minimum of five runs after its
  warm-up run, and this test alternates the two inputs so that a step between values cannot fall
  between their readings. Every ceiling and bound is unchanged. Copying the input when
  reconstruction is off still fails the control test. No shipped package changes.

- **`PdfReader.Open` with `AllowReconstruction = true` no longer allocates hundreds of megabytes on a
  short run of `[` (#610).** The reconstruction walk resumes one byte after a failed construct (two bytes
  after a failed `<<`, and just after `obj` for a failed `N G obj` header), so a run of `[` starts a
  fresh parse at every byte, and each parse failed by an exception raised at nesting depth 257 and
  unwound through every level. On v2.3.3 that cost about 72 KB per start and the
  1 MiB work budget, which counts bytes advanced rather than bytes allocated, allowed about 4,000
  starts: 293 MB for a 4 KiB run, about 304 MB for runs from 8 KiB to 64 KiB, and 609 MB at 256 KiB
  (measured on net10.0, Release, one `Open` call after a warm-up call). The same files now allocate
  592 KB, 591 KB and 1.18 MB. Allocation per failed start was already proportional to the bytes the
  walk advanced; what changed is the constant, from about 280 bytes allocated per byte advanced (293
  MB over the 1 MiB budget) to about 0.56 for a run of `[`. The
  walk now parses in a scan mode that recognises a construct without building anything (no integer,
  name or container) and reports a malformed one by return value, at the same position and with the
  same charge; only a span it accepts is parsed again, once, by the ordinary parser. The shapes that
  carry a leaf at every nesting level improve the most: `[1[1...` at 4 KiB went from 192 MB to 297 KB
  and at 256 KiB from 414 MB to 592 KB. Which files open, what they open to, and which refuse
  (including the "could not scan the file within its cost budget" refusal) are unchanged. Runs of
  `<<` still cost about 72 bytes per input byte, the objects each failed start constructs, down from
  about 416. Reconstruction's last-resort catalog search had the same cost: it parsed every
  object-stream member, so a 117 KB file whose members all point at a run of `[` allocated 1.2 GB on
  v2.3.3 and now allocates 4.5 MB, and 4,000 members pointing at one 4,000-element array (35 KB)
  allocated 1.16 GB and now allocate 1.09 MB. The search keeps only a dictionary whose own `/Type`
  is `/Catalog`, so it now decides that from the member's top-level keys without building any
  nested value, and builds only a member that is one. A member that is not a dictionary, is
  malformed, or is a dictionary of another type is no longer built, and each distinct member
  offset is looked at once. A dictionary that nests a 50,000-element array at each of 255 levels
  (1,323 bytes of FlateDecode data, one member per level) allocated 989.6 MB on v2.3.3, because
  every member was built in full, and now allocates 509 KB. A run of 255 array openers around the
  same array (102 KB, uncompressed) went from 987.6 MB to 243 KB. Which files open, and
  what they open to, are unchanged. `AllowReconstruction` and `ReconstructionBudgetMultiplier` now
  document that the budget bounds bytes advanced, not allocation, and `AllowReconstruction`
  documents which exception a failed reconstruction throws by what the scan found: encryption
  evidence it cannot carry gives `UnsupportedPdfFeatureException`, and every other failure,
  including the budget running out while it verifies an encrypted file's cross-reference streams,
  gives `InvalidDataException`.

- **The reader parses a broken object stream or object once, however many entries lead to it (#633).**
  Each request for a member of an object stream that failed to load decoded the container again:
  1,000 members behind a bad header pair in a 4 MiB Flate body allocated 21 GB from a 12.8 KB file.
  Cross-reference entries under other numbers that pointed at one object, valid or not, parsed it
  once each. The reader now keeps the failure of a container, of an object-stream member and of an
  object, and the object number an object's header names. Container numbers that lead to the same
  object stream share one decoded body. Values, `null` answers, exception types, messages and
  diagnostics are unchanged.

  Some repeats remain, as in 2.3.3:
  - A load in which the reference depth cap or a cycle guard fired is run again on every request. A
    `/Length` that names a second cross-reference entry for its own object is one such case, and
    with it 100 members behind a bad header still decode a 4 MiB body 100 times.
  - A container that is decrypted with RC4 or AES-128 is loaded once for each generation its
    cross-reference entries give it, because the generation is part of the key.
  - Members that share or overlap one value that parses are parsed once per member.
- **With `UseObjectStreams`, an index above 65535 in an object stream is written whole (#887).** The
  third field of a cross-reference stream entry was two bytes and a larger value was cut to fit, so
  in a file with more than 65,536 objects in its object stream the index of each later object
  restarted at 0. `qpdf --check` (12.4.2) reported nothing on such a file, while poppler's
  `pdfinfo -struct` read none of the `P` elements of a document with 66,000 of them. The field is
  now 3 bytes when an index needs it, and 4 above 16,777,215. A file with at most 65,536 objects in
  its object stream keeps the 2-byte field.
  **Deliberate output change:** the cross-reference stream of a file with more than 65,536 objects
  in its object stream.
- **`GifImageLoader` can place the frame on the logical screen, as an option (#498).** The loader
  decodes the first frame at the frame's own size and reads neither the Logical Screen
  Descriptor's size nor the Image Descriptor's left and top position, so a GIF whose frame covers
  part of a larger screen comes back at a different size and aspect ratio from the one a viewer
  shows. `GifImageLoader.Load(byte[], GifLoadOptions)` with
  `GifLoadOptions.PlaceOnLogicalScreen` set returns the screen's size (GIF89a section 18) with
  the frame at its position (section 20.c.ii and 20.c.iii), and the pixels the frame does not
  cover transparent, through an 8-bit `/SMask` with alpha 0 and black stored under it. The
  Background Color Index (section 18.c.vii) is not used, because it names a colour for the
  uncovered pixels and the transparent answer invents none. The frame is placed when its left or
  top is not 0 or when the screen is wider or taller than the frame; a frame that fills the
  screen from the origin gets no soft mask. **The default does not change:** `Load(byte[])` and
  `Load` with default options return what 2.3.3 returned, byte for byte, for every file that
  loaded on 2.3.3 (3,937 files in a generated corpus, compared by size, pixel and mask hashes
  and refusal message), so Layout documents keep their size. Only the first frame is decoded, as
  before.
- **`GifImageLoader` no longer allocates the raster before the data has been shown to hold it
  (#536's class).** A 42-byte GIF declaring 10,000 x 10,000 is within the 100-million-pixel limit,
  and 2.3.3 allocated the 100,000,000-byte index buffer before refusing it for carrying 4 pixels
  (measured with `GC.GetAllocatedBytesForCurrentThread` around `Load`: about 100 MB on 2.3.3 for
  that file, about 27 KB now). The LZW decoder now runs
  once without a buffer, which makes the same refusals with the same messages and counts the
  pixels delivered, and allocates only after the count matches. The result for the files probed
  is unchanged: a 3000 x 3000 file, interlaced and not, decodes to the same bytes on 2.3.3 and
  now, and each short stream probed is refused with the same message. A file that loads pays for
  the counting pass: about 50 KB against about 25 KB for a 2 x 2 frame.
- **`GifEncoder` writes `GIF87a` when it writes only 87a blocks (#499).** It wrote `GIF89a` over a
  Global Color Table, an Image Descriptor, Table Based Image Data and a Trailer, each of which
  lists 87a as its required version, and GIF89a section 17.d.ii says an encoder should use the
  earliest version that defines every block in the stream. This is a deliberate output change:
  byte 4 of every file `GifEncoder.Encode` returns changes from `9` to `7` (`89a` to `87a`); the
  rest of the file is identical. `GifImageLoader` accepts both versions, as before. A later release that
  writes a block needing 89a will write `GIF89a`, so read the version from the file.
- **Embedded fonts can draw characters above U+FFFF: cmap format 12 is read (#595).** The cmap
  parser read formats 0, 4 and 6 only. A font with a format 12 subtable beside its format 4 one
  was read through format 4, which cannot hold a code point above U+FFFF, so every such character
  mapped to glyph 0; a font whose only Unicode subtable was format 12 threw
  `NotSupportedException`. The parser now adds the format 12 subtable on platform 3 / encoding 10
  or platform 0 / encoding 4 (or 10, beside a 16-bit subtable) to the 16-bit subtable it already read. Layout and ordering
  rules are from the OpenType cmap chapter (OpenType 1.9.1, learn.microsoft.com, read 2026-11-19;
  not held under `docs/iso`). Platform 0 / encoding 10 is read beside a 16-bit subtable because real fonts carry it
  (DejaVu Sans does), not because the chapter lists it: its Unicode-platform encoding IDs run 0 to
  6, so a font whose only Unicode subtable is that one is still refused. Measured with DejaVu Sans: U+1F600 drew glyph 0 and its ToUnicode entry read `<0000>
  <D83DDE00>` on 2.3.3, and now draws glyph 5857 with `<16E1> <D83DDE00>`; pdftotext returns the
  emoji from the page and veraPDF accepts the PDF/A-2u build.
  **Deliberate output changes:** (1) a document that draws a code point above U+FFFF from a font
  with a format 12 subtable now uses the real glyph. (2) A code point the 16-bit subtable leaves
  unmapped but format 12 maps now draws its glyph, BMP included. The 16-bit subtable keeps every
  code point it maps, so a code point both map keeps the glyph 2.3.3 drew. Measured on fonts
  built from DejaVu Sans and Source Sans 3: with U+00E9 removed from format 4, U+00E9 drew glyph 0
  and now draws glyph 171; with the Mac format 6 subtable as the 16-bit one, format 12 adds 5,180
  BMP code points for DejaVu Sans and 1,410 for Source Sans 3. Across the 52 fonts of the
  comparison that 2.3.3 loaded, every code point 2.3.3 mapped keeps its glyph. (3) A font whose
  only Unicode subtable is format 12 on platform 3 / encoding 10 or platform 0 / encoding 4 now
  loads, if it passes the checks listed below. A document that draws only BMP text is unchanged
  when the 16-bit subtable covers that text: the inflated stream bodies hash to the same SHA-256
  on 2.3.3 and now, for DejaVu Sans, DejaVu Sans cut to its format 4 subtable, and Source Sans 3.
  **What is refused.** A format 12 subtable is malformed when a group is inverted, ends above
  U+10FFFF, is not after the group before it, maps a glyph ID at or beyond `maxp.numGlyphs` (past
  65535 when the font has no readable `maxp`), or when the group count does not fit the length the
  subtable declares. The OpenType chapter says "character codes that do not correspond to any
  glyph in the font should be mapped to glyph index 0", so a glyph the font lacks is not a
  mapping. A malformed subtable beside a usable 16-bit one is ignored, as 2.3.3 loaded such a
  font. When it is the only Unicode subtable, the font is refused with `NotSupportedException`,
  the type 2.3.3 threw for every such font, with a message naming the rule. A font whose only
  Unicode subtable is format 12 is also checked elsewhere, since it is accepted on the strength of
  a subtable 2.3.3 refused. It is refused with `NotSupportedException` naming the rule when two
  encoding records share a platform, encoding and language, when the records are not sorted by
  them, when a subtable outside the Macintosh platform has a non-zero language field or a format 8, 10, 12 or 13 subtable a non-zero reserved field (the
  cmap chapter's own requirements), when its only format 12 record is platform 0 / encoding
  10, which the chapter does not define, when a composite glyph names a component at or past
  `numGlyphs` (the glyf chapter's component record, walked without decoding outlines), and when
  the composite glyphs form a cycle (the glyf chapter: the graph "must be acyclic"; the walk is
  depth-first with an explicit stack and visits each glyph once, so it is bounded by the glyphs
  and components the font holds). Fonts with
  a usable 16-bit subtable keep 2.3.3's behaviour. Besides those, `head`, `hhea`, `maxp`, `name`, `OS/2`, `post` and `hmtx` must be
  present and long enough, `head.unitsPerEm` must not be 0, every glyph's `loca` range must lie
  inside `glyf`, and a CFF table must parse; any failure is `NotSupportedException` too. Not
  checked: glyph and charstring contents, checksums, and every other value in those tables. **Cost:** groups are sorted and disjoint, so a font maps at most
  1,114,112 code points; a 220-byte subtable of 17 groups over a font with no `maxp` covers
  1,114,095 of them, which allocated 53,889,264 bytes (`GC.GetAllocatedBytesForCurrentThread`,
  net10.0). `GlyphPresenceRule` shares the parser, and looks a character up in the 16-bit subtable
  only, so its findings are those 2.3.3 gave: it skips a font that has no 16-bit subtable. ISO
  32000-2 9.6.5.4 maps a non-symbolic character through the (3,1) subtable when the font has one
  (the (1,0) subtable otherwise) and falls back to the `post` table only when the glyph name has
  no mapping; the rule looks in the 16-bit subtable alone and makes no `post` fallback. With the merged map it raised a width finding for a
  code point only format 12 maps.
- **A raw CRLF, or a raw CR, inside a literal string now reads back as one line feed (#511).** ISO
  32000-2, 7.3.4.2 says an unescaped end-of-line marker in a literal string "shall be treated as a
  byte value of (0Ah), irrespective of whether the end-of-line marker was a CARRIAGE RETURN (0Dh), a
  LINE FEED (0Ah), or both". `PdfObjectParser.DecodeLiteralString` kept both bytes of a CRLF and
  kept a lone CR as 0Dh. A hand-assembled `/Lang (en<CR><LF>)` read back as `65 6E 0D 0A`, and now
  reads `65 6E 0A`. **This changes what the reader returns for such a string**, in strings parsed
  from the objects of an unencrypted file (not its trailer), from an object stream body and from a
  content stream. **Strings stored directly in an encrypted file's objects (ciphertext, `/Encrypt`,
  the trailer) keep their raw bytes; object-stream members and content streams are plaintext and are
  normalised.** Under a `/StrF` other than `/Identity` those strings are ciphertext, or
  key-derivation input (the `/Encrypt` dictionary's `/O`, `/U`, `/OE` and `/UE`, and the trailer
  `/ID`), and a writer that escapes only parentheses and the backslash puts a raw 0Dh in them as
  data; folding it would corrupt the bytes before decryption. **Under `/StrF /Identity` the strings
  are plaintext and are still not normalised, as on 2.3.3**, because the reader decides from the
  presence of `/Encrypt` alone. Folding every string failed to decrypt 28 of 70 AES-256 files that
  carried a raw 0Dh in a string and changed `/Lang` in 13 more; 2.3.3 and this fix opened all of
  them with the same `/Lang` (measurement in the PR). A backslash before the end-of-line marker is
  still a line continuation, and the escapes `\r`, `\n` and the octal forms still produce 0Dh and
  0Ah exactly as written. The added branch throws nothing, so no input that decoded on 2.3.3 stops
  decoding.
- **The two font rules that scan content streams now decode literal strings as the reader does
  (#511).** `CidRangeRule` and `GlyphPresenceRule` each kept a private decoder that stopped at the
  first closing parenthesis, so `(a(b)c)` was read as `a(b`, and that kept a raw CR. Both now call the
  reader's decode, which balances parentheses and applies 7.3.4.2. A string with a nested
  parenthesis pair is therefore checked in full, which can add a finding where 2.3.3 stopped early.
  Measured: a temporary check that compared the old and new decode of every string these two rules
  saw found no difference across the 1,379 Conformance tests on net10.0 with the oracles enabled, so
  none of their verdicts changed there; only the new synthetic strings differ. With this, the strings the
  conformance rules inspect go through the same decode as the reader's.
- **After a first parse failure, the reader refuses an array or dictionary that does not parse
  without building it (#617).** Such a value was built up to the point of failure and then
  abandoned by an exception that passed through every nesting level, on every request that was not
  answered from a kept result. A value nested past 256 levels cost about 75 KB that way. Members at
  different offsets of one long run of `[`, and separate objects that each hold such a run, each
  paid that. Once a parse in a document has failed, the reader checks an array or a dictionary
  before building it wherever it resolves a plain object, an object-stream member, or an object
  stream's dictionary and header, and throws once. The first failing value costs what it did. For
  1,000 distinct objects of 300 `[` each, a request allocated 75,151 bytes and now allocates 1,504
  on average, the first included; for 1,000 object-stream members at different offsets of one run,
  75,031 and now 1,376. A damaged object-stream header of 300 `[` costs about 3 KB, and about
  70 KB in a Flate stream, most of it the decoder's 64 KiB read buffer. The body of an object
  stream, the header pairs read before the fault, and a value whose fault comes after its array or
  dictionary still cost what they hold. Values, `null` answers, exception types, messages and
  diagnostics are unchanged. Content-stream operands and the cross-reference parsers are unchanged.

  No parser is set to check a value before building it until a parse in the document has failed.
  After a failure, a value that does parse is read twice. Each refusal still reaches the caller as
  an exception, and the time to reach it still grows with how far into the value the fault lies.
- **Object-stream members written with nothing between them are read as separate values (#846).**
  ISO 32000-2, 7.5.7 allows it: NOTE 7 says that earlier editions were wrong to require white
  space. The reader read on from a member's offset, so `1`, `2` and `3` written as `123` gave 123,
  23 and 3 with no error, and `null` directly before `true` was refused. A member that runs past
  the next member's offset, or fails, is now read from its own bytes if the whole stream bears the
  offsets out: they are strictly increasing and inside the stream, and the bytes of every member
  hold exactly one object. A stream that does not pass reads as before, and one whose members are
  separated is not checked. Where the offsets split what used to be read as one number or one name,
  as in `12345` or `/F1` with members at 0 and 2, the first member is now 12 or `/F`.
- **The content-stream scan behind the PDF/UA font rules now reads a raw end-of-line marker in a
  string as one line feed (#511).** `ContentStreamUsage` decodes the strings of `Tj`, `TJ`, `'` and
  `"` and those in an inline `BDC` property dictionary through the reader's literal-string decode,
  so a raw CR now reads as 0Ah and a raw CRLF as one 0Ah (ISO 32000-2, 7.3.4.2), where 2.3.3 kept
  the 0Dh. **This is a deliberate change to what those rules are given.** The text-show bytes feed
  `UaGlyphPresence`, `UaGlyphWidth`, `UaNotdefGlyph`, `UaToUnicodeCharMapping`, `UaFontEmbedding`
  and `UaToUnicodeForbidden`, so a string that holds a raw CR is now checked as code 0Ah where it
  was checked as code 0Dh. The `BDC` strings reach only a null test (`UaMarkedContentLang` asks
  whether `/Lang`, `/ActualText` or `/Alt` is present), so no verdict depends on their value.
  Measured as the two font rules were: a temporary check that compared the old and new decode of
  every literal string this scan decoded in the Conformance tests on net10.0 with the oracles
  enabled found no difference except in the new tests' own strings, so no verdict in that suite
  changed. Four tests pin the change, and they fail when the decode is told not to fold the marker.
- **A `/Lang` tag ending in a line feed is now reported by both language rules (#507).** The
  patterns of `A2aLangSyntaxRule` (6.7.4-1) and `UaLangSyntaxRule` (7.2-29) ended in `$`, which in
  .NET also matches before a single trailing newline, where the ECMAScript predicate the rules cite
  asserts end of input. They now end in `\z`. **A preflight that passed on 2.3.3 can now report a
  failure**: a file whose `/Lang` is `(en\012)`, or has a raw line feed before the closing
  parenthesis, was accepted on 2.3.3 and is now reported, as veraPDF 1.30.2 and 1.30.4 did all
  along. A raw CR or CRLF there already fired on 2.3.3, because the reader kept the CR in the tag;
  the #511 fix would have turned those two forms into false accepts without this change, which is
  why the two ship together. This is a new finding on non-compliant input; preflight reports
  compliance and neither produces nor refuses a document. Row D6 is removed from
  `docs/conformance-divergences.md`, since the divergence it recorded is gone. The other `Regex`
  fields in `src/` are the three XMP value patterns, whose input is trimmed before the match, so a
  trailing newline never reaches them.
- **An XMP `Real` value can no longer take seconds to check (#506).** `PropertyValueTypeRule`'s
  real-number pattern split a run of digits between `\d+` and `\d*` at every position when no
  decimal point was present, so a failing match was quadratic in the length of the run, with no
  match timeout, on a string taken from the file's own XMP packet (the file also chooses that the
  property is a `Real`). On the probe build of 2.3.3, 32,000 digits followed by `!` took 15.5 s, and
  16,000 digits, an `e`, 16,000 more digits and `!` took 4.5 s. The pattern is now
  `^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?$`, which cannot split a digit run, and runs with
  `RegexOptions.NonBacktracking`. A test enumerates every string of up to seven characters over
  eight tokens (a digit, the point, both exponent letters, both signs, a character the grammar never
  accepts, and ARABIC-INDIC DIGIT THREE, which `\d` matches) and finds the new pattern agrees with
  the old on all 2,396,745 of them. No verdict changes. The date and integer patterns are linear and
  unchanged; no other `Regex` exists in `src/`.
- **A signer's name, reason, location and contact are no longer transliterated into Latin-1
  (#524).** `PdfDocument.PrepareForSigning` and `Sign` wrote `/Name`, `/Reason`, `/Location` and
  `/ContactInfo`, and `SetPdfAOutputIntent` and `UseCmykOutputIntent` wrote
  `/OutputConditionIdentifier` and `/Info`, with `Encoding.Latin1.GetBytes`, whose fallback rewrites
  a character it cannot hold into a look-alike and reports nothing: a name with U+0141 was signed as
  the same name with `L`, an em dash as `-`, a euro sign or CJK character as `?`. ISO 32000-2 types
  these entries as text strings (Tables 255 and 401). A value made only of U+0020 to U+007E, U+00A1
  to U+00FF except U+00AD, and U+0000 to U+0017 keeps its one-byte form, unless it begins with
  U+00FE U+00FF or U+00EF U+00BB U+00BF. Any other value is now written as UTF-16BE with a byte
  order mark. **Deliberate output changes**, each measured on the 2.3.3 build and this one: a value
  with a character above U+00FF now keeps it (`/Name` for the U+0141 example is `FE FF 01 41 00 75
  ...` where it was `4C 75 ...`); a value with U+0080 to U+00A0, U+00AD, U+0018 to U+001F or U+007F,
  where PDFDocEncoding gives the byte another character or none, is now UTF-16BE where it was a
  single byte that a reader shows as another character (0xA0 is the euro sign in PDFDocEncoding); a
  value starting with the bytes of a byte order mark takes the UTF-16BE form; and a lone surrogate,
  which was `?`, is now U+FFFD. Printable ASCII and U+00A1 to U+00FF except U+00AD are
  byte-identical to 2.3.3, and none of the 13 values probed fails to sign. U+001B is written as it
  stands and a reader takes it for a language escape; the documentation says not to pass it.
  The AcroForm field text strings are changed separately (#641). The public XML
  documentation on the four signing properties and the output-intent methods now says all this, and
  replaces the sentence that described the best-fit substitution as the behaviour.
- **`ExternalToolTests.TryRun_CapturesOutputLargerThanTheOsPipeBuffer` no longer times out on a
  loaded machine (test-only change).** Its child was a 20,000-iteration shell echo loop, which hit
  the 30 s limit several times on a loaded Windows machine while passing alone. The child now copies
  a temporary file of about 400KB with `cmd.exe /c type` (`/bin/cat` elsewhere), so the output still
  exceeds the 64KB pipe buffer but the child does almost no work. The test also asserts the
  captured stdout equals the file's content. Moving the drain after `WaitForExit` in
  `ExternalTool.TryRun` still fails the test by timeout. No shipped package changes.

- **Cost-bound tests no longer assert on elapsed time (#400, #456).** A `Stopwatch` checked after a
  call returns cannot end a hang, and a 10 s bound fails on a loaded runner: the main CI run for
  1c61fa6 failed `FindingHigh_A4FlateBombPadding_refusesQuickly_viaCostBudget` at 11.79 s, and #400
  records two 10 s `Timeout` cancellations of the #208 encrypt-dictionary pin. Most sites now pin
  something the code decides, or a bound on bytes allocated on the calling thread.
  `PageTreeTests`' deep malformed-ancestor walk drops its clock without a replacement, because a
  quiet per-leaf rescan changes nothing a test can observe without a src hook. A4 flate-bomb padding
  checks the budget's own message and a 5 MiB allocation bound (about 2.15 MB measured when the
  budget works, 42.1 MB when it is charged after the loop), using a 4 MiB bomb against a 1 MiB decode
  cap instead of 600 MiB. PNG zlib bombs bound `Load` at 256 KiB (91,224 bytes measured, 10.5 MB when
  the cap is checked after the loop). `PdfDictionary` gains an internal `IsIndexed`, so the #208
  tests assert that the index exists and that `ShallowCopy` carries it, and an entry-swap check
  shows that `TryGet` follows the index and does not scan. The `ManyStreamsWithNoEol` parser test
  ends with one well-formed stream, so a scan that skips EOL-less terminators returns a wrong body.
  The parser, reader and content-interpreter fuzz targets check a per-sample allocation ceiling
  that scales with input length, so CsCheck's seed still prints; the lexer target drops its clock
  and keeps its token-count bound. The Layout cap tests use
  renderers that fail by name after 200,004 `Layout` calls. Remaining `Timeout` values are 300 s hang
  guards, except the `EncryptDictionaryDenialOfServiceTests` pin sized in #456. No public API changes.

- **`BmpImageLoader` checks that the pixel data is present before it allocates the raster (#536).**
  The 8- and 24-bit paths sized the output from the declared dimensions first, so a 1,079-byte file
  declaring 10,000 by 10,000 allocated about 300 MB on the calling thread before refusing. It now
  allocates under 2 KB before the same refusal, with the same exception type and message. The
  32-bit path already checked first. Every file that loaded before loads the same way.

- **A 32-bit `BI_RGB` BMP no longer loads fully transparent (#535).** This is a deliberate output
  change. `BmpImageLoader` read the fourth byte of each pixel as alpha and emitted a soft mask
  whenever any byte was not 255. In the only 32-bit variant it accepts, `BI_RGB` with a 40-byte
  header, Microsoft's `BITMAPINFOHEADER` reference says of that byte "The high byte in each DWORD is
  not used", and writers commonly leave it at zero. A 4 by 4 file with the byte at 0 or 128 came
  back with a soft mask of all 0s or all 128s; at 255 it had none. The byte is now ignored and no
  soft mask is emitted, so such a file loads opaque with its colours unchanged. A file whose writer
  stored real transparency there loses it: alpha lives in `BI_BITFIELDS`, `BI_ALPHABITFIELDS` and
  the V4 and V5 headers, which this loader still refuses with `NotSupportedException`.

- **`BmpImageLoader` loads a valid 8-bit BMP with a short palette (#533).** The loader never read
  `biClrUsed` and demanded `54 + 256 * 4` bytes, so a conforming file declaring 4 or 16 entries
  (86 and 134 bytes for a 4 by 4 image) was refused with "BMP file is truncated", which is not
  what was wrong with it. It now reads the field, treats 0 as 256, caps it at 256 before
  multiplying, and requires `54 + entries * 4` bytes. A file of 1,078 bytes or more loads exactly
  as before, indexing the table as 256 entries whatever `biClrUsed` says. An 8-bit file under
  1,078 bytes, which 2.3.3 always refused, loads only if its header conforms: `biPlanes` is 1, both
  reserved words are zero, `biWidth` is positive, `bfSize` equals the file length, `biSizeImage` is
  zero or between the pixel data the header implies and the bytes the file holds from `bfOffBits`,
  and `biClrImportant` is zero or no more than the entries in use. It is also held to the entries
  it declares, so a pixel pointing past them, or pixel data starting inside the palette, is
  refused. Every refusal is still an `InvalidDataException`. A 24-bit or 32-bit file is never held
  to these fields, whatever its size.

- **`TiffImageLoader` refuses an unusable `ColorMap` with `InvalidDataException` (#512, #534).**
  A `ColorMap` whose value field is a negative offset threw `IndexOutOfRangeException` when the
  offset plus twice the count stayed inside the file, after allocating `new ushort[count]` from the
  tag: about 1 GB for a count of 500,000,000 and about 2 GB for 1,073,741,823. A negative offset
  whose sum ran past the end was already an `InvalidDataException`. A nonzero count with a negative
  offset is now refused before the allocation. A palette image whose `ColorMap` is empty threw the
  same exception from the palette expansion, with no negative value in the file, and is now
  refused as an empty map. The map is expanded only under Compression 1, 5 and 32773, so the
  empty-map refusal applies only there, and under Compression 2, 3, 4 and 7 the file loads as
  before. The tag is read under every compression, so the negative-offset and past-the-end
  refusals apply to all of them. A directory offset or a scalar tag's value offset near `int.MaxValue` also threw the
  exception, because the bounds sum wrapped, and is refused too. Nothing that loaded before is
  refused: a count of zero loads with a negative offset or with an offset inside the file (an
  offset past the end was already refused) unless the empty map is refused as above, and one or
  two entries still load. The XML documentation no longer lists `IndexOutOfRangeException`. No public API
  changes.

- **`TiffImageLoader` checks uncompressed strips before it allocates the raster (#536).** The
  loader sized its buffer from the header and then read the strips, so a 114-byte file declaring a
  10,000 by 10,000 image of four 16-bit samples allocated about 800 MB before it was refused. For
  Compression 1 the strip list is now checked first, chunky and planar, with the same checks in
  the same order, so that file allocates under 2 KB and raises the same exception. A file of
  one-row strips with one strip present went from about 300 MB to under 2 KB. PackBits and LZW
  strips are not pre-checked, because their output is not bounded by their input and 2.3.3 loaded
  a PackBits strip that decodes short, zero-filling the rest. A 4-byte LZW strip on a 10,000 by
  10,000 RGB header still allocates about 600 MB before it is refused.

- **A null `options` to `TiffImageLoader.Load(byte[], ImageLoadOptions)` raises
  `ArgumentNullException` where it is read (#534).** The argument was dereferenced in three
  places only, a Group 3 CCITT strip and the 16-bit greyscale and RGB(A) builders, so a null
  loaded most files and threw `NullReferenceException` on those. The three reads now throw
  `ArgumentNullException` with `ParamName` `options`; every file that loaded with a null on 2.3.3
  (8-bit, palette, Group 4, JPEG) still does. The exception type on the refused paths is the only
  change. The XML documentation says 3.0 will refuse a null for every file.

- **A null `options` to `PngImageLoader.Load(byte[], ImageLoadOptions)` raises
  `ArgumentNullException` on a 16-bit image (#867).** It raised `NullReferenceException`. Any other
  PNG loads with a null as before.

- **The JPEG-strip size boundary is documented, not changed (#505).** `JpegImageLoader` and
  `TiffImageLoader` pass a JPEG through without checking its frame-header size against the
  100,000,000-pixel limit, and `TiffImageLoader` does not compare it with `ImageWidth` and
  `ImageLength`. Measured on 2.3.3 and kept: a 65535 by 65535 JPEG loads, the same strip in an 8
  by 8 TIFF loads as 65535 by 65535, and an 8 by 8 TIFF over a 16 by 16 strip loads as 16 by 16.
  The XML documentation now describes this once per loader, with a "Do not pass" paragraph naming
  3.0 as the release that refuses all three. Three tests pin the shapes with exact dimensions.
  No behaviour changes.
- **Two runs with no separating character between them are one word, not two (#590).** A `Paragraph`
  built from several runs drew a space at every run boundary, so the runs `astro` and `logie` came
  out as `astro logie`, and `Instellingen` followed by `.` as `Instellingen .`. A boundary now draws
  a space only where the text has one: a space, tab, line break or other white-space character,
  except the three no-break spaces U+00A0, U+202F and U+2007, at the end of one run or the start of
  the next. Without one, the runs hold one word, drawn with nothing between the pieces, wrapped as
  a unit, and cut at a character when it is wider than the line. The no-break spaces are characters
  of the word, so a run ending in U+00A0 followed by a run starting with `b` is one word. An empty
  run adds nothing, so it no longer separates its neighbours. Line breaks are still read per run: a
  carriage return ending one run and a line feed starting the next are two breaks, as before. The
  pieces of one word that share one `TextStyle` instance are measured and drawn as one piece, so a
  word split between runs of one instance is drawn as the same word in a single run. Pieces whose
  styles are equal copies stay separate fragments, so their bytes differ though the glyph positions
  match. A link run inside a word covers its own text, without the space it used to take. A
  surrogate pair split between two runs that share one style instance is joined and saves, where
  2.3.3 threw `ArgumentException` for an embedded font; a pair split between runs of different
  instances still throws. Deliberate output change: a document changes only if it holds a paragraph
  with at least one such boundary, which only a caller building a paragraph from two or more runs can
  produce. In a changed document the paragraph can take another number of lines, so what follows it
  can move, including to another page. Headings, list items, table cells and single-run paragraphs
  keep their bytes. For the issue's example, `pdftotext -raw` and the library's own reader now
  extract `Open Instellingen. Daarna astrologie en (vet).`, where `pdftotext -raw` gave
  `Open Instellingen . Daarna astro logie en ( vet ).`. **Attention:** a caller that split one word
  across runs and relied on the inserted space now gets the words joined. To keep a space, put it in
  the text of one of the runs.
- **In a tagged document, the last word of a line has a space after it in the text (#588).** The
  space at a line end, a line break or the end of an element was missing from the show string, so a
  reader of the character stream ran the two words together (ISO 32000-1, 14.8.2.5; ISO 32000-2,
  14.8.2.6.2; ISO 19005-2, 6.7.3.2). Each word of a justified line in an embedded font now has its
  space in its own string. This covers paragraphs, headings, list items and their text markers,
  captions, note blocks, contents and index entries, table cells and `Preformatted` lines.
  **Deliberate output change:** tagged files that hold such text, that is files with `Tagged = true`
  or a PDF/A-2a or PDF/UA-1 claim. A file whose text is all in artifacts does not change. A stored
  hash or a byte comparison of a file that changes has to be recorded again. The content streams
  change, and where an added or moved space is drawn in a fallback font, or in a font that had shown
  no space before, which a run in a cell or a `Preformatted` block can use, that font's subset,
  widths and ToUnicode map can change too. `ExtractText` of `VellumPdf.Reader` returns the added
  space for text in a Standard 14 font, also at the end of a line. Lines, pages and positions are
  unchanged, and so is an untagged file. Running bands, and an `AnchoredBlock` with `IsArtifact`
  set, are artifacts and get no space. A word cut over two lines gets no space at the cut, and a
  `Preformatted` line that the wrap cuts inside a word gets none. A drawn `Preformatted` line that
  is not cut ends in a space; one that ends in spaces of its own is written as before. An added
  space stands in the word's own string when the font of the word's last character has a space
  glyph. Otherwise it is a string of the first font of the style that has one, and where none has
  one it is not written. Under PDF/A-2a, a word whose space would start the next string has it in
  its own string too: in a table cell built from runs (other than before a run with `ActualText`),
  inside a line after a word in a fallback font, and in a `Preformatted` line that the wrap, or the
  split into strings of 4,096 Unicode scalars, cuts just before the space. The text after it is
  placed where it was (ISO 19005-2, 6.7.3.2). Other files keep that space where it was. A run of a
  cell that was one moved space is no longer drawn: its `Tf` and colour go with it, the font
  resource of a page where no other text uses that font, and any `UnembeddedFont` report that only
  its `Tf` made. Three limits remain under PDF/A-2a. A word whose last character's font has no space
  glyph has its space in a string of another font, or none. A no-break space joins two words, so we
  do not read it as the end of a word. In a table cell, a run with `ActualText` that starts with the
  space keeps it in its own sequence (#938). Another wide space, such as U+2003, that starts the
  next string stays there, for example in a table cell (#938).
- **A table whose every row is a header saves (#488).** The repeatable header is the leading run of
  header rows only when a row that is not a header follows it. A table with no such row has no
  header to repeat, so its rows are laid out and drawn as the body, each once and in order, and it
  splits between rows like any other. On 2.3.3 a table of one, two or three header rows, or of
  thirty, threw `InvalidOperationException` ("An element is too tall to fit on a single page") from
  `Save` on a page of any size, because the header run covered every row and nothing was left to
  fit. A cell of those rows that holds a line is still tagged `TH` with `/Scope /Column`. Output for a table
  with a data row after its header rows, or a header row after a data row, is unchanged. This is a
  deliberate change of behaviour for the input that used to throw, and three outputs change with it.
  `TableRenderer.Layout` returns `Full` or `Partial` for such a table where 2.3.3 returned `Nothing`
  on every area, so a caller's renderer that composes it and skips `Nothing` now draws the table. An
  all-header table with a cell background or border colour that has a NaN or infinite channel, or a
  table margin that is NaN, threw the "too tall" `InvalidOperationException` first; now the canvas
  throws `ArgumentException`, as it does for any table with a data row. Calling
  `TableRenderer.Draw` before `Layout` on a table with no repeatable header, that is no header row or
  every row a header, draws nothing; a table with leading header rows and a data row after them
  still throws `IndexOutOfRangeException`, as documented. The XML documentation of `TableElement`,
  `TableElement.AddRow`, `TableElement.AddHeaderRow`, `Row.IsHeader`, `Cell.RowSpan` and
  `TableRenderer` says so.
- **A table row taller than a page continues on the next page (#516).** A row is cut between the
  lines of its cells when it does not fit the room left and fits neither box a fresh page offers.
  On 2.3.3 `Save` threw `InvalidOperationException` ("An element is too tall to fit on a single
  page") for such a row, so a table with one long cell could not be saved. Each cell is cut at its
  own line, and every slice is drawn as a whole cell: background, border and padding, with the
  repeated header rows above it. The row starts on the page the rows before it are on when at least
  one line of it fits there, and otherwise on the next page. A row is cut only when it fits neither
  box a fresh page offers: the page under the repeated header rows, inside the table's own margins.
  A row that fits one of them moves to the next page whole, so no row is cut in a table whose rows
  each fit the area a fresh page leaves under its header rows and inside its margins. A row that
  fits the page alone is cut when a header row or a table margin takes room from it: with a 20 pt
  header row, a 47-line row (572 pt) on a 580 pt page is cut, as is the same row in a table with
  `Margins` of 10.
  - **Deliberate output change:** every input that threw the too-tall exception because of a row
    that can be cut now saves. A tagged table is one `Table` over its pages, and a cut cell one
    element (#285). A cell that holds text is a
    `TD`, or a `TH` in a header row.
  - **Still refused,** with the same exception type and a message that starts with the old text and
    ends with a sentence naming what cannot be cut: repeated header rows that do not fit a page, a
    row that declares a `RowSpan` or lies under one, and a row with a cell that cannot hold one line
    and its vertical padding on a page under the header rows.
  - **Attention:** a table with a row that is now cut changes in these ways. Measured on a
    300 x 600 pt page with 10 pt margins, for a 48-line and a 100-line row.
    - A NaN or infinite cell background or border colour channel threw `InvalidOperationException`
      first. The row is now drawn, so the canvas throws `ArgumentException`, as it does for the same
      value in any row that fits. This is the same change as for all-header tables above.
    - A NaN left margin, a NaN right margin and a `-Infinity` left margin, on the table or on the
      document, change from `InvalidOperationException` to the canvas `ArgumentException`, with
      `ParamName` null.
    - A `-Infinity` right margin, on the table or on the document, now saves: two pages for 48
      lines and three for 100. It threw `InvalidOperationException` before. The same margin with a
      5-line row already saved on 2.3.3. This is a deliberate change of output.
    - A `+Infinity` table bottom margin still throws `InvalidOperationException`, whose message now
      ends with the sentence naming the cell and reads "a page leaves -Infinitypt". It does so for
      a 5-line row too. A `+Infinity` document bottom margin is refused earlier with
      `ArgumentException`, and that did not change.
    - A NaN text colour and a negative `BorderWidth` keep `InvalidOperationException`, but the
      message is replaced, not extended: "Table row 0, cell 0 has a text colour whose red channel is
      NaN, ..." and "A table has a line width of -1, which cannot be drawn. ...".
  - A `TableRenderer` laid out with a `LayoutContext` built through the public constructor does not
    begin to cut a row: a row that does not fit its area is not cut, and when it is the first row in
    the area the call returns `Nothing`. A row the document began to cut keeps cutting in its
    overflow renderer under such a context at the width it was cut at. At another width the saved
    lines are dropped and the row is laid out again from its first line, which without the box is
    not cut.
  - The XML documentation of `TableElement`, `Cell.RowSpan`, `Cell.Padding`,
    `Document.Add(TableElement)` and `TableRenderer` states the rule for cutting a row.

- **A long table no longer reads all its rows again on every page (#517).** The time and memory of
  a save grew with the rows times the pages. The header rows, the row spans and whether a cell holds
  a page reference or a run anchor are now found once and carried from page to page. The output
  bytes of a save are unchanged.

  The exception is a change made through a cast to the list behind `Row.Cells` or
  `TableElement.Rows`, after a renderer has first laid the table out: that renderer need not notice
  it, in the same save or a later one. `Row.AddCell` is not noticed either on a row that was put in
  the table through such a cast. `TableElement.Add` adds a row that has a `Background`.

  These still read more than the rows of each page. A renderer of yours that lays a table out under
  a context built with the `LayoutContext` constructor, or at a width that differs from page to
  page, measures every row on every page. A table that a renderer changes on every page is read
  again on every page. A table whose cells give up line breaks in many `Cell.RowSpan` groups can
  measure every row once per group. A row that two tables hold has its cell count read on every page
  of the table that took it second.

- **A `TableRenderer` that is saved again draws the table as it is at that save (#894).** A renderer
  kept from one save to the next could keep the grid and the row heights of the earlier one. After
  `AddCell`, `AddRow`, `AddHeaderRow`, `Add` or `SetColumnWidths`, or for a table with a reference
  whose text differs in the next document, the next save could then draw the old layout, or refuse a
  table that a new renderer saves. The renderer now decides the layout again. A change that a
  renderer of yours makes between two pages is read from the next page. A row being continued over
  pages keeps its lines and widths, and after a change the page on which it ends takes no later row,
  which can cost one page. The exception is a table of header rows alone that gets a data row: the
  row becomes part of the repeated header, so the table is laid out again, as before. 2.3.3 laid the
  table out in every call. A cell added to the continued row itself is refused with
  `InvalidOperationException` when the row has a free column for it, where it threw
  `IndexOutOfRangeException`, and is otherwise not drawn; with text or a background of its own it is
  listed as `SurplusCell`. A cell added to a repeated header row can leave the continued row no
  room, and the save then says why it refuses the table. A cell added to a repeated header
  row after the first page that gets no column is now listed as `SurplusCell`. A
  `SetColumnWidths(null)` is refused as before and now leaves the widths in place.

- **A list over many pages no longer visits all its entries again on every page (#890).** Each
  page of a list handed `Document.BreakLongWordsAtPlaces` to every entry of the list, so the time of
  a save grew much faster than the list. The entries now get the setting once, when the list builds
  them. The change is to the time a save takes; output, refusals and diagnostics stay as they were.
  2.4.0-preview.1 has the slower form.

- **The signature date ends at the minutes of its offset (#743).** `Sign` wrote `/M` as
  `D:20261120120000+00'00'`, with a closing apostrophe. ISO 32000-1 and ISO 32000-2, 7.9.4 give the
  form `D:YYYYMMDDHHmmSSOHH'mm` and ISO 32000-2 NOTE 2 recommends only that PDF processors still
  accept the old closing apostrophe. It now writes `D:20261120120000+00'00` in every file, whatever
  it claims. `PrepareForSigning` output differs from the old one only in `/M` and the offsets after
  it. A signed file also differs in the signature `/Contents`, because the bytes it signs changed,
  and in the `/ByteRange` integers. At `PadesLevel.B_LT` and `B_LTA` the DSS `/VRI` keys, which are
  hashes of that `/Contents`, and the document time-stamp's `/Contents` and `/ByteRange` differ too.
- **An update that `Sign` appends keeps the trailer entries and changes the second `/ID` string
  (#746).** At `PadesLevel.B_LT` and `B_LTA` the DSS and the document time-stamp are incremental
  updates whose trailers held only `/Size`, `/Root`, `/Prev` and `/ID`, so `/Info` was lost
  (ISO 32000-1, 7.5.6) and the second `/ID` string stayed equal to the first (ISO 32000-1, 14.4).
  Each added trailer now holds every entry of the previous trailer except `/Prev` (`/Size` is
  recomputed), and its second `/ID` string is the first 16 bytes of the SHA-256 of the previous
  second string and the object bytes the update appended, taken before the cross-reference section
  and trailer that follow them are written. For the document time-stamp those are the bytes before
  its `/Contents` and `/ByteRange` are patched in. The first string is kept.

### Documentation

- **The built-in CMYK profile is documented as a placeholder (#1030).** The profile of
  `UseCmykOutputIntent` and `IccProfiles.GenericCmyk` holds a name, a copyright text and a white
  point. It has none of the AToB, BToA and gamut tags that ICC.1:2010, 8.5.2 requires of a CMYK
  output profile, so neither a printer nor a reader can convert a colour with it. veraPDF accepts
  it, because its rules do not ask for those tags. The remarks of both `UseCmykOutputIntent`
  methods and of `GenericCmyk` say so, those of both `SetPdfAOutputIntent` methods name the tags
  that a CMYK output profile needs, the Layout capability table no longer calls the built-in
  profile proven, and `docs/conformance-v2.4.md` lists it as a gap.
  For a file that will be printed or archived, pass the profile of your printing condition to
  `SetPdfAOutputIntent`. No bytes change.

- **The Conformance package says which rules were checked against veraPDF's profiles, and no
  longer says they were derived from the standards' text (#675).** Two audits on 2026-11-21 (#418
  for ISO 19005-2, #428 for ISO 14289-1) found that most of the PDF/A-2 and PDF/UA-1 rules were
  written from veraPDF's profiles before the text of either standard was available to the project,
  that many of them differ from the clause text, and that several cite the wrong clause. The
  package README, the repository README, `docs/architecture.md`, the generated
  `docs/pdf20-conformance.md`, the `ConformanceCatalog` remarks, the package description and the
  XML remarks of `PdfPreflight` and of the rule classes said otherwise or said nothing about it.
  The remarks of all 101 rule classes now state which clause a rule cites, what it was checked
  against, and where the audit found it narrower or broader than the clause or citing another
  clause. `DocumentCatalogRule` was in neither audit and says so. A rule whose reported id or
  clause is wrong says so and points to #418 or #428; the ids and clauses themselves are not
  changed. The exceptions say so in their remarks: `FontEmbeddingRule` and `ActionRule` were
  re-derived from the clause text under #418, `UaEncryptionPermissionsRule` was authored from
  ISO 32000-2, and `A2aContentItemTaggingRule` has no veraPDF counterpart. The `ConformanceCatalog`
  remarks name all four, the package README names the two re-derived rules by description, and the
  repository README says only that exceptions exist and points to the remarks.
  - **Catalog status.** 61 PDF/A-2 clause tests and 25 PDF/UA-1 tests are now `Partial`. Most
    notes name a construct that passes here and fails veraPDF. The exceptions are `7.21.4.1-2`,
    whose note says only that simple and CFF fonts are not examined, and the three older entries
    that record an infeasible residual (#139). 17 PDF/A-2 tests and 10 PDF/UA-1 tests come from
    the audits. The audits probed the 17 PDF/A-2 tests and eight of the 10 PDF/UA-1 tests
    (`7.21.4.1-1`, `7.21.7-1`, `7.21.7-2`, `7.21.8-1`, `7.20-1`, `7.21.3.3-3`, `7.5-1` and
    `7.1-3`); they read `7.21.4.1-2` and `7.21.5-1` from the source without probing them. For
    `7.21.5-1` a later probe found a construct: a shown Type 1 font with `/Widths [278]` for code
    32 passes here and fails veraPDF 1.30.2 and 1.30.4. The other 44 PDF/A-2 tests and 15
    PDF/UA-1 tests come from a sweep of the rules whose resource walk starts at the page's own
    resources. Each probe put the
    violating construct inside a form XObject that page content draws and, as a control, on the
    page itself: veraPDF 1.30.2 and 1.30.4 failed both files and the rule failed only the page.
    Type 3 glyph procedures, tiling patterns and annotation appearance streams were not probed.
    The sweep also found clause tests whose rules already reach forms (`6.2.2-1`, `6.1.10-1`,
    `6.2.4.4-2`) and two PDF/UA-1 font tests, `7.21.4.1-2` and `7.21.5-1`, that veraPDF does not
    fail inside a form either. `6.2.10-2`, which no rule checks (`BlendModeRule` checks the blend
    mode, not the page group colour space), and `6.2.11.7.3-1`, which no rule implements, are now
    `Deferred`. `ConformanceCatalog.Coverage` therefore reports 78.0%, 77.9% and 78.0% for
    PDF/A-2b, 2u and 2a (99.3% at each level before) and 87.7% for PDF/UA-1 (99.5% before), each
    computed from `Coverage(...).Percent` on the built assembly. The denominator leaves out the
    one PDF/A-2 check marked `OutOfScope` (`6.8-5`); PDF/UA-1 has none. The READMEs' "veraPDF
    parity is about 99%" is replaced by those figures, with a statement of what they measure:
    which veraPDF checks a rule covers, not agreement with the standards' text.
  - **`docs/conformance-divergences.md`.** The count of clauses checked by neither this library
    nor veraPDF goes from 19 of 73 to 18 of 72, and three clauses moved. 6.2.7 is scoped `reader`
    in `eng/data/iso19005-2-clauses.yml`, since it binds readers, so it leaves the population
    (one fewer clause, 73 to 72). 6.6.5 moves from "checked here only" to "checked by neither":
    `eng/clause-coverage.py` matched it inside the ISO 32000-1 citation `§8.6.6.5`, and the
    pattern now ignores a number that follows a digit or a dot. 6.2.8.1 moves from "checked by
    neither" to "checked here only", because the `ForbiddenXObjectRule` remark now names it. The
    last move is a grouping artifact: veraPDF files the same requirements under 6.2.8. The 6.2.7
    and 6.6.5 moves cancel in the count of 19, and the 6.2.8.1 move is the one that takes it to
    18. Both counts come from running `eng/clause-coverage.py` on the tree before and after.
  - **Smaller corrections.** The `PreflightAssertion.RuleId` example now names a real id,
    `ISO19005-2:6.2.3-output-intent`. The section numbers in the `RuleRegistry` comments are the
    ones ISO 19005-2 uses. Remarks that called `H` "weakly structured" and `H1` to `H6` "strongly
    structured" now say the reverse, as ISO 32000-1 14.8.4.3.5 does. Remarks that said ISO 14289-1 7.2
    requires a catalog `/Lang`, that `Table 333` lists every standard structure type, that a page
    dictionary carries `/Lang`, that 7.2-30 to 7.2-43 are deferred, or that a requirement sits in a
    clause it does not sit in are corrected. The `AnnotationRule` comment that said veraPDF accepts
    any zero-area `/Rect` without an appearance now says it accepts only one whose width and
    height are both zero.
  - **Attention.** No rule changes what it reports on any file, with two exceptions in message
    text. The messages of `ISO14289-1:7.4.4-2` and `ISO14289-1:7.4.4-3` now call `H` "strongly
    structured" and `H1` to `H6` "weakly structured" (they said the opposite). The message of
    `ISO19005-2:6.8-5-embedded-pdfa` no longer says the validator covers "approximately 83 %" of
    veraPDF's rules, a figure the catalog does not support; no test pinned the old wording. The
    rule ids and clauses are unchanged, so a caller that suppresses by id is unaffected.
    `ConformanceCatalog.All` and `Coverage` return the corrected statuses and the new notes.
    Messages that cite a wrong clause (for example the `Table 333` wording in the role-map
    messages) are left as they are and are corrected with their rules, tracked in #418 and #428.

- **The image loaders say what `ImageLoadOptions` does (#732).** `BitDepth` is read by the PNG
  and TIFF loaders, for 16-bit images, and ignored by the CCITT, JBIG2 and JPEG 2000 loaders.
  `DecodeMode` is ignored by the PNG loader and by TIFF files other than a Group 3 strip. The
  `ImageBitDepth.Preserve` summary said that a 1-bit source stays 1-bit, and a 1-bit PNG is
  written at 8 bits. No behaviour changes.

- **Every file in `docs/` is now either in the site navigation or kept off the site on purpose
  (#220).** `docs/toc.yml` already lists nine of the eleven Markdown files. The other two,
  `vellumpdf-inline-fontdict-quirk.md` and `vellumpdf-showtext-winansi-quirk.md`, are Dutch
  notes on defects fixed in 1.8.2 and 1.9.0, and the second quotes a consuming application's
  name and source path, since scrubbed from both. They are now excluded from the DocFX build in
  `docfx.json`; before, `docs/**.md` published them at a URL no page linked to. `barcodes-roadmap.md` called itself a maintainer
  note left out of `toc.yml` while `toc.yml` listed it. Its opening now says what the page is,
  and its README maintenance note names `eng/generate-roadmap.py` as the source of the roadmap
  table.

- **`DocumentRenderer.Header` and `Footer` name the exception a null band template raises, and
  `Heading.Level` says what level 0 does (#672).** `Render` throws `ArgumentNullException`, where
  the documentation named `NullReferenceException`. A level 0 heading is a top-level bookmark, also
  after a level -1 heading. No behaviour changes.

- **Documentation corrections about refusals.** `Document.SetHeader` and `SetFooter`
  accept a null template, and `Save` refuses it. The kernel guide says which CCITT and JBIG2 data
  `DecodeToRaster` decodes, and that it refuses JPEG 2000. `ImageLoadOptions` and
  `TiffImageLoader.Load` name the exceptions a Group 3 TIFF strip can raise under it. No behaviour
  changes.

## [2.4.0-preview.1] - 2026-12-06

A preview of 2.4.0. The public API added in 2.4 can still change before 2.4.0. The full list of changes is in the
[CHANGELOG at this tag](https://github.com/Tim81/VellumPDF/blob/v2.4.0-preview.1/CHANGELOG.md), under Unreleased.

### Upgrading from 2.3.x

Source break: `RunningBand` gets a three-parameter constructor, so `new RunningBand(default, default, default)`
and `new RunningBand(null!, null, default)` no longer compile (CS0121). Compiled callers are unaffected (#365).

Some input that 2.3.x saved, or wrote as an invalid file, is now refused. Some exception types, parameter names and
messages change, some preflight findings change, and output bytes change for some fonts, ToUnicode maps, images,
text strings and layouts. Do not rely on 2.3.x exception types or messages. The entries under Unreleased in
[CHANGELOG.md at this tag](https://github.com/Tim81/VellumPDF/blob/v2.4.0-preview.1/CHANGELOG.md) describe the changes.

### Added

- Captions on a table, a list and an image (#295); `Document.HeadingNumbering` and `TextRun.HeadingReference`.
- `AnchoredBlock` (#313), `TextRun.Anchor` (#719) and links to anchors with page references (#299, #692).
- `TableOfContents` and `IndexElement` (#294); named destinations, links by name and page labels on `PdfDocument`
  (#262); page-label ranges with their own header and footer, and `{rangepages}` (#789).
- `Document.Diagnostics` and `Document.StrictDiagnostics` (#607), with `LayoutDiagnosticCode.NotdefGlyph` (#592),
  `UnembeddedFont` (#593) and `CellWhiteSpaceDropped`.
- `TextStyle.FallbackFonts`; `Document.BreakLongWordsAtPlaces`; `Document.DrawNestedListLevels` (#483).
- Running bands with left, centre and right zones (#365), `{chapter}` (#603), `Document.MirrorMargins` (#608).
- `Preformatted` (#591) with `KeepTogether`, `KeepWithNext` and `Anchor` (#701, #693); `NoteBlock` (#703).
- Keep with next, keep together and minimum lines at a page break (#306); `PageBreak`, `BreakBefore` and a blank
  page before a recto chapter (#311); tab stops with leaders (#298).
- `SpaceAfter` (#700); `LayoutImage.FromBytes`, `FromFile`, `FromStream` (#291) and `FitToPage` (#471);
  `Heading` and `ListItem` take runs (#367), and so does a table cell (#692).
- `Document.Timestamp` and `Document.DocumentId` (#597); `Heading.BookmarkExpanded` (#609);
  `TableElement.Add(Row)` with a row background (#543); `Standard14Substitutes.GetFontProgram` (#702).
- `GifImageLoader` can place the frame on the logical screen (#498); `PdfCanvas.NotdefGlyphs` (#592).
- A deep structure tree saves instead of ending the process (#638).

## [2.3.4] - 2026-11-19

A security servicing release. VellumPdf's own code is unchanged: `git diff v2.3.3 -- src` is empty
for the commit this release is built from. The one shipped change is the
`System.Security.Cryptography.Pkcs` dependency of `VellumPdf.Signing`, raised from 10.0.12 to
10.0.14. If you use `VellumPdf.Signing` 2.3.3 and do not reference a newer Pkcs yourself, NuGet
resolves the lowest version the package declares, 10.0.12, so you stay on the vulnerable build
until you update.

### Security

- **`VellumPdf.Signing` now depends on `System.Security.Cryptography.Pkcs` 10.0.14.** The 10.0.12
  that 2.3.3 declares is inside the affected range of two advisories, both titled ".NET Denial of
  Service Vulnerability" and both published 2026-10-13: GHSA-846f-f764-76mx (CVE-2026-84008, high)
  and GHSA-2fmv-rv2c-59x7 (CVE-2026-70162, medium). Each covers 10.0.0 through 10.0.12 and is
  patched in 10.0.13. This release declares 10.0.14, which is past both fixes. Test-only packages
  and the SDK patch also moved; none of them ships in a package.

## [2.3.3] - 2026-09-20

This release is led by documentation. Layout's public surface now states what each member
refuses, which call throws, and what it silently ignores, and the Kernel image loaders do the
same. It also carries the GIF work from #490 (an encoder, and fixes to the decoder) and a fix for
form-field numbers written with the host culture's decimal separator (#522). The one addition to
the public API is `GifEncoder` in `VellumPdf.Kernel`; between v2.3.2 and this release no public
API file gained a removal or a rename.

### Added

- **`GifEncoder` writes single-frame GIF89a (#490).** Implemented from the same specification,
  following the Appendix B grammar. It builds the palette from the colours actually present and
  refuses an image with more than 256 rather than quantising, in keeping with the rest of the image
  path, which does not trade quality away without being asked. Interlaced output is available and
  writes the Appendix E order. Its code stream is checked against Appendix F directly: a leading
  Clear code (item 1's recommendation, not a requirement, since section 22 itself asks for none), an
  End of Information code last (item 2's requirement), every code within the table bound item 4
  implies, and the table restarted rather than allowed past 4096 entries, one of the two
  choices the cover sheet leaves to the encoder once the table fills. The table bound, not a check
  on the code width itself, is what a test can fail on: a reader masks each code to the width it is
  tracking, so "no code is wider than the current width" holds however the encoder behaves, and a
  matched drift in both sides would pass it; a code beyond the next free table entry, though,
  cannot be resolved by any decoder. A round trip through this
  package's own decoder cannot catch a convention the two share, which is why these are checked
  directly rather than only by decoding the file back. A new `eng/gif-oracle.py`
  and `GifPillowOracleTests` cross-check both directions against Pillow, an independent codec, on a
  150x150 raster built to fill the 4096-entry LZW table: `GifImageLoader` reads what Pillow writes
  for it byte-for-byte, and Pillow reads what `GifEncoder` writes for it byte-for-byte. That is one
  raster chosen to force both sides' code width past 9 bits, not a claim about every file either
  encoder can produce. The oracle follows the shared `OracleGate` (#198): it skips locally when
  `python` or Pillow are missing and fails the build under CI or `REQUIRE_ORACLES`.

- **The acknowledgement the GIF licence requires, packed into every package.** Section 3 of the
  specification grants a royalty-free licence to use the format in software, on condition that
  ownership of the format and its service mark is acknowledged in user and technical
  documentation. Before this change the acknowledgement was in neither `NOTICE` nor any of the
  nine READMEs, and `NOTICE` itself was packed into no package at all: `PackageLicenseExpression`
  emits an identifier rather than a file, and the rule that packs a README packs one README and
  never `NOTICE`. Only `VellumPdf.Kernel` contains a GIF decoder or encoder; the other seven ship
  an assembly plus a dependency on it, not the Kernel's own code. `NOTICE` still packs into all
  eight, since a developer who restores any one of them gets the acknowledgement alongside the
  package they actually reference, and one rule that packs it everywhere beats a per-package list
  that has to be kept in step with which package happens to implement a given format. The Kernel
  package also carries a short acknowledgement in its own README; the root README and the other
  seven package READMEs do not, for the same reason.

  The same gap covered two bundled BSD-3-Clause data files. The Adobe Glyph List is an embedded
  resource of the Reader and Conformance packages and the ZapfDingbats glyph list of the Reader
  package, and that licence requires a binary redistribution to reproduce its copyright notice and
  disclaimer "in the documentation and/or other materials provided with the distribution". Those
  terms are in `NOTICE`, so they now ship too, and both READMEs say what they carry instead of
  naming Apache-2.0 alone. The Liberation fonts were never affected: their licence is packed
  beside them in the Standard 14 package already.

### Changed

- **Six Layout record structs are declared with explicit properties instead of positional
  parameters,** so that each property can carry its own documentation. `ColorRgb`, `ColorCmyk`,
  `EdgeInsets`, `LayoutBox`, `BandTruncationWarning` and `PieSlice` keep their constructors,
  properties, `Deconstruct`, equality and `ToString`. Known-answer tests pin those against the
  positional declarations, and ApiCompat 10.0.401 in strict mode finds no breaking change against
  the published 2.3.2 assembly. The hand-written `Deconstruct` methods no longer carry
  `[CompilerGenerated]`.

### Fixed

- **The GIF decoder refused a third of the files put to it and silently corrupted others
  (#490).** It was written without the specification in hand and cited none. The GIF89a
  specification, CompuServe Incorporated, 31 July 1990, is now held and the decoder is derived
  from it. Three specification defects motivated deriving it fresh; two further defects, a length
  mismatch and a set of missing bounds checks, surfaced while pinning that fix. Five in total
  below, each confirmed against the text and pinned by a known-answer test.

  Measured first, so the rest can be read against it. This measurement, and every count taken
  from it below, not only the table immediately following but also the file and occurrence
  counts inside the five defect write-ups after it, ran outside the repository against a 200-file
  external corpus. Neither the generator nor that corpus is checked in, so none of it is
  reproducible from a clone as it stands, unlike the smaller Pillow oracle described in the Added
  section above. 200 GIF files were generated by an independent encoder, Pillow 12.3.0, spanning
  five content kinds, five sizes from 1x1 to 160x120, four palette sizes and interlacing where the
  encoder would apply it. Each was decoded and compared with the same file read back by the
  encoder that wrote it:

  | | decoded correctly | wrong pixels | refused |
  |---|---|---|---|
  | before | 106 | 23 | 71 |
  | after | 200 | 0 | 0 |

  Nothing that decoded correctly before decodes differently now.

  **The code width grew one code late.** Appendix F, under COMPRESSION, item 4 says the code
  length increases "whenever the LZW code value would exceed the current code length". A width of
  n expresses 0 to 2^n-1, so the width must grow as the next code reaches 2^n; the decoder grew
  one code later, read a code too narrow and threw "Invalid GIF LZW code". All 71 refusals above
  came through that one throw. All 40 flat files decoded regardless, not because a flat colour
  cannot reach a width boundary but because Pillow's GIF writer emits a minimum code size of 8
  whatever the declared palette holds, measured here on a 1x1 and a 160x120 file: a dictionary
  that starts at width 9 stays under the 512-entry boundary for the whole of a 160x120 image's
  19,200 pixels. A flat colour written at a narrower minimum code size crosses one quickly, at 7,
  29 and 121 pixels at minimum code sizes 2, 3 and 4, measured against the test suite's own LZW
  fixture helper, which can choose a minimum code size independent of the colours actually
  present. `GifEncoder` itself always derives that size from the palette it builds, so a flat
  raster it encodes is minimum code size 2 regardless, and it cannot be made to produce the
  size-3 or size-4 streams the other two figures come from. Detail alone did not decide the
  corpus's outcome either: 66 of the 160 files with any detail decoded correctly as well. What
  mattered was whether that file's dictionary happened to cross a boundary, which two files of
  the same size and content kind can differ on.

  **The interlace flag was never read.** Appendix E defines the four-pass row order of an
  interlaced image. Those images decoded with their rows in storage order: scrambled, with no
  error raised. 60 files in the sweep carry the flag. The decoder got 12 of them right, and all 12
  are the flat ones, where every row is identical so row order cannot matter; of the 48 interlaced
  files with any content, none decoded correctly and all 48 now do.

  **A code not yet in the table put its byte at the wrong end.** Such a code stands for the
  previous string followed by that string's own first byte. The decoder put the byte at the front
  instead of the end, costing as many pixels as the string is long: on a 48x48 image of
  three-pixel bars over two colours, 26 occurrences cost 120 of 2304 pixels, 4.6 each, every one
  on a bar boundary.

  **A stream that stopped early was accepted and the missing pixels invented.** The output buffer
  is allocated at the size the image descriptor promises and nothing compared that with what the
  data delivered, so the pixels the stream never wrote stayed at palette entry 0, a colour the
  file chose for nothing. Discarding every byte of a 20x20 image's data still returned a full
  400-pixel raster with no error at all. The sibling TIFF LZW decoder has always made this check.

  **Four reads walked caller-supplied bytes without a bound.** The class documents
  `InvalidDataException` for malformed input, and a 14-byte file ending on an extension separator
  raised `IndexOutOfRangeException` instead, which a caller guarding on the documented type cannot
  catch. Two more were an extension sub-block whose declared length ran past the end, and a file
  ending exactly where the LZW minimum code size belongs. The fourth, in the walk over extensions
  the decoder skips rather than parses, could not index out of range but reported such a file as
  having no image descriptor, naming the wrong fault.

  The repository's own fixture helper was part of why the first three survived. It emitted literal
  codes at a fixed width and never widened them, which is not a conformant stream, and the
  decoder's matching off-by-one meant the two agreed with each other and with nothing else. The
  helper is corrected, but correcting it is not enough on its own: its width rule is still derived
  from the decoder's bookkeeping, so the two still change width at the same point in the stream
  and a matched drift in both would pass every round trip. What pins the rule instead is a literal
  known answer. For one fourteen-index input, the expected code sequence and the expected packed
  bytes are written into the test, derived from Appendix F by hand rather than computed from either
  side. The bytes carry the weight, because they fix the width each code went out at and not only
  its value. Moving the width growth one code in either direction now fails: in the fixture
  encoder, caught by those literals; in the production encoder, caught by the table bound its own
  test asserts; and with decoder, encoder and fixture all shifted together, which is the case a
  round trip cannot see. Its sibling, a real encoder in the hardening tests, had
  the rule right all along. The TIFF LZW decoder's own header gave GIF's rule only as a difference
  from TIFF's, and both rules are now written there in full so that neither has to be derived from
  the other.

- **A Graphic Control Extension's transparency leaked past its own scope (#490).** Section 23
  gives that extension's scope as "the first graphic rendering block to follow", and section 12
  sorts every block label into the three ranges a decoder needs to find that scope even
  in a block it does not parse. Nothing reset the pending transparent index when such a block, the
  Plain Text Extension chief among them, went by, so an image with no transparency of its own
  could inherit one meant for an image already rendered. A second, conforming Graphic Control
  Extension with the flag clear, placed immediately before the image it was meant for, did not
  help either: nothing reset the index on that path.

- **A form field's font size, and the coordinates written alongside it, followed the host
  culture's decimal separator instead of PDF number syntax (#522).** `AcroFormBuilder` formatted
  the `/DA` string and the operands of twelve call sites in a widget's appearance stream through
  `CultureInfo.CurrentCulture`: five of the thirteen affected sites format the font size itself
  (the `/DA` string and four `Tf` lines), and the other eight format a coordinate (a `Td`
  position or an `re` rectangle). A font size of 10.5 saved under Dutch or German, the
  maintainer's own development-machine default (`nl-NL`), wrote `10,5` into a `Tf` operand. That
  is one token, not two: ISO 32000-2:2020, 7.2.3 makes COMMA a regular character rather than a
  delimiter, and 7.3.3 refuses the token as a numeric object regardless of how many tokens it
  resembles. Every one of the eight coordinate sites derives from the widget rectangle, four from
  it alone and four from it together with the font size, so a caller who never set a fractional
  font size could still save a broken content stream from a fractional widget rectangle. All
  thirteen sites now pin `CultureInfo.InvariantCulture`, unconditionally, because PDF syntax is
  never localised.

  `FormFieldOptions.FontSize` also refuses a non-finite value now, reachable from
  `PdfDocument.Save`, `SaveAsync`, and `PrepareForSigning` alike; before this change, each of the
  three wrote a complete file with a broken operand instead of raising. The refusal reaches
  further than the decimal point: measured across the 890 cultures this runtime offers, 886
  spell positive infinity as U+221E, which a Latin-1 content stream can only represent as `?`,
  and 93 spell not-a-number differently from the invariant `NaN`. Twenty-six of those write a word
  that survives Latin-1 encoding intact (`fi-FI` writes `epäluku`), reaching the stream unchanged
  and reading as data rather than as a formatting defect. Pinning the culture normalises all three
  non-finite spellings before the new validation removes them outright.

- **Two qpdf oracle tests failed intermittently under the full suite, and the tool was never the
  cause.** Test-only; nothing ships. `ExternalTool` drained a child process's stdout and stderr
  with `ReadToEndAsync`, then blocked on the result. A redirected pipe is opened as a synchronous
  handle: `StandardOutput.BaseStream` is a `FileStream` whose `IsAsync` is false. So that call is
  async over sync, and hands the thread pool the entire blocking read rather than a short
  continuation. A caller already on a pool thread waits behind the pool's own backlog. `Task.Wait`
  does tell the pool it is blocked, which forces thread injection, so the read was delayed rather
  than unschedulable; injection is paced by a hill-climbing timer and nothing bounded how long it
  took. Past the shared 5-second drain budget the caller was handed an empty stdout with the
  timed-out flag set, while qpdf itself had exited in milliseconds. Each drain now runs on its own
  dedicated thread, which takes it out of that queue.

  What separates this from ordinary CPU oversubscription across the seven test assemblies is the
  length of the stall: a runnable thread does not go five seconds without a timeslice at normal
  priority, whereas a work item queued behind a deep FIFO waits for as long as the queue takes.
  Under load a different qpdf case failed on each run, while `VellumPdf.Reader.Tests`, which holds
  16 of the qpdf test files, passed 1,869 of 1,869 on its own. Green full runs are evidence the
  change breaks nothing, not that the starvation is gone: the failure is load-dependent, so a
  quieter machine gives a green run either way.

  Both thread creations moved inside the `try` while fixing this. `QueueTask` creates the thread
  synchronously and can throw under thread exhaustion, which is the same resource pressure this
  path exists to survive; outside the `try` that would have escaped with the process unreaped and
  poisoned the cached identity probe for the rest of the process.

### Documentation

- **The rest of Layout's public members now document their boundaries (#510):** what is
  refused and which call throws, what is accepted but should not be relied on, and what is
  accepted and then ignored. **137** public members and the `TextRun` type carry an
  `<exception>` tag, counted in the compiler's XML output. What a caller is most likely to act
  on:

  - Null text, a null run, cell, item or image, and a null `PieChart.Slices` are stored without
    a check, and the save throws `NullReferenceException`; null cell text throws only when a
    column is sized automatically. The constructors of Layout's public `IRenderer` implementations
    store a null too, and their `Layout` method throws (#547).
  - `SetDefaultFont` is used only by `Add(string)` calls made after it. A `Paragraph`,
    `Heading`, list, table or running band never uses it.
  - A font handle from a different `Document` saves without an exception. The text is drawn in
    whatever font the saving document registered under the same resource name, if any. Even when
    that is the same font file, only the characters the saving document's own text also uses
    survive (#544).
  - `HorizontalAlignment.Justify` is drawn as left everywhere except paragraph and heading text.
    A justified line whose text is all in one `TextStyle` instance and in the standard-14 text
    faces (every standard-14 font but Symbol and ZapfDingbats) is stretched by only half the free
    space (#548). On a line in those faces holding text in more than one instance, each
    instance's text is placed at its unstretched width while its spaces are stretched, and can
    overprint the text after it. Symbol and ZapfDingbats measure every glyph as zero (#470), so a
    justified line in either can run past the right edge.
  - `Row.Background` has no effect through `TableElement.AddRow` or `AddHeaderRow`, which
    create rows without one (#543).
  - A link from `TextStyle.LinkUri` or `DrawContext.AddUriLinkAnnotation` is written untagged
    and without an alternate description, so a PDF/UA-1 document holding one is not conformant,
    and nothing reports it (#550). A link whose rectangle lies wholly outside the page's crop
    box is exempt: ISO 14289-1, 7.18.1 lifts the requirements of clause 7.18 for it. On a
    justified line the link rectangle keeps its unstretched size and position, so the linked
    words can run past it, and in an embedded font it can lie away from them (#551).
  - Text that holds an unpaired surrogate makes the save throw `ArgumentException` when it is
    measured in an embedded font. `TextStyle.MeasureString` throws the same exception itself.
    The save can throw for part of a running band's template that the band does not draw.
    Drawing such text without measuring it, or measuring it in a standard-14 font, throws
    nothing.
  - Nothing in this package acts on `LayoutContext.ContentTop`.
  - An element exactly as tall as the content area can repeat its layout until the
    page-continuation limit throws, when rounding offers it an area one step shorter than the
    content area (#549).
  - `LayoutBox.ToString` formats in the current culture.
  - A pie chart whose slice values sum past the largest double has no area, and a very large
    `StartAngle` draws the wedges wrong (#546).
  - A carriage return, a line feed, or a carriage return followed by a line feed breaks the line
    in a paragraph, heading or list item; `Paragraph` says when a trailing break is dropped and
    when one adds an empty line. Any other sequence of white space except U+00A0
    is drawn as one space, and is dropped at the start and end of each line. A paragraph also
    draws the boundary between two runs as a space, so a word cannot change style part-way.
    Paragraph, heading or list-item text holding only white space other than U+00A0 is laid out
    at the leading of `TextStyle.Default`, whatever its style. Such a list item's marker keeps the
    item's own style, and when the marker's line does not fit where the item lands, the item is
    placed without its marker.
  - A `Cell.RowSpan` group that starts in the table's leading header rows can be split across
    pages, and on each continuation page the data rows it covers draw their cells in its columns.
  - The last item a list draws on a page can lose a line while the space for that line stays
    reserved. Whether it does depends on the font size, the line count and where the item falls
    on the page.

- **The public members that refuse input now say so, and say what not to pass (#503).** These
  boundaries were created by fixes already shipped in 2.3.2 and documented almost nowhere: of
  Layout's 298 documented public members, exactly one carried an `<exception>` tag before this
  work. That matters because of where the refusals fire. They are raised from `Save`, not from
  the property the caller set, so a programmer who assigns a bad value gets an exception from a
  call they never made while the member they did set says nothing about it.

  Thirty public members now carry a boundary block and twenty-six carry an `<exception>` tag. The
  two sets overlap in twenty-five: five of the thirty refuse nothing, so they have nothing to tag,
  and `Document.Encrypt` had a tag already and no boundary block, which this work did not change.
  The pattern, written into `CONTRIBUTING.md`: a plain sentence names what is
  refused, which call throws it and why; a following paragraph, for input accepted today but not
  to be relied on, bolds the marker word (`Attention` or `NOTE`) always, and bolds the operative
  negation too only where the paragraph turns on one.

  Covered:

  - `Cell.ColSpan`, `Cell.RowSpan`, `Cell.Padding`, `TableElement.BorderWidth`
  - `LayoutImage.Width`, `LayoutImage.Height`
  - `LineSeparator.LineWidth`, `LineSeparator.Margins`
  - `PieChart.Slices`, `.Diameter`, `.StartAngle`, `.StrokeWidth`, `.Alignment`
  - `Heading.Level`, `ListElement.Indent`, `ListItem.Children`
  - `RunningBand.Template`, `.Height`, `.Alignment`
  - `Document.Margins`, `Document.PageSize`, and all four save overloads
  - `TextStyle.FontSize`, `TextStyle.Leading`

  The 2.3.2 documentation stated several things the code does not do. The pie chart does not skip a
  zero-width stroke: it strokes whenever the stroke colour is set, emitting `0 w`. A table's grid
  cannot be suppressed at all, since the border colour is not nullable and every cell is stroked
  unconditionally. A non-finite document margin is refused only when the insets on its axis sum to
  positive infinity; `NaN` and negative infinity slip past the check, because neither makes the sum
  meet or exceed the page. What follows depends on the elements laid out in the content area it
  leaves; `Document.Margins` gives the rule, and #502 the measured cases. A positive-infinity image
  width is not refused but clamped to the content box. With roman numerals at the default 20-point
  indent, the first marker wider than the indent is item 17. Such a marker and the item text do
  not overlap unless the gutter reverts: the gutter widens per item rather than to the widest one
  seen so far, and reverts to the plain indent whenever the widened gutter would leave less room
  than that item's longest word. When it reverts, the text starts at the plain indent, inside the
  marker: on US Letter at 72-point margins, item 18 holding an unbroken word of 68 lowercase `a`
  starts its text at x=92, inside the marker that ends at 95.33.
  Padding wider than its column does not collapse the cell: the inner width clamps to one
  point and the text wraps to one glyph per line, landing outside the page when the padding is
  lopsided (`Left` alone at 400 in a 260-point column) but back inside it when the same total is
  split evenly across `Left` and `Right`. `H6` is this library's own deepest heading tag, not the
  format's: ISO 32000-2 Table 366 defines `Hn` for any integer from one upward, and its NOTE 2,
  informative rather than a requirement, names `H7` as usable further still.

- **`RunningBand.Height`, `TextStyle.FontSize` and `TextStyle.Leading` share one mechanism with
  three entry points, and every entry point now carries the boundary that mechanism actually
  has.** All three feed the content area left over once margins and running bands are subtracted
  from the page, and a value large enough to shrink that area throws before `Save` finishes:
  `InvalidOperationException` while the area is still positive but too small for the element,
  `ArgumentException` once the area goes non-positive. The `InvalidOperationException` case needs
  no `RunningBand` at all: a plain paragraph or heading with a large enough `FontSize` or
  `Leading` reaches it on its own, so both properties' tags no longer scope that throw to a band
  whose `Height` is left null. The `ArgumentException` case does still need such a band, since a
  plain page's margins never move as the font size or leading grows. On `RunningBand.Height`
  itself, a finite value large enough gives the same `InvalidOperationException` that `NaN` gives,
  and so does negative infinity on a header. Three unrelated causes under one type, where the tag
  implied one apiece. Positive infinity stays where it was, under `ArgumentException`.

  Every numeric boundary here is a property of the page, not of the value, so each is now stated
  against the page it was measured on: A4, default 72pt margins, footer with `Height` left null
  unless noted.

  | value | last that does not throw | `InvalidOperationException` | `ArgumentException` from |
  |---|---|---|---|
  | `Leading` | 679 | 680–693 | 694 |
  | `FontSize` | 566 | 567–578 | 579 |

  Shrink the page and they move. On 300 by 300pt at 10pt margins the first throwing `Leading` is
  262, so the figures belong to the page and not to the value. A `Leading` of positive
  infinity does not throw at all: it is non-finite, so it falls through to automatic leading the
  same way `NaN` and negative infinity do.

  On a footer, `Height` at negative infinity is still not refused (#520): `Save` succeeds and
  writes a file that stays well formed while its content stream stops conforming. The footer's
  vertical position is computed as the page height minus the margin minus the band's own height;
  with that height at negative infinity the position becomes positive infinity, and adding it back
  to the band height computes infinity plus negative infinity, which IEEE 754 gives as `NaN`. That
  `NaN` is the literal token `qpdf --qdf` shows in the footer's `Tm` operator; `qpdf --check` exits
  0 on the result, while `pdftotext` reports a syntax error and drops the footer text with it.

- Two claims about save behaviour, corrected. Resizing `PageSize` before `Save` produces a file
  that matches, byte for byte, one built at the new size from the start, except for the random
  `/ID` and the XMP `CreateDate`/`ModifyDate` timestamps, not the `/ID` alone. That holds on a document no
  save has been attempted on, which is where the measurement was taken and as far as it reaches.
  Every `/MediaBox` reads `0 0 200 120`. The margin is part of the measurement, not an aside: at
  the default 72pt insets on `Document.Margins`, 144pt of vertical margin does not fit a 120pt
  page, so both halves of the comparison are refused before they are built. `Save(Stream)`'s
  `ArgumentException` for a
  non-writable destination carries the internal parameter name `stream`, not the public
  `destination` parameter it is documented against, so catching by parameter name will not find
  it under `"destination"`.

- **A save that threw can leave the document holding pages and element state from the failed attempt
  (#530).** A retry can then succeed on a file that differs from a fresh build: a one-page document
  retried after a save to a null destination saved two pages. The overloads now say a document is
  single-use, and that the answer to a failed save is a fresh `Document` rather than a retry. The
  behaviour itself is unchanged here; #530 carries the defect.

- Further boundaries the save overloads did not carry. The save overloads'
  `InvalidOperationException` list read as complete and was not: `Conformance` set to a PDF/A level
  together with `Encrypt` throws from `Save`, since ISO 19005-2 §6.1.3 prohibits encryption. The
  save overloads, `Document.Conformance` and `Document.Encrypt` now say so, and name a second
  pairing: PDF/UA-1 with `Encrypt` but without `PdfPermissions.Extract`, which ISO 14289-1, 7.16,
  does not allow. `Cell.ColSpan` documented `OverflowException` and `OutOfMemoryException` against
  `Document.Save` while `Save` itself listed neither, which is where a caller writing catch clauses
  looks first; all four overloads now carry both, each naming the member that causes it.
  `ListElement.Indent` covered only magnitude. Its other inputs each do something different: `NaN`
  and negative infinity can each write a text-matrix coordinate that is not a PDF number, or make
  the save throw `ArgumentException` when the item text is linked. Positive infinity draws the
  marker and drops the item text on a flat list.

  A negative value needed a rule rather than a list of outcomes. Where it puts the text depends
  on the nesting level, on which branch of the widening override is taken and on the font size,
  so any list of the cases is incomplete. The member states the gutter rules that generate all of
  them, the override included, and says a negative value is not to be relied on; the measured
  figures are on #476, where they can name the page size, margins and font they were taken at.
  A finite negative value is not reported.

  The indent that loses content was documented against the wrong width. It is the list's own area,
  which is the page's content width narrowed by the left and right edges of
  `ListElement.Margins`, so a 56pt inset on one side moves each boundary in by its own size, or by
  half of that for the one sitting at half the area width. Measured on a 400 by 400 page at 72pt
  document margins: a flat list discards its item text at 256 with no inset and at 200 with one,
  and a nested list is refused at those same two figures with the generic too-tall exception,
  naming neither the property nor the list. That refusal was undocumented and now carries its own
  `<exception>`
  tag, against the area width rather than the page's.

  Nesting also has a quieter boundary at half of that, which nothing recorded. The nested content
  gutter is twice the indent, so a child's own width reaches zero at half the area, 128 and 100 for
  those two cases, while the child marker, inset by the indent alone, is not refused and is still
  drawn. Between half the area width and the whole of it a nested list drops its child text as
  silently as a flat one, and only past the full width does it throw. `RunningBand.Template`
  and `LineSeparator.Margins` each reach a live refusal with nothing written down: a null
  template is dereferenced during the save, and a non-finite separator inset is refused by name.

- `Cell.ColSpan`'s column-count rule has no special cases: the table's column count is the largest
  span sum across its rows, and every cell's span contributes to its row's sum unconditionally,
  so a span past what other rows declare widens the grid. What is conditional is the width the
  cell is then drawn at, documented as its own paragraph: where an earlier row's `RowSpan`
  already occupies this row's leading columns, the cell is drawn only as wide as the columns left
  over.

- `#493`, cited on `Cell.RowSpan` as an open tracker, is a merged pull request. The references are
  removed; nothing in this area still needs one.

- Corrected ISO 32000-2 citations. `Heading` claimed NOTE 2 to Table 366 "says outright that `H7`
  may be used"; the note is informative, not a requirement, and says `H7` "can" be used.
  `LineSeparator` under-quoted 8.4.3.2: a zero width `shall` denote the thinnest line a device can
  render, but the same clause calls that device-dependent and says such widths `should not be
  used`. The clause also requires a non-negative line width, so refusing a negative one is the
  format's business, not only the renderer's; whether to refuse it is being decided in #482.

- `Document`'s four save overloads each gained `ObjectDisposedException`, reachable on all four
  after `Dispose()`. `Save(Stream)` and `SaveAsync(Stream, CancellationToken)` also gained
  `ArgumentNullException` for a null destination, and the string overloads gained it for `path`.
  None of the four carried any `<exception>` tag in 2.3.2. A non-writable stream diverges by
  overload: `ArgumentException` from `Save(Stream)` ("Stream must be writable") but
  `NotSupportedException` from `SaveAsync(Stream, CancellationToken)` ("Stream does not support
  writing"), and each overload's tag now names the type that overload actually raises.
  `Save(string)` and `SaveAsync(string,
  CancellationToken)` also gained `UnauthorizedAccessException` and `IOException`. The two async
  overloads gained `OperationCanceledException` for a cancelled token, which is what the tags
  name; the layout raises the derived `TaskCanceledException`. `Save(string)` takes no token
  and needs none. A path naming a DOS device is not a reliable `IOException` case: `CON`, `NUL`
  and `CON.pdf` do not throw, `PRN` and `LPT1` throw `FileNotFoundException`, and `AUX`'s
  behaviour was not reproducible across runs, so the device clause stays dropped from both
  `IOException` tags rather than asserting one outcome for it.

- Smaller corrections, measured. `LayoutImage.Width`'s summary said only "Must be finite and
  non-zero", two constraints short: positive infinity is accepted, and any magnitude under 5e-6 is
  refused because the canvas writes it as `0`. The summary now states the range the member
  enforces: finite or positive infinity, at least 5e-6 points in magnitude, with that floor applied
  to the derived height as well, so a width that clears it is still refused on a source much wider
  than it is tall.
  `LayoutImage.Height` and `PieChart.Diameter` each keep a warning for a
  case that silently produces wrong output with nothing reporting it: image distortion when
  `Width` and `Height` disagree with the source proportions, and a chart drawn smaller than the
  requested diameter. `Cell.Padding`'s figure for a 400-point inset split evenly between `Left`
  and `Right` is x = 220, not x = 420; only a `Left`-heavy split lands outside the page.

- The rule that a public member's boundary is documented in the same commit as the member is
  written into `CONTRIBUTING.md`, which ships, rather than only into the agent guidance, which is
  untracked and reaches no clone.

- **The image loaders now document what they refuse, and JPEG documents that it validates nothing
  (#505, #512).** BMP, CCITT, JPEG, PNG and TIFF carried no `<exception>` tag. They take a byte
  array a caller is likely to have received from somewhere untrusted, and they now say what they
  raise. GIF is not in this set.

  A null array raises `NullReferenceException`, not `ArgumentNullException`, in BMP, JPEG, PNG
  and TIFF. CCITT checks and raises `ArgumentException`. Guarding `ArgumentNullException`
  catches none of them.

  BMP, CCITT, PNG and TIFF refuse a declared pixel count above 100,000,000, and neither edge is
  limited on its own. JPEG does not apply that limit. A frame header saying 65535 by 65535
  returns an image of 4,294,836,225 pixels. The same declaration through PNG is refused. Nothing
  allocates a raster, because the bytes pass through as `DCTDecode` data, but those dimensions
  reach the image dictionary. Validate the size yourself before you trust it.

  TIFF carries that hole through a JPEG-compressed strip. A TIFF declaring 8 by 8 whose strip is
  that JPEG returns the same 4,294,836,225-pixel image. The TIFF member documents the product
  limit on its own directory, so the result reads as though the limit held. Filed as #505 rather
  than fixed here.

  BMP and TIFF raise `NotSupportedException`, not `InvalidDataException`, for a well-formed file
  of a variant they do not read, and neither type derives from the other. A caller who catches
  only `InvalidDataException` therefore crashes on the first run-length encoded bitmap. A TIFF
  `ColorMap` tag whose offset is negative, or whose count is zero, throws
  `IndexOutOfRangeException` from an unguarded read (#512, #534).

  CCITT differs on the rest. A null argument is refused with `ArgumentException`. A non-positive
  `columns` or `rows` gives `ArgumentOutOfRangeException`, named as itself, because both are
  checked before the safety limit. Asking for a raster from a Group 4 stream, or from a 2-D row
  inside a mixed-mode one, gives `NotSupportedException` with no fallback to passthrough. The
  default mode decodes nothing, so the two geometry arguments are taken on trust: a wrong pair
  produces a file that opens and shows a corrupt image.

  The two CCITT entry points disagree, and the disagreement is now documented. `TiffImageLoader`
  reads `ImageLoadOptions.DecodeMode` on one path only, a Group 3 strip. Ask it to decode a
  Group 4 strip to a raster and the request is ignored and you get the passthrough, where
  `CcittImageLoader.Load` given the same request raises `NotSupportedException`.

  Also documented, each boundary measured:

  - The object registry's rule that only a reference it allocated may be set, which is a range
    check rather than the provenance check its message claims. Setting a reserved reference to
    `null` counts as not setting it, and the write then reports the object as never assigned. A
    failed write leaves the objects already written in the caller's stream.
  - The writer's position counter, which the writer never checks against the stream it was
    constructed over.
  - The barcode matrix's bounds check, which refuses a negative coordinate rather than reading a
    neighbouring row.
  - The timestamp client. A timeout or a failing HTTP status is `InvalidOperationException`. An
    unreachable authority is `HttpRequestException`. A rejection, a malformed body, and an
    unknown `hashAlgorithm` are `CryptographicException`; the last of those never contacts the
    authority. The asynchronous default implementation blocks and never consults its
    cancellation token.

## [2.3.2] - 2026-09-12

This is a patch version that carries new features as well as fixes. The decision was taken
deliberately: the work below was ready, and the next minor is milestone v2.4, whose own scope
would have held it back. Nothing here removes or renames a public symbol, so the patch number
is still honest about compatibility even though the content is wider than a patch usually is.

### Added

- **`Document.BandTruncations` and `DocumentRenderer.BandTruncations` report a running band whose
  text was cut to fit (#365).** A band that did not fit used to be drawn off the page with every
  glyph still written into the content stream, so the header or footer was absent from every viewer
  while its bytes were paid for, and a caller had no way to learn this short of reading the content
  stream. Truncating makes the loss visible in the page; this makes it detectable in code.

  One report per band, not one per page. A per-page list would hold two entries per page, 9,900 of
  them on the 4,950-page document this was reported against, and would put a list append back into
  the per-band-per-page path the fix exists to bound. Two slots need no cap, so no options type is
  invented for them. The report names the page that lost the most rather than the first one cut,
  because a `{page}` or `{pages}` token lengthens the resolved text as the number gains digits, so
  the worst page is what tells a caller how much shorter the template has to be.

  It carries counts and not the text. Two existing channels already bound what a diagnostic
  retains, and a template can be arbitrarily long, so holding one would turn a caller's own input
  into a comparably sized retained allocation. Public on the renderer as well as the document,
  unlike `TextEncodingWarnings`, because there is no other route to it: a canvas can be asked what
  it could not encode, but only the renderer knows the content box a band was measured against.

- **Property-based coverage for the layout engine (#466).** Test-only; nothing ships. `CsCheck`
  was referenced by the Kernel, Reader and Barcodes test suites and not by this one, and Layout
  had fewer tests than the Reader, Kernel, Conformance and Barcodes suites. `PropertyTests` now
  states two invariants over generated documents — a render escapes no declared exception
  contract, and a document places nothing outside its own page box — plus value-level properties
  for `LayoutBox`, `EdgeInsets` and `ColorRgb`. `LayoutBox` is public and shipped and named by no
  test in the repository; no test read an `EdgeInsets` member, so `Horizontal` and `Vertical`,
  which the renderer's geometry check depends on, were unasserted. `ColorRgb` is the weaker case:
  a Barcodes test already pinned `FromHex` and the kernel conversion together through an emitted
  `1 0 1 rg`, so what is new there is per-channel coverage.

  The invariants are read out of the emitted content stream rather than computed from the layout
  code's own arithmetic, by a `ContentStreamReadback` helper that parses the operators the package
  actually emits: `Tm` and `Tj` for text, `re` for cells and backgrounds, `cm` for the single
  image placement, and `m`, `l` and `c` for separators and chart wedges. Every pattern is
  line-anchored, because `c` is a prefix of `cm`: an unanchored six-number curve pattern matches
  every image matrix as well as every real Bezier, which would feed a placement matrix into the
  extent as control points. Measured on a stream with two `cm` lines and one `c` line, the
  unanchored
  pattern returns all three and the anchored one returns the curve alone.

  Text is bounded by its measured width, not by its baseline origin. A left-aligned run wider than
  the page starts at a legal coordinate and escapes to the right, so an origin-only check misses
  it. Measured here, on a 200pt page with zero margins carrying a footer of 500 `W` at 12pt: the
  origin catches the centred band at x = -2732 and the right-aligned one at x = -5464, while the
  left-aligned band sits at x = 0 and only the width bound sees that its text ends at 5664. The
  reproduction is in the pull request description.

  The generators are split deliberately. They cover the range a caller uses today, where both
  invariants hold; the degenerate values sit beside them unused, so widening a property to a
  failing corner is a change to the property rather than a new fixture. Kernel's own render
  property restricts itself to finite coordinates and says so, which is why it never reached
  `PdfCanvas`'s unguarded number formatter.

  Two limits are stated in the code rather than left to be discovered. The page-box property is
  containment, not placement: any misplacement that stays inside the page passes, and dropping the
  halving from the band's centre-alignment arm or the header height from the content area both
  leave every property green, each measured. It also bounds geometry rather than ink, so a quarter
  of a point of border stroke outside a near-zero margin passes. And the generator holds its table
  cell word at two characters because generating it would turn #468 into a failing property, which
  belongs in the pull request that fixes it.

  Every property is pinned by mutation rather than by assertion. Placements are counted per
  element, because asserting merely that some text was shown does not discriminate: stubbing the
  paragraph renderer left all fourteen green, since the table cells and bands still emit literals.
  With the counts derived from the generated shape, stubbing either the paragraph or the list
  renderer now fails.

- **Clause coverage can now be measured against ISO 19005-2 itself, not against veraPDF's test
  ids.** `eng/data/iso19005-2-clauses.yml` lists every clause of the standard's clause 6, and
  `eng/clause-coverage.py` reports what checks each one. Measuring coverage against a validator's
  test ids makes that validator the population, so a requirement neither it nor this library checks
  cannot appear in any comparison between them: both sides agree by omission and the diff is silent.
  Against the standard's own clause list, 19 of the 73 file-scoped clauses turn out to be checked by
  neither, seven of them Level A accessibility requirements including alternate descriptions,
  replacement text and expansions of abbreviations. The inventory holds clause numbers and headings
  only; no normative text is reproduced, since the standard is not held as a file. Clauses that bind
  a conforming reader rather than a conforming file are marked and excluded, so a missing rule
  against one of those is not counted as a gap, as are the two that state which files a subclause
  applies to rather than a requirement. The report names every clause it excludes, because one
  dropped silently is the failure the inventory exists to prevent. (#418)

- **PDF/UA-1 §7.16-1 conformance check, and a password for preflight (#138).** A new rule,
  `UaEncryptionPermissionsRule`, reads an encrypted document's `/Encrypt` dictionary and reports an
  error when its `/P` entry does not have bit 10 set — ISO 32000-2 Table 22 requires every writer to
  set it, even though the accessibility restriction it once gated was deprecated in PDF 2.0, because
  PDF/UA-1 (ISO 14289-1, based on the earlier ISO 32000-1) still checks it. `PdfPreflight` gains four
  overloads — `DetectClaimedProfiles(byte[]|Stream, string?)` and
  `Validate(byte[]|Stream, PdfConformance, string?)` — that accept a password, so an encrypted
  document requiring one can now be validated at all; the existing overloads keep opening with no
  password and delegate to the new ones. `ConformanceCatalog` moves `7.16-1` from out-of-scope to
  implemented: the catalog still lists 106 PDF/UA-1 checks, and implemented goes from 104 to 105.
  (The 1.7.7 entry below describes 7.16-1 as needing "reader decryption" — that was the state before
  this release; the reader has decrypted since #97, and what was actually missing was this password
  parameter.)
- **`vellum-preflight` accepts `--password <pw>` / `--password=<pw>` (#138).** It threads through to
  both profile auto-detection and validation, so an encrypted document requiring a password can now
  be checked from the command line.
- **`PdfDocumentReader.Diagnostics` — a notify-and-continue channel for conditions the reader
  recovers from instead of aborting on.** Twelve `PdfReaderDiagnosticCode` values cover file
  structure and stream decoding for this release: five for cross-reference and object resolution
  (a rebuilt cross-reference table, a dropped orphaned object-stream member, an unreadable
  reconstruction candidate, an object whose header disagrees with the cross-reference table, and
  one whose generation does), and seven for `Filters.cs` — four `/Filter`/`/DecodeParms` shapes it
  already tolerated without saying so, the TIFF predictor applied at a `/BitsPerComponent` other
  than 8 (`UnsupportedPredictor`, added here; the underlying decode is fixed later in this same
  release, by #98, described in its own bullet under Changed), and the two paths that already
  threw (an unimplemented filter, the decoded-size cap).
  `PdfReaderOptions.MaxDiagnostics` (default 1000, tighten-only like `MaxDecodedStreamBytes` and
  `ReconstructionBudgetMultiplier`) bounds the list;
  past it, one `DiagnosticsSuppressed` entry records how many further reports were dropped instead
  of growing without limit. Purely additive: nothing that returned data now returns null, and
  nothing that used to succeed now throws. (#385)
- **`PdfDocumentReader.PageCount`, `Pages`, and `GetPage`: a page-tree walk over `/Root` →
  `/Pages` → `/Kids` (ISO 32000-2 §7.7.3).** `PageCount` is what the walk finds, never a node's own
  `/Count`. Table 30 makes the `/Kids` array and its descendants what "definitively determines the
  number of descendant pages", and real producers disagree with their own `/Count` often enough
  that trusting it would misreport page counts on ordinary files. Each `PdfReadPage` carries its
  `/MediaBox`, `/CropBox`, and `/Rotate` already resolved through the inheritance chain (§7.7.3.4):
  the nearest ancestor that defines a valid attribute wins over a farther one, and the page's own
  entry wins over all of them when it is itself valid. The walk uses the tree the reader actually
  descended, not a page's own `/Parent`, so a forged `/Parent` cannot redirect inheritance.
  `CropBox` is additionally intersected with `MediaBox` per §14.11.2.1. The walk is iterative,
  budgeted at 1,000,000 `/Kids` elements examined in total and capped at 256 levels of nesting and
  100,000 page leaves, and a repeated indirect reference to the same node, page object, or shared
  `/Kids` array is treated as a cycle and skipped. A dictionary that fails to resolve, or resolves
  to the wrong shape, is skipped rather than aborting the walk: eight new
  `PdfReaderDiagnosticCode` values (`PageTreeMissing`, `PageTreeCycle`, `PageTreeDepthExceeded`,
  `PageTreeLeafLimitExceeded`, `PageTreeKidNotDictionary`, `PageAttributeInvalid`,
  `PageTreeNodeMalformed`, `PageTreeNodeLimitExceeded`) report through the diagnostics channel added
  in #385 rather than throwing; a page tree the walk cannot use at all leaves `PageCount` at 0. The
  three codes that say the page list found so far is incomplete (`PageTreeLeafLimitExceeded`,
  `PageTreeNodeLimitExceeded`, and the first `PageTreeDepthExceeded` of a walk) are retained past
  `MaxDiagnostics` rather than risk being the one report a caller most needs and never sees: the
  leaf and node limits each end the walk the instant they are reported, so at most one of that
  pair, plus the depth code's first occurrence, is ever retained in the same walk. Computed
  lazily, on first access, and cached for the reader's lifetime. (#98)
- **A new option, `PdfReaderOptions.MaxFormXObjectDepth`, and ten new `PdfReaderDiagnosticCode`
  values in a `3xx` block reserved for content streams.** The reader now has an internal
  content-stream interpreter (ISO 32000-2 §7.8.2), shared machinery the two extraction milestones
  still ahead of it (text, then images) will build on; a caller cannot invoke it directly in this
  release, so the ten codes below cannot yet be reported to one. `MaxFormXObjectDepth` (default 32,
  tighten-only like the three resource limits it joins) is the one part of this a caller sets
  today: a ceiling on Form XObject recursion depth (§8.10) the interpreter enforces once something
  does call it, reporting `FormXObjectDepthExceeded` and continuing rather than recursing
  unboundedly. `Do` on a Form XObject brackets the form's own content in an implicit save and
  restore of the graphics state, marked-content nesting, and BX/EX compatibility depth, mirroring
  §8.10.1's own steps a) and e), so nothing the form does to any of the three leaks into the page
  that invoked it. The rest of the interpreter follows the same policy throughout: a malformed or
  unsupported construct is reported, not thrown, and interpretation continues past it. That is
  what the other nine codes describe: `ContentStreamLexError`, `UnknownOperator` (`Warning`
  severity: an operator this reader skipped is a best-effort reading, not proof the output is
  correct), `OperandStackMalformed` for a producer-side malformation (also covering a numeric
  literal past this reader's own `long`/`double` range, since what gets dropped there is the operand
  itself, not an operator or a push), `ContentLimitExceeded` for this reader's own processing
  ceilings instead (an operand-count, array-or-dictionary-operand token, `q`-depth, or
  marked-content-depth cap, plus two more for an inline image's dictionary: a value exceeding the
  same token cap, or the dictionary itself exceeding 64 key-value pairs), `FormXObjectCycle`,
  `FormXObjectBudgetExceeded`, `ResourceMissing`, `InlineImageMalformed`, and
  `ContentStreamTooLarge` (one 64 MiB decoded-content budget per page, shared between its own
  `/Contents` and every Form XObject it draws; each invocation of a form counts again, since the
  interpretation cost this bounds scales with how many times a form is drawn), charged against the
  budget as each `/Contents` element or form invocation decodes rather than only once all of them
  already have, so a `/Contents` array naming the same oversized stream many times cannot hold every
  decode in memory before the cap gets a chance to stop it. `Do` on a Form XObject also concatenates
  the form's own `/Matrix` into the graphics state's CTM (§8.10.1 b) before interpreting its
  content, so a caller reading the CTM from inside the form's own content sees the composed value,
  not the invoker's own CTM with the form's matrix left for it to apply separately. (#98)
- **Simple-font decoding for text extraction.** Type1, MMType1 and TrueType fonts map character
  codes to glyph names through StandardEncoding, WinAnsiEncoding, MacRomanEncoding, the built-in
  Symbol and ZapfDingbats encodings and `/Differences`, then to Unicode through the Adobe Glyph
  List (ISO 32000-2 §9.6.5, §9.10.2, Annex D), with `/Widths` and the standard 14 metrics for
  widths. Five diagnostic codes 400 to 404 report unreadable fonts, malformed encodings or
  widths, fonts with no route to Unicode, and unmapped glyphs. Text extraction itself lands in a
  later change. (#98)
- **Image extraction (#98).** `PdfDocumentReader.ExtractImages()` and `PdfReadPage.ExtractImages()`
  return every image XObject and inline image a page's content draws, including those inside form
  XObjects and, by default, inside annotation `/AP /N` appearance streams, in draw order. DCT, JPX,
  JBIG2, and CCITT payloads come back verbatim with their decode parameters; every other image comes
  back as its stored samples, with a lossless PNG on request: `TryEncodePng` for grey images at 1 to
  16 bits, RGB at 8 and 16, and indexed palettes over either at 8 bits and below; `TryEncodePngWithAlpha`
  additionally interleaves a matching soft mask as PNG alpha, when the parent image and the mask
  both map to the same 8- or 16-bit depth PNG's alpha-carrying colour types require. Nothing is
  colour-converted or re-encoded, and `/Decode` is exposed but never applied. Twelve diagnostic
  codes, 500 to 511, report what could not be extracted and why.
- **Text extraction from simple fonts (#98).** `PdfDocumentReader.ExtractText()` and
  `PdfReadPage.ExtractText()` return the text a page's content draws — Type1, MMType1, and
  TrueType fonts only, through the simple-font decoding added above; Type0, Type3, `/ToUnicode`,
  predefined CMaps, `/ActualText`, `/ReversedChars`, and word- and paragraph-aware line grouping
  are not implemented yet. Concretely, the word-aware gap means no space is synthesised for a
  positioning gap: `[(Hello) -500 (World)] TJ` extracts as `HelloWorld`, not `Hello World`. Line
  grouping IS rotation-aware: a rotated page's baseline stays one line rather than opening a new
  run per glyph. Positioned by ISO 32000-2 §9.4.4's text-space matrix arithmetic (`Trm`, and the
  per-glyph and `TJ` advances) and joined into lines wherever the baseline changes — a font set by
  `Tf` before a Form XObject with its own `/Resources` is invoked, and never re-set inside the
  form, resolves against the resources in effect when `Tf` ran, not the form's, per §9.3.1
  Table 103. An ExtGState's own `/Font` (§8.4.5 Table 57) sets font and size the same way, without
  needing a `Tf` at all; Table 57's own text requires its first element to be an indirect
  reference to a font dictionary, but a direct font dictionary there is accepted and used too,
  since it resolves the same way and rejecting it would trade a working font binding for an
  unresolvable one. Word spacing applies only to a single-byte code 32 per §9.3.3; a code with no
  Unicode route still advances the text matrix so later glyphs keep their position, contributing
  no character. Annotation appearance streams are excluded, unlike `ExtractImages()`: §12.5.5
  makes an appearance a rendering convenience layered on the page, and extraction draws that line
  for text where it does not for images. Four new diagnostic codes: `ExtGStateFontMalformed` (310,
  an ExtGState `/Font` array not matching Table 57's own shape), `FontTypeUnsupported` (405, a font
  this reader cannot decode yet), and, in a new `6xx` text-extraction block,
  `TextExtractionLimitExceeded` (600) and `TextShownWithoutFont` (601, a show operator before any
  `Tf`).

### Changed

- **Three rule justifications now derive from the clause rather than from veraPDF, and one of them
  reached the caller.** `ActionRule` claimed §6.5.1 "is an allow-list", and separately claimed
  derivation from the specification text while a comment a hundred lines below justified its
  null-`/S` branch by describing veraPDF's predicate. The clause is written as three prohibitions.
  What makes the seven-type allow-list correct is §5.1, which permits any valid ISO 32000-1 feature
  the standard does not forbid: subtract the eleven types §6.5.1 forbids from the eighteen ISO
  32000-1 Table 198 enumerates and exactly those seven remain, so for every type the base standard
  defines the two formulations agree. `A2aContentItemTaggingRule` reports a warning rather than an
  error because §6.7.3.3 states granularity as a *should* and not a *shall*, not because veraPDF's
  profile lacks the check; its diagnostic message no longer names veraPDF to the reader, and now
  says what to do about the finding rather than only how to make the build fail on it. Behaviour,
  rule ids, clause strings and severities are unchanged. The generated provenance count in
  `docs/pdf20-conformance.md` moves accordingly, from 50 of 71 rule classes naming veraPDF to 49.
  (#418)

- **TIFF predictor 2 at 1, 2, 4, and 16 bits per component (#98).** `FlateDecode` and `LZWDecode`
  streams with `/Predictor 2` at those depths are now un-predicted per ISO 32000-2 §7.4.4.4. Before
  this change the rows were copied through still differenced, with an `UnsupportedPredictor`
  diagnostic saying so; that code is no longer raised by anything.
- **`PdfObjectParser.ParseReal` now rejects an out-of-range real literal with
  `InvalidDataException` instead of letting `PdfReal`'s constructor throw `ArgumentException`.**
  A real number with 310 or more integer digits parses to +/-Infinity under `double.TryParse`
  (ISO 32000-2 §7.3.3's implementation-limited range, Annex C.2 / Table C.1, informative); every
  other malformed-input path in this parser already surfaces as `InvalidDataException`, and this
  one now matches, reachable by any caller resolving a real number, not just the page-tree walk
  that first exposed the mismatch. `PdfReader.Open` now throws `InvalidDataException` for such a
  literal where 2.3.0 threw `ArgumentException` out of `PdfReal`'s constructor (2.3.0's
  `ParseReal` had no non-finite guard at all). The page-tree walk, new in this release, does not
  let this propagate: it catches the exception per object and reports a diagnostic
  (`PageTreeMissing`, `PageTreeKidNotDictionary`, `PageTreeNodeMalformed`, or
  `PageAttributeInvalid`, depending on where the literal sits) instead of throwing. (#98)

- **The password-protected-file message now says which of two outcomes happened.** No `--password`
  was given, or an empty one was (`--password ""`), and either way it prints "supply it with
  --password"; a non-empty `--password` that does not open the file prints "the supplied
  --password does not open it". (#138)
- **Encrypted documents written without `PdfPermissions.Extract` emit different `/P` and `/Perms`
  bytes.** Bit 10 of `/P` is now always set, so a byte-for-byte diff against the same document
  encrypted with an earlier version will show this difference, and the permissions such a
  document reports on re-opening now include `Extract`. Documents written with `Extract`
  (the default, since `All` includes it) carry the same `/P` value as before. See Fixed, below,
  for why. (#397)
- **A preflight finding's message text changes for a named value longer than 32 characters, and for
  any message longer than 1024 characters.** Ten rule sites that quote a producer-supplied name (a
  stream `/Filter`, an action `/S` or named action `/N`, an annotation `/Subtype` or an extra `/AP`
  key, a composite font's `/Encoding` CMap name in two rules, a `/RoleMap` key, a `/Perms` key, a
  blend mode) now keep the first 32 characters followed by `... (N bytes)`, and every
  `PreflightAssertion.Message` past 1024 characters ends in `... (N chars)`. `vellum-preflight`'s
  text, JSON and SARIF output carries the same text. Verdicts, rule ids, clauses and assertion
  counts are unaffected, and at these ten sites a message whose named value is 32 characters or
  shorter is byte-identical to before. See Fixed, below, for why. (#403)
- **A preflight "Rule evaluation failed" finding's excerpt of the token that broke the underlying
  rule drops from 979 characters to 32.** `PdfPreflight`'s per-rule catch wraps a rule's thrown
  exception message verbatim behind a fixed "Rule evaluation failed: " prefix, and #403 already cut
  the whole assertion message — prefix included — at 1024 characters, leaving the token itself 979
  of those before this change. What changes here is where the cut happens: the Reader sites
  described under Fixed below now excerpt to 32 characters at the throw itself, so the wrapped text
  arrives short and the 1024-character sink cut has nothing left to do on this path. Every other
  finding is unaffected. (#406)

- **The generated-inventory gate now runs on the directory its own generator reads.**
  `docs-inventory.yml` triggered on `docs/pdf20-conformance.md`, the generator, and itself, while
  `rule_class_provenance()` in that generator reads `src/VellumPdf.Conformance/Rules/` and derives
  six of the figures published on the page, among them how many rule classes claim clean-room
  derivation and how many of those also name veraPDF. A pull request editing only rule comments
  therefore moved the published figures with the gate silently skipped. The workflow's own header
  claimed the filter covered everything that could cause drift, which stopped being true once the
  generator started reading source. That directory is now in both path lists, and the header says
  what the wider filter costs: ordinary source edits pay a run, and because `--check` regenerates
  the whole page, upstream drift can now fail a pull request that caused none of its own. It matters
  now because every batch of the #418 and #428 re-derivation edits exactly those comments, so the
  disclosure measuring the sweep would have gone stale as the sweep ran. (#418)

### Fixed

- **A language-tag rule reported "Rule evaluation failed" for a tag it had already judged
  (#500).** Both `/Lang` syntax rules, the PDF/A-2a one and the PDF/UA-1 one, matched their
  pattern under a 50 millisecond match timeout. A match timeout is measured against elapsed time
  rather than work done, so a thread that loses its slice part way through exceeds it on an input
  that needs microseconds. The eight-character tag `xyz!!bad` timed out on a CI runner executing
  seven test assemblies at once, and the rule replaced its finding with an evaluation failure. A
  loaded machine does the same thing to a consumer, and `IsCompliant` turns on the result, so this
  was not only a flaky test.

  The pattern never needed the guard. A hyphen separates each subtag and appears in neither
  subtag's character class, so once the one-to-eight quantifier gives back a character the next one
  cannot match and the alternative dies at once. Two independent differential runs, each over a
  million inputs, found the interpreted, compiled and non-backtracking engines agreeing on every
  one. Burning 50 milliseconds takes megabytes of language tag.

  So the guard is gone rather than raised, and the pattern runs on the linear-time engine, which
  makes linear time a guarantee of the engine rather than a property of this pattern that a later
  edit could lose. There is a second reason, which matters more in practice: under Native AOT, which
  this repository publishes the command-line tool with, `RegexOptions.Compiled` has no run-time code
  generation available and quietly falls back to the interpreter. Its constructor there allocates
  the same bytes as the interpreter's, which is how you can tell. The linear-time engine is faster
  than both on that binary. It is slower per match on the just-in-time stack, which is what the
  packages run on otherwise, and that cost is recorded in the code beside the decision: one match
  runs per structure element carrying a language tag, so the arithmetic stays comfortable.

  What is asserted is the decision, not a duration: a test reads both patterns and fails if either
  regains a finite timeout or drops the linear-time option. Provoking thread starvation is not
  something a test can do reliably, and a test that tried would be the wall clock being removed.

  **One thing this does not fix.** Both rules accept a language tag ending in a line feed. .NET's
  `$` matches before one; the predicate both rules cite as a source does not, and neither does
  RFC 3066's grammar. veraPDF 1.30.2 fails all three forms of it on both profiles, and this library
  passes them, so it is a false accept. The pattern is untouched here, both rules now say so, and it
  is recorded as D6 in `docs/conformance-divergences.md` and filed as #507. Fixing it is sequenced
  behind #511, a reader defect that keeps both bytes of a CRLF where ISO 32000-2 7.3.4.2 requires
  one line feed, because that bug is currently the only thing making the CRLF form fail.

- **Refusals named the page size instead of the input, and several inputs saved a document a reader
  cannot use (#478, #481).** What each input did before is not uniform, so it is stated per input
  rather than per group.

  **Already refused, with the wrong message.** A NaN or positive-infinity font size on a paragraph
  run, and a `ColSpan` below one in the row that sets a table's column count, both raised "an element
  is too tall to fit on a single page". The element was not too tall, and the remedy the message
  offered — reduce the content or enlarge the page — could not help. A table with no cells at all
  raised the same thing and now says it resolved to no columns. The exception type and the place it
  is raised are unchanged for these.

  **Rendered, but silently dropped the caller's content.** A `ColSpan` below one in a row that does
  not set the column count left the rest of the table drawing normally while the cell itself was
  never reached.

  **Saved a document whose content stream a reader cannot use.** A zero image extent writes a
  transformation matrix with no inverse: a zero width gives `0 0 0 0 10 390 cm`, a zero height
  `280 0 0 0 10 390 cm`. ISO 32000-2, 8.3.4, NOTE 3 records that a matrix whose a, b, c and d
  entries are all zero maps every user coordinate to the same device coordinate so there is no
  unique inverse, and that painting through one "can result in unpredictable behaviour"; that note
  is informative rather than a requirement, and its scope is painting graphics objects generally.
  A non-finite extent writes `NaN 0 0 NaN 10 NaN cm`, where the token is not a PDF number. The same
  went for a non-finite font size on a table cell or a running band, a non-finite cell padding, and
  a non-finite table border or separator line width.

  **The extent check is on the token, not the value.** `PdfCanvas` formats coordinates to five
  decimals, so anything under 5e-6 in magnitude is written as `0` and the matrix is singular anyway.
  Measured at the boundary: 5e-6 writes `0.00001`, 4.9e-6 writes `0`.

  **A positive-infinity leading no longer raises the too-tall message.** It was taken by the
  positive branch of the resolved leading while a NaN leading fell through to the font size, so it
  was an unfixed instance of this same defect. Every non-finite leading is now treated as automatic,
  which refuses nothing that used to render.

  **Every pie chart refusal named a private field.** All six reported `_chart` as the offending
  parameter, a name that appears nowhere in a caller's code; each now names the property that was
  set.

  **What is deliberately still accepted**, each rendered and its operator read, because refusing it
  would turn a working document into an exception: a font size of zero or less, which reaches the
  stream verbatim as `/F1 0 Tf` or `/F1 -12 Tf`; a `RowSpan` below one, which behaves as one; a
  negative image extent, which writes a valid matrix that mirrors the image and which #472 left that
  way deliberately; a positive-infinity image width, which #472's over-wide clamp resolves to the
  content box before anything sees it; and a zero separator line width, since `0 w` asks for the
  device's thinnest line rather than a degenerate matrix. These are contract tightenings for the
  next major, and each is pinned by a test asserting the operator it emits.

- **A table's column count came from its first row and ignored a column span on a later one, an
  explicit widths array was applied literally, auto widths were never capped, and a cell wider
  than its column drew off the page (#480, #477, #468, #473).** `TableGridResolver` and
  `TableRenderer`'s cell text path, fixed together because the plan's own analysis found that any
  one alone reintroduced another.

  `Resolve` took the column count from `table.Rows.FirstOrDefault()` alone, so a row after the
  first with more cells than it lost every one of them past that count: `DrawRow`'s own
  `while (col < _colWidths.Length)` loop had no column to put them in. The count is now the widest
  row, not the first — widest by a row's own `ColSpan` total as well as by its cell count, since a
  wider `ColSpan` on a later row was capped by an earlier row's cell count exactly the same way.
  Measured, page 400x300 at 10pt margins, row 0 with two ordinary cells and row 1 with a plain
  cell plus a `ColSpan = 2` cell: before this fix the grid resolved two columns at 190pt each and
  the spanning cell drew at 190pt, one column's width; it now resolves three columns at 152, 152
  and 76pt, and the spanning cell draws at 152 + 76 = 228pt. Both shapes keep every literal inside
  the content box, so this half of the fix is not recovering content the extra-cell case lost — it
  is honouring a span width the caller set and the old count silently discarded, and any existing
  document with this shape resolves to different column widths after this fix. Reading a row's
  `ColSpan` total now runs inside a `checked` block: the `LINQ Sum` this loop replaced already
  threw `OverflowException` on a per-row total past `int.MaxValue`, and an unchecked `+=` would
  have turned that loud failure into a silently wrapped column count and a quietly wrong document.

  An explicit `SetColumnWidths` array was copied into `ColWidths` verbatim. An array shorter than
  the resolved column count silently dropped the trailing columns at the array boundary, and a
  zero entry rendered at zero width even though `TableElement.ColWidths` and `SetColumnWidths`
  both document zero as meaning auto and neither implemented it. Both are now reconciled against
  the column count: a missing or zero entry means auto, and the auto columns take the width left
  over after the explicit ones, weighted by content and floored at their own minimum content
  width. A negative entry advanced `x` backwards for every following column; refusing it would
  turn a document that renders today into a thrown exception, which a patch release should not do,
  so it is clamped to the same auto meaning as zero instead — a maintainer decision, since the plan
  left it open. A non-finite entry (`NaN`, positive or negative infinity) cannot be honoured
  either, and its old behaviour did not merely misplace a column: measured on a 400x300pt page at
  10pt margins, an explicit `NaN` width put the literal token `NaN` in that column's own width
  operand and in the `x` operand of every following column, positive infinity put `Infinity` and
  negative infinity `-Infinity` in the same places. The file itself stayed well formed — the
  content stream is what stopped conforming, and no validator was run against it to call it
  anything stronger — but a non-finite width is now classified as auto along with the other three,
  so four inputs mean auto, not two.

  When the explicit columns are scaled down to what the auto columns' content floors leave them,
  and those floors alone already exceed the available width, the explicit columns are no longer
  scaled to a budget of zero: doing so zeroed every explicit column while the auto columns kept
  their own unreduced floor, moving the same collapse the auto-width cap below exists to prevent
  from the auto side onto the explicit one. Measured, page 400x300 at 10pt margins, an explicit
  200pt column next to an auto one holding a single 100-character run of "W" with no spaces (a
  floor far wider than the whole available width on its own): the explicit column now resolves to
  65.74pt and the auto column to 314.26pt, both above zero, rather than 0pt and 380pt.

  `AutoWidth` floored each column at its minimum content width and never capped the sum, so once
  every column's floor alone was wider than its proportional share, the total exceeded the
  available width with nothing pulling it back. Measured on a 400pt page, 60pt margins, three
  auto-width columns at Helvetica 24pt — a content box ending at x 340 — on the word family "W"
  followed by g's: the rightmost cell's right edge sat at 340 through five characters, 364.128 at
  six (past the content box), and 404.16 at seven (past the page). Every column is now scaled down
  proportionally when the floors overrun the available width, whether the sum came from
  `AutoWidth` or from an oversized explicit array; either way an auto column's own floor is kept
  out of that scale-down as long as the explicit columns can absorb the correction on their own,
  so a floor is not pushed below what its own content needs.

  `WordWrapLines` emitted a word wider than the column whole. Measured on a 400x900pt page at 50pt
  margins, a 300pt column (288pt inner width), a cell holding 60 "W"s at 10pt: before the fix that
  drew as one 60-character literal at `Tm` x -83.2 under Centre and -222.4 under Right, both off
  the page. It now hard-breaks at character granularity, the same behaviour
  `ParagraphRenderer.HardBreakWord` already has for a paragraph line (#472) — kept as a separate
  copy, since the two callers differ in what they know about their own box. The centre and right
  offsets are floored at the cell's own left edge for the one case a break cannot avoid, a single
  over-wide rune: measured on a 200x600pt page at 50pt margins, a 20pt column with zero padding,
  one "W" at 106pt, `Tm` x -30.064 under Right and 9.968 under Centre before the fix, both now
  land on the column's own left edge. That floor keeps the line's *origin* inside the cell, not
  necessarily the glyph: measured on a 120pt-wide page at 50pt margins, the same 20pt zero-padding
  column and 106pt "W", the origin still floors to 50 and the glyph's own right edge, 150.064,
  still leaves this narrow a page — an accepted limit, not a claim this fix does not make.

  `WordWrapLines` also decided whether a word started a fresh line by testing `lineW == 0`, a
  measured advance rather than an emptiness flag, so a word whose advance is genuinely zero —
  Helvetica's DEL (U+007F) among the 38 code points that do (#470) — left the line buffer holding
  a pending, un-flushed line while `lineW` still read 0. The next over-wide word then believed it
  was starting fresh too, pushed its own hard-break fragments ahead of the pending one, and the
  pending line was flushed only at the very end of the method, after content that followed it in
  the source. Measured, a 60pt column at Helvetica 20pt holding U+007F, a space, and eight "A"s:
  before this fix the stream drew "AAAA", "AAAA", then U+007F last; guarding on
  `lineBuilder.Length == 0` instead — the same test `ParagraphRenderer` already uses — restores
  source order. Only a zero-advance character can reach the path, but calling the consequence
  invisible was wrong in two ways, and both are measured. The space between such a character and
  the next word came back, so following glyphs shift by a space's advance. And the line count can
  go up rather than down: a cell holding U+0001, U+0002, U+0003 and then "AAAA" in that 60pt column
  drew one line in a 24pt row before and draws two in a 48pt row now. Across a sweep of 9,607 cell
  strings built from the zero-advance codes, 479 gained a line and none lost one, and the drawn
  glyph sequence disagreed with the source in 399 cases before and none after.

  `TableRenderer.WordWrapCount` no longer carries its own line-counting walk; it delegates to
  `WordWrapLines(...).Count`, the same list `Draw` paints from. The two were not merely at risk of
  drifting apart — they already disagreed. The old walk counted a line for every word pushed to a
  fresh line, including a trailing empty token from a cell string ending in a space that does not
  fit the column, and `WordWrapLines`'s own trailing `if (lineBuilder.Length > 0)` never turned
  that into a drawn line. The disagreement is one-sided: across a random sweep of cell strings in a
  40pt column at Helvetica 12pt, every case found had the old walk counting a taller row than what
  was drawn and none a shorter one. How many is a property of the sample rather than of the defect,
  so it is not quoted here: two independent sweeps over different alphabets found 152 and 744 in
  4,000. Known-answer case, which is not sample-dependent: the cell `"AAAAii "` in the same column drew one line in a row sized for
  two (28.8pt) before this fix, and now resolves to the 14.4pt row the single drawn line needs —
  a document whose cell text ends in a space that does not fit gets a shorter row than before,
  which is the corrected height rather than a side effect, but a geometry change all the same.

  **One consequence of measuring the cell correctly is a new way to fail rather than a new way to
  draw.** Hard-breaking an over-wide cell word (above) can make a row taller than the page has
  room for, where the base drew the overrun off the page instead of refusing it. Measured, a
  100pt column with zero padding on a 400x200pt page, a cell holding 300 "W"s at 10pt
  (the fixture's own explicit size; `TextStyle.FontSize` defaults to 12): the base drew one line past the page edge; this pull request hard-breaks it into enough
  lines that the row no longer fits a 200pt page height, and `Document.Save` now raises "An
  element is too tall to fit on a single page and cannot be rendered." where it previously
  produced a document. This is not a new exception type and not new validation — `DocumentRenderer`
  already raises it for any other element whose measured height exceeds the page — and the
  alternatives were drawing off the page, as the base did, or silently discarding the overflow. A
  document that depended on the base's off-page overrun to avoid this exception will now raise it.

  The row axis, the spans, and the list defects this same plan identified are a separate pull
  request; three corpus fixtures pin that a header row's own position, a table whose margin
  exceeds its row height, and a two-row rowspan are all unmoved by this one.

- **A `RowSpan` cell's text was drawn twice, and a tagged spanning cell emitted no span attribute
  at all, so a table with a span of three or more could not be PDF/UA-1 conformant (#480).** A span
  of exactly two passed, but only because the duplicate draw happened to supply the grid slot the
  missing attribute should have. The span half of the row-axis work, held back from the pull request
  above after the first attempt at the attributes introduced a conformance regression of its own.

  `DrawRow` drew a spanning cell at its origin row across the combined height of every row it
  covers, then drew it again when the span map reached the last covered row: the same cell,
  recomputed to the same height, a second time. Measured on a two-row table with a `RowSpan = 2`
  first cell, its text occurred twice in the content stream before this fix and once after.
  Untagged that was duplicate operators. Tagged it was also a second structure element for one
  cell, parented to the wrong row, because the second call passed the span's origin row: a span
  starting in a header row produced a header cell carrying `/Scope /Column` inside a row of data
  cells. The existing regression test asserted only that the text appeared, which passed either
  way; it now asserts the count.

  Nothing in `VellumPdf.Layout` wrote `/RowSpan` or `/ColSpan`. ISO 32000-1:2008 Table 349 defaults
  an absent value to 1, so a spanning cell's single structure element claimed a one-by-one slot and
  the row it covered read one column short. ISO 14289-1:2014 clause 7.5 requires a table header to
  be tagged according to that table, and veraPDF 1.30.2 refused such a document on its row-width
  check. The duplicate draw above had been accidentally supplying the missing slot, for a span of
  exactly two, so deleting it without the attributes would have turned a compliant document
  non-compliant. A span of three or more was already refused before either change.

  `PdfStructElem` carries the two attributes as new properties, `TableRowSpan` and `TableColSpan`,
  merged into the same `/A << /O /Table … >>` dictionary that already held `/Scope`. Neither is
  written when its value is 1 or less, so a cell that does not span keeps the exact bytes it had.

  **The emitted value is the span the renderer applied, not the span the caller declared**, and the
  difference is not cosmetic. The first draft of this change let a cell declaring more rows than the
  table holds claim them: on a two-row table, a declared 5 and a declared 50 each failed veraPDF's
  row-width check, and a declared `int.MaxValue` produced no verdict at all, because veraPDF tried
  to allocate a row array of that size and abandoned the job. A header row carrying a span was worse, since the header run
  is repeated at the top of every continuation page while the span's occupancy is keyed to the row
  it was declared over: the row below a repeated header drew all of its own cells while the header
  claimed to cover one of them, which took a three-page document from compliant to two failed
  checks. A cell now spans the run of rows the page it is drawn on actually draws, capped by the
  declared count, and the paint and the attribute come from that one number.

  `/ColSpan` is bounded the same way, for a narrower reason. A span wider than the widths the caller
  supplied is not an overrun, because the grid widens to the widest row's own span sum (#485). But a
  cell does not always start where its own row's earlier cells left it: a span from an earlier row
  advances the column by that cell's width instead. A row of one `ColSpan = 2` cell sitting under a
  row that sums to three columns and spans its first two downward starts at column 2 of 3 and gets
  one column, and the first draft of this change let it claim two. This moves no drawn byte, only the
  attribute, because the painted width was already bounded by the columns that exist.

  A row every column of which is covered by a span from an earlier row contributes no cell, and now
  gets no row element either. A row element with no children and no page reference describes
  nothing.

  **What this moves for a document that renders today.** A spanning cell's text stops being drawn
  twice, which changes the bytes of any table whose span actually covers a row below it. A span
  declared on the last row, or past it, was already drawn once and is unmoved: measured on two such
  documents, both come out identical over their decompressed content streams. Whole files are not
  comparable at this layer, because two runs of the same build differ in their XMP timestamps and
  document identifier.

  A repeated header cell carrying a span is painted one row tall on a continuation page rather than
  two, where it used to overlap the first data row's own rectangle.

  A table with no span at all moves only if it holds a row that draws no cell, which loses its empty
  row element. That is a fix rather than a side effect. Measured on a tagged three-row table with no
  span anywhere and the middle row left empty: veraPDF 1.30.2 refuses it on the base, reporting
  "Table rows 1 and 2 span different number of columns (2 and 0 respectively)", and accepts it
  after.

- **A data row before a later header row was drawn by neither of `TableRenderer`'s two draw loops,
  and a table's own margins were deflated a second time on top of `Layout`'s (#480).** The row
  axis this same plan identified, following on from the column fixes above.

  `FindHeaderRowIndices` collected every `IsHeader` row wherever it sat in the table, so
  `dataStartRow` — `headerRowIndices[^1] + 1` — always started past the *last* header while the
  header loop only ever drew the rows that list held. Measured on page 400x300 at a 10pt document
  margin, rows H0 (header), D1 (data), H2 (header), D3 (data): before this fix H0, H2 and D3 drew
  and D1 reached neither loop; it now draws all four, since a header after a data row is treated as
  an ordinary row instead of extending the repeatable run. `AddRow` and `AddHeaderRow` document
  that narrower guarantee now: a header row repeats across continuation pages only while it belongs
  to the table's leading contiguous run.

  `Layout` deflated `context.Area` by `_table.Margins` and stored the result in `_occupied`; `Draw`
  deflated `_occupied` by the left, top and right margins a second time. Below the row's own height
  this shifted the table on both axes rather than losing anything: measured on the same page and
  document margin, one row, a 10pt table margin put the cell text's origin at x 36 rather than 26,
  which is the document margin plus the table margin twice plus the cell's own 6pt left padding.
  At or above the row's height the row was lost outright, because `_occupied`'s height holds exactly
  the rows that fit with no margin allowance in it, so the second top deflate ate into that height
  directly. The threshold is exact rather than approximate. Sweeping integer table margins from 0 to
  60 on a single-cell table, the first margin that draws no text at all is 20, 32 and 44 at font
  sizes 10, 20 and 30, which is the emitted row height in each case (`FontSize * 1.2` plus the
  cell's default 8pt vertical padding). After the fix every margin across that sweep draws its row.

  **What this moves for a document that renders today.** Every table with a non-zero left or top
  margin shifts by exactly that margin, because `Draw` now reads `_occupied` directly. A right or
  bottom margin moves nothing, since neither took part in positioning. A caller who compensated for
  the doubling by halving their own table margin will see their table move.

  `Layout`'s geometric stop test is unchanged. Replacing it with an explicit end-row field was
  proposed on the grounds that the test drops a row once the geometry drifts. Sweeping page heights
  from 60 to 400 in quarter-point steps against table margins 0 to 19.75 in the same steps, 108,880
  documents holding a twelve-row table: 107,320 rendered and drew all twelve rows, 1,560 raised the
  too-tall exception because a 20pt row does not fit what a large table margin leaves of a short
  page, and none drew a wrong number of rows. There is no known input it loses a row on.

- **A running band wider than the content box was drawn off the page (#365).** `DrawBandText`
  measured the whole resolved template, positioned it by an alignment formula that had never been
  given a bound, and emitted every glyph. Measured on a 200pt page with zero margins and a footer
  of 500 `W` at 12pt: the centred band was placed at x = -2732 and the right-aligned one at
  x = -5464, while the left-aligned one started legally at x = 0 and ran to 5664. In every case all
  500 glyphs reached the content stream.

  The band's text is now cut to the longest prefix that fits, walking forward and stopping rather
  than measuring the whole string, so the work is proportional to what fits rather than to what was
  passed. The width that comes back is bounded by the content width, which is what makes the
  alignment arithmetic safe: no clamp is needed because no arm can place a bounded run outside the
  box. The cut prefers the last word boundary, because a template ending in a page number cut
  mid-token would show a number that is simply wrong where dropping the token shows none. When
  nothing fits, nothing is emitted at all, not even the marked-content pair, since setting a font
  registers it as a page resource, so an empty band would otherwise add an entry to every page's
  `/Font` dictionary and its font object to the file.

  A band that already fitted keeps its exact bytes from this change, with one exception, and that
  is measured rather than assumed: the decompressed content streams of nine fitting-band
  configurations hash identically across it — three alignments over three templates — and the
  before build was confirmed not to contain the fix first, since equal hashes would otherwise only
  prove the same build was measured twice. Reviewers extended the same check to twenty-one
  configurations, adding embedded-font bands and bands containing escaped characters, without
  finding a difference.

  The exception is a band whose template is empty. That previously emitted a text object showing an
  empty string and now emits nothing, which removes five lines per band placement and, on a
  document whose only text was such a band, that band's entry in the page's `/Font` dictionary and
  the font object it pointed at. The dictionary itself stays, empty, because every page gets one
  unconditionally. So two changes here move bytes for a document that was already fine: this one
  for an empty template, and the colour change below for every band that draws.

  When the whole string fits, its width comes from one measurement of the whole string rather than
  from the walk's running total, because the metrics sum integer thousandths and scale once at the
  end while the walk scales each piece. That was originally justified as preventing a visible
  shift, which measurement does not support: every sweep of the two orders put the drift below
  1e-11pt against an output format of five decimals, and substituting the running total moved no
  byte of any content stream measured. The whole-string measurement is kept because it is the more
  accurate width and costs nothing on a path that has already measured every piece.

  The bound has one hole, and the code states its consequence rather than only its mechanism. A
  glyph may advance zero: 38 code points do in every face, and every character does in Symbol and
  ZapfDingbats, the two of the fourteen Standard 14 faces with no width table. So a band in one of
  those two faces measures zero however long it is, is never cut, and is still positioned from a
  width of zero — the defect this fixes, surviving for those two faces, with no report to the
  caller. Measured: a 500-glyph Symbol footer on a 300pt page emits all 500 glyphs. They are a
  supported configuration rather than a dead corner, since the font resource omits `/Encoding` for
  exactly them so their symbolic encoding applies. The metrics gap is #470, and it cannot be closed
  from the layout engine, which has no width to work from.

- **A running band ignored its own colour and inherited the page content's (#365).**
  `TextStyle.Color` was dropped on the band path while the paragraph and table renderers both
  honour it, and it is worse than dropped: neither of those two brackets its fill colour in
  `q`/`Q` — the image and chart renderers do bracket theirs, and the chart's own comment says it
  does so to stop exactly this — and a band is drawn after the page's content, so the band took
  whatever colour the last paragraph or cell left set. Measured on a page whose body was red and whose footer style asked for blue, the
  band's own text object held no `rg` operator at all and the footer rendered red. The colour a band
  showed was therefore a property of whatever happened to be drawn above it.

  This change moves bytes for every banded document that was already correct: it gains one colour
  operator per band per page, wherever the band emits any text. A band
  that fits nothing returns before the colour is set and gains none. Measured on a
  twelve-band-placement document, colour operators go from 30 to 42, and the relation held at every
  page count swept: the delta is twice the page count for a two-band document.

- **The too-tall exception blamed the element when a running band was what shrank the content box
  (#365).** Both pagination passes threw one message for every cause: reduce the element's content
  or increase the page size. With a band set that points at the wrong thing and suggests a remedy
  that cannot work, because the element never changed. The consumer who reported this lost a first
  reading to it. The message now names the margins and the bands and prints both against the page
  height, so its figures close: 200.0pt of page less 20.0pt of margins less 18.4pt of bands leaves
  the 161.6pt it reports. An earlier draft printed only the page and the bands, inviting a
  subtraction that lands 20pt off, and omitted reducing the margins from the remedies — the same
  fault it was replacing. The no-band wording is unchanged byte for byte, so the existing control
  test still passes untouched.

  Writing a test to pin the new message turned up a second defect: exception messages across
  `VellumPdf.Layout` interpolated their figures with the current culture, so a content area printed
  as `161,6pt` on a comma-decimal machine and `161.6pt` on an English runner, and a test pinning
  any of them would pass on CI and fail locally. All ten exception messages in the assembly that
  interpolate a floating-point figure now format invariantly: six in `DocumentRenderer` and four in
  `PieChartRenderer`. Getting to that count took two corrections of its own. The first pass fixed
  four of the six in `DocumentRenderer` and claimed all of them, which the same file falsified. The
  second wrapped two messages in `LayoutImageRenderer` as well and said twelve, but
  `PdfImageXObject.Width` and `Height` are `int`, so those two carry no separator to vary and the
  wrappers were no-ops; they are reverted. Left alone deliberately for the same reason:
  interpolations of integers and enumeration members, and `LayoutBox.ToString`, which is a shipped
  public member rather than a message.

- **Sixteen PDF/A clause citations named clauses that say something else, and several reached the
  emitted output.** `FontEmbeddingRule` cited ISO 19005-2 §6.3.4–§6.3.5 for font embedding, in its
  summary, its remarks, its `RuleId` and its `Clause` property. Clause 6.3 of ISO 19005-2 is
  Annotations: it has four sub-clauses ending at 6.3.4, "Display of annotation contents", and there
  is no 6.3.5 at all. Those are ISO 19005-1 numbers, where 6.3 is Fonts. Embedding is §6.2.11.4.1,
  with §6.2.11.4.2 for subsets. The rule now emits `ISO19005-2:6.2.11.4.1-font-embedding` as its id
  and `ISO 19005-2:2011, 6.2.11.4.1` as its clause, so a caller matching either of the old strings
  will see the new one. That correction also reaches the command line: `vellum-preflight` reconciles
  a descriptive rule id against the catalogue by clause, and clause `6.3.4` matched no catalogue
  entry while `6.2.11.4.1` matches two. On a file that fails font embedding, those two checks were
  therefore reported as **passed** and are now reported as inconclusive, so the summary counts move.
  Measured on `GoldenTests.StandardFont_rawBytes.verified.pdf` at profile 2b: passed 132 to 130,
  inconclusive 9 to 11, with `6.2.11.4.1-1` and `-2` the two that moved. That is the honesty failure
  `ClausePassedHonestyTests` exists to prevent, and the wrong clause string was hiding it. Eight
  more of the same kind are corrected alongside them, in `PdfDocument` and `SrgbIccProfile`: three
  cited §6.3.1, Annotation types, for the `/Encrypt` prohibition that lives in §6.1.3, one of them
  inside a thrown exception message a caller reads; five cited §6.2.2, Content streams, for the
  output intent in §6.2.3, and two of those also called the output intent required at every
  conformance level, where §6.2.4.3 makes it conditional on the file using uncalibrated device
  colour. It took three passes to find them all, each prompted by a reviewer observing that the one
  before had stopped short. `PdfConformance` carried three more of the same kind in a single doc
  block: font embedding at §6.3.3, the `/Encrypt` prohibition at §6.3.1 and the output intent at
  §6.2.2, which are Annotation appearances, Annotation types and Content streams. They are now
  §6.2.11.4.1, §6.1.3 and §6.2.3. `PdfDocument` repeated the §6.3.3 font claim. Each replacement was
  read in the standard before it was written. (#418)

- **JBIG2 images with MMR-coded generic regions decoded to the wrong pixels (#437).** `MmrDecoder`
  read a two-dimensional mode table that was not the one in ITU-T T.6. Six of its ten code words
  were wrong: the three-bit Horizontal flag `001` was never a decision point in the old tree — it
  read a fourth bit at that branch and returned +1 for `0011` instead — while VR(1)'s own code,
  `011`, was misread as Horizontal; Pass (`0001`) was discarded as "unexpected" and a fifth bit
  consumed with it; VL(2) resolved to the wrong delta (−3 instead of −2); VL(3) resolved to Pass, a
  different mode entirely rather than a wrong delta; and the extension prefix fell through to the
  same end-of-block scan a truncated stream reaches. Horizontal and Pass are the two length
  mismatches: three and four bits long where the decoder consumed four and five, so a stream
  containing either desynchronised and every mode after it was read at the wrong bit offset. Only
  `Jbig2ImageLoader` reaches this path, for generic regions coded with MMR. `CcittImageLoader`
  throws for `K < 0` and never decodes Group 4 at all, so no CCITT image was affected. An extension
  code now fails the decode with a message that names it. ITU-T T.88 6.2.6 forbids T.6's extension
  codes in MMR-encoded JBIG2 data — the clause constrains the data, not the decoder's response —
  and an extension prefix already failed the decode before this change too, by falling through to
  the same end-of-block scan a truncated stream reaches; what changes is that the message now names
  the extension code instead of blaming truncation. The two malformed-input tests that encoded a
  mode code word — the run-length-cap test and the changing-element bounds-check test — were
  written against the same wrong table as the code — one of them encoding `011` under the comment
  `// H` — so they agreed with the decoder rather than with the standard. The run-length-cap
  test's own assertion held regardless: a Horizontal codeword followed by a make-up run of 64
  against a width of 2 trips the cap whether the flag code is right or wrong. The test named for
  the changing-element bounds check did not hold the same way: under the wrong flag code its
  black codeword `0001111` matched `ReadBlack`'s five-bit case for a run of 10, which overshoots
  a width of 2 and trips the run-length cap before the bounds check is ever reached, and
  correcting only the flag code, keeping that same run code, still trips the cap first — fixing
  the mode table does not fix the run length it decodes to. Reaching the bounds check needed a
  fixture rewrite, not just the flag fix, which is what the three repeats of a zero-width white
  run and a black run of 1 below do instead. Both are re-authored from the standard and joined by
  known-answer vectors that carry an expected raster per code word — including a make-up-code
  accumulation vector, since none of the file's pre-existing fixtures completed a multi-code run —
  except the extension prefix, which has no valid raster to derive and asserts the rejection
  message instead. `CcittImageLoader`'s summary also claimed Group 4 (`K < 0`) rows are decoded, when
  `DecodeCcittToRaster` throws immediately for `k < 0`; and `Load`'s remarks claimed `K > 0`
  throws outright, when it decodes 1-D rows and throws only when a row's tag bit selects a 2-D
  row.

- **JBIG2 MMR Horizontal mode decoded the wrong run lengths (#440).** `MmrDecoder`'s black
  run-length table disagreed with ITU-T T.4 Table 2 (terminating codes) in 60 of its 64 entries and
  with Table 3a (make-up codes) in all 27 of its 27, and was not either table in any recognisable
  form. Only black runs 1 to 4 matched. A black run of 7 decoded as 10. Applying the table's own
  lookup rule — shortest matching length wins — 48 of its 91 entries were shadowed by a shorter
  entry and could never be reached at all, among them `0100`, `0101` and `0111`, which sat behind
  the three-bit prefixes `010` and `011` that the reader returned on first; a code word cannot
  coexist with its own prefix in a prefix code. The white table was correct except that a run of 1
  had no code word, so a single white pixel could not be decoded. The extended make-up codes of
  Table 3b, runs 1792 to 2560, were missing from both, which capped any decodable run at 1791 — the
  largest run codeable as a 1728 make-up plus a 63 terminating — regardless of image width. Reached
  from `Jbig2ImageLoader` through Horizontal mode, the only mode that reads a run length. Both
  tables are now transcribed from Tables 2, 3a and 3b as literal code words a reviewer can diff
  against the standard, and the reader looks them up by length and value rather than through a
  hand-built branch tree. Known-answer vectors now sweep every terminating code in Table 2, every
  make-up code in Table 3a and Table 3b, and a make-up code followed by a terminating one, pinning
  the exact decoded raster for each rather than sampling a handful. A new assertion that each
  colour's table is a prefix code, with both colour names present and 104 code words apiece, is
  what makes the unreachable-entry mistake impossible to reland.

- **JBIG2 MMR decoding could produce wrong pixels when a row's own changing elements or a
  referenced row's changing elements touched column 0, and the error could then carry into
  following rows.** `MmrDecoder` started the coding-line position `a0` at 0 instead of the
  imaginary position just before the first pixel that ITU-T T.6 2.2.5.1 requires (`a0 = -1`,
  treated as white). Two distinct paths reached wrong pixels from that one wrong start. First,
  `FindB1`'s strict `ce[i] > a0` comparison: with `a0 = 0` it skipped a reference changing element
  that legitimately sits at column 0, so `b1` resolved past it for a row whose opening code word
  (vertical or Pass) reads the reference line against a reference row beginning with a black run.
  Second, and reachable regardless of what the reference row starts with: the vertical modes' own
  `if (a1 != a0)` guard. With `a0 = 0` and a vertical delta that also resolved `a1` to 0 (a real
  transition at column 0, coded relative to the imaginary a0), the guard read `0 == 0` as "no
  change" and silently dropped that changing element from the row's own list. Horizontal mode
  reads no reference changing element for its own first code word, so a Horizontal-opening row
  never diverges on its own; it can still come out wrong once an earlier row in the same image
  has dropped a changing element through either path above, because that row's corrupted list is
  what a later vertical or Pass code word in the Horizontal-opening row then reads as its own
  reference. A reader could see the pixel colour come out wrong anywhere in the row, in either
  direction and not confined to the row's own left edge, with the error able to carry into rows
  below the one holding the changing element. `a0` now starts at -1 and stays unclamped
  everywhere `FindB1` and the vertical guard compare against it, with `Math.Max(a0, 0)`
  supplying a real pixel position at the sites that fill or index the raster; that same clamp,
  folded into Horizontal mode's own `a0 + run1` arithmetic, also gives, per 2.2.5.1's
  `a0a1 - 1` convention, that mode's first run on a line the pixel its code word already leaves
  out. (#442)

- **`/P` bit 10 is now always set on a newly written `/Encrypt` dictionary.** The restriction this
  bit expressed is deprecated in PDF 2.0, and ISO 32000-2 Table 22 requires writers to set the bit
  regardless of the permissions requested; the Standard security handler previously set it only
  when `PdfPermissions.Extract` was included, so any permission set that omitted `Extract`
  produced a Table 22 violation and failed PDF/UA-1 §7.16-1. `Permissions = None` now writes
  `/P -3392` instead of `-3904`, `Copy` writes `-3376` instead of `-3888`, and `All & ~Extract`
  writes `-4` instead of `-516`, the same value as `All`; at `/R` 6 the `/Perms` seal
  (Algorithm 10) changes with it, since it seals the same `/P` value. A document written without
  `Extract` therefore reads back with `Extract` included in `PdfEncryptionInfo.Permissions`. (#397)
- **A preflight finding could retain a producer-sized string for the result's lifetime.** A rule
  that names the offending value in its message interpolated it whole, so one oversized `/Filter`
  name shared by 400 pages kept 705.7 MiB (GC delta) of message text alive from a 990 KB file
  (measured in #403). Every `PreflightAssertion.Message` is now cut at 1024 characters with its
  length appended, and the ten sites that quoted a name whole keep the first 32 characters plus the
  byte count; the remaining sites that interpolate a producer value rely on the 1024-character cut
  and are listed in #405. What this bounds is the retained result; the transient allocation the
  Reader makes while building its own exception message for an unknown filter is unchanged and
  tracked in #406. (#403)
- **`PdfFilters.ApplyFilter`'s unknown-filter exception, and eleven other Reader exception messages
  that quoted a producer-controlled token whole, now excerpt it instead.** None of `PdfLexer`'s
  keyword, name, or numeric token readers bound a token's own length (Annex C.1), so a 900,000-byte
  `/Filter` name shared by 400 `/Contents` streams in a 960 KiB file threw 2,404 times and allocated
  4126.8 MiB, 99.4% of the run's allocation — even though the diagnostic reported alongside that
  same throw already excerpted the name. #403 fixed that diagnostic; this fixes the throw itself and
  eleven more sites across four files, twelve in total:

  | Site | Exception |
  | --- | --- |
  | `PdfFilters.ApplyFilter`'s unknown-filter throw | `InvalidDataException` |
  | `PdfObjectParser.ParseIndirectObject`'s `'obj'` keyword mismatch | `InvalidDataException` |
  | `PdfObjectParser.ProbeIndirectObjectHeader`'s `'obj'` keyword mismatch | `InvalidDataException` |
  | `PdfObjectParser.ParseKeywordObject`'s unexpected-keyword throw | `InvalidDataException` |
  | `PdfObjectParser.ExpectEndobj`'s `'endobj'` mismatch | `InvalidDataException` |
  | `PdfObjectParser.ParseReal`'s malformed-real throw | `InvalidDataException` |
  | `PdfObjectParser.ParseReal`'s out-of-range-real throw | `InvalidDataException` |
  | `PdfObjectParser.ParseLong`'s malformed-integer throw | `InvalidDataException` |
  | `XrefParser.ReadInt`'s malformed-subsection-header-integer throw | `InvalidDataException` |
  | `EncryptionSetup.Authenticate`'s unsupported-security-handler `/Filter` throw | `UnsupportedPdfFeatureException` |
  | `EncryptionSetup.Authenticate`'s unimplemented-`/CFM` `/StrF` throw | `UnsupportedPdfFeatureException` |
  | `XrefReconstructor`'s refused-security-handler throw | `UnsupportedPdfFeatureException` |

  Seven of the nine `InvalidDataException` sites are reachable from `PdfPreflight.Validate`'s rule
  loop, so they give the per-rule catch (#403), which keeps a thrown message for the result's
  lifetime, a bounded copy to keep. The other two do not: `ProbeIndirectObjectHeader`'s only two
  production callers, both in `XrefReconstructor`, catch `InvalidDataException` there and discard
  it outright, and `XrefParser.ReadInt` runs inside `PdfReader.Open`, before the rule loop starts,
  so nothing retains it either. Those two, together with the three
  `UnsupportedPdfFeatureException` sites — which never reach that catch at all, since it excludes
  the type by name and lets the exception propagate to the caller instead of becoming a finding —
  get the same treatment for a different reason: building the unbounded string is itself a
  per-throw cost regardless of who retains it, and for the three `UnsupportedPdfFeatureException`
  sites specifically, `VellumPdf.Cli` also catches that exception type and writes `ex.Message` to
  stderr whole, so an oversized name used to reach the terminal in full. Every site now excerpts
  through `DiagnosticExcerpt.Quote` the way #403's sibling diagnostics already did.

  A handful of similar-looking sites are already bounded and were left alone: a fixed-width xref
  table field, a value drawn from a fixed set (a token kind, a CLR type name, a resource-category
  constant), a numeric value (bounded by the digit count of a 64-bit integer), and the fixed
  sentence a genuine BCL decompression failure is normalised to (the message actually *re-thrown*
  on a decompression bomb is `DecompressionLimitExceededException`, a `VellumPdf` type built from
  numerics — not a re-thrown `DeflateStream`/`GZipStream` message, and `VellumPdf.Reader` has no
  `GZipStream` anywhere in it), and `XrefParser`'s own `startxref`-offset scan, including the
  unbounded digit run it reads back if the offset itself fails to parse: its 1 MiB tail window
  bounds the initial scan, but what actually keeps any of this method's throws from reaching a
  caller is that `XrefParser.Parse` wraps the whole scan in one catch and discards the exception
  outright, whichever of its throws fired, so the message never escapes `Parse` regardless of how
  wide that window is or how long the digit run was.
  (#406)

- **A denial-of-service regression test was cancelled by its own budget on the shared runner
  (#400).** Test-only; nothing ships. `EncryptDictionaryDenialOfServiceTests` opened an `/Encrypt`
  dictionary carrying 100,000 filler keys under a ten-second budget, as the #208 regression pin. It
  failed on GitHub's runner three times on branches touching neither the reader nor the test, always
  reported as `failed (canceled)` a hair over ten seconds, against a third of a second here. #400
  was opened on the first two; the third arrived a week later, on a branch whose entire diff was a
  workflow file and a CHANGELOG entry. A time budget only pins a regression if the pre-fix cost
  exceeds it on the slowest machine the suite ever runs on, and the margin was not what it looked
  like: #400 records that assembly at 6m 21s on the runner against 34s here, and it runs its classes
  in parallel with the CsCheck fuzzer, which takes every core.

  Raising the budget alone would have weakened the pin, which is why #400 rejected it. Raising the
  key count instead widens the gap the budget sits in, because the guarded cost grows with the
  square of that count while the fixed cost grows with the count itself. Measured in Release with
  `PdfDictionary`'s index disabled by raising `IndexThreshold` to `int.MaxValue`: 538 ms at 12,500
  keys, 1.6 s at 25,000, 6.7 s at 50,000, 34 s at 100,000 and 126 s at 200,000, each doubling
  costing between 2.9 and 5.1 times as much. The endpoints imply an exponent of 1.97 and a
  least-squares fit over all five points gives 2.02, so the next doubling was projected at the
  quadratic's 4x rather than anywhere in that band: 400,000 keys lands near eight minutes broken,
  against about a quarter of a second of open cost fixed, which is not the same measurement as the
  half second the whole test takes with the fixture built. The eight minutes is extrapolated rather
  than measured. The direction was measured: with `IndexThreshold` raised the test does fail,
  cancelled at 120.2 s, which puts a floor under the broken cost and no ceiling. The test now builds
  that many keys under a two-minute budget, asserts the last filler key is actually in the bytes it
  opens, so it cannot pass by the fixture quietly ceasing to be huge, and is renamed from
  `HugeEncryptDictionary_opensUnderTimeout` to `HugeEncryptDictionary_opensWellInsideTheBudget`,
  since #400 cites the old name.

  What that buys, measured. Run alone the whole test takes about half a second, and inside its own
  assembly about two, so it uses at most a couple of per cent of the budget. Under deliberate
  saturation — the full assembly plus 256 busy loops on sixteen cores, which slowed the assembly
  13.7x and broke five other tests — it took 37.7 s and passed. Failing it would need about 240
  times the alone cost, or 60 times the in-assembly cost, where the budget it replaces failed at
  about 30 times.

  The passing margin is what improves, and that is the one #400 is about. The failing side barely
  moves: the pre-fix cost overran the old ten-second budget about three and a half times at 100,000
  keys, and on the extrapolation above overruns this one about four times at 400,000. #400's body
  puts that first overrun at two to three times; the 3.4 above is a remeasurement and supersedes it.

  An intermediate version compared timings at two key counts and asserted a ratio. It discriminated
  worse than what it replaced, and that is recorded here because the reasoning was appealing and
  wrong: taking the fastest of several samples drags a short measurement down to its floor under
  contention while a long one absorbs every preemption, so the ratio grows rather than cancelling.
  Under load the benign ratio reached 24.6 against 26.1 for the real defect, and taking more samples
  made it worse. The same mistake nearly reached this entry a second time, as a passing margin
  derived by scaling a local timing by an assembly-level slowdown: under a lighter run, 64 busy
  loops rather than 256, the assembly slowed 2.4x while this one test slowed 11x off its alone cost,
  and the heavier run says the same on those same baselines, 13.7x against 75x. A single CPU-bound
  region absorbs preemption far worse than an average over many.

  Six other tests use an absolute `Timeout` in the same way, and all six share a process with a
  CsCheck fuzzer rather than only the one in this assembly: `Microsoft.Testing.Platform` gives each
  test project its own process, and the five in `VellumPdf.Kernel.Tests` sit alongside
  `PropertyTests`, which samples generators at CsCheck's default iteration count. `ParserFuzzTests`
  in this assembly is the heavier of the two: `FuzzBudget.DefaultIterations` is 3,000 against
  CsCheck's default of 100, and five more classes in this assembly sample at the same budget. Only
  `ManyStreamsWithNoEolBeforeTheirOwnEndstream_DoesNotBecomeQuadratic` was measured while checking
  this change, at 13 ms against ten seconds in Release, more relative headroom than the new pin.
  None of the six has failed on CI. The saturation run above did break five tests in this assembly,
  which is what deliberate saturation is for and is not evidence about CI. Two of the unmeasured
  five, in `PdfDictionaryIndexTests`, are the other half of the #208 pin and are sized by the same
  local reasoning #400 disproved, so they are where the sweep should start. That sweep is also wider
  than these six, since #400 greps for `Stopwatch` and `TimeSpan.FromSeconds` as well, and its own
  twin case was a `Stopwatch` assertion rather than a `Timeout`.

- **An image with an explicit `Width` wider than its content box was drawn past its right edge.**
  `LayoutImageRenderer.Layout` checked `Height` against the available area but let `Width` through
  at whatever size a caller asked for. Measured on a 400x500pt page, 50pt margins (content box
  [50, 350]), `Height` 20: a centred `Width` of 320 placed the image at x 40, drawing to x 360,
  ten points past the content box on both sides. `Width` is now clamped to the available width, so
  the same document places at x 50 and draws to exactly 350, matching what a `Width` of 300,
  already inside the box, has always produced. The clamp only rescales `Height` to match when
  `Height` was left null; an explicit `Height` is the caller asking for a non-proportional box, and
  clamping `Width` alone is already as close to that as the box allows. The clamp converts a throw
  into output too: a `Width` of 600 on this same page, `Height` left null so it follows the clamped
  width, threw `ElementTooTall` before this fix — the unclamped square reservation exceeded the
  400pt content height — and now renders at the clamped 300pt width. No document that already
  rendered moves, since the prior outcome there was an exception rather than output a caller was
  relying on. Guarded on a positive available width: ordinary margins wider than the content box
  reach a non-positive width too, not only the negative insets v3.0 still defers. The XML doc on
  `LayoutImage.Width` now says the value is an upper bound rather than a guaranteed size.

- **A pie chart with a `Diameter` wider than its content box was drawn past it.** `PieChartRenderer`
  positioned a wedge circle at the caller's `Diameter` with no check against the space `Layout` was
  handed. Measured on a 400x900pt page, 50pt margins (content box [50, 350]), the chart's own
  `Margins` set to zero: a centred `Diameter` of 320 gave an operand extent of [40, 360], twenty
  points wider than the box — ten points past on each side. The diameter used to place and draw the
  chart is now clamped to `ctx.Area.Width`, the area `Layout` was handed, before the chart's own
  margins (6pt by default) deflate it. With the default margins, a `Diameter` of 300 already spans
  exactly [50, 350] in a 300pt content box, a correct document, and clamping against the *deflated*
  288pt width instead would have moved it to [56, 344] regardless. Clamping the diameter is not
  sufficient on its own, and only centred charts hide that: Left and Right take their offset from
  the area the chart's own margins deflate, so a circle clamped to the content box is then shifted
  out of it by a margin. Measured on the same page, Left gave [56, 356] and Right [44, 344]; on a
  454.4pt page with a 1.2pt document margin, each ran 4.8pt off the page itself. So the circle is
  aligned within the content box once it no longer fits between its own margins, and within the
  margins while it still does. A box-filling circle is then placed identically under all three
  alignments, which is what the before-and-after corpus shows: the centred document's bytes are
  unchanged, and the other two now match it. One case the clamp does change, which the framing above
  would not lead you to expect: a negative horizontal inset on the chart outdents the circle out of
  the content box, and the clamp pulls it back in. Measured on a 400x900pt page at 50pt margins with
  a `Diameter` of 200 and a left inset of -20, Left alignment moved from [30, 230] to [50, 250]. The
  circle was outside the content box, so the rule that nothing already inside it moves still holds,
  but negative insets are the deferred case (#484) and this is the one place a fix here reaches them.
  The height reservation is clamped by the same
  diameter, so it stops holding vertical space nothing draws in, and the too-tall pagination case
  (`PaginationDepthTests`) still throws, since the reservation still exceeds a 180pt content area
  at a 300pt diameter on a 200x200pt page. The same clamp converts a throw into output on a taller
  page, though: a `Diameter` of 300 with the chart's default margins on a 200x220pt page threw
  `ElementTooTall` before this fix and now renders a 180pt circle, clamped to the content width. No
  correct document moves either way, because the prior outcome there was an exception rather than
  output a caller was relying on. The XML doc on `PieChart.Diameter` now says so.

- **An unbreakable paragraph glyph wider than its box was placed left of the box under Centre or
  Right alignment.** `HardBreakWord` always emits the first rune of a word too wide to break any
  further. That is correct: there is nothing narrower to fall back to. But the Centre and Right
  alignment arms then positioned that line by `area.Width - lineWidth` with no floor, and that is
  negative for such a line. Measured on a 200x600pt page, 50pt margins (content box [50, 150]), a
  single `"W"` at font size 106 (94.4pt at size 100, 100.064pt at 106): Centre placed it at x
  49.968, left of the box's own left edge. Floored at zero, it now starts exactly at x 50, the
  box's left edge, and overflows to the right instead. No placement keeps the whole line inside a
  box narrower than one glyph, so this is the least-wrong placement rather than a correct one.
  This is the same clamp the running-band fix (#469) chose not to make on its own formula: there,
  the fitted width is proven not to exceed the box, so a floor would assert the opposite of the
  proof beside it; here, a single over-wide rune is proven capable of exceeding it, and the floor
  asserts nothing false. The precondition really is one rune, not a word: `HardBreakWord` flushes
  whenever a fragment plus the next character would exceed the box, so every line it emits stays
  within the box except the one consisting of a single over-wide rune, which is what makes
  `area.Width - lineWidth` negative here at all. Measured: a `"W"` at 160pt in a 150pt box gives x
  50, the floor; `"WWW"` at 30pt in the same box is one line at x 82.52, an ordinary fit that never
  reaches `HardBreakWord`. A correctly-fitting line keeps its position, and changes one byte where
  that position is a negative zero: at a zero-margin origin the floor emits `0` where the unfloored
  formula emitted `-0`, measured on 93 of 1,600 generated single-line zero-margin paragraphs. Both
  parse as zero, so no viewer sees a difference, but the earlier claim that nothing moved was wrong.
  The divergence behind it is real and narrow: the acceptance
  check and the fragment width it re-derives associate their additions identically, left to right,
  so the two agree through the first two words on a line and can part company only from the third
  word on, where the wrap's own running total groups an addition differently from how it built each
  fragment's recorded width. Even where they part company, that offset is absorbed when it is added
  to the box origin and formatted to five decimals, unless the origin itself sits within that
  difference of a five-decimal rounding boundary — at an origin of 50.000005pt, a difference as
  small as 1e-13 changes "50.00001" to "50" — and 0 is the boundary instance the 211-document corpus
  behind this release, which includes zero-margin lines filling their box exactly under all four
  alignments, happens to cover; no paragraph document in it differs. Justify is excluded because its
  own arm of the alignment switch never applies this floor, not because an over-wide line has no
  inter-word gap to count.

- **A list marker wider than its indent overprinted the item's own text.** The marker paragraph has
  zero margins and the content paragraph is indented by a constant `ListElement.Indent`, so a
  marker wider than that indent drew into the content instead of beside it. Measured at Helvetica
  10pt with the default 20pt indent: an `OrderedRoman` item 24's marker, `"xxiv."`, is exactly
  20.00pt and already abuts the content; item 27's, `"xxvii."`, is 22.22pt, 2.22pt into text that
  was, before this fix, drawn at the same x as the marker; item 38's, `"xxxviii."`, is 29.44pt, by
  9.44pt. The gutter is now widened to the marker's own width, per item rather than per list, so
  items 1 through 26 keep their exact indent, and the left text edge turns ragged from item 27 on —
  though not every later item moves: items 29, 30, 31 and 40 also keep the exact 20pt indent, a
  caller-visible cost of the fix limited to the items whose marker genuinely widens. The nested arm
  had the same defect at `indent * 2` and is widened on the same principle, in a different form,
  needing 27 or more children of one parent to reach it, since nested ordered markers restart at 1
  per parent. Neither widening can push a content paragraph's own width to zero or below: a marker
  as wide as the whole item area keeps today's indent and overprints, rather than widening until
  the item's text lays out nothing at all. The fix works in advance width, because this library
  ships advance widths and no glyph bounding boxes, so a marker whose advance exceeds the indent
  while its ink does not will also move: a bullet list with `Indent = 3` moves every item's content
  by 0.5pt, since the bullet's own advance is 3.5pt. That is a deliberate trade rather than an
  oversight.

- **A 211-document before-and-after corpus confirms the image, chart and list-marker fixes above
  move only what they mean to move.** The harness comparing rendered output before and after this
  branch was itself wrong when an earlier figure was written: it resumed its scan one character
  into `endstream`, matching the tail of the keyword it had just consumed and silently dropping
  every second stream. Fixed and re-run over the full 211-document set, six documents differ, and
  every differing row keeps its text-run count, so nothing lost text. The six are the chart under
  Left and Right at a diameter equal to the content box, the image under Centre and Right at a
  width whose own margins put it left of the box, a bullet list with a 3pt indent, and a roman list
  whose markers genuinely exceed the indent.

### Documentation

- **The public members that refuse input now say so, and say what not to pass.** These
  boundaries were created by the fixes already listed above and documented almost nowhere: of
  Layout's 298 documented public members, exactly one carried an `<exception>` tag. That matters
  because of where the refusals fire. They are raised from `Save`, not from the property the
  caller set, so a programmer who assigns a bad value gets an exception from a call they never
  made while the member they did set says nothing about it.

  Nineteen members gain a boundary paragraph and thirteen now carry an `<exception>` tag, up from
  one. The pattern is the one on the text style's font size: a bold sentence naming what is
  refused, which call throws it and why, then a paragraph beginning "Do not pass" for input that
  is accepted today, what it does now, and which major version will reject it. Covered: the table
  cell's spans and padding, the table border width, the image width and height, the separator line
  width, the pie chart's slices, diameter, start angle, stroke width and alignment, the heading
  level, the list indent and nesting depth, the running band's template, height and alignment, and
  the document margins.

  Writing them turned up eight statements of mine the code did not support. The pie chart does not
  skip a zero-width stroke: it strokes on the stroke colour being set, and emits `0 w`. A table's
  grid cannot be suppressed at all, since the border colour is not nullable and every cell is
  stroked unconditionally. A non-finite document margin is refused only when it is positive
  infinity; `NaN` and negative infinity slip past the check, because a comparison against them is
  false, and surface as a message about an element being too tall or about the page-continuation
  cap, which is the wrong-cause defect #481 corrected elsewhere, filed as #502. A positive-infinity
  image width is likewise not refused but clamped to the content box. A marker wider than the list
  indent does not overprint the item text, because the gutter is widened per item; the first roman
  marker to exceed the default indent is item 17, not 38. Padding wider than its column does not
  collapse the cell to nothing: the inner width is clamped to one point, so the text wraps to one
  glyph per line and every line lands outside the page. A non-finite band height is refused, by
  three different exceptions, none of which names the band height. And `H6` is this library's
  deepest heading tag, not the format's: ISO 32000-2 Table 366 defines `Hn` for any integer from
  one upward and its NOTE 2 names `H7` explicitly.

  The rule is written into `CONTRIBUTING.md`, which ships, rather than only into the agent
  guidance, which is untracked and reaches no clone: a public member's boundary is documented in
  the same commit as the member.

- **Where the conformance rules knowingly disagree with veraPDF is written down (#418, #419).**
  `docs/conformance-divergences.md` records each case with what the standard requires, what an
  independent second reading found, what veraPDF does, which one this library follows, and whether a
  reader with only this repository can confirm it. Two rows are inherited from the profile and are
  gated behind the per-rule comparison, since correcting them makes this library disagree with
  veraPDF and the id diff currently fails in both directions. One has its justification corrected in
  this same release and keeps its row, because the check itself still disagrees with the profile
  even once the reasoning is right. Another, where `ActionRule`'s prose described the profile's
  framing rather than the clause, is corrected and its row removed, since nothing about that rule
  diverges any more. The row on font embedding is left standing: its correction turned out to need
  more care than a single change could carry, and is specified separately in #458. The file exists
  because a diff that treats profile membership as the passing condition makes the profile
  authoritative by construction, and because a diff between two implementations cannot surface a
  requirement both omit: 19 of the 73 file-scoped clauses in the archival standard are checked by
  neither, seven of them at the accessibility level this library advertises.

- **Measured behaviour of two candidate differential oracles, Ghostscript and MuPDF (#420).**
  `docs/differential-oracles.md` records what each one actually does, run against five fixtures on
  WSL Ubuntu 24.04, and `eng/oracles/install-oracles.sh` builds both from pinned upstream sources
  with their checksums verified. Neither comes from apt: noble ships Ghostscript 10.02.1 and MuPDF
  1.23.10, and 1.23.10 has no `mutool audit`, no `show -r` and only 21 of `clean`'s roughly 33
  options, so a developer's run would exercise different code from CI's. Four measurements decide
  how either can be invoked at all. Ghostscript sends errors to stderr and warnings to stdout, so a
  test reading only stderr passes every warning-class defect; `-q` suppresses its error report
  entirely, making three damaged fixtures indistinguishable from the valid one; all four damaged
  fixtures exit 0 without `-dPDFSTOPONERROR`, and a zero-byte file's exit prints only a version
  banner, no diagnostic and no proof-of-work line, so a run has to prove it did work rather than
  prove it did not complain. MuPDF puts everything on stderr and catches that zero-byte file, while
  Ghostscript catches a corrupted `/Type /Catalog` that MuPDF passes without a word, which is the
  argument for holding both opinions rather than either. Output was byte-identical across ten runs
  per engine per fixture, so normalisation is needed for comparison across machines and versions
  rather than for run-to-run stability. Nothing is wired into the test suite yet; this is the
  measurement that has to exist before an assertion can be written against either tool.

- **`PdfConformance` now says what each PDF/A clause requires, not just which clause it is.** The
  enum is where a caller meets PDF/A, and its doc block listed obligations with bare clause numbers
  attached, three of them wrong. It now states the obligation behind each one and what this library
  does about it: what the `pdfaid` schema carries and that its values do not themselves determine
  conformance, what the trailer must contain and what it must not, that font programs must be
  embeddable for unlimited universal rendering, and that the output intent is conditional on device
  colour rather than unconditional. It also records the three conformance levels as the exclusions
  Clause 5 actually defines, and that the `/S` value stays `GTS_PDFA1` in part 2, so there is no
  `GTS_PDFA2` to look for. Each entry is this project's own statement of the obligation rather than
  a restatement of the clause, since ISO 19005-2 is not held here and must not be transcribed.
  (#418)

- **The PDF 2.0 extension table is generated from the PDF Association's registry (#225).**
  `eng/generate-pdf20-inventory.py` held the extension list as a literal, and the literal went
  stale: it listed five, four Technical Specifications plus ISO/TS 32005, where the registry now
  carries six ISO extensions. ISO/TS 24064:2023 for STEP AP 242 and ISO/TS 32007:2024 for glTF
  were both missing, and it knew nothing of the PDF Association's own Brotli stream-compression
  extension. The table now comes from `pdf-association/pdf-extensions`, the same dataset the
  Association generates its public extensions page from, joining `PDF2NormRefs` and `arlington-
  pdf-model` as a third source. Verdicts stay curated and an unrecognised extension emits "Not
  assessed" rather than a guess. ISO/TS 32005 declares no extension dictionary and so appears in
  no registry; it is the one row still stated by hand. `NOTICE` carries the CC-BY-4.0 attribution.
- **Recorded that the PDF/A-2 clause citations are unverified (#418).** ISO 19005-2 is not among
  the copies held locally, and 50 of the 101 rule classes in `VellumPdf.Conformance` cite it.
  Those rules are validated against veraPDF's bundled profiles, which encode the standard as test
  cases rather than reproducing its text, so their clause numbers have no locally checkable
  source. `docs/architecture.md` previously claimed every clause citation in the codebase pointed
  at consulted text, which was true only of the PDF 2.0 half; it and `docs/pdf20-conformance.md`
  now say where the gap is. ISO 14289-1 was in the same position and was acquired on 2026-09-07,
  so the 53 rule classes citing it are now checkable but not yet checked; #428 tracks that pass
  and the XML-doc comments that describe a rule as derived from the specification text, which
  appear on 71 of the 101 rule classes rather than on all of them.
- **The PDF/A-2 disclosure numbers are generated instead of typed, and the ISO 14289-1 acquisition
  is now reflected everywhere it was missing (#418).** `eng/generate-pdf20-inventory.py` carried
  50, 101 and 53 as literals that nothing checked. They were still correct when audited, which is
  the point: nothing re-derived them, so nothing would have reported otherwise. The same family of
  typed figures was wrong the day it was written: "69 rule files" landed in the commit immediately
  before this branch and both undercounted and named the wrong population. It is 71 rule
  classes. `rule_class_provenance()` now scans the rule classes at
  generation time instead, and the first version of it repeated the mistake in miniature by matching
  "Clean-room" case-sensitively and missing the one rule class that writes it in lower case.
  The acquisition ledger still said "Neither standard has ever been held", and its own 53/56/105
  figures were rule-class counts in name only — they count files, and the directory also holds
  helpers that are not rules, so 105 exceeding the 101 rule classes that exist was the giveaway.
  Both are corrected and cross-referenced against the smaller rule-class counts
  `docs/architecture.md` uses. That file and the project instructions now list ISO 14289-1, the
  Tagged PDF Best Practice Guide, PDF Declarations and the freely redistributable set among what is
  held, and `src/VellumPdf.Conformance/README.md` now names which standards
  its own rules were authored from.
  The root `README.md` carried the same unqualified "written from published specifications" claim
  the package README did, and is corrected with it. Two of the files this entry describes are
  excluded from the repository and so are not visible in the diff.

- **Cited FIPS 197, FIPS 180-4, FIPS 186-5, Adobe TN5014, ITU-T T.81 and ITU-T T.6 in code that
  predates having a copy of any of them.** The R6 key-derivation hash in `StandardSecurityHandler`
  now points at FIPS 197 §5 for the fixed 128-bit AES block size that lets a 16-byte IV cover both
  the AES-128 step inside the hash and the AES-256 encryption around it, and at FIPS 180-4 §1 for
  the three digest sizes its SHA-256/384/512 branch chooses between. `EcdsaSignatureConverter`
  points at FIPS 186-5 §6.4.1 for the pair-of-integers signature shape it converts between P1363
  and DER. `CffFont` and `TrueTypeFontEmbedder` point at Adobe TN5014 §4.2 for what a CFF's ROS
  operator and a CIDFont's `/CIDSystemInfo` actually identify, and TN5014 §7.4 for the 100-line cap
  the ToUnicode CMap writer already chunked to without saying why. Left uncited: AES itself, which
  this library never reimplements — every use goes through the BCL's `Aes` class. Also left
  uncited: the SHA-2 compression function inside `Sha2DigestAlgorithm`, which delegates to the BCL
  too and says so directly instead of manufacturing a clause number for code that does not live
  here. `JpegImageLoader` now points at ITU-T T.81 Table B.1 for why its SOF marker range check
  skips C4, C8 and CC: those codes belong to DHT, the reserved JPG marker, and DAC, none of which
  is a frame header. It also points at §B.2.2's Figure B.3 for the precision/height/width/
  component-count field order it reads at fixed offsets from the length field. `MmrDecoder`'s
  mode-table comment cited "ISO/IEC 11544 Table 2 / ITU-T T.6 §4"; §4 was a page-header artifact,
  Table 2/T.6 is the Group 4 run-length table rather than the mode table, and ISO/IEC 11544 is
  JBIG1, a different coding standard from T.6 Group 4 MMR. It now cites ITU-T T.6 §2.2.3 and
  Table 1/T.6, the two-dimensional code table that defines the pass, vertical and horizontal
  mode codewords, and drops the JBIG1 reference: the held T.6 text supports the comment on
  its own.

## [2.3.1] - 2026-09-10

### Fixed

- **A document deep enough to need more than about 4,250 page continuations killed the process
  (#459).** `DocumentRenderer` recursed once per continuation, so stack depth grew with the
  number of pages a single element spanned. Past the limit the runtime raised a stack overflow,
  which .NET makes unrecoverable: no `try`/`catch` in calling code could turn it into a message,
  unlike every other malformed-input failure in this library. A list item, a table row and a
  block element each occupy at least one line however few characters they carry, which is why
  4,950 characters arranged as list items overflow a 200pt-tall page while the same count of
  characters wrapped into one paragraph on a page with room for more lines does not. Both
  pagination passes recursed, not just the one that draws: measured on the same list document,
  the render pass died at about 4,356 `PlaceRenderer` frames, and adding a footer moved the
  crash to about 4,181 `CountPlaceRenderer` frames in the page-counting pass that runs first.
  Stack layout jitters a few frames between runs, and both figures come from a Release build: a
  Debug one fails sooner, at roughly 2,456 and 2,825 frames, with the counting pass surviving
  longer than the drawing pass rather than the reverse. Both are now loops. The conversion
  changes nothing else: every call sat in tail position, so no local outlived it and all the
  state that crosses a continuation already lived in fields.

  Alongside it, an element may now produce at most 50,000 continuations before
  `InvalidOperationException` is thrown naming that limit. The count resets per top-level element,
  so a document built from many separate elements is not bounded by it. It guards a case the
  recursion used to stop by accident: `Document.Add(IRenderer)` takes any implementation, and one
  whose `Partial` result never advances would now loop forever, allocating pages until memory ran
  out. It is also a ceiling on how many pages a single element may span, and the library's own
  renderers can reach it: on a 420x400pt page laid out one table row to a page, 50,001 rows render
  and 50,002 throw, having made progress on every page, so the message names both causes. For some
  callers it is a new limit, and how deep the old recursion could go was never a property of this
  library: it was the thread's stack size and whether the JIT emitted a tail call. On the default
  stack with tiered compilation on it died below 4,000 continuations, which is where 50,000 was
  pitched. The same document renders 50,002 pages on a 24MB thread under that same JIT, and again
  on the default stack with `DOTNET_TieredCompilation=0` or under Native AOT, where the recursion
  tail-calls. Anyone who had already worked around the crash either way meets the cap instead.

- **The two pagination passes disagreed about an element too tall to fit (#460).** With a header or
  footer set, `DocumentRenderer` counts pages before it draws them. Given an element that fits on no
  page, the counting pass skipped it and carried on, while the drawing pass threw. The wrong count
  never surfaced, because the second pass's exception ended the render before anyone could read it,
  but the disagreement is load-bearing the moment anything reads the first pass's output, which is
  what #288 sets out to do. The counting pass now throws the same exception, and both sites read one
  shared message so they cannot drift apart. One visible consequence: with a running band, the
  exception now comes from the counting pass, which creates no page objects, so a caller that
  catches it finds an empty `PdfDocument` rather than one holding the two blank pages the drawing
  pass had already committed. Split out of #312, which keeps the image fit modes it also asked for.

### Changed

- **CI now runs on release branches too.** It triggered only on `main` and `v1.7-conformance`.
  Every patch tag so far, v1.5.1 through v1.8.2, was an ancestor of `main` and so collected its
  CI as an ordinary push, which hid the gap. A patch cut from an older tag never touches `main`,
  and `release.yml` fires on any `v*` tag and pushes to NuGet after a restore, a build and a
  pack, running none of the gates in `ci.yml`: not the clean-room check, the vulnerable-package
  scan, the pinned-oracle and invocation-floor asserts, the tests, the coverage threshold, the
  format check or the AOT smoke. Because GitHub reads the workflow from the branch being pushed,
  the trigger has to be cherry-picked onto any release branch cut from an earlier tag. (#462)

## [2.3.0] - 2026-09-01

### Breaking changes

- **A same-revision `/XRefStm` no longer overrides a classic cross-reference table's free entry
  for the same object.** Given one revision whose classic table marks object N free *and* whose
  `/XRefStm` defines it, `PdfReader` now resolves N to `null`, matching qpdf; it previously
  resolved N from the stream. The construct is describable beyond a hand-freed `/Contents`: an
  incremental update from a writer that copies `/XRefStm` forward without understanding it, and
  also carries the previous revision's free entries along unchanged, produces exactly this shape —
  the case MatthiasValvekens describes in
  [pdf-association/pdf-issues#237](https://github.com/pdf-association/pdf-issues/issues/237), by
  his own account without having checked it against a real processor ("I'm not aware of any
  processors that do either of this, so maybe my intuition is completely wrong"). The
  cross-*section* arrangement ISO 32000-2 §7.5.8.4 actually describes, where the free entry sits in
  an earlier `/Prev` revision, is unaffected only in the two-revision case; a hybrid revision
  sitting between two others in a `/Prev` chain is not exempt, and loses its own copy the same way
  a same-revision one does while also suppressing whatever a still-older revision defined. What
  survives a chain like that is the definition in whichever revision is newest among the ones that
  mention the object at all, not simply whichever one sits outside a same-revision pairing. This
  aligns with the reading in issue #237, open at the time of writing; if it or errata
  [#523](https://github.com/pdf-association/pdf-issues/issues/523) resolves the other way, this is
  revisited. `VellumPdf.Reader` is still Preview, where a behaviour change would ordinarily stay
  under Changed, but silently dropping rendered content is closer to what this section otherwise
  covers than a changed exception type is, so it's recorded here instead. (#206)

  Consequences, measured rather than assumed except where a bullet says otherwise — the `/Encrypt`
  shape has no test, and the `/DecodeParms` half rests on a code reading rather than a fixture:
  - A page's content stream can disappear: if N is a page's `/Contents`, the page now has no
    content stream where it had one.
  - A page can disappear outright, not just its content. If N is the page-tree root, the page
    count drops from 1 to 0; if N is an intermediate `/Pages` node, freeing it drops only its own
    subtree — a three-page document with a two-page branch under that node loses those two pages
    and keeps the third, 3 becoming 1. The surviving root still declares its old `/Count`, so a
    caller trusting `/Count` and one walking `/Kids` now disagree. `PreflightContext.WalkPages`
    walks `/Kids` the same way, so page-scoped PDF/A rules silently stop covering the lost subtree
    too.
  - A rarer variant costs more: if N is the object an `/Encrypt` reference points at, the document
    now fails to open with `InvalidDataException` instead of decrypting, because `/Encrypt` can no
    longer resolve to a dictionary at all. This shape has no test yet.
  - Worse still, if N is the catalog itself, the document does not open at all: `PdfReader.Open`
    throws `InvalidDataException: Malformed PDF: /Root does not resolve to a dictionary.` where it
    previously opened.
  - A `/Filter` or `/DecodeParms` object resolving to `null` does not degrade to `null` output —
    it produces wrong bytes. `PdfFilters.GetFilterList` treats an unresolvable `/Filter` as no
    filter at all, so `GetDecodedStreamData` returns the raw, still-encoded body. Measured: a
    24-byte plaintext body, FlateDecode-compressed to 32 bytes (zlib header `78 9C`), comes back as
    those 32 raw bytes instead of the 24-byte plaintext once its `/Filter` reference is freed this
    way; a byte-identical control with the filter object live decodes correctly. `/DecodeParms`
    degrades the same way — a PNG predictor's rows are never undone. qpdf degrades identically
    here, so this is not a divergence from the oracle, only from what this entry previously implied
    the general case is.
  - When N is an `/ObjStm` container rather than an ordinary object, its compressed members have
    to drop out of the merged table along with it, or a member nobody asked to free resolves
    through a container that no longer exists and `PdfDocumentReader` throws
    `InvalidDataException: Object stream container N not found in xref.` — a more surprising
    failure than most other consequences here, and harsher than qpdf, which resolves such a member
    to `null` (with a warning) and keeps the document open. Fixed: such a member now resolves to
    `null`, where it previously resolved to its live compressed value. §7.5.8.4's own EXAMPLE frees
    a hidden object's `/ObjStm` container alongside its members in the same table, and the reader's
    existing member-level free tracking already handled that case before this change; what the fix
    actually needed is narrower — a writer that frees the container without also freeing its
    members, leaving their compressed rows pointing at nothing.
  - That container-cascade removal reaches further than "a freed object drops out": members never
    themselves named by any free entry, only orphaned when their container was, also drop out of
    the merged table, and therefore out of anything built from it —
    `PreflightContext.EnumerateIndirectObjects` and `EnumerateStreams` included. Measured: an
    `ISO19005-2:6.1.13-name` Error for an over-long name inside such a member disappears from a
    PDF/A validation, even though nothing in the file ever freed that member's own object number.
  - Freeing the `/AcroForm` this way makes `reader.Signatures.Count` go from 1 to 0 with no
    exception and no warning, so code that reads an empty signature list as "unsigned" now
    misreads a signed document.
  - A freed object drops out of the merged table entirely, so `ObjectNumbers` shrinks, and — when
    `/Size` also understates the count — `NextFreeObjectNumber` can shrink with it, both feeding
    code outside this package (`PreflightContext` and `ObjectLayoutRule`; `DssBuilder` and
    `ArchiveTimestampBuilder`). The fixture measuring this shrink has its own `/Size` already
    understating the file's real object count, independent of anything freed — ISO 32000-2 Table 15
    already calls that non-conforming ("any object in a cross-reference section whose number is
    greater than this value shall be ignored and defined to be missing by a PDF reader") — so the
    shrink measured there is not attributable to this change alone. The `NextFreeObjectNumber`
    shrink has no constructed consequence beyond itself; the `ObjectNumbers` shrink has two, both
    below — a disappearing name-limit Error and a flipped PDF/A verdict, each reached through
    `PreflightContext`, the consumer this bullet names.
  - This reading can flip a PDF/A conformance verdict, not only drop content — and the verdict it
    flips to is the one veraPDF gives. A PDF/A-2B file whose only violation is an external-stream
    object (`/F`/`/FFilter`/`/FDecodeParms`) is `IsCompliant=False` with rule
    `ISO19005-2:6.1.7.1-external-stream` when that object is live, and `IsCompliant=True` with zero
    assertions once it is freed this way. veraPDF 1.30.2 — the validator this repository gates on,
    and the closest thing PDF/A has to a reference implementation — reaches those same two verdicts
    on those same two files: `FAIL … 2b` against ISO 19005-2:2011 clause 6.1.7.1 test 3 for the live
    one, `PASS … 2b` for the freed one. Two controls rule out the deflationary readings: a variant
    where the object is defined only by the `/XRefStm` and *not* freed still fails, so veraPDF is
    not simply ignoring `/XRefStm`; and a variant violating a different rule flips the same way on
    clause 6.1.7.2, so the agreement is about the cross-reference reading rather than one clause.
    So the flip lands on veraPDF's side of a question the specification leaves open — which makes it
    a correction under this reading rather than a straightforward cost, with the same caveat as
    everything else here: if #237 or #523 resolves the other way, so does this. The mechanism:
    `PdfPreflight`'s file-structure rules walk the cross-reference keyspace directly
    (`PreflightContext.EnumerateStreams`), specifically so an object the file never draws still gets
    checked, so an object this reading removes from the merged table drops out of that enumeration
    the same way a freed page does. The control differs from the freed file only in that object's
    xref row, and is non-compliant on both builds.

- **A type-2 (compressed) cross-reference entry whose container has no live entry anywhere in the
  merged table now resolves to `null` instead of sometimes throwing.** The container-cascade sweep
  above used to also require the container to have actually been freed by some revision
  (`freed.Contains(container)`) before dropping its orphaned members. That pairing looked like it
  distinguished "genuinely freed" from "never mentioned by anything", but it does not: object 0
  and any object an ordinary incremental update deletes are already in `freed` regardless, so the
  pairing told the two cases apart from neither in practice. Dropped: the sweep now runs whenever
  the container is absent from the merged table, freed or not. The one behaviour change this
  reaches beyond the rest of this entry: a dangling type-2 reference to a container no revision
  ever mentions, in a file with no free entry anywhere near it, now resolves to `null` rather than
  throwing `InvalidDataException: Object stream container N not found in xref.`, matching qpdf. A
  member the sweep drops this way is absent from `_xref` itself — the table a future full
  re-serialisation (tracked in #186) would walk to decide what to emit — so it is not carried into
  a rewritten copy either. (#206)
- **`PdfReader.Open` takes a `PdfReaderOptions` instead of a `string?` password.** The two
  `Open(x, string?)` overloads are gone and the password moves to `PdfReaderOptions.Password`. The
  two shapes could not coexist: adding an options overload beside the `string?` one makes
  `Open(bytes, null)` a CS0121 ambiguity, because nullable annotations do not participate in overload
  resolution and nothing else separates the candidates. The reader also needs one place for later
  settings to go — the cross-reference reconstruction switch in #184 is the next one. Migration is
  mechanical: `PdfReader.Open(bytes, "secret")` becomes
  `PdfReader.Open(bytes, new PdfReaderOptions { Password = "secret" })`; `PdfReader.Open(bytes)` is
  unchanged. One recompiled call is not mechanical, though: `PdfReader.Open(bytes, null)` used to
  mean no password, and now binds to the options overload and throws `ArgumentNullException` instead
  of opening the document. Recompile that call as `PdfReader.Open(bytes)`. Recorded here even though
  `VellumPdf.Reader` is still Preview and its surface is expected to move, because the removed
  overloads shipped in 2.1.0 and 2.2.0. A consumer compiled against 2.1.0 or 2.2.0 that is not
  recompiled does not fail to load: `AssemblyVersion` stays pinned at `2.0.0.0` across the 2.x line
  (`Directory.Build.props`), so the assembly identity is unchanged and the runtime binds it. It
  fails at the call instead, with `MissingMethodException: Method not found:
  'VellumPdf.Reader.PdfDocumentReader VellumPdf.Reader.PdfReader.Open(Byte[], System.String)'`.
  Method resolution happens when the calling method is JITted, before any surrounding `try` is
  entered, so this cannot be caught at the call site; the only fix is to recompile against
  `PdfReaderOptions`. (#184)

### Added

- **`PdfReaderOptions.MaxDecodedStreamBytes` and `ReconstructionBudgetMultiplier` — configurable
  resource ceilings (#376).** Reconstruction's cost budget and the per-decode ceiling on decompressed
  stream output were fixed constants sized for a desktop: a 512 MiB decode cap and a reconstruction
  work budget of `max(1 MiB, 8 × file length)`. ISO 32000-2 Annex C.1 (informative) states that "a
  particular PDF processor running on a particular device and in a particular operating environment
  will always have practical limits", and Annex C.3 (informative) adds that available memory is
  "often much less in mobile devices than desktop computers" — the ceiling was always this library's
  own choice, not a spec requirement, so a caller on a constrained device, or one hardening against a
  decompression bomb or a reconstruction budget attack, can now lower either value through
  `PdfReaderOptions`. Both remain tighten-only: a value above the existing default, or below a floor
  an ordinary document needs to open at all (1 MiB for the decode cap, a multiplier of 1 for the
  budget), makes `PdfReader.Open` throw `ArgumentOutOfRangeException` naming the property and its
  allowed range. The defaults are unchanged, so this adds no behaviour for a caller who does not set
  either property. A nested read this library opens on a caller's behalf — recursive PDF/A
  validation of an embedded-file attachment is the one case today — now inherits the outer read's
  resolved ceiling too, rather than falling back to the 512 MiB / 8× defaults for attacker-supplied
  bytes found inside an already-open document.

- **`PdfDocumentReader.SaveDecrypted` — write a decrypted copy of an encrypted document (#186).**
  `SaveDecrypted(Stream)` and its `PdfSaveDecryptedOptions`/async twins re-serialise the whole
  object graph into a fresh single-revision PDF: `/Encrypt` and its object are removed entirely
  (not just the trailer entry — the object still carries `/O`, `/U`, `/OE`, `/UE`, offline-cracking
  material against the original passwords), every string and stream comes out plaintext, and object
  numbers and generations are preserved. Object streams, cross-reference streams, and the
  linearization parameter dictionary are all dissolved into the one classic table the output writes.
  Unencrypted input is accepted (the output degenerates to a normalised rewrite), and so is a
  reconstructed document (`PdfDocumentReader.WasReconstructed`) — unlike `AppendRevision`, a full
  rewrite does not depend on the base file's own byte layout. Throws `InvalidOperationException` on
  a signed document unless `PdfSaveDecryptedOptions.AllowInvalidatingSignatures` is set — detected
  by unioning two sources, neither complete alone: the `Signatures` property's `/AcroForm`
  field-tree walk (fixed to thread an inherited `/FT` through the walk, ISO 32000-2 §12.7.4.1), and
  a direct recursive scan of the emitted object graph for a signature dictionary's own shape, since
  Table 226 lets a field's `/V` be an inline dictionary rather than requiring the indirect reference
  `/Lock` and `/SV` require, so a signature can sit nested where neither the field-tree walk alone
  nor a scan of top-level objects alone would find it. Rewriting the
  object graph moves every byte a signature's `/ByteRange` names, so re-serialising invalidates every
  signature by construction. A stream's own filter chain and body pass through untouched — a
  passthrough image (DCTDecode, JPXDecode, and so on) is never re-encoded — except a leading
  `/Crypt` filter entry (ISO 32000-2 §7.4.10), which is stripped along with its paired
  `/DecodeParms`, since the crypt filter no longer applies to plaintext output. A linearized input's
  hint stream is left behind as unreferenced dead weight once the linearization parameter dictionary
  pointing at it is dropped; serialisation failures leave the destination stream untouched, but a
  failure or cancellation during the final copy from the internal buffer can leave a plaintext,
  truncated prefix already written.
- **`PdfReaderOptions.AllowReconstruction` — opt-in cross-reference reconstruction (#184).** When
  `startxref` is missing, unusable, or doesn't point at a recognisable xref table or stream,
  `PdfReader.Open` used to always throw. Setting `AllowReconstruction` instead rebuilds the table
  by walking the file once for `N G obj` headers (the recovery ISO 32000-2 Annex C.4, informative,
  describes), budgeted at `max(1 MiB, 8 × file length)` — the multiplier is a fixed constant here;
  #376 later makes it configurable via `PdfReaderOptions.ReconstructionBudgetMultiplier`. A
  document opened this way reports the fact through the new `PdfDocumentReader.WasReconstructed`.
  Appending a further incremental revision to a document opened this way, or to one repaired by
  dropping orphaned object-stream members, now refuses: neither's object graph is what the file's
  own cross-reference table actually declared, so building a signature revision on top of either
  would hand back an artifact this library cannot reliably reopen.
  - Reconstruction now covers encrypted documents too, without ever handing back ciphertext as
    plaintext. A recovered trailer candidate that declares `/Encrypt` is carried through rather than
    refused. When nothing declares it (a trailer damaged past recovery), a confirmed object gets a
    synthesised `/Encrypt N G R` pointed at it — the trailer-destroyed last resort — but only when
    its structure disambiguates SPECIFICALLY as the Standard handler (ISO 32000-2 §7.6.5.2); a
    public-key dictionary, one this pass cannot classify at all, or evidence a whole-file sweep
    finds only in bytes the walk never tokenized, all still refuse with
    `UnsupportedPdfFeatureException`. `/Filter` and `/V` are the only two entries Table 20 requires
    of any encryption dictionary, so a dictionary this pass cannot further classify is still a
    legitimate one it does not recognise, not proof the document is safe to open — refusing it is
    the same asymmetry the pre-PR3 refusal always took, now scoped to the cases that actually need
    it. Opening what IS carried still authenticates through the existing password path, which is
    where a public-key handler is refused (this library only implements the Standard handler). A
    recovered cross-reference stream keeps its §7.5.8.2 encryption exemption, computed the same way
    the ordinary path computes it — by where a stream was actually read as one, never by its
    `/Type`. At R≤4, a trailer that lost its `/ID` along with everything else now fails to
    authenticate with a `PdfPasswordException` naming the missing `/ID`, since Algorithm 2 step (e)
    needs it to derive the key at that revision; R6 still recovers, since Algorithm 2.A never reads
    `/ID`. A failed `Open` on an encrypted document now zeroes the file key before returning,
    closing a gap where a constructor throw used to leave it in memory with no live reader instance
    for a caller to dispose.

- **`docs/pdf20-conformance.md` — a reference-by-reference inventory of what this library implements
  of ISO 32000-2.** "Supports PDF 2.0" is a claim nobody can check; this is one anybody can. It covers
  all 79 documents the standard cites normatively, every feature and deprecation listed in the
  specification's own clause 0.3, and the ISO/TS 32001–32005 extension series, each with a status and a
  pointer to the code or the issue tracking it. Generated by `eng/generate-pdf20-inventory.py` from the
  PDF Association's PDF2NormRefs and Arlington PDF Model datasets, with a `--check` mode so it cannot
  drift silently. Note ISO 32000-2 Annex I is normative but carries no feature table — the standard
  dropped the one ISO 32000-1 had — which is why this has to be generated rather than transcribed.
  (#225)

- **CsCheck-driven lexer/parser fuzzing, and a CI round-trip oracle for the third-party corpus
  (#99).** `ParserFuzzTests` mutates the committed `Fixtures/Encrypted` and `Fixtures/ThirdParty`
  corpora at the byte level and throws the result at `PdfLexer.NextToken`,
  `PdfObjectParser.ParseObject`, and `PdfReader.Open` under both `AllowReconstruction` settings. It
  is a robustness oracle, not a conformance one: only `InvalidDataException`,
  `UnsupportedPdfFeatureException`, and `PdfPasswordException` may escape; a crash-class exception
  (`IndexOutOfRangeException`, `NullReferenceException`, `OutOfMemoryException`,
  `OverflowException`) is a finding, gated per-input by a wall-clock ceiling and, for `Open`, by
  `PdfReaderOptions.MaxDecodedStreamBytes` pinned to its floor. Runs at a fast, bounded default
  budget in every PR; `.github/workflows/fuzz-nightly.yml` runs the same tests on a schedule at a
  budget roughly two orders of magnitude larger. A finding's fix must commit its minimized input to
  the new `Fixtures/Fuzz/` corpus, SHA-256-pinned like the other two — see
  `Fixtures/Fuzz/README.md`'s capture rule. Separately, `SaveDecryptedThirdPartyQpdfOracleTests`
  extends #186's `SaveDecrypted` round-trip oracle (`qpdf --check` plus an object-graph comparison
  against the reopened output) to the eleven third-party fixtures that can produce one, now that
  `SaveDecrypted` accepts a reconstructed document — closing the half of #99 that was blocked on
  #186 not existing yet.

- **`docs/reader-guide.md` and `docs/layout-guide.md`.** v2.3 added `SaveDecrypted`,
  `AllowReconstruction`, and the tighten-only limit options to `VellumPdf.Reader`, and none of it
  had a narrative guide — only XML docs and CHANGELOG entries. Each guide ends in a capability
  table (Supported / Planned / Not yet, each row citing its milestone or ISO reference) built
  from the actual public API and test suite rather than from memory, so a row is only marked
  Supported where a test proves it; two Layout rows are marked for reviewer verification instead
  of guessed. Registered in `docs/toc.yml` and linked from the root README and each package
  README's roadmap section.

### Changed

- **`docs/architecture.md` and the family of package READMEs now describe the reader as it exists
  after v2.3, not before it.** The architecture doc still framed serialization as Kernel-only,
  which stopped being true once `PdfDocumentReader.SaveDecrypted` shipped its own full-rewrite
  serializer inside the Reader package; it also still roadmapped the general reader's structural
  parser and content extraction at v2.1/v2.2, which have long since shipped and moved (content
  extraction is now v2.4, #98). The root README and all eight package READMEs get the same
  correction to their shared roadmap section, marking v2.3.0 as the latest published release.

- **CI's external oracles are now pinned instead of floating on whatever the runner image ships.**
  The build job itself moves off the floating `ubuntu-latest` label onto `ubuntu-24.04`, since
  every apt pin below is noble-only and would all break at once the day GitHub retargets the
  label. qpdf was the worst offender: apt's `qpdf` on the runner is 11.9.0, two majors behind
  upstream 12.4.1, and `--check`'s output has changed across qpdf majors while #186's acceptance
  criterion is exactly that output. CI now installs qpdf 12.4.1 from the official release artifact
  (checksum-verified) instead of apt; `poppler-utils`, `fonts-dejavu-core` and `fonts-texgyre`
  stay on apt, pinned to the exact versions `ubuntu-24.04`'s noble archive serves today
  (24.02.0-1ubuntu9.9, 2.37-8, 20180621-6 respectively), so a font update can no longer silently
  shift fixture rendering out from under every downstream oracle. Since noble's apt pockets keep
  only the newest revision of a package, the install step also pins apt to the Ubuntu snapshot
  service for the date those versions were measured, so the exact revisions keep resolving after
  the live archive rotates past them instead of 404ing with no code change involved — verified
  against an already-rotated-off revision, not merely today's current one. Since apt reports
  success even when that snapshot fetch itself silently fails, the step also asserts the
  snapshot's own index files actually landed, so a silent fallback to the live archive fails the
  build instead of quietly un-pinning the install. The veraPDF
  Docker tag, already pinned, was duplicated across the image pull and the shim that backs it;
  both now read one job-level `VERAPDF_TAG`. zxing-cpp moves from 3.0.0 to 3.1.1 (with `pillow`
  newly pinned to 12.3.0) — the barcode oracle suite passes unchanged, including the EAN add-on
  case the 3.0.0 pin was recorded against, since that test only asserts the main 13 digits and
  treats the add-on's presentation as version-dependent; `setup-python`'s interpreter is pinned
  to 3.14 rather than floating too, for the same reproducibility reason as the pip versions
  alongside it. A new version-assert step checks each pinned tool's own version report after
  install — the apt packages' full Ubuntu revision via `dpkg-query`, since `pdftotext -v` reports
  only poppler's upstream version and fonts cannot self-report a version at all, alongside a
  `pdftotext -v` identity check proving which binary the tests actually invoke — so drift between
  the workflow and what actually landed fails the build instead of changing what CI validates
  against with no commit to blame.
  `actions/setup-dotnet` and `actions/setup-python` also move to their current majors (v6 and v7)
  across all four workflow files. (#230)
- The roadmap now describes the scope past 2.5 as two parallel tracks, Kernel and conformance
  alongside Layout, and adds the milestones covering the ISO/TS extension series, embedded files,
  graphics, fonts, tagged PDF, PDF/UA-2 and signature verification. The previous table had drifted:
  it named milestones that had been renamed and omitted one entirely.
- `NOTICE` records the two PDF Association datasets the inventory is generated from. Both are
  dual-licensed by their own NOTICE files, Apache-2.0 for software and CC-BY-4.0 for other
  documentation; these are data files, so the CC-BY-4.0 terms are the ones followed.
- `docs/architecture.md` records that the specifications are now held and read locally, so clause
  citations in this codebase point at text that was actually consulted. That is a provenance
  statement, not a conformance claim — see the inventory for what is actually implemented.
  (Corrected under Unreleased: it held for the PDF 2.0 documents only. ISO 19005-2 and
  ISO 14289-1 were not held at the time, and the rules citing them were validated against
  veraPDF's profiles rather than the text. See #418.)
- `docs/toc.yml` registers the barcodes roadmap and the new inventory, taking the published site from
  three of six files to five of seven. (#220)
- **Dropped the `Microsoft.SourceLink.GitHub` package reference.** The .NET SDK has imported
  SourceLink implicitly since .NET 8, and steps aside when `SuppressImplicitGitSourceLink` is set —
  which NuGet does automatically for this reference, by emitting `PkgMicrosoft_SourceLink_Common`.
  So the reference was not layered on top of the SDK's import; it *replaced* it, and removing it
  hands the job back. Packing all eight packages both ways under `ContinuousIntegrationBuild=true`
  produces archives that differ only in the random GUID NuGet stamps into every pack — every nuspec,
  every assembly, and all eleven symbol PDBs with their SourceLink document maps are byte-identical,
  so nothing that ships changes. The package's own MSBuild logic is byte-identical to the SDK's copy;
  only the compiled task assembly now floats with the SDK band instead of being pinned. (#202)
- **`global.json` now pins the SDK feature band the workflows resolve, instead of trailing it.**
  It named `10.0.204` with `latestFeature`, while every `actions/setup-dotnet` step asked for
  `10.0.x` and landed on whatever band was newest at the time — `10.0.400` as of this change. With
  `TreatWarningsAsErrors` and `AnalysisLevel latest`, a diagnostic new to that band is a CI failure
  a developer on the older SDK cannot reproduce. `global.json` now reads `10.0.400` with
  `latestPatch`, and all five `setup-dotnet` steps (`ci.yml` build and AOT smoke jobs, `release.yml`
  library and tool jobs, `docs.yml`) point at `global-json-file: global.json` rather than repeating
  the version inline, so the two can no longer drift apart. (#231)
- **`Verify.XunitV3` moves to 32.0.0.** The dependency floor on `xunit.v3.extensibility.core` is
  `[3.2.2, )`, open-ended and already satisfied by the xunit.v3 3.2.2 pin in
  `Directory.Packages.props`, from which `extensibility.core` comes transitively, so the bump is
  independent of #200's xunit v4 migration. The measured transitive delta against the base
  commit's restore: `Verify` 31.28.0 → 32.0.0, moving in lockstep with `Verify.XunitV3` itself,
  `DiffEngine` 19.3.3 → 20.0.0 (a major), and `Microsoft.Bcl.AsyncInterfaces` 10.0.10 → 10.0.11;
  `Argon` and `SimpleInfoName` were already in 31.28.0's closure and did not move. DiffEngine
  20.0.0 reads its own disable flag lazily rather than capturing it once at type-init
  (VerifyTests/DiffEngine#825) and adds a bundled viewer as an always-available last-resort tool,
  so a detection miss that was a harmless no-op in 19.x could now launch a GUI. `ci.yml`'s test
  step sets `DiffEngine_Disabled: true` against that, and `tests/Directory.Build.props` sets
  `<DiffEngineBundledViewer>false</DiffEngineBundledViewer>`, which drops the bundled viewer
  binaries and the `DiffEngine.ViewerDirectory` path DiffEngine's build targets otherwise stamp
  into each test project's `runtimeconfig.json` — a username-bearing absolute path this keeps out
  of build artifacts. Neither setting reaches a developer's own installed diff tool (VS, Rider, VS
  Code, WinMerge); only `DiffEngine_Disabled` does that. None of the five packages above appear in
  `dotnet list package --vulnerable`. No `.verified.*` file under `tests/` changed. (#221)
- Added `.github/dependabot.yml`: weekly `nuget`, `github-actions`, and `dotnet-sdk` checks. The
  `nuget` group batches minor/patch bumps into one PR and excludes
  `System.Security.Cryptography.Pkcs` — the one third-party runtime dependency this repository
  ships, whose patches change emitted CMS/PAdES bytes — from that batch; majors stay individual, so
  a snapshot-risk major like this one stays attributable to a single PR. `xunit.v3*` (matching
  `xunit.v3` and `xunit.v3.assert`) and `xunit.runner.visualstudio` majors are ignored pending
  #200's deliberate hold on the v3-to-v4 migration. `dotnet-sdk` covers the `global.json`
  feature-band pin from #379: that updater does not read `rollForward`, so it proposes SDKs
  outside the pinned 10.0.4xx band as readily as ones inside it — by design, since each such PR is
  the deliberate band-move signal #379's CONTRIBUTING rule calls for, not noise. `github-actions`
  carries no group: every action here is currently pinned to a floating major tag, so only major
  bumps ever surface. (#221)
- **CI now fails if an oracle tool stops actually being invoked, not just if it goes missing.**
  #227 made a missing tool fail loudly instead of the suite passing vacuously, but a tool that
  resolves correctly and is simply never called again — a disabled filter, a stale gate condition,
  a refactor that drops the call — left the same pass/skip counts an engaged oracle would; only
  wall-clock time gave it away. `ExternalTool.RunProcess` now appends one `tool<TAB>first-argument`
  line per successful, non-probe launch to a file named by `ORACLE_INVOCATION_LOG` plus the current
  process id, when that variable is set; identity probes and failed launches are excluded, so
  neither can pad a tool's count without the tool having actually validated anything, and
  `ORACLE_INVOCATION_LOG` is unset on every local run, so this is a no-op outside CI. `ci.yml`'s
  Test step sets it and clears any stale log from a prior run first, and a new step after Test
  concatenates the per-process files (each test project runs as its own process, so counting
  cannot happen in-process without an ordering guarantee no runner gives it), sums a count per
  tool — folding `python3` into `python`'s total, since the barcode oracle's fallback logs
  whichever name actually launched — and fails the build if any falls below a floor pinned beside
  it: measured at 90% of a full local run with every oracle enabled, verapdf 268, pdftoppm 121,
  python 121, qpdf 26, pdftotext 7, pdfsig 1. A misconfigured `ORACLE_INVOCATION_LOG` (an
  unwritable path) now fails once, at type-init, with a message naming the variable, rather than
  as a bare `DirectoryNotFoundException` out of whichever unrelated oracle test happened to run
  first. (#228)
- **Tests now run on Microsoft.Testing.Platform instead of VSTest.** `xunit.v3` and
  `xunit.v3.assert` move 3.2.2 → 4.0.0, which ship `xunit.v3.core.mtp-v2`; on the .NET 10 SDK,
  Microsoft.Testing.Platform refuses the VSTest target that 4.0.0's predecessors ran under, so
  this isn't an ordinary bump. `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` — both
  VSTest-only, and unneeded once xUnit self-hosts under MTP — are removed rather than bumped;
  `global.json` gains `"test": { "runner": "Microsoft.Testing.Platform" }`, the documented .NET 10
  opt-in (not the `TestingPlatformDotnetTestSupport` MSBuild property, which is the .NET 8/9-era
  mechanism). `coverlet.collector` is replaced by `coverlet.MTP` 10.0.1, chosen on licence grounds
  over `Microsoft.Testing.Extensions.CodeCoverage` (MIT with no acceptance requirement, versus a
  package that sets `requireLicenseAcceptance` and ships no SPDX expression). Test counts came back
  unchanged against the same commit, measured in Git Bash with neither `QPDF_HOME` nor
  `POPPLER_HOME` set: 5,574 total, 5,222 passed, 352 skipped, 0 failed, identical under VSTest and
  under MTP (both figures are specific to the commit and the oracle tools available on the
  measuring machine, not numbers this migration pins going forward). This is a runner and
  coverage-tooling swap, not a test change.

  `coverlet.MTP` reads its instrumentation scope from `coverlet.testconfig.json` (copied to
  every test host's own output directory by `tests/Directory.Build.props`) rather than a
  `--settings` runsettings file, so `coverlet.runsettings` is gone. That has to be a config file,
  not command-line `--coverlet-include`/`--coverlet-exclude` options: with no config file present,
  coverlet.MTP's command-line mode merges in its own default exclude-by-attribute list
  (`GeneratedCodeAttribute`, `CompilerGeneratedAttribute`), which silently drops every compiler-
  and source-generator-emitted member from instrumentation. That was tried first and measured as
  a real regression before landing on the config file: it cost `VellumPdf.Cli` its entire
  System.Text.Json source-generated `CliJsonContext` partial, and every other assembly some of
  their auto-property backing fields. A config file is authoritative and does not get that default
  list injected, so scoping through `testconfig.json` is what keeps generated code counted the way
  `coverlet.collector` counted it under VSTest, confirmed by measurement: every one of the eight
  shipping assemblies' valid-line counts, and the combined total (31,401 unique lines), matched
  what this gate already carried before the migration, so the threshold and every per-assembly
  floor carry over unchanged rather than being re-baselined lower. Parity here is about the
  migration dropping nothing it used to instrument, not about the two figures staying pinned
  together forever: both move independently as unrelated PRs add code. The coverage gate's glob still moves from a fixed
  `coverage.cobertura.xml` to `coverage.cobertura.*.xml`, since coverlet.MTP stamps a timestamp
  into every report's own filename rather than writing one fixed name into a per-run guid folder;
  measured across a full solution run, that timestamp resolution kept all 7 reports distinct with
  none landing within even a second of another.

  Eleven `[Fact(Timeout = 10_000)]` tests raise `xUnit1069` under 4.0.0's analyzers, and
  `TreatWarningsAsErrors` turns that into a build break — the decision is made per #200's own
  analysis, treating groups separately by what their assertions actually prove. Two in
  `tests/VellumPdf.Kernel.Tests/MalformedInputTests.cs`
  (`TiffLzw_hugeDimensions_throwsWithoutAllocating`,
  `Tiff_hugeStripOffsetsCount_throwsInvalidDataException`) are redundant guards whose functional
  assertions already prove the point without a wall-clock budget, so their `Timeout` is dropped.
  The other nine keep `Timeout` under a targeted `#pragma warning disable xUnit1069`, each with a
  comment naming why: four are `#208`/`#193` regression pins where the timeout *is* the assertion
  (`PdfDictionaryIndexTests.cs` ×2 and `EncryptDictionaryDenialOfServiceTests.cs` for #208,
  `PdfObjectParserTests.cs:672` for #193's endstream-scan hardening), where the functional checks
  pass equally against the quadratic code they exist to catch. The remaining three, also in
  `MalformedInputTests.cs` (`CmapFormat4_overlappingWideSegments_throwsAndDoesNotHang`,
  `Png_zlibBomb_throwsAndDoesNotExhaustMemory`,
  `Png_interlaced_zlibBomb_throwsAndDoesNotExhaustMemory`), have names that promise a bound their
  `Assert.Throws` alone doesn't provide: the assertion proves the guard rejects the hostile input,
  not that it does so before running the unbounded path it exists to cut off, so they get the same
  pragma-kept treatment rather than joining the two that drop `Timeout`. Verified against a
  scratch `[Fact(Timeout = 500)]` sleeping 3 seconds: it failed at 504ms under MTP with this
  repository's parallelization settings, confirming the pin still works before any of this was
  decided. The build job also gains `timeout-minutes: 30`, so a test that really does hang fails
  the job within the hour instead of running to GitHub's 360-minute default. (#200)

### Fixed

- **A reader test called correct behaviour a defect awaiting a fix.**
  Test-only; nothing ships. `FreedFilterObject_streamDecodesToRawCompressedBytes_notNull`, added in
  #372 to characterise an unresolvable `/Filter` decoding as raw compressed bytes, called that
  outcome "wrong content that looks right" and expected itself to go red once #373 fixed it.
  ISO 32000-2 §7.3.10 treats an indirect reference to an undefined object as the null object, not
  an error, and §7.3.9 treats a null-valued dictionary entry as equivalent to the entry being
  absent — chained, a stream whose `/Filter` cannot be resolved has no `/Filter` at all, and
  returning it unfiltered is what the spec requires, not a bug. Renamed to
  `FreedFilterObject_streamTreatedAsUnfiltered_perIso7310` with the doc comment rewritten to cite
  the clause chain; assertions unchanged. `GetFilterList` in `Filters.cs` gets a matching
  why-comment. This closure covers only the scalar `/Filter` entry; an unresolvable element inside
  a `/Filter` *array* is a separate, unlabelled path, tracked in #385 since Table 5 sanctions a
  null there for `/DecodeParms` but not for `/Filter`. The residual concern from #373's review, a
  reader diagnostics channel for this and other notify-and-continue conditions, is split out to
  #385. (#373)

- **The CI coverage gate could pass with less real coverage than the run before it, and couldn't
  say which report went missing.** Merging per `(assembly, file, line)` across cobertura reports
  and counting a line once, covered if any report covered it, meant a report's exclusive lines left
  both the numerator and the denominator when that report disappeared — dropping one whose
  exclusive lines ran below the average made the merged percentage rise, not fall. The only guard
  was a zero-file check, so six reports going to five passed silently. The gate now checks four
  things. The assembly *names* surviving the merge must match an explicit set of the eight shipping
  assemblies (`vellum-preflight` for `VellumPdf.Cli`), so a report that never got written, or one
  written empty by a crashed run, usually fails by naming the missing assembly rather than by
  moving an average — "usually" because three of the seven test projects (`Kernel.Tests`,
  `Layout.Tests`, `Reader.Tests`) instrument an identical assembly set, so losing one of them costs
  no assembly its name; the report *count* must be exactly seven to catch that case instead. At
  most one report may be empty, since `VellumPdf.TestSupport.Tests` legitimately produces zero
  packages once its own target, `VellumPdf.TestSupport`, is excluded from instrumentation — a
  second empty report means a crash, not that. And each assembly's *valid*-line count must clear a
  floor seeded at roughly 75% of what it measured here, so an assembly whose instrumentation
  collapses to a single covered line can no longer report 100% and pass: the #229 defect one level
  down, where the denominator vanishes from a single assembly instead of the whole run. A separate
  per-assembly coverage floor (40%) stops a new subsystem landing at ~0% from hiding behind the
  other seven's average. The merge key also now strips a leading `src/`/`tests/`/`eng/` path
  segment before the existing package-relative normalization, closing a case where two spellings of
  one physical file's path doubled four assemblies' denominators in a local run. A new
  `coverlet.runsettings`, wired into the `dotnet test` step via `--settings`, excludes `[*.Tests]*`
  and `[VellumPdf.TestSupport]*` from instrumentation, so the denominator means shipping code rather
  than padding itself with near-100%-covered test helpers — CI-measured, excluding them raised the
  merged figure from 76.4% (44,702 unique lines, test assemblies instrumented) to 88.8% (31,368
  lines), because `VellumPdf.Conformance.Tests` had itself been running at only 46.5%. The global
  threshold moves from 68% to 84% to match. (#229)

- **The AOT smoke never covered `VellumPdf.Fonts.Standard14`, and never ran on Windows.**
  CI-only; nothing ships. This closes two holes in what the gate proves. The package embeds its 12
  Liberation TTFs as `EmbeddedResource` looked up by manifest string — exactly what trimming breaks
  silently — and nothing in the smoke or `VellumPdf.Cli` referenced it; the smoke's own comment
  claimed "Standard-14 fonts" coverage that was actually Kernel's built-in AFM metrics path, reached
  through Layout, not this package. The smoke now embeds a Liberation substitute via
  `EmbedStandard14Font`, inflates the resulting `/FontFile2` stream, and checks its sfnt version —
  proof the manifest lookup returned the real font under AOT, not just that a PDF was produced.
  Separately, the `aot-smoke` CI matrix ran only `ubuntu-latest` and `macos-26`, so a Windows-only
  Native AOT regression was discoverable only at release time, by which point the NuGet push had
  already happened. `windows-latest` is now in the matrix. (#219)

- **Eight `qpdf` oracle tests passed whether or not `qpdf` actually recognized their fixture as
  linearized.** Test-only; nothing ships. `qpdf --show-linearization` exits 0 and prints no
  `WARNING` for a linearized *and* a non-linearized file alike (executed directly against qpdf
  12.3.2 and 12.4.1; byte-identical in qpdf's source from 10.6.3 through 12.4.1, including CI's
  11.9.0, per review), so the eight `LinearizationQpdfTests` cases that stopped
  at `exit == 0` plus `DoesNotContain("WARNING", ...)` would have stayed green had `VellumPdf`
  silently stopped linearizing altogether. They now also assert
  `stdout.Contains("linearization data:")`, the header qpdf prints only once it accepts a file's
  hint tables — this is the one load-bearing addition here. A further eleven `QpdfCheck_Passes`
  cases (seven in `PdfValidatorOracleTests`, four in `ImageCodecOracleTests`) got the same
  treatment for symmetry, asserting
  `stdout.Contains("No syntax or stream encoding errors found")` alongside the existing exit-code
  check; measured directly, that line prints if and only if `exit == 0` (a warning forces exit 3),
  so for these eleven it is a redundancy guard against a change to that contract, not an
  independent discriminator — the exit check already covered the case that matters. All eleven
  also now capture the `timedOut` output `ExternalTool.TryRun` had been
  discarding via `out _`, as does the one `LinearizationQpdfTests` case that still discarded it.
  Found in review of #198 (PR #227). (#234)

- **Oracle tests across three test projects reported a pass, not a skip, when their external tool
  was missing.** Test-only; nothing ships. `GateOnCi` — duplicated five times, next to five
  near-identical process runners, across the Barcodes, Kernel and Layout test projects (one file in
  Barcodes; two in Kernel, `LinearizationQpdfTests` and `PadesLevelTests`; two in Layout,
  `ImageCodecOracleTests` and `PdfValidatorOracleTests`) — was a no-op off CI, except in the
  Barcodes copy, which already honored `REQUIRE_BARCODE_ORACLE == "1"` there too. All 73 of
  its call sites on `main` (counted directly: 2 in Barcodes, 18 in Kernel, 53 in Layout) let the
  calling method return normally instead of running its assertion, so xUnit recorded a pass; all
  but the 2 inside `ZxingDecodeOracleTests`' `bool`-returning helper did that via a bare
  `{ GateOnCi(tool); return; }`, the other two via `return false;`. 43 of the 73 gated on a missing
  CLI tool or interpreter (qpdf, poppler-utils, veraPDF, or python/zxing-cpp); the other 30 gated on
  a missing platform font or OTF font instead, an unrelated local-machine condition. A new
  `VellumPdf.TestSupport` project — with its own `VellumPdf.TestSupport.Tests`, so the gate and
  the runner have direct coverage rather than only the oracle tests built on top of them —
  consolidates all six oracle process runners in the tree — five near-identical copies, plus the
  conformance suite's own veraPDF runner, a different shape that never shared the defect below —
  into one `ExternalTool`, and the five `GateOnCi` copies into one `OracleGate`, which calls
  `Assert.Skip` instead of falling through a bare `return`. All five
  copies already drained both pipes concurrently before `WaitForExit`; their real defect was
  reading that drain with an unbounded `GetAwaiter().GetResult()`, unconditionally and ahead of the
  branch that kills a timed-out process, so a child that hung without closing its pipes hung the
  test host indefinitely. `ExternalTool` bounds that drain at 5 seconds — shared between both
  streams, not applied to each in turn — and reports a timeout as its own outcome rather than
  folding it into an empty string, which a caller checking for the *absence* of something — an
  error, a warning — could otherwise accept as if the tool had produced none. (#198)

- **`ExternalTool` could resolve to the wrong tool and hand its output to the caller anyway.**
  Test-only; nothing ships. `qpdf`, `pdftotext`, `pdftoppm` and `pdfsig` now resolve through an
  explicit `QPDF_HOME`/`POPPLER_HOME` environment variable before falling back to PATH, and a
  variable that is set but does not resolve is reported rather than silently falling back, because
  a bare name is not deterministic even on one machine: resolving `pdftotext` from a PowerShell
  session finds poppler, but from a Git Bash session finds Xpdf, a different codebase with no
  `-tsv` flag; the version banner alone does not tell the two apart, so `pdftoppm` needs the same
  check via `-png`. veraPDF gets that same `VERAPDF_HOME`-first treatment only on Windows, where it
  needs the variable to find its `.bat` launcher at all; on every other platform, including CI's
  ubuntu-24.04 runner, `VERAPDF_HOME` is not read here and veraPDF resolves by bare name, same as
  before this fix. The barcode decode oracle's `python` leg is unchanged too: it has no `*_HOME`
  and no identity check of its own, resolving by bare name everywhere, the ambiguity this fix
  removes for the other four. A hand-check in the "wrong" shell would never catch the swap, and the
  first version of this fix didn't either: a gated theory resolved and checked each tool's
  identity, but nothing stopped `ExternalTool.TryRun` itself from resolving the same wrong tool on
  every other call and handing its output to whichever test asked for it. Reproduced directly: with
  Xpdf shadowing poppler and no environment override, the identity theory correctly skipped, while
  eight `PdfValidatorOracleTests` text-extraction tests validated VellumPdf's own output against
  Xpdf and reported green. The identity check now lives on `ExternalTool` itself, gating every
  caller through the same skip-locally/fail-on-CI outcome a missing tool gets, rather than only the
  one test that used to check it. (#198)

- **`VeraPdfOracleTests`, the largest oracle gate in the tree at 273 cases, read `REQUIRE_VERAPDF`
  directly and never consulted the shared gate at all.** Test-only; nothing ships. Its two call
  sites (the 273-case cross-validation theory and a dedicated encrypted-file regression) compared
  the variable to the literal `"1"` and fell through to a bare `Assert.Skip` otherwise, so neither
  `CI`, `GITHUB_ACTIONS`, nor `REQUIRE_ORACLES` could turn a missing veraPDF into a build failure
  there. This repository's own CI was not exposed by that specific gap — `ci.yml` sets
  `REQUIRE_VERAPDF` to the same literal `"1"` the old check compared against — but a CI environment
  that instead relies on `CI`/`GITHUB_ACTIONS`/`REQUIRE_ORACLES`, or that sets `REQUIRE_VERAPDF` to
  `true` rather than `1`, would have silently skipped the one gate meant to catch a missing
  veraPDF. Both call sites now route through `OracleGate.Unavailable`, the same shared gate almost
  every other oracle test in the tree uses. (#198)

- **The conformance suite's own veraPDF wrapper carried a second, uncoordinated probe that the
  widened `ExternalTool` budget above never reached.** Test-only; nothing ships. `VeraPdf.IsAvailable`
  ran its own hardcoded 10-second `verapdf --version` check, independent of `ExternalTool`'s, and
  cached the result forever in a `static readonly` field initializer, so a single slow JVM or
  container cold start decided every later call in the same test run. Once its two call sites
  started routing that verdict through `OracleGate.Unavailable`, a merely slow probe escalated
  under CI and could fail all 273 `InProcessVerdict_EqualsVeraPdf` cases off that one sample — the
  exact flake the widened budget exists to remove, reopened through a second code path. `VeraPdf`
  now gates through `ExternalTool.CheckIdentity` directly, so it shares the same 30-second veraPDF
  budget and the same cache. That cache itself no longer keeps a timed-out or unstartable probe's
  verdict for the rest of the process — only a definitive one (a wrong banner, a non-zero version
  exit, an unresolvable `*_HOME`, or a missing poppler-only flag) is kept; a merely slow probe is
  retried on the next call, and routes through a new `OracleGate.Transient`, which skips rather
  than ever failing the build on a single timeout (see below for what a probe that keeps timing
  out now does instead). (#198)

- **40 tool-availability checks were dead code, and one oracle's `timedOut` outcome went nowhere.**
  Test-only; nothing ships. Once `ExternalTool.TryRun` started routing an unusable resolution
  through `OracleGate` itself (see above), the `if (!ExternalTool.TryRun(...)) OracleGate.Unavailable(...)`
  guard at each of its call sites for one of the five known tools could never see `TryRun` return
  `false` — the negated `if` was unreachable — so those 40 sites across `PdfValidatorOracleTests`
  (20), `LinearizationQpdfTests` (15) and `ImageCodecOracleTests` (5) are now a plain call. The same
  guard was dead at 2 more sites for a known tool elsewhere in the tree: `PadesLevelTests`' single
  `pdfsig` call and `ZxingDecodeOracleTests`' `pdftoppm` call, for 42 tree-wide. Two more `TryRun`
  call sites in the tree are not part of that count: `ZxingDecodeOracleTests`' own python leg,
  since python has no identity probe (see the entry above), so its call could, and still can,
  genuinely return `false`; and `VeraPdf.Validate`'s call in `OracleTests.cs`, never built on the
  dead-guard pattern at all — 44 `TryRun` call sites tree-wide in total. Separately, the barcode
  decode oracle's python leg discarded `ExternalTool.TryRun`'s `timedOut` output entirely (`out
  _`); a hung `eng/barcode-decode.py` run still reported exit code 0 with empty output, so the
  test failed on an empty decode-result collection instead of naming the timeout, the same
  contract pdftoppm's own leg already honored. (#198)

- **A few smaller oracle-tooling robustness fixes.** Test-only; nothing ships. `verapdf.bat`
  (veraPDF's Windows launcher, invoked through `cmd.exe`) is now run through the standard
  `cmd /c ""bat" "arg1" "arg2""` quoting form instead of .NET's own argument escaping, which cmd
  does not parse the same way — an argument containing `&` started a second command, and a
  `VERAPDF_HOME` containing a space broke the line entirely; both reproduced. `cmd.exe` is also
  resolved from `Environment.SystemDirectory` rather than by bare name, so a PATH without System32
  on it can no longer make a present veraPDF report as unavailable. `OracleGate`'s five environment
  variables (`CI`, `GITHUB_ACTIONS`, the new `REQUIRE_ORACLES`, `REQUIRE_VERAPDF`,
  `REQUIRE_BARCODE_ORACLE`) all accept `1` or `true` case-insensitively; on `main`, `CI` and
  `GITHUB_ACTIONS` were compared only against `"true"` and the two `REQUIRE_*` switches only
  against literal `"1"`, which would have left a CI system exporting `CI=1` (common outside GitHub
  Actions) with every oracle reporting a phantom pass rather than even a skip — the same defect the
  first entry above describes, reached through a different variable. And the veraPDF compliance
  checks in `PdfValidatorOracleTests` and `ImageCodecOracleTests` now assert veraPDF's
  own exit code is 0 or 1 before reading its report, so a broken JRE or a stale `VERAPDF_HOME` is
  reported as the environment problem it is, not as a conformance defect in the library. (#198)

- **The PDF/A-2b oracle in `ImageCodecOracleTests` matched a `compliant="true"` disjunct that
  veraPDF never emits.** Test-only; nothing ships. `compliant`/`nonCompliant` in its
  machine-readable report are counts (`compliant="N"`), not the `isCompliant="true"`/`"false"`
  boolean the overall verdict actually uses, so the disjunct was dead code, not a live defect. Both
  oracles' predicates now check only `isCompliant="true"`, matching what `PdfValidatorOracleTests`
  already did. (#198)

- **`LinearizationQpdfTests` had a hardcoded `C:\Users\Timothy\tools\qpdf\...` fallback path that
  let its ten tests run on this machine without `QPDF_HOME` set.** Test-only; nothing ships.
  Dropping that fallback in favor of `QPDF_HOME` alone means those ten tests now skip locally
  unless `QPDF_HOME` is set, the same as every other oracle test. (#198)

- **Two embedded-font checks in `PdfValidatorOracleTests` had no gate at all, so they phantom-passed
  even on CI.** Test-only; nothing ships. Both tests read `if (fontPath is null) return;` with no
  `GateOnCi` call, unlike the seventeen other platform-font sites in the same file, which all had
  one; a CI image without a platform font produced a silent green for both, and no environment
  variable could catch it. Every other case this change fixes was already visible to a CI that
  checked the right thing; these two were invisible to CI outright. Both now read
  `OracleGate.Unavailable("platform font for embedded-font qpdf oracle")` and
  `OracleGate.Unavailable("platform font for embedded-font pdftotext oracle")`, which fail the
  build the same way every other missing-dependency gate does. (#198 review, round 5)

- **A timed-out identity probe could still escalate to a build failure, from the one call site
  round 4's fix didn't reach.** Test-only; nothing ships. `ExternalTool.TryRun`,
  `VeraPdf.EnsureAvailable` and `ExternalToolResolutionTests.Resolves_ToTheClaimedTool` each
  re-derived the same branch over `IdentityStatus` and `IsTimeout`; the third read only `Status`,
  so a probe that had merely run out of time was sent to the escalating `OracleGate.Unavailable`
  instead of the always-skipping `OracleGate.Transient`, failing the build on one slow sample. That
  is exactly the defect round 4's own fix to `TryRun` exists to prevent, surviving in the one
  consumer that fix never touched. All three now route through a single new
  `ExternalTool.EnsureUsable`. Verified directly with
  `ExternalToolTests.TryRun_ForATimedOutProbe_SkipsRatherThanFailing_UnderAnEscalationSwitch`: a
  fixture that is the correct tool but answers past its probe budget (a `verapdf.bat` behind
  `VERAPDF_HOME` on Windows, a `PATH`-shadowing `sh` script elsewhere) skips under `CI=true` rather
  than failing; `OracleGate.Unavailable`'s own escalation logic is untouched, so a genuinely missing
  qpdf or pdfsig still fails the build exactly as before. (#198 review, round 5)

- **A tool whose identity probe keeps timing out skipped forever instead of ever escalating.**
  Test-only; nothing ships. Round 4 made a single timeout always skip and never cache, correct for
  one slow sample. But `VeraPdf.EnsureAvailable` is called once per test case, in a non-parallel
  collection, across the 273 `VeraPdfOracleTests` cases (confirmed by test discovery), so a
  persistently slow veraPDF would re-probe, and skip, all 273 times at the full 30-second budget
  each: about two and a quarter hours spent to skip the largest gate in the tree and report the
  run green. `ExternalTool.ProbeIdentity` now counts consecutive timeouts per tool and converts the
  third into a definitive, cached verdict that `EnsureUsable` routes to the escalating
  `OracleGate.Unavailable` instead; any non-timeout answer resets the count to zero. Verified
  directly with `ExternalToolTests.CheckIdentity_ForVerapdf_EscalatesAfterThreeConsecutiveTimeouts`.
  (#198 review, round 5)

- **veraPDF *validation* shared `TryRun`'s 30-second default budget, sized for a version-flag
  probe, not a full validation run.** Test-only; nothing ships. The two Layout call sites
  (`PdfValidatorOracleTests` and `ImageCodecOracleTests`) now pass the same 120-second budget
  `VeraPdf.Validate` in the conformance suite already used, and their `timedOut` outcome is
  asserted rather than discarded, so a validation run against CI's Docker-shimmed veraPDF that
  overruns is reported as a timeout instead of an unexplained exit code. Their exit-code guard
  (0 or 1 expected) also stopped calling exit 7 or 8 an "environment problem": veraPDF returns 7
  for a file it cannot parse and 8 for one it refuses as encrypted, and both name a defect in the
  PDF VellumPdf itself emitted, not the harness. The guard's condition (`exit is 0 or 1`) is
  unchanged. (#198 review, round 5)

- **33 dead `return;` statements after a gate that never returns have been removed.** Test-only;
  nothing ships. `[DoesNotReturn]` feeds nullable flow analysis, not reachability, so the compiler
  never flagged the unreachable `return;` left behind by the mechanical migration off `GateOnCi`'s
  `{ GateOnCi(tool); return; }` idiom: 32 single-line `{ OracleGate.Unavailable(...); return; }`
  blocks, plus one `Assert.Skip(...); return;` in `ConformanceCatalogTests`. None of the 33 was
  itself a phantom-pass defect; the gate before each already skipped or failed correctly. But it
  was the same bare-`return`-after-a-gate idiom this whole change exists to remove. (#198 review,
  round 5)

- **`ExternalToolResolutionTests` could itself report a passed test that ran no assertion, the
  exact #198 failure mode, inside the test built to catch it.** Test-only; nothing ships.
  `Resolves_ToTheClaimedTool` called `CheckIdentity` once to read a verdict, then, on the branch
  where that verdict was not `Ok`, called the single-argument `EnsureUsable(tool)`, which probed
  the same tool a second time. Against veraPDF's slow JVM cold start the two probes could disagree:
  a first attempt that timed out against a second, immediate one landing on an already-warm JVM and
  answering `Ok`. When they did, that branch's own `return;` ran before the assertion below it ever
  did, so xUnit recorded a passed test that had executed no assertion. `EnsureUsable` now has a
  second overload that takes the verdict already in hand instead of re-probing, and the test uses
  that one, so a single probe decides both the gate and the assertion (reproduced directly: a
  `verapdf.bat` that times out on its first call and answers instantly afterward now reports the
  test `Skipped`, and the fixture is invoked exactly once). The same double probe also meant a
  timed-out `Resolves_ToTheClaimedTool` case could advance `ConsecutiveTimeouts` by two rather than
  one. (#198 review, round 6)

- **Four `OracleGateTests` cases asserting `Assert.Throws<FailException>` would report the test
  `Skipped` rather than `Failed` if the escalation switch they exist to guard ever stopped
  escalating.** Test-only; nothing ships. xUnit v3 rethrows a caught `SkipException` out of
  `Assert.Throws` by design (this file's own class doc already covers why), so a regressed
  `OracleGate.IsRequired` that made `OracleGate.Unavailable` call `Assert.Skip` instead of
  `Assert.Fail` would report the whole test as a skip rather than failing it on the resulting type
  mismatch. All four now use the same raw `try`/`catch` the round-5 join test already used for
  `SkipException`, asserting both the caught exception's type and that its message names the
  dependency. Reproduced directly against the fix: neutering the `CI` disjunct in `IsRequired` and
  rerunning `Unavailable_WithCiTrue_FailsNamingTheDependency` reports it `Failed`, on
  `Assert.IsType<FailException>` catching the resulting `SkipException` instead, rather than
  letting the regression pass as a skip. (#198 review, round 6)

- **A few smaller round-6 fixes to the round-5 tests themselves.** Test-only; nothing ships. The
  30-second timeout canary now asserts `VeraPdfProbeTimeoutMsOverrideForTests` is at its default
  before relying on the literal budget it pins, so a run against a leaked override fails on that
  assertion, naming the actual cause, rather than on the literal-30000ms one further down silently
  checking the wrong number. The two tests that shrink that
  override for a faster fixture now set it only after their own temp directory is safely created,
  not before, so a throw from `Directory.CreateTempSubdirectory` can no longer leave the shortened
  budget in effect process-wide without reaching the `finally` block that resets it. The join
  test's `SkipException` assertion now also checks that the message names "verapdf", so it can no
  longer accept a `Transient` skip for the wrong dependency. Three comments described guarantees
  the code did not have: `ConsecutiveTimeouts`' thread-safety comment credited per-key atomicity of
  `AddOrUpdate` and `TryRemove` individually, which does not make the two calls an atomic pair
  together; the actual guarantee is `CheckIdentity`'s `Lazy<IdentityResult>`, which serialises
  every probe for one tool so those two calls can never race for the same key. The `TryRemove`
  after an escalated verdict claimed it let "a later recovery start counting from zero," but the
  escalated verdict is cacheable, so `CheckIdentity` never calls `ProbeIdentity` for that tool
  again; there is no later recovery for the streak to resume from.
  `ConsecutiveTimeoutEscalationBound`'s own comment read as though it bounded test cases; it bounds
  probes, and the same `Lazy` collapses many concurrent callers racing for one tool into a single
  probe. Finally, the veraPDF exit-code guard in `PdfValidatorOracleTests` and
  `ImageCodecOracleTests` fires for any exit outside 0 or 1, but its message named only exit 7 and
  8; it now names only whichever code actually fired. (#198 review, round 6)

- **Round-7 review: a design gap in `EnsureUsable`'s two-argument overload, plus prose the round-6
  pass got wrong.** Test-only; nothing ships. `EnsureUsable` took a tool name and an
  already-probed verdict as separate parameters, with nothing tying the two together: a caller
  could gate on a verdict probed for one tool under a different tool's name, misrouting
  `REQUIRE_VERAPDF`/`REQUIRE_BARCODE_ORACLE`'s per-dependency scoping along with it (reproduced).
  `IdentityResult` now carries its own `Tool`, stamped by `CheckIdentity`, and the overload reads
  the name from there instead of taking one, making the mismatch unrepresentable rather than
  merely undocumented. The 30-second timeout canary's own comment overstated what it caught: given
  this class's actual test order, it runs before either of the two tests that touch
  `VeraPdfProbeTimeoutMsOverrideForTests`, so it could not have been catching a leak from an
  earlier one. `ExternalToolTests` now asserts the same default from `IDisposable.Dispose`, run
  after every test regardless of order, and the canary's own comment says only what it actually
  pins. Five `Assert.Contains` calls — the round-5/6 join test and the four cases converted from
  `Assert.Throws<FailException>` — checked only for a bare dependency name that the gate's own
  detail text can independently contain, so each would still pass against a message naming the
  wrong dependency; all five now check for `"oracle '<name>'"` instead. The veraPDF exit-code
  `switch`, byte-identical between `PdfValidatorOracleTests` and `ImageCodecOracleTests`, moved to
  a new `VellumPdf.TestSupport.VeraPdfExitCode` — the shared home this PR's own thesis argues for.
  On the prose side: a CHANGELOG sentence above asserted `ZxingDecodeOracleTests`' python leg was
  both counted among the 42 dead-guard sites and excluded from them in the same clause; it now
  names both call sites the 44 tree-wide `TryRun` calls exclude — that python leg, and
  `VeraPdf.Validate`'s own call in `OracleTests.cs` — instead of one. A doc comment on
  `EnsureUsable(string)` dated its "three call sites re-derived the same branch" milestone to the
  two-argument overload, which came a full round later; restored to the one it actually describes,
  round 5. And three comments a round-6 em-dash sweep turned into misparsed lists or run-on
  sentences — on `IdentityResult`, `ProbeIdentity`, and the `Kill(entireProcessTree: true)` branch
  — are recast with a colon, a full stop or a parenthesis instead of the dashes or the added
  commas that broke them. (#198 review, round 7)

- **`Info.Keywords` was never mirrored into the XMP packet.** `XmpMetadataWriter` already mirrored
  Title, Author, Subject, and Creator into `dc:title`, `dc:creator`, `dc:description`, and
  `xmp:CreatorTool`; Keywords was the one descriptive field that reached only `/Info`. It now emits
  `pdf:Keywords` as scalar text per the XMP Spec §8.7 Adobe PDF schema, not an `rdf:Bag`, which is
  how `dc:language` is typed instead. This is symmetry, not a conformance fix: ISO 32000-2 §14.3.4's
  Info/XMP equivalence rule scopes only to the two date fields, and absence from XMP is not itself
  a violation under ISO 19005-2. It's user-visible with `EncryptMetadata = false` (#182): the XMP
  packet stays cleartext while `/Info` stays encrypted, and Keywords was the one descriptive field
  a consumer honouring that flag could never read in cleartext. (#199)

## [2.2.0] - 2026-08-28

### Breaking changes

- **`PdfDictionary.Set`, `TryGet` and `Get` now throw `ArgumentNullException` for a `null` key.**
  Previously `TryGet(null, out _)` returned `false`, `Get(null)` returned `null`, and
  `Set(null, value)` appended an entry that only failed later — with a `NullReferenceException` out
  of `WriteTo`, once the dictionary was serialised. All three are Stable API, which is why this is
  recorded here rather than under Security, where the rest of this fix lives: without the guard, a
  `null` key would behave differently depending on which side of the internal indexing threshold a
  dictionary sits — returning `false` below it, throwing above it — exactly the property that
  threshold is supposed to be free to move without changing what callers observe. (#208)

### Security

- **`OwnerPassword = ""` beside a real `UserPassword` produced a file with no real password
  protection at all, in every release from v1.0.0 through v2.1.0.** `??` treats an empty string as
  a value, not as "unset", so that combination sealed `/O` and `/OE` (ISO 32000-2 §7.6.4.4.6,
  Algorithm 9) under the empty password instead of falling back to the user password. At `/R` 6 an
  empty password fails the `/U` check and satisfies the `/O` check, so *any* conforming reader lands
  on owner access when no password is supplied. That is a property of the file itself, not of the
  order a particular reader tries `/U` and `/O` in. Verified concretely: a file written by v2.1.0
  with `UserPassword = "hunter2", OwnerPassword = ""` opens with **no password supplied at all**,
  and the catalog, hence the whole object graph, decrypts. The document's confidentiality is gone,
  not merely its permission flags: nothing enforced `Permissions`, but nothing enforced
  `UserPassword` either. `OwnerPassword = ""` beside a non-empty `UserPassword` now throws instead
  of producing a file. Both passwords empty is unchanged, since an unprotected document is
  legitimate and ISO 32000-2 permits an empty owner password. `OwnerPassword = null` is unchanged
  too: that is the documented fallback to the user password as owner, and it does not reproduce
  this defect (`/O` is sealed under the real user password, not the empty string) — though anyone
  who can open the document still holds owner access under it, so `Permissions` still binds nobody.
  The guard sits in `StandardSecurityHandler`'s constructor, which is Stable API and callable
  directly, and in `PdfDocument.Encrypt`, so the failure surfaces at the call site rather than at
  `Save()`; `VellumPdf.Layout.Document.Encrypt` inherits it by delegation. (`EncryptionSetup.TryAuthenticate`,
  this library's own authentication order, is why our reader reports such a file's access level as
  owner rather than user — that explains what we report, not why the exposure exists.)

  A document already written with this shape cannot be fixed in place: correcting it means
  re-deriving `/O` and `/OE`, which needs a real owner password behind them from the start. Affected
  documents must be re-encrypted from the original plaintext, with a distinct `OwnerPassword` this
  time. (#211)

- **`PdfDictionary` lookup is no longer quadratic in the key count.** `Set` and `TryGet` now build a
  hash index once a dictionary passes 16 entries, rather than scanning the whole entry list on every
  call. The `/Encrypt` dictionary is parsed, and copied again by `EncryptionSetup.DereferenceValues`,
  before any password is checked, on a file anyone can send, so a hostile document naming tens of
  thousands of keys there previously cost time quadratic in that count with nothing to show for it:
  opening a fixture with an 80,000-key `/Encrypt` dictionary took about 27 seconds before this fix and
  well under a second after. `EncryptionSetup`'s `/CF` cap (`MaxCryptFilters`, still 64) keeps its
  comment but loses the reason it used to give: every term that touches `/Encrypt` is linear now, so
  the cap no longer bears any of the weight of bounding this cost. It stays because a real document
  names one or two crypt filters, not sixty-four. (#208)

## [2.1.0] - 2026-08-28

### Breaking changes

- **A password-protected document now reaches `PdfPreflight` as `PdfPasswordException`, which no
  existing `catch` covers.** Every prior version threw `UnsupportedPdfFeatureException`, and so
  `NotSupportedException`, for any `/Encrypt` at all, so that is what a caller of
  `PdfPreflight.Validate` or `PdfPreflight.DetectClaimedProfiles` wrote to detect an encrypted file.
  Both are Stable API in a Stable package, and both now open an encrypted document whose empty user
  password suffices, and throw `PdfPasswordException` for one that needs a non-empty password. That
  exception derives from `Exception` directly, and deliberately so: a document the reader
  understands but was not given the credentials for is not an unsupported feature. An existing
  `catch (NotSupportedException)` around either method therefore lets it through. Catch
  `PdfPasswordException` beside it. (#97)

- **`PdfDocument.DocumentId` now throws `ArgumentException` for a value that is not 16 bytes.**
  Previously any other length was accepted and then written as no `/ID` at all — silently. ISO
  32000-2 Table 15 requires `/ID` once `/Encrypt` is present, so on an encrypted document that
  produced a file qpdf rejects outright ("invalid /ID in trailer dictionary"), with nothing to tell
  the caller which value caused it. On an unencrypted document the old behaviour merely omitted an
  optional entry, so code that set a wrong-length id and relied on that omission now sees an
  exception. `DocumentId` is Stable API, which is why this is recorded here rather than under
  Fixed. (#97)

### Added

- **A committed corpus of encrypted PDFs, one per standard-security-handler `/V`+`/R` combination.**
  Generated once with qpdf and committed rather than shelled out for at test time, so the corpus is
  byte-identical on CI and locally and leaves no silently-skipped gate. A guard test pins each fixture
  by SHA-256 as well as `/V`, `/R` and `/CFM`: qpdf refuses to write RC4 without `--allow-weak-crypto`
  and still leaves a zero-byte file behind, and two fixtures are both `/V 4 /R 4`, differing only in
  the cipher — neither an existence check nor a `/V`+`/R` check would notice either. Groundwork for
  the decrypt side. (#99)

- **Hand-written RC4 and MD5 primitives for the legacy (`/V` 1–2) decryption path.** Internal only —
  no public surface yet, no reader wiring, no security handler; that is a separate change. The BCL
  has never shipped RC4, and its `MD5` type defers to the OS crypto library everywhere except Browser
  WASM, where MD5 is unsupported outright, so decrypting an old PDF under Blazor WASM would otherwise
  be a dead end. `PdfDocument`'s `/ID` generation (ISO 32000-2 §14.4) now goes through this MD5 too,
  in place of the BCL call it used before, so the codebase is actually clear of CA5351 (flags MD5 as
  weak) rather than clear of it only on the new, not-yet-wired decryption path — and Browser WASM
  document writing, not just decryption, no longer depends on a platform MD5 that isn't there. RC4 is
  verified against all three vectors in draft-kaukonen-cipher-arcfour-03 Appendix A, including the
  309-byte vector that runs the keystream past its first 256-byte cycle; MD5 against the full RFC
  1321 §A.5 suite plus a length sweep across the padding and block boundaries, and a differential
  sweep against the BCL. `/ID` itself is pinned by a known-answer test, because nothing else
  pinned it: every golden document sets its own id, and the computed one folds in a millisecond
  timestamp, so no snapshot could cover it. Groundwork for the decrypt side. (#97)

- **The decrypt side of the Standard security handler, covering every `/V`+`/R` combination the
  committed corpus (#99) exercises: `/V` 1/`/R` 2 (RC4-40) through `/V` 5/`/R` 6 (AES-256).**
  Internal only: no public surface, no `PdfReader` wiring, no `/Encrypt` gate; a decrypting reader
  is separate work. Covers Algorithm 2 (file key from a password), Algorithms 4/5 and 7 (verifying
  a user or owner password), Algorithm 2.A and the R6 permission check for `/V` 5, and the
  per-object key that folds in the object's generation number, which is why this had to wait for
  #121. Verified against every corpus fixture: deriving the file key from both the correct and a
  wrong password for each one, and decrypting a real content stream to the exact bytes qpdf's own
  encryption produced — checked against an external tool's output, not only internal consistency.
  The `/EncryptMetadata false` fixtures pin that Algorithm 2 step (f) shifts the derived key, not
  just `/U`. The empty user password most encrypted PDFs actually use had no fixture when this
  landed and was covered by independently computed vectors; `enc-aes-128-emptyuser.pdf`, added with
  the reader wiring below, covers it end to end. (#97)

- **Decryption on read: `PdfReader.Open` takes a password and reads encrypted PDFs.** The Standard
  security handler at `/V` 1, 2, 4 and 5 and `/R` 2 through 6 — RC4-40 through RC4-128, AES-128
  (`/AESV2`) and AES-256 (`/AESV3`) — plus the `/Crypt` filter (ISO 32000-2 §7.4.10) and crypt
  filters naming different methods for strings and streams. Strings are decrypted in `Resolve` under
  the identity of the indirect object containing them (ISO 32000-1 §7.6.2, Algorithm 1) and stream
  bodies on the decode path; `ParsedStream.RawBody` still holds the verbatim file bytes, which
  `StreamRule` and `HexStringRule` need for byte offsets and lengths.

  The supplied password is tried as the owner password first and the user password second, so one
  that satisfies both reports the higher-privilege access. A wrong one throws the new
  `PdfPasswordException`. `PdfDocumentReader.Encryption` reports `/V`, `/R`, the stream and string
  ciphers, key length, permissions, `/EncryptMetadata` and which password authenticated — no key
  material, and no `/O`, `/U`, `/OE` or `/UE`.

  What is left in the clear, per the spec: the trailer `/ID`, the `/Encrypt` dictionary's own
  strings, cross-reference streams (§7.5.8.2, body and dictionary alike), streams whose data lives
  in an external file (§7.6.1), the document's metadata stream under `/EncryptMetadata false`
  (Table 21 — a page's or an XObject's metadata is not exempt), and a signature dictionary's
  `/Contents`, which ISO 32000-1 leaves unstated: a signer patches those hex digits into
  already-serialized bytes, so decrypting them would corrupt `/ByteRange` verification. That last
  exemption covers `/Type /Sig`, `/Type /DocTimeStamp`, and a `/Type`-less dictionary carrying a
  `/ByteRange` array with a string `/Contents`, since Table 252 makes `/Type` optional. qpdf agrees
  on the shape that matters most: it leaves a `/Type /Sig` dictionary's `/Contents` byte-identical
  while encrypting that same dictionary's `/Reason`, `/Location` and `/M`, and does so whether or not
  the dictionary is reachable from a signature field. Its rule keys on `/Type /Sig` alone, so it does
  encrypt `/Contents` on the other two shapes exempted here — meaning a document qpdf encrypted after
  signing can still hand back an archive timestamp's ciphertext. This exemption is the reading that
  cannot corrupt a signature, not a claim about what every producer does.

  At `/R` 5 and 6 the permissions come from `/Perms` (ISO 32000-2 Algorithm 13), the copy sealed
  under the file key, rather than the dictionary's `/P`, which nothing protects at those revisions.
  Only where the document carries a `/Perms` that recovers, though: Table 21 does not require the
  entry, so deleting it — or corrupting one byte of it, which fails Algorithm 13's marker check —
  falls back to `/P` and reports whatever an editor wrote there. qpdf, poppler and pdfium all behave
  the same way, and refusing the file over an optional entry would make this the only reader that
  cannot open it. `PdfEncryptionInfo.Permissions` documents the distinction.

  Verified against the committed corpus (#99): for the eleven rows built from the baseline with the
  `u`/`o` password pair, the page content decrypts to the baseline's bytes, `/Info /Title` to its
  exact expected text, and each opens under both passwords. The other rows take their own passwords
  or are not the baseline's object graph, and their own tests say what each pins. Nine fixtures were
  added for this work, covering an empty user password, an object stream with a cross-reference
  stream, nested strings, a 40-character password, one password serving as both roles, a non-ASCII
  password whose `/U` is PDFDocEncoding-derived, an incremental update over an encrypted document,
  a linearized document, and one combining linearization, object streams and cleartext metadata.
  (#97)

- **A committed corpus of PDFs not produced by VellumPdf's own writer.** Test-only; nothing ships.
  Every reader fixture before this one came from VellumPdf's writer, which only ever emits
  generation 0 and never a hybrid-reference file or another producer's object-stream layout — the
  #121 review found three defects that shared exactly that root cause. Sourced from qpdf and
  poppler where a tool can produce the shape, hand-built where none can: qpdf recomputes `/Length`
  on every write, so it cannot produce a `/Length`-mismatched file, and separately its own
  documentation states "We do not support creation of hybrid files." Covers object streams,
  cross-reference streams, linearization, a poppler-produced incremental update, a
  nonzero-generation catalog surviving both a read and a poppler-appended revision, a freed object
  number reused at a bumped generation, and three damaged-file shapes (a truncated tail, an
  out-of-range `startxref`, and a `/Length` that disagrees with the real stream body). One fixture
  pins ISO 32000-2 §7.5.8.4's "hidden object" convention; qpdf is the independent oracle for the
  hidden object itself. A second, related fixture puts the same free-then-redefine shape in a
  single revision, a shape §7.5.8.4's normative sentence doesn't cover — tracked as an open erratum
  in pdf-association/pdf-issues#237, whose discussion so far favours a reading VellumPdf
  deliberately differs from (#206) — documented as pinning VellumPdf's current behavior on a
  contested construct, not a conformance claim. Mutation testing found every mutation the corpus
  could catch also broke a pre-existing synthetic test: it closes a dialect-confidence gap in the
  reader's coverage, not a gap in its logic. (#196)

### Changed

- **`PdfReader.Open` no longer rejects an encrypted document out of hand.** Every prior version threw
  `UnsupportedPdfFeatureException` on `/Encrypt`; it now reads the document, and the cases that
  remain unsupported are narrower: `/Filter /Adobe.PubSec`, `/V 3` (whose algorithm ISO 32000-1
  Table 20 leaves unpublished), and a `/StrF` naming a crypt filter method this library does not
  implement, all at `Open`. An unresolvable `/StmF` fails later, at the first decode, because a
  document whose streams cannot be decrypted still has readable strings.

  A file that needs a non-empty password throws `PdfPasswordException`, which no `catch` written
  against the old behaviour covers. See Breaking changes above.

  `PdfDocumentReader.Dispose` clears the file encryption key, where it used to do nothing, so a
  disposed reader is now unusable: resolving an object on one throws `ObjectDisposedException`
  rather than decrypting against a zeroed key.

  `vellum-preflight` reports a password-protected file as an error line rather than crashing, and
  `PdfPreflight.Validate` reports a document whose streams cannot be decoded as unevaluable instead
  of failing it against whichever clauses its rules happened to be checking. ISO 19005-2 §6.1.3
  forbids `/Encrypt`, which the reader used to enforce by refusing to open such files at all;
  `FileTrailerRule` checks it now. (#97)

- **Dependency versions across the board, none of which change what ships.** PublicApiAnalyzers
  moves to 5.6.0, Microsoft.NET.Test.Sdk to 18.9.0, Verify.XunitV3 to 31.28.0, CsCheck to 4.8.0,
  coverlet.collector to 10.0.1, and Microsoft.SourceLink.GitHub to 10.0.400. Every one is build- or
  test-time only. `System.Security.Cryptography.Pkcs`, the single third-party runtime dependency this
  repository ships, was already current at 10.0.11.

  SourceLink looks like the exception and is not. The SDK has imported it implicitly since .NET 8 and
  steps aside only when `GeneratePathProperty` is set, which this repository does not set — so
  packing at 10.0.400, at 8.0.0, and with the reference deleted yields byte-identical symbols and
  package metadata. Source stepping works, but not because of this version (#202).

  xunit stays on 3.x. 4.0.0 moves to Microsoft.Testing.Platform, which the .NET 10 SDK will not run
  through the VSTest target, so it needs its own migration (#200).

- **`PdfIndirectReference` and `PdfIndirectObject` honour generation, which changes four members
  on surfaces Stable/Shipped since 2.0.0.** `PdfIndirectReference.WriteTo` now emits the real
  generation instead of a hardcoded `0`; `Equals` narrowed, so `new PdfIndirectReference(5)` no
  longer equals a parsed `5 1 R` — a genuine break for anything keying a collection on this type;
  `GetHashCode` returns different (now deterministic, unlike `HashCode.Combine`'s per-process
  salt) values than in 2.0.0; and `PdfIndirectObject.Reference` returns `new(ObjectNumber,
  Generation)` rather than `new(ObjectNumber)`, unobservable unless the object was built through
  the new three-argument constructor. See Fixed, below, for why. (#121)

- **Encrypted documents now emit different `/P` and `/Perms` bytes.** Two reserved bits that
  ISO 32000-2 Table 22 requires set for R >= 3 were always emitted as 0; they are forced on now,
  so a byte-for-byte diff against a document encrypted with an earlier version will show this on
  every encrypted output. Permissions actually granted are unaffected. See Fixed, below, for why.
  (#189)

- **`EncryptMetadata = false` now genuinely leaves the metadata stream unencrypted.** If you
  already set this to false, upgrading changes what your output exposes: the whole XMP packet
  becomes readable without the password — `dc:title`, `dc:creator`, `dc:description`,
  `dc:language`, `xmp:CreatorTool`, `pdf:Producer`, and the creation and modification dates.
  See Fixed, below, for why. (#182)

### Fixed

- **PDFDocEncoding treated 0xA0 as Latin-1 does.** That byte is EURO SIGN in Annex D, not NO-BREAK
  SPACE, so a password containing `€` could not be encoded at all while one containing U+00A0 was
  encoded as a Euro sign. Both are now right: `€` reaches 0xA0, and U+00A0 has no representation, so
  a candidate containing it is dropped rather than silently altered. The code points Annex D marks
  Undefined — 0x7F, 0x9F, 0xAD and twenty-one more — keep encoding as themselves: this encoding
  exists to reproduce the bytes a producer hashed, and dropping a candidate over one of them would
  stop a correct password from opening its document. (#97)

- **The clean-room check now scans commit messages, not only files.** CLAUDE.md forbids a
  disallowed reference library's name anywhere in the tree, commit messages included, but the gate
  only ever read working-tree files — so a message naming one passed CI and merged into public
  history, where it cannot be corrected without rewriting it. CI checks out full history for this;
  the check skips silently where no base ref resolves, since it is a second line of defence over the
  file scan and a shallow checkout is not a finding. (#97)

- **An `/Encrypt` dictionary could declare unboundedly many crypt filters.** Everything the handler
  reads out of that dictionary runs before the password is checked, and dictionary lookup is a
  linear scan — so copying an `/CF` with sixteen thousand entries cost about 1.4 s on a 520 KB
  file where eight thousand cost about 0.45 s, and the gap widens with the square. A conforming
  document names one or two; more than 64 is now refused. `SECURITY.md` says what remains true
  rather than claiming more: parsing a dictionary with very many keys is quadratic whether or not
  the file is encrypted, and bounding input size is the caller's job. (#97)

- **A document written without an owner password would have opened to anyone.** The handler falls
  back to the user password when no owner password is given, as `PdfEncryptionSettings.OwnerPassword`
  documents — but nothing depended on that fallback, so a one-token edit removing it passed every
  test in the solution while deriving `/O` from the empty string. Every such file would then have
  opened at owner privilege for a caller supplying nothing. The clause is now pinned. (#97)

- **`vellum-preflight` reported nothing at all for two kinds of file.** An encrypted document whose
  `/StmF` names a crypt filter its own `/CF` does not define, and a file that is not a PDF, both
  exited 2 with an empty stderr on the default invocation, while the same files named their problem
  precisely when a profile was given with `-p`. Profile auto-detection opens the document before the
  validation loop does, and only the loop had the diagnosis. (#97)

- **An object referenced from inside `/Encrypt` came back as ciphertext, silently.** Authentication
  runs before a decryptor exists — which is what keeps `/O`, `/U`, `/OE` and `/UE` out of string
  decryption — and §7.6.1 lets every non-string entry of that dictionary be an indirect reference.
  Following one cached its target undecrypted, so a document whose `/Encrypt` pointed at an object
  it also used handed that object's strings back as ciphertext to everything that read it
  afterwards, with no exception and nothing to distinguish it from a decrypted value. The cache is
  now dropped once the decryptor exists, keeping only the encryption dictionary itself. (#97)

- **`vellum-preflight` crashed on a public-key-encrypted file given with no arguments.** Profile
  auto-detection opens the document before the validation loop's own handler is reached, so an
  unsupported security handler escaped as an unhandled exception where the password case beside it
  had already been fixed. (#97)

- **`/Encrypt /Filter` was the one entry read before indirect values were resolved.** An indirect
  one was reported as a handler named `/(missing)` and the document refused, though §7.6.1 requires
  only the encryption dictionary's strings to be direct. (#97)

- **An indirect `/CFM` or crypt-filter `/Length` was not resolved.** §7.6.1 requires only the
  encryption dictionary's STRINGS to be direct objects, so either may be an indirect reference. The
  dereferenced copy the handler works on covers `/CF` and its per-filter dictionaries but stops one
  level short of their values. A `/CFM` that reads as missing is indistinguishable from one naming a
  cipher this handler does not implement, which fails hard on the first stream after the document has
  already opened; an unresolved crypt-filter `/Length` silently disables both the cipher-implied key
  size and the per-cipher clamps, which derives the wrong key and reports the correct password as
  wrong. (#97)

- **An encrypted document whose trailer `/ID` was absent or empty would not open.** Algorithm 2
  step (e) appends `/ID[0]` to the MD5 input, and appending nothing is well defined — the producer
  that omitted the entry hashed the same bytes the reader now does, so the derivation lands on its
  key. Table 15 does require `/ID` alongside `/Encrypt`, but qpdf and poppler both open such a file,
  and refusing it made a document readable everywhere except here. (#97)

- **A stream whose declared `/Length` landed on `)`, `{`, `}` or a lone `>` failed the parse.** The
  parser recovers from a wrong `/Length` by scanning for `endstream`, but the token read that
  detects the mismatch threw on those bytes instead of falling through to the scan. Encryption makes
  it ordinary rather than exotic: ciphertext is high-entropy, so a stale length lands on one of them
  a few percent of the time. (#97)

- **A reference's generation number is honoured instead of discarded.** `PdfIndirectReference`
  carried only an object number, and the parser dropped a parsed `N G R`'s middle field too, so
  every reference read from a document looked like generation 0. With an xref table keyed on
  object number alone, `10 2 R` resolved to whatever object 10 held at generation 0 instead of
  nothing, and a document with a legitimately nonzero generation anywhere — including its own
  `/Root` — either resolved the wrong object or failed to open. (#121)

- **A rewritten object at a nonzero generation now round-trips through `AppendRevision`.** The
  incremental-update writer hardcoded every re-emitted object, including the catalog, to
  generation 0. Long-term-validation and archive-timestamp signing both rewrite the catalog, so
  a base document whose catalog sat at a nonzero generation got a trailer `/Root` that disagreed
  with the object header and xref entry next to it and failed to reopen; rewriting any other
  object at the wrong generation failed the same way but silently, resolving to nothing with no
  exception. `PdfIndirectObject` gains a matching `Generation` and a three-argument constructor
  to carry the real value through. (#121)

- **A freed object number no longer resurfaces from an older revision.** Classic-table `f`
  entries and xref-stream type-0 rows were discarded instead of recorded, so an object deleted
  in the newest revision could still resolve from a stale entry in an older one. Both are now
  tracked, scoped per revision so a hybrid file's `/XRefStm` still resolves an object that an
  earlier section marks free. That pairing is how such a file hides an object from a
  classic-table-only reader: the older section's free entry is what a PDF 1.4 consumer finds,
  while a PDF 1.5 consumer takes the cross-reference stream's entry and ignores it. (#121)

- **A malformed generation field no longer takes down the document, or aliases onto the wrong
  object.** A sloppy but unambiguous field (space-padded rather than zero-padded) still parses.
  One that is genuinely unparseable, or exceeds the ISO 32000-2 §7.5.4 ceiling of 65535, is
  recorded as unknown rather than guessed at 0, so the object's header takes over instead of the
  object going unresolvable at every generation. A reference whose own token is unparseable,
  negative, or exceeds 65535 no longer aborts the document either; it simply matches no real
  xref entry, the same outcome an ordinary mismatch already produces. (#121)

- **An `/Encrypt` entry present only in a hybrid file's `XRefStm` dictionary is no longer
  missed.** The classic-trailer check alone can't see it. ISO 32000-2 §7.5.8.4 permits a
  hybrid-reference producer to put `/Encrypt` on the XRefStm dictionary instead, so such a file
  parsed as if it were plain — producing garbage rather than `UnsupportedPdfFeatureException`.
  (#183)
- **A stream body that happens to contain the literal bytes `endstream` no longer truncates
  there.** The endstream scan took the first occurrence with no check at all, so a binary stream
  (an embedded font subset, a compressed image) that contained those nine bytes lost everything
  past them, silently. It now prefers a candidate whose following bytes look like `endobj` or the
  next object's header, checked independently of whether an EOL precedes the marker — requiring
  the EOL first sent an earlier version of this fix past a real but non-conformant terminator into
  a later object's, silently absorbing everything in between. Falls back to an EOL-preceded match,
  then to the first literal occurrence, so it can never do worse than the naive scan it replaces.
  Bounded per stream so a file with many such streams can't turn recovery into quadratic work.
  (#105)
- **A `startxref` more than 2048 bytes from EOF is found again.** The backward search window was
  too tight for a file padded after `%%EOF` (some producers reserve a byte-range window for a
  signature added later); it's now 1 MiB. The search itself now scans backward from EOF too, so
  its cost tracks how far back the marker actually is instead of paying for the full window on
  every open. (#105)

- **`/P` bits 7-8 are now set, as ISO 32000-2 Table 22 requires for R >= 3.** `PdfPermissions`
  has no flag at `1 << 6` / `1 << 7` — the enum goes straight from `Annotate` to `FillForms` —
  so those two reserved bits were always emitted as 0 regardless of the comment above the code
  claiming otherwise. **This changes the `/P` and `/Perms` bytes emitted for every encrypted
  document** (`/Perms` wraps `/P`, so it moves too); a diff against a document encrypted with an
  earlier version will show this. Permissions actually granted are unaffected. (#189)
- **Encrypting a PDF/UA-1 document no longer fails with a PDF/A error.** The `Save()` guard
  tested `Conformance != PdfConformance.None`, so PDF/UA-1 (ISO 14289-1, which has no rule
  against encryption) was rejected under a message that named ISO 19005-2 §6.3.1, a clause it
  isn't subject to. PDF/UA-1 now has its own check instead: encrypting with permissions that
  omit content extraction (`PdfPermissions.Extract`) is rejected, because ISO 14289-1 §7.16
  requires that assistive technology be able to extract content, and `Save()` would otherwise
  emit a document that fails its own declared conformance by construction. (#188)
- **`/EncryptMetadata false` now actually exempts the metadata stream.** The flag was written
  into the `/Encrypt` dictionary and the `/Perms` block, but nothing stopped the metadata
  stream's own body from being encrypted anyway, contradicting ISO 32000-2 §7.6.2 and the flag
  sitting right next to it. **If you already set this to false, upgrading changes what your
  output exposes**: the whole XMP packet is now genuinely cleartext — `dc:title`, `dc:creator`,
  `dc:description`, `dc:language`, `xmp:CreatorTool`, `pdf:Producer`, and the creation and
  modification dates — where the bug previously encrypted it despite the flag. Leave it at the
  default `true` unless that exposure is a requirement you've weighed. (#182)

## [2.0.0] - 2026-08-17

The first major version since 1.0. Every package moves to 2.0.0 together, as usual.

Two things made a major version necessary: assemblies are strong-named, which changes their
identity, and the analyzer that was supposed to be locking the public API is now actually
locking it, which meant fixing the defects in that surface while doing so was still free.
Most of the rest is work that had to land before the surface froze.

**Read [Upgrading to 2.0](https://github.com/Tim81/VellumPDF#upgrading-to-20) first if you bind to an assembly
identity by hand** — a `PackageReference` needs no change, but a binding redirect, an
`InternalsVisibleTo`, or an `Assembly.Load` string does.

### Breaking changes

#### Assembly identity

- **All eight packages are strong-named** (`eng/VellumPdf.snk`), with public key token
  `b2757187a6d18ae5`. `AssemblyVersion` is pinned to `2.0.0.0` for the whole 2.x line, so
  servicing releases will not force another rebind. (#53)

#### Public API

| Change | Was | Now |
| --- | --- | --- |
| `PdfSignature.ByteRange` | `int[]` | `ReadOnlyMemory<long>` (#178) |
| `PdfLinkAnnotation.Flags` | `int` | `PdfAnnotationFlags` (#176) |
| `TextEncodingWarning` character | `char` | `System.Text.Rune` (#177) |
| `CcittImageLoader.Load` | two overloads, four positional knobs | one overload taking `CcittOptions` (#177) |
| `PdfPreflight.Validate(PdfDocumentReader, PdfConformance)` | public | internal (#176) |
| `HttpRevocationClient(HttpClient, TimeSpan)` | both arguments required | both optional, matching `HttpTimestampClient` (#177) |
| `PdfSignatureSettings.SubFilter` | any string accepted | only `ETSI.CAdES.detached` and `adbe.pkcs7.detached` (#176) |
| `SignaturePlaceholderOptions.SubFilter` | any string accepted | the same two values |

Each is explained under Added, Changed, or Fixed below.

#### Behaviour

- **A PAdES signature no longer carries a CMS `signing-time` signed attribute.** ETSI
  EN 319 142-1 admits only the signed attributes its table 1 lists, and `signing-time` is not
  among them — PAdES conveys the claimed time in the signature dictionary's `/M`, which this
  library already wrote from the same value. Emitting it anyway held every signature at
  PAdES-BES instead of PAdES-BASELINE-B. Code reading `signing-time` out of `SignerInfo` on a
  signature written with the default `/SubFilter ETSI.CAdES.detached` will no longer find it;
  `/M` still carries the value, and `adbe.pkcs7.detached` keeps the attribute, since it makes
  no ETSI claim. (#170)
- **A tagged document with no tagged content now emits `/StructTreeRoot`.** Setting
  `Tagged = true` and drawing nothing previously produced no structure tree at all, which
  failed PDF/A-2a and PDF/UA-1 validation. `Tagged` now means tagged. (#120)
- **A certificate with a non-minimally-encoded serial is rejected up front** on the
  in-process signing paths, with a message naming the offending bytes and the way forward,
  instead of an opaque `ArgumentException` raised from inside the BCL's CMS encoder. The
  exception type is unchanged, so a `catch (ArgumentException)` behaves as before. (#167)
- **`vellum-preflight --format json` reports check accounting differently.** `summary.total`
  used to be `failed + passed + notEvaluated`, adding a count of assertions to a count of
  checks; it is now the profile's catalog size. `summary.failedChecks`, `summary.inconclusive`,
  and the matching `failedChecks` and `inconclusive` arrays are new, and the text output gains
  an `INCONCLUSIVE` line. Exit codes and the conformance verdict are unchanged.
- **A `null` options argument now means "use the default"** rather than throwing, on
  `CcittImageLoader.Load` and the `HttpRevocationClient` constructor. With `= null` defaults
  there is no way to tell an omitted argument from an explicitly null one, so the old
  `ArgumentNullException` fired on exactly the call the default exists to serve. (#177)
- **External-signer CMS digest `AlgorithmIdentifier`s now match RFC 5754** — both
  `SignedData.digestAlgorithms` and `SignerInfo.digestAlgorithm` omit their parameters field
  instead of carrying a redundant DER NULL, per RFC 5754 §2 ("implementations MUST generate
  SHA2 AlgorithmIdentifiers with absent parameters"). `SignerInfo.signatureAlgorithm` was
  already correct and is unchanged. Neither change touches the signature value:
  AlgorithmIdentifiers sit outside the SignedAttrs digest. (#166)

### Added

- **Async I/O surface for `Save`, `Sign`, and `LoadTrueTypeFont`** — `PdfDocument.SaveAsync`,
  `Document.SaveAsync(Stream)` / `SaveAsync(string)`, `Document.LoadTrueTypeFontAsync`, and
  `SigningExtensions.SignAsync` (both overloads), each taking a `CancellationToken`. Existing
  sync methods are unchanged. `ITimestampClient` and `IRevocationClient` gain default-implemented
  `GetTimestampTokenAsync`/`GetRevocationDataAsync` members, so custom implementations keep
  compiling unchanged. (#54)
- **`IExternalSigner`** — a two-phase async external-signer API for a cloud KMS or remote HSM
  where the signing call itself is a network round-trip (Azure Key Vault, AWS KMS, GCP KMS). No
  BCL API supports this today, since `CmsSigner` only accepts a synchronous, in-process private
  key; VellumPdf computes the CMS signed-attributes digest itself, hands it to the caller's async
  signer, and assembles the resulting `SignerInfo` by hand. Set `PdfSignatureSettings.ExternalSigner`
  and sign with `SignAsync`; the synchronous `Sign` overloads throw, since there is no synchronous
  way to bridge a network call. `EcdsaSignatureConverter` is included for KMS providers, such as
  Azure Key Vault, that return a raw ECDSA signature rather than the DER encoding CMS requires. (#165)
- **`PdfSignatureSettings.ExternalPrivateKey`** — signs with a private key supplied separately
  from `Certificate`, for HSM/PKCS#11/cloud-KMS-backed certificates whose key isn't attached to
  the `X509Certificate2` (Azure Key Vault, AWS KMS, `Pkcs11Interop.X509Store`, and similar).
  Windows CNG-integrated smart cards and hardware tokens already work through the existing
  `Certificate`-only path and need no change. (#54)
- **The ESS `signing-certificate-v2` signed attribute** (RFC 5035) is now emitted on both
  signing paths, so a signature written with the default `/SubFilter ETSI.CAdES.detached`
  carries the attribute the ETSI profile expects rather than only claiming to. `hashAlgorithm`
  is omitted for SHA-256 (the DER `DEFAULT` rule) and written with absent parameters for
  SHA-384/512; `issuerSerial` is built from the same bytes as the `SignerInfo`, so the two
  cannot disagree. (#168)

  Together with the `signing-time` removal below, this is what makes the `/SubFilter` claim
  true rather than merely asserted. Measured with the EU DSS reference validator, against
  fixtures differing only in the code that signed them:

  | Signature | 1.11.0 | 2.0.0 |
  | --- | --- | --- |
  | B-B, `ETSI.CAdES.detached` | `PDF-NOT-ETSI` | **`PAdES-BASELINE-B`** |
  | B-T, with an RFC 3161 timestamp | `PAdES-BES` | **`PAdES-BASELINE-T`** |
  | `adbe.pkcs7.detached` | `PKCS7-B` | `PKCS7-B` (unchanged) |

  Either change alone reaches only `PAdES-BES`. (#168, #170)
- **A PDF/A-2a check for page content that no structure element describes** — reported at
  ISO 19005-2 clause 6.7.3.3, at Warning severity, since veraPDF's own PDF/A-2a profile
  implements no equivalent rule and the verdict must keep matching it. (#120)
- **`PdfAnnotationFlags`** — the ISO 32000-1 Table 165 annotation bitfield as an enum, so the
  §6.3.2 PDF/A requirement can be written as `PdfAnnotationFlags.Print` rather than `4`.
  Emitted bytes are unchanged, and a test pins that. (#176)
- **`SubFilterEtsiCAdESDetached` and `SubFilterAdbePkcs7Detached` constants** on both
  `PdfSignatureSettings` and `SignaturePlaceholderOptions`, so the two accepted values need not
  be hardcoded. (#176)

### Changed

- **`VellumPdf.Conformance` graduates from Preview to Stable.** `VellumPdf.Cli` was already
  Stable while the engine it wraps was Preview. veraPDF parity is about 99% across
  PDF/A-2b/2u/2a and PDF/UA-1, both paths of every rule are cross-validated against it in CI,
  and the remaining gaps are tracked as issues — better stated as known issues on a stable
  package than as a preview label on the whole engine. (#173)
- **The public API surface is now under the analyzer gate the README describes.** That README
  has claimed "the public API is locked (analyzer-enforced)" since 1.0, but
  `VellumPdf.Signing`'s `PublicAPI.Shipped.txt` was a zero-byte file and Kernel's had not been
  touched since 1.2.0, so 232 entries across five
  packages sat where the analyzer permits silent removal. They are recorded now, and every
  `PublicAPI.Unshipped.txt` is reset to its header, so a 2.x addition shows as a diff against
  an accurate baseline. `VellumPdf.Reader` is deliberately left Unshipped: it stays Preview
  through the v2.1 structural-reader work, and the convention is that a surface moves at
  graduation, not before. (#173)
- **The synchronous timestamp and revocation clients no longer block on an async call.**
  `HttpTimestampClient` and `HttpRevocationClient` already issued the request through
  `HttpClient.Send`; only the response body was read by blocking on `ReadAsByteArrayAsync`,
  which deadlocks on a synchronization context and starves the thread pool under load. That is
  `HttpContent.ReadAsStream` now, which is genuinely synchronous. No `GetAwaiter().GetResult()`
  remains anywhere in `src/`. The synchronous interface members stay: they are the required
  ones while the async counterparts are default-implemented, so removing them would break every
  existing implementation. (#177)
- **`System.Security.Cryptography.Pkcs` moves to 10.0.11**, matching the .NET 10 servicing band.

### Fixed

- **`/ByteRange` offsets are no longer truncated to `int`.** `PdfSignature.ByteRange` was
  `int[]` filled from a `long` through an unchecked cast, so an author-controlled offset past
  `int.MaxValue` wrapped silently — 4,294,967,296 became 0, which made `CheckByteRange` return
  early and skip the ISO 19005-2 §6.4.3-1 coverage check entirely. The same truncating parse
  existed in two independent places, and both are fixed. (#178)
- **A CRL that revokes the signing certificate is no longer treated as valid** when that
  certificate's serial is non-minimally encoded. The comparison held the certificate's raw
  serial bytes against the CRL's, which are always minimal because a real CA's CRL is DER, so
  it never matched and the revoking CRL was embedded in the `/DSS`. Both sides are normalized
  now. (#167)
- **A Warning no longer withdraws a passing claim** in the preflight report, and a failing rule
  now blames the check it names rather than every catalogued check sharing its clause number.
  Withdrawn checks used to appear in no section of the report at all.
- **`vellum-preflight` prints its findings when there are findings**, rather than only when the
  verdict is FAIL. `--fail-on warning` used to fail a run while listing nothing, and
  `--severity warning` listed nothing on a conformant document whose own header said a warning
  existed.
- **`/StructParents` keys no longer wrap into each other's key space** — the key and the
  `/Nums` entries are range-checked.
- **Long-term validation no longer reuses a live object number** when a document's `/Size` is
  smaller than the highest object number actually present.
- **An astral character is reported once, as itself**, in `TextEncodingWarning`. It used to be
  reported twice, as its two UTF-16 surrogate halves, with a code point in 0xD800–0xDFFF — a
  value no Unicode character has. An unpaired surrogate is reported as U+FFFD. Emitted bytes are
  deliberately unchanged: an astral character still writes two `?` bytes, because collapsing it
  to one would shift text a caller had already measured. (#177)
- **Decode-to-raster on a Group 3 1-D CCITT stream with byte-aligned rows is reachable** — the
  `ImageLoadOptions` overload could not carry the CCITT knobs at all, so that combination had no
  public expression. (#177)
- **Clearer `ExternalSignerCms` failure messages** — a `CheckSignature` failure now names
  RSASSA-PSS (unsupported — see `IExternalSigner`'s documentation) and a KMS key id pointing at
  the wrong key as likely causes, rather than pointing only at signature format. (#167)

## [1.11.0] - 2026-07-11

### Added

- **QR Kanji mode** (ISO/IEC 18004 §7.4.6) — `QrCode` now packs Shift-JIS X 0208 characters at a
  fixed 13 bits each instead of falling back to byte mode, shrinking the symbol for Japanese
  content. No API change: the segmenter chooses Kanji mode automatically wherever it beats the
  alternatives. The Unicode-to-Shift-JIS table is generated clean-room from the Unicode
  Consortium's SHIFTJIS.TXT mapping and filtered to code points that round-trip through a CP932
  decoder, so the encoder always agrees with what a real decoder reads back. (#155)
- **Compact (Truncated) PDF417** (ISO/IEC 15438) — a new `Pdf417Barcode.Compact` property drops
  the right row-indicator column and replaces the stop pattern with a single dark module,
  narrowing the symbol at the cost of the error-correction redundancy those dropped elements
  normally provide near the right edge. (#155)
- **QR Structured Append** (ISO/IEC 18004 §8) — `QrCode.StructuredAppend(...)` splits a message
  across up to 16 linked QR Code symbols, each stamped with the shared sequence/parity header a
  reading application needs to reassemble them. An explicit-parts overload takes a pre-split
  `IReadOnlyList<string>`; an auto-split overload takes a single string plus a symbol count. (#155)
- **Macro PDF417** (ISO/IEC 15438 Annex H) — `Pdf417Barcode.MacroSet(...)` splits a larger payload
  across linked PDF417 symbols, each carrying a Macro control block (file id and segment index,
  plus optional fields — file name, timestamp, sender, addressee, file size, checksum — via
  `MacroPdf417Options`) appended after its data codewords. (#155)
- **Code 128 FNC4 / extended Latin-1** (ISO/IEC 15417) — plain `Code128Barcode` now accepts the
  full Latin-1 range (code points 0-255) instead of throwing above 127. A lone extended character
  is reached with a single FNC4, and a run of two or more latches FNC4 with a doubled FNC4 until a
  second doubled FNC4 switches it back off. No API change: GS1-128 (`Gs1 = true`) still rejects
  any character above 127, since the GS1 General Specifications disallow FNC4 in a GS1-128
  symbol. (#155)
- All eight packages republish at **1.11.0** in lockstep, even though only `VellumPdf.Barcodes`
  changed — the repository versions every package together rather than independently.

## [1.10.0] - 2026-07-07

### Added

- **`VellumPdf.Barcodes` graduates to Stable.** Its public API surface moves from
  `PublicAPI.Unshipped.txt` to `PublicAPI.Shipped.txt` in full, and the package-family status
  table now lists it as Stable rather than Preview. Five new symbologies land alongside the
  graduation, each implemented clean-room from its governing ISO/IEC standard and, where the
  standard is patented, the original patent; a reference decoder (zxing-cpp) cross-checks every
  symbology's round-trip in CI, including the Aztec placement geometry (see
  [docs/barcodes-roadmap.md](docs/barcodes-roadmap.md) for the provenance record):
  - **Data Matrix and GS1 Data Matrix** (ISO/IEC 16022 ECC 200) — square and rectangular symbols
    with automatic size selection across five content-compaction modes. (#151)
  - **GS1-mode QR, including GS1 Digital Link** — `QrCode.Gs1` emits an FNC1-prefixed GS1 element
    string or a Digital Link URI inside a standard QR symbol. (#152)
  - **Aztec Code** (ISO/IEC 24778) — compact and full-range sizes with automatic size selection
    and a configurable error-correction percentage. (#153)
  - **Code 39, including Full ASCII** (ISO/IEC 16388) — the self-checking symbology long used in
    logistics and defense, with an optional check digit. (#154)
  - **UPC-E and GS1-128 parenthesized-AI human-readable text** — the zero-suppressed 6-digit form
    of UPC-A, and application-identifier-bracketed HRI for GS1-128. These are the two #155
    completeness-backlog items with the most real-world demand; QR Kanji mode, QR Structured
    Append, Compact/Macro PDF417, and Code 128 FNC4 remain deferred. (#155)
- All eight packages republish at **1.10.0** in lockstep, even though only `VellumPdf.Barcodes`
  changed — the repository versions every package together rather than independently.

## [1.9.0] - 2026-07-06

### Added

- **`VellumPdf.Barcodes` — QR, Micro QR, PDF417, Code 128/GS1-128, EAN-13/EAN-8/UPC-A with
  EAN-2/EAN-5 add-ons, and ITF-14.** A new optional package renders six barcode symbologies as
  vector rectangles, never a raster image, over two API tiers: a low-level `PdfCanvas.DrawBarcode`
  extension for precise placement, and a `Document.Add(Barcode)` flow element that handles sizing,
  pagination, alignment, and tagging automatically. QR Code chooses its version, data mask, and
  error-correction level automatically (all overridable) and supports an Auto/Latin-1/UTF-8/UTF-8+ECI
  charset policy for non-Latin-1 content; PDF417 compacts text, byte, and numeric content
  automatically. Every symbology is implemented clean-room, sourced solely from open specifications
  (ISO/IEC 18004, ISO/IEC 15438, ISO/IEC 15417, the GS1 General Specifications). Round-trip decoding
  is verified in CI for every symbology against zxing-cpp, which decodes each generated PDF after
  rasterising it with `pdftoppm`. See [docs/barcodes-guide.md](docs/barcodes-guide.md).
- **`Document.Add(IRenderer)`.** A new public overload on `VellumPdf.Layout.Document` accepts any
  `IRenderer`, opening the flow-layout pipeline to custom elements beyond the ones VellumPdf ships —
  `VellumPdf.Barcodes`' `BarcodeRenderer` is the first to use it.
- **`PdfCanvas.TextEncodingWarnings` and `Document.TextEncodingWarnings`.** `ShowText` now reports
  any character it could not represent in WinAnsiEncoding as a `TextEncodingWarning` (the character
  and its code point); `Document.TextEncodingWarnings` aggregates these across every page after
  `Save`. The character itself is still written as `?` in the PDF, matching the prior fallback; this
  just makes the substitution visible to callers instead of silent.

### Fixed

- **`ShowText` on Standard-14 fonts mangled `°`, `•`, `–`/`—`, and accented Latin-1 characters.**
  `PdfCanvas.ShowText` encoded strings with Latin-1, and the Standard-14 font dictionary declared no
  `/Encoding`, so viewers fell back to the font's built-in StandardEncoding. Under StandardEncoding,
  `°` (0xB0) is undefined and disappears, and bytes 0x80–0xFF map to different glyphs than WinAnsi:
  `é` rendered as `Ø`, for example. `•`, en dash, and em dash sit above U+00FF and collapsed to `?`
  under Latin-1 regardless of the font's encoding. `PdfFontResource.BuildDictionary` now declares
  `/Encoding /WinAnsiEncoding` for the 12 non-symbolic Standard-14 fonts (Symbol and ZapfDingbats
  keep their built-in symbolic encoding), `ShowText` encodes against WinAnsi instead of Latin-1, and
  `Standard14Metrics` fills in the advance widths for the 0x80–0x9F block so justified and aligned
  text using these characters measures correctly.
- **`Standard14Metrics` advance widths were built for the wrong encoding.** The six proportional
  Standard-14 tables (Helvetica, Helvetica-Bold, Times-Roman, Times-Bold, Times-Italic,
  Times-BoldItalic) carried Adobe StandardEncoding widths, not WinAnsiEncoding widths, so most of
  0xA0–0xFF and the ASCII `'`/`` ` `` codes measured the wrong glyph — for example Times-Roman `é`
  read as 278 (the width of `i`) instead of 444, and `Æ` read as 556 instead of 889. The
  Times-Bold, Times-Italic, and Times-BoldItalic arrays were also two elements short, so `þ` and
  `ÿ` fell off the end and measured 0 in those three faces. Justified and aligned text using
  accented Latin-1 characters, symbols, or `þ`/`ÿ` was positioned incorrectly as a result. The
  tables are now generated from the Adobe Core-14 AFM data mapped through WinAnsiEncoding, matching
  the `/Encoding /WinAnsiEncoding` fix above.
- **AcroForm text-field and push-button appearances now render WinAnsi correctly.**
  `AcroFormBuilder.EscapePdfString` threw for any field value or caption character above U+00FF,
  so a `•`, en dash, em dash, ellipsis, or curly quote in a text field value or push-button
  caption threw instead of rendering, even though the field's `/Helv` font dictionary already
  declares `/Encoding /WinAnsiEncoding` (the fix above) and can render it. `EscapePdfString` now
  maps that punctuation through `WinAnsiEncoding` instead of throwing, alongside the accented
  Latin-1 characters (`é`) it already handled; a character genuinely outside WinAnsi still
  throws, since rendering it needs an embedded font. ZapfDingbats checkbox (`(4)`) and
  radio-button (`(l)`) appearances are unaffected — they never call `EscapePdfString`.

## [1.8.2] - 2026-07-05

### Fixed

- **Standard-14 font dictionaries are now written as indirect objects.** Pages previously embedded
  each Standard-14 font dictionary directly in their `/Resources /Font` entry. That is legal
  under ISO 32000, but poppler-based tools (`pdffonts`, `pdftoppm`, Evince, Okular) track fonts by their
  indirect object reference and logged `Internal Error: xref num … not found` before falling back
  to cross-reference reconstruction on every such file. Font dictionaries are now allocated once
  per face as document-level indirect objects and shared by every page that uses them, which also
  removes the per-page duplication in multi-page documents.

### Changed

- Workflow actions updated to their current major versions: `actions/checkout` v7 and the GitHub
  Pages pair `actions/upload-pages-artifact` v5 / `actions/deploy-pages` v5 (bumped together).

## [1.8.1] - 2026-07-03

### Added

- **Linearization now handles outlines and AcroForm fields.** `Linearize` no longer rejects
  documents with a document outline (`AddOutlineEntry`) or interactive form fields (`AddTextField`,
  `AddCheckBox`, `AddRadioButtonGroup`). Outlines get a page-offset outline hint table
  (ISO 32000-2 §F.3.4) with the outline group written into the first page's section; form-field
  widgets and their appearance streams are placed with the document-level objects the way qpdf
  expects, so a page's recomputed object count and first-page end offset match the hint table.
  Output is verified against `qpdf --show-linearization` (no warnings) for text fields, check boxes,
  a radio group split across pages, an outline, and an outline-plus-form document. This resolves the
  v1.8.0 limitation tracked in #145 and #146.

## [1.8.0] - 2026-07-03

### Added

- **Linearization ("fast web view").** A new opt-in `PdfDocument.Linearize` property re-orders the
  output so a viewer can render the first page before the whole file downloads: the linearization
  parameter dictionary, a first-page cross-reference section, a primary hint stream (page-offset and
  shared-object hint tables), the first page's objects, then the remaining objects grouped per page,
  and the main cross-reference section. It defaults off, so existing byte output is unchanged. Output
  is verified against `qpdf --check` and `qpdf --show-linearization` (no warnings) for text, images,
  embedded fonts, cross-page links, and tagged PDFs, and round-trips through `VellumPdf.Reader`.
  Linearization uses the classic cross-reference table only; it cannot be combined with
  `UseObjectStreams` or `Encrypt()`, and the signing path ignores it. Documents with outlines or
  AcroForm fields are rejected for now (their hint tables need extra work — tracked in #145 and #146).

## [1.7.8] - 2026-07-02

### Added

- **`vellum-preflight` — a native command-line PDF/A and PDF/UA validator.** A new `VellumPdf.Cli`
  validates a PDF against PDF/A-2b/2u/2a and PDF/UA-1 with no JVM or Docker, over the in-process
  `VellumPdf.Conformance` engine. It ships two ways: a cross-platform .NET tool
  (`dotnet tool install -g VellumPdf.Cli`) and self-contained native binaries on the GitHub Release
  (Windows x64/Arm64, macOS Arm64, Linux x64). `vellum-preflight invoice.pdf` checks the file against
  the conformance level its XMP claims and reports, for every file, what failed (rule id, ISO clause,
  reason, and offending object), what passed, and what was not fully evaluated — so a clean result is
  never mistaken for an absolute guarantee. Text, JSON, and SARIF 2.1.0 output; file, glob, directory
  (`--recurse`), and stdin inputs; `--coverage` prints the exact implemented/partial/deferred check
  tally; exit codes are CI-friendly (`0` conformant, `1` non-conformant, `2` usage or I/O error). The
  tool is Native-AOT clean, guarded on every build by the AOT smoke test.

## [1.7.7] - 2026-07-02

### Added

- **`VellumPdf.Conformance` — near-complete PDF/A-2 and PDF/UA-1 coverage (~99%).**
  Build-verified veraPDF parity rises to about **99%** for PDF/A-2b/2u/2a and PDF/UA-1 (from ~92%
  and ~90%). Every rule is authored clean-room from the ISO text and cross-validated against veraPDF
  1.30.2. Only five checks are not fully covered, each tracked in a follow-up issue: three are
  partial — their common Identity/embedded-CMap paths are implemented and verified, but the
  predefined-CJK-CMap sub-condition can't be cross-validated clean-room without a conformant CJK font
  asset (6.1.13-10, 6.2.11.3.1-1, 7.21.3.1-1); two need a subsystem outside this release (6.8-5 a
  PDF/A-1 profile, 7.16-1 reader decryption). Nothing is left silently missing — the coverage catalog
  pins the exact partial/out-of-scope set and asserts no check is merely deferred.
  - **Fonts.** Glyph presence and advance width are now checked across every embedded font path —
    CIDFontType2 with a stream `/CIDToGIDMap`, `Type0` with an embedded non-Identity CMap, simple
    non-symbolic TrueType, CIDFontType0/CFF (a Type2 charstring width interpreter with Private-DICT
    widths and FDSelect/FDArray), and simple Type1 (charstring `hsbw`/`sbw`). Widths are FontMatrix-
    scaled to text space; an unresolvable width is skipped rather than misreported.
  - **Colour.** Device colour reached through an image `/ColorSpace`, a pattern space, or a colour
    space's `/Alternate` now requires an output intent (§6.2.4.3); Separation consistency walks image
    and alternate spaces (§6.2.4.4-2); inherited `/Pattern` and `/Properties` resource names are
    detected (§6.2.2-2).
  - **Metadata, structure, signatures.** Every metadata stream is validated, not just the catalog
    (§6.6.2.1-4); extension-schema `valueType` names must be defined (§6.6.2.3.3-8/-17); the output-
    intent `DestOutputProfile` ICC device class is checked (§6.2.3-1); structure-element type names
    are validated at arbitrary depth (§6.1.8-1) and must be defined types (§6.7.2.2-1); the `endobj`
    end-of-line and signature `ByteRange` under-coverage (against incremental-update revisions) are
    checked (§6.1.9-1, §6.4.3-1).
  - **PDF/UA-1.** The pdfuaid identification properties must use the `pdfuaid` prefix (§5-3/-4/-5);
    media-clip data dictionaries require `/CT` and `/Alt` (§7.18.6.2); form fields require `/TU` or a
    widget `/Alt` (§7.18.1-3); role-less `Form` structure elements must hold a single object reference
    (§7.18.4-2).
  - `VellumPdf.Reader` now surfaces object end-offsets and incremental-update revision boundaries
    (internal), which the layout/signature checks above build on.
- **Aligned text on the canvas.** `PdfCanvas.ShowTextAligned(text, x, y, align)` draws a Latin-1
  string so that `x` is the alignment edge — left edge, midpoint, or right edge for the
  `TextAlignment` value. The width is measured from the Standard-14 font set with `SetFont`, using
  the same metrics the layout engine renders with, so a right-aligned line ends exactly at `x`.
  For embedded fonts, `ShowGlyphsAligned(glyphIds, measuredWidth, x, y, align)` takes a width from
  `EmbeddedFontHandle.MeasureString` and positions the glyph run the same way. Both must be called
  between `BeginText` and `EndText`; `ShowTextAligned` throws if no measurable font is set.

## [1.7.6] - 2026-06-28

### Added

- **Arc drawing primitive.** `PdfCanvas.AppendArc(cx, cy, radius, startAngle, endAngle)` appends a
  circular arc to the current path, approximated by cubic Bézier segments (one per 90° or less).
  Angles are in radians, counter-clockwise from the +X axis in PDF space; a sweep where the end
  angle is below the start runs clockwise. It is append-only and emits no `m`, so the caller
  positions the current point at the arc start.
- **`PieChart` layout element.** Draws a pie chart as a set of filled wedges. Each `PieSlice`
  carries a value, a fill colour, and an optional label. The chart exposes a configurable start
  angle and sweep direction (clockwise by default), diameter, margins, horizontal alignment, and
  an optional per-wedge separator stroke. A lone slice is drawn as a full circle rather than a
  360° wedge, so it has no radial seam. In a tagged document the chart is written as a `/Figure`
  with alternate text, composed from the slice labels or set explicitly via `AltText`; set
  `Decorative` to mark it as an artifact instead when the data is already in accessible text
  nearby. Add it with `Document.Add(PieChart)`.

## [1.7.5] - 2026-06-23

### Added

- **`VellumPdf.Conformance` — PDF/A-2 coverage deepened across non-page content streams and XMP.**
  Build-verified veraPDF parity rises to **~92% for PDF/A-2b/2u/2a** (up from ~90%); PDF/UA-1 stays
  at **~90%**. Every rule is authored clean-room from the ISO text and cross-validated against
  veraPDF 1.30.2 in CI; adversarial false-positive sweeps across the new and changed rules found no
  over-rejections.
  - **A reusable reachable-content-stream collector** walks the non-page content streams reachable
    from each page — drawn Form XObjects (recursively, cycle-guarded), the glyph procedures of every
    Type 3 font selected by a `Tf` operator, and annotation `/AP /N` appearance streams (including
    keyed appearance sub-dictionaries). Its reachability policy is pinned empirically to veraPDF.
  - **Now applied to non-page streams** (previously page-content only): the ISO 32000-1 operator
    allowlist (§6.2.2-1) and inline-image filter check (§6.1.10-1) — both now **fully implemented**;
    plus the overprint/OPM check (§6.2.4.2-2), Separation-consistency check (§6.2.4.4-2), and the
    inherited-resource check (§6.2.2-2).
  - **PDF/A-2a logical structure:** the document structure tree presence check (§6.7.3.3-1) is now
    implemented.
  - **XMP extension schema (§6.6.2.3.3):** the PDF/A extension-schema containers are now validated
    for RDF container type and namespace prefix — `pdfaExtension:schemas` must be an `rdf:Bag`
    (§6.6.2.3.3-1), and the `property`, `valueType`, and `field` containers must be `rdf:Seq`
    (§6.6.2.3.3-5/-6/-15), honoring the XMP default-namespace (null-prefix) form.

### Fixed

- **`VellumPdf.Conformance` — two false positives eliminated** (a conformance rule must never reject
  a file veraPDF accepts):
  - **§6.2.4.3 (device colour spaces).** The check rejected any device colour used without a PDF/A
    output intent, ignoring `/Default*` colour spaces entirely — so a file using DeviceRGB with a
    `/DefaultRGB` colour space (and no output intent) was wrongly rejected. It now follows veraPDF's
    per-type semantics: DeviceRGB is satisfied by `/DefaultRGB` or an RGB output-intent profile,
    DeviceCMYK by `/DefaultCMYK` or a CMYK profile, and DeviceGray by `/DefaultGray` or any output
    intent.
  - **§6.2.2-2 (inherited resources).** A page lacking its own `/Resources` was flagged for *every*
    resource name it used, even names that are undefined in the inheritance chain (which veraPDF
    accepts). It now flags only names that are actually defined in the inherited resource scope.

## [1.7.4] - 2026-06-23

### Added

- **`VellumPdf.Conformance` — PDF/UA-1 and PDF/A-2a conformance deepened.** Build-verified veraPDF
  parity rises to **~90% for PDF/UA-1** (95 of 106 checks implemented, 1 partial — up from ~71%) and
  **~90% for PDF/A-2a** (up from ~87%). Every rule is authored clean-room from the ISO text and
  cross-validated against veraPDF 1.30.2 in CI; two adversarial false-positive sweeps (content-stream
  /marked-content rules and the new font rules, plus an earlier structure-rule sweep) found no
  over-rejections.
  - **A marked-content interpreter** over page content streams: BMC/BDC/EMC nesting, marked-content
    tags and properties, MCID resolution for both the inline (`/Tag << /MCID n >>`) and
    named-reference (`/Tag /Name` via `/Resources /Properties`) forms, artifact ancestry, and a
    content-item model per real-content operator. It underpins the §7.1 and §7.2 marked-content rules.
  - **Logical structure (PDF/UA-1):** table grid — cell intersection and row/column spans
    (§7.2-15/-41/-42/-43); heading nesting level (§7.4.2-1); table cell connected-header (§7.5-1/-2);
    non-standard structure types must role-map to a standard type (§7.1-5).
  - **Marked content (PDF/UA-1):** real content must be tagged or marked as Artifact, and the
    artifact/tagged-content nesting rules (§7.1-1/-2/-3); marked-content and outline natural-language
    determination (§7.2-2/-30/-31/-32/-33/-34), resolving language through the structure tree.
  - **Fonts (PDF/UA-1):** TrueType cmap and encoding requirements (§7.21.6-1/-2/-4), backed by an
    embedded copy of the Adobe Glyph List (BSD-3-Clause, attributed in `NOTICE`); glyph-width
    consistency between the font dictionary and the embedded program for Identity-H CIDFontType2
    fonts (§7.21.5-1).
  - **PDF/A-2a logical structure (§6.7):** non-standard structure-type role-mapping, RoleMap
    acyclicity, and standard-type remap rules (§6.7.3.4-1/-2/-3); `/Lang` BCP-47 syntax (§6.7.4-1).
  - Each rule documents its deferred edges; the remaining PDF/UA-1 checks are deferred with concrete
    reasons (each would either over-reject conformant files or needs a subsystem the library does not
    yet have).

## [1.7.3] - 2026-06-22

### Added

- **`VellumPdf.Conformance` — PDF/UA-1 (ISO 14289-1) accessibility conformance.** Build-verified
  veraPDF parity for PDF/UA-1 rises from **~7.5% to ~71%** (75 of 106 checks implemented, 1 partial).
  Every rule is authored clean-room from the ISO text, cross-validated against veraPDF 1.30.2 in CI,
  and a 37-fixture adversarial sweep across crop-box geometry, structure-parent resolution,
  multi-hop role-mapping, font usage-scoping, and indirect references found no over-rejections.
  - **A reusable tagged-structure walker** (`/StructTreeRoot` → `/K` → `StructElem`, with role-map
    resolution to ISO 32000-1 Table 333 standard types, a `/ParentTree` reverse index for
    annotation↔structure binding, and cycle/depth guards) underpins the structure rules.
  - **Document & metadata:** file header (§6.1-1), `/Suspects` (§7.1-4), `/Lang` BCP-47 syntax
    (§7.2-29), `/RoleMap` acyclic / no-standard-remap and `/P` presence (§7.1-6/-7/-12).
  - **Logical structure:** table / list / table-of-contents containment, count and caption-position
    (§7.2-3…40); Figure & Formula alternate text (§7.3-1, §7.7-1); Note IDs (§7.9-1/-2); heading
    H/Hn consistency (§7.4.4-1/-2/-3); natural-language determination (§7.2-21…25).
  - **Annotations:** alternate descriptions and structure nesting for general, Link, Widget, and
    PrinterMark annotations (§7.18.1-1/-2, §7.18.4-1, §7.18.5-1/-2, §7.18.8-1), TrapNet (§7.18.2);
    plus optional-content configurations (§7.10), embedded-file names (§7.11), dynamic XFA
    (§7.15), and reference XObjects (§7.20).
  - **Fonts:** a content-stream glyph-extraction pass (per-glyph text rendering mode via a q/Q
    graphics-state stack and shown character codes) drives `.notdef`-reference, glyph-presence,
    and embedding checks (§7.21.4.1-1/-2, §7.21.8-1); plus CIDToGIDMap, CMap, CharSet/CIDSet,
    CIDSystemInfo, symbolic-TrueType, and used-glyph ToUnicode checks (§7.21.3.x / 4.2.x / 6-3 / 7-2).

## [1.7.2] - 2026-06-22

### Added

- **`VellumPdf.Conformance` — digital signatures, JPEG2000, and colour/metadata checks.** Sixteen
  further PDF/A-2b/2u/2a preflight checks, taking build-verified parity to PDF/A-2b **90.3%**, 2u
  **90.4%**, 2a **87.3%** (from ~80%). All are cross-validated against veraPDF 1.30.2, and a
  whole-batch adversarial sweep against real fixtures (a genuine JPEG2000 image, B-B/B-LT/B-LTA
  signed PDFs, conformant writer output) found no over-rejections.
  - **Digital signatures** via a hand-rolled, zero-dependency CMS/ASN.1 reader (no
    `System.Security.Cryptography.Pkcs`): the signature must include an X.509 certificate
    (§6.4.3-2) and exactly one signer (§6.4.3-3); when `/Perms /DocMDP` is present the signature
    reference dictionary must not carry `DigestLocation`/`DigestMethod`/`DigestValue` (§6.1.12-2);
    and the `/ByteRange` coverage check (§6.4.3-1).
  - **JPEG2000** (`JPXDecode`): colour-channel count, colour-space-specification APPROX field,
    `colr` METH value, no CIEJab enumerated colour space, and bit-depth constraints (§6.2.8.3-1…5).
  - **Colour:** ICCBased profile device-class/colour-space/version validity (§6.2.4.2-1); overprint
    mode must be 0 when an ICCBased-CMYK space is used with overprinting, via a content-stream
    graphics-state interpreter (§6.2.4.2-2); same-named Separation colourants must share
    tintTransform and alternateSpace (§6.2.4.4-2).
  - **Fonts / metadata / structure:** embedded-CMap WMode consistency and `usecmap`
    predefined-only (§6.2.11.3.3-2/-3); font/colourant/structure-type names must be valid UTF-8
    (§6.1.8-1); XMP extension-schema property value-type match (§6.6.2.3.1-2).

### Fixed

- **`VellumPdf.Conformance` — two false positives on signed PDFs.** An invisible signature widget
  (a `/Widget` with a degenerate, zero-area `/Rect` and no `/AP`) is no longer flagged for lacking a
  normal appearance (§6.3); and a signature dictionary's `/Contents` (the CMS placeholder, which can
  exceed 32767 bytes) is no longer flagged by the string-length limit (§6.1.13). Both match veraPDF.

## [1.7.1] - 2026-06-21

### Added

- **`VellumPdf.Conformance` content-stream rules.** Four PDF/A-2b/2u/2a preflight checks driven by
  an in-process content-stream scan: content-stream operators must be defined in ISO 32000-1, even
  inside `BX`/`EX` (§6.2.2-1); a page that references named resources must have an explicitly
  associated `/Resources` dictionary rather than relying on an inherited one (§6.2.2-2); an inline
  image's filter must be one of the ISO 32000-1 Table 6 filters permitted for inline images, not
  LZW, Crypt, or JPXDecode (§6.1.10-1); and a composite (Type 0) font with an embedded CMap must not
  produce a CID greater than 65,535 (§6.1.13-10). Each is scoped to page content streams (form
  XObject, Type 3 glyph, and annotation appearance streams are deferred) and cross-validated against
  veraPDF 1.30.2. Parity coverage rises to PDF/A-2b 80.9%, 2u 81.2%, 2a 78.4%.

## [1.7.0] - 2026-06-21

### Added

- **`VellumPdf.Conformance` package.** In-process PDF/A and PDF/UA preflight validation, so callers
  can check conformance without the external veraPDF Docker image. `PdfPreflight.Validate` opens a
  PDF through `VellumPdf.Reader` and runs a registry of clean-room conformance rules authored from
  the ISO specifications, returning a `PreflightResult` of machine-readable assertions (rule id, ISO
  clause, severity, object reference). Rules are registered explicitly — no reflection — so the
  package is AOT- and trim-ready. Each rule documents its deferred edges (e.g. resources nested in
  form XObjects, the ParentTree↔MCID bijection). Coverage:
  - **PDF/A-2b (ISO 19005-2)** — file structure: header and binary marker (§6.1.2), trailer `/ID`
    (§6.1.3), no external streams (§6.1.7.1); graphics: output intents and device colour
    (§6.2.3/§6.2.4.3), graphics-state `/TR`,`/TR2`,`/HTP` (§6.2.5), rendering intents (§6.2.6),
    forbidden image and form-XObject keys including PostScript and reference XObjects
    (§6.2.8/§6.2.9), blend modes (§6.2.10); fonts: embedding (§6.2.11.4.1), subtype and Widths
    consistency (§6.2.11.2), CIDToGIDMap (§6.2.11.3.2), TrueType encoding (§6.2.11.6), and — via an
    in-process sfnt font-program parser — glyph presence (§6.2.11.4.1), glyph-width consistency
    (§6.2.11.5), and `.notdef` references (§6.2.11.8); annotations: flags, appearance, forbidden
    subtypes (§6.3); interactive forms: widget/field actions, `NeedAppearances`, `NeedsRendering`,
    XFA (§6.4); actions: forbidden and named actions, catalog/page additional-actions (§6.5); and —
    via an in-process XMP packet parser — metadata: serialisation (§6.6.2.1), property provenance
    and extension-schema structure (§6.6.2.3), and the PDF/A identification schema (§6.6.4).
  - **PDF/A-2u / PDF/A-2a** — character-to-Unicode (§6.2.11.7) and tagged logical structure (§6.8).
  - **PDF/UA-1 (ISO 14289-1)** — identification, tagging, natural language, document title, and tab
    order.

  Every rule's positive and negative paths are cross-validated against veraPDF 1.30.2 in CI through
  a corpus of writer-produced fixtures. (#50)
- **`VellumPdf.Reader` cross-reference and object streams.** The reader now parses cross-reference
  streams (§7.5.8), hybrid-reference files, and object streams (§7.5.7), resolving objects packed in
  object streams. It decodes the FlateDecode / LZWDecode / ASCIIHexDecode / ASCII85Decode /
  RunLengthDecode filter chain with PNG and TIFF predictors, with decompression-size guards. (#107)

## [1.6.0] - 2026-06-17

### Added

- **PAdES long-term validation (B-LT and B-LTA).** `PdfSignatureSettings.Level` selects the
  signature level: `B_B` (baseline), `B_T` (signature timestamp), `B_LT` (embedded revocation
  evidence), and `B_LTA` (archive timestamp). At `B_LT` and above, signing gathers the signer
  and timestamp-authority certificate chains, fetches OCSP/CRL revocation data through
  `PdfSignatureSettings.RevocationClient`, and writes a `/DSS` (Document Security Store) with
  per-signature `/VRI` as an incremental revision. `B_LTA` adds a `/DocTimeStamp`
  (`/SubFilter /ETSI.RFC3161`) over that revision, then a final cumulative DSS so the archive
  timestamp's own certificate chain and revocation are embedded too. The original signature is
  left byte-for-byte intact, so it stays valid. (#49)
- **`IRevocationClient` and `HttpRevocationClient`.** A pluggable revocation surface mirroring
  the timestamp client. The default HTTP client reads the OCSP responder (AIA) and CRL
  distribution points from a certificate and fetches the evidence over HTTP. Before embedding,
  it validates a CRL (correct issuer, and the certificate not listed as revoked) and requires a
  successful OCSP response status. The abstraction keeps the core offline and the tests
  deterministic.
- **`VellumPdf.Reader` package.** Opens an existing signed PDF (classic cross-reference tables,
  unencrypted) and exposes its catalog and signatures. It is the foundation the LTV path builds
  on, and the first slice of a general reader (see the roadmap). Cross-reference streams, object
  streams, and encryption are not supported yet and raise a clear error.

### Fixed

- **Signed PDF/UA-1 tab order.** A page that carries an annotation now declares `/Tabs /S` under
  PDF/UA-1 (ISO 14289-1 §7.18.3). Signing adds a signature (and, at B-LTA, a document-timestamp)
  widget annotation, so without this a signed PDF/UA-1 document was rejected by veraPDF. Signed
  B-LTA output now validates as PDF/A-2b, PDF/A-2u, PDF/A-2a, and PDF/UA-1.

## [1.5.6] - 2026-06-16

### Fixed

- **Structure tree allocation guard.** A hand-built tagged structure tree whose
  `PdfStructElem.Mcid` is set to a very large value (or `int.MaxValue`) now raises a clear
  exception instead of overflowing or attempting a multi-gigabyte ParentTree allocation. The
  per-page ParentTree array is indexed by MCID; documents tagged through the canvas are
  unaffected (their MCIDs are dense and sequential).

## [1.5.5] - 2026-06-16

Closes the residual hardening items from the 2026-06-12 full-library review (#83, #84).

### Added

- **Signature widget page.** `PdfSignatureSettings.SignaturePage` (0-based, default 0) chooses
  which page carries the invisible signature widget; an out-of-range index is rejected.

### Fixed

- **Tagged-PDF MCID range.** The per-page structure ParentTree is sized by the highest MCID on
  the page rather than the leaf-element count, so non-contiguous MCIDs (for example when the MCID
  counter is shared with container elements) produce a valid sparse array instead of aborting the
  save. The marked-content-to-structure mapping is unchanged.
- **Form field text encoding.** AcroForm field names, values, and choice options are written as
  proper PDF text strings — Latin-1 when representable, otherwise UTF-16BE with a byte-order mark —
  instead of silently replacing non-Latin-1 characters with `?`. Field text that the Standard-14
  appearance font cannot render now raises a clear error rather than writing `?` into the appearance.
- **Word wrap.** Wrapping handles `\r\n` and lone `\r` as line breaks and splits on Unicode
  whitespace, so Windows line endings no longer leave a stray carriage-return glyph and tabs and
  runs of spaces wrap correctly.
- **Nested list markers.** A nested ordered list uses its configured numbering scheme
  (alphabetic, roman, decimal) instead of always falling back to decimal.
- **Justified text.** Word-gap counting uses one tokenization for both measurement and drawing,
  so justified spacing is consistent between embedded and Standard-14 fonts.

## [1.5.4] - 2026-06-13

### Fixed

- **JPEG 2000 in PDF/A.** A JPEG 2000 image in a PDF/A-2 document now carries the JP2 box
  structure (`ihdr`/`colr`) that veraPDF reads for clause 6.2.8.3, rather than only the bare
  codestream — which reported 0 colour channels and 0 bit depth and failed validation. The
  codestream is preserved byte-for-byte: for a JP2 source only ancillary metadata boxes are
  dropped, so the embedded image never grows and usually shrinks; a raw `.j2k` codestream is
  wrapped in a minimal JP2. For a `/JPXDecode` image, `/BitsPerComponent` is emitted only when
  its value is one PDF/A permits (1, 2, 4, 8, 16) — the codestream still defines the bit depth.

### Changed

- **JBIG2 embedding.** A JBIG2 image no longer writes an empty `/DecodeParms` dictionary when it
  has no global segments, and the end-of-page segment is dropped from the embedded stream
  (alongside the end-of-file segment) to match the PDF embedded organisation. The end-of-stripe
  segment is retained because it carries image data for striped pages.

## [1.5.3] - 2026-06-13

### Fixed

- **Signature byte-range coverage.** A signed PDF no longer writes a comment between the
  `/Contents` key and its hex-string value, so the value is a direct hex string as signature
  validators expect. veraPDF 1.30+ rejected the previous output on clause 6.4.3-1
  (`doesByteRangeCoverEntireDocument`) even though the byte range and the CMS signature were
  correct. The internal placeholder is now located by anchoring on the `/ByteRange` placeholder,
  which keeps the patch resistant to crafted `Reason`/`Location` metadata.

## [1.5.2] - 2026-06-12

### Fixed

- **Link URIs with non-BMP characters.** A hyperlink URL containing a character above the Basic
  Multilingual Plane (for example an emoji) is now percent-encoded as its full UTF-8 byte sequence
  rather than two `U+FFFD` replacement characters. URLs without such characters are unaffected.

## [1.5.1] - 2026-06-12

A hardening release from a full-library review: bug fixes, malformed-input robustness, and a
few small additions. No public API was removed.

### Added

- **PNG transparency.** The `tRNS` chunk is now applied — palette images gain an alpha `/SMask`
  and greyscale/truecolour images gain a colour-key `/Mask` — instead of the transparency being
  dropped.
- **Outline open/closed state.** `PdfOutlineEntry.IsExpanded` (default `true`) controls whether a
  bookmark renders expanded or collapsed and is reflected in the ISO 32000 signed `/Count`.

### Fixed

- **Layout pagination.** A list item taller than a page no longer loops or duplicates content — it
  resumes on the next page via the content overflow, and the item marker is drawn once. Table cells
  whose text wraps are drawn wrapped instead of overlapping the next row; automatic column widths
  use the cell's own font, including embedded fonts; row spans are no longer split across a page
  break; and the total-page count behind the `{pages}` footer token matches the rendered output.
  Paragraph wrapping honours embedded newlines.
- **Document integrity.** Writing the same `PdfDocument` twice, or writing a document with no
  pages, now throws instead of producing a duplicated or invalid file. Signing a document that also
  has form fields keeps those fields, including fields on pages other than the first.
- **Fonts.** A malformed `hmtx` or `name` table now fails with `InvalidDataException` rather than an
  unexpected exception, and a CID-keyed CFF that falls back to whole-font embedding no longer
  advertises a subset tag.

### Security

- **Malformed-input robustness.** The CCITT, GIF, and TIFF decoders and the font tables reject
  corrupt, truncated, or out-of-range input with `InvalidDataException` instead of over-reading,
  looping, or crashing with an out-of-range exception; the opt-in CCITT raster path now advances
  correctly. Cross-reference byte offsets are bounded, and an offset too large for the format is
  rejected rather than silently truncated.
- **Output escaping.** Caller-supplied resource and marked-content names are escaped so they cannot
  inject content-stream operators; XML-illegal control characters are stripped from XMP metadata;
  non-ASCII link URIs are percent-encoded; and duplicate form-field names and the reserved radio
  `Off` export value are rejected.
- **Signing.** The signature `/Contents` placeholder is located by a unique sentinel and fails
  closed on an ambiguous match, so signature metadata can no longer derail the patch; the `/M` date
  and the CMS signing-time now share a single value. An encryption decrypt round-trip is now
  exercised on CI.

## [1.5.0] - 2026-06-12

### Added

- **PAdES B-T signature timestamps.** A signature can now carry an RFC-3161 timestamp over the
  signature value, embedded as a CMS signature-timestamp unsigned attribute, to reach PAdES B-T.
  Set `PdfSignatureSettings.TimestampClient` to an `ITimestampClient`; the supplied
  `HttpTimestampClient` requests a token from any RFC-3161 Time Stamping Authority over HTTP, or a
  caller can plug in their own client. When no timestamp client is set the signature is unchanged
  (PAdES B-B). The reserved `/Contents` space is enlarged automatically for a timestamped
  signature left at the default size.

## [1.4.0] - 2026-06-11

### Added

- **JBIG2 images.** `Jbig2ImageLoader` reads JBIG2 bilevel images and embeds them as 1-bit `/JBIG2Decode`. A standalone JBIG2 file is parsed and split into its page segments and a `/JBIG2Globals` side-stream (symbol and pattern dictionaries and tables), as the PDF embedded organisation requires; a file with no global segments stays self-contained.
- **JPEG 2000 images.** `JpxImageLoader` reads JP2 box files and raw codestreams (`.j2k`/`.j2c`), takes width, height, component count, and bit depth from the `ihdr`/`SIZ` header and colour space from the `colr` box, and embeds the codestream as `/JPXDecode`.
- **CCITT Group 3 TIFF.** The TIFF loader now reads Compression 2 (Modified Huffman) and 3 (Group 3 / T.4) in addition to Group 4, mapping the `T4Options` tag to the `/CCITTFaxDecode` `/DecodeParms` (`K`, `EncodedByteAlign`, `EndOfLine`). `CcittImageLoader.Load` gained an `endOfLine` parameter for the Group 3 end-of-line convention.
- **Opt-in raster decode.** A new `ImageLoadOptions.DecodeMode` (`Passthrough` by default, or `DecodeToRaster`) decodes a codestream to pixels and re-encodes it losslessly with FlateDecode for viewers without the native codec. Raster decode covers CCITT Group 3 one-dimensional data and JBIG2 MMR generic regions; the other variants (CCITT two-dimensional and Group 4, JBIG2 arithmetic, symbol, text, and halftone segments, and all JPEG 2000) report `NotSupportedException` when raster decode is requested and continue to pass through unchanged. Passthrough stays the default and is always lossless.

### Security

- **Image-codec hardening.** The JBIG2 segment parser, the JPEG 2000 box and marker walker, and the CCITT decoder bound every offset and length against the input, cap segment counts and decoded-output size, and reject truncated, malformed, or oversized data with `InvalidDataException`/`NotSupportedException` rather than over-reading, looping, or exhausting memory. Valid images are unaffected.

## [1.3.0] - 2026-06-11

### Added

- **Interlaced (Adam7) PNG.** Interlaced PNGs now load; the loader de-interlaces the seven Adam7 passes instead of rejecting the file.
- **16-bit image fidelity.** 16-bit-per-channel PNG and TIFF images keep their full bit depth by default (`BitsPerComponent 16`) rather than being reduced to 8 bits. Pass `new ImageLoadOptions { BitDepth = ImageBitDepth.ReduceToEight }` to the new `PngImageLoader.Load` / `TiffImageLoader.Load` overloads to opt into 8-bit downsampling for smaller output. Images that must be transcoded are always re-encoded losslessly with FlateDecode; JPEG and CCITT data is embedded verbatim with no re-encoding.
- **More TIFF compressions.** The TIFF loader now reads LZW (including the horizontal-differencing predictor), new-style JPEG (single strip, any photometric including YCbCr, embedded as DCTDecode), Group-4 fax (embedded as CCITTFaxDecode), and planar (`PlanarConfiguration 2`) images, in addition to the existing uncompressed and PackBits. `FillOrder 2` data is normalised to MSB-first.
- **CCITT Group 3/4 passthrough.** `CcittImageLoader` wraps raw CCITT-compressed bytes as a 1-bit `/CCITTFaxDecode` image with the matching `/DecodeParms` (K, Columns, Rows, BlackIs1) without decoding; the viewer decodes at render time. Single-strip Group-4 TIFFs are routed through it, with polarity taken from the TIFF photometric. The new image paths are checked on CI with veraPDF under PDF/A-2b.

### Security

- **Image-codec hardening.** The TIFF-LZW decoder and the interlaced-PNG and TIFF strip readers bound their reads and reject corrupt, truncated, or oversized input — invalid LZW codes, output-length mismatches, decompression bombs, out-of-range strip offsets, and hostile dimensions — with `InvalidDataException`/`NotSupportedException` rather than over-reading, looping, or exhausting memory. Valid images are unaffected.

## [1.2.0] - 2026-06-11

### Added

- **OpenType-CFF font subsetting.** CFF (`.otf`) fonts are now subsetted rather than embedded whole. Used charstrings are kept verbatim; unused glyphs and unreachable global and local subroutines are dropped, which cuts a typical small-glyph subset by roughly 70%. CID-keyed or unparseable CFF falls back to whole-font embedding.
- **DeviceCMYK and ICC-based colour.** `PdfDocument.SetPdfAOutputIntent` and `UseCmykOutputIntent` set the PDF/A output intent (the default stays sRGB). `RegisterIccBasedColorSpace` registers an ICCBased colour space, painted with the new `PdfCanvas.SetFillColorSpace`/`SetStrokeColorSpace` and `SetFillColor`/`SetStrokeColor` operators. `IccProfiles.Srgb` and `IccProfiles.GenericCmyk` supply built-in profiles for callers without their own. DeviceCMYK content validates as PDF/A once a CMYK output intent is set; both paths are checked on CI with veraPDF.
- **`ColorCmyk`** colour type in the layout API, with `FromRgb` and `ToRgbApproximate` conversions.
- **cmap subtable formats 0 and 6.** Fonts whose character map uses these formats, in addition to format 4, now embed and extract text correctly.

### Security

- **Font-parser hardening.** The CFF subsetter and cmap parser bound operand-stack depth and subroutine nesting, use overflow-safe offset checks, and reject negative or zero INDEX offsets and out-of-range cmap ranges. A malformed font falls back to whole-font embedding or fails with a clear error instead of throwing an unhandled exception or exhausting the stack. Valid fonts are unaffected.

## [1.1.0] - 2026-06-10

### Added

- **PDF/A-2a (level A) conformance**, validated on every CI run with strict veraPDF.
- **PDF/UA-1 (ISO 14289-1) conformance** via `PdfConformance.PdfUA1`, validated on CI with strict veraPDF — emits the `pdfuaid` XMP schema, `/ViewerPreferences << /DisplayDocTitle true >>`, and marks decorative content (table borders/fills, separators, running header/footer bands) as `/Artifact`.
- **Document and per-element language.** A `Language` property on the layout `Document`, `Paragraph`, `Heading`, `ListItem`, and table `Cell` (and on kernel `PdfDocument` / `PdfStructElem`) emits catalog `/Lang` and XMP `dc:language`.
- **`PdfCanvas.BeginArtifactMarkedContent`** — marks decorative content as a PDF `/Artifact` (no MCID).
- **Accessible tables.** `PdfStructElem.TableHeaderScope` emits `/A << /O /Table /Scope … >>` on header cells so assistive tech can resolve column headers.

### Changed

- The tagged-PDF structure tree now writes an MCID-validated `/ParentTree` and no longer emits a self-referential `/RoleMap` (a circular role mapping, which PDF/UA-1 forbids).

## [1.0.0] - 2026-06-09

### Added

- **Public-API surface lock.** `Microsoft.CodeAnalysis.PublicApiAnalyzers` is
  wired to every shippable project. Any accidental addition, removal, or rename
  of a public symbol is a build error unless the corresponding
  `PublicAPI.Unshipped.txt` baseline is updated, guarding the API contract ahead
  of 1.0.
- **veraPDF PDF/A-2b/2u CI gate.** The official `verapdf/cli` Docker image is
  pulled on every CI run and exercises the generated archival documents (embedded
  font, table, image, and tagged variants) under strict PDF/A-2b and PDF/A-2u
  profiles. A non-compliant report fails the build with the full rule list
  attached.

### Changed

- **Deterministic output.** Document identifiers (`/ID`) and producer timestamps
  are now pinnable at the call site, so bytes produced from identical inputs are
  bit-for-bit identical across builds. This is required for reliable golden-file
  snapshot tests and for reproducible NuGet packages.

### Security

- **Font-parser hardening.** The TrueType/OpenType parser now fails cleanly on
  malformed or hostile input — throwing `InvalidDataException` on corrupt or
  truncated data and `NotSupportedException` on unsupported variants — rather than
  crashing with an unexpected exception, hanging, or exhausting memory.
- **Image-parser hardening.** The PNG, JPEG, BMP, GIF, and TIFF parsers apply the
  same defensive posture: bounded reads, early rejection of structurally invalid
  headers, and no unbounded allocations driven by attacker-controlled length
  fields.

[Unreleased]: https://github.com/Tim81/VellumPDF/compare/v2.3.4...HEAD
[2.4.0-preview.1]: https://github.com/Tim81/VellumPDF/releases/tag/v2.4.0-preview.1
[2.3.4]: https://github.com/Tim81/VellumPDF/releases/tag/v2.3.4
[2.3.3]: https://github.com/Tim81/VellumPDF/releases/tag/v2.3.3
[2.3.2]: https://github.com/Tim81/VellumPDF/releases/tag/v2.3.2
[2.3.1]: https://github.com/Tim81/VellumPDF/releases/tag/v2.3.1
[2.3.0]: https://github.com/Tim81/VellumPDF/releases/tag/v2.3.0
[2.2.0]: https://github.com/Tim81/VellumPDF/releases/tag/v2.2.0
[2.1.0]: https://github.com/Tim81/VellumPDF/releases/tag/v2.1.0
[2.0.0]: https://github.com/Tim81/VellumPDF/releases/tag/v2.0.0
[1.11.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.11.0
[1.10.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.10.0
[1.9.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.9.0
[1.8.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.8.0
[1.7.2]: https://github.com/Tim81/VellumPDF/releases/tag/v1.7.2
[1.7.1]: https://github.com/Tim81/VellumPDF/releases/tag/v1.7.1
[1.7.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.7.0
[1.6.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.6.0
[1.5.6]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.6
[1.5.5]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.5
[1.5.4]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.4
[1.5.3]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.3
[1.5.2]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.2
[1.5.1]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.1
[1.5.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.5.0
[1.4.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.4.0
[1.3.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.3.0
[1.2.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.2.0
[1.1.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.1.0
[1.0.0]: https://github.com/Tim81/VellumPDF/releases/tag/v1.0.0
