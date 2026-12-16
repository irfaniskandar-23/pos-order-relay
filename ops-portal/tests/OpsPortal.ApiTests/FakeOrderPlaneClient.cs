using AdminApi;
using OpsPortal.Api.Clients;

namespace OpsPortal.ApiTests;

/// <summary>Queues every order it's asked about, unless it plays an order plane that doesn't answer.</summary>
internal sealed class FakeOrderPlaneClient : IOrderPlaneClient
{
    public bool Fails { get; init; }

    public HashSet<string> Skip { get; init; } = [];

    public List<RerunRequestDto> Requests { get; } = [];

    public Task<RerunResponseDto> RerunAsync(RerunRequestDto request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Fails)
        {
            throw new OrderPlaneCallFailedException("The order plane didn't answer.");
        }

        var results = request.Orders
            .Select(ResultFor)
            .ToList();

        return Task.FromResult(new RerunResponseDto(results));
    }

    private RerunResultDto ResultFor(OrderRefDto order)
    {
        if (Skip.Contains(order.PlatformOrderId))
        {
            return new RerunResultDto(order.Platform, order.PlatformOrderId, RerunOutcomes.Skipped, null, "The order is COMPLETED, not FAILED or REJECTED.");
        }

        return new RerunResultDto(order.Platform, order.PlatformOrderId, RerunOutcomes.Queued, 1, null);
    }
}
