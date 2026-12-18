using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Core.Admin;

/// <summary>
/// The warm-up before a demo: ready once the relay database answers (ADR-0008, ADR-0022 §4).
/// </summary>
public sealed class ReadyService(IReadyRepository repository)
{
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        return await repository.IsDatabaseAnsweringAsync(cancellationToken);
    }
}
