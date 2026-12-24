// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Fonts;

/// <summary>
/// ISO 19005-2, 6.2.11.7.2 (levels U and A): a value in a <c>/ToUnicode</c> CMap is above zero and
/// is neither U+FEFF nor U+FFFE.
/// </summary>
/// <remarks>
/// <para>The values of the codes that page content or a normal appearance shows are judged, in any
/// rendering mode and for every kind of font, the ones the clause asks no <c>/ToUnicode</c> of
/// included. Each font is reported once.</para>
/// <para><b>Not judged:</b> the value of a code that is not shown, the codes of a predefined CMap
/// other than Identity, and text in form XObjects, Type 3 glyph procedures, and rollover and down
/// appearances (#450).</para>
/// <para>ISO 19005-2 is not held: the rule follows the notes of a reading of the clause.</para>
/// </remarks>
internal sealed class ToUnicodeValueRule : IConformanceRule
{
    public string RuleId => "ISO19005-2:6.2.11.7.2-2";

    public string Clause => "ISO 19005-2:2011, 6.2.11.7.2";

    public void Evaluate(PreflightContext context)
    {
        var reported = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);

        ShownFontText.ForEach(context, (font, bytes) =>
        {
            if (font.Map is null || reported.Contains(font.Font))
                return;

            foreach (var (code, length) in font.Codes(bytes))
            {
                if (font.Map.ForbiddenValue(ToUnicodeMap.Key(length, code)) is not { } value)
                    continue;

                reported.Add(font.Font);
                context.Report(
                    RuleId,
                    Clause,
                    PreflightSeverity.Error,
                    $"{font.Which} has a /ToUnicode CMap that gives the shown code {font.Code(code)} the value "
                    + $"U+{value:X4}. ISO 19005-2:2011, 6.2.11.7.2 requires every value to be above zero and "
                    + "neither U+FEFF nor U+FFFE. Change the value in the /ToUnicode CMap.");
                return;
            }
        });
    }
}
