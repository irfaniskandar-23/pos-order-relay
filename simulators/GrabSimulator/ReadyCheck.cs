using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using AdminApi;

namespace GrabSimulator;

/// <summary>
/// The warm-up before a demo: asks <c>/health/ready</c> until the free-tier database answers (ADR-0008).
/// </summary>
public sealed class ReadyCheck(HttpClient http, SimulatorSettings settings, TextWriter output)
{
    private const string Bearer = "Bearer";

    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan _limit = TimeSpan.FromMinutes(2);

    public async Task<bool> WaitAsync(CancellationToken cancellationToken)
    {
        output.WriteLine("Waking the relay database: asking /health/ready every 5 s for up to 2 minutes.");
        var timer = Stopwatch.StartNew();

        while (true)
        {
            bool ready = await AskAsync(cancellationToken);
            int seconds = (int)timer.Elapsed.TotalSeconds;
            if (ready)
            {
                output.WriteLine($"Ready after {seconds} s.");
                return true;
            }

            if (timer.Elapsed >= _limit)
            {
                output.WriteLine("Not ready after 2 minutes: check the order plane's logs.");
                return false;
            }

            output.WriteLine($"  Not yet ({seconds} s).");
            await Task.Delay(_interval, cancellationToken);
        }
    }

    /// <summary>
    /// A slow or failed answer counts as not ready yet: a waking app can take its time.
    /// </summary>
    private async Task<bool> AskAsync(CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, AdminRoutes.Ready);
        request.Headers.Authorization = new AuthenticationHeaderValue(Bearer, settings.AdminToken);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                int status = (int)response.StatusCode;
                throw new SimulatorException($"The admin door refused the token ({status}). On Azure, check your az login has Orders.Admin.");
            }

            return response.StatusCode == HttpStatusCode.OK;
        }
    }
}
