// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using static VellumPdf.Layout.Tests.FitExactSupport;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #847: a document that does not set <c>FitExactHeights</c> is saved as before the member
/// existed. Each hash was taken from the build of origin/main without it.
/// </summary>
public sealed class FitExactByteIdentityTests
{
    [Theory]
    [InlineData("paragraph", 472.71, 7, "3764268673374DA11277E76A823073D634FADF11E553EA90658832BDD4FC951E")]
    [InlineData("paragraph", 120.99, 7, "FF352645569054ED317E38550FB5C3F83AD16BE2DCDF01BDFD84310FB62174F5")]
    [InlineData("heading", 120.99, 7, "253D6D96194DF69A9CE2F248F91DDA0F43BA5EABD7F6DD733829E4B0EC56A3BC")]
    [InlineData("preformatted", 120.99, 7, "FF352645569054ED317E38550FB5C3F83AD16BE2DCDF01BDFD84310FB62174F5")]
    [InlineData("list", 120.99, 7, "6750DC9DC1018A4CCA1A0981DC378F887EDC4F3B6B51F1ED5E80A237AAB8A3A3")]
    [InlineData("list", 60.5, 3, "79908CD649114124C12997E6DA208ADAF280789BF43F171608B3A56B89BEA9E8")]
    [InlineData("note", 120.99, 7, "FF352645569054ED317E38550FB5C3F83AD16BE2DCDF01BDFD84310FB62174F5")]
    [InlineData("anchored", 72, 7, "C16A9AFC0493D54366D9D3F224E09F4C4DC74385CF5FE705F183680DB21C80B0")]
    [InlineData("pie", 120.99, 1, "C354D2D5B77729767EC2FD342C93FDA787403DB22C10FC101148E7480ED48DA3")]
    [InlineData("separator", 120.99, 1, "EEDBF6D8677DD03ABD7B72A6525A98EEB6D57E3F26AE2FFAA2DD6D4B853CD1C0")]
    [InlineData("image", 120.99, 1, "C3FE9AA94DED8AC40B5CD992C7EE88968E988A0FB2C4A2A4CCC530107E237A8E")]
    [InlineData("table", 120.99, 7, "F47E269FEC47A209C36A9EB09D10A2589831B7400EC86DF8E8B1D7ECAC618416")]
    public void WithoutTheSwitch_theFileIsAsOnMain(string kind, double top, int lines, string sha)
    {
        using var doc = NewDocument(top);
        Add(doc, kind, ContentHeight(top), lines);

        Assert.Equal(sha, NormalisedSha256(Save(doc)));
    }
}
