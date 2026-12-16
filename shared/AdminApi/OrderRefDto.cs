namespace AdminApi;

/// <summary>
/// One order by its two parts, never the joined key (data model, Identity).
/// </summary>
public sealed record OrderRefDto(
    string Platform,

    string PlatformOrderId
);
