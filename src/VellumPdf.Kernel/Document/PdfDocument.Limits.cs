// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.Forms;

namespace VellumPdf.Document;

// The refusals for the implementation limits of ISO 19005-2, 6.1.13 (#666). Each input is read
// before anything is written, so a refused save leaves the document as it was. The object count is the
// exception: it is known only once the document is built, and that spends the document. A value that
// the writer refuses whatever the claim is (not finite, no rectangle) is skipped here, so it keeps its
// own exception.
public sealed partial class PdfDocument
{
    private const string RealAllows = "no real number larger in magnitude than 3.403E+38";

    private static readonly string StringAllows =
        string.Create(CultureInfo.InvariantCulture, $"no string longer than {PdfALimits.MaxStringBytes} bytes");

    // ISO 19005-2, 6.1.13. Settable so that a test reaches it without millions of objects.
    internal int MaxIndirectObjects { get; set; } = 8_388_607;

    private static readonly string NameAllows =
        string.Create(CultureInfo.InvariantCulture, $"no name longer than {NameRules.MaxPdfABytes} bytes");

    // What the document keeps once it is added, so that a corrected value needs another document.
    private const string PageStays = " A page cannot be resized or removed, so a new size needs a new document.";
    private const string EntryStays = " It cannot be removed, so correct the value in a new document.";

    /// <summary>
    /// Appended to a limit refusal by a caller that cannot save the document again after it, as the
    /// layout engine cannot once it has laid out the pages.
    /// </summary>
    internal string? LimitRetryNote { get; set; }

    /// <summary>How often the last save asked a link's destination page whether it is one of this
    /// document's.</summary>
    internal int LastLinkCheckSteps { get; private set; }

    private void RefuseLimits()
    {
        LastLinkCheckSteps = 0;
        _structureTree.LimitsApply = PdfALimits.Applies(Conformance);
        if (!PdfALimits.Applies(Conformance))
            return;

        for (var i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);
            if (page.MediaBox is { } box)
                RefusePageBoundary(box, $"Page {number}", LimitRetryNote ?? PageStays);
            RefusePageContent(page, number);
            RefuseLinks(page, number);
        }

        foreach (var entry in _outlineEntries)
        {
            var what = $"The outline entry '{NameRules.Quote(entry.Title ?? "")}' has";
            RefuseReal(entry.DestLeft, $"{what} DestLeft", "Use a smaller value", EntryStays);
            RefuseReal(entry.DestTop, $"{what} DestTop", "Use a smaller value", EntryStays);
        }

        foreach (var field in _formFields)
        {
            if (AcroFormBuilder.OverLimit(field, _formFont) is { } over)
            {
                throw Refusal(
                    $"The form field '{NameRules.Quote(field.Name ?? "")}' has {over.What} = {PdfALimits.Show(over.Value)}.",
                    RealAllows, "Use a smaller rectangle or font size", EntryStays);
            }
        }

        // A structure tree is written only for a tagged document. One walk finds both.
        var (boxOver, longString) = Tagged ? _structureTree.FirstOverLimits() : default;
        if (boxOver is { } figure)
        {
            var on = OnPage(figure.Element);
            throw Refusal(
                $"The {NameRules.Quote(figure.Element.StructType)} structure element{on} has a BoundingBox with {figure.Name} = {PdfALimits.Show(figure.Value)}.",
                RealAllows, "Set a smaller BoundingBox, or, where Layout set it, keep the element within the page", retry: null);
        }

        RefuseLongStrings(longString);
    }

    // Every string the save writes from a value the caller gave and no earlier check bounds. A shown string is
    // divided instead (PdfPage.ContentToSave), and a text string over the limit only in its UTF-16 form is written
    // in one byte a character (PdfLiteralString.FromUnicodeWithin). The words of a refusal are made only when
    // there is one.
    private void RefuseLongStrings((PdfStructElem Element, string Name, long Bytes, string Form)? element)
    {
        foreach (var (name, value) in new[]
        {
            ("Title", Info.Title), ("Author", Info.Author), ("Subject", Info.Subject),
            ("Keywords", Info.Keywords), ("Creator", Info.Creator), ("Producer", Info.Producer),
        })
        {
            if (value is not null && PdfLiteralString.BytesWithin(value) is var bytes && TooLong(bytes))
            {
                throw LongString(
                    bytes, PdfLiteralString.FormOf(value, bytes), $"The document information {name}",
                    $"Set a shorter Info.{name}", retry: null);
            }
        }

        // In the form ApplyLanguage writes. The clause counts the bytes of the string, not the escapes of a literal.
        var language = Language?.Trim();
        if (!string.IsNullOrEmpty(language) && PdfLiteralString.AsciiOrUnicodeBytes(language) is var languageBytes
            && TooLong(languageBytes))
        {
            throw LongString(
                languageBytes, PdfLiteralString.FormOf(language, languageBytes), "The document Language",
                "Set a shorter Language", retry: null);
        }

        var identifier = PdfLiteralString.TextStringBytes(_outputIntentIdentifier);
        if (TooLong(identifier))
        {
            throw LongString(
                identifier, PdfLiteralString.FormOf(_outputIntentIdentifier, identifier), "The output condition identifier",
                $"Pass a shorter identifier to {_outputIntentSetter}", retry: null);
        }

        if (_outputIntentInfo is { } info && PdfLiteralString.TextStringBytes(info) is var infoBytes && TooLong(infoBytes))
        {
            throw LongString(
                infoBytes, PdfLiteralString.FormOf(info, infoBytes), "The output intent info",
                "Pass a shorter info to SetPdfAOutputIntent", retry: null);
        }

        for (var i = 0; i < _outlineEntries.Count; i++)
        {
            if (_outlineEntries[i].Title is { } title && PdfLiteralString.BytesWithin(title) is var bytes && TooLong(bytes))
            {
                throw LongString(
                    bytes, PdfLiteralString.FormOf(title, bytes),
                    string.Create(CultureInfo.InvariantCulture, $"The title of outline entry {i + 1}, '{NameRules.Quote(title)}',"),
                    "Use a shorter title", EntryStays);
            }
        }

        for (var i = 0; i < _pages.Count; i++)
        {
            if (!_pageAnnotations.TryGetValue(_pages[i], out var links))
                continue;
            for (var k = 0; k < links.Count; k++)
            {
                // A URI is written percent-encoded, so that is the form judged.
                if (links[k]?.Uri is { } uri && Annotations.PdfLinkAnnotation.PercentEncodedLength(uri) is var bytes && TooLong(bytes))
                {
                    throw LongString(
                        bytes, bytes == uri.Length ? "" : ", percent-encoded",
                        string.Create(CultureInfo.InvariantCulture, $"The URI of link {k + 1} on page {i + 1}"),
                        "Use a shorter URI", EntryStays);
                }
            }
        }

        foreach (var field in _formFields)
        {
            if (AcroFormBuilder.OverStringLimit(field) is { } over)
            {
                throw LongString(
                    over.Bytes, over.Form, $"{over.What} of the form field '{NameRules.Quote(field.Name ?? "")}'",
                    $"Use a shorter {over.Noun}", EntryStays);
            }
        }

        if (element is { } found)
        {
            throw LongString(
                found.Bytes, found.Form,
                $"The {found.Name} of the {NameRules.Quote(found.Element.StructType)} structure element{OnPage(found.Element)}",
                $"Set a shorter {found.Name}", retry: null);
        }
    }

    private string OnPage(PdfStructElem element) =>
        element.Page is { } page && ReferenceEquals(page.Owner, this)
            ? string.Create(CultureInfo.InvariantCulture, $" on page {_pages.IndexOf(page) + 1}")
            : "";

    // The strings of a signature dictionary, which only PrepareForSigning writes.
    private void RefuseSignatureStrings(SignaturePlaceholderOptions options)
    {
        if (!PdfALimits.Applies(Conformance))
            return;
        foreach (var (name, value) in new[]
        {
            ("SignerName", options.SignerName), ("Reason", options.Reason),
            ("Location", options.Location), ("ContactInfo", options.ContactInfo),
        })
        {
            if (!string.IsNullOrEmpty(value) && PdfLiteralString.TextStringBytes(value) is var bytes && TooLong(bytes))
            {
                throw LongString(
                    bytes, PdfLiteralString.FormOf(value, bytes), $"The signature {name}", $"Pass a shorter {name}",
                    retry: null);
            }
        }
    }

    private static bool TooLong(long bytes) => bytes > PdfALimits.MaxStringBytes;

    // `form` says why a string has more bytes than characters, or is empty.
    private InvalidOperationException LongString(long bytes, string form, string what, string remedy, string? retry) =>
        Refusal(
            string.Create(CultureInfo.InvariantCulture, $"{what} is {bytes} bytes as written{form}."),
            StringAllows, remedy, retry);

    // Known only once the object graph is built, and before the header is written.
    private void RefuseObjectCount(int objects)
    {
        if (PdfALimits.Applies(Conformance) && objects > MaxIndirectObjects)
        {
            throw PdfALimits.Refusal(
                Conformance,
                string.Create(CultureInfo.InvariantCulture, $"The document needs {objects} indirect objects."),
                string.Create(CultureInfo.InvariantCulture, $"at most {MaxIndirectObjects} indirect objects"),
                "Divide the pages over more than one document",
                " Nothing was written. This document cannot be saved again, so build a new one for either change.");
        }
    }

    /// <summary>
    /// Refuses, under a PDF/A claim, a page boundary with a coordinate beyond the largest real or a
    /// side outside 3 to 14,400 units, as written. <paramref name="what"/> names the input to the
    /// caller.
    /// </summary>
    internal void RefusePageBoundary(PdfRectangle box, string what, string? retry)
    {
        if (!PdfALimits.Applies(Conformance)
            || !double.IsFinite(box.LlX) || !double.IsFinite(box.LlY)
            || !double.IsFinite(box.UrX) || !double.IsFinite(box.UrY))
        {
            return;
        }

        foreach (var (name, value) in new[] { ("llx", box.LlX), ("lly", box.LlY), ("urx", box.UrX), ("ury", box.UrY) })
        {
            if (PdfALimits.RealExceeds(value))
            {
                throw PdfALimits.Refusal(
                    Conformance, $"{what} has a media box with {name} = {PdfALimits.Show(value)}.", RealAllows,
                    "Use a smaller coordinate", retry);
            }
        }

        // A reader takes a side from the difference of two written corners, in either order.
        var width = WrittenSide(box.LlX, box.UrX);
        var height = WrittenSide(box.LlY, box.UrY);
        var small = width < PdfALimits.MinPageSide || height < PdfALimits.MinPageSide;
        var large = width > PdfALimits.MaxPageSide || height > PdfALimits.MaxPageSide;
        if (!small && !large)
            return;

        throw PdfALimits.Refusal(
            Conformance,
            string.Create(CultureInfo.InvariantCulture, $"{what} is {width} by {height} units."),
            string.Create(
                CultureInfo.InvariantCulture,
                $"a page side of {PdfALimits.MinPageSide} to {PdfALimits.MaxPageSide} units"),
            small && large ? "Choose a page size within that range"
            : large ? "Choose a smaller page size"
            : "Choose a larger page size",
            retry);
    }

    // The distance between the two numbers as written. Decimal keeps 103.1 - 100.1 at 3. Far past
    // the page limits a double serves, where decimal subtraction would overflow.
    private static double WrittenSide(double from, double to)
    {
        if (Math.Abs(from) >= 1e15 || Math.Abs(to) >= 1e15)
            return Math.Abs(to - from);

        var a = decimal.Parse(PdfNumberFormat.FormatReal(from), NumberStyles.Float, CultureInfo.InvariantCulture);
        var b = decimal.Parse(PdfNumberFormat.FormatReal(to), NumberStyles.Float, CultureInfo.InvariantCulture);
        return double.Parse(Math.Abs(b - a).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private void RefusePageContent(PdfPage page, string number)
    {
        // A font given to a canvas stays among the page's resources when the page is drawn again or
        // its content is set, so these names are judged apart from what the content holds.
        foreach (var (resourceName, _) in page.PendingStandard14Fonts)
        {
            if (resourceName.Length > NameRules.MaxPdfABytes)
            {
                throw Refusal(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Page {number} has the font resource name '{NameRules.Quote(resourceName)}' of {resourceName.Length} bytes among its resources."),
                    string.Create(CultureInfo.InvariantCulture, $"no name longer than {NameRules.MaxPdfABytes} bytes"),
                    "Use a shorter resource name in a new document",
                    " A font name stays on its page when the page is drawn again.");
            }
        }

        var limits = page.ContentLimits;
        if (limits.RealOperator is { } op)
        {
            throw Refusal(
                $"Page {number} holds the number {limits.Real} in the '{op}' operator.",
                RealAllows, "Draw the page again on a new PdfCanvas with a smaller number", retry: null);
        }

        if (limits.QDepth > PdfALimits.MaxQDepth)
        {
            throw Refusal(
                string.Create(CultureInfo.InvariantCulture, $"Page {number} nests q operators {limits.QDepth} deep."),
                string.Create(CultureInfo.InvariantCulture, $"q and Q to nest at most {PdfALimits.MaxQDepth} deep"),
                "Draw the page again on a new PdfCanvas, calling RestoreState before the next SaveState",
                retry: null);
        }

        if (limits.Name is { } name)
        {
            throw Refusal(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Page {number} has the name '{NameRules.Quote(name)}' of {NameRules.WrittenBytes(name).Length} bytes in the '{limits.NameOperator}' operator."),
                string.Create(CultureInfo.InvariantCulture, $"no name longer than {NameRules.MaxPdfABytes} bytes"),
                "Draw the page again on a new PdfCanvas with a shorter resource name",
                retry: null);
        }

        // The inline resources are written whether or not the canvas was finished.
        if (FirstOverLimit(page.ShadingResources) is { } gradient)
        {
            throw Refusal(
                $"Page {number} has a gradient with the number {PdfALimits.Show(gradient)}.",
                RealAllows, "Use smaller gradient coordinates, radii and colour components",
                " Correct the values in a new document.");
        }

        if (FirstOverLimit(page.ExtGStateResources) is { } opacity)
        {
            throw Refusal(
                $"Page {number} has an opacity of {PdfALimits.Show(opacity)}.",
                RealAllows, "Pass an opacity from 0 to 1", " Correct the value in a new document.");
        }
    }

    // The shadings and graphics states a canvas builds: dictionaries and arrays a few levels deep.
    private static double? FirstOverLimit(PdfObject value)
    {
        switch (value)
        {
            case PdfReal real:
                return PdfALimits.RealExceeds(real.Value) ? real.Value : null;
            case PdfDictionary dictionary:
                foreach (var entry in dictionary.Entries)
                {
                    if (FirstOverLimit(entry.Value) is { } over)
                        return over;
                }

                return null;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (FirstOverLimit(array[i]) is { } over)
                        return over;
                }

                return null;
            default:
                return null;
        }
    }

    private void RefuseLinks(PdfPage page, string number)
    {
        if (!_pageAnnotations.TryGetValue(page, out var links))
            return;

        for (var k = 0; k < links.Count; k++)
        {
            var link = links[k];
            var direct = link is { Uri: null, DestName: null, DestPage: { } target } && IsLinkTargetHere(target);
            if (FailsWhereItIsWritten(link, direct))
                continue;

            var rect = link.Rect;

            var what = string.Create(CultureInfo.InvariantCulture, $"Link {k + 1} on page {number} has");
            RefuseReal(rect.LlX, $"{what} Rect.LlX", "Use a smaller value", EntryStays);
            RefuseReal(rect.LlY, $"{what} Rect.LlY", "Use a smaller value", EntryStays);
            RefuseReal(rect.UrX, $"{what} Rect.UrX", "Use a smaller value", EntryStays);
            RefuseReal(rect.UrY, $"{what} Rect.UrY", "Use a smaller value", EntryStays);
            if (direct)
            {
                RefuseReal(link.DestLeft, $"{what} DestLeft", "Use a smaller value", EntryStays);
                RefuseReal(link.DestTop, $"{what} DestTop", "Use a smaller value", EntryStays);
            }
        }
    }

    // A link with no rectangle, or with a number that is not finite among those that are written, fails in the
    // write with an exception of its own, so the size check and the flag check leave it to the
    // write. DestLeft and DestTop are written only when `writesDestination`: no Uri, no DestName and a
    // destination page of this document.
    private static bool FailsWhereItIsWritten(PdfLinkAnnotation? link, bool writesDestination) =>
        link?.Rect is not { } r
        || !double.IsFinite(r.LlX) || !double.IsFinite(r.LlY) || !double.IsFinite(r.UrX) || !double.IsFinite(r.UrY)
        || (writesDestination && (!double.IsFinite(link.DestLeft) || !double.IsFinite(link.DestTop)));

    // AddPage sets the owner of each page it puts in the list, so no search of the list is needed.
    private bool IsLinkTargetHere(PdfPage target)
    {
        LastLinkCheckSteps++;
        return ReferenceEquals(target.Owner, this);
    }

    // `what` ends before the value: "... has DestTop".
    private void RefuseReal(double value, string what, string remedy, string retry)
    {
        if (PdfALimits.RealExceeds(value))
            throw Refusal($"{what} = {PdfALimits.Show(value)}.", RealAllows, remedy, retry);
    }

    // A caller that cannot save again at all (LimitRetryNote) says that instead.
    private InvalidOperationException Refusal(string what, string allows, string remedy, string? retry) =>
        PdfALimits.Refusal(Conformance, what, allows, remedy, LimitRetryNote ?? retry);
}
