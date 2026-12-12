namespace OpsPortal.Api.Repositories;

/// <summary>The orders the table shows: the scope, narrowed by status and cause, or one order by its ID.</summary>
public sealed record OrderListFilter(
    OrderScope Scope,

    StatusFilter? Status,

    IReadOnlyList<string> Causes,

    string? OrderId,

    int? PosOrderId,

    int Page,

    int PageSize
);
