using Domain.Entity;
using Domain.Enum;
using Domain.Events;
using Domain.Services;
using Domain.Services.Ai;
using ItemProcessor.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tests.Shared;

namespace ItemProcessorTests;

/// <summary>Çocuk dolabı item recognition (docs/api/kids.md §5) with a fake recognizer — no model is called.</summary>
public class KidItemRecognitionJobServiceTests
{
    private const string Tenant = "01JTENANT0000000000000000K";
    private const string Child = "01JCHILD00000000000000000A";
    private const string ItemId = "01JKIDITEM000000000000000A";

    private sealed class FakeRecognizer(KidItemSuggestion answer) : IKidItemRecognizer
    {
        public int Calls { get; private set; }

        public Task<KidItemSuggestion> RecognizeKidItemAsync(ImageInput photo, string language, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(answer);
        }
    }

    private static readonly KidItemSuggestion Figure = new(true, false, KidCategory.Figure, null, "Zimomo", "Pop Mart", "The Monsters", null, null, ["series"]);

    private static WorkerTestHost Host(FakeRecognizer recognizer) => new(services =>
    {
        services.AddSingleton<IKidItemRecognitionJobService, KidItemRecognitionJobService>();
        services.RemoveAll<IKidItemRecognizer>();
        services.AddSingleton<IKidItemRecognizer>(recognizer);
    });

    private static async Task<JobEntity> ArrangeAsync(WorkerTestHost host, string? typedName = null)
    {
        var job = await host.QueueJobAsync(Tenant, JobKind.KidItemRecognize);
        await host.Repository.SaveAsync(new KidItemEntity
        {
            Id = ItemId, TenantId = Tenant, ChildId = Child, Status = KidItemStatus.Recognizing, JobId = job.Id, Language = "tr", Name = typedName,
            Version = 1, CreatedAt = WorkerTestHost.Now, UpdatedAt = WorkerTestHost.Now,
        });
        await host.Storage.PutAsync(StorageKeys.Upload(Tenant, ItemId), TestImages.JpegWithExif(), "image/jpeg", default);
        return job;
    }

    private static Task ProcessAsync(WorkerTestHost host, JobEntity job) =>
        host.Get<IKidItemRecognitionJobService>().ProcessAsync(new ItemProcessRequestedEvent(Tenant, job.Id, ItemId, ChildId: Child), false, default);

    private static Task<KidItemEntity?> ItemAsync(WorkerTestHost host) =>
        host.Repository.GetAsync<KidItemEntity>(KidItemEntity.GetPk(Tenant), KidItemEntity.GetSk(Child, ItemId));

    [Fact]
    public async Task AToy_IsRecognised_WithItsSeries_ThePhotoIsKeptPrivately()
    {
        var ai = new FakeRecognizer(Figure);
        var host = Host(ai);
        var job = await ArrangeAsync(host, typedName: "Benim Labubum");

        await ProcessAsync(host, job);

        var item = (await ItemAsync(host))!;
        Assert.Equal((KidItemStatus.Ready, KidCategory.Figure, "The Monsters", "Benim Labubum"), (item.Status, item.Category, item.Series, item.Name));
        Assert.Equal(["series"], item.FlaggedFields);
        Assert.Equal(JobStatus.Completed, (await host.JobAsync(job))!.Status);
        Assert.StartsWith(StorageKeys.KidsPrefix(Tenant), item.ImageKey);
        Assert.False(host.Storage.Objects.ContainsKey(StorageKeys.Upload(Tenant, ItemId)));
        Assert.Equal(1, ai.Calls);
    }

    [Fact]
    public async Task APersonInThePhoto_DeletesThePhoto_KeepsNothing_FailsPersonInPhoto()
    {
        var host = Host(new FakeRecognizer(new KidItemSuggestion(false, true, null, null, null, null, null, null, null, [])));
        var job = await ArrangeAsync(host);

        await ProcessAsync(host, job);

        var item = (await ItemAsync(host))!;
        Assert.Equal((KidItemStatus.Failed, JobFailure.PersonInPhoto, (string?)null, (KidCategory?)null), (item.Status, item.Failure, item.ImageKey, item.Category));
        Assert.DoesNotContain(host.Storage.Objects.Keys, k => k.StartsWith(StorageKeys.KidsPrefix(Tenant), StringComparison.Ordinal));
        Assert.False(host.Storage.Objects.ContainsKey(StorageKeys.Upload(Tenant, ItemId)));
        Assert.Equal(JobStatus.Failed, (await host.JobAsync(job))!.Status);
    }

    [Fact]
    public void Guard_DropsEverything_WhenAPersonIsVisible_AndFieldsOutsideTheirCategory()
    {
        var conf = KidItemRecognitionGuard.Fields.ToDictionary(f => f, _ => 0.9);
        var person = KidItemRecognitionGuard.Clean(new KidItemRecognitionRaw(true, true, KidCategory.Clothing, "top", "Tişört", null, null, KidOccasion.School, null, conf));
        Assert.Equal((true, false, (string?)null), (person.PersonVisible, person.IsItem, person.Name));

        var top = KidItemRecognitionGuard.Clean(new KidItemRecognitionRaw(true, false, KidCategory.Clothing, "tiara", "Tişört", "LCW", "Seri", KidOccasion.School, 5, conf));
        Assert.Equal(((string?)null, (string?)null, KidOccasion.School, (int?)null), (top.Subtype, top.Series, top.Occasion, top.AgeMin));

        var balm = KidItemRecognitionGuard.Clean(new KidItemRecognitionRaw(true, false, KidCategory.Cosmetics, null, "Balm", null, null, KidOccasion.Daily, 3, conf));
        Assert.Equal(((KidOccasion?)null, 3), (balm.Occasion, balm.AgeMin));
    }
}
