namespace AdminApi;

/// <summary>
/// The orders to re-run, at most <see cref="AdminRoutes.RerunBatchLimit"/> (ADR-0014 §4).
/// </summary>
public sealed record RerunRequestDto(
    IReadOnlyList<OrderRefDto> Orders
);
