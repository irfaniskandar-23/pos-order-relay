using OrderPlane.Functions.Adapters.Pos;
using OrderPlane.Functions.Core.Processing;
using PosApi;
using Xunit;

namespace OrderPlane.UnitTests.Pos;

/// <summary>
/// A standard order becomes the POS's request, with the store the processor looked up (M1.10 design).
/// </summary>
public sealed class PosOrderMapperTests
{
    private const string PosStoreId = "store-kl-01";

    private static readonly StandardOrder _order = new(
        "123-CYNKLPCVRN5",
        [
            new StandardOrderLine("BV001", 2, 450, "less sugar"),
            new StandardOrderLine("FD001", 1, 850, null),
        ]);

    [Fact]
    public void Every_line_is_copied_with_its_note()
    {
        PosOrderRequestDto request = PosOrderMapper.ToRequest(_order, PosStoreId);

        PosOrderLineDto[] expected =
        [
            new("BV001", 2, 450, "less sugar"),
            new("FD001", 1, 850, null),
        ];
        Assert.Equal(expected, request.Lines);
    }

    [Fact]
    public void The_store_and_order_ids_are_set()
    {
        PosOrderRequestDto request = PosOrderMapper.ToRequest(_order, PosStoreId);

        Assert.Equal(PosStoreId, request.StoreId);
        Assert.Equal(_order.ExternalOrderId, request.ExternalOrderId);
    }
}
