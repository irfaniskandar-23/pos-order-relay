using AdminApi;

namespace OpsPortal.Api.Clients;

/// <summary>The order plane's admin door: the portal never changes an order itself (ADR-0014 §4).</summary>
public interface IOrderPlaneClient
{
    /// <summary>Throws <see cref="OrderPlaneCallFailedException"/> when no usable answer comes back.</summary>
    Task<RerunResponseDto> RerunAsync(RerunRequestDto request, CancellationToken cancellationToken);
}
