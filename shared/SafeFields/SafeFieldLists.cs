using System.Collections.Frozen;
using Platforms;

namespace SafeFields;

/// <summary>
/// Each platform's payload fields that are safe to show; every other field is masked (ADR-0014 §5).
/// A path joins keys with dots, and <c>[]</c> stands for every element of an array.
/// </summary>
public static class SafeFieldLists
{
    /// <summary>
    /// IDs, items, quantities, prices and times. Never the receiver, notes or membership.
    /// <see href="https://developer.grab.com/docs/grabfood/api/v1-1-3"/>
    /// </summary>
    private static readonly FrozenSet<string> _grab = new[]
    {
        "orderID",
        "shortOrderNumber",
        "merchantID",
        "partnerMerchantID",
        "paymentType",
        "cutlery",
        "orderTime",
        "submitTime",
        "completeTime",
        "scheduledTime",
        "orderState",
        "currency.code",
        "currency.symbol",
        "currency.exponent",
        "featureFlags.orderAcceptedType",
        "featureFlags.orderType",
        "featureFlags.isMexEditOrder",
        "items[].id",
        "items[].grabItemID",
        "items[].quantity",
        "items[].price",
        "items[].tax",
        "items[].modifiers[].id",
        "items[].modifiers[].price",
        "items[].modifiers[].quantity",
        "price.subtotal",
        "price.tax",
        "price.merchantChargeFee",
        "price.serviceChargeFee",
        "price.grabFundPromo",
        "price.merchantFundPromo",
        "price.basketPromo",
        "price.deliveryFee",
        "price.smallOrderFee",
        "price.eaterPayment",
        "price.total",
        "price.merchantEarning",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A platform with no list gets an empty one, so everything it sends stays masked.</summary>
    public static IReadOnlySet<string> For(Platform platform)
    {
        if (platform == Platform.Grab)
        {
            return _grab;
        }

        return FrozenSet<string>.Empty;
    }
}
