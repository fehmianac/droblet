using Domain.Entity;
using Domain.Enum;
using Ops;
using Ops.Commands;
using Tests.Shared;

namespace OpsTests;

/// <summary>data-fix (owner 2026-12-25): bag type, heels off a shared look; dev only. No AWS, no AI.</summary>
public class DataFixTests
{
    private readonly WorkerTestHost _host = new();

    [Fact]
    public async Task BagType_IsSet_OnlyOnABag_AndNotInADryRun()
    {
        await _host.Repository.SaveAsync(new CatalogProductEntity { Id = "bag", BrandId = "b", Name = new() { ["tr"] = "b" }, Category = ProductCategory.Bag, Segment = CatalogSegment.Men });
        await _host.Repository.SaveAsync(new CatalogProductEntity { Id = "shoe", BrandId = "b", Name = new() { ["tr"] = "s" }, Category = ProductCategory.Shoes });

        Assert.Equal("untyped → backpack", await DataFixCommand.SetBagTypeAsync(_host.Repository, "bag", "backpack", dryRun: true, default));
        Assert.Null((await Product("bag")).BagType);
        Assert.Equal("untyped → backpack", await DataFixCommand.SetBagTypeAsync(_host.Repository, "bag", "Backpack", dryRun: false, default));
        Assert.Equal("backpack", (await Product("bag")).BagType);
        Assert.StartsWith("not a bag", await DataFixCommand.SetBagTypeAsync(_host.Repository, "shoe", "backpack", dryRun: false, default));
        Assert.Equal("not found", await DataFixCommand.SetBagTypeAsync(_host.Repository, "nope", "backpack", dryRun: false, default));
    }

    [Fact]
    public async Task Heels_AreTakenOffTheSharedLookOfThatName_TheRestStays()
    {
        await _host.Repository.SaveAsync(new ItemEntity { Id = "heel", TenantId = "t", Category = ItemCategory.Shoes, Subcategory = "heels", CreatedAt = WorkerTestHost.Now });
        await _host.Repository.SaveAsync(new ItemEntity { Id = "pump", TenantId = "t", Category = ItemCategory.Shoes, Name = "Bej topuklu", CreatedAt = WorkerTestHost.Now });
        await _host.Repository.SaveAsync(new ItemEntity { Id = "loafer", TenantId = "t", Category = ItemCategory.Shoes, Subcategory = "loafers", CreatedAt = WorkerTestHost.Now });
        await _host.Repository.SaveAsync(new ItemEntity { Id = "coat", TenantId = "t", Category = ItemCategory.Outerwear, CreatedAt = WorkerTestHost.Now });
        await _host.Repository.SaveAsync(new LookEntity
        {
            Id = "look", TenantId = "t", Name = "Navy and Beige", Version = 3, CreatedAt = WorkerTestHost.Now,
            Slots = [new() { Slot = OutfitSlot.Outerwear, ItemId = "coat" }, new() { Slot = OutfitSlot.Shoes, ItemId = "heel" },
                     new() { Slot = OutfitSlot.Shoes, ItemId = "pump" }, new() { Slot = OutfitSlot.Shoes, ItemId = "loafer" }],
        });
        await _host.Repository.SaveAsync(new FeedUserPostEntity { Id = "up", OwnerTenantId = "t", LookId = "look", SharedAt = WorkerTestHost.Now });

        var dry = await DataFixCommand.RemoveHeelsAsync(_host.Repository, "navy and beige", dryRun: true, default);
        Assert.Contains("removed heel, pump", dry.Single()[2]);
        Assert.Equal(4, (await Look()).Slots.Count);

        await DataFixCommand.RemoveHeelsAsync(_host.Repository, "Navy and Beige", dryRun: false, default);
        var look = await Look();
        Assert.Equal(["coat", "loafer"], look.Slots.Select(s => s.ItemId));
        Assert.Equal(4, look.Version);

        Assert.Equal("no shared look of that name", (await DataFixCommand.RemoveHeelsAsync(_host.Repository, "Other", dryRun: false, default)).Single()[2]);
    }

    [Fact]
    public void DataFix_IsDevOnly()
    {
        Assert.NotNull(OpsArguments.Parse(["data-fix", "--stage", "prod", "--bag-type", "a=backpack"]).Error);
        Assert.Null(OpsArguments.Parse(["data-fix", "--stage", "dev", "--bag-type", "a=backpack", "--look", "Navy and Beige", "--remove-heels", "--dry-run"]).Error);
    }

    private async Task<CatalogProductEntity> Product(string id) =>
        (await _host.Repository.GetAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), CatalogProductEntity.GetSk(id)))!;

    private async Task<LookEntity> Look() => (await _host.Repository.GetAsync<LookEntity>(LookEntity.GetPk("t"), LookEntity.GetSk("look")))!;
}
