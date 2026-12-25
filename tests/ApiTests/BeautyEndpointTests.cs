using System.Net;
using Domain.Domain;
using Domain.Entity;
using Domain.Enum;
using Domain.Events;
using Domain.Extensions;
using Domain.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ApiTests;

/// <summary>Güzellik çantası (request 2026-12-23 §4): photo → recognition job, the form, the bag, removal. No AI runs here.</summary>
public class BeautyEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<string> UploadAsync(HttpClient client)
    {
        var uploads = await (await client.PostJsonAsync("v1/tenant/item/upload-url", new { count = 1, contentType = "image/jpeg" })).ReadAsync<ItemUploadsDto>();
        var upload = Assert.Single(uploads.Uploads);
        await factory.Storage.PutAsync(upload.Fields["key"], Tests.Shared.TestImages.JpegWithExif(), "image/jpeg", default);
        return upload.UploadId;
    }

    [Fact]
    public async Task Photo_QueuesOneRecognitionJob_DraftIsNotListed_UntilSaved()
    {
        var (client, auth) = await factory.RegisterAsync();
        var uploadId = await UploadAsync(client);

        var started = await client.PostJsonAsync("v1/tenant/beauty", new { uploadId, requestId = Ulid.New() });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var draft = await started.ReadAsync<BeautyItemDto>();
        Assert.Equal((uploadId, BeautyItemStatus.Recognizing, false), (draft.Id, draft.Status, draft.Saved));
        var queued = Assert.Single(factory.Events.Of<ItemProcessRequestedEvent>(auth.TenantId), e => e.Beauty);
        Assert.Equal((JobKind.BeautyRecognize, uploadId), (queued.Kind, queued.DraftId));

        // A replay queues nothing more.
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostJsonAsync("v1/tenant/beauty", new { uploadId })).StatusCode);
        Assert.Single(factory.Events.Of<ItemProcessRequestedEvent>(auth.TenantId), e => e.Beauty);
        Assert.Empty((await client.GetAsync<List<BeautyItemDto>>("v1/tenant/beauty"))!);

        var saved = await client.PutJsonAsync($"v1/tenant/beauty/{uploadId}", new
        {
            brand = "MAC", name = "Matte Lipstick", type = "makeup", subtype = "lipstick", shadeName = "Velvet Teddy", shadeHex = "#a8625a", amount = "3 g",
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var product = await saved.ReadAsync<BeautyItemDto>();
        Assert.Equal(("MAC", "lipstick", "#A8625A", true), (product.Brand, product.Subtype, product.ShadeHex, product.Saved));
        Assert.Single((await client.GetAsync<List<BeautyItemDto>>("v1/tenant/beauty"))!);

        // Beauty never reaches the wardrobe.
        Assert.Empty((await client.GetAsync<List<ItemDto>>("v1/tenant/item"))!);
    }

    [Fact]
    public async Task Manual_KeepsTheStrippedPhoto_NoJob_ShadeIsMakeupOnly_DeleteRemovesThePhoto()
    {
        var (client, auth) = await factory.RegisterAsync();
        var uploadId = await UploadAsync(client);

        var started = await (await client.PostJsonAsync("v1/tenant/beauty", new { uploadId, manual = true })).ReadAsync<BeautyItemDto>();
        Assert.Equal(BeautyItemStatus.Ready, started.Status);
        Assert.NotNull(started.ImageUrl);
        Assert.DoesNotContain(factory.Events.Of<ItemProcessRequestedEvent>(auth.TenantId), e => e.Beauty);
        Assert.Contains(factory.Storage.Objects.Keys, k => k.StartsWith(StorageKeys.BeautyPrefix(auth.TenantId), StringComparison.Ordinal));

        var perfume = await (await client.PutJsonAsync($"v1/tenant/beauty/{uploadId}", new { brand = "Jo Malone", name = "Wood Sage & Sea Salt", type = "fragrance", shadeName = "x", amount = "100 ml" }))
            .ReadAsync<BeautyItemDto>();
        Assert.Equal(((string?)null, "100 ml"), (perfume.ShadeName, perfume.Amount));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJsonAsync($"v1/tenant/beauty/{uploadId}", new { name = "x", type = "skincare", subtype = "lipstick" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJsonAsync($"v1/tenant/beauty/{uploadId}", new { type = "makeup" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutJsonAsync($"v1/tenant/beauty/{uploadId}", new { name = "x", type = "fragrance", baseVersion = 1 })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"v1/tenant/beauty/{uploadId}")).StatusCode);
        Assert.DoesNotContain(factory.Storage.Objects.Keys, k => k.StartsWith(StorageKeys.BeautyPrefix(auth.TenantId), StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"v1/tenant/beauty/{uploadId}")).StatusCode);
    }

    [Fact]
    public async Task WithoutAPhoto_ANewIdIsCreated_AndAnotherTenantCannotSeeIt()
    {
        var (client, _) = await factory.RegisterAsync();
        var id = Ulid.New();
        var created = await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "La Roche-Posay", name = "Nemlendirici", type = "skincare", amount = "50 ml" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Null((await created.ReadAsync<BeautyItemDto>()).ImageUrl);

        var (other, _) = await factory.RegisterAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"v1/tenant/beauty/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJsonAsync("v1/tenant/beauty", new { uploadId = id })).StatusCode);
    }

    // ── Güzellik 2. faz (request §4.4): kullanım süresi, hatırlatma, "Bu kombinle şunu dene" ──────────────────────

    private static string Day(int offset) => BeautyLifetime.Format(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offset));

    private async Task<List<BeautyReminderEntity>> RemindersAsync(string tenantId, string itemId)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var rows = new List<BeautyReminderEntity>();
        for (var d = -2; d <= 800; d++)
            rows.AddRange((await factory.Repository.GetAllAsync<BeautyReminderEntity>(BeautyReminderEntity.GetPk(BeautyLifetime.Format(today.AddDays(d)))))
                .Where(r => r.TenantId == tenantId && r.ItemId == itemId));
        return rows;
    }

    [Fact]
    public async Task OpenedOn_SchedulesOneReminder_MovesIt_KeepsItWhenOmitted_ClearsIt()
    {
        var (client, auth) = await factory.RegisterAsync();
        var id = Ulid.New();
        var opened = Day(-30);
        var saved = await (await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "MAC", name = "Matte Lipstick", type = "makeup", subtype = "lipstick", openedOn = opened }))
            .ReadAsync<BeautyItemDto>();
        var expires = BeautyLifetime.Format(BeautyLifetime.Parse(opened)!.Value.AddMonths(12));
        Assert.Equal((opened, (int?)null, 12, expires), (saved.OpenedOn, saved.LifetimeMonths, saved.DefaultLifetimeMonths, saved.ExpiresOn));
        Assert.Equal(BeautyLifetime.Format(BeautyLifetime.Parse(expires)!.Value.AddDays(-14)), saved.RemindOn);
        var row = Assert.Single(await RemindersAsync(auth.TenantId, id));
        Assert.Equal((saved.RemindOn, expires), (row.Day, row.ExpiresOn));

        // A shorter life moves the row; an edit that omits the fields keeps them.
        var shorter = await (await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "MAC", name = "Matte Lipstick", type = "makeup", subtype = "lipstick", lifetimeMonths = 3 }))
            .ReadAsync<BeautyItemDto>();
        Assert.Equal((opened, (int?)3), (shorter.OpenedOn, shorter.LifetimeMonths));
        Assert.Equal(shorter.RemindOn, Assert.Single(await RemindersAsync(auth.TenantId, id)).Day);
        var kept = await (await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "MAC", name = "Matte Lipstick 2", type = "makeup", subtype = "lipstick" })).ReadAsync<BeautyItemDto>();
        Assert.Equal((opened, (int?)3, shorter.RemindOn), (kept.OpenedOn, kept.LifetimeMonths, kept.RemindOn));

        // "" clears the opening: no reminder left.
        var cleared = await (await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "MAC", name = "Matte Lipstick", type = "makeup", openedOn = "", lifetimeMonths = 0 }))
            .ReadAsync<BeautyItemDto>();
        Assert.Equal(((string?)null, (int?)null, (string?)null, (string?)null), (cleared.OpenedOn, cleared.LifetimeMonths, cleared.ExpiresOn, cleared.RemindOn));
        Assert.Empty(await RemindersAsync(auth.TenantId, id));

        // Removing the product removes its pending reminder.
        await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "MAC", name = "Matte Lipstick", type = "makeup", openedOn = opened });
        Assert.Single(await RemindersAsync(auth.TenantId, id));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"v1/tenant/beauty/{id}")).StatusCode);
        Assert.Empty(await RemindersAsync(auth.TenantId, id));

        // Account deletion takes the global reminder rows with the products.
        var last = Ulid.New();
        await client.PutJsonAsync($"v1/tenant/beauty/{last}", new { brand = "MAC", name = "Matte Lipstick", type = "makeup", openedOn = opened });
        Assert.Single(await RemindersAsync(auth.TenantId, last));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("v1/auth/me")).StatusCode);
        Assert.Empty(await RemindersAsync(auth.TenantId, last));
    }

    [Fact]
    public async Task Lifetime_Validation_AndTheFragranceSubtype()
    {
        var (client, _) = await factory.RegisterAsync();
        var id = Ulid.New();
        async Task<string?> Code(object body) =>
            (await (await client.PutJsonAsync($"v1/tenant/beauty/{id}", body)).JsonAsync()).GetProperty("errors").EnumerateObject().First().Value[0].GetString();
        Assert.Equal("opened_on_invalid", await Code(new { name = "x", type = "skincare", openedOn = Day(10) }));
        Assert.Equal("opened_on_invalid", await Code(new { name = "x", type = "skincare", openedOn = "12.01.2026" }));
        Assert.Equal("lifetime_months_invalid", await Code(new { name = "x", type = "skincare", lifetimeMonths = 61 }));
        Assert.Equal("subtype_invalid", await Code(new { name = "x", type = "skincare", subtype = "edt" }));

        var perfume = await (await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "Jo Malone", name = "Wood Sage", type = "fragrance", subtype = "cologne", openedOn = Day(0) }))
            .ReadAsync<BeautyItemDto>();
        Assert.Equal(("cologne", 36), (perfume.Subtype, perfume.DefaultLifetimeMonths));
    }

    private async Task<string> SeedBeautyCatalogAsync(string name, ProductCategory category, string? subtype, string[] colors, CatalogSegment segment, string brandName = "Essie", string? shade = null)
    {
        var brandId = "brand-" + Ulid.New().ToLowerInvariant();
        await factory.Repository.SaveAsync(new BrandEntity { Id = brandId, Name = brandName });
        var id = "prod-" + Ulid.New().ToLowerInvariant();
        await factory.Repository.SaveAsync(new CatalogProductEntity
        {
            Id = id, BrandId = brandId, Name = new() { ["tr"] = name, ["en"] = name }, Category = category, BeautySubtype = subtype, Colors = [.. colors], Shade = shade,
            Segment = segment, PriceMinor = 28_900, Images = ["https://img.example/b.jpg"], AffiliateUrl = "https://shop.example/b", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        });
        factory.Services.GetRequiredService<ICatalogService>().InvalidateCache();
        return id;
    }

    private async Task<string> SeedLookAsync(string tenantId, Occasion occasion, params string[][] pieceColors)
    {
        var slots = new List<LookSlotValue>();
        var kinds = new[] { OutfitSlot.Outerwear, OutfitSlot.Top, OutfitSlot.Bottom, OutfitSlot.Shoes };
        for (var i = 0; i < pieceColors.Length; i++)
        {
            var itemId = Ulid.New();
            await factory.Repository.SaveAsync(new ItemEntity { Id = itemId, TenantId = tenantId, Name = "Parça", Category = ItemCategory.Top, ColorIds = [.. pieceColors[i]], Version = 1 });
            slots.Add(new LookSlotValue { Slot = kinds[i], ItemId = itemId });
        }
        var lookId = Ulid.New();
        await factory.Repository.SaveAsync(new LookEntity { Id = lookId, TenantId = tenantId, Name = "Lacivert pazartesi", Occasion = occasion, Slots = slots, Version = 1 });
        return lookId;
    }

    [Fact]
    public async Task Tips_TheBagFirst_ThenTheCatalogOfTheUsersSegment_NoAi()
    {
        var nail = await SeedBeautyCatalogAsync("Ballet Slippers Oje", ProductCategory.Makeup, null, ["blush"], CatalogSegment.Women);
        var menNail = await SeedBeautyCatalogAsync("Matte Nail", ProductCategory.Makeup, "nail-polish", ["blush"], CatalogSegment.Men);
        var catalogLipstick = await SeedBeautyCatalogAsync("Ruby Woo", ProductCategory.Makeup, "lipstick", ["terracotta"], CatalogSegment.Women);

        var (client, auth) = await factory.RegisterAsync();
        var lookId = await SeedLookAsync(auth.TenantId, Occasion.Office, ["navy"], ["cream"], ["navy"]);
        await client.PutJsonAsync($"v1/tenant/beauty/{Ulid.New()}", new { brand = "MAC", name = "Matte Lipstick", type = "makeup", subtype = "lipstick", shadeName = "Velvet Teddy", shadeHex = "#C4673F" });
        await client.PutJsonAsync($"v1/tenant/beauty/{Ulid.New()}", new { brand = "Jo Malone", name = "Wood Sage Cologne", type = "fragrance" });
        await client.PutJsonAsync($"v1/tenant/beauty/{Ulid.New()}", new { brand = "X", name = "Krem", type = "skincare" });

        var response = await client.GetAsync($"v1/tenant/look/{lookId}/beauty-tips");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.JsonAsync();
        var tips = json.GetProperty("tips").EnumerateArray().ToDictionary(t => t.GetProperty("kind").GetString()!);
        Assert.Equal(["lipstick", "nailPolish", "perfume"], tips.Keys.Order(StringComparer.Ordinal));

        Assert.Equal(("bag", "contrast", "navy"), (tips["lipstick"].GetProperty("source").GetString(), tips["lipstick"].GetProperty("reason").GetString(), tips["lipstick"].GetProperty("lookColorId").GetString()));
        Assert.Equal("Matte Lipstick", tips["lipstick"].GetProperty("item").GetProperty("name").GetString());
        Assert.False(string.IsNullOrWhiteSpace(tips["lipstick"].GetProperty("lookColorName").GetString()));     // the reason line names the colour
        Assert.NotEqual(catalogLipstick, tips["lipstick"].GetProperty("item").GetProperty("id").GetString());
        Assert.Equal(("catalog", nail), (tips["nailPolish"].GetProperty("source").GetString(), tips["nailPolish"].GetProperty("product").GetProperty("id").GetString()));
        Assert.NotEqual(menNail, tips["nailPolish"].GetProperty("product").GetProperty("id").GetString());
        Assert.Equal(("bag", "fresh"), (tips["perfume"].GetProperty("source").GetString(), tips["perfume"].GetProperty("reason").GetString()));
        Assert.Equal("office", json.GetProperty("occasion").GetString());

        // A men's account never sees the women's nail polish; another tenant's look is 404.
        await factory.Repository.SaveAsync(new StyleProfileEntity { TenantId = auth.TenantId, Segment = Segment.Men, Version = 1 });
        var men = (await (await client.GetAsync($"v1/tenant/look/{lookId}/beauty-tips")).JsonAsync()).GetProperty("tips").EnumerateArray()
            .Where(t => t.GetProperty("kind").GetString() == "nailPolish").ToList();
        Assert.All(men, t => Assert.Equal(menNail, t.GetProperty("product").GetProperty("id").GetString()));
        var (other, _) = await factory.RegisterAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"v1/tenant/look/{lookId}/beauty-tips")).StatusCode);
    }

    [Fact]
    public async Task Detail_CarriesTheRefill_WhenTheCatalogSellsTheSameProduct()
    {
        var product = await SeedBeautyCatalogAsync("Velvet Matte Lipstick", ProductCategory.Makeup, "lipstick", ["brown"], CatalogSegment.Women, brandName: "Refill Co", shade: "Teddy");
        var (client, _) = await factory.RegisterAsync();
        var id = Ulid.New();
        await client.PutJsonAsync($"v1/tenant/beauty/{id}", new { brand = "refill co", name = "Velvet Matte", type = "makeup", subtype = "lipstick", shadeName = "Teddy" });
        var detail = await client.GetAsync<BeautyItemDto>($"v1/tenant/beauty/{id}");
        Assert.Equal(product, detail!.Refill?.Id);
        Assert.All((await client.GetAsync<List<BeautyItemDto>>("v1/tenant/beauty"))!, b => Assert.Null(b.Refill));   // the list never looks it up
    }

    [Fact]
    public async Task BeautyRefillPush_IsOnByDefault_CanBeSwitchedOff()
    {
        var (client, _) = await factory.RegisterAsync();
        var initial = await (await client.GetAsync("v1/tenant/user/me/notifications")).JsonAsync();
        Assert.True(initial.GetProperty("beautyRefill").GetBoolean());
        var off = await client.PutJsonAsync("v1/tenant/user/me/notifications", new
        {
            morningOutfit = false, morningOutfitLocalTime = "07:30", weeklyEdit = false, friendRatings = false, timeZone = "Europe/Istanbul", baseVersion = 0, beautyRefill = false,
        });
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await off.JsonAsync()).GetProperty("beautyRefill").GetBoolean());
    }
}
