using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Core.Ports;
using Xunit;

namespace OrderPlane.UnitTests.Admin;

/// <summary>
/// The warm-up is ready exactly when the relay database answers (ADR-0008).
/// </summary>
public sealed class ReadyServiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ready_follows_whether_the_database_answers(bool answering)
    {
        FakeReadyRepository repository = new(answering);
        ReadyService service = new(repository);

        bool ready = await service.IsReadyAsync(CancellationToken.None);

        Assert.Equal(answering, ready);
        Assert.Equal(1, repository.Calls);
    }
}

internal sealed class FakeReadyRepository(bool answering) : IReadyRepository
{
    public int Calls { get; private set; }

    public Task<bool> IsDatabaseAnsweringAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(answering);
    }
}
