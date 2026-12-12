namespace OpsPortal.Api.Models;

/// <summary>One page of a list; paging belongs to the list, not the reply (API contract, general rules).</summary>
public sealed record PageDto<T>(
    IReadOnlyList<T> Items,

    int Page,

    int PageSize,

    int TotalCount,

    int TotalPages
);
