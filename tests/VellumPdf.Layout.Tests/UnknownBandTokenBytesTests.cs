// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #598: reporting an unknown band token changes no byte of a saved document. The hash is the one
/// this document had on origin/main 0d9daf4b, before the report existed; the file uses no member the
/// report added, so it builds there unchanged.
/// </summary>
public sealed class UnknownBandTokenBytesTests
{
    [Fact]
    public void ADocumentWithKnownAndUnknownTokensInEveryBandPosition_savesTheBytesItDidBeforeTheReport()
    {
        using var doc = UnknownBandTokenFixture.EveryPosition(strict: false);
        var ms = new MemoryStream();

        doc.Save(ms);

        Assert.Equal("B637C117F15F7620ABDEFC92B9D8D7EC2F472C6C4CC49D13D2699E1B3CFB5BAB", Convert.ToHexString(SHA256.HashData(ms.ToArray())));
    }
}
