namespace OpsPortal.Api.Models;

/// <summary>Who is signed in, for React's admin-only parts and finding the owner's ID (ADR-0023 §2).</summary>
public sealed record MeDto(
    string UserId,

    string Role
);
