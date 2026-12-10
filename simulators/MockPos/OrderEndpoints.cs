using Microsoft.Extensions.Options;
using PosApi;

namespace MockPos;

/// <summary>
/// The POS API: create, look up and update an order (M1.9 design). <c>Idempotency-Key</c> is ignored.
/// </summary>
public static class OrderEndpoints
{
    /// <summary>
    /// An item code the menu doesn't know, so the demo can show a rejected order (M2 design).
    /// </summary>
    private const string UnknownItem = "ZZBAD1";

    public static WebApplication MapOrders(this WebApplication app)
    {
        app.MapPost("/orders", CreateAsync);
        app.MapGet("/orders/{externalOrderId}", Find);
        app.MapPut("/orders/{posOrderId:int}", UpdateAsync);
        return app;
    }

    /// <summary>
    /// A known order is always a 409. The dice roll before saving, so a failed create never holds the order.
    /// </summary>
    private static async Task<IResult> CreateAsync(
        PosOrderRequestDto order,
        HttpContext context,
        OrderBook book,
        OutcomePicker picker,
        IOptions<MockPosOptions> options)
    {
        IResult? refusal = Validate(order);
        if (refusal is not null)
        {
            return refusal;
        }

        int customerId = ApiKeyCheck.CustomerOf(context);
        PosOrderDto? known = book.Find(customerId, order.ExternalOrderId);
        if (known is not null)
        {
            return TypedResults.Conflict(new PosOrderCreatedDto(known.PosOrderId));
        }

        Outcome outcome = picker.Pick(order);
        if (outcome == Outcome.Error)
        {
            return Failed();
        }

        bool created = book.TryCreate(customerId, order, out int posOrderId);
        PosOrderCreatedDto number = new(posOrderId);
        if (!created)
        {
            return TypedResults.Conflict(number);
        }

        if (outcome == Outcome.Timeout)
        {
            await Task.Delay(options.Value.TimeoutDelay, context.RequestAborted);
        }

        return TypedResults.Created($"/orders/{order.ExternalOrderId}", number);
    }

    private static IResult Find(string externalOrderId, HttpContext context, OrderBook book)
    {
        int customerId = ApiKeyCheck.CustomerOf(context);
        PosOrderDto? order = book.Find(customerId, externalOrderId);
        if (order is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(order);
    }

    private static async Task<IResult> UpdateAsync(
        int posOrderId,
        PosOrderRequestDto order,
        HttpContext context,
        OrderBook book,
        OutcomePicker picker,
        IOptions<MockPosOptions> options)
    {
        IResult? refusal = Validate(order);
        if (refusal is not null)
        {
            return refusal;
        }

        Outcome outcome = picker.Pick(order);
        if (outcome == Outcome.Error)
        {
            return Failed();
        }

        int customerId = ApiKeyCheck.CustomerOf(context);
        book.Save(customerId, posOrderId, order);
        if (outcome == Outcome.Timeout)
        {
            await Task.Delay(options.Value.TimeoutDelay, context.RequestAborted);
        }

        return TypedResults.Ok(new PosOrderCreatedDto(posOrderId));
    }

    private static IResult? Validate(PosOrderRequestDto order)
    {
        if (string.IsNullOrWhiteSpace(order.ExternalOrderId))
        {
            return TypedResults.BadRequest(new PosErrorDto("The order has no external order ID."));
        }

        if (order.Lines is null || order.Lines.Count == 0)
        {
            return TypedResults.BadRequest(new PosErrorDto("The order has no lines."));
        }

        if (order.Lines.Any(line => line is null))
        {
            return TypedResults.BadRequest(new PosErrorDto("The order has an empty line."));
        }

        if (order.Lines.Any(line => line.ItemCode == UnknownItem))
        {
            return TypedResults.UnprocessableEntity(new PosErrorDto($"Item {UnknownItem} isn't on the menu."));
        }

        return null;
    }

    private static IResult Failed()
    {
        PosErrorDto error = new("The POS couldn't save the order. Try again later.");
        return TypedResults.Json(error, statusCode: StatusCodes.Status500InternalServerError);
    }
}