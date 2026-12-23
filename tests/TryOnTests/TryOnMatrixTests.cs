using Domain.Entity;
using Domain.Enum;
using Domain.Events;
using Domain.Services;
using Domain.Services.Ai;
using Domain.Services.Styling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tests.Shared;
using TryOn.Services;

namespace TryOnTests;

/// <summary>
/// Request 2026-12-23 (P0 "Virtual Try-On hata matrisi"): women and men, a body or a face photo, shorts, trousers, a layered
/// multi-piece outfit, catalog pieces with an on-model or a flat-lay picture — each try-on renders once with every piece in
/// wear order and the figure of the wearer, completes and uses exactly one credit; a piece without a usable image fails
/// before any render, names the piece and refunds. Recorded answers only: no AI call.
/// </summary>
public class TryOnMatrixTests
{
    private const string Tenant = "01JTENANT0000000000000000M";

    private sealed class RecordingRenderer : ITryOnRenderer
    {
        public List<(string Path, IReadOnlyList<ImageInput> Garments, TryOnFigure? Figure)> Calls { get; } = [];

        public Task<ImageInput> RenderAsync(ImageInput bodyPhoto, IReadOnlyList<ImageInput> garments, CancellationToken ct, string? quality = null)
        {
            Calls.Add(("body", garments, null));
            return Task.FromResult(new ImageInput([7, 7, 7], "image/webp"));
        }

        public Task<ImageInput> RenderFromFaceAsync(ImageInput facePhoto, IReadOnlyList<ImageInput> garments, TryOnFigure figure, CancellationToken ct, string? quality = null)
        {
            Calls.Add(("face", garments, figure));
            return Task.FromResult(new ImageInput([7, 7, 7], "image/webp"));
        }

        public Task<ImageInput> RenderOutfitPhotoAsync(ImageInput subject, ImageInput outfitPhoto, TryOnFigure? figure, CancellationToken ct, string? quality = null) =>
            throw new InvalidOperationException("not an outfit photo try-on");
    }

    /// <summary>Catalog pictures: "model" = worn by a model, "flat" = a packshot; "gone" cannot be read (AVIF that stayed AVIF).</summary>
    private sealed class CatalogImages : ICatalogProductLookup
    {
        public static readonly Dictionary<string, (ItemCategory Category, byte Marker)> Products = new(StringComparer.Ordinal)
        {
            ["p-shorts-model"] = (ItemCategory.Bottom, 31),
            ["p-trousers-flat"] = (ItemCategory.Bottom, 32),
            ["p-coat-model"] = (ItemCategory.Outerwear, 33),
            ["p-boots-flat"] = (ItemCategory.Shoes, 34),
            ["p-gone"] = (ItemCategory.Shoes, 0),
        };

        public Task<ProductSnapshot?> GetAsync(string productId, CancellationToken ct) =>
            Task.FromResult(Products.TryGetValue(productId, out var p)
                ? new ProductSnapshot(productId, productId, "brand", "Brand", p.Category, ["black"], null, [], $"https://catalog.test/{productId}.webp", false, [])
                : null);

        public Task<ImageInput?> ReadImageAsync(ProductSnapshot product, CancellationToken ct) =>
            Task.FromResult(product.Id == "p-gone" ? null : new ImageInput([Products[product.Id].Marker], "image/webp", product.Category));
    }

    public static TheoryData<Segment, PhotoKind, string> Matrix()
    {
        var data = new TheoryData<Segment, PhotoKind, string>();
        foreach (var segment in new[] { Segment.Women, Segment.Men })
            foreach (var photo in new[] { PhotoKind.Body, PhotoKind.Face })
                foreach (var outfit in new[] { "shorts", "trousers", "layered", "catalog-model" })
                    data.Add(segment, photo, outfit);
        return data;
    }

    /// <summary>The outfit's pieces (own items by id, catalog products by "p-") and the markers expected in wear order.</summary>
    private static (OutfitPiece[] Pieces, byte[] WearOrder) Outfit(string outfit) => outfit switch
    {
        "shorts" => ([new("i-tee", null), new(null, "p-shorts-model")], [11, 31]),
        "trousers" => ([new(null, "p-trousers-flat"), new("i-tee", null), new("i-sneaker", null)], [11, 32, 14]),
        // Layered: given outside-in on purpose; the renderer gets them inside-out (top, bottom, outerwear, shoes, bag).
        "layered" => ([new("i-bag", null), new(null, "p-boots-flat"), new(null, "p-coat-model"), new("i-jeans", null), new("i-shirt", null), new("i-tee", null)],
            [12, 11, 13, 33, 34, 15]),
        "catalog-model" => ([new(null, "p-coat-model"), new(null, "p-trousers-flat"), new("i-shirt", null)], [12, 32, 33]),
        _ => throw new ArgumentOutOfRangeException(nameof(outfit)),
    };

    private static readonly (string Id, ItemCategory Category, byte Marker)[] OwnItems =
    [
        ("i-tee", ItemCategory.Top, 11), ("i-shirt", ItemCategory.Top, 12), ("i-jeans", ItemCategory.Bottom, 13),
        ("i-sneaker", ItemCategory.Shoes, 14), ("i-bag", ItemCategory.Bag, 15),
    ];

    private static async Task<(WorkerTestHost Host, RecordingRenderer Renderer, JobEntity Job, TryOnRequestedEvent Message)> ArrangeAsync(
        Segment segment, PhotoKind photoKind, OutfitPiece[] pieces)
    {
        var renderer = new RecordingRenderer();
        var host = new WorkerTestHost(services =>
        {
            services.AddSingleton<ITryOnJobService, TryOnJobService>();
            services.RemoveAll<ITryOnRenderer>();
            services.AddSingleton<ITryOnRenderer>(renderer);
            services.RemoveAll<ICatalogProductLookup>();
            services.AddSingleton<ICatalogProductLookup>(new CatalogImages());
        });
        await host.MakePremiumAsync(Tenant);
        foreach (var (id, category, marker) in OwnItems)
        {
            var key = StorageKeys.ItemImage(Tenant, id);
            await host.Storage.PutAsync(key, [marker], "image/webp", default);
            await host.Repository.SaveAsync(new ItemEntity { Id = id, TenantId = Tenant, Category = category, ImageKey = key, Version = 1 });
        }

        var photo = await host.AddPhotoAsync(Tenant, photoKind);
        var face = photoKind == PhotoKind.Face;
        var subject = face ? TryOnRules.FaceSubjectKey(photo.Id, BodyType.Pear, 175, ClothingSize.M) : photo.Id;
        var target = new TryOnTarget(TryOnTargetKind.Look, TryOnFingerprint.Of(pieces), 0);
        var creditKey = CreditLedger.TryOnIdempotencyKey(subject, target.Kind, target.Id, target.Version);
        var job = await host.QueueJobAsync(Tenant, JobKind.TryOn, creditKey);
        job.Input = StylingJson.Serialize(new TryOnJobInput(pieces));
        await host.Repository.SaveAsync(job);
        await host.Get<ICreditService>().ReserveAsync(Tenant, creditKey, job.Id, default);
        var message = face
            ? new TryOnRequestedEvent(Tenant, job.Id, target, subject, creditKey, TryOnSource.Face, photo.Id, BodyType.Pear, 175, ClothingSize.M, segment)
            : new TryOnRequestedEvent(Tenant, job.Id, target, subject, creditKey, Segment: segment);
        return (host, renderer, job, message);
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task EveryCombination_RendersOnceInWearOrder_WithTheWearersFigure_AndUsesOneCredit(Segment segment, PhotoKind photo, string outfit)
    {
        var (pieces, wearOrder) = Outfit(outfit);
        var (host, renderer, job, message) = await ArrangeAsync(segment, photo, pieces);

        await host.Get<ITryOnJobService>().ProcessAsync(message, false, default);

        var done = (await host.JobAsync(job))!;
        Assert.Equal(JobStatus.Completed, done.Status);
        Assert.Null(done.Failure);
        var call = Assert.Single(renderer.Calls);
        Assert.Equal(photo == PhotoKind.Face ? "face" : "body", call.Path);
        Assert.Equal(wearOrder, call.Garments.Select(g => g.Data.Single()));
        if (photo == PhotoKind.Face)
            Assert.Equal((segment, BodyType.Pear, 175), (call.Figure!.Segment, call.Figure.BodyType, call.Figure.HeightCm));
        Assert.Equal(29, await host.RemainingCreditsAsync(Tenant));
        Assert.Single(await host.Repository.GetAllAsync<TryOnImageEntity>(TryOnImageEntity.GetPk(Tenant)));
    }

    [Theory]
    [InlineData(Segment.Women, PhotoKind.Body)]
    [InlineData(Segment.Men, PhotoKind.Face)]
    public async Task APieceWithoutAUsableImage_FailsBeforeAnyRender_NamesThePiece_AndRefunds(Segment segment, PhotoKind photo)
    {
        var (host, renderer, job, message) = await ArrangeAsync(segment, photo, [new("i-tee", null), new(null, "p-trousers-flat"), new(null, "p-gone")]);

        await host.Get<ITryOnJobService>().ProcessAsync(message, false, default);

        var failed = (await host.JobAsync(job))!;
        Assert.Equal((JobStatus.Failed, JobFailure.SourceDeleted), (failed.Status, failed.Failure));
        Assert.Equal("""{"garmentUnavailable":["product:p-gone"]}""", failed.Result);
        Assert.Empty(renderer.Calls);
        Assert.Equal(30, await host.RemainingCreditsAsync(Tenant));
    }
}
