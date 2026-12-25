using Domain.Entity;
using Domain.Enum;
using Domain.Manager;
using Domain.Options;
using Domain.Services;
using Domain.Services.Ai;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services.Integration;

/// <summary>
/// ICatalogProductLookup on the real catalog (ICatalogService, cached). The wardrobe side gets the product in its own
/// vocabulary: ItemCategory (CatalogRules.ItemCategoryOf), colour ids as stored (unknown ones are dropped by the
/// wardrobe when an item is created) and the name in the request language (workers: the default language).
/// ImageKey = the product's first image URL (https, public — not user data).
/// </summary>
public sealed class CatalogProductLookup(
    ICatalogService catalog,
    IRequestLanguage requestLanguage,
    HttpClient http,
    IOptionsMonitor<CatalogOptions> options,
    ILogger<CatalogProductLookup> logger,
    IImageTranscoder? transcoder = null) : ICatalogProductLookup
{
    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };
    /// <summary>Read only when a transcoder can turn them into WebP (the TryOn worker).</summary>
    private static readonly HashSet<string> TranscodedTypes = new(StringComparer.OrdinalIgnoreCase) { "image/avif", "image/heic", "image/heif" };

    public async Task<ProductSnapshot?> GetAsync(string productId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(productId))
            return null;
        var product = await catalog.GetProductAsync(productId, ct);
        // A beauty or kids product has no (adult) wardrobe category: it is never a piece (try-on, look, "add to wardrobe", purchase prompt).
        if (product is null || CatalogRules.IsApart(product.Category))
            return null;

        var language = await requestLanguage.GetAsync(ct);
        var brandName = (await catalog.GetBrandNamesAsync(ct)).GetValueOrDefault(product.BrandId);
        return new ProductSnapshot(
            product.Id,
            LocalizedText.Resolve(product.Name, language, requestLanguage.Default) ?? "",
            product.BrandId,
            brandName,
            CatalogRules.ItemCategoryOf(product.Category),
            product.Colors,
            Fabric: null,
            Seasons: [],
            product.Images.FirstOrDefault(),
            product.Retired,
            product.SizesOnBrandSite ? [] : product.Sizes);
    }

    /// <summary>Redirects followed by hand, each target checked against Catalog:ImageHosts like the first URL.</summary>
    internal const int MaxImageRedirects = 3;

    /// <summary>
    /// Downloads the product's first image for the try-on renderer. null = no usable image (the job fails and the credit is
    /// refunded). Redirects are followed only inside the allowed hosts; a format the renderer cannot take (e.g. AVIF) is asked
    /// for once more as JPEG; the type is read from the bytes when the server names none (or a generic one).
    /// </summary>
    public async Task<ImageInput?> ReadImageAsync(ProductSnapshot product, CancellationToken ct)
    {
        var (image, host, problem) = await TryReadImageAsync(product, ct);
        return image ?? Refused(product, host, problem ?? "empty");
    }

    /// <summary>The same read without the log line: the image, or the host and the reason it is unusable (catalog-image-check).</summary>
    public async Task<(ImageInput? Image, string? Host, string? Problem)> TryReadImageAsync(ProductSnapshot product, CancellationToken ct)
    {
        var settings = options.CurrentValue;
        if (!IsAllowedImageUrl(product.ImageKey, settings.ImageHosts, out var uri))
            return (null, null, string.IsNullOrWhiteSpace(product.ImageKey) ? "no_image" : "url_not_allowed");

        var first = await DownloadAsync(product, uri, settings, jpegOnly: false, ct);
        if (first.Image is not null || first.Reason is null || !first.Reason.StartsWith("content_type_", StringComparison.Ordinal))
            return (first.Image, first.Uri.Host, first.Image is null ? first.Reason ?? "empty" : null);
        // An unsupported format: the CDN picked it from Accept; ask once for JPEG only.
        var second = await DownloadAsync(product, uri, settings, jpegOnly: true, ct);
        return (second.Image, second.Uri.Host, second.Image is null ? $"{first.Reason}_then_{second.Reason}" : null);
    }

    private readonly record struct Download(ImageInput? Image, Uri Uri, string? Reason);

    private async Task<Download> DownloadAsync(ProductSnapshot product, Uri start, CatalogOptions settings, bool jpegOnly, CancellationToken ct)
    {
        var uri = start;
        try
        {
            for (var hop = 0; ; hop++)
            {
                using var request = ImageRequest(uri, jpegOnly);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    if (hop >= MaxImageRedirects)
                        return new(null, uri, "too_many_redirects");
                    var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
                    if (!IsAllowedImageUrl(next.ToString(), settings.ImageHosts, out var allowed))
                        return new(null, uri, $"redirect_not_allowed_{next.Host}");
                    uri = allowed;
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                    return new(null, uri, $"status_{(int)response.StatusCode}");
                var declared = response.Content.Headers.ContentType?.MediaType;
                var generic = declared is null or "application/octet-stream" or "binary/octet-stream";
                var transcodable = !generic && transcoder is not null && TranscodedTypes.Contains(declared!);
                if (!generic && !transcodable && !ImageTypes.Contains(declared!))
                    return new(null, uri, $"content_type_{declared}");
                if (response.Content.Headers.ContentLength is { } length && length > settings.MaxImageBytes)
                    return new(null, uri, $"too_large_{length}");

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, ct)) > 0)
                {
                    if (buffer.Length + read > settings.MaxImageBytes)
                        return new(null, uri, "too_large");
                    buffer.Write(chunk, 0, read);
                }
                if (buffer.Length == 0)
                    return new(null, uri, "empty");
                var bytes = buffer.ToArray();
                // An ISO-BMFF image (AVIF / HEIC), under its own name or an image/jpeg one: the model refuses it. Converted to
                // WebP where a transcoder is registered; otherwise asked for again as JPEG (some CDNs then send one).
                if (transcodable || IsIsoMediaImage(bytes))
                {
                    if (transcoder?.ToWebp(bytes) is { } converted)
                        return new(converted, uri, null);
                    return new(null, uri, $"content_type_{declared ?? "none"}{(transcoder is null ? "_is_avif" : "_not_decodable")}");
                }
                if (!generic)
                    return new(new ImageInput(bytes, declared!), uri, null);
                // A generic type (octet-stream / none): the bytes decide.
                return SniffImageType(bytes) is { } sniffed ? new(new ImageInput(bytes, sniffed), uri, null) : new(null, uri, "content_type_unknown");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(null, uri, ex.GetType().Name);
        }
    }

    /// <summary>True for an ISO base media file (AVIF, HEIC): "ftyp" at offset 4.</summary>
    public static bool IsIsoMediaImage(ReadOnlySpan<byte> data) => data.Length >= 12 && data[4..8].SequenceEqual("ftyp"u8);

    /// <summary>JPEG, PNG or WebP from the first bytes; null for anything else (AVIF, HEIC, GIF, HTML).</summary>
    public static string? SniffImageType(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return "image/jpeg";
        if (data.Length >= 8 && data[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return "image/png";
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }

    /// <summary>
    /// The GET of a product image. Brand CDNs refuse a request without a User-Agent (403), and pick the format from Accept:
    /// without one some answer AVIF, which neither the try-on model nor this reader takes. So both are always sent;
    /// <paramref name="jpegOnly"/> = the second try after an unsupported format.
    /// </summary>
    public static HttpRequestMessage ImageRequest(Uri uri, bool jpegOnly = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (compatible; DrobletImageFetcher/1.0)");
        request.Headers.TryAddWithoutValidation("Accept", jpegOnly ? "image/jpeg" : "image/webp,image/jpeg,image/png;q=0.9");
        return request;
    }

    /// <summary>The production client of the product image reader: redirects are followed by hand (allowed hosts only).</summary>
    public static HttpClient CreateImageClient() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Why a product image is unusable, logged once: the host only (catalog data, but never the path or query string).</summary>
    private ImageInput? Refused(ProductSnapshot product, string? host, string reason)
    {
        logger.LogWarning("Product image unusable for product {ProductId} ({Host}): {Reason}", product.Id, host ?? "-", reason);
        return null;
    }

    /// <summary>https only, no credentials in the URL, and — when Catalog:ImageHosts is set — only those hosts (or their sub-domains).</summary>
    public static bool IsAllowedImageUrl(string? url, IReadOnlyCollection<string> allowedHosts, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var parsed))
            return false;
        if (parsed.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(parsed.UserInfo) || parsed.IsLoopback || parsed.HostNameType != UriHostNameType.Dns)
            return false;
        var hosts = allowedHosts.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (hosts.Count > 0 && !hosts.Any(h => parsed.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || parsed.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)))
            return false;
        uri = parsed;
        return true;
    }
}

/// <summary>IEditLookLookup on the weekly edits and content collections (published, not retired).</summary>
public sealed class EditLookLookup(IContentService content) : IEditLookLookup
{
    public async Task<IReadOnlyList<string>?> GetProductIdsAsync(string editLookId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(editLookId) || editLookId.Length > 200)
            return null;

        // "{collectionId}/{lookId}"
        if (editLookId.Split('/') is [{ Length: > 0 } collectionId, { Length: > 0 } collectionLookId])
        {
            foreach (var kind in Enum.GetValues<ContentCollectionKind>())
            {
                if (await content.GetCollectionLooksAsync(kind, collectionId, ct) is { } looks)
                    return looks.FirstOrDefault(l => l.Id == collectionLookId)?.Products.Select(p => p.Id).ToList();
            }
            return null;
        }

        // "{editLookId}" or "{editLookId}@{priceBand}"
        var parts = editLookId.Split('@');
        if (parts.Length > 2)
            return null;
        PriceBand? band = null;
        if (parts.Length == 2)
        {
            if (!Enum.TryParse<PriceBand>(parts[1], ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                return null;
            band = parsed;
        }

        var look = (await content.ListEditsAsync(ct))
            .Where(e => e is { Published: true, Retired: false })
            .SelectMany(e => e.Looks)
            .FirstOrDefault(l => l.Id == parts[0]);
        var variant = look?.Variants.OrderBy(v => v.PriceBand).FirstOrDefault(v => band is null || v.PriceBand == band);
        return variant?.ProductIds.ToList();
    }
}

/// <summary>
/// IFeedPostLookup on the Akış posts: only a live EDITOR post (published, not retired, publish time come) resolves, or a
/// weekly-edit fallback post ("e_{editLookId}" of a published edit: the same variant the feed shows). A shared look of a
/// user ("u_…", Akış F2) never resolves: nobody tries on somebody else's look (owner decision 21).
/// </summary>
public sealed class FeedPostLookup(IRepository repository, IContentService content, TimeProvider timeProvider) : IFeedPostLookup
{
    public async Task<IReadOnlyList<string>?> GetProductIdsAsync(string postId, CancellationToken ct)
    {
        if (FeedRules.EditLookIdOf(postId) is { } editLookId)
        {
            var look = (await content.ListEditsAsync(ct))
                .Where(e => e is { Published: true, Retired: false })
                .OrderByDescending(e => e.WeekStart, StringComparer.Ordinal)
                .SelectMany(e => e.Looks)
                .FirstOrDefault(l => l.Id == editLookId && !string.IsNullOrWhiteSpace(l.ImageUrl));
            return look is null ? null : FeedRules.FallbackVariant(look)?.ProductIds.ToList() ?? [];
        }
        if (!Domain.Validation.FeedInputRules.IsId(postId))
            return null;
        var post = await repository.GetAsync<FeedPostEntity>(FeedPostEntity.GetPk(), FeedPostEntity.GetSk(postId), ct);
        return post is not null && FeedRules.IsLive(post, timeProvider.GetUtcNow().UtcDateTime) ? post.ProductIds.ToList() : null;
    }

    public async Task<string?> GetOutfitPhotoUrlAsync(string postId, CancellationToken ct)
    {
        if (FeedRules.EditLookIdOf(postId) is not null || !Domain.Validation.FeedInputRules.IsId(postId))
            return null;
        var post = await repository.GetAsync<FeedPostEntity>(FeedPostEntity.GetPk(), FeedPostEntity.GetSk(postId), ct);
        return post is not null && FeedRules.IsLive(post, timeProvider.GetUtcNow().UtcDateTime) && FeedRules.HasOutfitPhoto(post)
            ? post.ImageUrls[0].Trim()
            : null;
    }
}

/// <summary>
/// IPublicImageReader over HTTPS GET. Guards: https only, the host must be the host of CatalogImages:PublicBaseUrl (the
/// URL comes from admin content, but nothing else is ever fetched), no redirects (the handler is built without them), the
/// client's timeout (10 s) and a size cap enforced on Content-Length and again while reading.
/// </summary>
public sealed class HttpPublicImageReader(HttpClient http, IOptionsMonitor<CatalogImageOptions> options, ILogger<HttpPublicImageReader> logger) : IPublicImageReader
{
    /// <summary>The handler of the production client: a redirect could lead to another host, so none is followed.</summary>
    public static HttpClient CreateClient() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>https, no credentials / odd port, and exactly the configured public catalog host.</summary>
    public static bool IsAllowed(string? url, string? publicHost, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrEmpty(publicHost) || !Uri.TryCreate(url, UriKind.Absolute, out var parsed))
            return false;
        if (parsed.Scheme != Uri.UriSchemeHttps || !parsed.IsDefaultPort || !string.IsNullOrEmpty(parsed.UserInfo)
            || !string.Equals(parsed.Host, publicHost, StringComparison.OrdinalIgnoreCase))
            return false;
        uri = parsed;
        return true;
    }

    public async Task<byte[]?> ReadAsync(string url, long maxBytes, CancellationToken ct)
    {
        if (maxBytes <= 0 || !IsAllowed(url, options.CurrentValue.PublicHost, out var uri))
            return null;
        try
        {
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > maxBytes)
                return null;
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                    return null;
                buffer.Write(chunk, 0, read);
            }
            return buffer.Length == 0 ? null : buffer.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("Public image {Path} could not be read ({Error})", uri.AbsolutePath, ex.GetType().Name);
            return null;
        }
    }
}
