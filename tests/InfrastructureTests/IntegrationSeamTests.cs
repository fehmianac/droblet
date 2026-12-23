using System.Net;
using System.Net.Http.Headers;
using Domain.Entity;
using Domain.Enum;
using Domain.Options;
using Domain.Services;
using Domain.Services.Ai;
using Infrastructure.Services.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Shared;

namespace InfrastructureTests;

/// <summary>The seams between the wardrobe side (items, looks, trips, try-on) and the store / social side (catalog, content).</summary>
public class IntegrationSeamTests
{
    private const string Tenant = "tenant-a";
    private static readonly DateTime Now = WorkerTestHost.Now;

    private static async Task<ItemEntity> ItemAsync(WorkerTestHost host, string id, ItemCategory category, string? imageKey = null, string? global = null)
    {
        var item = new ItemEntity
        {
            Id = id, TenantId = Tenant, Name = id, Category = category, ColorIds = ["white"], Seasons = [Season.Spring],
            ImageKey = imageKey, OriginalImageKey = $"{StorageKeys.TenantRoot(Tenant)}items/{id}/original.jpg", GlobalImageKey = global,
            CreatedAt = Now, UpdatedAt = Now, Version = 1,
        };
        await host.Repository.SaveAsync(item);
        return item;
    }

    private static async Task ProductAsync(WorkerTestHost host, string id, ProductCategory category, bool retired = false, string? image = "https://cdn.example.com/p.webp")
    {
        await host.Repository.SaveAsync(new BrandEntity { Id = "brand-a", Name = "Marka A", CreatedAt = Now, UpdatedAt = Now });
        await host.Repository.SaveAsync(new CatalogProductEntity
        {
            Id = id, BrandId = "brand-a", Name = new() { ["tr"] = "Keten gömlek", ["en"] = "Linen shirt" }, Category = category,
            Colors = ["white", "not-a-colour"], Images = image is null ? [] : [image], PriceMinor = 1000, Retired = retired, CreatedAt = Now, UpdatedAt = Now,
        });
        host.Get<ICatalogService>().InvalidateCache();
    }

    // ── IClosetReader on real entities ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ClosetReader_Items_NeverExposeTheOriginalPhoto()
    {
        var host = new WorkerTestHost();
        var cleanKey = $"{StorageKeys.TenantRoot(Tenant)}items/a/clean.webp";
        await ItemAsync(host, "a", ItemCategory.Top, imageKey: cleanKey);
        await ItemAsync(host, "b", ItemCategory.Shoes);                                   // only an original photo
        await ItemAsync(host, "c", ItemCategory.Bag, global: "https://cdn.example.com/bag.webp");
        await ItemAsync(host, "d", ItemCategory.Top, imageKey: "tenants/other-tenant/items/x/clean.webp"); // foreign key: never signed

        var items = (await host.Get<IClosetReader>().GetItemsAsync(Tenant, default)).ToDictionary(i => i.Id);

        Assert.Contains("clean.webp", items["a"].ImageUrl);
        Assert.Null(items["b"].ImageUrl);
        Assert.Equal("https://cdn.example.com/bag.webp", items["c"].ImageUrl);
        Assert.Null(items["d"].ImageUrl);
        Assert.DoesNotContain(items.Values, i => i.ImageUrl?.Contains("original") == true);
        Assert.Equal(ItemCategory.Shoes, items["b"].Category);
        Assert.Empty(await host.Get<IClosetReader>().GetItemsAsync("tenant-b", default));
    }

    [Fact]
    public async Task ClosetReader_Looks_NewestFirst_DropDeletedPieces_KeepCatalogPieces()
    {
        var host = new WorkerTestHost();
        await ItemAsync(host, "top", ItemCategory.Top);
        async Task Look(string id, DateTime createdAt, params LookSlotValue[] slots) => await host.Repository.SaveAsync(new LookEntity
        {
            Id = id, TenantId = Tenant, Name = id, Occasion = Occasion.Office, Slots = slots.ToList(), CreatedAt = createdAt, UpdatedAt = createdAt, Version = 1,
        });
        await Look("old", Now.AddDays(-2), new LookSlotValue { Slot = OutfitSlot.Top, ItemId = "top" }, new LookSlotValue { Slot = OutfitSlot.Shoes, ItemId = "deleted" });
        await Look("new", Now, new LookSlotValue { Slot = OutfitSlot.BagAccessory, ProductId = "p1" }, new LookSlotValue { Slot = OutfitSlot.Top, ItemId = "top" });
        var reader = host.Get<IClosetReader>();

        var looks = await reader.GetLooksAsync(Tenant, default);
        var single = await reader.GetLookAsync(Tenant, "old", default);

        Assert.Equal(["new", "old"], looks.Select(l => l.Id).ToArray());
        Assert.Equal("office", looks[0].Occasion);
        Assert.Equal([(OutfitSlot.Top, "top", null), (OutfitSlot.BagAccessory, null, "p1")], looks[0].Pieces.Select(p => (p.Slot, p.ItemId, p.ProductId)).ToArray());
        Assert.Equal("top", Assert.Single(single!.Pieces).ItemId);
        Assert.Null(await reader.GetLookAsync(Tenant, "nope", default));
        Assert.Null(await reader.GetLookAsync("tenant-b", "old", default)); // an id only resolves inside its own tenant
    }

    [Fact]
    public async Task ClosetReader_Trips_OnlyFinishedOnes_CityAndMonthOnly()
    {
        var host = new WorkerTestHost(); // clock: 2026-11-18
        async Task Trip(string id, string start, string end, string? cityName) => await host.Repository.SaveAsync(new TripEntity
        {
            Id = id, TenantId = Tenant, CityId = "2988507", CityName = cityName, StartDate = start, EndDate = end, CreatedAt = Now, UpdatedAt = Now, Version = 1,
        });
        await Trip("past", "2026-10-29", "2026-11-02", "Paris");
        await Trip("ongoing", "2026-11-16", "2026-11-18", "Roma");
        await Trip("future", "2026-12-01", "2026-12-05", "Londra");
        await Trip("unnamed", "2026-09-01", "2026-09-03", null);

        var trips = await host.Get<IClosetReader>().GetCompletedTripsAsync(Tenant, default);

        Assert.Equal([new ClosetTrip("past", "Paris", "2026-10"), new ClosetTrip("unnamed", "2988507", "2026-09")], trips);
    }

    [Fact]
    public async Task WardrobeMatcher_UsesRealItems()
    {
        var host = new WorkerTestHost();
        await ItemAsync(host, "white-top", ItemCategory.Top);
        await ItemAsync(host, "white-skirt", ItemCategory.Bottom);
        var skirt = new CatalogProductEntity { Id = "p", BrandId = "b", Category = ProductCategory.Skirt, Colors = ["red"], CreatedAt = Now };
        var shoes = new CatalogProductEntity { Id = "s", BrandId = "b", Category = ProductCategory.Shoes, Colors = ["black"], CreatedAt = Now };
        var matcher = host.Get<IWardrobeMatcher>();

        var match = await matcher.MatchProductAsync(Tenant, skirt, default);
        var complete = await matcher.CompleteAsync(Tenant, ["white-top"], [skirt, shoes], null, null, 3, default);

        Assert.Equal("white-top", Assert.Single(match.CompatibleItems).Id);   // the skirt it already owns fills the same slot
        Assert.Equal([ProductSlot.Bottom, ProductSlot.Shoes], complete.Select(c => c.Slot).ToArray());
    }

    // ── ICatalogProductLookup / IEditLookLookup on the real catalog ─────────────────────────────────────────────

    [Theory]
    [InlineData(ProductCategory.Shirt, ItemCategory.Top)]
    [InlineData(ProductCategory.Activewear, ItemCategory.Top)]
    [InlineData(ProductCategory.Jeans, ItemCategory.Bottom)]
    [InlineData(ProductCategory.Coat, ItemCategory.Outerwear)]
    [InlineData(ProductCategory.Dress, ItemCategory.Dress)]
    [InlineData(ProductCategory.Swimwear, ItemCategory.Beachwear)]
    [InlineData(ProductCategory.Skiwear, ItemCategory.Skiwear)]
    [InlineData(ProductCategory.Bag, ItemCategory.Bag)]
    [InlineData(ProductCategory.Accessory, ItemCategory.Accessory)]
    public void ProductCategory_MapsToWardrobeCategory(ProductCategory product, ItemCategory expected) =>
        Assert.Equal(expected, CatalogRules.ItemCategoryOf(product));

    [Fact]
    public void EveryProductCategory_FitsItsDefaultOutfitSlot()
    {
        foreach (var category in Enum.GetValues<ProductCategory>())
        {
            var item = CatalogRules.ItemCategoryOf(category);
            Assert.True(OutfitSlotRules.Accepts(OutfitSlotRules.DefaultSlot(item), item), category.ToString());
        }
    }

    [Fact]
    public async Task ProductLookup_ReadsTheRealCatalog()
    {
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        await ProductAsync(host, "gone", ProductCategory.Bag, retired: true);
        var lookup = host.Get<ICatalogProductLookup>();

        var product = await lookup.GetAsync("p1", default);

        Assert.Equal(("Keten gömlek", "brand-a", "Marka A", ItemCategory.Top, "https://cdn.example.com/p.webp", false),
            (product!.Name, product.BrandId, product.BrandName, product.Category, product.ImageKey, product.Retired));
        Assert.True((await lookup.GetAsync("gone", default))!.Retired);
        Assert.Null(await lookup.GetAsync("unknown", default));
        Assert.Null(await lookup.GetAsync("", default));
    }

    private static (CatalogProductLookup Lookup, StubHandler Handler) Lookup(WorkerTestHost host, Func<HttpRequestMessage, HttpResponseMessage> respond, CatalogOptions? options = null)
    {
        var handler = new StubHandler(respond);
        return (new CatalogProductLookup(host.Get<ICatalogService>(), new FixedLanguage("en"), new HttpClient(handler),
            Fixtures.Monitor(options ?? new CatalogOptions()), NullLogger<CatalogProductLookup>.Instance), handler);
    }

    private static HttpResponseMessage Image(byte[] data, string contentType = "image/webp") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) { Headers = { ContentType = new MediaTypeHeaderValue(contentType) } } };

    [Fact]
    public async Task ProductLookup_ReadImage_DownloadsTheFirstImage_ForTryOn()
    {
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        var (lookup, handler) = Lookup(host, _ => Image([1, 2, 3]));

        var product = await lookup.GetAsync("p1", default);
        var image = await lookup.ReadImageAsync(product!, default);

        Assert.Equal("Linen shirt", product!.Name); // request language
        Assert.Equal(("image/webp", 3), (image!.ContentType, image.Data.Length));
        Assert.Equal("https://cdn.example.com/p.webp", Assert.Single(handler.Requests).Uri.ToString());
    }

    [Fact]
    public async Task ProductLookup_ReadImage_RefusesAnythingThatIsNotASmallImage()
    {
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        await ProductAsync(host, "no-image", ProductCategory.Shirt, image: null);
        var small = new CatalogOptions { MaxImageBytes = 2 };

        async Task<ImageInput?> Read(Func<HttpRequestMessage, HttpResponseMessage> respond, CatalogOptions? options = null, string id = "p1")
        {
            var (lookup, _) = Lookup(host, respond, options);
            return await lookup.ReadImageAsync((await lookup.GetAsync(id, default))!, default);
        }

        Assert.Null(await Read(_ => Image([1, 2, 3], "text/html")));
        Assert.Null(await Read(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        Assert.Null(await Read(_ => Image([1, 2, 3]), small));
        Assert.Null(await Read(_ => Image([])));
        Assert.Null(await Read(_ => throw new HttpRequestException("down")));
        Assert.Null(await Read(_ => Image([1]), id: "no-image"));
        Assert.Null(await Read(_ => Image([1]), new CatalogOptions { ImageHosts = ["images.brand.com"] }));
        Assert.NotNull(await Read(_ => Image([1]), new CatalogOptions { ImageHosts = ["example.com"] })); // sub-domain of an allowed host
    }

    [Fact]
    public async Task ProductLookup_ReadImage_SendsAUserAgentAndAsksForFormatsTheModelTakes()
    {
        // Brand CDNs answer 403 without a User-Agent and may send AVIF without an Accept: try-on then failed as "source deleted".
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        HttpRequestMessage? sent = null;
        var (lookup, _) = Lookup(host, r => { sent = r; return Image([1]); });

        Assert.NotNull(await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default));
        Assert.NotEmpty(sent!.Headers.UserAgent);
        var accept = sent.Headers.Accept.Select(a => a.MediaType).ToList();
        Assert.Contains("image/jpeg", accept);
        Assert.DoesNotContain("image/avif", accept);
    }

    [Fact]
    public async Task ProductLookup_ReadImage_FollowsRedirects_OnlyInsideTheAllowedHosts()
    {
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        static HttpResponseMessage Redirect(string to) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } };
        var allowed = new CatalogOptions { ImageHosts = ["example.com"] };

        // Same allowed host family, absolute and relative: followed.
        var (lookup, handler) = Lookup(host, r => r.RequestUri!.AbsolutePath switch
        {
            "/p.webp" => Redirect("https://img.example.com/moved.webp"),
            "/moved.webp" => Redirect("/final.webp"),
            _ => Image([1, 2]),
        }, allowed);
        Assert.NotNull(await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default));
        Assert.Equal(["https://cdn.example.com/p.webp", "https://img.example.com/moved.webp", "https://img.example.com/final.webp"],
            handler.Requests.Select(r => r.Uri.ToString()));

        // Another host, plain http or a loop: refused without fetching it.
        (lookup, handler) = Lookup(host, _ => Redirect("https://evil.test/x.webp"), allowed);
        Assert.Null(await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default));
        Assert.Single(handler.Requests);
        (lookup, _) = Lookup(host, _ => Redirect("http://cdn.example.com/p.webp"), allowed);
        Assert.Null(await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default));
        (lookup, handler) = Lookup(host, _ => Redirect("https://cdn.example.com/p.webp"), allowed);
        Assert.Null(await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default));
        Assert.Equal(CatalogProductLookup.MaxImageRedirects + 1, handler.Requests.Count);
    }

    [Fact]
    public async Task ProductLookup_ReadImage_AnAvifAnswer_IsAskedForOnceMoreAsJpeg()
    {
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        byte[] avif = [0, 0, 0, 0x1C, .. "ftypavif"u8, 0, 0, 0, 0];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1];

        var (lookup, handler) = Lookup(host, r => r.Headers.Accept.Count == 1 ? Image(jpeg, "image/jpeg") : Image(avif, "image/avif"));
        var image = await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default);
        Assert.Equal("image/jpeg", image!.ContentType);
        Assert.Equal(2, handler.Requests.Count);

        // AVIF under a JPEG name: also asked again.
        (lookup, handler) = Lookup(host, r => r.Headers.Accept.Count == 1 ? Image(jpeg, "image/jpeg") : Image(avif, "image/jpeg"));
        Assert.Equal(jpeg, (await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default))!.Data);

        // Still AVIF: refused (the try-on fails with the piece named, the credit refunded).
        (lookup, _) = Lookup(host, _ => Image(avif, "image/avif"));
        Assert.Null(await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDB }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }, "image/png")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x3C, 0x68, 0x74, 0x6D, 0x6C }, null)]
    public async Task ProductLookup_ReadImage_AGenericType_IsReadFromTheBytes(byte[] data, string? expected)
    {
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        Assert.Equal(expected, CatalogProductLookup.SniffImageType(data));
        var (lookup, _) = Lookup(host, _ => Image(data, "application/octet-stream"));
        Assert.Equal(expected, (await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default))?.ContentType);
    }

    private sealed class FakeTranscoder : IImageTranscoder
    {
        public int Calls { get; private set; }
        public ImageInput? ToWebp(byte[] data)
        {
            Calls++;
            return new ImageInput([.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8], "image/webp");
        }
    }

    [Fact]
    public async Task ProductLookup_ReadImage_WithATranscoder_TurnsAvifIntoWebp_InOneRequest()
    {
        // Lululemon's CDN answers AVIF whatever is asked: the TryOn worker converts it instead of asking again.
        var host = new WorkerTestHost();
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        byte[] avif = [0, 0, 0, 0x1C, .. "ftypavif"u8, 0, 0, 0, 0];
        var transcoder = new FakeTranscoder();
        var handler = new StubHandler(_ => Image(avif, "image/avif"));
        var lookup = new CatalogProductLookup(host.Get<ICatalogService>(), new FixedLanguage("en"), new HttpClient(handler),
            Fixtures.Monitor(new CatalogOptions()), NullLogger<CatalogProductLookup>.Instance, transcoder);

        var image = await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default);

        Assert.Equal("image/webp", image!.ContentType);
        Assert.Equal((1, 1), (transcoder.Calls, handler.Requests.Count));

        // AVIF under a JPEG name is converted too; a real JPEG never goes through it.
        handler = new StubHandler(_ => Image(avif, "image/jpeg"));
        lookup = new CatalogProductLookup(host.Get<ICatalogService>(), new FixedLanguage("en"), new HttpClient(handler),
            Fixtures.Monitor(new CatalogOptions()), NullLogger<CatalogProductLookup>.Instance, transcoder);
        Assert.Equal("image/webp", (await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default))!.ContentType);
        handler = new StubHandler(_ => Image([0xFF, 0xD8, 0xFF, 1], "image/jpeg"));
        lookup = new CatalogProductLookup(host.Get<ICatalogService>(), new FixedLanguage("en"), new HttpClient(handler),
            Fixtures.Monitor(new CatalogOptions()), NullLogger<CatalogProductLookup>.Instance, transcoder);
        Assert.Equal("image/jpeg", (await lookup.ReadImageAsync((await lookup.GetAsync("p1", default))!, default))!.ContentType);
        Assert.Equal(2, transcoder.Calls);
    }

    [Theory]
    [InlineData("https://cdn.example.com/a.webp", true)]
    [InlineData("http://cdn.example.com/a.webp", false)]
    [InlineData("https://user:pw@cdn.example.com/a.webp", false)]
    [InlineData("https://localhost/a.webp", false)]
    [InlineData("https://127.0.0.1/a.webp", false)]
    [InlineData("https://169.254.169.254/latest/meta-data", false)]
    [InlineData("catalog/bag.webp", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ProductImageUrl_HttpsDnsHostsOnly(string? url, bool allowed) =>
        Assert.Equal(allowed, CatalogProductLookup.IsAllowedImageUrl(url, [], out _));

    [Fact]
    public async Task EditLookLookup_ResolvesWeeklyEditVariants_AndCollectionLooks()
    {
        var host = new WorkerTestHost();
        EditLook Look(string id) => new()
        {
            Id = id, Day = 1, Title = new() { ["tr"] = "Ofis" },
            Variants =
            [
                new EditLookVariant { PriceBand = PriceBand.LuxuryTouch, ProductIds = ["lx-1", "lx-2"] },
                new EditLookVariant { PriceBand = PriceBand.HighStreet, ProductIds = ["hs-1"] },
            ],
        };
        WeeklyEditEntity Edit(string id, bool published, bool retired = false) => new()
        {
            Id = id, Segment = Segment.Women, WeekStart = "2026-11-16", Title = new() { ["tr"] = "Edit" }, Looks = [Look($"{id}-d1")],
            Published = published, Retired = retired, CreatedAt = Now, UpdatedAt = Now,
        };
        await host.Repository.SaveAsync(Edit("live", published: true));
        await host.Repository.SaveAsync(Edit("draft", published: false));
        await host.Repository.SaveAsync(Edit("old", published: true, retired: true));
        await host.Repository.SaveAsync(new ContentCollectionEntity { Id = "creator-1", Kind = ContentCollectionKind.Creator, Title = new() { ["tr"] = "Koleksiyon" }, CreatedAt = Now, UpdatedAt = Now });
        await host.Repository.SaveAsync(new ContentLookEntity { Id = "look-1", CollectionId = "creator-1", Title = new() { ["tr"] = "Look" }, ProductIds = ["p1"], CreatedAt = Now, UpdatedAt = Now });
        await ProductAsync(host, "p1", ProductCategory.Shirt);
        var lookup = host.Get<IEditLookLookup>();

        Assert.Equal(["hs-1"], await lookup.GetProductIdsAsync("live-d1", default));                     // first price band
        Assert.Equal(["lx-1", "lx-2"], await lookup.GetProductIdsAsync("live-d1@luxuryTouch", default));
        Assert.Equal(["p1"], await lookup.GetProductIdsAsync("creator-1/look-1", default));
        Assert.Null(await lookup.GetProductIdsAsync("draft-d1", default));
        Assert.Null(await lookup.GetProductIdsAsync("old-d1", default));
        Assert.Null(await lookup.GetProductIdsAsync("live-d1@gold", default));
        Assert.Null(await lookup.GetProductIdsAsync("creator-1/nope", default));
        Assert.Null(await lookup.GetProductIdsAsync("nope/look-1", default));
        Assert.Null(await lookup.GetProductIdsAsync("", default));
    }

    [Fact]
    public async Task FeedPostLookup_OnlyLivePostsResolve()
    {
        var host = new WorkerTestHost(); // clock: 2026-11-18
        async Task Post(string id, DateTime publishAt, bool published = true, bool retired = false) => await host.Repository.SaveAsync(new FeedPostEntity
        {
            Id = id, Author = new FeedAuthor { Kind = FeedAuthorKind.Edit, Name = new() { ["tr"] = "Droblet Edit" } }, Occasion = Occasion.Office,
            Title = new() { ["tr"] = "Ofis" }, ImageUrls = ["https://img.example/f.jpg"], ProductIds = ["p1", "p2"], PublishAt = publishAt,
            Published = published, Retired = retired, CreatedAt = Now, UpdatedAt = Now,
        });
        await Post("live", Now.AddHours(-1));
        await Post("draft", Now.AddHours(-1), published: false);
        await Post("scheduled", Now.AddHours(1));
        await Post("gone", Now.AddHours(-1), retired: true);
        var lookup = host.Get<IFeedPostLookup>();

        Assert.Equal(["p1", "p2"], await lookup.GetProductIdsAsync("live", default));
        Assert.Null(await lookup.GetProductIdsAsync("draft", default));
        Assert.Null(await lookup.GetProductIdsAsync("scheduled", default));
        Assert.Null(await lookup.GetProductIdsAsync("gone", default));
        Assert.Null(await lookup.GetProductIdsAsync("nope", default));
        Assert.Null(await lookup.GetProductIdsAsync("bad id#", default));
    }

    [Fact]
    public async Task FeedPostLookup_OutfitPhoto_OnlyALiveSplitPostHasOne()
    {
        var host = new WorkerTestHost();
        async Task Post(string id, bool pieces, bool published = true) => await host.Repository.SaveAsync(new FeedPostEntity
        {
            Id = id, Author = new FeedAuthor { Kind = FeedAuthorKind.Edit, Name = new() { ["tr"] = "Droblet Edit" } }, Occasion = Occasion.Office,
            Title = new() { ["tr"] = "Ofis" }, ImageUrls = [$"https://img.example/{id}.jpg", "https://img.example/second.jpg"],
            Pieces = pieces ? [new FeedPostPiece { Category = ItemCategory.Dress, ImageUrl = $"https://img.example/{id}-p1.webp" }] : [],
            PublishAt = Now.AddHours(-1), Published = published, CreatedAt = Now, UpdatedAt = Now,
        });
        await Post("split", pieces: true);
        await Post("plain", pieces: false);
        await Post("draft", pieces: true, published: false);
        var lookup = host.Get<IFeedPostLookup>();

        Assert.Equal("https://img.example/split.jpg", await lookup.GetOutfitPhotoUrlAsync("split", default));   // the first image
        Assert.Null(await lookup.GetOutfitPhotoUrlAsync("plain", default));
        Assert.Null(await lookup.GetOutfitPhotoUrlAsync("draft", default));
        Assert.Null(await lookup.GetOutfitPhotoUrlAsync("nope", default));
        Assert.Null(await lookup.GetOutfitPhotoUrlAsync("e_edit-look", default));                               // weekly-edit fallback: never
        Assert.Null(await lookup.GetOutfitPhotoUrlAsync("bad id#", default));
    }

    // ── IPublicImageReader: only the public catalog host, https, capped ─────────────────────────────────────────

    private sealed class CountingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request));
        }
    }

    private static (HttpPublicImageReader Reader, CountingHandler Handler) PublicReader(Func<HttpRequestMessage, HttpResponseMessage> respond, string baseUrl = "https://catalog.test")
    {
        var handler = new CountingHandler(respond);
        var options = new TestOptionsMonitor<CatalogImageOptions>(new CatalogImageOptions { PublicBaseUrl = baseUrl });
        return (new HttpPublicImageReader(new HttpClient(handler), options, NullLogger<HttpPublicImageReader>.Instance), handler);
    }

    private sealed class TestOptionsMonitor<T>(T value) : Microsoft.Extensions.Options.IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    [Fact]
    public async Task PublicImageReader_ReadsOnlyHttpsUrlsOfTheCatalogHost()
    {
        var (reader, handler) = PublicReader(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });

        Assert.Equal([1, 2, 3], await reader.ReadAsync("https://catalog.test/catalog/feed/a.jpg", 100, default));
        Assert.Null(await reader.ReadAsync("http://catalog.test/catalog/feed/a.jpg", 100, default));            // not https
        Assert.Null(await reader.ReadAsync("https://evil.example/catalog/feed/a.jpg", 100, default));           // another host
        Assert.Null(await reader.ReadAsync("https://sub.catalog.test/a.jpg", 100, default));                    // not a sub-domain either
        Assert.Null(await reader.ReadAsync("https://catalog.test.evil.example/a.jpg", 100, default));
        Assert.Null(await reader.ReadAsync("https://user@catalog.test/a.jpg", 100, default));
        Assert.Null(await reader.ReadAsync("https://catalog.test:8443/a.jpg", 100, default));
        Assert.Null(await reader.ReadAsync("https://169.254.169.254/latest/meta-data", 100, default));
        Assert.Null(await reader.ReadAsync("not a url", 100, default));
        Assert.Single(handler.Requests);                                                                         // nothing else was ever fetched
    }

    [Fact]
    public async Task PublicImageReader_NoConfiguredHost_TooLarge_NotFound_NetworkError_AreNull()
    {
        var (unconfigured, unconfiguredHandler) = PublicReader(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) }, baseUrl: "");
        var (large, _) = PublicReader(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[101]) });
        var (missing, _) = PublicReader(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var (redirect, redirectHandler) = PublicReader(_ => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/x.jpg") } });
        var (down, _) = PublicReader(_ => throw new HttpRequestException("down"));
        const string url = "https://catalog.test/catalog/feed/a.jpg";

        Assert.Null(await unconfigured.ReadAsync(url, 100, default));
        Assert.Empty(unconfiguredHandler.Requests);
        Assert.Null(await large.ReadAsync(url, 100, default));
        Assert.Null(await missing.ReadAsync(url, 100, default));
        Assert.Null(await redirect.ReadAsync(url, 100, default));       // a redirect is an answer, never followed
        Assert.Single(redirectHandler.Requests);
        Assert.Null(await down.ReadAsync(url, 100, default));
    }

    // ── IMorningOutfitCheck on plan days ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task MorningOutfitCheck_NeedsAPlannedLookThatStillExists()
    {
        var host = new WorkerTestHost();
        async Task Plan(string date, string? lookId, Occasion? occasion = null) => await host.Repository.SaveAsync(
            new PlanDayEntity { TenantId = Tenant, Date = date, LookId = lookId, Occasion = occasion, UpdatedAt = Now, Version = 1 });
        await host.Repository.SaveAsync(new LookEntity
        {
            Id = "look-1", TenantId = Tenant, Slots = [new LookSlotValue { Slot = OutfitSlot.Top, ItemId = "top" }], CreatedAt = Now, UpdatedAt = Now, Version = 1,
        });
        await Plan("2026-11-18", "look-1");
        await Plan("2026-11-19", null, Occasion.Office);   // occasion only
        await Plan("2026-11-20", "deleted-look");
        var check = host.Get<IMorningOutfitCheck>();

        Assert.True(await check.HasOutfitForTodayAsync(Tenant, "2026-11-18", default));
        Assert.False(await check.HasOutfitForTodayAsync(Tenant, "2026-11-19", default));
        Assert.False(await check.HasOutfitForTodayAsync(Tenant, "2026-11-20", default));
        Assert.False(await check.HasOutfitForTodayAsync(Tenant, "2026-11-21", default));
        Assert.False(await check.HasOutfitForTodayAsync("tenant-b", "2026-11-18", default));
        Assert.False(await check.HasOutfitForTodayAsync(Tenant, "18.11.2026", default));
    }

    // ── Weather for Today / trips through the Open-Meteo backed service ─────────────────────────────────────────

    private sealed class Provider : IWeatherProvider
    {
        public bool Down { get; set; }
        public List<int> RequestedDays { get; } = [];
        public List<string> Searches { get; } = [];
        public Task<IReadOnlyList<DailyForecast>> GetDailyAsync(double latitude, double longitude, int days, CancellationToken ct)
        {
            if (Down) throw new WeatherUnavailableException("down");
            RequestedDays.Add(days);
            return Task.FromResult<IReadOnlyList<DailyForecast>>(Enumerable.Range(0, days)
                .Select(i => new DailyForecast(new DateOnly(2026, 11, 18).AddDays(i).ToString("yyyy-MM-dd"), 7.4 + i, 14.5 + i, WeatherCondition.Showers, 80, 60)).ToList());
        }
        public Task<IReadOnlyList<CityDto>> SearchCitiesAsync(string query, string language, int count, CancellationToken ct)
        {
            if (Down) throw new WeatherUnavailableException("down");
            Searches.Add(query);
            return Task.FromResult<IReadOnlyList<CityDto>>(query.Trim().Equals("London", StringComparison.OrdinalIgnoreCase)
                ? [new CityDto("2643743", "London", "England", "United Kingdom", "GB", 51.50853, -0.12574, "Europe/London")]
                : []);
        }
    }

    private sealed class NoEvents : Domain.Manager.IEventManager
    {
        public Task PublishAsync(Domain.Events.IJobRequestedEvent jobEvent, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static WorkerTestHost WeatherHost(Provider provider) => new(s =>
    {
        s.AddSingleton<IWeatherProvider>(provider);
        s.AddSingleton<Domain.Manager.IEventManager>(new NoEvents());
    });

    [Fact]
    public async Task Today_ReturnsWeather_ByCoordinates_OrProfileCity_AndNullWhenUnknownOrDown()
    {
        var provider = new Provider();
        var host = WeatherHost(provider);
        await host.Repository.SaveAsync(new TenantEntity { Id = Tenant, CityId = "745044" });
        await host.Repository.SaveAsync(new TenantEntity { Id = "no-city" });
        await host.Repository.SaveAsync(new CityEntity { Id = "745044", Name = new() { ["tr"] = "İstanbul" }, Latitude = 41.01, Longitude = 28.95 });
        var plan = host.Get<IPlanService>();
        var today = new DateOnly(2026, 11, 18);

        var byLocation = await plan.GetTodayAsync("no-city", today, 41.0, 29.0, default);
        var byCity = await plan.GetTodayAsync(Tenant, today, null, null, default);
        var unknown = await plan.GetTodayAsync("no-city", today, null, null, default);
        var beyondHorizon = await plan.GetTodayAsync(Tenant, today.AddDays(30), null, null, default);
        provider.Down = true;
        var down = await plan.GetTodayAsync("no-city", today, 10.0, 10.0, default); // nothing cached for this location

        Assert.Equal(new Domain.Domain.WeatherDto("2026-11-18", 7, 15, WeatherCondition.Showers, 60), byLocation.Weather);
        Assert.Equal(byLocation.Weather, byCity.Weather);
        Assert.Null(unknown.Weather);
        Assert.Null(beyondHorizon.Weather);
        Assert.Null(down.Weather);
    }

    [Fact]
    public async Task TripDetail_CarriesTheForecastOfItsDays()
    {
        var host = WeatherHost(new Provider());
        await host.Repository.SaveAsync(new CityEntity { Id = "745044", Name = new() { ["tr"] = "İstanbul" }, Latitude = 41.01, Longitude = 28.95 });
        await host.Repository.SaveAsync(new TripEntity
        {
            Id = "trip-1", TenantId = Tenant, CityId = "745044", StartDate = "2026-11-19", EndDate = "2026-11-20", CreatedAt = Now, UpdatedAt = Now, Version = 1,
        });
        await host.Repository.SaveAsync(new TripDayEntity { TenantId = Tenant, TripId = "trip-1", Date = "2026-11-19" });
        await host.Repository.SaveAsync(new TripDayEntity { TenantId = Tenant, TripId = "trip-1", Date = "2026-11-20" });

        var detail = await host.Get<ITripService>().GetAsync(Tenant, "trip-1", default);

        Assert.Equal([(8, WeatherCondition.Showers), (9, WeatherCondition.Showers)],
            detail!.Days.Select(d => (d.Weather!.MinTempC, d.Weather.Condition)).ToArray());
    }

    private static TripEntity Trip(string id, string start, string end, string cityId = "2643743", string? cityName = "London") => new()
    {
        Id = id, TenantId = Tenant, CityId = cityId, CityName = cityName, StartDate = start, EndDate = end, CreatedAt = Now, UpdatedAt = Now, Version = 1,
    };

    private static CityEntity London() => new() { Id = "2643743", Name = new() { ["en"] = "London" }, Latitude = 51.51, Longitude = -0.13 };

    [Fact]
    public async Task TripDetail_CarriesTheWholeTripForecast_BeforeAnythingIsPacked_UpToTheSixteenDayHorizon()
    {
        // The reported case: today 18 Nov, trip 25–29 Nov (7–11 days ahead), nothing packed yet (no TripDay rows).
        var provider = new Provider();
        var host = WeatherHost(provider);
        await host.Repository.SaveAsync(London());
        await host.Repository.SaveAsync(Trip("trip-1", "2026-11-25", "2026-11-29"));

        var detail = await host.Get<ITripService>().GetAsync(Tenant, "trip-1", default);

        Assert.Empty(detail!.Days);
        Assert.Equal(Domain.Domain.TripForecastStatus.Available, detail.Forecast!.Status);
        Assert.Equal(["2026-11-25", "2026-11-26", "2026-11-27", "2026-11-28", "2026-11-29"], detail.Forecast.Days.Select(d => d.Date).ToArray());
        Assert.Equal("2026-12-03", detail.Forecast.HorizonEnd);                     // 16 days, today included
        Assert.Equal([IWeatherService.HorizonDays], provider.RequestedDays);
    }

    [Fact]
    public async Task TripForecast_Status_PartialBeyondRangePastUnavailableNoLocation()
    {
        var provider = new Provider();
        var host = WeatherHost(provider);
        await host.Repository.SaveAsync(London());
        await host.Repository.SaveAsync(Trip("partial", "2026-12-01", "2026-12-06"));
        await host.Repository.SaveAsync(Trip("beyond", "2026-12-20", "2026-12-24"));
        await host.Repository.SaveAsync(Trip("past", "2026-11-01", "2026-11-05"));
        await host.Repository.SaveAsync(Trip("nowhere", "2026-11-20", "2026-11-21", cityId: "unknown-id", cityName: "Qwxzzyq"));
        await host.Repository.SaveAsync(Trip("by-name", "2026-11-20", "2026-11-21", cityId: "stale-id", cityName: "London"));
        await host.Repository.SaveAsync(Trip("down", "2026-11-20", "2026-11-21", cityId: "745044", cityName: null));
        await host.Repository.SaveAsync(new CityEntity { Id = "745044", Name = new() { ["tr"] = "İstanbul" }, Latitude = 41.01, Longitude = 28.95 });
        var trips = host.Get<ITripService>();

        async Task<Domain.Domain.TripForecastDto> Of(string id) => (await trips.GetAsync(Tenant, id, default))!.Forecast!;
        var partial = await Of("partial");
        var beyond = await Of("beyond");
        var past = await Of("past");
        var nowhere = await Of("nowhere");
        var byName = await Of("by-name");
        provider.Down = true;
        var down = await Of("down");                                                  // nothing cached for İstanbul

        Assert.Equal((Domain.Domain.TripForecastStatus.Partial, 3), (partial.Status, partial.Days.Count)); // 1–3 Dec known
        Assert.Equal((Domain.Domain.TripForecastStatus.BeyondRange, 0, "2026-12-03"), (beyond.Status, beyond.Days.Count, beyond.HorizonEnd));
        Assert.Equal(Domain.Domain.TripForecastStatus.Past, past.Status);
        Assert.Equal(Domain.Domain.TripForecastStatus.NoLocation, nowhere.Status);
        Assert.Equal((Domain.Domain.TripForecastStatus.Available, 2), (byName.Status, byName.Days.Count)); // unknown id → geocoded by name
        Assert.Equal(Domain.Domain.TripForecastStatus.Unavailable, down.Status);
    }

    [Fact]
    public async Task CreateTrip_WithoutCityId_GeocodesTheName_UnresolvableIs422_ProviderDownThrows()
    {
        var provider = new Provider();
        var host = WeatherHost(provider);
        var trips = host.Get<ITripService>();

        var typed = await trips.CreateAsync(Tenant, new CreateTripCommand("01M7RXG2H88YETZ4EKG5C4WRV1", "", " London ", "2026-11-25", "2026-11-29"), default);
        var picked = await trips.CreateAsync(Tenant, new CreateTripCommand("01M7RXG2H88YETZ4EKG5C4WRV2", "2643743", "Londra", "2026-11-25", "2026-11-29"), default);
        var nowhere = await trips.CreateAsync(Tenant, new CreateTripCommand("01M7RXG2H88YETZ4EKG5C4WRV3", "", "Qwxzzyq", "2026-11-25", "2026-11-29"), default);
        provider.Down = true;

        Assert.Equal((ResultKind.Created, "2643743", "London"), (typed.Kind, typed.Value!.CityId, typed.Value.CityName));
        Assert.Equal(("2643743", "Londra"), (picked.Value!.CityId, picked.Value.CityName)); // a picked city is stored as sent, no lookup
        Assert.Equal((ResultKind.Invalid, Domain.Constant.ErrorCodes.TripCityNotFound), (nowhere.Kind, nowhere.Code));
        Assert.Equal(["London", "Qwxzzyq"], provider.Searches);
        await Assert.ThrowsAsync<WeatherUnavailableException>(() =>
            trips.CreateAsync(Tenant, new CreateTripCommand("01M7RXG2H88YETZ4EKG5C4WRV4", "", "London", "2026-11-25", "2026-11-29"), default));
        Assert.Null(await trips.GetAsync(Tenant, "01M7RXG2H88YETZ4EKG5C4WRV3", default));
    }

    [Fact]
    public void TripForecast_TakesOnlyTripDays_InOrder_AndReadsBeyondRangeOnlyAfterTheHorizon()
    {
        var horizon = Enumerable.Range(0, 16)
            .Select(i => new DailyForecast(new DateOnly(2026, 11, 19).AddDays(i).ToString("yyyy-MM-dd"), 5, 10 + i, WeatherCondition.Cloudy)).Reverse().ToList();

        var inside = Infrastructure.Services.TripService.TripForecast(["2026-11-25", "2026-11-26"], horizon);
        var lastDay = Infrastructure.Services.TripService.TripForecast(["2026-12-04", "2026-12-05"], horizon);
        var after = Infrastructure.Services.TripService.TripForecast(["2026-12-05"], horizon);
        var none = Infrastructure.Services.TripService.TripForecast(["2026-11-25"], []);

        Assert.Equal(Domain.Domain.TripForecastStatus.Available, inside.Status);
        Assert.Equal(["2026-11-25", "2026-11-26"], inside.Days.Select(d => d.Date).ToArray());
        Assert.Equal((Domain.Domain.TripForecastStatus.Partial, 1), (lastDay.Status, lastDay.Days.Count)); // the horizon end is inclusive
        Assert.Equal(Domain.Domain.TripForecastStatus.BeyondRange, after.Status);
        Assert.Equal(Domain.Domain.TripForecastStatus.Unavailable, none.Status);
    }

    [Theory]
    [InlineData(WeatherCondition.Drizzle, true)]
    [InlineData(WeatherCondition.Showers, true)]
    [InlineData(WeatherCondition.Thunderstorm, true)]
    [InlineData(WeatherCondition.Snow, true)]
    [InlineData(WeatherCondition.Fog, false)]
    [InlineData(WeatherCondition.PartlyCloudy, false)]
    [InlineData(WeatherCondition.Unknown, false)]
    public void WetConditions_WantAnOuterLayer(WeatherCondition condition, bool wet) => Assert.Equal(wet, WeatherRules.IsWet(condition));
}
