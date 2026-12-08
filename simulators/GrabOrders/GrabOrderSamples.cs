namespace GrabOrders;

/// <summary>
/// Grab-shaped Submit Order bodies for tests and the simulator, with the fields of GrabFood API v1.1.3.
/// <see href="https://developer.grab.com/docs/grabfood/api/v1-1-3"/>
/// </summary>
public static class GrabOrderSamples
{
    public const string StoreId = "1-CYNGRUNGSBCCC";

    public const string ShortOrderNumber = "GF-123";

    /// <summary>
    /// Teh Tarik's code: the merchant's own code, which Grab sends as the item's id.
    /// </summary>
    public const string TeaCode = "BV001";

    private const int TeaPrice = 450;
    private const int DeliveryFee = 500;

    /// <summary>
    /// A new order: one milk tea, with a note in Chinese so tests see non-ASCII text survive.
    /// </summary>
    public static string NewOrder(string orderId)
    {
        return Order(orderId, isEdit: false, teaQuantity: 1);
    }

    /// <summary>
    /// Grab sends an edit as the complete latest order, with the same order ID (GrabFood API, edit orders).
    /// </summary>
    public static string Edit(string orderId, int teaQuantity)
    {
        return Order(orderId, isEdit: true, teaQuantity);
    }

    private static string Order(string orderId, bool isEdit, int teaQuantity)
    {
        int subtotal = TeaPrice * teaQuantity;
        int total = subtotal + DeliveryFee;
        string editFlag = isEdit.ToString().ToLowerInvariant();

        return $$"""
            {
              "orderID": "{{orderId}}",
              "shortOrderNumber": "{{ShortOrderNumber}}",
              "merchantID": "{{StoreId}}",
              "partnerMerchantID": "store-kl-01",
              "paymentType": "CASHLESS",
              "cutlery": false,
              "orderTime": "2026-12-01T05:05:00Z",
              "submitTime": null,
              "completeTime": null,
              "scheduledTime": "",
              "orderState": "",
              "currency": { "code": "MYR", "symbol": "RM", "exponent": 2 },
              "featureFlags": {
                "orderAcceptedType": "AUTO",
                "orderType": "DeliveredByGrab",
                "isMexEditOrder": {{editFlag}}
              },
              "items": [
                {
                  "id": "{{TeaCode}}",
                  "grabItemID": "MYITE2026120100001",
                  "quantity": {{teaQuantity}},
                  "price": {{TeaPrice}},
                  "tax": 0,
                  "specifications": "少糖, less sugar",
                  "modifiers": []
                }
              ],
              "campaigns": null,
              "promos": null,
              "price": {
                "subtotal": {{subtotal}},
                "tax": 0,
                "merchantChargeFee": 0,
                "serviceChargeFee": 0,
                "grabFundPromo": 0,
                "merchantFundPromo": 0,
                "basketPromo": 0,
                "deliveryFee": {{DeliveryFee}},
                "smallOrderFee": 0,
                "eaterPayment": {{total}},
                "total": {{total}},
                "merchantEarning": {{subtotal}}
              },
              "dineIn": null,
              "receiver": {
                "name": "Aisyah",
                "phones": "60123456789",
                "address": { "unitNumber": "12-3", "address": "Jalan Ampang, Kuala Lumpur", "postcode": "50450" }
              },
              "orderReadyEstimation": null,
              "membershipID": ""
            }
            """;
    }
}
