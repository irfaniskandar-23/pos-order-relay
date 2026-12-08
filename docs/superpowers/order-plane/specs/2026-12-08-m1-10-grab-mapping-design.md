# M1.10: mapping a Grab order to a POS order

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). **Approach chosen by the owner:** 2026-12-08, two steps, notes yes, add-ons no.

## Why

The processor (M1.11) must turn a stored Grab order into the mock POS's request ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), step 4). The project shows the order plane's handling, so the mapping only has to be **correct and honest**: an order it can't map exactly is refused with a reason, never sent with a guess. A refused order becomes `REJECTED` (that's M1.11's job).

## Goals

- The Grab adapter maps a raw Grab payload to a `StandardOrder`, or says why it can't ([ADR-0007](../../../adr/order-plane/0007-platform-adapters.md)).
- A POS mapper turns a `StandardOrder` and a POS store ID into `PosOrderRequestDto`.
- Item codes look like a real POS's: uppercase letters and digits.

## Not in M1.10

| Topic | Where it goes |
|---|---|
| Looking up the POS store in `PlatformStores`, calling the POS, `REJECTED` | M1.11 |
| Add-ons (Grab's `modifiers`) | Refused for now; added when a demo needs them |
| An unknown item code getting 422 | M2, with the mock POS's menu check |

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **Two steps:** Grab → `StandardOrder` in the Grab adapter, then `StandardOrder` → `PosOrderRequestDto` in a POS mapper | ADR-0007's shape; a second platform reuses the POS step | **Yes** |
| One step: Grab → `PosOrderRequestDto` | Less code, but the core would hold the POS API's records ([order-plane rule 5](../../../../order-plane/CLAUDE.md)), and every platform would repeat the POS mapping | No |
| Reading the payload with `JsonDocument`, as the webhook does | Suits four fields that must survive anything; typed records read ten fields more plainly | No (typed records) |

## Design

### What a Grab item becomes

| Grab item field | Standard line | POS line |
|---|---|---|
| `id` (the merchant's own code, set when the menu is synced) | `ItemCode` | `ItemCode` |
| `quantity` | `Quantity` | `Quantity` |
| `price` (sen) | `UnitPrice` | `UnitPrice` |
| `specifications` (the customer's note) | `Note`; empty becomes none | `Note` (new, optional) |
| `modifiers` | must be empty | — |
| `grabItemID`, `tax`, the rest | not used | — |

- The order's `orderID` becomes the external order ID. The POS store ID comes from the processor, not the payload ([ADR-0022 §2](../../../adr/order-plane/0022-order-plane-security.md#2-which-store-is-this-for-authorization-in-the-processor)).
- **`price` is taken as the price of one item.** Grab's docs don't say whether it's per unit or per line; their sample has a quantity of 1. Our simulator sends it per unit. If Grab's real behaviour differs, only the adapter changes.

### When it refuses

The adapter returns a reason instead of an order when:
- the payload isn't a JSON object, or has no `orderID`;
- `currency` isn't MYR with exponent 2 (the POS's prices are sen);
- there are no items;
- an item has no `id`, a quantity under 1, or a negative price;
- an item has add-ons: "Add-ons aren't supported yet."

The reason names the item by its code, so the ops page can show it. Item codes aren't checked against a format: refusing an unknown code is the POS's job.

### Item codes

Uppercase letters and digits, such as `BV001` (Teh Tarik), `BV002` (Kopi O), `FD001` (Nasi Lemak). The mock POS's forced outcomes become `ZZERR1` (error) and `ZZTMO1` (timeout): the `ZZ` keeps them apart from menu codes. The tests, `GrabOrderSamples` and the [data model](../../../architecture/data-model.md)'s example change to match.

### Where the code goes

- `Core/Processing/`: `StandardOrder`, `StandardOrderLine`, and `OrderMapping` (an order or a reason, like `EnvelopeReading`).
- `IPlatformAdapter` gains `OrderMapping ToStandardOrder(string rawPayload)`; `GrabAdapter` implements it with private records for the Grab payload.
- `Adapters/Pos/PosOrderMapper`: `ToRequest(StandardOrder order, string posStoreId)`. `OrderPlane.Functions` references `shared/PosApi` ([ADR-0024](../../../adr/general/0024-monorepo-layout.md)).
- `PosOrderLineDto` gains `string? Note`; the mock POS stores it as sent.

## Tests

Unit tests, no containers:
- The sample order maps to one line `BV001` × 1 at 450 with its Chinese-and-English note intact; an edit maps its new quantity.
- Each refusal above gives a reason, and an item with add-ons names that item.
- The POS mapper copies every field and adds the store ID.

The existing `MockPosTests` switch to the new codes and must stay green.

## Doc changes

- [ADR-0007](../../../adr/order-plane/0007-platform-adapters.md): the interface sketch returns an `OrderMapping`; action item 1 is ticked.
- [data-model.md](../../../architecture/data-model.md): the `ErrorDetail` example uses `FD001`.

## Left to the builder

The reasons' exact wording; the private Grab records' names; how the tests build an order with add-ons.
