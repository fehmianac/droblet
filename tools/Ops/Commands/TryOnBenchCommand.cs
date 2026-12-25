using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Amazon.S3;
using Domain.Entity;
using Domain.Enum;
using Domain.Manager;
using Domain.Options;
using Domain.Services.Admin;
using Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ulid = Domain.Extensions.Ulid;

namespace Ops.Commands;

/// <summary>
/// tryon-bench (dev only; request 2026-12-23 §9.1 / P0 checklist, owner approved ~50 AI calls on 2026-12-25): the try-on
/// of catalog products on a fresh women's and a fresh men's throw-away user (synthetic body photos from ops-fixtures/):
/// per segment a top, trousers, shorts, outerwear and a Lululemon piece one by one, then a two-piece and a four-piece
/// (layered) look, then --burst N singles at once. Brand pictures are what the shop shows — mostly worn by a model.
/// Prints success rate and p50 / p95 time per case kind against the PDF targets (single 3–5 s, outfit 8–15 s, 99 %).
/// Every POST that can reach the image model counts against --max-calls (default 30, at most 55); a saved look also
/// queues its AI cover (counted). The users are deleted at the end.
/// </summary>
internal sealed class TryOnBenchCommand(IServiceProvider services, OpsArguments args, OpsOutput output)
{
    public const int DefaultMaxCalls = 30;
    public const int MaxCalls = 55;
    private static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(4);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly List<Result> _results = [];
    private int _calls;
    private int _maxCalls;

    internal sealed record Result(string Segment, string Kind, string Case, string Status, double Seconds);

    private sealed record Session(string Token, string Segment);

    public async Task<int> RunAsync(CancellationToken ct)
    {
        _maxCalls = Math.Clamp(args.IntOption("max-calls", DefaultMaxCalls), 1, MaxCalls);
        var burst = Math.Clamp(args.IntOption("burst", 0), 0, 8);
        _http.BaseAddress = new Uri((args.Option("api-url") ?? AiSmokeCommand.DevApiUrl).TrimEnd('/') + "/");
        var ai = services.GetRequiredService<IOptionsMonitor<AiOptions>>().CurrentValue;
        var label = args.Option("label") ?? ai.ImageModel ?? "?";
        output.Line($"tryon-bench ({args.Stage}) [{label}]: image {ai.ImageModel} (fallback {ai.FallbackImageModel ?? "-"}), quality {ai.ImageFor(ImageUse.TryOn).Quality ?? "default"}, " +
                    $"max {_maxCalls} AI calls, burst {burst}");

        var repository = services.GetRequiredService<IRepository>();
        var products = (await repository.GetAllAsync<CatalogProductEntity>(CatalogProductEntity.GetPk(), ct))
            .Where(p => !p.Retired && p.Images.Count > 0).OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
        var fixtures = new SmokeFixtures(services.GetRequiredService<IAmazonS3>(), services.GetRequiredService<OpenAiProvider>(),
            OpsHost.PhotoBucket(args.Stage), new ImageCallBudget(2), output);

        var sessions = new List<Session>();
        try
        {
            foreach (var (segment, fixture) in new[] { ("women", SmokeFixtures.Body), ("men", SmokeFixtures.BodyMan) })
            {
                var session = await SetUpAsync(segment, fixture, fixtures, ct);
                if (session is null)
                    continue;
                sessions.Add(session);
                var picks = Pick(products, segment == "men" ? CatalogSegment.Men : CatalogSegment.Women);
                foreach (var (name, product) in picks.Singles)
                    await TryOnAsync(session, "single", name, new JsonObject { ["kind"] = "product", ["id"] = product.Id }, ct);
                foreach (var (name, pieces) in picks.Outfits)
                    if (await LookAsync(session, name, pieces, ct) is { } lookId)
                        await TryOnAsync(session, "outfit", name, new JsonObject { ["kind"] = "look", ["id"] = lookId }, ct);
                if (burst > 0)
                {
                    var spare = picks.Spare.Take(burst).ToList();
                    await Task.WhenAll(spare.Select(p => TryOnAsync(session, "burst", $"{p.Category} {p.Id}", new JsonObject { ["kind"] = "product", ["id"] = p.Id }, ct)));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            output.Error($"tryon-bench aborted: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            foreach (var session in sessions)
            {
                var (status, _, _) = await CallAsync(session, HttpMethod.Delete, "v1/auth/me", null, CancellationToken.None);
                output.Line($"DELETE v1/auth/me ({session.Segment}) → {status}");
            }
            Report(label);
        }
        return 0;
    }

    internal sealed record PickSet(
        IReadOnlyList<(string Name, CatalogProductEntity Product)> Singles,
        IReadOnlyList<(string Name, IReadOnlyList<CatalogProductEntity> Pieces)> Outfits,
        IReadOnlyList<CatalogProductEntity> Spare);

    /// <summary>The P0 checklist for one segment (unisex products count for both), first product by id of each kind.</summary>
    internal static PickSet Pick(IReadOnlyList<CatalogProductEntity> all, CatalogSegment segment)
    {
        var mine = all.Where(p => p.Segment == segment || p.Segment == CatalogSegment.Unisex).ToList();
        CatalogProductEntity? First(Func<CatalogProductEntity, bool> match, params CatalogProductEntity?[] not) =>
            mine.FirstOrDefault(p => match(p) && !not.Any(n => n?.Id == p.Id));
        bool Is(CatalogProductEntity p, params ProductCategory[] c) => c.Contains(p.Category);

        var top = First(p => Is(p, ProductCategory.Tshirt, ProductCategory.Shirt, ProductCategory.Blouse, ProductCategory.Knitwear, ProductCategory.Sweatshirt));
        var trousers = First(p => Is(p, ProductCategory.Trousers, ProductCategory.Jeans));
        var shorts = First(p => Is(p, ProductCategory.Shorts));
        var outer = First(p => Is(p, ProductCategory.Jacket, ProductCategory.Coat));
        var shoes = First(p => Is(p, ProductCategory.Shoes));
        var lulu = First(p => p.BrandId == "lululemon" && Is(p, ProductCategory.Trousers, ProductCategory.Shorts, ProductCategory.Activewear, ProductCategory.Tshirt), trousers, shorts, top);

        var singles = new List<(string, CatalogProductEntity)>();
        foreach (var (name, p) in new[] { ("top", top), ("trousers", trousers), ("shorts", shorts), ("outerwear", outer), ("lululemon", lulu) })
            if (p is not null)
                singles.Add(($"{name} {p.Id}", p));
        var outfits = new List<(string, IReadOnlyList<CatalogProductEntity>)>();
        var top2 = First(p => Is(p, ProductCategory.Tshirt, ProductCategory.Shirt, ProductCategory.Blouse, ProductCategory.Knitwear, ProductCategory.Sweatshirt), top) ?? top;
        var bottom2 = First(p => Is(p, ProductCategory.Trousers, ProductCategory.Jeans, ProductCategory.Shorts), trousers, shorts) ?? trousers;
        if (top2 is not null && bottom2 is not null)
            outfits.Add(("2 pieces (top + bottom)", [top2, bottom2]));
        if (top is not null && trousers is not null && outer is not null && shoes is not null)
            outfits.Add(("4 pieces layered (top + trousers + outerwear + shoes)", [top, trousers, outer, shoes]));
        var used = singles.Select(s => s.Item2.Id).Concat(outfits.SelectMany(o => o.Item2).Select(p => p.Id)).ToHashSet(StringComparer.Ordinal);
        var spare = mine.Where(p => !used.Contains(p.Id) && Is(p, ProductCategory.Tshirt, ProductCategory.Shirt, ProductCategory.Knitwear, ProductCategory.Trousers, ProductCategory.Jeans, ProductCategory.Jacket))
            .ToList();
        return new PickSet(singles, outfits, spare);
    }

    private static string SlotOf(ProductCategory c) => c switch
    {
        ProductCategory.Jacket or ProductCategory.Coat => "outerwear",
        ProductCategory.Trousers or ProductCategory.Jeans or ProductCategory.Shorts or ProductCategory.Skirt => "bottom",
        ProductCategory.Shoes => "shoes",
        ProductCategory.Bag or ProductCategory.Accessory => "bagAccessory",
        _ => "top",
    };

    // ── calls ────────────────────────────────────────────────────────────────────────────────────────────────────────

    private bool Take()
    {
        if (Interlocked.Increment(ref _calls) <= _maxCalls)
            return true;
        output.Line($"AI call cap {_maxCalls} reached — the rest is skipped");
        return false;
    }

    private async Task<Session?> SetUpAsync(string segment, SmokeFixtures.Fixture fixture, SmokeFixtures fixtures, CancellationToken ct)
    {
        var email = $"tryon-bench-{segment}+{DateTime.UtcNow:yyyyMMddHHmmss}@example.com";
        var (status, body, _) = await CallAsync(null, HttpMethod.Post, "v1/auth/register",
            new JsonObject { ["name"] = "Try-on Bench", ["email"] = email, ["password"] = "Bench-" + Guid.NewGuid().ToString("N"), ["ageConfirmed"] = true }, ct);
        if (status != 201)
        {
            output.Error($"register {status} {AiSmokeCommand.Code(body)}");
            return null;
        }
        var session = new Session(body!["accessToken"]!.GetValue<string>(), segment);
        await services.GetRequiredService<IAdminAppUserService>().GrantTestPremiumAsync(OpsHost.Actor, body["userId"]!.GetValue<string>(), 1, "tryon-bench", null, ct);
        var consents = new JsonArray(AiSmokeCommand.ConsentTypes.Select(t => (JsonNode)new JsonObject { ["type"] = t, ["granted"] = true, ["version"] = ConsentOptions.DefaultVersion }).ToArray());
        await CallAsync(session, HttpMethod.Put, "v1/tenant/consents", new JsonObject { ["consents"] = consents, ["source"] = "onboarding", ["locale"] = "tr" }, ct);
        await CallAsync(session, HttpMethod.Put, "v1/tenant/style-profile",
            new JsonObject { ["segment"] = segment, ["styleTags"] = new JsonArray("minimal", "classic"), ["budget"] = "mixed", ["baseVersion"] = 0 }, ct);
        await CallAsync(session, HttpMethod.Put, "v1/tenant/body-profile", new JsonObject { ["heightCm"] = segment == "men" ? 180 : 168, ["size"] = "m", ["baseVersion"] = 0 }, ct);
        var (data, generated) = await fixtures.GetAsync(fixture, ct);
        if (generated)
            Interlocked.Increment(ref _calls);
        (status, var slot, _) = await CallAsync(session, HttpMethod.Post, "v1/tenant/photo/upload-url", new JsonObject { ["kind"] = "body", ["contentType"] = "image/jpeg" }, ct);
        if (status != 200 || slot is null || await AiSmokeCommand.PresignedPostAsync(slot, data, "image/jpeg", ct) is not null)
        {
            output.Error($"{segment}: body photo upload failed ({status})");
            return session;
        }
        var (put, _, _) = await CallAsync(session, HttpMethod.Put, "v1/tenant/photo/body",
            new JsonObject { ["uploadId"] = slot["uploadId"]!.GetValue<string>(), ["clientMutationId"] = Ulid.New() }, ct);
        output.Line($"{segment}: user {email}, body photo {(put == 200 ? "active" : $"failed {put}")}{(generated ? " (fixture generated now)" : "")}");
        return session;
    }

    private async Task<string?> LookAsync(Session session, string name, IReadOnlyList<CatalogProductEntity> pieces, CancellationToken ct)
    {
        if (!Take()) // the saved look's AI cover
            return null;
        var id = Ulid.New();
        var slots = new JsonArray(pieces.Select(p => (JsonNode)new JsonObject { ["slot"] = SlotOf(p.Category), ["productId"] = p.Id }).ToArray());
        var (status, body, _) = await CallAsync(session, HttpMethod.Post, "v1/tenant/look",
            new JsonObject { ["id"] = id, ["name"] = $"Bench {name}", ["slots"] = slots, ["favorite"] = false, ["source"] = "builder" }, ct);
        if (status is 200 or 201)
            return id;
        output.Error($"{session.Segment}: look {name} → {status} {AiSmokeCommand.Code(body)}");
        return null;
    }

    private async Task TryOnAsync(Session session, string kind, string name, JsonObject target, CancellationToken ct)
    {
        if (!Take())
            return;
        var watch = Stopwatch.StartNew();
        var (status, body, _) = await CallAsync(session, HttpMethod.Post, "v1/tenant/tryon", new JsonObject { ["requestId"] = Ulid.New(), ["target"] = target }, ct);
        string final;
        if (status == 200)
            final = "cached";
        else if (status != 202 || body?["job"]?["id"]?.GetValue<string>() is not { } jobId)
            final = $"http {status} {AiSmokeCommand.Code(body)}";
        else
        {
            JsonNode? job = null;
            while (watch.Elapsed < JobTimeout)
            {
                await Task.Delay(500, ct);
                var (s, j, _) = await CallAsync(session, HttpMethod.Get, $"v1/tenant/job/{jobId}", null, ct);
                if (s == 200 && j?["status"]?.GetValue<string>() is "completed" or "failed")
                {
                    job = j;
                    break;
                }
            }
            final = job?["status"]?.GetValue<string>() switch
            {
                "completed" => "completed",
                "failed" => $"failed:{job["failure"]}{(job["result"]?["garmentUnavailable"] is { } g ? $" ({g})" : "")}",
                _ => "timeout",
            };
        }
        lock (_results)
            _results.Add(new Result(session.Segment, kind, name, final, watch.Elapsed.TotalSeconds));
        output.Line($"{session.Segment} {kind} {name}: {final} · {watch.Elapsed.TotalSeconds:0.0}s");
    }

    // ── report ───────────────────────────────────────────────────────────────────────────────────────────────────────

    private void Report(string label)
    {
        var rows = _results.Select(r => (IReadOnlyList<string>)[r.Segment, r.Kind, r.Case, r.Status, r.Seconds.ToString("0.0", CultureInfo.InvariantCulture)]).ToList();
        if (rows.Count > 0)
            output.Table(["segment", "kind", "case", "status", "seconds"], rows);
        var summary = new StringBuilder($"### tryon-bench [{label}] — {_results.Count} try-on(s), {_calls} AI call(s) incl. look covers / fixtures\n\n");
        summary.AppendLine("| kind | target | completed | p50 / p95 (s) |");
        summary.AppendLine("|---|---|---|---|");
        foreach (var (kind, target) in new[] { ("single", "3–5 s"), ("outfit", "8–15 s"), ("burst", "—") })
        {
            var all = _results.Where(r => r.Kind == kind).ToList();
            if (all.Count == 0)
                continue;
            var done = all.Where(r => r.Status is "completed" or "cached").Select(r => r.Seconds * 1000).ToList();
            summary.AppendLine($"| {kind} | {target} | {done.Count}/{all.Count} ({100.0 * done.Count / all.Count:0} %) | {AiPerfCommand.Pct(done)} |");
        }
        var total = _results.Count;
        var ok = _results.Count(r => r.Status is "completed" or "cached");
        summary.AppendLine($"\nSuccess {ok}/{total}{(total > 0 ? $" ({100.0 * ok / total:0.0} %, target 99 %)" : "")}.");
        foreach (var failure in _results.Where(r => r.Status is not ("completed" or "cached")))
            summary.AppendLine($"- {failure.Segment} {failure.Kind} {failure.Case}: {failure.Status}");
        output.Line(summary.ToString());
        output.Summary(summary.ToString());
    }

    // ── HTTP ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(int Status, JsonNode? Body, TimeSpan Elapsed)> CallAsync(Session? session, HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (session is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        request.Headers.AcceptLanguage.ParseAdd("tr");
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        var watch = Stopwatch.StartNew();
        using var response = await _http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        JsonNode? json;
        try
        {
            json = string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
        }
        catch (System.Text.Json.JsonException)
        {
            json = new JsonObject { ["raw"] = text.Length > 300 ? text[..300] : text };
        }
        return ((int)response.StatusCode, json, watch.Elapsed);
    }
}
