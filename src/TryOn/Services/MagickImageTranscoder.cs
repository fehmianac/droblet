using Domain.Services;
using Domain.Services.Ai;
using ImageMagick;
using Microsoft.Extensions.Logging;

namespace TryOn.Services;

/// <summary>
/// AVIF / HEIC product pictures → WebP (Magick.NET, libheif inside), so the try-on model gets a format it takes. Request
/// 2026-12-23 (P0): Lululemon's image CDN answers AVIF whatever Accept or query asks for. The picture is capped at
/// <see cref="MaxSide"/> pixels on its long side and at <see cref="MaxPixels"/> before decoding; anything that fails is null
/// (the try-on then fails with the piece named and the credit refunded, as before).
/// </summary>
public sealed class MagickImageTranscoder(ILogger<MagickImageTranscoder> logger) : IImageTranscoder
{
    public const int MaxSide = 2048;
    public const long MaxPixels = 40_000_000;

    public ImageInput? ToWebp(byte[] data)
    {
        try
        {
            var info = new MagickImageInfo(data);
            if ((long)info.Width * info.Height > MaxPixels)
                return null;
            using var image = new MagickImage(data);
            if (image.Width > MaxSide || image.Height > MaxSide)
                image.Resize(new MagickGeometry(MaxSide, MaxSide) { Greater = true });
            image.Strip();
            image.Format = MagickFormat.WebP;
            image.Quality = 90;
            return new ImageInput(image.ToByteArray(), "image/webp");
        }
        catch (Exception ex) when (ex is MagickException or DllNotFoundException or TypeInitializationException)
        {
            logger.LogWarning("Product picture could not be converted to WebP: {Error}", ex.GetType().Name);
            return null;
        }
    }
}
