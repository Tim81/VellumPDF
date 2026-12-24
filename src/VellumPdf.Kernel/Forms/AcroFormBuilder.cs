// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Globalization;
using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;

namespace VellumPdf.Forms;

/// <summary>
/// Builds all AcroForm indirect objects and wires them into the catalog and
/// page /Annots arrays. Called once per Save() invocation.
/// </summary>
internal static class AcroFormBuilder
{
    // ── Ff flag bit positions (ISO 32000-2 §12.7.4.2) ──────────────────────
    private const int FfReadOnly = 1;           // bit 1
    private const int FfRequired = 2;           // bit 2
    private const int FfMultiline = 1 << 12;    // bit 13
    private const int FfNoToggleToOff = 1 << 14; // bit 15 (radio: must always have a selection)
    private const int FfRadio = 1 << 15;         // bit 16 (Btn: radio buttons)
    private const int FfPushButton = 1 << 16;    // bit 17 (Btn: push button)
    private const int FfCombo = 1 << 17;         // bit 18 (choice field combo)

    // /F 4 = Print flag — widget is printable
    private const int AnnotFlagPrint = 4;

    // The characters that end a line. ISO 32000 does not say which do in a field value: these are
    // the mandatory breaks of Unicode UAX #14 (classes BK, CR, LF and NL). U+2028 and U+2029 are
    // left out because the appearance font refuses them.
    private static readonly SearchValues<char> LineBreaks = SearchValues.Create("\n\u000B\u000C\r\u0085");

    /// <summary>
    /// Builds all field objects in <paramref name="registry"/>, wires each widget
    /// ref into its page's /Annots, and returns the /AcroForm dictionary to embed
    /// in the catalog (or null when no fields are registered).
    /// </summary>
    internal static PdfDictionary? Build(
        IReadOnlyList<PdfFormField> fields,
        PdfObjectRegistry registry,
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap,
        PdfFontResource helveticaFont,
        PdfConformance claim,
        StructureAnnotationPlan? tagging = null,
        FormFont? formFont = null)
    {
        if (fields.Count == 0)
            return null;

        // The font of /DR /Helv: the caller's form font where a field takes text (#671), and
        // Helvetica otherwise. It is an indirect object, so that /DR and /AP /Resources reference it
        // rather than inlining the same dictionary repeatedly.
        var textFont = formFont is not null && fields.Any(f => DrawnText(f) is not null) ? formFont : null;
        PdfIndirectReference helvFontRef;
        if (textFont is not null)
        {
            helvFontRef = textFont.Write(registry);
        }
        else
        {
            helvFontRef = registry.Reserve();
            registry.SetValue(helvFontRef, helveticaFont.BuildDictionary());
        }

        // Under a claim every font a content stream takes a glyph from is embedded (ISO 19005-2,
        // 6.2.11.4.1; ISO 14289-1, 7.21.4.1). The button marks are then paths and an empty value
        // selects no font (#671). The same holds where the caller gave a form font. Otherwise the
        // file keeps its bytes.
        var embeddedOnly = claim != PdfConformance.None || formFont is not null;

        // ZapfDingbats for the button marks, without a claim and a form font only.
        PdfIndirectReference? zadbFontRef = null;
        if (!embeddedOnly)
        {
            var zadbFontResource = new PdfFontResource(Standard14.ZapfDingbats, "ZaDb");
            zadbFontRef = registry.Reserve();
            registry.SetValue(zadbFontRef, zadbFontResource.BuildDictionary());
        }

        // Accumulate field refs for /AcroForm /Fields
        var fieldRefs = new List<PdfIndirectReference>(fields.Count);

        foreach (var field in fields)
        {
            ValidateFontSize(field.Options.FontSize, field.Name);

            switch (field)
            {
                case PdfFormField.RadioGroupField rg:
                    {
                        // Radio group: one field ref (no widget annotation on its own page),
                        // kid widget refs go onto their respective pages.
                        // The list is the caller's and can change, so it is read once. It is read by
                        // enumerating it: a collection expression would use the Count and CopyTo of a
                        // list that implements ICollection, which need not agree with its items.
                        var read = new List<RadioOption>();
                        foreach (var option in rg.RadioOptions)
                            read.Add(option);
                        RadioOption[] options = [.. read];
                        var fieldRef = BuildRadioGroupField(rg, options, claim, registry, zadbFontRef, pageRefMap);
                        fieldRefs.Add(fieldRef);
                        // Note: kid widgets are added to their pages inside BuildRadioGroupField.
                        if (tagging is not null && registry.Peek(fieldRef) is PdfDictionary groupDict
                            && groupDict.Get(new PdfName("Kids")) is PdfArray kidWidgets)
                        {
                            for (var i = 0; i < options.Length; i++)
                                tagging.TagWidget(registry, rg.Name, options[i].ExportValue, (PdfIndirectReference)kidWidgets[i]);
                        }

                        break;
                    }

                default:
                    {
                        pageRefMap.TryGetValue(field.Page, out var pageRef);

                        PdfIndirectReference widgetRef = field switch
                        {
                            PdfFormField.TextField tf => BuildTextField(tf, registry, helvFontRef, pageRef, embeddedOnly, textFont),
                            PdfFormField.CheckBoxField cb => BuildCheckBoxField(cb, registry, helvFontRef, zadbFontRef, pageRef),
                            PdfFormField.ChoiceField ch => BuildChoiceField(ch, registry, helvFontRef, pageRef, embeddedOnly, textFont),
                            PdfFormField.PushButtonField pb => BuildPushButtonField(pb, registry, helvFontRef, pageRef, claim, embeddedOnly, textFont),
                            _ => throw new InvalidOperationException("Unknown field type"),
                        };

                        fieldRefs.Add(widgetRef);
                        // Only this document's pages: adding to another document's page would reach its file.
                        if (pageRef is not null)
                            field.Page.AddAnnotation(widgetRef);
                        tagging?.TagWidget(registry, field.Name, null, widgetRef);
                        break;
                    }
            }
        }

        // Build /AcroForm /DR /Font dict
        var drFontDict = new PdfDictionary()
            .Set(new PdfName("Helv"), helvFontRef);
        if (zadbFontRef is not null)
            drFontDict.Set(new PdfName("ZaDb"), zadbFontRef);

        var drDict = new PdfDictionary()
            .Set(PdfName.Font, drFontDict);

        var fieldsArray = new PdfArray(fieldRefs.Cast<PdfObject>());

        return new PdfDictionary()
            .Set(new PdfName("Fields"), fieldsArray)
            .Set(new PdfName("NeedAppearances"), PdfBoolean.False)
            .Set(new PdfName("DR"), drDict)
            .Set(new PdfName("DA"), new PdfLiteralString("/Helv 0 Tf 0 g"u8.ToArray()));
    }

    // ── What a PDF/A save judges ─────────────────────────────────────────────

    /// <summary>
    /// The first number this field would write beyond the largest real of ISO 19005-2, 6.1.13, with
    /// the words that name it, or null. A field the builder refuses for another reason is left to
    /// the builder, so that refusal keeps its exception.
    /// </summary>
    internal static (string What, double Value)? OverLimit(PdfFormField field, FormFont? textFont)
    {
        if (!double.IsFinite(field.Options.FontSize))
            return null;

        switch (field)
        {
            case PdfFormField.RadioGroupField group:
                (string, double)? first = null;
                foreach (var option in group.RadioOptions)
                {
                    if (string.IsNullOrEmpty(option.ExportValue) || !IsFinite(option.Rect))
                        return null;
                    double w = Math.Abs(option.Rect.Width), h = Math.Abs(option.Rect.Height);
                    first ??= OverLimit(option.Rect, w, h)
                        ?? Size("font size", RadioSize(field.Options.FontSize, w, h), appearance: true);
                }

                return first;

            default:
                var rect = field.Rect;
                if (!IsFinite(rect))
                    return null;
                double width = Math.Abs(rect.Width), height = Math.Abs(rect.Height);
                var size = field.Options.FontSize;
                var (text, drawn) = field switch
                {
                    PdfFormField.TextField t => (t.Value, TextSize(size, t.Value, width, height, TextInset, textFont)),
                    PdfFormField.ChoiceField c => Choice(c, size, width, height, textFont),
                    // Under a claim an empty caption selects no font, so no size is drawn (#671).
                    PdfFormField.PushButtonField b =>
                        (b.Caption, string.IsNullOrEmpty(b.Caption)
                            ? 0
                            : TextSize(size, b.Caption, width, height, CaptionInset, textFont)),
                    _ => (null, CheckSize(size, width, height)),
                };
                if (text is not null && !IsDrawable(text))
                    return null;
                return OverLimit(rect, width, height)
                    // /DA holds the size of a text or choice field as given, inside a string.
                    ?? (field is PdfFormField.TextField or PdfFormField.ChoiceField
                        ? Size("FontSize", size, appearance: true)
                        : null)
                    ?? Size("font size", drawn, appearance: true);
        }
    }

    private static (string?, double) Choice(
        PdfFormField.ChoiceField field, double size, double w, double h, FormFont? textFont)
    {
        var shown = field.Selected ?? (field.ChoiceOptions.Count > 0 ? field.ChoiceOptions[0] : null)
            ?? string.Empty;
        return (shown, TextSize(size, shown, w, h, TextInset, textFont));
    }

    /// <summary>
    /// The first string this field would write over the 32,767 bytes of ISO 19005-2, 6.1.13, with the words that
    /// name it, or null. A field the builder refuses for another reason is left to the builder.
    /// </summary>
    internal static (string What, string Noun, long Bytes, string Form)? OverStringLimit(PdfFormField field)
    {
        if (!double.IsFinite(field.Options.FontSize))
            return null;

        if (field is PdfFormField.RadioGroupField group)
        {
            foreach (var option in group.RadioOptions)
            {
                if (string.IsNullOrEmpty(option.ExportValue) || !IsFinite(option.Rect))
                    return null;
            }

            if (Long("The name", "name", field.Name) is { } longName)
                return longName;
            for (var i = 0; i < group.RadioOptions.Count; i++)
            {
                var value = group.RadioOptions[i].ExportValue;
                if (TooLong(value))
                {
                    return Long(
                        string.Create(CultureInfo.InvariantCulture, $"The export value of button {i + 1}"), "export value", value);
                }
            }

            return null;
        }

        if (!IsFinite(field.Rect))
            return null;

        var found = Long("The name", "name", field.Name) ?? field switch
        {
            PdfFormField.TextField t => Long("The value", "value", t.Value),
            PdfFormField.ChoiceField c => Long("The selected value", "selected value", c.Selected) ?? LongChoice(c),
            PdfFormField.PushButtonField b => Long("The caption", "caption", b.Caption),
            _ => null,
        };
        if (found is null)
            return null;

        // Asked only now, because it reads the whole value into a new string.
        var drawn = field switch
        {
            PdfFormField.TextField t => t.Value,
            PdfFormField.ChoiceField c => c.Selected ?? (c.ChoiceOptions.Count > 0 ? c.ChoiceOptions[0] : null),
            PdfFormField.PushButtonField b => b.Caption,
            _ => null,
        };
        return drawn is not null && !IsDrawable(drawn) ? null : found;

        static bool TooLong(string? value) =>
            value is not null && PdfLiteralString.TextStringBytes(value) > PdfALimits.MaxStringBytes;

        static (string, string, long, string)? Long(string what, string noun, string? value)
        {
            if (value is null || !TooLong(value))
                return null;
            var bytes = PdfLiteralString.TextStringBytes(value);
            return (what, noun, bytes, PdfLiteralString.FormOf(value, bytes));
        }

        static (string, string, long, string)? LongChoice(PdfFormField.ChoiceField choice)
        {
            for (var i = 0; i < choice.ChoiceOptions.Count; i++)
            {
                if (TooLong(choice.ChoiceOptions[i]))
                {
                    return Long(
                        string.Create(CultureInfo.InvariantCulture, $"Choice {i + 1}"), "choice", choice.ChoiceOptions[i]);
                }
            }

            return null;
        }
    }

    private static bool IsDrawable(string value)
    {
        try
        {
            EscapePdfString(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsFinite(PdfRectangle? rect) =>
        rect is not null && double.IsFinite(rect.LlX) && double.IsFinite(rect.LlY)
        && double.IsFinite(rect.UrX) && double.IsFinite(rect.UrY)
        && double.IsFinite(rect.Width) && double.IsFinite(rect.Height);

    private static (string, double)? OverLimit(PdfRectangle rect, double w, double h) =>
        Size("Rect.LlX", rect.LlX) ?? Size("Rect.LlY", rect.LlY)
        ?? Size("Rect.UrX", rect.UrX) ?? Size("Rect.UrY", rect.UrY)
        ?? Size("rectangle width", w) ?? Size("rectangle height", h);

    private static (string, double)? Size(string what, double value, bool appearance = false) =>
        PdfALimits.RealExceeds(value, appearance) ? (what, value) : null;

    // ── Text field ──────────────────────────────────────────────────────────

    private static PdfIndirectReference BuildTextField(
        PdfFormField.TextField field,
        PdfObjectRegistry registry,
        PdfIndirectReference helvFontRef,
        PdfIndirectReference? pageRef,
        bool embeddedOnly,
        FormFont? textFont)
    {
        var opts = field.Options;
        var rect = field.Rect;
        double w = Math.Abs(rect.Width);
        double h = Math.Abs(rect.Height);
        double sz = opts.FontSize;

        // Build appearance stream
        var drawsText = !embeddedOnly || field.Value.Length > 0;
        var apContent = BuildTextAppearanceContent(
            field.Value, TextSize(sz, field.Value, w, h, TextInset, textFont), w, h, drawsText);
        var apStream = BuildTextFormXObjectStream(apContent, w, h, helvFontRef, drawsText);
        var apRef = registry.Reserve();
        registry.SetValue(apRef, apStream);

        // Compute /Ff flags
        var ff = 0;
        if (opts.ReadOnly) ff |= FfReadOnly;
        if (opts.Required) ff |= FfRequired;
        // A field with Multiline clear holds a single line (ISO 32000-2, Table 231), so a value
        // with a break sets the flag. The caller's options object may serve other fields and stays
        // as it is.
        if (opts.Multiline || field.Value.AsSpan().ContainsAny(LineBreaks)) ff |= FfMultiline;

        var da = BuildDa(sz);

        var dict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Annot"))
            .Set(PdfName.Subtype, new PdfName("Widget"))
            .Set(new PdfName("FT"), new PdfName("Tx"))
            .Set(new PdfName("T"), TextString(field.Name))
            .Set(new PdfName("Rect"), rect.ToArray())
            .Set(new PdfName("V"), TextString(field.Value))
            .Set(new PdfName("DA"), da)
            .Set(new PdfName("F"), new PdfInteger(AnnotFlagPrint))
            .Set(new PdfName("MK"), BuildMk())
            .Set(new PdfName("AP"), BuildApN(apRef))
            .Set(new PdfName("Ff"), new PdfInteger(ff));

        if (pageRef is not null)
            dict.Set(new PdfName("P"), pageRef);

        SetDescription(dict, opts);

        var widgetRef = registry.Reserve();
        registry.SetValue(widgetRef, dict);
        return widgetRef;
    }

    // ── Checkbox field ──────────────────────────────────────────────────────

    private static PdfIndirectReference BuildCheckBoxField(
        PdfFormField.CheckBoxField field,
        PdfObjectRegistry registry,
        PdfIndirectReference helvFontRef,
        PdfIndirectReference? zadbFontRef,
        PdfIndirectReference? pageRef)
    {
        var opts = field.Options;
        var rect = field.Rect;
        double w = Math.Abs(rect.Width);
        double h = Math.Abs(rect.Height);
        double sz = opts.FontSize;

        // /Yes appearance: ZapfDingbats char 0x34 (decimal 52) = '4' which renders as ✔, or under a
        // claim a path of that mark.
        var yesStream = zadbFontRef is null
            ? BuildFormXObjectStreamNoFont(BuildCheckMarkPathContent(CheckSize(sz, w, h), w, h), w, h)
            : BuildFormXObjectStreamWithZaDb(BuildCheckAppearanceContent(CheckSize(sz, w, h), w, h), w, h, zadbFontRef);
        var yesRef = registry.Reserve();
        registry.SetValue(yesRef, yesStream);

        // /Off appearance: empty stream
        var offContent = Array.Empty<byte>();
        var offStream = BuildFormXObjectStreamNoFont(offContent, w, h);
        var offRef = registry.Reserve();
        registry.SetValue(offRef, offStream);

        var apNDict = new PdfDictionary()
            .Set(new PdfName("Yes"), yesRef)
            .Set(new PdfName("Off"), offRef);

        var ap = new PdfDictionary()
            .Set(PdfName.N, apNDict);

        var ff = 0;
        if (opts.ReadOnly) ff |= FfReadOnly;
        if (opts.Required) ff |= FfRequired;

        var valueName = field.CheckedState ? "Yes" : "Off";

        var mk = new PdfDictionary()
            .Set(new PdfName("CA"), TextString("4"));

        var dict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Annot"))
            .Set(PdfName.Subtype, new PdfName("Widget"))
            .Set(new PdfName("FT"), new PdfName("Btn"))
            .Set(new PdfName("T"), TextString(field.Name))
            .Set(new PdfName("Rect"), rect.ToArray())
            .Set(new PdfName("V"), new PdfName(valueName))
            .Set(new PdfName("AS"), new PdfName(valueName))
            .Set(new PdfName("MK"), mk)
            .Set(new PdfName("AP"), ap)
            .Set(new PdfName("F"), new PdfInteger(AnnotFlagPrint))
            .Set(new PdfName("Ff"), new PdfInteger(ff));

        if (pageRef is not null)
            dict.Set(new PdfName("P"), pageRef);

        SetDescription(dict, opts);

        var widgetRef = registry.Reserve();
        registry.SetValue(widgetRef, dict);
        return widgetRef;
    }

    // ── Choice (dropdown / listbox) field ───────────────────────────────────

    private static PdfIndirectReference BuildChoiceField(
        PdfFormField.ChoiceField field,
        PdfObjectRegistry registry,
        PdfIndirectReference helvFontRef,
        PdfIndirectReference? pageRef,
        bool embeddedOnly,
        FormFont? textFont)
    {
        var opts = field.Options;
        var rect = field.Rect;
        double w = Math.Abs(rect.Width);
        double h = Math.Abs(rect.Height);
        double sz = opts.FontSize;

        // No option and no selection: V stays absent (its default is null, "no item selected", ISO 32000-2, 12.7.5.4)
        // and the appearance is empty.
        var selectedValue = field.Selected ?? (field.ChoiceOptions.Count > 0 ? field.ChoiceOptions[0] : null);

        // Build appearance stream (same as text field — shows selected value)
        var shown = selectedValue ?? string.Empty;
        var drawsText = !embeddedOnly || shown.Length > 0;
        var apContent = BuildTextAppearanceContent(shown, TextSize(sz, shown, w, h, TextInset, textFont), w, h, drawsText);
        var apStream = BuildTextFormXObjectStream(apContent, w, h, helvFontRef, drawsText);
        var apRef = registry.Reserve();
        registry.SetValue(apRef, apStream);

        // /Opt array: each element is a PDF text string
        var optArray = new PdfArray();
        foreach (var opt in field.ChoiceOptions)
            optArray.Add(TextString(opt));

        var ff = 0;
        if (opts.ReadOnly) ff |= FfReadOnly;
        if (opts.Required) ff |= FfRequired;
        if (field.Combo) ff |= FfCombo;

        var da = BuildDa(sz);

        var dict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Annot"))
            .Set(PdfName.Subtype, new PdfName("Widget"))
            .Set(new PdfName("FT"), new PdfName("Ch"))
            .Set(new PdfName("T"), TextString(field.Name))
            .Set(new PdfName("Rect"), rect.ToArray())
            .Set(new PdfName("Ff"), new PdfInteger(ff))
            .Set(new PdfName("Opt"), optArray);

        // Set here, not at the end, so a field with a value keeps the key order it had.
        if (selectedValue is not null)
            dict.Set(new PdfName("V"), TextString(selectedValue));

        dict.Set(new PdfName("DA"), da)
            .Set(new PdfName("F"), new PdfInteger(AnnotFlagPrint))
            .Set(new PdfName("MK"), BuildMk())
            .Set(new PdfName("AP"), BuildApN(apRef));

        if (pageRef is not null)
            dict.Set(new PdfName("P"), pageRef);

        SetDescription(dict, opts);

        var widgetRef = registry.Reserve();
        registry.SetValue(widgetRef, dict);
        return widgetRef;
    }

    // ── Radio button group field ────────────────────────────────────────────

    private static PdfIndirectReference BuildRadioGroupField(
        PdfFormField.RadioGroupField field,
        RadioOption[] options,
        PdfConformance claim,
        PdfObjectRegistry registry,
        PdfIndirectReference? zadbFontRef,
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap)
    {
        var opts = field.Options;

        // Reserve the parent field ref so kids can reference it via /Parent.
        var fieldRef = registry.Reserve();

        foreach (var option in options)
            ArgumentException.ThrowIfNullOrEmpty(option.ExportValue, "value");

        // With /Opt each on state is named by its button's position, and /Opt holds the export values
        // (ISO 32000-2, Table 230). The selected button is then the first with the selected value.
        var numbered = NeedsOpt(options, claim);
        var selected = numbered
            ? Array.FindIndex(options, o => string.Equals(o.ExportValue, field.SelectedExportValue, StringComparison.Ordinal))
            : -1;
        var valueName = !numbered ? field.SelectedExportValue ?? "Off"
            : selected < 0 ? "Off"
            : selected.ToString(CultureInfo.InvariantCulture);

        // NoToggleToOff says exactly one button shall be on at all times (ISO 32000-2, Table 229), so a group
        // with none on leaves it clear.
        var noneOn = numbered ? selected < 0 : field.SelectedExportValue is null;
        var ff = noneOn ? FfRadio : FfRadio | FfNoToggleToOff;
        if (opts.ReadOnly) ff |= FfReadOnly;
        if (opts.Required) ff |= FfRequired;

        // Build each kid widget annotation.
        var kidRefs = new List<PdfIndirectReference>(options.Length);
        for (var i = 0; i < options.Length; i++)
        {
            var option = options[i];
            var onState = numbered ? i.ToString(CultureInfo.InvariantCulture) : option.ExportValue;
            var rect = option.Rect;
            double w = Math.Abs(rect.Width);
            double h = Math.Abs(rect.Height);

            // On-state appearance: filled radio dot using ZapfDingbats 'l' (lowercase L = bullet), or
            // under a claim a path of that dot.
            var onStream = zadbFontRef is null
                ? BuildFormXObjectStreamNoFont(BuildRadioDotPathContent(opts.FontSize, w, h), w, h)
                : BuildFormXObjectStreamWithZaDb(BuildRadioOnAppearanceContent(opts.FontSize, w, h), w, h, zadbFontRef);
            var onApRef = registry.Reserve();
            registry.SetValue(onApRef, onStream);

            // Off-state appearance: empty stream.
            var offStream = BuildFormXObjectStreamNoFont([], w, h);
            var offApRef = registry.Reserve();
            registry.SetValue(offApRef, offStream);

            // /AP /N dict keyed by the on state and /Off.
            var apNDict = new PdfDictionary()
                .Set(new PdfName(onState), onApRef)
                .Set(new PdfName("Off"), offApRef);

            var ap = new PdfDictionary()
                .Set(PdfName.N, apNDict);

            // /AS is the on state if this kid is selected, otherwise /Off.
            var isOn = numbered
                ? i == selected
                : string.Equals(option.ExportValue, field.SelectedExportValue, StringComparison.Ordinal);
            var asName = isOn ? onState : "Off";

            var mk = new PdfDictionary()
                .Set(new PdfName("CA"), TextString("l"));

            pageRefMap.TryGetValue(option.Page, out var kidPageRef);

            var kidDict = new PdfDictionary()
                .Set(PdfName.Type, new PdfName("Annot"))
                .Set(PdfName.Subtype, new PdfName("Widget"))
                .Set(new PdfName("Parent"), fieldRef)
                .Set(new PdfName("Rect"), rect.ToArray())
                .Set(new PdfName("F"), new PdfInteger(AnnotFlagPrint))
                .Set(new PdfName("AP"), ap)
                .Set(new PdfName("AS"), new PdfName(asName))
                .Set(new PdfName("MK"), mk);

            if (kidPageRef is not null)
                kidDict.Set(new PdfName("P"), kidPageRef);

            var kidRef = registry.Reserve();
            registry.SetValue(kidRef, kidDict);
            kidRefs.Add(kidRef);

            // Each kid widget annotation goes into its own page's /Annots.
            if (kidPageRef is not null)
                option.Page.AddAnnotation(kidRef);
        }

        var kidsArray = new PdfArray(kidRefs.Cast<PdfObject>());

        // The parent field dict has no /Rect (it is a non-terminal field node).
        var fieldDict = new PdfDictionary()
            .Set(new PdfName("FT"), new PdfName("Btn"))
            .Set(new PdfName("T"), TextString(field.Name))
            .Set(new PdfName("Ff"), new PdfInteger(ff))
            .Set(new PdfName("V"), new PdfName(valueName));

        // DA is an entry of fields that contain variable text, and the string includes at least a Tf
        // operator (ISO 32000-2, 12.7.4.3). A radio group shows no text, so without ZapfDingbats it
        // has no DA, as a check box has none.
        if (zadbFontRef is not null)
            fieldDict.Set(new PdfName("DA"), new PdfLiteralString("/ZaDb 0 Tf 0 g"u8.ToArray()));

        fieldDict.Set(new PdfName("Kids"), kidsArray);

        if (numbered)
            fieldDict.Set(new PdfName("Opt"), new PdfArray(options.Select(o => (PdfObject)TextString(o.ExportValue))));

        SetDescription(fieldDict, opts);
        registry.SetValue(fieldRef, fieldDict);
        return fieldRef;
    }

    // A name is bytes and holds no null (ISO 32000-2, 7.3.5), and PdfName writes a character above
    // U+00FF as another byte. PDF/A-2 also limits a name to 127 bytes (ISO 19005-2, 6.1.13). Under
    // that length each character left here is one byte.
    private static bool NeedsOpt(RadioOption[] options, PdfConformance claim)
    {
        var limited = claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;
        return options.Any(o => o.ExportValue.AsSpan().ContainsAnyExceptInRange('\u0001', '\u00FF')
            || (limited && o.ExportValue.Length > NameRules.MaxPdfABytes));
    }

    // ── Push button field ────────────────────────────────────────────────────

    private static PdfIndirectReference BuildPushButtonField(
        PdfFormField.PushButtonField field,
        PdfObjectRegistry registry,
        PdfIndirectReference helvFontRef,
        PdfIndirectReference? pageRef,
        PdfConformance claim,
        bool embeddedOnly,
        FormFont? textFont)
    {
        var opts = field.Options;
        var rect = field.Rect;
        double w = Math.Abs(rect.Width);
        double h = Math.Abs(rect.Height);
        double sz = opts.FontSize;

        // Appearance: grey background + border + centred caption text.
        var drawsText = !embeddedOnly || field.Caption.Length > 0;
        var apContent = BuildPushButtonAppearanceContent(
            field.Caption, TextSize(sz, field.Caption, w, h, CaptionInset, textFont), w, h, drawsText);
        var apStream = BuildTextFormXObjectStream(apContent, w, h, helvFontRef, drawsText);
        var apRef = registry.Reserve();
        registry.SetValue(apRef, apStream);

        var ff = FfPushButton;
        if (opts.ReadOnly) ff |= FfReadOnly;

        var mk = new PdfDictionary()
            .Set(new PdfName("CA"), TextString(field.Caption))
            .Set(new PdfName("BG"), new PdfArray([new PdfReal(0.8), new PdfReal(0.8), new PdfReal(0.8)]))
            .Set(new PdfName("BC"), new PdfArray([new PdfReal(0), new PdfReal(0), new PdfReal(0)]));

        var dict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Annot"))
            .Set(PdfName.Subtype, new PdfName("Widget"))
            .Set(new PdfName("FT"), new PdfName("Btn"))
            .Set(new PdfName("Ff"), new PdfInteger(ff))
            .Set(new PdfName("T"), TextString(field.Name))
            .Set(new PdfName("Rect"), rect.ToArray())
            .Set(new PdfName("F"), new PdfInteger(AnnotFlagPrint))
            .Set(new PdfName("MK"), mk);

        // ISO 19005-2, 6.3.3: a widget whose FT is Btn has a subdictionary as N. A push button has
        // one appearance, held as the state Off. Without a PDF/A claim N stays the stream (#776).
        if (claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a)
        {
            var off = new PdfName("Off");
            dict.Set(new PdfName("AP"), new PdfDictionary().Set(PdfName.N, new PdfDictionary().Set(off, apRef)))
                .Set(new PdfName("AS"), off);
        }
        else
        {
            dict.Set(new PdfName("AP"), BuildApN(apRef));
        }

        if (pageRef is not null)
            dict.Set(new PdfName("P"), pageRef);

        SetDescription(dict, opts);

        var widgetRef = registry.Reserve();
        registry.SetValue(widgetRef, dict);
        return widgetRef;
    }

    // Set after the other keys, so a field without one keeps its bytes. A radio group has one, on
    // the parent: veraPDF reports 7.18.1 for a description held on the buttons only.
    private static void SetDescription(PdfDictionary field, FormFieldOptions options)
    {
        if (options.Description is { } description)
            field.Set(new PdfName("TU"), TextString(description));
    }

    // ── Appearance-stream helpers ────────────────────────────────────────────

    /// <summary>
    /// Builds the on-state appearance content for a radio button kid widget.
    /// Uses ZapfDingbats 'l' (lowercase L = bullet/filled circle symbol).
    /// </summary>
    private static byte[] BuildRadioOnAppearanceContent(double fontSize, double w, double h)
    {
        var sz = RadioSize(fontSize, w, h);
        var (x, baselineY) = MarkOrigin(sz, w, h);

        var sb = new StringBuilder();
        sb.Append("q\n");
        sb.Append("BT\n");
        sb.Append($"/ZaDb {Num(sz)} Tf\n");
        sb.Append("0 g\n");
        sb.Append($"{Num(x)} {Num(baselineY)} Td\n");
        sb.Append("(l) Tj\n");
        sb.Append("ET\n");
        sb.Append("Q\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds the normal-state appearance content for a push button widget.
    /// Draws a grey background, a black border, and the caption centred using Helvetica.
    /// </summary>
    private static byte[] BuildPushButtonAppearanceContent(
        string caption, double fontSize, double w, double h, bool drawsText)
    {
        var baselineY = (h - fontSize) / 2.0;
        if (baselineY < 1.0) baselineY = 1.0;

        var sb = new StringBuilder();
        // Grey background
        sb.Append("q\n");
        sb.Append("0.8 0.8 0.8 rg\n");
        sb.Append($"{Num(0)} {Num(0)} {Num(w)} {Num(h)} re f\n");
        // Black border
        sb.Append("0 0 0 RG\n");
        sb.Append("1 w\n");
        sb.Append($"{Num(0.5)} {Num(0.5)} {Num(w - 1)} {Num(h - 1)} re S\n");
        // Caption text
        if (drawsText)
        {
            sb.Append("BT\n");
            sb.Append($"/Helv {Num(fontSize)} Tf\n");
            sb.Append("0 g\n");
            sb.Append($"{Num(4.0)} {Num(baselineY)} Td\n");
            sb.Append('(');
            sb.Append(EscapePdfString(caption));
            sb.Append(") Tj\n");
            sb.Append("ET\n");
        }

        sb.Append("Q\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds the content-stream bytes for a text or choice field appearance.
    /// Draws an optional background, border, then the value text.
    /// </summary>
    private static byte[] BuildTextAppearanceContent(
        string value, double fontSize, double w, double h, bool drawsText)
    {
        // Baseline: roughly 1/5 from bottom inside the field
        var baselineY = (h - fontSize) / 2.0;
        if (baselineY < 1.0) baselineY = 1.0;

        var sb = new StringBuilder();
        // Background + border
        sb.Append("q\n");
        sb.Append("1 1 1 rg\n");                          // white fill
        sb.Append($"{Num(0)} {Num(0)} {Num(w)} {Num(h)} re f\n");
        sb.Append("0 0 0 RG\n");                           // black stroke
        sb.Append("0.5 w\n");
        sb.Append($"{Num(0)} {Num(0)} {Num(w)} {Num(h)} re S\n");
        // Text
        sb.Append("/Tx BMC\n");
        sb.Append("q\n");
        if (drawsText)
        {
            sb.Append("BT\n");
            sb.Append($"/Helv {Num(fontSize)} Tf\n");
            sb.Append("0 g\n");
            sb.Append($"{Num(2.0)} {Num(baselineY)} Td\n");
            sb.Append('(');
            sb.Append(EscapePdfString(value));
            sb.Append(") Tj\n");
            sb.Append("ET\n");
        }

        sb.Append("Q\n");
        sb.Append("EMC\n");
        sb.Append("Q\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds the /Yes checkbox appearance content using ZapfDingbats char '4' (✔).
    /// </summary>
    private static byte[] BuildCheckAppearanceContent(double fontSize, double w, double h)
    {
        var (x, baselineY) = MarkOrigin(fontSize, w, h);

        var sb = new StringBuilder();
        sb.Append("q\n");
        sb.Append("BT\n");
        sb.Append($"/ZaDb {Num(fontSize)} Tf\n");
        sb.Append("0 g\n");
        sb.Append($"{Num(x)} {Num(baselineY)} Td\n");
        sb.Append("(4) Tj\n");
        sb.Append("ET\n");
        sb.Append("Q\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    private static double RadioSize(double fontSize, double w, double h) =>
        fontSize > 0 && !IsWrittenAsZero(fontSize) ? fontSize : Math.Min(w, h) * 0.8;

    // The point at which a button mark of the given size starts, as the text position of its glyph.
    private static (double X, double BaselineY) MarkOrigin(double size, double w, double h)
    {
        var baselineY = (h - size) / 2.0;
        if (baselineY < 1.0) baselineY = 1.0;
        var x = (w - size * 0.6) / 2.0;
        if (x < 1.0) x = 1.0;
        return (x, baselineY);
    }

    // The check mark as a path, from the same origin and about the same extent as the ZapfDingbats
    // character 4 (a20, width 846/1000) has at this size. Each corner is in units of the size.
    private static readonly (double X, double Y)[] CheckMarkCorners =
    [
        (0.035, 0.345), (0.180, 0.430), (0.310, 0.225), (0.770, 0.690), (0.815, 0.645), (0.335, 0.000),
    ];

    private static byte[] BuildCheckMarkPathContent(double size, double w, double h)
    {
        var (x, y) = MarkOrigin(size, w, h);

        var sb = new StringBuilder();
        sb.Append("q\n");
        sb.Append("0 g\n");
        for (var i = 0; i < CheckMarkCorners.Length; i++)
        {
            var (cx, cy) = CheckMarkCorners[i];
            sb.Append($"{Num(x + cx * size)} {Num(y + cy * size)} {(i == 0 ? "m" : "l")}\n");
        }

        sb.Append("h\n");
        sb.Append("f\n");
        sb.Append("Q\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    // The radio dot as four Bezier curves, placed and sized as the ZapfDingbats character l
    // (a71, width 791/1000) is at this size.
    private static byte[] BuildRadioDotPathContent(double fontSize, double w, double h)
    {
        var size = RadioSize(fontSize, w, h);
        var (x, y) = MarkOrigin(size, w, h);
        var cx = x + 0.396 * size;
        var cy = y + 0.347 * size;
        var r = 0.361 * size;
        var k = r * 0.5523; // the control distance of a quarter circle

        var sb = new StringBuilder();
        sb.Append("q\n");
        sb.Append("0 g\n");
        sb.Append($"{Num(cx + r)} {Num(cy)} m\n");
        sb.Append($"{Num(cx + r)} {Num(cy + k)} {Num(cx + k)} {Num(cy + r)} {Num(cx)} {Num(cy + r)} c\n");
        sb.Append($"{Num(cx - k)} {Num(cy + r)} {Num(cx - r)} {Num(cy + k)} {Num(cx - r)} {Num(cy)} c\n");
        sb.Append($"{Num(cx - r)} {Num(cy - k)} {Num(cx - k)} {Num(cy - r)} {Num(cx)} {Num(cy - r)} c\n");
        sb.Append($"{Num(cx + k)} {Num(cy - r)} {Num(cx + r)} {Num(cy - k)} {Num(cx + r)} {Num(cy)} c\n");
        sb.Append("f\n");
        sb.Append("Q\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    // A stream that shows no text takes no font (#671).
    private static PdfStream BuildTextFormXObjectStream(
        byte[] content, double w, double h, PdfIndirectReference helvFontRef, bool drawsText) =>
        drawsText
            ? BuildFormXObjectStream(content, w, h, helvFontRef)
            : BuildFormXObjectStreamNoFont(content, w, h);

    /// <summary>
    /// Builds a Form XObject stream with /Helv in its /Resources /Font.
    /// </summary>
    private static PdfStream BuildFormXObjectStream(byte[] content, double w, double h, PdfIndirectReference helvFontRef)
    {
        var stream = new PdfStream(content);
        var fontDict = new PdfDictionary()
            .Set(new PdfName("Helv"), helvFontRef);
        var resources = new PdfDictionary()
            .Set(PdfName.Font, fontDict);

        stream.Dictionary
            .Set(PdfName.Type, new PdfName("XObject"))
            .Set(PdfName.Subtype, new PdfName("Form"))
            .Set(new PdfName("BBox"), BBoxArray(w, h))
            .Set(new PdfName("Resources"), resources);

        return stream;
    }

    /// <summary>
    /// Builds a Form XObject stream with /ZaDb in its /Resources /Font (checkbox /Yes).
    /// </summary>
    private static PdfStream BuildFormXObjectStreamWithZaDb(byte[] content, double w, double h, PdfIndirectReference zadbFontRef)
    {
        var stream = new PdfStream(content);
        var fontDict = new PdfDictionary()
            .Set(new PdfName("ZaDb"), zadbFontRef);
        var resources = new PdfDictionary()
            .Set(PdfName.Font, fontDict);

        stream.Dictionary
            .Set(PdfName.Type, new PdfName("XObject"))
            .Set(PdfName.Subtype, new PdfName("Form"))
            .Set(new PdfName("BBox"), BBoxArray(w, h))
            .Set(new PdfName("Resources"), resources);

        return stream;
    }

    /// <summary>
    /// Builds a Form XObject stream with no font resources: an off state, and under a claim a button
    /// mark drawn as a path or an appearance that shows no text.
    /// </summary>
    private static PdfStream BuildFormXObjectStreamNoFont(byte[] content, double w, double h)
    {
        var stream = new PdfStream(content);
        var resources = new PdfDictionary();

        stream.Dictionary
            .Set(PdfName.Type, new PdfName("XObject"))
            .Set(PdfName.Subtype, new PdfName("Form"))
            .Set(new PdfName("BBox"), BBoxArray(w, h))
            .Set(new PdfName("Resources"), resources);

        return stream;
    }

    // ── Appearance sizes ─────────────────────────────────────────────────────

    // The x offsets at which a text field or choice, and a push button, start their text.
    private const double TextInset = 2;
    private const double CaptionInset = 4;

    private static bool IsDrawnAsSpace(char c) => c is < ' ' or (>= '\u007F' and <= '\u009F');

    /// <summary>
    /// What the appearance of a field that takes text shows, or <see langword="null"/> for a check
    /// box and a radio group. An empty string is a field with nothing to show.
    /// </summary>
    internal static (string What, string Name, string Text)? DrawnText(PdfFormField field) => field switch
    {
        PdfFormField.TextField text => ("The text field", text.Name, text.Value),
        PdfFormField.ChoiceField choice => (
            "The choice field",
            choice.Name,
            choice.Selected ?? (choice.ChoiceOptions.Count > 0 ? choice.ChoiceOptions[0] : null) ?? string.Empty),
        PdfFormField.PushButtonField push => ("The push button", push.Name, push.Caption),
        _ => null,
    };

    /// <summary>
    /// The first character of <paramref name="text"/> whose glyph <paramref name="font"/> does not have, and
    /// the character that glyph was looked up for. A character outside WinAnsiEncoding is left to the refusal of
    /// <see cref="EscapePdfString"/>.
    /// </summary>
    internal static (char Written, char LookedUp)? MissingGlyph(string text, FormFont font)
    {
        foreach (var c in text)
        {
            var drawn = IsDrawnAsSpace(c) ? ' ' : c;
            if (WinAnsiEncoding.TryGetByte(drawn, out _) && !font.Has(drawn))
                return (c, FormFont.GlyphCharacter(drawn));
        }

        return null;
    }

    /// <summary>Whether <see cref="EscapePdfString"/> would refuse a character of <paramref name="text"/>.</summary>
    internal static bool IsOutsideWinAnsi(string text) =>
        text.Any(c => !IsDrawnAsSpace(c) && !WinAnsiEncoding.TryGetByte(c, out _));

    // The written token decides: 0.0004 is written as 0, which marks nothing (ISO 32000-2, 9.3.1).
    private static bool IsWrittenAsZero(double size) => Num(size) is "0" or "-0";

    // The size a text appearance is drawn at (#781). A size written as zero is taken from the
    // height, and is smaller where the text would not fit the width. A field with no area keeps the
    // size as given. /DA keeps the size as given in every case.
    private static double TextSize(double size, string text, double w, double h, double inset, FormFont? textFont)
    {
        if (!(w > 0 && h > 0)) return size;
        if (!IsWrittenAsZero(size)) return Math.Abs(size);

        // Measured as drawn: a control character is a space, and has no width of its own.
        var drawn = string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
                span[i] = IsDrawnAsSpace(source[i]) ? ' ' : source[i];
        });
        var unitsPerPoint = textFont?.Measure(drawn) ?? Standard14Metrics.MeasureString(Standard14.Helvetica, drawn, 1);
        var auto = h * 0.7;
        if (unitsPerPoint > 0) auto = Math.Min(auto, (w - 2 * inset) / unitsPerPoint);
        return Math.Clamp(auto, 4, 12);
    }

    private static double CheckSize(double size, double w, double h)
    {
        if (!(w > 0 && h > 0)) return size;
        return IsWrittenAsZero(size) ? Math.Min(w, h) * 0.8 : Math.Abs(size);
    }

    // ── Small helpers ────────────────────────────────────────────────────────

    /// <summary>
    /// Rejects a non-finite font size. <c>NaN</c> and the infinities have no representation as a
    /// PDF number (ISO 32000-2, 7.3.3, a number is an optional sign, digits, and an optional
    /// point), so none of them is a valid <c>Tf</c> operand in any culture.
    /// </summary>
    private static void ValidateFontSize(double fontSize, string fieldName)
    {
        if (double.IsFinite(fontSize)) return;

        throw new InvalidOperationException(
            $"Form field '{fieldName}' has a font size of {FormatNonFinite(fontSize)}, which " +
            "cannot be written as a Tf operand. A font size must be a finite number.");
    }

    /// <summary>
    /// Renders a non-finite value for an exception message. Called only once the value is
    /// already known to be non-finite, so the two infinities are the only remaining cases besides
    /// <c>NaN</c>.
    /// </summary>
    private static string FormatNonFinite(double value) =>
        double.IsNaN(value) ? "NaN"
        : double.IsPositiveInfinity(value) ? "positive infinity"
        : "negative infinity";

    // Appearance-stream and /DA numbers use the shared formatter, so a whole value outside the
    // 32-bit range is a real token here exactly as it is in /Rect and /BBox (#639).
    private static string Num(double value) => PdfNumberFormat.FormatAppearance(value);

    private static PdfArray BBoxArray(double w, double h) =>
        new([new PdfReal(0), new PdfReal(0), new PdfReal(w), new PdfReal(h)]);

    private static PdfDictionary BuildMk() =>
        new PdfDictionary()
            .Set(new PdfName("BG"), new PdfArray([new PdfReal(1), new PdfReal(1), new PdfReal(1)]))
            .Set(new PdfName("BC"), new PdfArray([new PdfReal(0), new PdfReal(0), new PdfReal(0)]));

    private static PdfDictionary BuildApN(PdfIndirectReference nRef) =>
        new PdfDictionary().Set(PdfName.N, nRef);

    private static PdfLiteralString BuildDa(double fontSize) =>
        new(Encoding.Latin1.GetBytes(
            $"/Helv {Num(fontSize)} Tf 0 g"));

    /// <summary>
    /// Encodes a PDF text string (ISO 32000-2 7.9.2) for the field dictionary entries <c>/T</c>,
    /// <c>/TU</c>, <c>/V</c>, <c>/Opt</c> and <c>/MK /CA</c> through <see cref="PdfLiteralString.FromTextString"/>,
    /// the encoder the signature dictionary and output intent strings use, so a reader decodes each
    /// character as it was passed. The document information, outline titles and page-label prefixes
    /// use <see cref="PdfLiteralString.FromUnicode"/>.
    /// </summary>
    private static PdfLiteralString TextString(string value) =>
        PdfLiteralString.FromTextString(value);

    /// <summary>
    /// Escapes a string value for inclusion between ( ) in a PDF content stream
    /// (appearance-stream caption). Supports every character WinAnsiEncoding covers
    /// (ASCII, Latin-1, and the 0x80–0x9F punctuation block), and draws U+0000 to U+001F,
    /// U+007F and U+0080 to U+009F as a space: Annex D.2 gives their codes no glyph or
    /// another character's, and the appearance has to agree with the value (ISO 32000-2,
    /// 12.7.1). Anything else outside that range
    /// indicates a mismatch between the field caption and the Helvetica/Standard-14
    /// appearance font, which cannot render it.
    /// </summary>
    private static string EscapePdfString(string value)
    {
        if (value.Length == 0)
            return string.Empty;

        var sb = new StringBuilder(value.Length + 4);
        foreach (var c in value)
        {
            switch (c)
            {
                case '(': sb.Append(@"\("); break;
                case ')': sb.Append(@"\)"); break;
                case '\\': sb.Append(@"\\"); break;
                case var _ when IsDrawnAsSpace(c): sb.Append(' '); break;
                default:
                    if (c < 0x80)
                        sb.Append(c);
                    else if (WinAnsiEncoding.TryGetByte(c, out var b))
                        sb.Append((char)b); // 0x80-0x9F punctuation maps to its WinAnsi byte
                    else
                        throw new ArgumentException(
                            $"Character U+{(int)c:X4} ('{c}') is outside WinAnsiEncoding, and " +
                            "a form field's appearance is drawn in that encoding, with or without " +
                            "PdfDocument.SetFormFont. Use text within WinAnsiEncoding, in a new document.",
                            nameof(value));
                    break;
            }
        }
        return sb.ToString();
    }
}
