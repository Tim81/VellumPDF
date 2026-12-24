// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Document;

/// <summary>
/// Built-in ICC colour profiles VellumPdf can embed as PDF/A OutputIntents or
/// ICCBased colour space streams. <see cref="GenericCmyk"/> is a placeholder that converts no colour;
/// see its remarks.
/// </summary>
public static class IccProfiles
{
    /// <summary>
    /// A built-in sRGB (IEC 61966-2.1) ICC profile (3 components).
    /// Returns a fresh copy of the profile bytes on each call.
    /// </summary>
    public static byte[] Srgb => (byte[])SrgbIccProfile.Bytes.Clone();

    /// <summary>
    /// A placeholder CMYK ICC profile (4 components) that holds no colour tables.
    /// Returns a fresh copy of the profile bytes on each call.
    /// </summary>
    /// <remarks>
    /// <b>It cannot convert a colour.</b> It has a header, a name, a copyright text and a white point. As an output
    /// intent it gives a printer nothing to convert with, because the output transformation uses the profile's BToA
    /// information (ISO 32000-1, 14.11.5). As an ICCBased colour space it gives a reader nothing to compute a
    /// colour with, because that uses the AToB information (8.6.5.5).
    /// <para><b>Do not pass</b> it to <see cref="PdfDocument.RegisterIccBasedColorSpace"/>, or to
    /// <see cref="PdfDocument.SetPdfAOutputIntent"/> for a file that will be printed or archived. Use the profile of
    /// your printing condition.</para>
    /// </remarks>
    public static byte[] GenericCmyk => (byte[])CmykIccProfile.Bytes.Clone();
}
