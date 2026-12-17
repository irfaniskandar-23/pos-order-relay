namespace OpsPortal.Api.Models;

/// <summary>The exact orders a bulk re-run will send, fixed before the admin confirms (PRD RUN-2).</summary>
public sealed record RerunSelectionDto(
    int Count,

    string Status,

    OrderReasonDto Cause,

    IReadOnlyList<OrderKeyDto> Orders
);
