namespace OpsPortal.Api.Repositories;

/// <summary>Finds one order by its platform's ID, with Stuck worked out at <c>Now</c>.</summary>
public sealed record OrderLookup(
    string Platform,

    string PlatformOrderId,

    DateTimeOffset Now,

    TimeSpan QueuedStuckMargin,

    TimeSpan RetryStuckMargin
);
