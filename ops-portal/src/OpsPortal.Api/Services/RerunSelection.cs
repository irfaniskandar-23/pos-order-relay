using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

/// <summary>The selection, or why there can't be one, in words for the admin.</summary>
public sealed record RerunSelection(
    RerunSelectionDto? Selection,

    string? Problem
);
