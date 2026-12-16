namespace OrderPlane.Functions.Core.Admin;

/// <summary>
/// One order an admin asked to re-run.
/// </summary>
public sealed record RerunTarget(
    string Platform,

    string PlatformOrderId
);
