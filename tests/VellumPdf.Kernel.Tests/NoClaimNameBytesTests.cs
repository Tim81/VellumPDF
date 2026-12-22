// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Pins, with no conformance claim, the bytes of a document that writes one caller name through each call
/// that judges names (#740): an image and a colour-space resource, a marked-content tag, a Standard-14
/// font resource and a table header scope. A name the library accepts keeps its bytes: these hashes were
/// recorded on the commit before the name rules and are asserted on the commit that adds them.
/// </summary>
public sealed class NoClaimNameBytesTests
{
    private static readonly DateTimeOffset Pinned = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    // Built here: xunit's theory data cannot carry a surrogate.
    private static string NameFor(string label) => label switch
    {
        "126 bytes" => new string('N', 126),
        "127 bytes" => new string('N', 127),
        "128 bytes" => new string('N', 128),
        "300 bytes" => new string('N', 300),
        "surrogate pair" => "I" + char.ConvertFromUtf32(0x1F600),
        "lone surrogate" => "I" + (char)0xD800,
        "CJK" => "\u6F22\u5B57",
        "U+00E9" => "Caf\u00E9",
        "U+0100" => "A\u0100",
        _ => throw new ArgumentOutOfRangeException(nameof(label), label, null),
    };

    private static byte[] Build(string name)
    {
        using var doc = new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId, Tagged = true };
        var page = doc.AddPage();
        doc.RegisterImageXObject(page, Images.PngImageLoader.Load(TinyPng()), name);
        doc.RegisterIccBasedColorSpace(page, IccProfiles.Srgb, 3, name);
        var canvas = new PdfCanvas(page);
        canvas.SaveState().Concat(10, 0, 0, 10, 0, 0).DoXObject(name).SetFillColorSpace(name).RestoreState();
        var mcid = canvas.BeginMarkedContent(name);
        canvas.BeginText().SetFont(new PdfFontResource(Standard14.Helvetica, name), 12)
            .SetTextMatrix(1, 0, 0, 1, 72, 720).ShowText("Hi").EndText().EndMarkedContent().Finish();
        doc.RegisterStructElem(new PdfStructElem("TH") { Page = page, Mcid = mcid, TableHeaderScope = name });
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    [Theory]
    [InlineData("126 bytes", "20409E85E18E03370860E145FED5066CF991618E9A3D744FE27929EDB02C36D4")]
    [InlineData("127 bytes", "1519BD154A741D37B8BAB265BD226528EF2410BE1449B3AB90C06F1F3B45E1F0")]
    [InlineData("128 bytes", "F5ADF4B13CF54D5A029C59E6840CE3439A69ACD845CC71C8C951328BA04744ED")]
    [InlineData("300 bytes", "C8DFAE8528BD4BE10679AC2420248FFDE8B15DDBAF247FBE4179539D67591757")]
    [InlineData("surrogate pair", "0854E35A8959FBA9F1620A58567EB721E24F956DBC115C648DB61759E6392FB8")]
    [InlineData("lone surrogate", "33D01700B69769833832D6CE85F2D851AA7FB533EE74D39E1A542B770079AF3C")]
    [InlineData("CJK", "3311F4022D7190BD8267B96838129EBB803703AE25104B8018DC313AB481D372")]
    [InlineData("U+00E9", "9D1AE36DA84C8F87E9FD860B9190ADB4948D9B9451BF3D0B51918B2ABA63BB0D")]
    [InlineData("U+0100", "FC4AB6AB8F22E847E6F5C0144AC504711EB73089AA707847C7D30A9AD2066E03")]
    public void Iso32000_2_7_3_5_ANoClaimDocumentWithAnAcceptedNameKeepsItsBytes(string label, string sha256)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Build(NameFor(label))));
        Assert.Equal(sha256, hash);
    }

    // A 1x1 RGB PNG; the loader does not check chunk checksums, so they are zero.
    private static byte[] TinyPng()
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            ms.Write([(byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]);
            ms.Write(Encoding.ASCII.GetBytes(type));
            ms.Write(data);
            ms.Write(new byte[4]);
        }
        Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0]);
        using var z = new MemoryStream();
        using (var zs = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            zs.Write(new byte[] { 0, 1, 2, 3 });
        Chunk("IDAT", z.ToArray());
        Chunk("IEND", []);
        return ms.ToArray();
    }
}
