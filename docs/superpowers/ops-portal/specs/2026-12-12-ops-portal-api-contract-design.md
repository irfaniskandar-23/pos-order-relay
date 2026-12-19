# Ops portal API contract

The JSON between the ops portal's API and its React page: the contract step that [ADR-0027 §6](../../../adr/ops-portal/0027-ops-portal-code-structure.md#6-the-contract-with-the-react-page) leaves open. It covers the five reads the page makes. The [order panel](2026-12-14-order-panel-api-design.md) has its own spec, and re-runs will too.

## General rules

- **No wrapper.** A reply is the DTO itself. Errors stay Problem Details with `traceId` ([ADR-0027 §4](../../../adr/ops-portal/0027-ops-portal-code-structure.md#4-errors-problem-details-never-a-stack-trace)).
- **A list is a `PageDto<T>`**: `items`, `page`, `pageSize`, `totalCount`, `totalPages`. Paging belongs to the list, not to the reply.
- **Times are UTC**, ISO 8601 with `+00:00`, as stored ([data model](../../../architecture/data-model.md)). The browser formats them in the `timeZone` the reply carries, never the laptop's.
- **Codes, not labels.** JSON and URLs carry codes (`FAILED`, `needsAttention`). React owns the words on screen.
- **IDs, not names, in URLs.** Names repeat and change. A reply sends the names back.
- **No links in replies (HATEOAS).** The only client is this page, which knows its own routes. An order is named by `platform` and `platformOrderId`, two fields, never one combined key ([data model](../../../architecture/data-model.md)). Its address is `/api/orders/{platform}/{platformOrderId}`.
- **The TypeScript types** are generated from the API's OpenAPI document, `OpsPortal.Api.json`, when the React app is created ([ADR-0027 §6](../../../adr/ops-portal/0027-ops-portal-code-structure.md#6-the-contract-with-the-react-page)).

## Time zone and the business day

- **One portal-wide setting**, `Portal:TimeZone`, default `Asia/Kuala_Lumpur`, changed only by a deploy ([PRD OPS-2](../../../product/prd.md#72-ops-portal-page)). The page header says "All times are Malaysia time (UTC+8)".
- **The service alone converts a period into UTC edges:** it takes "now" from `TimeProvider`, finds the Malaysian date, takes that date's midnight in Malaysia, then converts to UTC. Never UTC midnight.
- **Edges are half-open:** `CreatedAt >= @from AND CreatedAt < @to`.

## `countedAt`

The moment the numbers were counted. The service reads it once from `TimeProvider` and passes it to every query of the request as `@Now`. React sends it back with a page click, so page 2 is cut from the same moment as page 1. Refresh drops it, which starts a new moment.

## The calls on first load

The page makes five calls. All but `/api/orders` don't depend on the filters. `/api/me` and `/api/reasons` never touch the database; the other three share one database wake.

### `GET /api/me`

Built: `{ "userId", "role", "name" }`. `name` is the readable name App Service sends in `X-MS-CLIENT-PRINCIPAL-NAME`, shown in the account menu only ([screens](2026-12-15-orders-page-screens-design.md#header)). Roles never use it ([ADR-0023 §2](../../../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)). It's `null` when the header is missing, as on a laptop.

### `GET /api/system-status`

```json
{
  "countedAt": "2026-12-12T05:05:00.000+00:00",
  "timeZone": "Asia/Kuala_Lumpur",
  "lastOrderReceivedAt": "2026-12-12T05:02:10.120+00:00",
  "lastOrderProcessedAt": "2026-12-12T05:02:11.480+00:00",
  "storesWithPosDown": 1
}
```

From `ops.SystemStatus`. Either time is `null` when there's no row yet.

### `GET /api/merchants`

Everything the merchant and store pickers need, loaded once. React searches it in the browser.

```json
{
  "merchants": [
    {
      "merchantId": 1042,
      "name": "Iskandar Chicken Wings",
      "stores": [ { "storeId": "b1d5c0de-0000-0000-0000-000000000001", "name": "Demo Store KL" } ]
    }
  ]
}
```

- The picker shows a merchant as `1042 – Iskandar Chicken Wings`.

### `GET /api/reasons`

The reason filter's choices: every code in the error catalog that can explain an order's status, with its title and the Status filter values it can appear under, loaded once.

```json
{
  "reasons": [
    { "code": "POS_ERROR", "title": "The POS returned an error", "statuses": ["retrying", "needsAttention", "FAILED", "stuck"] },
    { "code": "POS_REJECTED", "title": "The POS rejected the order", "statuses": ["needsAttention", "REJECTED"] }
  ]
}
```

- **`statuses` comes from the catalog's `statuses`**, the order statuses each code can explain, turned into the Status filter's values by the same groups as the cards. A code that explains no status, such as `ALREADY_IN_POS` (a synced order keeps no reason), isn't listed.

- **Read from the catalog in `shared/ErrorCatalog`, never the database**, so it costs no wake ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)).
- **Sorted by title**, as the filter lists them. A reason no order has yet still shows; picking it gives the "Filters match nothing" empty state ([screens](2026-12-15-orders-page-screens-design.md#table)).

### `GET /api/orders`

The cards and one page of the table, for the filters in the URL.

| Parameter | Values | Default | SQL on `ops.OrderList` |
|---|---|---|---|
| `period` | `lastHour`, `today`, `yesterday`, `last7Days` | `today` | `CreatedAt` range |
| `date` | A Malaysian date, `2026-12-11`. Replaces `period`. | — | `CreatedAt` range |
| `merchant` | `1042`, or `notSetUp` | All | `PosCustomerId = @m`, or `PosCustomerId IS NULL` |
| `store` | A `storeId`, with a merchant | All | `PosStoreId = @s` |
| `platform` | `grab`. Usable on its own. | All | `Platform = @p` |
| `platformStoreId` | `ABC123`, with `notSetUp` and a `platform` | All | `PlatformStoreId = @id` |
| `status` | Repeatable. A card group or a raw status. Several mean any of them. | All | See below |
| `cause` | Repeatable. A reason code, such as `POS_ERROR`. Several mean any of them. | All | `ReasonCode IN (…)` |
| `orderId` | A short order number, a platform order ID or a POS order number | — | See below |
| `page` | 1 or more | 1 | `OFFSET (page - 1) * pageSize` |
| `pageSize` | 1 to 100 | 10 | `FETCH NEXT pageSize` |
| `countedAt` | Sent back from the last reply | Now | `@Now`, and `CreatedAt <= @Now` |

Status values, each a set of orders:

| Value | Orders |
|---|---|
| `inPos` | `COMPLETED` |
| `needsAttention` | `FAILED`, `REJECTED`, `REQUIRE_SETUP`, or stuck |
| `stuck` | Stuck |
| `retrying` | `RETRY_SCHEDULED`, not stuck |
| `processing` | `RECEIVED`, `QUEUED`, not stuck |
| `RECEIVED`, `QUEUED`, `RETRY_SCHEDULED`, `COMPLETED`, `REJECTED`, `REQUIRE_SETUP`, `FAILED` | That status, stuck or not |

- Only the service holds these rules. A card click replaces the selection with its group, so the table count equals the card.
- **`orderId` keeps the merchant and platform filters,** so a search under one merchant never shows another merchant's order. It ignores status and cause. It matches `PlatformOrderId`, `PosOrderId` when it's a number, or `PlatformShortOrderNumber`. A short number repeats across merchants, stores and days, so it's matched within the store and the period or date only; the two IDs are unique, so they're matched in every store, on every day ([screens](2026-12-15-orders-page-screens-design.md#filters-and-search)).
- **Rows are newest first:** `ORDER BY CreatedAt DESC, OrderId DESC`.
- An unknown ID gives an empty list. A badly formed value gives a 400 Problem Details.

```json
{
  "countedAt": "2026-12-12T05:05:00.000+00:00",
  "timeZone": "Asia/Kuala_Lumpur",
  "filters": {
    "from": "2026-12-11T16:00:00.000+00:00",
    "to": "2026-12-12T16:00:00.000+00:00",
    "merchant": { "merchantId": 1042, "name": "Iskandar Chicken Wings" },
    "store": null,
    "platform": null,
    "platformStoreId": null,
    "status": [ "FAILED" ],
    "cause": [],
    "orderId": null
  },
  "cards": {
    "received": 120,
    "inPos": 104,
    "needsAttention": 9,
    "stuck": 2,
    "retrying": 4,
    "processing": 3,
    "storesNeedingAttention": [ { "storeId": "b1d5c0de-0000-0000-0000-000000000001", "name": "Demo Store KL", "count": 5 } ]
  },
  "orders": {
    "items": [
      {
        "platform": "grab",
        "platformOrderId": "287038745-CVRQCUC2H57",
        "shortNumber": "GF-571",
        "merchantName": "Kopi Kita",
        "storeName": "Demo Store KL",
        "platformStoreId": "ABC123",
        "receivedAt": "2026-12-12T04:58:10.120+00:00",
        "status": "FAILED",
        "isStuck": false,
        "reasonCode": "POS_ERROR",
        "reasonTitle": "The POS returned an error"
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 31,
    "totalPages": 2
  },
  "latestDayWithOrders": null
}
```

- **The cards count the period, merchant and store, but not `status` or `cause`.** So they stay a summary while the table narrows.
- `storesNeedingAttention` holds the top 5 stores.
- `merchantName` is `null` for an order whose store isn't set up yet.
- `latestDayWithOrders` is a Malaysian date, such as `"2026-12-11"`. It's set only when the period has no orders ([PRD OPS-4](../../../product/prd.md#72-ops-portal-page)).
- `reasonTitle` is the reason's title from the error catalog in `shared/ErrorCatalog` ([ADR-0024 §3](../../../adr/general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own)). A code missing from the catalog shows as `"Unclassified"` ([PRD CAT-2](../../../product/prd.md#75-error-catalog)), and an order with no reason has `null`.

## Indexes

Every filter is served by an index that exists ([data model](../../../architecture/data-model.md#indexes)). The period is a range seek on `IX_Orders_CreatedAt`, and merchant, store, status and cause are checked from its included columns. The order ID uses `UQ_Orders_PlatformOrderId_Platform`, `UQ_Orders_PosOrderId_PosCustomerId` or `IX_Orders_PlatformShortOrderNumber`, and the merchant is checked after the seek. Paging reads the same index in order.
