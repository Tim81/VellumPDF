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

        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Assert.Equal("44DADD420868AAFC35593E8CE507204089DAA1B221C009190CB109553104D1BA", Convert.ToHexString(SHA256.HashData(ms.ToArray())));
    }
}
