using System.Net;
using System.Net.Http.Json;
using PosApi;

namespace GrabSimulator;

/// <summary>
/// Looks orders up at the mock POS and flips its outage switch, as the presenter would (M2 design).
/// </summary>
public sealed class MockPosClient(HttpClient http, SimulatorSettings settings)
{
    private const string OrdersPath = "orders/";

    private const string OutagePath = "switches/pos-outage";

    private const string SwitchKeyHeader = "X-Switch-Key";

    /// <summary>
    /// The order the POS holds for a Grab order ID, or null when it holds none.
    /// </summary>
    public async Task<PosOrderDto?> FindAsync(string orderId, CancellationToken cancellationToken)
    {
        string path = OrdersPath + Uri.EscapeDataString(orderId);
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add(PosHeaders.ApiKey, settings.PosKey);
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            throw new SimulatorException("The mock POS is down for this customer: run 'pos-outage off' before the tally.");
        }

        if (!response.IsSuccessStatusCode)
        {
            int status = (int)response.StatusCode;
            throw new SimulatorException($"The mock POS answered {status} to a look-up. Check the POS key.");
        }

        PosOrderDto? order = await response.Content.ReadFromJsonAsync<PosOrderDto>(cancellationToken);
        return order;
    }

    public async Task SetOutageAsync(bool on, CancellationToken cancellationToken)
    {
        SwitchRequestDto body = new(on, settings.PosCustomerId);
        using HttpRequestMessage request = new(HttpMethod.Put, OutagePath);
        request.Headers.Add(SwitchKeyHeader, settings.SwitchKey);
        request.Content = JsonContent.Create(body);
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new SimulatorException("The mock POS has no switches: it was started without a switch key.");
        }

        if (!response.IsSuccessStatusCode)
        {
            int status = (int)response.StatusCode;
            throw new SimulatorException($"The mock POS refused the outage switch ({status}). Check the switch key.");
        }
    }
}
