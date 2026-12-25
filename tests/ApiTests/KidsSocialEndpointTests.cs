using System.Net;
using Domain.Enum;
using Domain.Extensions;

namespace ApiTests;

/// <summary>Çocuk dolabı with the catalog and other families: kids catalog without prices, shelves with missing series pieces, wishes to the parent, friends approved by both parents, hearts, admin counts.</summary>
public class KidsSocialEndpointTests(StoreSocialApiFactory factory) : IClassFixture<StoreSocialApiFactory>
{
    private async Task<string> KidsProductAsync(HttpClient admin, string brand, string category, string tr, string? series = null, int? ageMin = null, long price = 89_900)
    {
        var id = StoreSocialApiFactory.Unique("kid-");
        var response = await admin.PutJsonAsync($"v1/admin/product/{id}", new
        {
            brandId = brand, name = StoreSocialApiFactory.Text(tr, tr), category, colors = new[] { "white" }, sizes = Array.Empty<string>(),
            priceMinor = price, priceBand = "highStreet", images = new[] { "https://img.example/k.jpg" }, affiliateUrl = "https://shop.example/k", series, ageMin,
        });
        response.EnsureSuccessStatusCode();
        return id;
    }

    [Fact]
    public async Task Catalog_Shelves_Wishes_NoPriceForTheChild_PriceForTheParent()
    {
        var admin = await factory.AdminAsync();
        var brand = await factory.SeedBrandAsync(admin);
        var zimomo = await KidsProductAsync(admin, brand, "figure", "Zimomo", "The Monsters");
        var tycoco = await KidsProductAsync(admin, brand, "figure", "Tycoco", "The Monsters");
        var spooky = await KidsProductAsync(admin, brand, "figure", "Spooky", "The Monsters");
        // Kids cosmetics only with the maker's age.
        var noAge = await admin.PutJsonAsync($"v1/admin/product/{StoreSocialApiFactory.Unique("kid-")}", new
        {
            brandId = brand, name = StoreSocialApiFactory.Text("Balm"), category = "kidsCosmetics", colors = new[] { "white" }, priceMinor = 100, priceBand = "highStreet",
        });
        Assert.Equal(HttpStatusCode.BadRequest, noAge.StatusCode);
        await KidsProductAsync(admin, brand, "kidsCosmetics", "Çocuk dudak balmı", ageMin: 3);

        var (parent, auth) = await factory.RegisterAsync();
        var child = await KidsEndpointTests.CreateChildAsync(parent);

        // The adult store never lists kids products.
        var adult = await (await parent.GetAsync($"v1/catalog/product?brand={brand}")).JsonAsync();
        Assert.Equal(0, adult.GetProperty("items").GetArrayLength());

        var catalog = await (await parent.SendAsync(KidsEndpointTests.AsChild(HttpMethod.Get, $"v1/tenant/kids/{child}/catalog?category=figure", child))).JsonAsync();
        var first = catalog.GetProperty("items")[0];
        Assert.Equal(3, catalog.GetProperty("items").GetArrayLength());
        Assert.False(first.TryGetProperty("priceMinor", out _));
        Assert.False(first.TryGetProperty("affiliateUrl", out _));

        Assert.Equal(HttpStatusCode.Created, (await parent.SendAsync(KidsEndpointTests.AsChild(HttpMethod.Post, $"v1/tenant/kids/{child}/item/from-catalog", child, new { productId = zimomo, shared = true }))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await parent.SendAsync(KidsEndpointTests.AsChild(HttpMethod.Post, $"v1/tenant/kids/{child}/wish", child, new { productId = tycoco }))).StatusCode);

        var shelves = await (await parent.GetAsync($"v1/tenant/kids/{child}/collection")).JsonAsync();
        var shelf = Assert.Single(shelves.EnumerateArray());
        Assert.Equal(("The Monsters", 1, 3), (shelf.GetProperty("series").GetString(), shelf.GetProperty("ownedCount").GetInt32(), shelf.GetProperty("totalCount").GetInt32()));
        var missing = shelf.GetProperty("missing").EnumerateArray().ToDictionary(m => m.GetProperty("productId").GetString()!, m => m.GetProperty("wished").GetBoolean());
        Assert.Equal(new Dictionary<string, bool> { [tycoco] = true, [spooky] = false }, missing);

        var childWishes = await (await parent.GetAsync($"v1/tenant/kids/{child}/wish")).JsonAsync();
        Assert.False(childWishes[0].GetProperty("product").TryGetProperty("priceMinor", out _));
        var parentWishes = await (await parent.GetAsync("v1/tenant/kids/wish")).JsonAsync();
        Assert.Equal(89_900, parentWishes[0].GetProperty("product").GetProperty("priceMinor").GetInt64());
        Assert.Equal(HttpStatusCode.OK, (await parent.PutJsonAsync($"v1/tenant/kids/{child}/wish/{tycoco}/status", new { status = "bought" })).StatusCode);

        var detail = await (await admin.GetAsync($"v1/admin/user/{auth.UserId}")).JsonAsync();
        var admins = detail.GetProperty("children")[0];
        Assert.Equal((1, 1), (admins.GetProperty("items").GetInt32(), admins.GetProperty("collection").GetInt32()));
        Assert.False(admins.TryGetProperty("name", out _));
    }

    [Fact]
    public async Task Friends_NeedBothParents_SeeOnlySharedPieces_LeaveHearts_RemovalCleansBothSides()
    {
        var (parentA, _) = await factory.RegisterAsync();
        var (parentB, _) = await factory.RegisterAsync();
        var defne = await KidsEndpointTests.CreateChildAsync(parentA);
        var ela = await KidsEndpointTests.CreateChildAsync(parentB, "Ela", 8);

        var bunny = (await (await parentA.PutJsonAsync($"v1/tenant/kids/{defne}/item/{Ulid.New()}", new { category = "plush", name = "Bashful Bunny", brand = "Jellycat", shared = true })).JsonAsync()).GetProperty("id").GetString()!;
        await parentA.PutJsonAsync($"v1/tenant/kids/{defne}/item/{Ulid.New()}", new { category = "clothing", subtype = "top", name = "Tişört", shared = true });

        var code = (await (await parentA.PostAsync($"v1/tenant/kids/{defne}/friend-code", null)).JsonAsync()).GetProperty("code").GetString()!;
        Assert.Equal("friend_code_own_child", await (await parentA.PostJsonAsync($"v1/tenant/kids/{defne}/friend", new { code })).CodeAsync());
        var made = await parentB.PostJsonAsync($"v1/tenant/kids/{ela}/friend", new { code = code.ToLowerInvariant() });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var friendshipId = (await made.JsonAsync()).GetProperty("friendshipId").GetString()!;
        // One-time code.
        var (parentC, _) = await factory.RegisterAsync();
        var can = await KidsEndpointTests.CreateChildAsync(parentC, "Can", 9);
        Assert.Equal("friend_code_invalid", await (await parentC.PostJsonAsync($"v1/tenant/kids/{can}/friend", new { code })).CodeAsync());

        Assert.Equal("Ela", (await (await parentA.GetAsync($"v1/tenant/kids/{defne}/friend")).JsonAsync())[0].GetProperty("name").GetString());

        // Sharing is off until Defne's parent switches it on.
        var shelf = await (await parentB.GetAsync($"v1/tenant/kids/{ela}/friend/{friendshipId}/shelf")).JsonAsync();
        Assert.False(shelf.GetProperty("sharingEnabled").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await parentB.PutAsync($"v1/tenant/kids/{ela}/friend/{friendshipId}/item/{bunny}/heart", null)).StatusCode);
        await parentA.PutJsonAsync($"v1/tenant/kids/{defne}", new { sharingEnabled = true });

        shelf = await (await parentB.GetAsync($"v1/tenant/kids/{ela}/friend/{friendshipId}/shelf")).JsonAsync();
        var shared = Assert.Single(shelf.GetProperty("items").EnumerateArray());   // the T-shirt is not shown
        Assert.Equal("Bashful Bunny", shared.GetProperty("name").GetString());
        Assert.False(shared.TryGetProperty("priceMinor", out _));

        var hearted = await parentB.SendAsync(KidsEndpointTests.AsChild(HttpMethod.Put, $"v1/tenant/kids/{ela}/friend/{friendshipId}/item/{bunny}/heart", ela));
        Assert.Equal(HttpStatusCode.OK, hearted.StatusCode);
        Assert.True((await hearted.JsonAsync()).GetProperty("heartedByMe").GetBoolean());
        var mine = await (await parentA.GetAsync($"v1/tenant/kids/{defne}/item/{bunny}")).JsonAsync();
        Assert.Equal(1, mine.GetProperty("hearts").GetInt32());

        // Removing the friend ends it on both sides and takes the hearts.
        Assert.Equal(HttpStatusCode.NoContent, (await parentA.DeleteAsync($"v1/tenant/kids/{defne}/friend/{friendshipId}")).StatusCode);
        Assert.Equal(0, (await (await parentB.GetAsync($"v1/tenant/kids/{ela}/friend")).JsonAsync()).GetArrayLength());
        Assert.Equal(0, (await (await parentA.GetAsync($"v1/tenant/kids/{defne}/item/{bunny}")).JsonAsync()).GetProperty("hearts").GetInt32());

        // Deleting a profile removes its friendships from the other family too.
        var second = (await (await parentA.PostAsync($"v1/tenant/kids/{defne}/friend-code", null)).JsonAsync()).GetProperty("code").GetString()!;
        await parentB.PostJsonAsync($"v1/tenant/kids/{ela}/friend", new { code = second });
        Assert.Equal(1, (await (await parentB.GetAsync($"v1/tenant/kids/{ela}/friend")).JsonAsync()).GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await parentA.DeleteAsync($"v1/tenant/kids/{defne}")).StatusCode);
        Assert.Equal(0, (await (await parentB.GetAsync($"v1/tenant/kids/{ela}/friend")).JsonAsync()).GetArrayLength());
    }

    [Fact]
    public async Task AccountDeletion_RemovesTheFriendshipFromTheOtherFamily_AndEveryKidsRow()
    {
        var (parentA, authA) = await factory.RegisterAsync();
        var (parentB, _) = await factory.RegisterAsync();
        var defne = await KidsEndpointTests.CreateChildAsync(parentA);
        var ela = await KidsEndpointTests.CreateChildAsync(parentB, "Ela", 8);
        var bunny = (await (await parentB.PutJsonAsync($"v1/tenant/kids/{ela}/item/{Ulid.New()}", new { category = "plush", name = "Bunny", shared = true })).JsonAsync()).GetProperty("id").GetString()!;
        await parentB.PutJsonAsync($"v1/tenant/kids/{ela}", new { sharingEnabled = true });
        var code = (await (await parentB.PostAsync($"v1/tenant/kids/{ela}/friend-code", null)).JsonAsync()).GetProperty("code").GetString()!;
        var friendshipId = (await (await parentA.PostJsonAsync($"v1/tenant/kids/{defne}/friend", new { code })).JsonAsync()).GetProperty("friendshipId").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await parentA.PutAsync($"v1/tenant/kids/{defne}/friend/{friendshipId}/item/{bunny}/heart", null)).StatusCode);
        Assert.Equal(1, (await (await parentB.GetAsync($"v1/tenant/kids/{ela}/item/{bunny}")).JsonAsync()).GetProperty("hearts").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await parentA.DeleteAsync("v1/auth/me")).StatusCode);

        Assert.Equal(0, (await (await parentB.GetAsync($"v1/tenant/kids/{ela}/friend")).JsonAsync()).GetArrayLength());
        Assert.Equal(0, (await (await parentB.GetAsync($"v1/tenant/kids/{ela}/item/{bunny}")).JsonAsync()).GetProperty("hearts").GetInt32());
        foreach (var pk in Domain.Services.DeletionPlan.TenantPartitionKeys(authA.TenantId).Where(pk => pk.Contains("#kid", StringComparison.Ordinal)))
            Assert.Empty(await factory.Repository.GetKeysAsync(pk));
    }
}
