using System.Net;
using System.Text.Json;
using Domain.Entity;
using Domain.Enum;
using Domain.Extensions;

namespace ApiTests;

/// <summary>Markalarım (request 2026-12-23 §2): following brands, the segment-listed brand list, the feed and story ordering.</summary>
public class BrandFollowEndpointTests(StoreSocialApiFactory factory) : IClassFixture<StoreSocialApiFactory>
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static async Task<string[]> FollowedAsync(HttpClient user) =>
        (await (await user.GetAsync("v1/tenant/brand-follow")).JsonAsync()).GetProperty("brandIds").EnumerateArray().Select(b => b.GetString()!).ToArray();

    private async Task<string> BrandAsync(HttpClient admin, string? segment)
    {
        var id = $"brand-{Guid.NewGuid():N}"[..20];
        var response = await admin.PutJsonAsync($"v1/admin/brand/{id}", new { name = "Marka " + id[^4..], source = "network", segment, logoUrl = "https://img.example/logo.png" });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return id;
    }

    [Fact]
    public async Task Follow_ListedBrandsOnly_ByTheScreenAndTheCard_WithFollowerCounts()
    {
        var admin = await factory.AdminAsync();
        var everyone = await BrandAsync(admin, null);
        var women = await BrandAsync(admin, "women");
        var menOnly = await BrandAsync(admin, "men");
        var retired = await BrandAsync(admin, null);
        await admin.DeleteAsync($"v1/admin/brand/{retired}");
        var (user, userAuth) = await factory.RegisterAsync();       // women (never chose)
        var (other, _) = await factory.RegisterAsync();

        var brands = (await (await user.GetAsync("v1/catalog/brand")).JsonAsync()).EnumerateArray().ToArray();
        var ids = brands.Select(b => b.GetProperty("id").GetString()).ToArray();
        Assert.Contains(everyone, ids);
        Assert.Contains(women, ids);
        Assert.DoesNotContain(menOnly, ids);                 // Kiğılı is not offered to women
        Assert.DoesNotContain(retired, ids);

        var set = await user.PutJsonAsync("v1/tenant/brand-follow", new { brandIds = new[] { women, everyone } });
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal([women, everyone], await FollowedAsync(user));                 // the order given
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await user.PutJsonAsync("v1/tenant/brand-follow", new { brandIds = new[] { menOnly } })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await user.PutAsync($"v1/tenant/brand-follow/{retired}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await user.PutJsonAsync("v1/tenant/brand-follow", new { brandIds = Enumerable.Range(0, 201).Select(i => $"b{i}") })).StatusCode);
        Assert.Equal([women, everyone], await FollowedAsync(user));                 // a refused write changes nothing

        Assert.Equal(HttpStatusCode.NoContent, (await other.PutAsync($"v1/tenant/brand-follow/{everyone}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PutAsync($"v1/tenant/brand-follow/{everyone}", null)).StatusCode);   // idempotent
        var followed = (await (await user.GetAsync("v1/catalog/brand")).JsonAsync()).EnumerateArray()
            .ToDictionary(b => b.GetProperty("id").GetString()!, b => b.GetProperty("followed").GetBoolean());
        Assert.True(followed[women]);

        async Task<int> Followers(string brand) =>
            (await (await admin.GetAsync("v1/admin/brand")).JsonAsync()).EnumerateArray().Single(b => b.GetProperty("id").GetString() == brand).GetProperty("followers").GetInt32();
        Assert.Equal((2, 1), (await Followers(everyone), await Followers(women)));

        // Support sees what the user follows, newest first (request 2026-12-23 §1).
        var detail = await (await admin.GetAsync($"v1/admin/user/{userAuth.UserId}")).JsonAsync();
        var shown = detail.GetProperty("followedBrands").EnumerateArray().ToArray();
        Assert.Equal(new[] { women, everyone }.Order(), shown.Select(b => b.GetProperty("id").GetString()!).Order());
        Assert.All(shown, b => Assert.StartsWith("Marka ", b.GetProperty("name").GetString()));
        Assert.All(shown, b => Assert.False(b.GetProperty("retired").GetBoolean()));
        Assert.Equal("men", (await (await admin.GetAsync("v1/admin/brand")).JsonAsync()).EnumerateArray().Single(b => b.GetProperty("id").GetString() == menOnly).GetProperty("segment").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await user.DeleteAsync($"v1/tenant/brand-follow/{women}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await user.DeleteAsync($"v1/tenant/brand-follow/{women}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user.PutJsonAsync("v1/tenant/brand-follow", new { brandIds = Array.Empty<string>() })).StatusCode);
        Assert.Empty(await FollowedAsync(user));
        Assert.Equal((1, 0), (await Followers(everyone), await Followers(women)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("v1/tenant/brand-follow")).StatusCode);
    }

    [Fact]
    public async Task FeedAndStories_PutTheFollowedBrandsFirst_StoriesInOneCirclePerBrand()
    {
        foreach (var pk in new[] { FeedPostEntity.GetPk(), FeedStoryEntity.GetPk(), FeedPostStatsEntity.GetPk() })
            await factory.Repository.BatchDeleteKeysAsync(await factory.Repository.GetKeysAsync(pk));
        var admin = await factory.AdminAsync();
        var liked = await BrandAsync(admin, null);
        var other = await BrandAsync(admin, null);
        var likedShirt = await factory.SeedProductAsync(admin, liked);
        var otherShirt = await factory.SeedProductAsync(admin, other);

        async Task<string> Post(DateTime at, string product)
        {
            var id = Ulid.New();
            var response = await admin.PutJsonAsync($"v1/admin/feed-post/{id}", new
            {
                author = new { kind = "edit", name = StoreSocialApiFactory.Text("Droblet Edit") }, occasion = "office",
                title = StoreSocialApiFactory.Text("Ofiste"), imageUrls = new[] { "https://img.example/f.jpg" }, productIds = new[] { product },
                publishAt = at, published = true,
            });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return id;
        }
        async Task<string> Story(DateTime at, string? brandId, string name = "Droblet Edit")
        {
            var id = Ulid.New();
            var response = await admin.PutJsonAsync($"v1/admin/feed-story/{id}", new
            {
                author = new { name = StoreSocialApiFactory.Text(name), brandId }, imageUrl = "https://img.example/s.jpg",
                headline = StoreSocialApiFactory.Text("Yeni"), publishAt = at, published = true,
            });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return id;
        }

        var newest = await Post(Now.AddHours(-1), otherShirt);
        var oldLiked = await Post(Now.AddHours(-5), likedShirt);
        var middle = await Post(Now.AddHours(-3), otherShirt);
        var edit = await Story(Now.AddHours(-1), null);
        var otherStory = await Story(Now.AddHours(-2), other, name: "");
        var likedFirst = await Story(Now.AddHours(-4), liked, name: "");
        var likedSecond = await Story(Now.AddHours(-3), liked, name: "");
        var unknownBrand = await admin.PutJsonAsync($"v1/admin/feed-story/{Ulid.New()}", new
        {
            author = new { brandId = "no-such-brand" }, imageUrl = "https://img.example/s.jpg", headline = StoreSocialApiFactory.Text("Yeni"), publishAt = Now, published = true,
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknownBrand.StatusCode);
        var (user, _) = await factory.RegisterAsync();

        async Task<string[]> Feed() =>
            (await (await user.GetAsync("v1/content/feed")).JsonAsync()).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToArray();
        async Task<JsonElement[]> Stories() => (await (await user.GetAsync("v1/content/feed/story")).JsonAsync()).EnumerateArray().ToArray();

        Assert.Equal([newest, middle, oldLiked], await Feed());                     // nobody followed: newest first
        Assert.Equal([edit, otherStory, likedFirst, likedSecond], (await Stories()).Select(s => s.GetProperty("id").GetString()!));

        (await user.PutAsync($"v1/tenant/brand-follow/{liked}", null)).EnsureSuccessStatusCode();
        Assert.Equal([oldLiked, newest, middle], await Feed());                     // the followed brand's older post first
        var stories = await Stories();
        Assert.Equal([likedFirst, likedSecond, edit, otherStory], stories.Select(s => s.GetProperty("id").GetString()!));
        var author = stories[0].GetProperty("author");
        Assert.Equal((liked, liked, "https://img.example/logo.png"), (author.GetProperty("brandId").GetString(), author.GetProperty("group").GetString(), author.GetProperty("imageUrl").GetString()));
        Assert.StartsWith("Marka ", author.GetProperty("name").GetString());       // the brand's own name, not typed
        Assert.Equal(stories[0].GetProperty("author").GetProperty("group").GetString(), stories[1].GetProperty("author").GetProperty("group").GetString());
    }
}
