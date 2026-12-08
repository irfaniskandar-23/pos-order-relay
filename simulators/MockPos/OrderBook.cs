using System.Collections.Concurrent;
using PosApi;

namespace MockPos;

/// <summary>
/// The mock POS's orders, in memory: F1's sleep forgets them, which a mock accepts (M1.9 design).
/// </summary>
public sealed class OrderBook
{
    private const int FirstNumber = 100_000;

    private readonly ConcurrentDictionary<(int CustomerId, string ExternalOrderId), PosOrderDto> _orders = new();

    private readonly ConcurrentDictionary<(int CustomerId, int PosOrderId), byte> _usedNumbers = new();

    /// <summary>
    /// Adds the order unless the customer already has it; either way gives the order's POS number.
    /// </summary>
    public bool TryCreate(int customerId, PosOrderRequestDto order, out int posOrderId)
    {
        int number = NewNumber(customerId);
        PosOrderDto stored = new(number, order.ExternalOrderId, order.StoreId, order.Lines);
        PosOrderDto kept = _orders.GetOrAdd((customerId, order.ExternalOrderId), stored);

        posOrderId = kept.PosOrderId;
        return ReferenceEquals(kept, stored);
    }

    public PosOrderDto? Find(int customerId, string externalOrderId)
    {
        _orders.TryGetValue((customerId, externalOrderId), out PosOrderDto? order);
        return order;
    }

    /// <summary>
    /// Saves the order under the number given, even one it forgot, so an edit after a sleep still works.
    /// </summary>
    public void Save(int customerId, int posOrderId, PosOrderRequestDto order)
    {
        _usedNumbers.TryAdd((customerId, posOrderId), 0);
        PosOrderDto stored = new(posOrderId, order.ExternalOrderId, order.StoreId, order.Lines);
        _orders[(customerId, order.ExternalOrderId)] = stored;
    }

    public void Forget(int customerId, string externalOrderId)
    {
        _orders.TryRemove((customerId, externalOrderId), out _);
    }

    /// <summary>
    /// Random, never a counter: a counter would restart after a sleep and repeat numbers the relay keeps.
    /// </summary>
    private int NewNumber(int customerId)
    {
        while (true)
        {
            int number = Random.Shared.Next(FirstNumber, int.MaxValue);
            if (_usedNumbers.TryAdd((customerId, number), 0))
            {
                return number;
            }
        }
    }
}