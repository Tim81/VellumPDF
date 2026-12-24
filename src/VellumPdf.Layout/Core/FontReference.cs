// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Core;

/// <summary>
/// Discriminated union representing either a Standard-14 font or an embedded
/// TrueType font handle. Used by <see cref="TextStyle"/> to carry either kind
/// of font in a single, AOT-safe value type.
/// </summary>
/// <remarks>
/// Reading the accessor for the other kind of font does not throw; it returns a value that is
/// not your font. Check <see cref="IsEmbedded"/> before reading <see cref="Standard14"/> or
/// <see cref="Embedded"/>.
/// </remarks>
public readonly struct FontReference
{
    private readonly Standard14 _standard14;
    private readonly EmbeddedFontHandle? _embedded;

    /// <summary>Whether this reference points to an embedded TrueType font.</summary>
    /// <remarks>
    /// False for the default value, a Standard-14 constructor, and a null handle.
    /// True only when constructed from a non-null <see cref="EmbeddedFontHandle"/>.
    /// </remarks>
    public bool IsEmbedded => _embedded is not null;

    /// <summary>The Standard-14 font (valid only when <see cref="IsEmbedded"/> is false).</summary>
    /// <remarks>
    /// An invalid read is not refused. On an embedded reference this returns
    /// <see cref="Standard14.Helvetica"/>, the default of the unused field, with nothing
    /// reported. Check <see cref="IsEmbedded"/> first.
    /// </remarks>
    public Standard14 Standard14 => _standard14;

    /// <summary>The embedded font handle (valid only when <see cref="IsEmbedded"/> is true).</summary>
    /// <remarks>
    /// An invalid read is not refused. On a Standard-14 reference this returns
    /// <see langword="null"/> behind a non-nullable return type. Check
    /// <see cref="IsEmbedded"/> first.
    /// </remarks>
    public EmbeddedFontHandle Embedded => _embedded!;

    /// <summary>Creates a reference to a Standard-14 font.</summary>
    /// <remarks>
    /// Nothing is checked. A value the enumeration does not name, such as <c>(Standard14)99</c>, is
    /// stored: <see cref="MeasureString"/> then returns 0 at any finite size, and the save throws
    /// <see cref="IndexOutOfRangeException"/> once the font is selected on a page, which an empty
    /// table cell or list item in it also does.
    /// <para>Do not pass a value the enumeration does not name. A later major version will throw
    /// <see cref="ArgumentOutOfRangeException"/> from this call.</para>
    /// </remarks>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="VellumPdf.Layout.Document.Save(System.IO.Stream)"/> and the other
    /// save overloads, not from this call, when <paramref name="font"/> is not a named
    /// <see cref="VellumPdf.Fonts.Standard14"/> value and the font is selected on a page.
    /// </exception>
    public FontReference(Standard14 font)
    {
        _standard14 = font;
        _embedded = null;
    }

    /// <summary>Creates a reference to an embedded TrueType font.</summary>
    /// <remarks>
    /// A null handle is stored. <see cref="IsEmbedded"/> is then false, and text in this reference
    /// is drawn in Helvetica.
    /// <para>A handle from another <see cref="VellumPdf.Layout.Document"/> is refused when the saving
    /// document defines no font under its resource name; see
    /// <see cref="VellumPdf.Document.PdfDocument.RegisterEmbeddedFontUsage"/>.</para>
    /// <para>Text that holds an unpaired surrogate makes the save throw
    /// <see cref="ArgumentException"/> when it is measured in an embedded font; see
    /// <see cref="TextStyle.FontRef"/>.</para>
    /// <para>Do not pass null. A later major version will throw <see cref="ArgumentNullException"/>
    /// from this call.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from the save, not from this call, when text measured in this font holds an unpaired
    /// surrogate, see <see cref="TextStyle.FontRef"/>, or when <paramref name="handle"/> was returned
    /// by a document other than the one that saves the text, and the saving document defines no font
    /// under its resource name (<c>ParamName</c> <c>handle</c>).
    /// </exception>
    public FontReference(EmbeddedFontHandle handle)
    {
        _standard14 = default;
        _embedded = handle;
    }

    /// <summary>Implicit conversion so existing <c>Standard14</c> values work unchanged.</summary>
    /// <remarks>
    /// Same as <see cref="FontReference(Standard14)"/>, including a value the enumeration does not
    /// name.
    /// </remarks>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from a later save, as described on <see cref="FontReference(Standard14)"/>.
    /// </exception>
    public static implicit operator FontReference(Standard14 font) => new(font);

    /// <summary>Implicit conversion from an embedded handle for ergonomic use in TextStyle init.</summary>
    /// <remarks>
    /// Same as <see cref="FontReference(EmbeddedFontHandle)"/>, including a null handle and a
    /// handle from another document.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from the save, as described on <see cref="FontReference(EmbeddedFontHandle)"/>.
    /// </exception>
    public static implicit operator FontReference(EmbeddedFontHandle handle) => new(handle);

    /// <summary>
    /// Measures a string in points. Routes to Standard-14 or embedded metrics.
    /// </summary>
    /// <remarks>
    /// A null string throws <see cref="NullReferenceException"/>. A non-finite
    /// <paramref name="pointSize"/> is multiplied through and is not refused here.
    /// <para><see cref="VellumPdf.Fonts.Standard14.Symbol"/> and
    /// <see cref="VellumPdf.Fonts.Standard14.ZapfDingbats"/> (#470), and a Standard-14 value the
    /// enumeration does not name, measure 0 for every character at any finite size. A paragraph set
    /// wholly in Symbol or ZapfDingbats is therefore never wrapped. A run in either that follows
    /// text in another font can still move to the next line, because the space character before it
    /// is measured in that other font. This method has no document and returns 0 for the two also
    /// when <see cref="VellumPdf.Layout.Document.UseSymbolFontEncodings"/> is on; a layout with the
    /// setting on uses the fonts' widths, and wraps their text.</para>
    /// <para>On an embedded font, every character measured that the subset does not already hold is
    /// added to it, so a string you measure but never draw can still make the embedded font
    /// larger.</para>
    /// </remarks>
    /// <exception cref="NullReferenceException">
    /// <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The font is embedded and <paramref name="text"/> holds an unpaired surrogate, a UTF-16 code
    /// unit from U+D800 to U+DFFF without its partner. <c>ParamName</c> is <c>s</c>. A Standard-14
    /// font measures such text without an exception.
    /// </exception>
    public double MeasureString(string text, double pointSize) => IsEmbedded
        ? (s_measuringWithoutRegistering
            ? _embedded!.MeasureStringWithoutRegistering(text, pointSize)
            : _embedded!.MeasureString(text, pointSize))
        : Standard14Metrics.MeasureString(_standard14, text, pointSize);

    // PdfDocument.UseSymbolFontEncodings of the document being laid out. It is read from the run,
    // which is an AsyncLocal, so a renderer of a caller's that lays out on another thread sees it
    // too. The public MeasureString has no document and never reads it.
    internal static bool BuiltInSymbolEncodings =>
        ListLayoutRun.Current is { Pdf.UseSymbolFontEncodings: true };

    internal bool IsSymbolFont => !IsEmbedded && SymbolFontEncoding.IsSymbolFont(_standard14);

    internal bool IsBuiltInSymbolFont => IsSymbolFont && BuiltInSymbolEncodings;

    // The width the layout uses: that of the bytes the canvas will write.
    internal double LayoutWidth(string text, double pointSize) => IsBuiltInSymbolFont
        ? SymbolFontEncoding.MeasureString(_standard14, text, pointSize)
        : MeasureString(text, pointSize);

    // Set by a layout that measures text it may never draw, such as the table decision's trial of a
    // measurement it can drop: the width is the same, and nothing is added to the subset.
    [ThreadStatic]
    private static bool s_measuringWithoutRegistering;

    /// <summary>
    /// True while the calling thread measures embedded text without adding any of it to the
    /// subset.
    /// </summary>
    internal static bool MeasuringWithoutRegistering
    {
        get => s_measuringWithoutRegistering;
        set => s_measuringWithoutRegistering = value;
    }
}
