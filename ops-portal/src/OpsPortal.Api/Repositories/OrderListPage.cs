namespace OpsPortal.Api.Repositories;

/// <summary>One page of orders, and how many match the filter in all.</summary>
public sealed record OrderListPage(
    IReadOnlyList<OrderListRow> Rows,

    int TotalCount
);
