using System.Globalization;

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
    private const string TeaNote = "少糖, less sugar";
    private const int DeliveryFee = 500;

    private const string SampleReceiver = "Aisyah";

    private const string SampleReceiverPhone = "60123456789";

    private static readonly DateTimeOffset _sampleOrderTime = new(2026, 12, 1, 5, 5, 0, TimeSpan.Zero);

    /// <summary>
    /// Milk tea, with a note in Chinese so tests see non-ASCII text survive.
    /// </summary>
    public static SampleItem Tea(int quantity)
    {
        return new SampleItem(TeaCode, quantity, TeaPrice, TeaNote, false);
    }

    /// <summary>
    /// A new order: one milk tea.
    /// </summary>
    public static string NewOrder(string orderId)
    {
        return Order(orderId, StoreId, false, [Tea(1)]);
    }

    /// <summary>
    /// A new order for a given store, so each test can use its own store.
    /// </summary>
    public static string NewOrder(string orderId, string storeId, params IReadOnlyList<SampleItem> items)
    {
        return Order(orderId, storeId, false, items);
    }

    /// <summary>
    /// Grab sends an edit as the complete latest order, with the same order ID (GrabFood API, edit orders).
    /// </summary>
    public static string Edit(string orderId, int teaQuantity)
    {
        return Order(orderId, StoreId, true, [Tea(teaQuantity)]);
    }

    /// <summary>
    /// An edit for a given store, so each test can use its own store.
    /// </summary>
    public static string Edit(string orderId, string storeId, params IReadOnlyList<SampleItem> items)
    {
        return Order(orderId, storeId, true, items);
    }

    private static string Order(string orderId, string storeId, bool isEdit, IReadOnlyList<SampleItem> items)
    {
        GrabOrderDetails details = new(orderId, storeId, ShortOrderNumber, _sampleOrderTime, SampleReceiver, SampleReceiverPhone, isEdit, items);
        return Order(details);
    }

    /// <summary>
    /// An order with its own customer, time and short number, for the demo day and the simulator.
    /// </summary>
    public static string Order(GrabOrderDetails details)
    {
        IReadOnlyList<SampleItem> items = details.Items;
        int subtotal = items.Sum(LineTotal);
        int total = subtotal + DeliveryFee;
        string editFlag = details.IsEdit.ToString().ToLowerInvariant();
        string orderTime = details.OrderTime.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        IEnumerable<string> itemTexts = items.Select(ItemText);
        string itemsText = string.Join(",", itemTexts);

        return $$"""
            {
              "orderID": "{{details.OrderId}}",
              "shortOrderNumber": "{{details.ShortOrderNumber}}",
              "merchantID": "{{details.StoreId}}",
              "partnerMerchantID": "store-kl-01",
              "paymentType": "CASHLESS",
              "cutlery": false,
              "orderTime": "{{orderTime}}",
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
              "items": [{{itemsText}}],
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
                "name": "{{details.ReceiverName}}",
                "phones": "{{details.ReceiverPhone}}",
                "address": { "unitNumber": "12-3", "address": "Jalan Ampang, Kuala Lumpur", "postcode": "50450" }
              },
              "orderReadyEstimation": null,
              "membershipID": ""
            }
            """;
    }

    private static int LineTotal(SampleItem item)
    {
        return item.Price * item.Quantity;
    }

    /// <summary>
    /// One add-on is enough for the processor to refuse the order (M1.10 design).
    /// </summary>
    private static string ItemText(SampleItem item)
    {
        string modifiers = "[]";
        if (item.HasAddOn)
        {
            modifiers = """[{ "id": "AD001", "price": 150, "quantity": 1 }]""";
        }

        return $$"""
            {
              "id": "{{item.Code}}",
              "grabItemID": "MYITE2026120100001",
              "quantity": {{item.Quantity}},
              "price": {{item.Price}},
              "tax": 0,
              "specifications": "{{item.Note}}",
              "modifiers": {{modifiers}}
            }
            """;
    }
}
