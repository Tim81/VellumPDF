# VellumPdf Kernel power-user guide

This guide covers the low-level `VellumPdf.Kernel` API — the innermost layer of
the library described in [`docs/architecture.md`](architecture.md).  Use this
layer when you need direct control over the PDF object model, custom graphics
operators, or document structures that the high-level Layout API does not expose.
For everyday document generation (paragraphs, tables, pagination) the Layout API
is the better starting point.

## When to use the Kernel API

| Use the **Layout API** (`VellumPdf.Layout`) | Use the **Kernel API** (`VellumPdf.Kernel`) |
|---|---|
| Reports, invoices, letters | Custom graphic effects, shadings, clipping |
| Automatic pagination | Precise control of every PDF operator |
| Tagged PDF / accessibility | Custom annotation structures |
| Standard paragraph/table layout | Constructing arbitrary PDF dictionaries |

The Kernel API is a **supported, stable 1.0 public surface**.  All types
discussed here are in the `VellumPdf.Kernel` NuGet package.

---

## 1. A minimal document

```csharp
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;

using var doc = new PdfDocument();

// AddPage() uses the DefaultPageSize (A4 at construction).
// Pass a PdfRectangle to specify a different size.
var page = doc.AddPage(PageSize.A4);

var font = doc.UseFont(Standard14.Helvetica);
var canvas = new PdfCanvas(page);

canvas
    .BeginText()
    .SetFont(font, 12)
    .SetTextMatrix(1, 0, 0, 1, 72, 720)   // identity matrix, origin at (72, 720)
    .ShowText("Hello, VellumPdf!")
    .EndText();

canvas.Finish();   // MUST be called before Save

using var output = new FileStream("hello.pdf", FileMode.Create);
doc.Save(output);
```

### Coordinate system and units

PDF user space has its **origin at the bottom-left corner**, with **Y increasing
upward**.  The unit is the **PDF point: 1 pt = 1/72 inch**.

A4 in points is 595.28 × 841.89 pt.  `PageSize.A4` returns a `PdfRectangle`
with those dimensions; `PageSize.Mm(width, height)` converts millimetres.

```csharp
// Custom page size: 200 mm × 100 mm
var page = doc.AddPage(PageSize.Mm(200, 100));
```

Available named sizes: `PageSize.A0`–`A6`, `PageSize.Letter`, `PageSize.Legal`,
`PageSize.Ledger`.

### Document metadata

```csharp
doc.Info.Title    = "Annual Report 2026";
doc.Info.Author   = "Finance Team";
doc.Info.Subject  = "Full-year results";
doc.Info.Keywords = "finance annual report";
doc.Info.Producer = "Acme PDF Service";
```

---

## 2. Drawing with `PdfCanvas`

`PdfCanvas` maps directly to PDF content-stream operators.  All methods return
`this` for fluent chaining.  **Call `canvas.Finish()` before `doc.Save()`**;
forgetting this is the most common mistake (see section 11).

### Paths and shapes

```csharp
var canvas = new PdfCanvas(page);

// Filled rectangle
canvas.Rectangle(50, 50, 200, 100).Fill();

// Stroked triangle
canvas
    .MoveTo(100, 200)
    .LineTo(200, 400)
    .LineTo(0, 400)
    .ClosePath()
    .Stroke();

// Filled and stroked with a Bézier curve
canvas
    .MoveTo(300, 100)
    .CurveTo(350, 200, 450, 200, 500, 100)
    .FillAndStroke();

canvas.Finish();
```

Path-ending operators: `Fill()`, `Stroke()`, `FillAndStroke()`,
`FillEvenOdd()`, `CloseAndStroke()`, `EndPath()`.

### Arcs and circles

PDF has no arc operator, so `AppendArc` approximates one with cubic Bézier
curves (one per 90° or less). Angles are in radians, measured counter-clockwise
from the +X axis. It appends to the current path and emits no `MoveTo`, so move
to the arc's start point first. A sweep whose end angle is below the start runs
clockwise.

```csharp
// Full circle: start at the right edge (angle 0) and sweep one full turn.
canvas
    .MoveTo(230, 150)                          // start point at (cx + r, cy)
    .AppendArc(150, 150, 80, 0, 2 * Math.PI)   // centre (150,150), radius 80
    .Stroke();

// A 90° pie wedge from the centre.
canvas
    .MoveTo(150, 150)                          // centre
    .LineTo(230, 150)                          // out to the rim at angle 0
    .AppendArc(150, 150, 80, 0, Math.PI / 2)
    .ClosePath()
    .Fill();
```

For whole pie charts, the `VellumPdf.Layout` package has a higher-level
`PieChart` element that handles slice angles, colours, and labels for you.

### Colors

```csharp
// RGB (components 0.0–1.0)
canvas.SetFillColorRgb(0.8, 0.2, 0.2);
canvas.SetStrokeColorRgb(0, 0, 0);

// CMYK (components 0.0–1.0)
canvas.SetFillColorCmyk(0, 0.5, 1.0, 0);
canvas.SetStrokeColorCmyk(0, 0, 0, 0.8);

// Greyscale (0.0 = black, 1.0 = white)
canvas.SetFillColorGray(0.5);
canvas.SetStrokeColorGray(0);
```

### Graphics state: save/restore and transforms

```csharp
canvas.SaveState();

// Concatenate a transformation matrix (scale ×2 in X and Y)
canvas.Concat(2, 0, 0, 2, 0, 0);

canvas.Rectangle(10, 10, 100, 50).Fill();

canvas.RestoreState();   // pops back to the saved state
```

### Line style

```csharp
canvas.SetLineWidth(2.5);
canvas.SetLineCap(1);           // 0=butt, 1=round, 2=projecting square
canvas.SetLineJoin(1);          // 0=miter, 1=round, 2=bevel
canvas.SetMiterLimit(10);

// Dashed line: [on off] pattern, phase
canvas.SetLineDash([5, 3], 0);

// Restore to solid
canvas.SetSolidLine();
```

### Transparency

```csharp
canvas.SetFillAlpha(0.7);     // 70% opaque fill
canvas.SetStrokeAlpha(0.4);   // 40% opaque stroke
```

Each unique alpha value registers a single `/ExtGState` resource; repeated
calls with the same value are deduplicated automatically.

### Clipping

```csharp
canvas.SaveState();
canvas.Rectangle(20, 20, 300, 200).Clip().EndPath();
// Everything drawn here is clipped to the rectangle
canvas.Rectangle(0, 0, 500, 500).Fill();
canvas.RestoreState();
```

Use `ClipEvenOdd()` for even-odd fill rule clipping.

### Gradients

```csharp
using VellumPdf.Graphics;

// Axial (linear) gradient — left to right, red to blue
canvas.PaintAxialGradient(0, 100, 300, 100,
    new KernelColor(1, 0, 0),   // c0: red at (0,100)
    new KernelColor(0, 0, 1));  // c1: blue at (300,100)

// Radial gradient — inner circle (radius 0) to outer (radius 80)
canvas.PaintRadialGradient(150, 150, 0, 150, 150, 80,
    new KernelColor(1, 1, 0),   // c0: yellow at centre
    new KernelColor(0, 0, 0));  // c1: black at rim

// Named shortcuts
canvas.PaintAxialGradient(0, 0, 200, 0, KernelColor.Black, KernelColor.White);
```

Gradient resources are deduplicated by value: identical parameters produce a
single `/Shading` resource.

---

## 3. Text and fonts

### Standard-14 fonts

The 14 built-in PDF fonts require no embedding.  Reference them with
`doc.UseFont(Standard14.*)`:

```csharp
var helvetica     = doc.UseFont(Standard14.Helvetica);
var helveticaBold = doc.UseFont(Standard14.HelveticaBold);
var courier       = doc.UseFont(Standard14.Courier);
var timesRoman    = doc.UseFont(Standard14.TimesRoman);
```

All 14 members: `Helvetica`, `HelveticaBold`, `HelveticaOblique`,
`HelveticaBoldOblique`, `TimesRoman`, `TimesBold`, `TimesItalic`,
`TimesBoldItalic`, `Courier`, `CourierBold`, `CourierOblique`,
`CourierBoldOblique`, `Symbol`, `ZapfDingbats`.

Each face used anywhere in the document is written once, as a shared indirect
font object referenced from every page that uses it (since 1.8.2). Earlier
releases wrote the font dictionary inline in each page's resources — legal
under ISO 32000, but poppler-based tools (`pdffonts`, `pdftoppm`, Evince,
Okular) resolve page fonts by indirect reference and logged
`Internal Error: xref num … not found` before reconstructing the
cross-reference table on every such file.

### Drawing Standard-14 text

```csharp
var font = doc.UseFont(Standard14.Helvetica);
var canvas = new PdfCanvas(page);

canvas
    .BeginText()
    .SetFont(font, 14)
    .SetTextMatrix(1, 0, 0, 1, 72, 700)   // position at (72, 700)
    .ShowText("Line one")
    .SetTextLeading(18)                    // 18 pt leading
    .NextLine()
    .ShowText("Line two")
    .SetCharSpacing(1.5)
    .SetWordSpacing(4)
    .NextLine()
    .ShowText("Line three — wider spacing")
    .EndText();

canvas.Finish();
```

### Measuring Standard-14 text

```csharp
using VellumPdf.Fonts;

double widthPts = Standard14Metrics.MeasureString(Standard14.Helvetica, "Hello", 12.0);
int rawWidth   = Standard14Metrics.GetWidth(Standard14.Helvetica, 'H'); // in 1/1000 em units
```

### Embedding a TrueType / OpenType font

The API accepts raw `.ttf` / `.otf` bytes.  Loading font bytes from disk is
intentionally left to the caller so the library imposes no platform-specific
path conventions.

```csharp
// Load font bytes — cross-platform: supply them however suits your host
byte[] fontData = File.ReadAllBytes(@"C:\Windows\Fonts\arial.ttf");

EmbeddedFontHandle handle = doc.UseTrueTypeFont(fontData);

// Register which pages use this font (required before Save)
doc.RegisterEmbeddedFontUsage(page, handle);

var canvas = new PdfCanvas(page);
canvas
    .BeginText()
    .SetFontByName(handle.ResourceName, 12)
    .SetTextMatrix(1, 0, 0, 1, 72, 700);

// Map Unicode code points → glyph IDs, then draw
var text = "Hello, world!";
var gids = new ushort[text.Length];
int count = handle.GetGlyphIds(text, gids);
canvas.ShowGlyphs(gids.AsSpan(0, count));

canvas.EndText();
canvas.Finish();
```

`doc.UseTrueTypeFont` accepts both TrueType (`.ttf`) and OpenType-CFF (`.otf`)
fonts.  The library subsets the font automatically and embeds only the glyphs
that were actually drawn. A font whose OS/2 `fsType` forbids subsetting
(bit 0x0100, version 2 or later) is embedded whole instead. A font that states
Restricted License or bitmap-only embedding is embedded too; the handle's
`EmbeddingRestrictions` says what the font states, so check it before you use
a font you have no licence to embed.

### Measuring embedded-font text

```csharp
double widthPts = handle.MeasureString("Hello", 12.0);
ushort gid      = handle.GetGlyphId('A');   // single code point → GID
```

---

## 4. Images

Load image bytes and register the resulting `PdfImageXObject` with the document.
Eight formats can be loaded:

| Format | Loader class | Filter written by default |
|---|---|---|
| PNG (grey, grey with alpha, RGB, RGBA, indexed; 1 to 16 bits) | `PngImageLoader.Load(byte[])` | `FlateDecode` |
| JPEG | `JpegImageLoader.Load(byte[])` | `DCTDecode`, the source bytes |
| BMP (24-bit and 8-bit palette) | `BmpImageLoader.Load(byte[])` | `FlateDecode` |
| GIF (with transparency) | `GifImageLoader.Load(byte[])` | `FlateDecode` |
| TIFF | `TiffImageLoader.Load(byte[])` | depends on the TIFF's own compression: `CCITTFaxDecode` for Group 3 and 4, `DCTDecode` for JPEG strips, `FlateDecode` otherwise |
| CCITT Group 3/4 | `CcittImageLoader.Load(byte[], ...)` | `CCITTFaxDecode`, the source bytes |
| JBIG2 | `Jbig2ImageLoader.Load(byte[])` | `JBIG2Decode` |
| JPEG 2000 | `JpxImageLoader.Load(byte[])` | `JPXDecode` |

The filter column is the default. With `ImageLoadOptions.DecodeMode` set to
`DecodeToRaster`, CCITT Group 3 one-dimensional data and JBIG2 MMR generic
regions are decoded and re-encoded with `FlateDecode`. CCITT Group 4,
two-dimensional Group 3 rows, the other JBIG2 codings and all JPEG 2000 throw
`NotSupportedException` instead. TIFF honours the setting for Group 3 but not
for Group 4 or for JPEG strips, which pass through either way.

`JBIG2Decode` and `JPXDecode` are passthrough but not byte-for-byte: a JBIG2
source is split into a page stream and a `/JBIG2Globals` stream with its
end-of-file and end-of-page segments dropped, only the first page of a
multi-page stream is embedded (a first page-information segment with page
association 0 names no page, and keeps every segment), and a bare JPEG 2000
codestream is wrapped in a minimal JP2 container around the unchanged
codestream. `DecodeToRaster` decodes the later JBIG2 pages and discards them, so
a later page it cannot decode refuses the file. A JBIG2 segment of unknown length
(0xFFFFFFFF) is dropped under passthrough, and that can leave the image blank;
`DecodeToRaster` refuses it on a generic region with `InvalidDataException`.
Only the 8-byte ID string is stripped from a JBIG2 file, so a file with the T.88
Annex D file header throws `InvalidDataException` in both modes unless its bytes
after the ID string read as segments.

PNG images with an alpha channel automatically produce an `/SMask` soft-mask
stream.

GIF is also the one format this package can write: `GifEncoder.Encode(byte[]
rgb, int width, int height, bool interlaced = false)` takes 8-bit RGB samples
and returns a single-frame GIF89a file, building its palette from the colours
actually present rather than quantising.

```csharp
using VellumPdf.Canvas;
using VellumPdf.Images;

byte[] pngBytes = File.ReadAllBytes("logo.png");
PdfImageXObject image = PngImageLoader.Load(pngBytes);

using var doc = new PdfDocument();
var page = doc.AddPage();

// Register the image; the returned name is the /XObject resource key
string resourceName = doc.RegisterImageXObject(page, image, "Im1");

var canvas = new PdfCanvas(page);
canvas
    .SaveState()
    // Scale the image to 200 × 150 pt at position (100, 400)
    .Concat(200, 0, 0, 150, 100, 400)
    .DoXObject(resourceName)
    .RestoreState();

canvas.Finish();
```

`image.Width` and `image.Height` give the pixel dimensions.

---

## 5. Annotations and outlines

### URI link annotation

```csharp
using VellumPdf.Annotations;

doc.RegisterLinkAnnotation(page, new PdfLinkAnnotation
{
    Rect = new PdfRectangle(72, 700, 200, 714),   // hotspot in page coordinates
    Uri  = "https://example.com",
});
```

Under PDF/UA-1 a link also needs `Contents` and a `Link` structure element that references it with
`AddLinkReference`; `Save` refuses it otherwise (ISO 14289-1, 7.18.5). That holds for the two link
examples below too.

### Internal (cross-page) link

```csharp
var page2 = doc.AddPage();

doc.RegisterLinkAnnotation(page1, new PdfLinkAnnotation
{
    Rect     = new PdfRectangle(72, 650, 200, 664),
    DestPage = page2,
    DestLeft = 0,
    DestTop  = PageSize.A4.Height,   // top of page 2
});
```

### Named destinations and links by name

A named destination gives a point on a page a stable name. A reader finds it from a link, and from
outside the file as `file.pdf#nameddest=chapter-2`. A link that names the destination keeps working
if the pages are later reordered.

```csharp
doc.AddNamedDestination("chapter-2", page2, left: 0, top: 800);

doc.RegisterLinkAnnotation(page1, new PdfLinkAnnotation
{
    Rect     = new PdfRectangle(72, 650, 200, 664),
    DestName = "chapter-2",
});
```

A name has 1 to 127 characters from `A-Z a-z 0-9 . _ - :`. Set `DestName` instead of `Uri` and
`DestPage`, not beside them. `Save` refuses a link on one of the document's pages whose name no
destination carries, so add the destination and save again.

### Page labels

```csharp
doc.AddPageLabelRange(0, PdfPageLabelStyle.LowerRoman);                  // i, ii, iii
doc.AddPageLabelRange(4, PdfPageLabelStyle.Decimal, firstNumber: 1);     // 1, 2, 3 from page 5
doc.AddPageLabelRange(20, PdfPageLabelStyle.Decimal, "A-", firstNumber: 1); // A-1, A-2, ...
```

A range runs from its start page to the page before the next range. A start at or past the page
count makes `Save` throw before anything is written. Without a range at page 0 the first pages are
numbered 1, 2, 3 as in a document with no labels. A prefix has at most 16,382 characters (32,766
bytes as UTF-16BE, inside the 32,767 bytes of ISO 19005-2, 6.1.13) and may not hold an unpaired
surrogate.

### Document outline (bookmarks)

```csharp
doc.AddOutlineEntry(new PdfOutlineEntry
{
    Title    = "Chapter 1",
    DestPage = page1,
    DestLeft = 0,
    DestTop  = 800,
    Level    = 0,   // top-level bookmark
});

doc.AddOutlineEntry(new PdfOutlineEntry
{
    Title    = "Section 1.1",
    DestPage = page1,
    DestLeft = 0,
    DestTop  = 600,
    Level    = 1,   // child of the preceding Level-0 entry
});
```

Outline titles are stored as UTF-16BE and displayed verbatim by viewers. Under a
PDF/A-2 claim a title whose UTF-16BE form is over 32,767 bytes is written one byte
a character if its characters allow that and it then fits. Otherwise `Save` refuses it.
Setting `Level` controls nesting: `0` is a root item; `1` is a child of the
nearest preceding `Level 0` entry, and so on. An entry with no earlier entry one
level lower is written as a top-level item, and `0` is always top level. Do not
skip a level or pass a negative one, and do not rely on where such an entry is
placed.

---

## 6. The raw PDF object model

The `VellumPdf.Core` namespace exposes the PDF object model directly.  Use it
when you need to construct structures that the higher-level API does not yet
surface.

### Available types

| Type | PDF equivalent | Example |
|---|---|---|
| `PdfNull` | `null` | `PdfNull.Instance` |
| `PdfBoolean` | `true` / `false` | `PdfBoolean.True`, `PdfBoolean.False`, `PdfBoolean.Of(value)` |
| `PdfInteger` | integer | `new PdfInteger(42)` |
| `PdfReal` | real | `new PdfReal(3.14)` |
| `PdfName` | `/Name` | `new PdfName("FlateDecode")` |
| `PdfLiteralString` | `(string)` | `new PdfLiteralString(bytes)` |
| `PdfHexString` | `<hex>` | `new PdfHexString(bytes)` |
| `PdfArray` | `[...]` | `new PdfArray([obj1, obj2])` |
| `PdfDictionary` | `<<...>>` | `new PdfDictionary()` |
| `PdfStream` | stream object | `new PdfStream(data)` |
| `PdfIndirectReference` | `N 0 R` | `new PdfIndirectReference(5)` |
| `PdfIndirectObject` | `N 0 obj … endobj` | `new PdfIndirectObject(3, value)` |

Well-known name constants live on `PdfName` as `static readonly` fields:
`PdfName.Type`, `PdfName.Font`, `PdfName.FlateDecode`, `PdfName.DeviceRGB`, etc.

### Building and serializing dictionaries

```csharp
using VellumPdf.Core;
using VellumPdf.IO;

// Fluent builder — Set() returns the dictionary
var dict = new PdfDictionary()
    .Set(PdfName.Type,    PdfName.Font)
    .Set(PdfName.Subtype, "Type1")         // string overload creates a PdfName
    .Set(PdfName.Length,  1024L);          // long overload creates a PdfInteger

// Serialize to a stream for inspection
using var ms = new MemoryStream();
dict.WriteTo(new PdfWriter(ms));
// ms now contains: << /Type /Font /Subtype /Type1 /Length 1024 >>
```

### Constructing an array

```csharp
var arr = new PdfArray();
arr.Add(new PdfInteger(0));
arr.Add(new PdfInteger(0));
arr.Add(new PdfReal(595.28));
arr.Add(new PdfReal(841.89));
// equivalent to [0 0 595.28 841.89] — a MediaBox value
```

Or using the collection constructor:

```csharp
var arr = new PdfArray([new PdfInteger(1), new PdfName("Fit")]);
```

### When to reach for the raw object model

- You need a custom action dictionary (e.g., a JavaScript action) not exposed
  by the higher-level API.
- You are writing a round-trip test that must inspect the serialized byte output.
- You need to attach arbitrary metadata to a page or the catalog.

---

## 7. Encryption

AES-256 encryption (PDF V5/R6, Standard Security Handler) is applied before
`Save`:

```csharp
using VellumPdf.Encryption;

doc.Encrypt(new PdfEncryptionSettings
{
    UserPassword  = "open-me",
    OwnerPassword = "owner-secret",
    Permissions   = PdfPermissions.Print | PdfPermissions.Copy,
});

doc.Save(stream);
```

`PdfEncryptionSettings` members:

| Property | Type | Notes |
|---|---|---|
| `UserPassword` | `string?` | Password required to open the file |
| `OwnerPassword` | `string?` | Null makes `UserPassword` serve as both, so anyone who can open the document holds owner access and `Permissions` restricts nobody — pass a distinct password when the permissions need to bind on someone who knows the user password |
| `Permissions` | `PdfPermissions` | Flags: `Print`, `Modify`, `Copy`, `Annotate`, `FillForms`, `Extract`, `Assemble`, `PrintHighRes`, `All`, `None`. `Extract` no longer changes the written `/P`: bit 10 is always set since #397 (see the PDF/UA-1 note below) |
| `EncryptMetadata` | `bool` | `false` leaves the whole XMP metadata stream as cleartext even though the rest of the document is encrypted: title, author, subject, language, creator tool, producer, and the creation and modification dates (default `true`) |

**Guard:** an empty `OwnerPassword` beside a non-empty `UserPassword` throws. That combination
would seal `/O` under the empty string, so the file would open at owner privilege to anyone
supplying no password at all — a document-confidentiality failure, not just an unenforced
`Permissions`. Pass `null` for the documented same-password fallback above, or a distinct
`OwnerPassword`; both passwords empty is unaffected and stays legitimate.

**Guard:** encryption is incompatible with PDF/A.  Setting both
`doc.Conformance = PdfConformance.PdfA2b` (or any PDF/A level) and calling
`doc.Encrypt(...)` will be caught at save time.

**PDF/UA-1 is different:** ISO 14289-1 does not prohibit encryption, so
`Conformance = PdfConformance.PdfUA1` combined with `Encrypt(...)` is allowed.
It has its own, narrower guard instead — `PdfPermissions.Extract` must be
included in `Permissions` (the default, `All`, already includes it), because
ISO 14289-1 §7.16 requires that assistive technology can still extract
content from an encrypted, accessible document. The written `/P` no longer
depends on that flag (ISO 32000-2 Table 22 has writers always set bit 10, and
the handler does since #397), so the guard checks the caller's declared
intent: omitting `Extract` from `Permissions` on a PDF/UA-1 document says the
opposite of what the profile promises, and the save refuses rather than guessing.

---

## 8. PDF/A conformance

```csharp
// Set before adding pages
doc.Conformance = PdfConformance.PdfA2b;

// Levels available:
// PdfConformance.None    — standard PDF 2.0 (default)
// PdfConformance.PdfA2b  — PDF/A-2b (no transparency allowed in content)
// PdfConformance.PdfA2u  — PDF/A-2u (Unicode mapping required)
// PdfConformance.PdfA2a  — PDF/A-2a (full tagged PDF required)
```

When any PDF/A level is set the document:

- Writes a `%PDF-1.7` header (PDF/A-2 is defined against PDF 1.7).
- Embeds an sRGB ICC `OutputIntent`.
- Writes `pdfaid:part` / `pdfaid:conformance` in the XMP metadata stream.
- Sets `/MarkInfo /Marked true` in the catalog.
- Rejects `doc.Encrypt(...)` (encryption is forbidden by PDF/A).

Fonts must be embedded for PDF/A compliance.  Standard-14 fonts are **not**
embedded and will cause a preflight failure; use `doc.UseTrueTypeFont` for
conforming documents.

A form field has a font of its own. Under a PDF/A or PDF/UA-1 claim a text
field, choice field or push button that shows text is refused at the save
unless `doc.SetFormFont` gave the form a font:

```csharp
doc.Conformance = PdfConformance.PdfA2b;
doc.SetFormFont(File.ReadAllBytes("MyFont.ttf"));   // TrueType outlines
var page = doc.AddPage();
doc.AddTextField(page, "name", new PdfRectangle(72, 700, 272, 720), "Ada");
```

The font is written whole, so that a viewer can draw text typed into a field.
Check boxes, radio buttons and empty fields need no font.

---

## 9. Deterministic output

By default the document `/ID` is derived from the title, the producer, the page
count and the current timestamp, so the bytes depend on when the document is
saved.  For golden-file tests or reproducible builds, pin `Timestamp` and, to be
independent of the process culture, `DocumentId`:

```csharp
var doc = new PdfDocument
{
    Timestamp  = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
    DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
};
doc.Info.Title = "Reproducible Report";
var page = doc.AddPage(PageSize.A4);
// ... draw content ...
doc.Save(stream);
```

With the same `Timestamp` and `DocumentId`, two documents built by the same
calls save to the same bytes on one library build, one runtime and one operating
system.  Encryption draws random salts and IVs on every save, so an encrypted
document is never reproducible, and a signature takes its time from the signing
options, not from `Timestamp`.

`DocumentId` must be exactly 16 bytes; any other length throws
`ArgumentException`.  The writer emits no `/ID` for a length it cannot use, and
ISO 32000-2 Table 15 requires the entry once `/Encrypt` is present, so on an
encrypted document a wrong length would leave the file invalid.

When only `Timestamp` is pinned (and `DocumentId` is left null) the ID is
derived from the title, the producer, the page count and the pinned timestamp,
so it is stable across repeated calls with the same input.  A `Timestamp`
before 1970 is the exception: the derived ID hashes the instant's decimal text,
whose minus sign follows the current culture (sv-SE, nb-NO, fa-IR and ar-SA
differ from the invariant culture), so pin `DocumentId` as well to remove the
dependence.

---

## 10. Gotchas and common mistakes

**Call `canvas.Finish()` before `doc.Save()`.**  `Finish()` seals the content
stream.  Forgetting it means the page has no content in the output file.

**Call `doc.RegisterEmbeddedFontUsage(page, handle)` for every page that draws
with an embedded font.**  Only the registered pages get the font resource in
their `/Resources` dictionary.

**Dispose the document.**  `PdfDocument` implements `IDisposable`.  Use a
`using` statement or `using var` declaration to ensure proper cleanup.

**`PdfReal` rejects NaN and infinity.**  `new PdfReal(double.NaN)` throws
`ArgumentException`.  Validate computed values before converting to PDF.

**PDF/A and encryption are mutually exclusive.**  Attempting both triggers a
guard at save time. **PDF/UA-1 and encryption are not** — but the
`Permissions` set on `Encrypt(...)` must include `PdfPermissions.Extract`, or
the save is rejected: the emitted bit would be set either way, so the guard
catches a declared intent that contradicts the PDF/UA-1 claim.

**Standard-14 fonts are not embedded.**  For PDF/A or environments where
viewers may not have the built-in fonts installed, use
`doc.UseTrueTypeFont(fontData)` instead.

**`PdfCanvas` methods are not thread-safe.**  Build each page's canvas on a
single thread.

**`doc.UseFont` deduplicates.**  Calling `doc.UseFont(Standard14.Helvetica)`
twice returns the same `PdfFontResource` instance.

**`SetFont` vs `SetFontByName`.**  Use `SetFont(PdfFontResource, size)` for
Standard-14 fonts; use `SetFontByName(handle.ResourceName, size)` when drawing
with an embedded `EmbeddedFontHandle`.
