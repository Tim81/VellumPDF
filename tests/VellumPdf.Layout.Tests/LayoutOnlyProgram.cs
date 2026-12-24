// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

// Only Layout namespaces are used here, on purpose: a program that loads an image and configures it
// must not have to name VellumPdf.Images or any Kernel type (#812).
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Tests;

internal static class LayoutOnlyProgram
{
    internal static byte[] Build(byte[] png, string alt, string caption, string anchor)
    {
        using var doc = new Document { Language = "en-US", Tagged = true };
        doc.Add(new LayoutImage(png)
        {
            AltText = alt,
            Caption = new Caption(caption),
            Anchor = anchor,
            FitToPage = true,
        });
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }
}
