namespace OpsPortal.Api.Repositories;

/// <summary>An order matches when its status is in <c>AnyOf</c>, it is Stuck and <c>Stuck</c> is set, or it isn't Stuck and its status is in <c>NotStuckOf</c>.</summary>
public sealed record StatusFilter(
    IReadOnlyList<string> AnyOf,

    IReadOnlyList<string> NotStuckOf,

    bool Stuck
);
