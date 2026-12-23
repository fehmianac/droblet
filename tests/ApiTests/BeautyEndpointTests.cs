using System.Net;
using Domain.Domain;
using Domain.Entity;
using Domain.Enum;
using Domain.Events;
using Domain.Extensions;
using Domain.Services;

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
}
