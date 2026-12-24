# Where the conformance rules disagree with veraPDF, and why

`VellumPdf.Conformance` is the authoritative normative implementation. veraPDF is an oracle: its
output is evidence, not a verdict. Where the two disagree, the specification decides.

That principle needs somewhere to write the disagreements down, because the test suite currently
does the opposite. `ConformanceCatalogTests.Catalog_MatchesVeraPdfProfile` set-diffs our rule ids
against veraPDF's profile ids and fails in **both** directions, so a rule the standard requires and
the profile omits breaks the build exactly as a phantom rule would. Agreement with the tool is the
passing condition, which makes the profile authoritative by construction.

This file is the intended replacement for that posture. A disagreement recorded here is known and
accepted. A disagreement that appears and is not here is what should fail.

## How to read a row

Each row says what the standard requires, what any independent second reading found, what veraPDF
does, which one this library follows, and why. The Checkable field is the one that is easy to
skip and shouldn't be: it says whether a reader with only this repository can confirm the row, or
whether it rests on a document nobody here holds.

Two rows are **gated**. Correcting them makes this library disagree with veraPDF on a profile, which
fails the aggregate oracle and the id diff as they stand today. Those corrections wait for the
per-rule comparison in #419. The other eight are not gated. D4's correction moves toward the
standard and the tool at once, so nothing holds it back but the care it needs, which is #458. D5 is
corrected already, and what remains of it is a check the profile does not carry. D7 is a
disagreement no corpus fixture reaches, so the aggregate oracle does not see it. D8 is a finding
veraPDF does not give. D9 is a check the profile does not carry, on a file no corpus fixture holds. D13
is a finding veraPDF gives and this library does not. D14 is one that veraPDF's profile is expected to
give and this library does not; that is not measured yet. D15 is a finding veraPDF gives and this
library does not.

---

## D1 — CIDSystemInfo `Supplement` compared in the wrong direction

- Rules: `FontStructureRule.CheckCidSystemInfo`, `UaCidSystemInfoRule`
- Clauses: ISO 19005-2 6.2.11.3.1, ISO 14289-1 7.21.3.1
- Status: gated on #419 · tracked in #428

The standard requires the CIDFont's `Supplement` to be **greater than or equal to** the CMap's. The
clause's own NOTE gives the reason: the font must contain glyphs for every CID the CMap can
reference. veraPDF tests the opposite, `CIDFontSupplement <= CMapSupplement`, in both `PDFUA-1.xml`
and `PDFA-2B.xml`, and both profile descriptions quote the clause as "less than or equal to". This
library matches veraPDF.

**Second reading.** Two standards say it independently. ISO 32000-1 Table 116 adds that `Supplement`
"shall not be used in determining compatibility between character collections" at all, so the base
specification imposes no direction and cannot be the source of the inverted one.

**Why it is wrong the way it is.** veraPDF's direction requires the font to be older than the CMap,
which defeats the purpose the NOTE states.

Checkable: ISO 14289-1 and the profile XML are both here, so the PDF/UA-1 half is confirmable
from a clone. The ISO 19005-2 half was read through a licensed viewer and is not.

## D2 — An Identity exemption keyed on the wrong thing

- Rules: `FontStructureRule.CheckCidSystemInfo`, `UaCidSystemInfoRule`
- Clauses: ISO 19005-2 6.2.11.3.1 and 6.2.11.3.3, ISO 14289-1 7.21.3.1 and 7.21.3.3
- Status: gated on #419 · tracked in #428

The standard grants one exemption, keyed on the `/Encoding` entry of the Type 0 font dictionary
being `Identity-H` or `Identity-V`. Both rules implement that correctly and then add a second
exemption keyed on something else: an embedded CMap stream whose own `/CMapName` is one of those
names. Those are different populations. When `/Encoding` is a stream rather than a name, the
standard's exemption does not apply whatever the stream calls itself.

`FontStructureRule` says where the second one came from, unprompted:

> An embedded CMap whose own /CMapName is Identity-H/V is exempt too — veraPDF keys the exemption
> on the CMap name, not the /Encoding reference

**Second reading.** `CMapName` occurs zero times in ISO 14289-1 and zero times in ISO 19005-2, the
latter validated against a control term returning seven hits so the zero means something. Neither
CMap clause licenses it.

**Why this one matters more than D1.** It fails in the direction that stays quiet. An over-broad
exemption suppresses a finding the standard wants raised, so a non-conformant file passes and
nothing announces it. D1 at least fires.

Checkable: the PDF/UA-1 half, yes. The PDF/A-2 half rests on the viewer.

## D4 — Font embedding ignores the rendering-mode-3 exemption

- Rule: `FontEmbeddingRule`
- Clause: ISO 19005-2 6.2.11.4.1
- Status: not gated · correction specified in #458

The clause scopes embedding to fonts "used for rendering", and its NOTE 2 exempts a font referenced
solely in text rendering mode 3, which is invisible. veraPDF exempts it too. This library exempts
it in annotation appearances and not in page content, where `FontEmbeddingRule` enumerates through `PreflightContext.EnumerateUsedFontEntries()`, and that
set is populated in `ContentStreamUsage` on the `Tf` operator alone, with no reference to the
rendering mode the same pass already tracks.

**Why it is the odd row.** This is not inherited from anywhere. It is the one divergence where this
library is stricter than the standard *and* stricter than the profile at the same time, so
correcting it moves toward both.

**The correct pattern already exists in the tree twice.** `UaFontEmbeddingRule` walks
`usage.TextShows` and requires a positively determined mode other than 3, and it settles the
parse-gap case where the mode could not be determined. `GlyphPresenceRule` carries the same
exemption.

**Practical effect.** A scanned page with an invisible OCR text layer selects a font and draws it in
mode 3, so this rule demands embedding for a font the standard exempts. That is the commonest
mode-3 case in the wild.

Checkable: the code half, yes. The clause and its NOTE rest on the viewer.

## D5 — A correct severity that used to be justified by the tool

- Rule: `A2aContentItemTaggingRule`, via `RuleRegistry`
- Clause: ISO 19005-2 6.7.3.3
- Status: not gated · justification corrected, the check itself still diverges

The clause carries one requirement, that the structure hierarchy be rooted in `StructTreeRoot`, and
one recommendation, that a writer capture it to the finest granularity available. Nothing requires
every content item to be described. This library reports a warning, which is right.

The justification was not. `RuleRegistry` used to say:

> Warning, not error: veraPDF's PDF/A-2a profile implements no equivalent, so an error here would
> contradict the reference implementation.

The severity was derived from tool agreement, and veraPDF was called the reference implementation.
The real reason is that the clause states a recommendation rather than a requirement. The registry
comment and the rule's remarks now say that, and the diagnostic the caller reads no longer names
veraPDF; a conformance message should describe the document.

**What still diverges.** The check itself. veraPDF's PDF/A-2a profile carries no equivalent, so this
library reports something the profile does not. That is a real disagreement and it stays, at warning
severity, on the clause's own terms.

Checkable: the profile, yes — `PDFA-2A.xml` in the veraPDF jar has one rule at 6.7.3.3 and no
content-item rule, which is the divergence itself. The registry comment quoted above is the one this
change replaced, so it is checkable only in the history. The clause is the viewer's.

---

## D7 — JPEG 2000 colour channels, and tests that veraPDF skips when `ColorSpace` is present

- Rule: `Jpeg2000Rule`
- Clause: ISO 19005-2 6.2.8.3, with ISO/IEC 15444-1 I.5.3.6
- Status: not gated · no corpus fixture draws a JPX image, so the aggregate oracle does not see it

The clause limits the number of **colour** channels to 1, 3 or 4 and asks for one bit depth over
the colour channels. This library numbers the channels as ISO/IEC 15444-2 M.5.1.2 does (through
the component mapping box when the file has a palette), and takes the colour channels from the
channel definition (`cdef`) box: a channel is colour when any description of it has type 0, and
every channel is colour when the file has no such box. In a JPX file the first compositing layer
header (15444-2 M.11.7, M.9.2.2) and the codestream header can replace boxes of the `jp2h`; the
class remarks of `Jpeg2000Rule` say which boxes, and when. One table in the class remarks of
`Jpeg2000Rule` covers seven boxes, the ones whose contents decide which channels the rule counts
and how deep they are: `ihdr`, `bpcc`, `pclr`, `cmap`, `cdef`, `opct` and `creg`. Each row gives a
requirement of the clause it cites, or says it is a definition or a reading, where it applies, and
what failing it does, and each row has a test. The class remarks also list what the rule does not
follow. Tests 2 to 4 read the `colr` boxes of the `jp2h` whose contents hold METH, PREC, APPROX and
at least one byte of METHDAT (15444-2 M.11.7.2 says its length may not be 0), and the table has no
row for them.
veraPDF's tests 1 and 5 count and compare every channel. A JP2 file with one grey and one opacity
channel, or an RGB file whose opacity channel has another depth, passes here and fails there; a
file with two colour channels and an opacity channel, or with no colour channel, fails here and
passes there.

The clause does not make the APPROX, METH or enumerated-colour-space requirements conditional on
the image dictionary. veraPDF's tests 2, 3 and 4 return early when the dictionary has a
`ColorSpace` entry. A file that carries CIEJab, a METH of 4, or two colour specifications with no
APPROX of 1 fails here and passes there. Without `ColorSpace`, two METH 1 boxes with no APPROX of 1
also fail veraPDF's test 3; this library reports test 2 only.

veraPDF also counts a `colr` box whose contents are under 4 bytes, where this rule does not. A file
whose only other `colr` box is not a device space and whose image dictionary has no `ColorSpace`
can fail veraPDF 1.30.4's tests 2 and 3 for such a box (it reports "0 colour specifications ... with
APPROX 0x01" and "the value of the METH entry (0)"), and passes when `ColorSpace` is present. Measured
over 4,955 generated inputs saved through Layout under PDF/A-2b: of 108 files that pass veraPDF
with a device name and fail it once the name is dropped, 95 fail test 2 and/or 3 and 13 fail 6.2.4.2
only (the fixture's ICC profile). `JpxImageLoader` counts such a box toward the number of boxes so
that it keeps the name, and reads the APPROX of a box of 3 bytes; whether a box under 4 bytes is a
"colour space specification" under 6.2.8.3 is not settled here. The loader's APPROX finding and
veraPDF's test 2 can differ where a METH 1 box is shorter than 7 bytes, whose data does not conform to
ISO/IEC 15444-1:2024, I.5.3.3 (read on NEN: the EnumCS "shall exist" after the APPROX field). Where the
loader reports and veraPDF does not, a Layout save under `StrictDiagnostics` can refuse a file that main saves.

The loader also counts a `colr` box whose box length runs past the end of its `jp2h`, which the rule
does not. Of the six overrun inputs of that probe (two box shapes, 1 and 3 channels), four report a
second colour specification in the loader and none in the rule, and all six keep main's bytes.

`Jpeg2000VeraPdfParityTests` pins each case against veraPDF 1.30.2 and 1.30.4 (both gave the same
verdicts).

Checkable: the veraPDF side, yes, with the parity tests. The clause and the 15444-1 box rules were
read on NEN Connect and are not held, so the clause side is a reading, not a quotation.

---

## D8 — A widget with neither `T` nor `Parent`

- Rule: `UaFormFieldAltRule`
- Clause: ISO 14289-1:2014, 7.18.1
- Status: not gated

The clause exempts a hidden annotation, one outside the crop box and a Popup, and asks an
alternative description of an annotation without `Contents`. veraPDF 1.30.4 asks one of a widget
only when it takes it for a field widget, and passes a widget with neither `T` nor `Parent`. This
library follows the clause and reports such a widget when the `AcroForm` field tree lists it and no
`TU` or `Alt` describes it.

Checkable: the veraPDF side, yes, with `UaFormFieldDescriptionTests`. The clause side rests on the
held copy of ISO 14289-1.

---

## D9 — Revocation data a signature carries unsigned

- Rule: `SignatureRule` (`ISO19005-2:B.1-revocation`)
- Clause: ISO 19005-2 Annex B.1
- Status: not gated · no corpus fixture holds such a signature

The clause requires revocation information in the signature to be a signed attribute. This library
reports a SignerInfo that holds `adbe-revocationInfoArchival` as an unsigned attribute. The PDF/A-2B
profile of veraPDF 1.30.4 has no such check and passes the file.

Checkable: the veraPDF side, yes, with
`Validate_UnsignedRevocationInfo_IsReportedWhereVeraPdfPassesTheFile`. The clause was read in the
standard on 2026-12-22 and is not held, so the clause side is a reading, not a quotation.

---

## D13 — A font selected for an empty string in an annotation appearance

- Rules: `UaFontEmbeddingRule`, `FontEmbeddingRule`, and for appearance fonts the font dictionary
  rules: `FontStructureRule`, `ToUnicodeRule`, `UaCMapRule`, `UaCidSetRule`, `UaCidSystemInfoRule`,
  `UaCidToGidMapRule`, `UaSymbolicFontRule`, `UaTrueTypeCmapRule`, `UaType1CharSetRule`,
  `CMapContentRule`
- Clauses: ISO 14289-1 7.21.4.1, ISO 19005-2 6.2.11.4.1
- Status: not gated

ISO 14289-1 7.21.4.1 asks for the program of every font used for rendering, and says: "A font is
considered to be used if at least one of its glyphs is referenced from a content stream". An empty
string references no glyph. veraPDF 1.30.4 reports 7.21.4.1-1 (PDF/UA-1) and 6.2.11.4.1-1 (PDF/A-2b)
all the same for a text field without text, saved with no claim, whose appearance selects Helvetica
and shows `()`. This library reports no finding for that appearance. For ISO 19005-2, which is not
held, this rests on a reading of 6.2.11.4.1 by which a font is used where a content stream references
one of its glyphs. The font dictionary checks that read appearances (#952) use the same test. What veraPDF does was
measured for the two embedding rules.

A file that has to pass veraPDF as well:

- Saved by this library: set `PdfDocument.Conformance` to the claim. An empty field is then written
  with no font operator.
- From another writer: take the `Tf` operator and the empty string out of the appearance, or embed
  the font.

Giving the field a value does not help with a file this library saves: its field appearances use
Helvetica, which is not embedded, so both tools then report the font.

Checkable: the veraPDF side, yes, with `UaFieldAppearanceFontTests`. The PDF/UA-1 clause rests on
the held copy of ISO 14289-1, and the PDF/A-2 half on a reading.

---

## D14 — A cmap requirement for text that is not rendered

- Rule: `UaTrueTypeCmapRule` (7.21.6-1)
- Clause: ISO 14289-1 7.21.6
- Status: not gated

The first paragraph of 7.21.6 asks for non-symbolic cmap entries in the embedded program of "all
non-symbolic TrueType fonts used for rendering", and NOTE 2 of 7.21.4.1 says that a font used in
rendering mode 3 only is not rendered. veraPDF 1.30.4's test for 7.21.6-1 has no condition on the
rendering mode. This library reports 7.21.6-1 where page content or a normal annotation appearance
shows a glyph with the font in a mode other than 3, or in a mode it cannot read. A page font whose
use cannot be read in full is judged as used for rendering. A font that only appearances show is
reported where preflight reads that they paint it. A font that is selected and shows nothing is not reported.
The PDF/A check of the same cmap entries, 6.2.11.6-1, stays judged in every mode on purpose: the
notes of that clause give no rendering condition, and ISO 19005-2 is not held.

Checkable: the veraPDF side, yes, with `AppearanceFontDictionaryTests`; not measured yet, and neither
is veraPDF's answer for the five rows there on Adobe CJK collections without `ToUnicode`. The clause
rests on the held copy of ISO 14289-1.

---

## D15 — Symbol without a ToUnicode CMap

- Rules: `ToUnicodeRule`, `UaToUnicodeCharMappingRule`
- Clauses: ISO 19005-2 6.2.11.7.2, ISO 14289-1 7.21.7
- Status: not gated

6.2.11.7.2 asks for no `ToUnicode` CMap where the glyph names of a Type 1 font are those of the Adobe
Glyph List or of the Symbol font, and ISO 14289-1, 7.21.7 excepts the same names. veraPDF 1.30.4
reports 6.2.11.7.2-1 for Symbol with no `ToUnicode`, as measured on this library's Standard 14
fixture, and `conformance-v2.4.md` records the same for 7.21.7-1. This library reports nothing under
either rule: neither reads the built-in encoding of a Type 1 font that has no `/Encoding`. That
fixture fails 6.2.11.4.1 in both tools, since its Symbol is not embedded.

Checkable: the veraPDF side, yes. ISO 19005-2 is not held, so the PDF/A clause side is a reading.

---

## Clauses neither implementation checks

These are not disagreements and do not belong in the table above, but they are the reason the table
alone is not enough. A diff between two implementations cannot surface a requirement both of them
omit, because they agree.

Measured against an inventory of ISO 19005-2 clause 6 by number and heading, 18 of its 72
file-scoped clauses are checked by neither this library nor veraPDF. The inventory is
`eng/data/iso19005-2-clauses.yml`, and `eng/clause-coverage.py` reports the split, so a clone that
has a veraPDF jar can recompute the figure. Without one the script says the profiles are unavailable
and reports the 19 clauses no rule cites, rather than silently counting every clause as one veraPDF
does not check.

Seven of the 18 are Level A only, and Level A is the accessibility level this library advertises:

- 6.7.2.1 Tagged PDF, general
- 6.7.3.1 Specification of artefacts
- 6.7.3.2 Word boundaries
- 6.7.5 Alternate descriptions
- 6.7.6 Non-textual annotations
- 6.7.7 Replacement text
- 6.7.8 Expansions of abbreviations and acronyms

Two cautions carry with that number. Entries titled "General" may be introductory rather than
independently checkable, and the detection is deliberately generous, crediting a rule that cites a
parent clause. So 18 is a floor on the coverage gap rather than a count of defects.

One clause shows as checked here and by no veraPDF rule, and it is a grouping artifact rather
than a divergence. **6.2.8.1, General**, is credited to this library because `ForbiddenXObjectRule`
names it, while veraPDF files the same requirements under the parent clause 6.2.8.

Two other clauses need a note. **6.6.5, File identifiers**, is checked
by neither: the detection ignores a clause number that follows a digit or a dot, so the ISO 32000-1
citation "§8.6.6.5" in the DeviceN rules does not count as a mention of it. **6.2.7, Flatness**, is
not a gap: it binds readers, which ignore `/FL` and the `i` operand, so a file validator has
nothing to check and the inventory scopes it `reader`.

## Adding and removing rows

A row goes in when a disagreement is established against the specification, not when it is suspected.
State which reading established it and whether a clone can confirm it.

Record the verdict, not the argument that produced it. "Matches 6.2.11.4.1" is a verdict; working
through why it matches, clause by clause, would restate the standard through the side door. The
"what the standard requires" sentence in each row above is one sentence per divergence, which is
quotation-scale; a document of them would not be.

A row comes out when the code and the tool agree again, which for the gated rows means after the
per-rule comparison lands and the correction is made. Removing a row is a claim that the divergence
is gone, so it belongs in the same commit as the change that closes it.
