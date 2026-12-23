using Domain.Entity;
using Domain.Manager;
using Domain.Services;

namespace Infrastructure.Services.Store;

/// <summary>
/// IBrandFollowService on BrandFollowEntity rows (tenant partition) with their BrandFollowerEntity twins (brand
/// partition, for the follower counts). A follow writes both rows in one transaction; an unfollow deletes both.
/// </summary>
public sealed class BrandFollowService(IRepository repository, ICatalogService catalog, TimeProvider timeProvider) : IBrandFollowService
{
    public async Task<IReadOnlyList<string>> GetAsync(string tenantId, CancellationToken ct)
    {
        var listed = await ListedBrandsAsync(tenantId, ct);
        return (await RowsAsync(tenantId, ct))
            .Where(r => listed.Contains(r.BrandId))
            .OrderBy(r => r.FollowedAt).ThenBy(r => r.BrandId, StringComparer.Ordinal)
            .Select(r => r.BrandId).ToList();
    }

    public async Task<IReadOnlySet<string>> FollowedIdsAsync(string tenantId, CancellationToken ct) =>
        (await RowsAsync(tenantId, ct)).Select(r => r.BrandId).ToHashSet(StringComparer.Ordinal);

    public async Task<BrandFollowOutcome> SetAsync(string tenantId, IReadOnlyList<string> brandIds, CancellationToken ct)
    {
        var wanted = brandIds.Select(b => b.Trim()).Where(b => b.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count > BrandFollowRules.MaxFollowed)
            return BrandFollowOutcome.TooMany;
        var listed = await ListedBrandsAsync(tenantId, ct);
        if (wanted.Any(b => !listed.Contains(b)))
            return BrandFollowOutcome.BrandNotFound;

        var current = await RowsAsync(tenantId, ct);
        foreach (var gone in current.Where(r => !wanted.Contains(r.BrandId, StringComparer.Ordinal)))
            await DeleteAsync(tenantId, gone.BrandId, ct);
        var have = current.Select(r => r.BrandId).ToHashSet(StringComparer.Ordinal);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        // Kept in the order given: the earlier in the list, the earlier "followed".
        for (var i = 0; i < wanted.Count; i++)
            if (!have.Contains(wanted[i]))
                await PutAsync(tenantId, wanted[i], now.AddTicks(i), ct);
        return BrandFollowOutcome.Ok;
    }

    public async Task<BrandFollowOutcome> FollowAsync(string tenantId, string brandId, CancellationToken ct)
    {
        if (!(await ListedBrandsAsync(tenantId, ct)).Contains(brandId))
            return BrandFollowOutcome.BrandNotFound;
        if (await repository.GetAsync<BrandFollowEntity>(BrandFollowEntity.GetPk(tenantId), BrandFollowEntity.GetSk(brandId), ct) is not null)
            return BrandFollowOutcome.Ok;
        if ((await RowsAsync(tenantId, ct)).Count >= BrandFollowRules.MaxFollowed)
            return BrandFollowOutcome.TooMany;
        await PutAsync(tenantId, brandId, timeProvider.GetUtcNow().UtcDateTime, ct);
        return BrandFollowOutcome.Ok;
    }

    public Task UnfollowAsync(string tenantId, string brandId, CancellationToken ct) => DeleteAsync(tenantId, brandId, ct);

    public async Task<IReadOnlyDictionary<string, int>> FollowerCountsAsync(IEnumerable<string> brandIds, CancellationToken ct)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in brandIds.Distinct(StringComparer.Ordinal))
            counts[id] = (await repository.GetKeysAsync(BrandFollowerEntity.GetPk(id), ct)).Count;
        return counts;
    }

    private Task<List<BrandFollowEntity>> RowsAsync(string tenantId, CancellationToken ct) =>
        repository.GetAllAsync<BrandFollowEntity>(BrandFollowEntity.GetPk(tenantId), ct);

    /// <summary>Live brands listed to the user's segment.</summary>
    private async Task<HashSet<string>> ListedBrandsAsync(string tenantId, CancellationToken ct)
    {
        var segment = await repository.UserSegmentAsync(tenantId, ct);
        return (await catalog.GetBrandsAsync(ct))
            .Where(b => !b.Retired && SegmentPolicy.ShowsBrand(b.Segment, segment))
            .Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
    }

    private Task PutAsync(string tenantId, string brandId, DateTime at, CancellationToken ct) =>
        repository.TransactWriteAsync(
        [
            TransactWriteOperation.Put(new BrandFollowEntity { TenantId = tenantId, BrandId = brandId, FollowedAt = at }),
            TransactWriteOperation.Put(new BrandFollowerEntity { BrandId = brandId, TenantId = tenantId, FollowedAt = at }),
        ], ct);

    private Task DeleteAsync(string tenantId, string brandId, CancellationToken ct) =>
        repository.TransactWriteAsync(
        [
            TransactWriteOperation.Delete(BrandFollowEntity.GetPk(tenantId), BrandFollowEntity.GetSk(brandId)),
            TransactWriteOperation.Delete(BrandFollowerEntity.GetPk(brandId), BrandFollowerEntity.GetSk(tenantId)),
        ], ct);
}
