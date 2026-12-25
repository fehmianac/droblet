using System.Net;
using System.Text.Json;
using Domain.Domain;
using Domain.Enum;
using Domain.Events;
using Domain.Extensions;
using Domain.Services;

namespace ApiTests;

/// <summary>Çocuk dolabı (docs/api/kids.md): profiles, PIN, child mode, the closet and its photo, the outfit. No AI runs here.</summary>
public class KidsEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    public const string Version = "2026-12-25-taslak";
    private static int BirthYear(int age) => DateTime.UtcNow.Year - age;

    public static async Task<string> CreateChildAsync(HttpClient client, string name = "Defne", int age = 7, string? pin = "1234")
    {
        var response = await client.PostJsonAsync("v1/tenant/kids", new { name, birthYear = BirthYear(age), avatar = "bear", pin, confirmParent = true, consentTextVersion = Version });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("id").GetString()!;
    }

    public static HttpRequestMessage AsChild(HttpMethod method, string url, string childId, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-Droblet-Child", childId);
        if (body is not null)
            request.Content = System.Net.Http.Json.JsonContent.Create(body, options: ApiFactory.Json);
        return request;
    }

    [Fact]
    public async Task Profile_NeedsTheDeclaration_ThePlaceholderAgeRange_AndAPinTheFirstTime()
    {
        var (client, _) = await factory.RegisterAsync();
        async Task<HttpResponseMessage> Create(object body) => await client.PostJsonAsync("v1/tenant/kids", body);

        Assert.Equal("pin_required", await (await Create(new { name = "Defne", birthYear = BirthYear(7), avatar = "bear", confirmParent = true, consentTextVersion = Version })).CodeAsync());
        Assert.Equal("parent_confirmation_required", await (await Create(new { name = "Defne", birthYear = BirthYear(7), avatar = "bear", pin = "1234", confirmParent = false, consentTextVersion = Version })).CodeAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await Create(new { name = "Defne", birthYear = BirthYear(7), avatar = "bear", pin = "1234", confirmParent = true, consentTextVersion = "old" })).StatusCode);
        Assert.Equal("child_age_out_of_range", await (await Create(new { name = "Defne", birthYear = BirthYear(15), avatar = "bear", pin = "1234", confirmParent = true, consentTextVersion = Version })).CodeAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await Create(new { name = "Defne", birthYear = BirthYear(7), avatar = "photo", pin = "1234", confirmParent = true, consentTextVersion = Version })).StatusCode);

        var defne = await CreateChildAsync(client);
        // The second profile needs no PIN (one PIN per parent).
        await CreateChildAsync(client, "Can", 10, pin: null);

        var state = await (await client.GetAsync("v1/tenant/kids")).JsonAsync();
        Assert.True(state.GetProperty("hasPin").GetBoolean());
        Assert.Equal(2, state.GetProperty("profiles").GetArrayLength());
        var first = state.GetProperty("profiles")[0];
        Assert.Equal((defne, 7, false), (first.GetProperty("id").GetString(), first.GetProperty("age").GetInt32(), first.GetProperty("sharingEnabled").GetBoolean()));

        var config = await (await factory.CreateClient().GetAsync("v1/config")).JsonAsync();
        Assert.True(config.GetProperty("kids").GetProperty("enabled").GetBoolean());
        Assert.Equal(Version, config.GetProperty("kids").GetProperty("consentTextVersion").GetString());
    }

    [Fact]
    public async Task ChildMode_OnlyTheChildsOwnKidsRoutes_ParentRoutesAndEverythingElseAreClosed()
    {
        var (client, _) = await factory.RegisterAsync();
        var defne = await CreateChildAsync(client);
        var can = await CreateChildAsync(client, "Can", 9, pin: null);

        async Task<HttpResponseMessage> Send(HttpMethod method, string url, object? body = null) => await client.SendAsync(AsChild(method, url, defne, body));

        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"v1/tenant/kids/{defne}/item")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, $"v1/tenant/kids/{defne}/outfit?occasion=school")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "v1/tenant/profile")).StatusCode);
        // Another child's profile, the parent's routes, the adult app: closed.
        Assert.Equal("child_mode_restricted", await (await Send(HttpMethod.Get, $"v1/tenant/kids/{can}/item")).CodeAsync());
        Assert.Equal("parent_only", await (await Send(HttpMethod.Get, "v1/tenant/kids")).CodeAsync());
        Assert.Equal("parent_only", await (await Send(HttpMethod.Get, "v1/tenant/kids/wish")).CodeAsync());
        Assert.Equal("parent_only", await (await Send(HttpMethod.Post, $"v1/tenant/kids/{defne}/friend-code")).CodeAsync());
        Assert.Equal("parent_only", await (await Send(HttpMethod.Put, $"v1/tenant/kids/{defne}", new { sharingEnabled = true })).CodeAsync());
        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, "v1/tenant/item"), (HttpMethod.Get, "v1/tenant/cart"), (HttpMethod.Get, "v1/catalog/product"),
                     (HttpMethod.Get, "v1/tenant/feed"), (HttpMethod.Post, "v1/tenant/tryon"), (HttpMethod.Post, "v1/tenant/photo/upload-url"),
                     (HttpMethod.Get, "v1/tenant/watch-list"), (HttpMethod.Post, "v1/tenant/entitlement/purchase"),
                 })
            Assert.Equal("child_mode_restricted", await (await Send(method, url, method == HttpMethod.Post ? new { } : null)).CodeAsync());

        // Leaving child mode: the parent PIN, locked after five wrong tries.
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "v1/tenant/kids/pin/verify", new { pin = "1234" })).StatusCode);
        var wrong = await Send(HttpMethod.Post, "v1/tenant/kids/pin/verify", new { pin = "0000" });
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        Assert.Equal(4, (await wrong.JsonAsync()).GetProperty("attemptsLeft").GetInt32());
        for (var i = 0; i < 3; i++)
            await Send(HttpMethod.Post, "v1/tenant/kids/pin/verify", new { pin = "0000" });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(HttpMethod.Post, "v1/tenant/kids/pin/verify", new { pin = "0000" })).StatusCode);
        Assert.Equal("pin_locked", await (await Send(HttpMethod.Post, "v1/tenant/kids/pin/verify", new { pin = "1234" })).CodeAsync());

        // Without the header the parent uses the app as before.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("v1/tenant/item")).StatusCode);
    }

    [Fact]
    public async Task ItemPhoto_QueuesOneKidsRecognition_TheFormSaves_NeverInTheAdultWardrobe()
    {
        var (client, auth) = await factory.RegisterAsync();
        var defne = await CreateChildAsync(client);
        var uploads = await (await client.SendAsync(AsChild(HttpMethod.Post, "v1/tenant/item/upload-url", defne, new { count = 1, contentType = "image/jpeg" }))).ReadAsync<ItemUploadsDto>();
        var upload = Assert.Single(uploads.Uploads);
        await factory.Storage.PutAsync(upload.Fields["key"], Tests.Shared.TestImages.JpegWithExif(), "image/jpeg", default);

        var started = await client.SendAsync(AsChild(HttpMethod.Post, $"v1/tenant/kids/{defne}/item", defne, new { uploadId = upload.UploadId, requestId = Ulid.New() }));
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        Assert.Equal("recognizing", (await started.JsonAsync()).GetProperty("status").GetString());
        var queued = Assert.Single(factory.Events.Of<ItemProcessRequestedEvent>(auth.TenantId), e => e.ChildId is not null);
        Assert.Equal((JobKind.KidItemRecognize, upload.UploadId, defne), (queued.Kind, queued.DraftId, queued.ChildId));

        // Cosmetics need the maker's age; a figure keeps its series and may be shared.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutJsonAsync($"v1/tenant/kids/{defne}/item/{upload.UploadId}", new { category = "cosmetics", name = "Dudak balmı" })).StatusCode);
        var saved = await (await client.PutJsonAsync($"v1/tenant/kids/{defne}/item/{upload.UploadId}", new
        {
            category = "figure", name = "Zimomo", brand = "Pop Mart", series = "The Monsters", occasions = new[] { "school" }, shared = true,
        })).JsonAsync();
        Assert.Equal(("The Monsters", true, 0), (saved.GetProperty("series").GetString(), saved.GetProperty("shared").GetBoolean(), saved.GetProperty("occasions").GetArrayLength()));
        Assert.False(saved.TryGetProperty("priceMinor", out _));

        // Clothing is never shared.
        var tee = await (await client.PutJsonAsync($"v1/tenant/kids/{defne}/item/{Ulid.New()}", new { category = "clothing", subtype = "top", name = "Okul tişörtü", occasions = new[] { "school" }, shared = true })).JsonAsync();
        Assert.False(tee.GetProperty("shared").GetBoolean());

        Assert.Equal(2, (await (await client.GetAsync($"v1/tenant/kids/{defne}/item")).JsonAsync()).GetArrayLength());
        Assert.Empty((await client.GetAsync<List<ItemDto>>("v1/tenant/item"))!);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"v1/tenant/kids/{defne}/item/{upload.UploadId}")).StatusCode);
        Assert.DoesNotContain(factory.Storage.Objects.Keys, k => k.StartsWith(StorageKeys.KidsPrefix(auth.TenantId), StringComparison.Ordinal));

        var (other, _) = await factory.RegisterAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"v1/tenant/kids/{defne}/item")).StatusCode);
    }

    [Fact]
    public async Task Outfit_UsesClothingShoesBagsAndHair_NeverToysFiguresOrCosmetics()
    {
        var (client, _) = await factory.RegisterAsync();
        var defne = await CreateChildAsync(client);
        async Task Put(object body) => Assert.Equal(HttpStatusCode.Created, (await client.PutJsonAsync($"v1/tenant/kids/{defne}/item/{Ulid.New()}", body)).StatusCode);
        await Put(new { category = "clothing", subtype = "top", name = "Polo", occasions = new[] { "school" } });
        await Put(new { category = "clothing", subtype = "bottom", name = "Pileli etek", occasions = new[] { "school" } });
        await Put(new { category = "clothing", subtype = "dress", name = "Tül elbise", occasions = new[] { "special" } });
        await Put(new { category = "shoes", name = "Babet", occasions = new[] { "school", "special" } });
        await Put(new { category = "bag", subtype = "backpack", name = "Sırt çantası" });
        await Put(new { category = "hairAccessory", subtype = "clip", name = "Fiyonk toka" });
        await Put(new { category = "plush", name = "Bashful Bunny", brand = "Jellycat" });
        await Put(new { category = "figure", name = "Labubu", brand = "Pop Mart", series = "The Monsters" });
        await Put(new { category = "cosmetics", name = "Çocuk dudak balmı", ageMin = 3 });

        for (var seed = 0; seed < 8; seed++)
        {
            var school = await (await client.GetAsync($"v1/tenant/kids/{defne}/outfit?occasion=school&seed={seed}")).JsonAsync();
            var names = school.GetProperty("pieces").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList();
            Assert.Equal(["Polo", "Pileli etek", "Babet", "Sırt çantası", "Fiyonk toka"], names);
        }
        var special = await (await client.GetAsync($"v1/tenant/kids/{defne}/outfit?occasion=special")).JsonAsync();
        var categories = special.GetProperty("pieces").EnumerateArray().Select(p => p.GetProperty("category").GetString()).ToList();
        Assert.Contains("clothing", categories);
        Assert.DoesNotContain("plush", categories);
        Assert.DoesNotContain("figure", categories);
        Assert.DoesNotContain("cosmetics", categories);
        Assert.Equal("Tül elbise", special.GetProperty("pieces")[0].GetProperty("name").GetString());

        // A cosmetic above the child's age is refused.
        Assert.Equal("kid_cosmetic_age_mismatch", await (await client.PutJsonAsync($"v1/tenant/kids/{defne}/item/{Ulid.New()}", new { category = "cosmetics", name = "Oje", ageMin = 12 })).CodeAsync());
    }
}
