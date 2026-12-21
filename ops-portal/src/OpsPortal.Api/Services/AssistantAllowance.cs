namespace OpsPortal.Api.Services;

public sealed class AssistantAllowance(TimeProvider time)
{
    private static readonly TimeZoneInfo _pacific = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _used = new(StringComparer.Ordinal);
    private DateOnly _day;

    public int Remaining(string userId, int limit)
    {
        lock (_gate)
        {
            ResetIfNewDay();
            return Math.Max(0, limit - _used.GetValueOrDefault(userId));
        }
    }

    public bool TrySpend(string userId, int limit)
    {
        lock (_gate)
        {
            ResetIfNewDay();
            int used = _used.GetValueOrDefault(userId);
            if (used >= limit)
            {
                return false;
            }

            _used[userId] = used + 1;
            return true;
        }
    }

    private void ResetIfNewDay()
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset local = TimeZoneInfo.ConvertTime(now, _pacific);
        var day = DateOnly.FromDateTime(local.Date);
        if (_day == day)
        {
            return;
        }

        _used.Clear();
        _day = day;
    }
}
