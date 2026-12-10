using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// Tells the support team the daily check found something (ADR-0003 §10).
/// </summary>
public interface IAlerts
{
    Task RaiseDailyCheckAsync(DailyCheckFindings findings, CancellationToken cancellationToken);
}
