using System.Text;
using Amazon.Lambda.Serialization.SystemTextJson;
using Notifier;

namespace NotifierTests;

/// <summary>
/// EventBridge Scheduler (template ScheduleV2, no Input) sends "detail" as the string "{}", not an object: the payload must
/// deserialize into the handlers' parameter type, or every scheduled run fails before the handler starts (dev, 2026-11-18 → 12-20).
/// </summary>
public class SchedulePayloadTests
{
    private const string SchedulerPayload =
        """{"version":"0","id":"0d6c6a2e-9a8b-4c1e-8f3a-2b7e1a9c4d11","detail-type":"Scheduled Event","source":"aws.scheduler","account":"123456789012","time":"2026-12-20T11:15:00Z","region":"eu-central-1","resources":["arn:aws:scheduler:eu-central-1:123456789012:schedule/default/droblet-dev-notifier-reminder"],"detail":"{}"}""";

    private static ScheduleTick Deserialize(string json) =>
        new DefaultLambdaJsonSerializer().Deserialize<ScheduleTick>(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void SchedulerPayload_WithStringDetail_Deserializes_WithItsTime()
    {
        var tick = Deserialize(SchedulerPayload);
        Assert.Equal(new DateTime(2026, 12, 20, 11, 15, 0, DateTimeKind.Utc), tick.Time?.ToUniversalTime());
    }

    [Fact]
    public void ClassicEventBridgePayload_WithObjectDetail_StillDeserializes()
    {
        var tick = Deserialize(SchedulerPayload.Replace("\"detail\":\"{}\"", "\"detail\":{}"));
        Assert.NotNull(tick.Time);
    }

    [Fact]
    public void TheOldScheduledEventType_CannotReadTheSchedulerPayload() =>
        Assert.ThrowsAny<Exception>(() => new DefaultLambdaJsonSerializer()
            .Deserialize<Amazon.Lambda.CloudWatchEvents.ScheduledEvents.ScheduledEvent>(new MemoryStream(Encoding.UTF8.GetBytes(SchedulerPayload))));

    [Fact]
    public void EmptyPayload_HasNoTime() => Assert.Null(Deserialize("{}").Time);
}
