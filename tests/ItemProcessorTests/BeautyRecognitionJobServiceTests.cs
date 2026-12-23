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

/// <summary>Güzellik çantası recognition (request 2026-12-23 §4) with a fake recognizer — no model is called.</summary>
public class BeautyRecognitionJobServiceTests
{
    private const string Tenant = "01JTENANT0000000000000000B";
    private const string BeautyId = "01JBEAUTY0000000000000000A";

    private sealed class FakeRecognizer(BeautySuggestion? answer = null, Exception? error = null) : IBeautyRecognizer
    {
        public int Calls { get; private set; }

        public Task<BeautySuggestion> RecognizeBeautyAsync(ImageInput photo, string language, CancellationToken ct)
        {
            Calls++;
            if (error is not null)
                throw error;
            return Task.FromResult(answer ?? new BeautySuggestion(true, "MAC", "Matte Lipstick", BeautyType.Makeup, "lipstick", "Velvet Teddy", "#A8625A", "3 g", ["shade"]));
        }
    }

    private static WorkerTestHost Host(FakeRecognizer recognizer) => new(services =>
    {
        services.AddSingleton<IBeautyRecognitionJobService, BeautyRecognitionJobService>();
        services.RemoveAll<IBeautyRecognizer>();
        services.AddSingleton<IBeautyRecognizer>(recognizer);
    });

    private static async Task<JobEntity> ArrangeAsync(WorkerTestHost host, bool upload = true, string? typedBrand = null)
    {
        var job = await host.QueueJobAsync(Tenant, JobKind.BeautyRecognize);
        await host.Repository.SaveAsync(new BeautyItemEntity
        {
            Id = BeautyId, TenantId = Tenant, Status = BeautyItemStatus.Recognizing, JobId = job.Id, Language = "tr", Brand = typedBrand,
            Version = 1, CreatedAt = WorkerTestHost.Now, UpdatedAt = WorkerTestHost.Now,
        });
        if (upload)
            await host.Storage.PutAsync(StorageKeys.Upload(Tenant, BeautyId), TestImages.JpegWithExif(), "image/jpeg", default);
        return job;
    }

    private static Task ProcessAsync(WorkerTestHost host, JobEntity job, bool last = false) =>
        host.Get<IBeautyRecognitionJobService>().ProcessAsync(new ItemProcessRequestedEvent(Tenant, job.Id, BeautyId, Beauty: true), last, default);

    private static Task<BeautyItemEntity?> ItemAsync(WorkerTestHost host) =>
        host.Repository.GetAsync<BeautyItemEntity>(BeautyItemEntity.GetPk(Tenant), BeautyItemEntity.GetSk(BeautyId));

    [Fact]
    public async Task Recognised_FillsTheDraft_KeepsTheStrippedPhoto_AndRemovesTheUpload()
    {
        var ai = new FakeRecognizer();
        var host = Host(ai);
        var job = await ArrangeAsync(host);

        await ProcessAsync(host, job);

        var item = (await ItemAsync(host))!;
        Assert.Equal((BeautyItemStatus.Ready, "MAC", BeautyType.Makeup, "lipstick", "#A8625A"), (item.Status, item.Brand, item.Type, item.Subtype, item.ShadeHex));
        Assert.Equal(["shade"], item.FlaggedFields);
        Assert.Equal(JobStatus.Completed, (await host.JobAsync(job))!.Status);
        Assert.StartsWith(StorageKeys.BeautyPrefix(Tenant), item.ImageKey);
        Assert.True(host.Storage.Objects.ContainsKey(item.ImageKey!));
        Assert.False(host.Storage.Objects.ContainsKey(StorageKeys.Upload(Tenant, BeautyId)));
        Assert.Equal(1, ai.Calls);
    }

    [Fact]
    public async Task TheUsersOwnValues_AreNeverOverwritten()
    {
        var host = Host(new FakeRecognizer());
        var job = await ArrangeAsync(host, typedBrand: "Benim yazdığım");

        await ProcessAsync(host, job);

        Assert.Equal("Benim yazdığım", (await ItemAsync(host))!.Brand);
    }

    [Fact]
    public async Task NotABeautyProduct_Fails_GuardRejected_FormOpensEmpty()
    {
        var host = Host(new FakeRecognizer(new BeautySuggestion(false, null, null, null, null, null, null, null, [])));
        var job = await ArrangeAsync(host);

        await ProcessAsync(host, job);

        var item = (await ItemAsync(host))!;
        Assert.Equal((BeautyItemStatus.Failed, JobFailure.GuardRejected, (string?)null), (item.Status, item.Failure, item.Brand));
        Assert.Equal(JobFailure.GuardRejected, (await host.JobAsync(job))!.Failure);
    }

    [Fact]
    public async Task MissingUpload_SourceDeleted_NoModelCall()
    {
        var ai = new FakeRecognizer();
        var host = Host(ai);
        var job = await ArrangeAsync(host, upload: false);

        await ProcessAsync(host, job);

        Assert.Equal(BeautyItemStatus.Failed, (await ItemAsync(host))!.Status);
        Assert.Equal(0, ai.Calls);
    }

    [Fact]
    public async Task ProviderRefusal_FailsTheDraft_ProviderError()
    {
        var host = Host(new FakeRecognizer(error: new AiProviderException("refused")));
        var job = await ArrangeAsync(host);

        await ProcessAsync(host, job);

        Assert.Equal((BeautyItemStatus.Failed, JobFailure.ProviderError), ((await ItemAsync(host))!.Status, (await ItemAsync(host))!.Failure));
    }

    [Fact]
    public async Task DeletedBeforeTheWorker_NothingIsWritten()
    {
        var ai = new FakeRecognizer();
        var host = Host(ai);
        var job = await ArrangeAsync(host);
        await host.Repository.DeleteAsync(BeautyItemEntity.GetPk(Tenant), BeautyItemEntity.GetSk(BeautyId));

        await ProcessAsync(host, job);

        Assert.Null(await ItemAsync(host));
        Assert.Equal(JobFailure.SourceDeleted, (await host.JobAsync(job))!.Failure);
        Assert.Equal(0, ai.Calls);
    }
}
