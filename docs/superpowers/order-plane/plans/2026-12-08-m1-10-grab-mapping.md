# M1.10 Grab Mapping Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A stored Grab payload maps to a `StandardOrder` or a reason, and a `StandardOrder` maps to the mock POS's request.

**Architecture:** The Grab adapter deserializes the payload into private Grab records and builds a `StandardOrder` in the core's words, or returns a reason (like `EnvelopeReading`). A POS mapper in `Adapters/Pos` adds the POS store ID and builds `PosOrderRequestDto`. Item codes become `BV001`-style everywhere.

**Tech Stack:** .NET, System.Text.Json, xUnit v3 unit tests.

**Spec:** [M1.10 design](../specs/2026-12-08-m1-10-grab-mapping-design.md)

## Global Constraints

1. Grab item → line: `id` → `ItemCode`, `quantity` → `Quantity`, `price` (sen, one item) → `UnitPrice`, `specifications` → `Note` (empty or whitespace → `null`). `grabItemID`, `tax` and the rest are not used.
2. `orderID` → the external order ID. The POS store ID comes from the caller, never the payload.
3. Refused with a reason: not a JSON object or no `orderID`; `currency` not MYR with exponent 2; no items; an item with no `id`, a quantity under 1, or a negative price; an item with add-ons ("Add-ons aren't supported yet."). A reason about an item names its code.
4. Item codes aren't checked against a format.
5. Item codes: `BV001` Teh Tarik, `BV002` Kopi O, `FD001` Nasi Lemak. Forced mock POS outcomes: `ZZERR1` (error), `ZZTMO1` (timeout).
6. Code style: `.claude/rules/` (block bodies, no ternary, one step per line, `Dto` only for wire records, `///` under 20 words linking the ADR); [order-plane rules](../../../../order-plane/CLAUDE.md) (the core never sees `PosApi` or JSON types).

## Review Focus

1. `modifiers` missing or `null`: treated as no add-ons, so the order maps.
2. `specifications` of only spaces: no note.
3. A price of 0 (a free item): mapped, not refused.
4. The same item code on two lines (different add-ons upstream): two lines kept, never merged.
5. A field of the wrong JSON type (`"quantity": "2"`, `"items": {}`): refused with a reason, never an exception.

---

### Task 1: Grab → `StandardOrder`

**Files:**
- Create: `order-plane/src/OrderPlane.Functions/Core/Processing/StandardOrder.cs`, `StandardOrderLine.cs`, `OrderMapping.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Core/Ports/IPlatformAdapter.cs`, `Adapters/Platforms/Grab/GrabAdapter.cs`
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Platforms/Grab/GrabOrderDto.cs` (private-to-the-adapter wire records: `internal`)
- Modify: `simulators/GrabOrders/GrabOrderSamples.cs` (`"id": "BV001"`, public `const string TeaCode = "BV001"`)
- Modify: `docs/adr/order-plane/0007-platform-adapters.md` (sketch returns `OrderMapping`; action item 1 ticked; date line)
- Test: `order-plane/tests/OrderPlane.UnitTests/Platforms/GrabMappingTests.cs`

**Interfaces (produces):**
- `sealed record StandardOrder(string ExternalOrderId, IReadOnlyList<StandardOrderLine> Lines)`
- `sealed record StandardOrderLine(string ItemCode, int Quantity, int UnitPrice, string? Note)`
- `sealed record OrderMapping(StandardOrder? Order, string? Problem)` with `static Mapped(StandardOrder)` and `static Refused(string problem)`
- `IPlatformAdapter.ToStandardOrder(string rawPayload) → OrderMapping`

- [ ] **Step 1: Write the failing tests** in `GrabMappingTests`. Variants of the sample are made by parsing `GrabOrderSamples.NewOrder(id)` into a `JsonNode`, changing it, and serializing it back.
  - `The_sample_order_maps_to_one_line_with_its_note`: one line `BV001`, 1, 450, note `"少糖, less sugar"`; `ExternalOrderId` is the order ID.
  - `An_edit_maps_its_new_quantity`: `GrabOrderSamples.Edit(id, 3)` gives quantity 3.
  - `Refused` theory, each with a non-empty `Problem` and a `null` `Order`: not JSON; `[]`; no `orderID`; currency `SGD`; exponent 0; `items` empty; `items` an object; an item without `id`; quantity 0; `"quantity": "2"`; price -1.
  - `An_item_with_add_ons_is_refused_by_its_code`: one modifier added; `Problem` contains `"BV001"` and `"Add-ons"`.
  - `Missing_or_null_modifiers_are_no_add_ons` (theory: removed; `null`): maps.
  - `A_blank_note_is_no_note` (theory: `""`; `"   "`; removed): `Note` is `null`.
  - `A_free_item_is_mapped`: price 0 maps with `UnitPrice` 0.
  - `The_same_code_twice_stays_two_lines`: the item duplicated with quantity 2 gives two lines, in order.
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.UnitTests --filter-class "*GrabMappingTests"` with output to a file. Expected: FAIL (build error: no `ToStandardOrder`).
- [ ] **Step 3: Implement.** `GrabAdapter.ToStandardOrder` deserializes into `GrabOrderDto` (`OrderId`, `Currency { Code, Exponent }`, `Items[] { Id, Quantity, Price, Specifications, Modifiers }`, with `JsonPropertyName` for Grab's camelCase); a `JsonException` gives a refusal. Checks run in the order of Global Constraint 3, the first failure wins. Grab's other fields are ignored.
- [ ] **Step 4: Run** the same tests, then the whole unit test project. Expected: PASS (`GrabAdapterTests` still green with `BV001`).
- [ ] **Step 5: Edit ADR-0007** as listed, run `python .github/scripts/check_links.py .`, and commit `feat(order-plane): map a Grab order to a standard order (M1.10)`.

### Task 2: `StandardOrder` → POS request, and the new codes

**Files:**
- Modify: `shared/PosApi/PosOrderLineDto.cs` (adds `string? Note` last)
- Create: `order-plane/src/OrderPlane.Functions/Adapters/Pos/PosOrderMapper.cs`
- Modify: `simulators/MockPos/OutcomePicker.cs` (`ZZERR1`, `ZZTMO1`)
- Modify: `aspire/ScenarioTests/MockPosTests.cs` (`TeaCode = "BV001"`, forced codes, lines built with a note `null`)
- Modify: `docs/architecture/data-model.md` (the `ErrorDetail` example: `menu item FD001 not found`)
- Test: `order-plane/tests/OrderPlane.UnitTests/Pos/PosOrderMapperTests.cs`

**Interfaces:**
- Consumes: `StandardOrder`, `StandardOrderLine` (Task 1)
- Produces: `static class PosOrderMapper { static PosOrderRequestDto ToRequest(StandardOrder order, string posStoreId) }`; `PosOrderLineDto(string ItemCode, int Quantity, int UnitPrice, string? Note)`

- [ ] **Step 1: Write the failing tests** in `PosOrderMapperTests`:
  - `Every_line_is_copied_with_its_note`: two lines (`BV001` ×2 at 450 with a note, `FD001` ×1 at 850 without) give the same two `PosOrderLineDto`, in order.
  - `The_store_and_order_ids_are_set`: `StoreId` is the given POS store ID, `ExternalOrderId` the order's.
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.UnitTests --filter-class "*PosOrderMapperTests"`. Expected: FAIL (build error).
- [ ] **Step 3: Implement** `PosOrderMapper.ToRequest`, add `Note` to `PosOrderLineDto`, switch the forced codes and the scenario tests' codes, and fix the data model example.
- [ ] **Step 4: Run** the unit tests, then `dotnet build PosOrderRelay.slnx`. Expected: PASS, 0 warnings. The scenario suite runs in CI (as in M1.9).
- [ ] **Step 5: Commit** `feat(pos): map a standard order to the POS request, BV001-style codes (M1.10)`.
