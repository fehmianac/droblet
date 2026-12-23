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
    ILogger<CatalogProductLookup> logger) : ICatalogProductLookup
{
    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    public async Task<ProductSnapshot?> GetAsync(string productId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(productId))
            return null;
        var product = await catalog.GetProductAsync(productId, ct);
        // A beauty product has no wardrobe category: it is never a piece (try-on, look, "add to wardrobe", purchase prompt).
        if (product is null || CatalogRules.IsBeauty(product.Category))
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

    /// <summary>Downloads the product's first image for the try-on renderer. null = no usable image (the job fails and the credit is refunded).</summary>
    public async Task<ImageInput?> ReadImageAsync(ProductSnapshot product, CancellationToken ct)
    {
        var settings = options.CurrentValue;
        if (!IsAllowedImageUrl(product.ImageKey, settings.ImageHosts, out var uri))
            return Refused(product, null, string.IsNullOrWhiteSpace(product.ImageKey) ? "no_image" : "url_not_allowed");

        try
        {
            using var request = ImageRequest(uri);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (!response.IsSuccessStatusCode)
                return Refused(product, uri, $"status_{(int)response.StatusCode}");
            if (contentType is null || !ImageTypes.Contains(contentType))
                return Refused(product, uri, $"content_type_{contentType ?? "none"}");
            if (response.Content.Headers.ContentLength is { } length && length > settings.MaxImageBytes)
                return Refused(product, uri, $"too_large_{length}");

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > settings.MaxImageBytes)
                    return Refused(product, uri, "too_large");
                buffer.Write(chunk, 0, read);
            }
            return buffer.Length == 0 ? Refused(product, uri, "empty") : new ImageInput(buffer.ToArray(), contentType);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return Refused(product, uri, ex.GetType().Name);
        }
    }

    /// <summary>
    /// The GET of a product image. Brand CDNs refuse a request without a User-Agent (403), and pick the format from Accept:
    /// without one some answer AVIF, which neither the try-on model nor this reader takes. So both are always sent.
    /// </summary>
    public static HttpRequestMessage ImageRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (compatible; DrobletImageFetcher/1.0)");
        request.Headers.TryAddWithoutValidation("Accept", "image/webp,image/jpeg,image/png;q=0.9");
        return request;
    }

    /// <summary>Why a product image is unusable, logged once: the host only (catalog data, but never the path or query string).</summary>
    private ImageInput? Refused(ProductSnapshot product, Uri? uri, string reason)
    {
        logger.LogWarning("Product image unusable for product {ProductId} ({Host}): {Reason}", product.Id, uri?.Host ?? "-", reason);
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
