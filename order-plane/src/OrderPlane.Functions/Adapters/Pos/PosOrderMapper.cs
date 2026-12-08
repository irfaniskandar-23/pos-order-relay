using OrderPlane.Functions.Core.Processing;
using PosApi;

namespace OrderPlane.Functions.Adapters.Pos;

/// <summary>
/// The POS API's request for a standard order; the POS store comes from the processor's lookup (M1.10 design).
/// </summary>
public static class PosOrderMapper
{
    public static PosOrderRequestDto ToRequest(StandardOrder order, string posStoreId)
    {
        var lines = order.Lines
            .Select(ToLine)
            .ToList();

        return new PosOrderRequestDto(order.ExternalOrderId, posStoreId, lines);
    }

    private static PosOrderLineDto ToLine(StandardOrderLine line)
    {
        return new PosOrderLineDto(line.ItemCode, line.Quantity, line.UnitPrice, line.Note);
    }
}
