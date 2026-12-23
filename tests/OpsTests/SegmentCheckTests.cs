using Domain.Entity;
using Domain.Enum;
using Ops;
using Ops.Commands;
using Tests.Shared;

namespace OpsTests;

/// <summary>segment-check (request 2026-12-23, P0): live content with products outside its segment, listed and on dev repaired. No AWS, no AI.</summary>
public class SegmentCheckTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ops-segment-check-").FullName;
    private readonly WorkerTestHost _host = new();

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private Task ProductAsync(string id, CatalogSegment segment, ProductCategory category = ProductCategory.Shoes) =>
        _host.Repository.SaveAsync(new CatalogProductEntity
        {
            Id = id, BrandId = "brand", Name = new() { ["tr"] = id }, Category = category, Colors = ["black"], Sizes = ["M"],
            PriceMinor = 100000, PriceBand = PriceBand.HighStreet, Segment = segment, CreatedAt = WorkerTestHost.Now,
        });

    private Task PostAsync(string id, Segment? segment, params string[] productIds) =>
        _host.Repository.SaveAsync(new FeedPostEntity
        {
            Id = id, Segment = segment, Title = new() { ["tr"] = id }, ImageUrls = ["https://img.example/p.jpg"], ProductIds = [.. productIds],
            PublishAt = WorkerTestHost.Now, Published = true, CreatedAt = WorkerTestHost.Now, UpdatedAt = WorkerTestHost.Now,
        });

    [Fact]
    public async Task ListsMismatchedPostsStoriesAndSharedLooks_FixTakesOnlyTheOffendingProductsOffPostsAndStories()
    {
        await ProductAsync("heels", CatalogSegment.Women);
        await ProductAsync("loafer", CatalogSegment.Men);
        await ProductAsync("sneaker", CatalogSegment.Unisex);
        await PostAsync("navy-and-beige", Segment.Men, "loafer", "heels", "sneaker");   // the reported men's look with heels
        await PostAsync("women-ok", Segment.Women, "heels", "sneaker");
        await _host.Repository.SaveAsync(new FeedStoryEntity
        {
            Id = "story-men", Segment = Segment.Men, ImageUrl = "https://img.example/s.jpg", Headline = new() { ["tr"] = "s" }, ProductId = "heels",
            PublishAt = WorkerTestHost.Now, Published = true, CreatedAt = WorkerTestHost.Now, UpdatedAt = WorkerTestHost.Now,
        });
        // A man's shared look carrying the women's heels: listed, never written (the user's own).
        await _host.Repository.SaveAsync(new TenantEntity { Id = "t-man", Segment = Segment.Men });
        await _host.Repository.SaveAsync(new LookEntity
        {
            Id = "look-1", TenantId = "t-man", Name = "Lacivert", Slots = [new() { Slot = OutfitSlot.Shoes, ProductId = "heels" }], CreatedAt = WorkerTestHost.Now,
        });
        await _host.Repository.SaveAsync(new FeedUserPostEntity { Id = "up-1", OwnerTenantId = "t-man", LookId = "look-1", SharedAt = WorkerTestHost.Now });
        IReadOnlyList<Segment> open = [Segment.Women, Segment.Men];

        var listed = await SegmentCheckCommand.CheckAsync(_host.Repository, open, fix: false, new OpsOutput(_dir), default);
        Assert.Equal((3, 0), listed);
        Assert.Equal(["loafer", "heels", "sneaker"], (await PostOf("navy-and-beige")).ProductIds);   // nothing written without --fix

        var repaired = await SegmentCheckCommand.CheckAsync(_host.Repository, open, fix: true, new OpsOutput(_dir), default);
        Assert.Equal((3, 2), repaired);
        var post = await PostOf("navy-and-beige");
        Assert.Equal(["loafer", "sneaker"], post.ProductIds);
        Assert.True(post.Published);
        Assert.Equal(["heels", "sneaker"], (await PostOf("women-ok")).ProductIds);
        Assert.Null((await _host.Repository.GetAsync<FeedStoryEntity>(FeedStoryEntity.GetPk(), FeedStoryEntity.GetSk("story-men")))!.ProductId);
        Assert.Equal("heels", (await _host.Repository.GetAsync<LookEntity>(LookEntity.GetPk("t-man"), LookEntity.GetSk("look-1")))!.Slots[0].ProductId);

        Assert.Equal((1, 0), await SegmentCheckCommand.CheckAsync(_host.Repository, open, fix: true, new OpsOutput(_dir), default)); // only the shared look is left
    }

    [Fact]
    public void Fix_IsRefusedOutsideDev_TheListIsAllowedEverywhere()
    {
        Assert.Null(OpsArguments.Parse(["segment-check", "--stage", "prod"]).Error);
        Assert.Null(OpsArguments.Parse(["catalog-image-check", "--stage", "prod", "--brand", "lululemon", "--max", "50"]).Error);
        Assert.Null(OpsArguments.Parse(["segment-check", "--stage", "dev", "--fix"]).Error);
    }

    private async Task<FeedPostEntity> PostOf(string id) => (await _host.Repository.GetAsync<FeedPostEntity>(FeedPostEntity.GetPk(), FeedPostEntity.GetSk(id)))!;
}

/// <summary>migrate-catalog-colors (request 2026-12-23 §3.2): free-text catalog colours become palette ids. No AWS, no AI.</summary>
public class MigrateCatalogColorsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ops-colors-").FullName;
    private readonly WorkerTestHost _host = new();

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(new[] { "navy" }, new[] { "navy" })]
    [InlineData(new[] { "Lacivert" }, new[] { "navy" })]
    [InlineData(new[] { "SİYAH/BEYAZ" }, new[] { "black", "white" })]
    [InlineData(new[] { "navy blue", "Bej" }, new[] { "navy", "beige" })]
    [InlineData(new[] { "black", "black" }, new[] { "black" })]
    [InlineData(new[] { "unicorn sparkle" }, new[] { "other" })]
    [InlineData(new[] { "unicorn sparkle", "Kırmızı" }, new[] { "red" })]
    public void Migrate_MapsNamesToPaletteIds_KeepsIds_AtMostThree(string[] was, string[] now) =>
        Assert.Equal(now, MigrateCatalogColorsCommand.Migrate(was));

    [Fact]
    public async Task MigrateAsync_WritesOnlyProductsOutsideThePalette_DryRunWritesNothing_SecondRunChangesNothing()
    {
        foreach (var (id, colors) in new[] { ("p-ok", new List<string> { "navy" }), ("p-text", ["Lacivert", "Krem"]), ("p-empty", []) })
            await _host.Repository.SaveAsync(new CatalogProductEntity
            {
                Id = id, BrandId = "brand", Name = new() { ["tr"] = id }, Category = Domain.Enum.ProductCategory.Shirt, Colors = colors, Sizes = ["M"],
                PriceMinor = 1000, PriceBand = Domain.Enum.PriceBand.HighStreet, CreatedAt = WorkerTestHost.Now,
            });
        async Task<List<string>> Colors(string id) =>
            (await _host.Repository.GetAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), CatalogProductEntity.GetSk(id)))!.Colors;

        Assert.Equal((1, 3), await MigrateCatalogColorsCommand.MigrateAsync(_host.Repository, dryRun: true, new OpsOutput(_dir), default));
        Assert.Equal(["Lacivert", "Krem"], await Colors("p-text"));
        Assert.Equal((1, 3), await MigrateCatalogColorsCommand.MigrateAsync(_host.Repository, dryRun: false, new OpsOutput(_dir), default));
        Assert.Equal(["navy", "cream"], await Colors("p-text"));
        Assert.Equal(["navy"], await Colors("p-ok"));
        Assert.Equal((0, 3), await MigrateCatalogColorsCommand.MigrateAsync(_host.Repository, dryRun: false, new OpsOutput(_dir), default));
    }
}
