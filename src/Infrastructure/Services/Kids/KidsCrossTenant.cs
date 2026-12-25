using Domain.Entity;
using Domain.Manager;

namespace Infrastructure.Services.Kids;

/// <summary>
/// Çocuk dolabı rows that sit in ANOTHER parent's partitions: the twin of a friendship and the hearts a child left on a
/// friend's pieces. Found through the tenant's own friendship rows, so this runs before those are deleted (account deletion,
/// profile deletion, removing a friend). Idempotent.
/// </summary>
public static class KidsCrossTenant
{
    /// <summary>Account deletion: every friendship of every child of the tenant, and the open friend codes.</summary>
    public static async Task CleanTenantAsync(IRepository repository, string tenantId, CancellationToken ct)
    {
        foreach (var friend in await repository.GetAllAsync<KidFriendEntity>(KidFriendEntity.GetPk(tenantId), ct))
            await RemoveFriendshipAsync(repository, friend, ct);
        var codes = (await repository.GetAllAsync<ChildProfileEntity>(ChildProfileEntity.GetPk(tenantId), ct))
            .Where(c => c.FriendCode is not null)
            .Select(c => (KidFriendCodeEntity.GetPk(), KidFriendCodeEntity.GetSk(c.FriendCode!)))
            .ToList();
        if (codes.Count > 0)
            await repository.BatchDeleteKeysAsync(codes, ct);
    }

    /// <summary>Both rows of a friendship and the hearts given in either direction under it.</summary>
    public static async Task RemoveFriendshipAsync(IRepository repository, KidFriendEntity mine, CancellationToken ct)
    {
        var keys = new List<(string Pk, string Sk)>
        {
            (KidFriendEntity.GetPk(mine.FriendTenantId), KidFriendEntity.GetSk(mine.FriendChildId, mine.FriendshipId)),
            (mine.Pk, mine.Sk),
        };
        keys.AddRange(await HeartsAsync(repository, mine.FriendTenantId, mine.FriendChildId, mine.FriendshipId, ct));
        keys.AddRange(await HeartsAsync(repository, mine.TenantId, mine.ChildId, mine.FriendshipId, ct));
        await repository.BatchDeleteKeysAsync(keys, ct);
    }

    private static async Task<IEnumerable<(string Pk, string Sk)>> HeartsAsync(IRepository repository, string ownerTenantId, string ownerChildId, string friendshipId, CancellationToken ct) =>
        (await repository.GetAllAsync<KidHeartEntity>(KidHeartEntity.GetPk(ownerTenantId), KidHeartEntity.ChildPrefix(ownerChildId), SkOperator.BeginsWith, ct))
            .Where(h => h.FriendshipId == friendshipId)
            .Select(h => (h.Pk, h.Sk));
}

/// <summary>Admin user detail: the child profiles of an account as counts only (no name, no photo).</summary>
public static class KidsAdmin
{
    public static async Task<IReadOnlyList<Domain.Services.AdminChildDto>> ChildrenAsync(IRepository repository, string tenantId, DateOnly today, CancellationToken ct)
    {
        var children = await repository.GetAllAsync<ChildProfileEntity>(ChildProfileEntity.GetPk(tenantId), ct);
        if (children.Count == 0)
            return [];
        var items = await repository.GetAllAsync<KidItemEntity>(KidItemEntity.GetPk(tenantId), ct);
        var wishes = await repository.GetAllAsync<KidWishEntity>(KidWishEntity.GetPk(tenantId), ct);
        var friends = await repository.GetAllAsync<KidFriendEntity>(KidFriendEntity.GetPk(tenantId), ct);
        return children.OrderBy(c => c.CreatedAt).Select(c =>
        {
            var own = items.Where(i => i.ChildId == c.Id && i.Saved).ToList();
            return new Domain.Services.AdminChildDto(c.Id, Domain.Services.KidsCatalog.AgeOf(c.BirthYear, today), c.Avatar, c.SharingEnabled, own.Count,
                own.Count(i => Domain.Services.KidsCatalog.IsCollection(i.Category)),
                wishes.Count(w => w.ChildId == c.Id && w.Status == Domain.Enum.KidWishStatus.Open),
                friends.Count(f => f.ChildId == c.Id), c.CreatedAt);
        }).ToList();
    }
}
