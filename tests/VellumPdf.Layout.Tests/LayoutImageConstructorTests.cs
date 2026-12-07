// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Images;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The nine loading constructors of <see cref="LayoutImage"/> (#812) load as the nine factories do:
/// the same image, so the same saved bytes, and the same refusal with the same type, message and
/// parameter name. They exist so the init-only settings can follow in an object initializer.
/// </summary>
public sealed class LayoutImageConstructorTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"vellum_imgctor_{Guid.NewGuid():N}");

    public LayoutImageConstructorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort cleanup */ }
        catch (UnauthorizedAccessException) { /* best-effort cleanup */ }
    }

    private static byte[] Save(LayoutImage image)
    {
        using var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        doc.Add(image);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private string Write(byte[] data)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".img");
        File.WriteAllBytes(path, data);
        return path;
    }

    // The same formats the factory tests use, so a format the factories load is a format the
    // constructors are held to.
    public static TheoryData<string> CaseNames() => LayoutImageFactoryTests.CaseNames();

    private static byte[] DataOf(string name) =>
        LayoutImageFactoryTests.Cases().Single(c => c.Name == name).Data;

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void EveryConstructor_SavesTheBytesItsFactorySaves(string name)
    {
        var data = DataOf(name);
        var path = Write(data);
        var image = ImageLoadOptions.Default;
        var gif = GifLoadOptions.Default;

        Assert.Equal(Save(LayoutImage.FromBytes(data)), Save(new LayoutImage(data)));
        Assert.Equal(Save(LayoutImage.FromBytes(data, image)), Save(new LayoutImage(data, image)));
        Assert.Equal(Save(LayoutImage.FromBytes(data, gif)), Save(new LayoutImage(data, gif)));
        Assert.Equal(Save(LayoutImage.FromFile(path)), Save(new LayoutImage(path)));
        Assert.Equal(Save(LayoutImage.FromFile(path, image)), Save(new LayoutImage(path, image)));
        Assert.Equal(Save(LayoutImage.FromFile(path, gif)), Save(new LayoutImage(path, gif)));
        using (MemoryStream a = new(data), b = new(data))
            Assert.Equal(Save(LayoutImage.FromStream(a)), Save(new LayoutImage(b)));
        using (MemoryStream a = new(data), b = new(data))
            Assert.Equal(Save(LayoutImage.FromStream(a, image)), Save(new LayoutImage(b, image)));
        using (MemoryStream a = new(data), b = new(data))
            Assert.Equal(Save(LayoutImage.FromStream(a, gif)), Save(new LayoutImage(b, gif)));
    }

    [Fact]
    public void OptionsThatChangeTheImage_ReachTheLoaderThroughTheConstructor()
    {
        var png = ImageFixtures.Png16();
        var reduce = new ImageLoadOptions { BitDepth = ImageBitDepth.ReduceToEight };

        Assert.Equal(Save(new LayoutImage(PngImageLoader.Load(png, reduce))), Save(new LayoutImage(png, reduce)));
        Assert.NotEqual(Save(new LayoutImage(PngImageLoader.Load(png))), Save(new LayoutImage(png, reduce)));

        var gif = ImageFixtures.Gif();
        var place = new GifLoadOptions { PlaceOnLogicalScreen = true };
        Assert.Equal(Save(new LayoutImage(GifImageLoader.Load(gif, place))), Save(new LayoutImage(gif, place)));
    }

    [Fact]
    public void ConstructorGivenAnImageObject_StillResolvesToTheImageConstructor()
    {
        var xobject = PngImageLoader.Load(ImageFixtures.Png());

        Assert.Same(xobject, new LayoutImage(xobject).Image);
        Assert.Equal("image", Assert.Throws<ArgumentNullException>(() => new LayoutImage((PdfImageXObject)null!)).ParamName);
    }

    [Fact]
    public void ANullArgument_IsRefusedByEveryConstructor_WithTheParameterName()
    {
        var img = ImageLoadOptions.Default;
        var gif = GifLoadOptions.Default;
        var png = ImageFixtures.Png();
        using var s = new MemoryStream(png);

        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new LayoutImage((byte[])null!)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new LayoutImage((byte[])null!, img)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(() => new LayoutImage((byte[])null!, gif)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage(png, (ImageLoadOptions)null!)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage(png, (GifLoadOptions)null!)).ParamName);
        Assert.Equal("data", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage((byte[])null!, (ImageLoadOptions)null!)).ParamName);

        Assert.Equal("path", Assert.Throws<ArgumentNullException>(() => new LayoutImage((string)null!)).ParamName);
        Assert.Equal("path", Assert.Throws<ArgumentNullException>(() => new LayoutImage((string)null!, img)).ParamName);
        Assert.Equal("path", Assert.Throws<ArgumentNullException>(() => new LayoutImage((string)null!, gif)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage("x", (ImageLoadOptions)null!)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage("x", (GifLoadOptions)null!)).ParamName);

        Assert.Equal("stream", Assert.Throws<ArgumentNullException>(() => new LayoutImage((Stream)null!)).ParamName);
        Assert.Equal("stream", Assert.Throws<ArgumentNullException>(() => new LayoutImage((Stream)null!, img)).ParamName);
        Assert.Equal("stream", Assert.Throws<ArgumentNullException>(() => new LayoutImage((Stream)null!, gif)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage(s, (ImageLoadOptions)null!)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(
            () => new LayoutImage(s, (GifLoadOptions)null!)).ParamName);
        Assert.Equal(0, s.Position);
    }

    // The refusal is the factory's: same exception type, message and parameter name. Both sides run
    // against the same input, so the comparison is of the two paths, not of a copied message.
    private static void SameRefusal(Func<LayoutImage> factory, Func<LayoutImage> constructor)
    {
        var expected = Assert.ThrowsAny<Exception>(factory);
        var actual = Assert.ThrowsAny<Exception>(constructor);

        Assert.Equal(expected.GetType(), actual.GetType());
        Assert.Equal(expected.Message, actual.Message);
        Assert.Equal((expected as ArgumentException)?.ParamName, (actual as ArgumentException)?.ParamName);
    }

    [Fact]
    public void EveryRefusalOfTheFactories_IsTheConstructors_WithTheSameMessage()
    {
        var empty = Array.Empty<byte>();
        var unknown = Encoding.ASCII.GetBytes("not an image at all");
        var jpeg = ImageFixtures.Jpeg();
        var png = ImageFixtures.Png();
        var badDepth = new ImageLoadOptions { BitDepth = (ImageBitDepth)99 };
        var place = new ImageLoadOptions { BitDepth = ImageBitDepth.ReduceToEight };
        var gifPlace = new GifLoadOptions { PlaceOnLogicalScreen = true };
        var missing = Path.Combine(_dir, "missing.png");
        var emptyFile = Write(empty);
        var unknownFile = Write(unknown);
        var jpegFile = Write(jpeg);
        var pngFile = Write(png);

        SameRefusal(() => LayoutImage.FromBytes(empty), () => new LayoutImage(empty));
        SameRefusal(() => LayoutImage.FromBytes(unknown), () => new LayoutImage(unknown));
        SameRefusal(() => LayoutImage.FromBytes(jpeg, place), () => new LayoutImage(jpeg, place));
        SameRefusal(() => LayoutImage.FromBytes(png, badDepth), () => new LayoutImage(png, badDepth));
        SameRefusal(() => LayoutImage.FromBytes(png, gifPlace), () => new LayoutImage(png, gifPlace));
        SameRefusal(() => LayoutImage.FromBytes(unknown, place), () => new LayoutImage(unknown, place));

        SameRefusal(() => LayoutImage.FromFile(missing), () => new LayoutImage(missing));
        SameRefusal(() => LayoutImage.FromFile(emptyFile), () => new LayoutImage(emptyFile));
        SameRefusal(() => LayoutImage.FromFile(unknownFile), () => new LayoutImage(unknownFile));
        SameRefusal(() => LayoutImage.FromFile(jpegFile, place), () => new LayoutImage(jpegFile, place));
        SameRefusal(() => LayoutImage.FromFile(pngFile, badDepth), () => new LayoutImage(pngFile, badDepth));
        SameRefusal(() => LayoutImage.FromFile(pngFile, gifPlace), () => new LayoutImage(pngFile, gifPlace));

        SameRefusal(() => LayoutImage.FromStream(new MemoryStream(empty)), () => new LayoutImage(new MemoryStream(empty)));
        SameRefusal(() => LayoutImage.FromStream(new MemoryStream(unknown)), () => new LayoutImage(new MemoryStream(unknown)));
        SameRefusal(
            () => LayoutImage.FromStream(new MemoryStream(jpeg), place),
            () => new LayoutImage(new MemoryStream(jpeg), place));
        SameRefusal(
            () => LayoutImage.FromStream(new MemoryStream(png), badDepth),
            () => new LayoutImage(new MemoryStream(png), badDepth));
        SameRefusal(
            () => LayoutImage.FromStream(new MemoryStream(png), gifPlace),
            () => new LayoutImage(new MemoryStream(png), gifPlace));
        var disposed = new MemoryStream(png);
        disposed.Dispose();
        SameRefusal(() => LayoutImage.FromStream(disposed), () => new LayoutImage(disposed));
    }

    /// <summary>
    /// The program of the issue: it names no VellumPdf.Images or Kernel type, loads an image from
    /// bytes, sets the alt text, the caption, the anchor and FitToPage on it, saves, and the alt text
    /// and the caption read back from the PDF. The program is <see cref="LayoutOnlyProgram"/>, in a
    /// file whose using list holds Layout namespaces only.
    /// </summary>
    [Fact]
    public void ALayoutOnlyProgram_SetsAltTextCaptionAnchorAndFitToPage_OnALoadedImage()
    {
        var pdf = LayoutOnlyProgram.Build(ImageFixtures.Png(), "A red square", "Figure 1. A square", "fig-square");
        var text = Encoding.Latin1.GetString(pdf);

        // The text string is written as UTF-16BE behind the byte order mark FE FF (ISO 32000-2,
        // 7.9.2.2); the expected bytes are built from that rule.
        var alt = Encoding.Latin1.GetString([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("A red square")]);
        Assert.Contains("/Alt (" + alt + ")", text, StringComparison.Ordinal);
        Assert.Contains("(fig-square)", text, StringComparison.Ordinal);
        Assert.Contains("Figure 1. A square", string.Join('\n', CaptionSupport.PageTexts(pdf).SelectMany(p => p)),
            StringComparison.Ordinal);
        Assert.Equal("Document(Div(Figure,Caption(P)))", CaptionSupport.Tree(pdf));
    }
}
