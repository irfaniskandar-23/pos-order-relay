using System.Diagnostics;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Puts an order's key on the span working on it, so a support question about one order leads to its trace (architecture §8).
/// </summary>
public static class OrderKeyTag
{
    public const string Name = "order.key";

    /// <summary>The key joins the platform and its order ID, for example <c>grab:123-CYNKLPCVRN5</c> (data model).</summary>
    public static void AddToCurrentSpan(string platform, string platformOrderId)
    {
        Activity? span = Activity.Current;
        if (span is null)
        {
            return;
        }

        span.SetTag(Name, $"{platform}:{platformOrderId}");
    }
}
