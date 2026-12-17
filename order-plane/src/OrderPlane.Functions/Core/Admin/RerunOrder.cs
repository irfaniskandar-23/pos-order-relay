namespace OrderPlane.Functions.Core.Admin;

/// <summary>
/// An order set back to <c>QUEUED</c> by a re-run, with what its <c>RERUN</c> message needs.
/// </summary>
public sealed record RerunOrder(
    long OrderId,

    short RerunCount,

    string? PlatformShortOrderNumber
);
