namespace OrderPlane.Functions.Config;

/// <summary>
/// The send's retries, capped so the webhook still replies within Grab's 10 seconds (ADR-0003 §2, step 5).
/// <see href="https://learn.microsoft.com/azure/service-bus-messaging/service-bus-timeouts-retries#configure-retry-options"/>
/// </summary>
public sealed class ServiceBusSendOptions
{
    public const string SectionName = "ServiceBus:Send";

    public TimeSpan TryTimeout { get; set; } = TimeSpan.FromSeconds(3);

    public int MaxRetries { get; set; } = 1;

    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(500);

    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(1);
}
