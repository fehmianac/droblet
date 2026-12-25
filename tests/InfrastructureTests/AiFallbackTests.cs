using System.Net;
using System.Text;
using Domain.Enum;
using Domain.Options;
using Domain.Services.Ai;
using Infrastructure.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace InfrastructureTests;

/// <summary>Ai:FallbackModels: a failed call is sent once more on the alternative model (request 2026-12-23 §9.1).</summary>
public class AiFallbackTests
{
    /// <summary>Fails every request naming <paramref name="failingModel"/> with the given status / code; answers the rest.</summary>
    private sealed class FailingModelHandler(string failingModel, HttpStatusCode status, string code, string okBody) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sent = request.Content is null ? "" : Encoding.Latin1.GetString(await request.Content.ReadAsByteArrayAsync(cancellationToken));
            Bodies.Add(sent);
            return sent.Contains(failingModel, StringComparison.Ordinal)
                ? new HttpResponseMessage(status) { Content = new StringContent($$$"""{"error":{"message":"x","code":"{{{code}}}"}}""", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(okBody, Encoding.UTF8, "application/json") };
        }
    }

    private static readonly string Webp = Convert.ToBase64String([.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8, 1]);
    private static string ImageAnswer => $$$"""{"data":[{"b64_json":"{{{Webp}}}"}],"usage":{"input_tokens":700,"output_tokens":1500}}""";
    private const string ChatAnswer = """
        {"model":"m","choices":[{"finish_reason":"stop","message":{"content":"{\"people\":1,\"fullBody\":true,\"faceVisible\":true,\"tooDark\":false,\"blurry\":false,\"appearsMinor\":false}","refusal":null}}]}
        """;

    private static AiOptions Options() => new()
    {
        Enabled = true, ApiKey = "sk-test", TextModel = "gpt-6-astra", ImageModel = "gpt-image-2.5-sunburst", BaseUrl = "https://ai.test/", TimeoutSeconds = 5,
        FallbackImageModel = "gpt-image-2.5-flare", FallbackModels = { ["gpt-6-astra"] = "gpt-6.1-terra" },
    };

    private static readonly ImageInput Photo = new([0xFF, 0xD8, 0xFF], "image/jpeg");

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "moderation_blocked")]
    [InlineData(HttpStatusCode.InternalServerError, "server_error")]
    public async Task FailedTryOn_IsRenderedOnTheFallbackModel(HttpStatusCode status, string code)
    {
        var handler = new FailingModelHandler("gpt-image-2.5-sunburst", status, code, ImageAnswer);
        var provider = new OpenAiProvider(new HttpClient(handler), Fixtures.Monitor(Options()), NullLogger<OpenAiProvider>.Instance);

        var image = await provider.RenderAsync(Photo, [Photo], default);

        Assert.Equal("image/webp", image.ContentType);
        Assert.Equal(2, handler.Bodies.Count);
        Assert.Contains("gpt-image-2.5-flare", handler.Bodies[1]);
    }

    [Fact]
    public async Task FailedTextCall_IsSentToTheFallbackModel()
    {
        var handler = new FailingModelHandler("\"gpt-6-astra\"", HttpStatusCode.ServiceUnavailable, "overloaded", ChatAnswer);
        var provider = new OpenAiProvider(new HttpClient(handler), Fixtures.Monitor(Options()), NullLogger<OpenAiProvider>.Instance);

        await provider.InspectAsync(Photo, PhotoKind.Body, default);

        Assert.Equal(2, handler.Bodies.Count);
        Assert.Contains("\"gpt-6.1-terra\"", handler.Bodies[1]);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "insufficient_quota")]
    [InlineData(HttpStatusCode.Unauthorized, "invalid_api_key")]
    public async Task BillingOrKeyFailure_HasNoFallback(HttpStatusCode status, string code)
    {
        var handler = new FailingModelHandler("gpt-image-2.5-sunburst", status, code, ImageAnswer);
        var provider = new OpenAiProvider(new HttpClient(handler), Fixtures.Monitor(Options()), NullLogger<OpenAiProvider>.Instance);

        await Assert.ThrowsAsync<AiProviderException>(() => provider.RenderAsync(Photo, [Photo], default));
        Assert.Single(handler.Bodies);
    }

    [Fact]
    public async Task TheFallbackIsTriedOnce_AndAModelWithoutOneFailsAsBefore()
    {
        var options = Options();
        options.FallbackModels["gpt-image-2.5-flare"] = "gpt-image-2.5-sunburst"; // a loop is still one extra call
        var handler = new FailingModelHandler("gpt-image-2.5", HttpStatusCode.BadRequest, "moderation_blocked", ImageAnswer);
        var provider = new OpenAiProvider(new HttpClient(handler), Fixtures.Monitor(options), NullLogger<OpenAiProvider>.Instance);
        await Assert.ThrowsAsync<AiProviderException>(() => provider.RenderAsync(Photo, [Photo], default));
        Assert.Equal(2, handler.Bodies.Count);

        options.FallbackModels.Clear();
        options.FallbackImageModel = null;
        handler.Bodies.Clear();
        await Assert.ThrowsAsync<AiProviderException>(() => provider.RenderAsync(Photo, [Photo], default));
        Assert.Single(handler.Bodies);
    }

    [Fact]
    public void FallbackFor_IgnoresBlankAndSelf()
    {
        var o = Options();
        o.FallbackModels["a"] = " ";
        o.FallbackModels["b"] = "B";
        Assert.Null(o.FallbackFor("a"));
        Assert.Null(o.FallbackFor("b"));
        Assert.Null(o.FallbackFor(null));
        Assert.Equal("gpt-image-2.5-flare", o.FallbackFor("gpt-image-2.5-sunburst", image: true));
        Assert.Null(o.FallbackFor("gpt-image-2.5-flare", image: true)); // the general fallback never names the model itself
        Assert.Equal("gpt-6.1-terra", o.FallbackFor("gpt-6-astra"));
        Assert.Null(o.FallbackFor("gpt-6-sol"));
    }
}
