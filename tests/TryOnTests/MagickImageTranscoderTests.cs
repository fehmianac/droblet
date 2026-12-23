using ImageMagick;
using Microsoft.Extensions.Logging.Abstractions;
using TryOn.Services;

namespace TryOnTests;

/// <summary>AVIF / HEIC → WebP for the try-on model (request 2026-12-23, P0). Synthetic pictures only.</summary>
public class MagickImageTranscoderTests
{
    private static byte[] Synthetic(MagickFormat format, uint width, uint height)
    {
        using var image = new MagickImage(MagickColors.SteelBlue, width, height) { Format = format };
        return image.ToByteArray();
    }

    private static readonly MagickImageTranscoder Transcoder = new(NullLogger<MagickImageTranscoder>.Instance);

    [Fact]
    public void Avif_BecomesWebp()
    {
        var avif = Synthetic(MagickFormat.Avif, 64, 80);
        Assert.True(Infrastructure.Services.Integration.CatalogProductLookup.IsIsoMediaImage(avif));

        var webp = Transcoder.ToWebp(avif);

        Assert.Equal("image/webp", webp!.ContentType);
        Assert.Equal("image/webp", Infrastructure.Services.Integration.CatalogProductLookup.SniffImageType(webp.Data));
        using var back = new MagickImage(webp.Data);
        Assert.Equal((64u, 80u), (back.Width, back.Height));
    }

    [Fact]
    public void ALargePicture_IsCappedOnItsLongSide()
    {
        var webp = Transcoder.ToWebp(Synthetic(MagickFormat.Png, 4096, 1024));
        using var back = new MagickImage(webp!.Data);
        Assert.Equal((2048u, 512u), (back.Width, back.Height));
    }

    [Fact]
    public void BytesThatAreNoPicture_AreNull() =>
        Assert.Null(Transcoder.ToWebp("<html>not a picture</html>"u8.ToArray()));
}
