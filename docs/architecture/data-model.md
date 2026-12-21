# Data model

The tables, columns, types, keys, indexes and portal read objects of the system's databases, with the reason for each choice. Why each table exists is decided in [ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model) for the order plane and [ADR-0014](../adr/ops-portal/0014-ops-portal.md) for the ops portal.

**Status:** complete (2026-12-02). Test ideas raised during the review are parked in [ADR-0021](../adr/order-plane/0021-order-plane-testing.md).

**Contents:** [Conventions](#conventions) · [Databases](#databases) · [Order plane: `relay` database](#order-plane-relay-database) · [Ops portal: `ops` database](#ops-portal-ops-database) · [DBA notes](#dba-notes)

## Conventions

These rules apply to every table. Each table section below explains only what's specific to it.

### Naming

| Rule | Example | Why |
|---|---|---|
| PascalCase for tables, columns and read objects | `PlatformOrderId`, not `platform_order_id` | It maps to C# properties with no configuration. SQL Server compares names without regard to case, so `snake_case` would gain nothing. |
| Tables in the plural, named after what one row is | `Orders`, `OutboxMessages` (not `Outbox`) | The name says what's being counted |
| The prefix says whose ID it is: none for ours, `Platform…` for the delivery platform's, `Pos…` for the POS's | `OrderId`, `PlatformStoreId` (Grab's `merchantID`), `PosStoreId` | One row holds IDs from three systems, and the prefix makes a join between the wrong two stand out. "External" was rejected because the POS is external too. |
| The primary key is `Id`. A foreign key is named after what it points to. | `OrderVersions.OrderId` points to `Orders.Id`, and `PosStores.PosCustomerId` to `PosCustomers.PosCustomerId` | |
| Points in time end in `…At`, and durations name their unit | `CreatedAt`, `NextTryAt`, `LeaseExpiresAt`, `PosCallDurationMs` | |
| Yes/no columns start with `Is…`, counts end in `…Count`, and catalog codes end in `…Code` | `IsEdit`, `IsOpen`, `AttemptCount`, `ReasonCode` | |
| No reserved or future keywords, checked against [Microsoft's lists](https://learn.microsoft.com/sql/t-sql/language-elements/reserved-keywords-transact-sql) | `UserRole`, not `Role`; `ActionType`, not `Action`; `CreatedAt`, not `At` | Reserved words need brackets everywhere |
| Tables live in `dbo` and the portal's read objects in `ops`. Names are always written with their schema. | `dbo.Orders`, `ops.OrderTimeline` | `relay` has one job, so a named schema for its tables would only repeat the database's name. A two-part name skips the "caller's default schema, then `dbo`" lookup ([CREATE SCHEMA](https://learn.microsoft.com/sql/t-sql/statements/create-schema-transact-sql#remarks)). |
| Every constraint and index is named | `PK_Orders`, `UQ_Orders_PlatformOrderId_Platform`, `FK_Orders_PosStores_PosStoreId`, `CK_Orders_Status`, `CK_Orders_CreatedAt_Utc`, `DF_Orders_CreatedAt`, `IX_Orders_CreatedAt` | An error then names the broken rule. An unnamed default gets a random name such as `DF__Orders__Creat__3B75D760`, which a migration has to look up before it can drop it. |

### Keys and relationships

- **Every table has its own `Id`, filled by `IDENTITY`, as its clustered primary key.** A clustered key should be narrow, unique, ever-increasing, unchanging and not null, and a single integer from `IDENTITY` is all five ([index design guide](https://learn.microsoft.com/sql/relational-databases/sql-server-index-design-guide#clustered-index-design-guidelines)).
  - Setup tables use `int`, because they stop at thousands of rows. Order tables use `bigint`, because they grow forever and changing a key's type later means rebuilding every table that points to it.
  - `IDENTITY` can leave gaps after a rollback or a restart. That's harmless, because an `Id` identifies a row and never counts anything.
- **Other systems' numbers are unique columns, never our key.** Our row identity then doesn't depend on another system's numbering.
  - A foreign key may point to such a column, where that keeps the number visible where it's used. For example, `PosStores` points to the POS customer number, which names the Key Vault secret `PosKeys--1042` ([primary and foreign keys](https://learn.microsoft.com/sql/relational-databases/tables/primary-and-foreign-key-constraints)).
  - A random GUID is never a clustered key, because inserts would then land at random places in the table.
- **A foreign key wherever a row can never exist before the row it points to.** It protects for free: no orphans, and no delete of a row that history still needs (error 547).
- **No foreign key where a row can arrive first.** An order arrives before its store is set up, so `Orders.PlatformStoreId` has none.
- **No cascading deletes.** Nothing deletes order data.
- **A value that's matched across tables has one type, and for text one collation, everywhere.** A join between different types makes SQL Server convert one side (`CONVERT_IMPLICIT`), which can stop it using an index. A foreign key forces this anyway; the list also covers pairs matched without one.

| Value | Type in every table |
|---|---|
| Our order ID | `bigint`: `Orders.Id`, `OrderVersions.OrderId`, `OutboxMessages.OrderId`, `ProcessingResults.OrderId` |
| `Platform` | `varchar(20)`: `PlatformStores`, `Orders`, `AuditEntries` |
| `PlatformStoreId` | `varchar(64)`: `PlatformStores`, `Orders` |
| `PlatformOrderId` | `varchar(64)`: `Orders`, `AuditEntries` |
| `PosStoreId` | `uniqueidentifier`: `PosStores`, `PlatformStores`, `PosStoreBreakers`, `Orders` |
| `PosCustomerId` | `int`: `PosCustomers`, `PosStores`, `Orders` |
| Version number | `smallint`: `OrderVersions.Version`, `Orders.SyncedVersion`, `ProcessingResults.Version` |
| Order status | `varchar(20)`: `Orders.Status`, `ProcessingResults.ResultStatus` |
| Reason code | `varchar(50)`: `Orders.ReasonCode`, `ProcessingResults.ReasonCode` |
| Re-run number | `smallint`: `Orders.RerunCount`, `AuditEntries.RerunNumber` |

### Data types

Each kind of value has one type. The examples are real values from this system.

| Kind of value | Type | Example | Why, and what was rejected |
|---|---|---|---|
| Our row ID | `int` or `bigint`, `IDENTITY` | `7`, `100245` | See [keys](#keys-and-relationships) |
| Another system's GUID | `uniqueidentifier` | `d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a` | 16 bytes, and it maps to a C# `Guid`. Every way of writing a GUID (with or without dashes, in braces, in either case) is one value, and invalid values are refused ([uniqueidentifier](https://learn.microsoft.com/sql/t-sql/data-types/uniqueidentifier-transact-sql)). **Rejected:** `char(32)` or `varchar(32)` would store one way of writing it, couldn't hold the 36-character dashed form, and would accept any text. |
| Another system's number | `int` | `1042`, `90043` | The type is chosen by the largest value the column could hold, not by how many digits it shows. `int` holds 2.1 billion in 4 bytes, while `smallint` stops at 32,767 ([int types](https://learn.microsoft.com/sql/t-sql/data-types/int-bigint-smallint-and-tinyint-transact-sql)). A value with leading zeros, such as `001042`, would be a code and stored as text. |
| Another system's opaque ID | `varchar(64)` | `1-CYNGRUNGSBCCC`, `123-CYNKLPCVRN5` | Grab promises no format and no length. These IDs are ASCII, and 64 characters is four times the longest Grab example. |
| A code from a list fixed by the design | `varchar(20)` with a `CHECK` | `RETRY_SCHEDULED` | Readable in any query and log. **Rejected:** a number such as `4` would need decoding everywhere, and a lookup table would add a join for seven values that only change with the code. |
| A code from a list that grows with the code | `varchar(20)` or `varchar(50)`, checked in app code | `grab`, `TIMEOUT` | See [where rules live](#where-rules-live) |
| Text people type | `nvarchar(n)` | `新口味茶餐室` | It stores any language and maps to a C# `string` ([nchar and nvarchar](https://learn.microsoft.com/sql/t-sql/data-types/nchar-and-nvarchar-transact-sql)). **Rejected:** `varchar` under the database's default code page would store Chinese characters as `?`. |
| A raw payload from a platform | `varchar(max)` with a UTF-8 collation | `{"orderID":"123-CYNKLPCVRN5","shortOrderNumber":"GF-123",…}` | It stores exactly the bytes received, and it stays readable. For this mostly-English JSON it's half the size of `nvarchar`, and it still stores any language ([UTF-8 support](https://learn.microsoft.com/sql/relational-databases/collations/collation-and-unicode-support#utf-8-support)). **Rejected:** **`json`** isn't raw: it drops whitespace, silently drops duplicate keys and can round numbers. **`nvarchar(max)`** stores UTF-16, so a 4 KB payload takes 8 KB, and the stored bytes no longer match the hash of what was received. **`varbinary(max)`** is raw, but unreadable in a query tool. |
| A fingerprint | `binary(32)` | `0x9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08` | A SHA-256 hash is always 32 bytes. **Rejected:** hex text would take 64 bytes and could mismatch on letter case. |
| A point in time | `datetimeoffset(3)`, in UTC | `2026-12-01 05:05:12.345 +00:00` | See [times](#times-and-row-timestamps) |
| A duration | `int`, in milliseconds | `350` | |
| A count or version number | `smallint` | `3` | Small by nature, at 2 bytes |
| Yes or no | `bit` | `1` | Maps to a C# `bool` |
| An error message | `nvarchar(1000)` or `nvarchar(2000)`, cut to length in code | `The messaging entity could not be found.` | It's free text, not one of our codes |
| A W3C trace value | `char(55)` for a `traceparent`, `char(32)` for a trace ID | `00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01` | Both have a fixed length in the W3C format |

### Times and row timestamps

- **Every time column is `datetimeoffset(3)`, written in UTC,** and a check enforces it: `CK_<Table>_<Column>_Utc CHECK (DATEPART(TZOFFSET, <Column>) = 0)`.
  - **Not `datetime`:** Microsoft says to avoid it for new work ([datetime](https://learn.microsoft.com/sql/t-sql/data-types/datetime-transact-sql)).
  - **Not `datetime2`:** it stores no offset, so C# reads a `DateTime` of unspecified kind, and one `.ToLocalTime()` shows an order 8 hours off in Malaysia. `datetimeoffset` carries `+00:00` in every value and maps to `DateTimeOffset`, which .NET recommends as the default date and time type ([choosing between DateTime and DateTimeOffset](https://learn.microsoft.com/dotnet/standard/datetime/choosing-between-datetime#the-datetimeoffset-structure)). It costs 2 bytes more.
  - **UTC, not `+08:00`:** it's what Azure SQL, Functions, Service Bus, Sentry and Grab's own timestamps (`2019-05-24T05:06:00Z`) use, so the same moment shows the same digits everywhere. The portal converts to its configured time zone, UTC+8 by default ([PRD OPS-2](../product/prd.md#72-ops-portal-page)).
  - **To the millisecond:** the default precision, 100 nanoseconds, is finer than anything here needs.
- **The database's clock writes them,** through `DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'))` on insert and the same expression in each `UPDATE`.
  - The order plane runs on several instances, each with its own clock. The database is one clock, so times written by different instances can be compared and put in order.
  - `SYSUTCDATETIME()` is UTC whatever the server's own time zone ([SYSUTCDATETIME](https://learn.microsoft.com/sql/t-sql/functions/sysutcdatetime-transact-sql)).

**Row timestamps**

| Tables | Columns |
|---|---|
| Setup and breaker tables, whose rows are edited | `CreatedAt` and `UpdatedAt`. Every `UPDATE` sets `UpdatedAt`. There's no trigger, so the change can be seen in the statement that makes it. |
| `Orders` | `CreatedAt`, and `StatusChangedAt`, which moves only when the status changes. An `UpdatedAt` would move on every lease claim, and would hide a Stuck order. |
| `OutboxMessages` | `CreatedAt`. Its two kinds of change have their own columns: `SubmittedAt`, and the send-failure columns. |
| Insert-only tables (`OrderVersions`, `ProcessingResults`, `AuditEntries`) | `CreatedAt` only |

There's **no `CreatedBy` or `UpdatedBy`.** The order plane stores no people; who acted is recorded only in the ops database ([ADR-0022 §4](../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready)).

### Where rules live

| Kind of rule | Where | Example |
|---|---|---|
| A fixed fact of the design | A `CHECK` constraint, which guards every writer, including scripts and manual fixes | The seven statuses; "`NextTryAt` is set exactly when the status is `RETRY_SCHEDULED`"; UTC; counts are never negative |
| A list that grows with the code | App code. A `CHECK` would be a second list that someone has to remember. | Platform codes, from the adapter registry ([ADR-0007](../adr/order-plane/0007-platform-adapters.md)); reason codes, from the error catalog, guarded by a CI test ([PRD CAT-3](../product/prd.md#75-error-catalog)) |
| "Is this a duplicate?" | A unique constraint or index. The code just inserts, and treats error 2627 (constraint) or 2601 (unique index) as "already stored". | `UQ_Orders_PlatformOrderId_Platform` |
| Insert-only | Permissions ([Databases](#databases)). No app identity has `DELETE`. The order plane is denied `UPDATE` on its insert-only tables, and the portal can only insert and read audit entries. | A stray `UPDATE dbo.OrderVersions` in code fails with error 229, permission denied |
| A C# enum with a `CHECK` | One converter maps `RETRY_SCHEDULED` to `RetryScheduled`. A test keeps the two lists equal; it's parked in [ADR-0021](../adr/order-plane/0021-order-plane-testing.md). | `Orders.Status`, `OutboxMessages.ProcessingType` |

## Databases

| Database | Used by | Holds |
|---|---|---|
| `relay` | The order plane, which reads and writes; the ops portal, which only reads | The order plane's tables in `dbo`, and the portal's read objects in `ops` |
| `ops` | The ops portal | Re-run audit entries and saved Assistant chats |

Both are free-tier databases on one logical server, and each one sleeps, wakes and is billed on its own ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)). Each app signs in with its own managed identity and gets only what it needs ([ADR-0010 §1](../adr/general/0010-security-boundaries.md#1-our-code--azure-resources-managed-identity)). Schema changes run under the deployment's identity, never an app's. The user names are fixed: each user is tied to its app's identity by that identity's client ID, so no directory lookup is needed and the deployer, itself a service principal, can create them ([CREATE USER, example K](https://learn.microsoft.com/sql/t-sql/statements/create-user-transact-sql#examples)):

```sql
-- relay
CREATE SCHEMA ops AUTHORIZATION dbo;   -- same owner as the tables, so ops objects read them through ownership chaining
CREATE USER [func-order-plane] WITH SID = <client ID>, TYPE = E;   -- the order plane's identity
CREATE USER [app-ops-portal]   WITH SID = <client ID>, TYPE = E;   -- the ops portal's identity
GRANT SELECT, INSERT, UPDATE ON SCHEMA::dbo TO [func-order-plane];   -- no DELETE: nothing deletes order data
DENY  UPDATE ON dbo.OrderVersions     TO [func-order-plane];         -- insert-only tables
DENY  UPDATE ON dbo.ProcessingResults TO [func-order-plane];
GRANT SELECT ON SCHEMA::ops TO [func-order-plane];   -- the daily check reads ops.OrderList
GRANT SELECT ON SCHEMA::ops TO [app-ops-portal];     -- no access to dbo at all

-- ops
CREATE USER [app-ops-portal] WITH SID = <client ID>, TYPE = E;
GRANT SELECT, INSERT ON dbo.AuditEntries TO [app-ops-portal];   -- no UPDATE or DELETE: entries can't be changed
GRANT SELECT, INSERT ON dbo.AssistantConversations TO [app-ops-portal];
GRANT UPDATE ON dbo.AssistantConversations (UpdatedAt) TO [app-ops-portal];
GRANT SELECT, INSERT ON dbo.AssistantTurns TO [app-ops-portal];
```

## Order plane: `relay` database

### Diagram

A solid line is an enforced foreign key. A dashed line is matched by value with no foreign key. The ends read: `||` exactly one, `|o` zero or one, `|{` one or more, `o{` zero or more.

```mermaid
erDiagram
    PosCustomers ||--o{ PosStores : "owns"
    PosStores ||--o{ PlatformStores : "sells on"
    PosStores ||--|| PosStoreBreakers : "has"
    PosCustomers |o--o{ Orders : "processed for"
    PosStores |o--o{ Orders : "processed at"
    PlatformStores |o..o{ Orders : "matched by Platform and PlatformStoreId"
    Orders ||--|{ OrderVersions : "has"
    Orders ||--o{ OutboxMessages : "sends"
    Orders ||--o{ ProcessingResults : "has"
    OrderVersions ||--o{ ProcessingResults : "tried in"

    PosCustomers {
        int Id PK "IDENTITY"
        int PosCustomerId UK "POS customer number"
        nvarchar(200) Name
        datetimeoffset(3) CreatedAt
        datetimeoffset(3) UpdatedAt
    }
    PosStores {
        int Id PK "IDENTITY"
        uniqueidentifier PosStoreId UK "POS store ID"
        int PosCustomerId FK
        nvarchar(200) Name
        datetimeoffset(3) CreatedAt
        datetimeoffset(3) UpdatedAt
    }
    PlatformStores {
        int Id PK "IDENTITY"
        varchar(20) Platform UK "unique with PlatformStoreId"
        varchar(64) PlatformStoreId UK "Grab merchantID"
        uniqueidentifier PosStoreId FK
        datetimeoffset(3) CreatedAt
        datetimeoffset(3) UpdatedAt
    }
    PosStoreBreakers {
        int Id PK "IDENTITY"
        uniqueidentifier PosStoreId UK, FK
        bit IsOpen
        smallint ConsecutiveFailureCount
        datetimeoffset(3) OpenedAt "set while open"
        datetimeoffset(3) NextHealthCheckAt "set while open"
        datetimeoffset(3) CreatedAt
        datetimeoffset(3) UpdatedAt
    }
    Orders {
        bigint Id PK "IDENTITY"
        varchar(20) Platform UK "unique with PlatformOrderId"
        varchar(64) PlatformOrderId UK "Grab orderID"
        varchar(32) PlatformShortOrderNumber "GF-123, not unique"
        varchar(64) PlatformStoreId "no FK"
        int PosCustomerId FK "set once the store is found"
        uniqueidentifier PosStoreId FK "set once the store is found"
        int PosOrderId UK "unique with PosCustomerId once set"
        varchar(20) Status
        varchar(50) ReasonCode
        datetimeoffset(3) StatusChangedAt
        smallint AttemptCount
        datetimeoffset(3) NextTryAt
        datetimeoffset(3) LeaseExpiresAt
        smallint RerunCount
        smallint SyncedVersion
        datetimeoffset(3) CreatedAt
    }
    OrderVersions {
        bigint Id PK "IDENTITY"
        bigint OrderId FK "unique with Version"
        smallint Version
        bit IsEdit
        varchar(max) RawPayload "UTF-8, off row"
        binary(32) PayloadHash "computed SHA-256"
        datetimeoffset(3) CreatedAt
    }
    OutboxMessages {
        bigint Id PK "IDENTITY from 1000, Service Bus MessageId"
        bigint OrderId FK
        varchar(20) ProcessingType
        varchar(1000) Body
        datetimeoffset(3) ScheduledAt
        char(55) TraceParent
        datetimeoffset(3) SubmittedAt "empty until sent"
        smallint SendFailureCount
        nvarchar(1000) LastSendError
        datetimeoffset(3) CreatedAt
    }
    ProcessingResults {
        bigint Id PK "IDENTITY"
        bigint OrderId FK
        smallint Version FK "with OrderId"
        varchar(20) PosCall
        smallint PosHttpResponseStatusCode
        varchar(128) IdempotencyKey
        int PosCallDurationMs
        varchar(20) ResultStatus
        varchar(50) ReasonCode
        smallint AttemptNumber
        nvarchar(2000) ErrorDetail
        char(32) TraceId
        datetimeoffset(3) CreatedAt
    }
```

### Setup tables

Setup has three levels, matching the [PRD glossary](../product/prd.md#3-users-and-personas): a merchant is one POS customer, and a store has one POS store ID plus one store ID on each platform it sells on.

```
PosCustomers     1  1042        Kopitiam Sdn Bhd
PosStores        1  d3b07384-…  1042  Kopitiam Bangsar
PlatformStores   1  grab        1-CYNGRUNGSBCCC  d3b07384-…
                 2  foodpanda   x7k2             d3b07384-…
```

**Why three tables and not one row per platform store.** A single row would repeat the merchant's name for every store and platform, and the store's name for every platform, and copies like that drift apart (an update anomaly). Orders save `PosCustomerId` and `PosStoreId`, so each name must live in exactly one row, and survive a store moving to another customer. Only the store-setup admin endpoint writes these tables ([PRD ORD-8](../product/prd.md#71-order-plane)).

#### `dbo.PosCustomers`

One row per POS customer, or merchant.

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `int IDENTITY(1,1)` | No | `1` | `PK_PosCustomers` |
| `PosCustomerId` | `int` | No | `1042` | `UQ_PosCustomers_PosCustomerId` |
| `Name` | `nvarchar(200)` | No | `Kopitiam Sdn Bhd` | Not unique |
| `CreatedAt`, `UpdatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.345 +00:00` | Row timestamps |

```sql
CREATE TABLE dbo.PosCustomers (
    Id             int IDENTITY(1,1)  NOT NULL,
    PosCustomerId  int                NOT NULL,
    Name           nvarchar(200)      NOT NULL,
    CreatedAt      datetimeoffset(3)  NOT NULL CONSTRAINT DF_PosCustomers_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    UpdatedAt      datetimeoffset(3)  NOT NULL CONSTRAINT DF_PosCustomers_UpdatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_PosCustomers PRIMARY KEY (Id),
    CONSTRAINT UQ_PosCustomers_PosCustomerId UNIQUE (PosCustomerId),
    CONSTRAINT CK_PosCustomers_CreatedAt_Utc CHECK (DATEPART(TZOFFSET, CreatedAt) = 0),
    CONSTRAINT CK_PosCustomers_UpdatedAt_Utc CHECK (DATEPART(TZOFFSET, UpdatedAt) = 0)
);
```

- **`PosCustomerId` is the POS's customer number.** It names the customer's POS key in Key Vault, `PosKeys--1042` ([ADR-0022 §3](../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract)). Customer numbers run from 1000 to 9999, which are easy to read in the demo. The mock POS keeps its orders in memory, so it has no database ([ADR-0021](../adr/order-plane/0021-order-plane-testing.md)).
- **`Name` isn't unique.** The POS shows trading names, and those repeat ("Restoran Ali" in Bangsar and again in Penang). The real duplicate, the same customer added twice, is already blocked by the customer number. The portal shows both, as in `1042 – Restoran Ali`.

#### `dbo.PosStores`

One row per POS store.

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `int IDENTITY(1,1)` | No | `1` | `PK_PosStores` |
| `PosStoreId` | `uniqueidentifier` | No | `d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a` | `UQ_PosStores_PosStoreId` |
| `PosCustomerId` | `int` | No | `1042` | `FK_PosStores_PosCustomers_PosCustomerId` |
| `Name` | `nvarchar(200)` | No | `Kopitiam Bangsar` | Not unique |
| `CreatedAt`, `UpdatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.345 +00:00` | Row timestamps |

```sql
CREATE TABLE dbo.PosStores (
    Id             int IDENTITY(1,1)  NOT NULL,
    PosStoreId     uniqueidentifier   NOT NULL,
    PosCustomerId  int                NOT NULL,
    Name           nvarchar(200)      NOT NULL,
    CreatedAt      datetimeoffset(3)  NOT NULL CONSTRAINT DF_PosStores_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    UpdatedAt      datetimeoffset(3)  NOT NULL CONSTRAINT DF_PosStores_UpdatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_PosStores PRIMARY KEY (Id),
    CONSTRAINT UQ_PosStores_PosStoreId UNIQUE (PosStoreId),
    CONSTRAINT FK_PosStores_PosCustomers_PosCustomerId FOREIGN KEY (PosCustomerId) REFERENCES dbo.PosCustomers (PosCustomerId),
    CONSTRAINT CK_PosStores_CreatedAt_Utc CHECK (DATEPART(TZOFFSET, CreatedAt) = 0),
    CONSTRAINT CK_PosStores_UpdatedAt_Utc CHECK (DATEPART(TZOFFSET, UpdatedAt) = 0)
);
```

- **`PosStoreId` is the POS's store ID, a C# `Guid`.** SQL scripts write it with dashes, and C# formats it however the POS expects.
- **The owning customer lives here**, not on each platform link. Ownership is a fact about the POS store, so a store moving to another customer is a one-row update.
- **`Name` isn't unique, even within one merchant.** Two branches could both be called `Kopitiam`. The portal lists stores under their merchant.

#### `dbo.PlatformStores`

One row per store per platform. It links a platform's store ID to a POS store, and the processor looks it up for every order ([ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order)).

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `int IDENTITY(1,1)` | No | `7` | `PK_PlatformStores` |
| `Platform` | `varchar(20)` | No | `grab` | Known codes are checked in app code |
| `PlatformStoreId` | `varchar(64)` | No | `1-CYNGRUNGSBCCC` | `UQ_PlatformStores_Platform_PlatformStoreId` |
| `PosStoreId` | `uniqueidentifier` | No | `d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a` | `FK_PlatformStores_PosStores_PosStoreId`. Not unique. |
| `CreatedAt`, `UpdatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.345 +00:00` | Row timestamps |

```sql
CREATE TABLE dbo.PlatformStores (
    Id               int IDENTITY(1,1)  NOT NULL,
    Platform         varchar(20)        NOT NULL,
    PlatformStoreId  varchar(64)        NOT NULL,
    PosStoreId       uniqueidentifier   NOT NULL,
    CreatedAt        datetimeoffset(3)  NOT NULL CONSTRAINT DF_PlatformStores_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    UpdatedAt        datetimeoffset(3)  NOT NULL CONSTRAINT DF_PlatformStores_UpdatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_PlatformStores PRIMARY KEY (Id),
    CONSTRAINT UQ_PlatformStores_Platform_PlatformStoreId UNIQUE (Platform, PlatformStoreId),
    CONSTRAINT FK_PlatformStores_PosStores_PosStoreId FOREIGN KEY (PosStoreId) REFERENCES dbo.PosStores (PosStoreId),
    CONSTRAINT CK_PlatformStores_CreatedAt_Utc CHECK (DATEPART(TZOFFSET, CreatedAt) = 0),
    CONSTRAINT CK_PlatformStores_UpdatedAt_Utc CHECK (DATEPART(TZOFFSET, UpdatedAt) = 0)
);
```

- **The name.** A row is a store as one platform knows it. It replaced `OutletSettings`: "outlet" appeared nowhere else, and "settings" suggested configuration values rather than a link.
- **`Platform` has no `CHECK`.** The adapter registry is the one list of platforms. The setup endpoint rejects an unknown code with 400, and the webhook can't save one, because there's no route without an adapter. A `CHECK` copy would need updating with each new platform, and would reject the fake test adapter in ADR-0007. A typo in a manual fix shows up as `REQUIRE_SETUP` orders, so it doesn't fail silently.
- **`PlatformStoreId` is Grab's `merchantID`.** The database ignores case by default, so a lowercase typo during setup still matches Grab's orders.
- **`UQ_PlatformStores_Platform_PlatformStoreId`:** for every order, the processor must find exactly one row. A setup change updates the existing row instead of inserting a new one.
- **`PosStoreId` isn't unique,** because one POS store sells on several platforms.

### `dbo.PosStoreBreakers`

One row per POS store, holding its circuit breaker ([ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery)).

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `int IDENTITY(1,1)` | No | `1` | `PK_PosStoreBreakers` |
| `PosStoreId` | `uniqueidentifier` | No | `d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a` | `UQ_PosStoreBreakers_PosStoreId`, `FK_PosStoreBreakers_PosStores_PosStoreId` |
| `IsOpen` | `bit` | No | `1` | Default 0 |
| `ConsecutiveFailureCount` | `smallint` | No | `5` | Default 0, never negative |
| `OpenedAt` | `datetimeoffset(3)` | Yes | `2026-12-01 04:00:00.000 +00:00` | Set exactly while open |
| `NextHealthCheckAt` | `datetimeoffset(3)` | Yes | `2026-12-01 04:05:00.000 +00:00` | Set exactly while open |
| `CreatedAt`, `UpdatedAt` | `datetimeoffset(3)` | No | `2026-12-01 04:00:00.000 +00:00` | Row timestamps |

```sql
CREATE TABLE dbo.PosStoreBreakers (
    Id                       int IDENTITY(1,1)  NOT NULL,
    PosStoreId               uniqueidentifier   NOT NULL,
    IsOpen                   bit                NOT NULL CONSTRAINT DF_PosStoreBreakers_IsOpen DEFAULT (0),
    ConsecutiveFailureCount  smallint           NOT NULL CONSTRAINT DF_PosStoreBreakers_ConsecutiveFailureCount DEFAULT (0),
    OpenedAt                 datetimeoffset(3)  NULL,
    NextHealthCheckAt        datetimeoffset(3)  NULL,
    CreatedAt                datetimeoffset(3)  NOT NULL CONSTRAINT DF_PosStoreBreakers_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    UpdatedAt                datetimeoffset(3)  NOT NULL CONSTRAINT DF_PosStoreBreakers_UpdatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_PosStoreBreakers PRIMARY KEY (Id),
    CONSTRAINT UQ_PosStoreBreakers_PosStoreId UNIQUE (PosStoreId),
    CONSTRAINT FK_PosStoreBreakers_PosStores_PosStoreId FOREIGN KEY (PosStoreId) REFERENCES dbo.PosStores (PosStoreId),
    CONSTRAINT CK_PosStoreBreakers_ConsecutiveFailureCount CHECK (ConsecutiveFailureCount >= 0),
    CONSTRAINT CK_PosStoreBreakers_IsOpen CHECK (
           (IsOpen = 1 AND OpenedAt IS NOT NULL AND NextHealthCheckAt IS NOT NULL)
        OR (IsOpen = 0 AND OpenedAt IS NULL     AND NextHealthCheckAt IS NULL)),
    CONSTRAINT CK_PosStoreBreakers_OpenedAt_Utc          CHECK (DATEPART(TZOFFSET, OpenedAt) = 0),
    CONSTRAINT CK_PosStoreBreakers_NextHealthCheckAt_Utc CHECK (DATEPART(TZOFFSET, NextHealthCheckAt) = 0),
    CONSTRAINT CK_PosStoreBreakers_CreatedAt_Utc         CHECK (DATEPART(TZOFFSET, CreatedAt) = 0),
    CONSTRAINT CK_PosStoreBreakers_UpdatedAt_Utc         CHECK (DATEPART(TZOFFSET, UpdatedAt) = 0)
);
```

- **Renamed from `StoreBreakers`.** A breaker belongs to a POS store, and "store" on its own could mean a platform store.
- **Created by the processor on the store's first "POS down" result**, in the same transaction that counts it. A store with no row counts as closed, so stores set up before M2, or by hand, need nothing extra. The insert takes `UPDLOCK, HOLDLOCK` on the store's key, so two processors can't both create it, and `UQ_PosStoreBreakers_PosStoreId` backs that up.
- **A separate table, not columns on `PosStores`.** The processor writes it often during an outage, while setup is written by an admin. Keeping them apart stops runtime state from blurring setup's `UpdatedAt`, and keeps the processor's updates off the setup rows.
- **Two states, so `IsOpen bit`.** A half-open state was rejected in ADR-0003, because the health check is a single message, so "open, next health check at X" already covers it.
- **Opening is a conditional update.** `ConsecutiveFailureCount` counts "POS down" results in a row (5xx, timeout, refused connection), and any success resets it. The `UPDATE` that takes the count to the threshold also sets `IsOpen`, `OpenedAt` and `NextHealthCheckAt`, `WHERE IsOpen = 0`. Only the run whose update changed the row writes the `HEALTH_CHECK` outbox message, so an outage produces exactly one health check.
- **`OpenedAt` and `NextHealthCheckAt` are set exactly while open.** The wait between health checks grows with the time since `OpenedAt`, so no extra counter is needed.

### Order tables

#### `dbo.Orders`

One row per order from a delivery platform, holding its current state. It's the only order table whose rows change. An edit updates the same row and adds an `OrderVersions` row; it never creates a second order.

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `bigint IDENTITY(1,1)` | No | `100245` | `PK_Orders`. Internal only. |
| `Platform` | `varchar(20)` | No | `grab` | Known codes are checked in app code |
| `PlatformOrderId` | `varchar(64)` | No | `123-CYNKLPCVRN5` | `UQ_Orders_PlatformOrderId_Platform` |
| `PlatformShortOrderNumber` | `varchar(32)` | Yes | `GF-123` | Not unique |
| `PlatformStoreId` | `varchar(64)` | No | `1-CYNGRUNGSBCCC` | No foreign key |
| `PosCustomerId` | `int` | Yes | `1042` | `FK_Orders_PosCustomers_PosCustomerId`. Set together with `PosStoreId`. |
| `PosStoreId` | `uniqueidentifier` | Yes | `d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a` | `FK_Orders_PosStores_PosStoreId` |
| `PosOrderId` | `int` | Yes | `90043` | Unique with `PosCustomerId` once set. Set once. |
| `Status` | `varchar(20)` | No | `RETRY_SCHEDULED` | One of the seven statuses |
| `ReasonCode` | `varchar(50)` | Yes | `TIMEOUT` | Set exactly when the status needs a reason |
| `StatusChangedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.345 +00:00` | Moves only when `Status` changes |
| `AttemptCount` | `smallint` | No | `2` | Default 0, never negative |
| `NextTryAt` | `datetimeoffset(3)` | Yes | `2026-12-01 05:10:00.000 +00:00` | Set exactly when `RETRY_SCHEDULED` |
| `LeaseExpiresAt` | `datetimeoffset(3)` | Yes | `2026-12-01 05:01:30.000 +00:00` | Empty when nobody is working on the order |
| `RerunCount` | `smallint` | No | `1` | Default 0, never negative, never reset |
| `SyncedVersion` | `smallint` | Yes | `1` | Set when `COMPLETED` |
| `CreatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.200 +00:00` | When the webhook saved the order |

```sql
CREATE TABLE dbo.Orders (
    Id                        bigint IDENTITY(1,1) NOT NULL,
    Platform                  varchar(20)          NOT NULL,
    PlatformOrderId           varchar(64)          NOT NULL,
    PlatformShortOrderNumber  varchar(32)          NULL,
    PlatformStoreId           varchar(64)          NOT NULL,
    PosCustomerId             int                  NULL,
    PosStoreId                uniqueidentifier     NULL,
    PosOrderId                int                  NULL,
    Status                    varchar(20)          NOT NULL,
    ReasonCode                varchar(50)          NULL,
    StatusChangedAt           datetimeoffset(3)    NOT NULL CONSTRAINT DF_Orders_StatusChangedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    AttemptCount              smallint             NOT NULL CONSTRAINT DF_Orders_AttemptCount DEFAULT (0),
    NextTryAt                 datetimeoffset(3)    NULL,
    LeaseExpiresAt            datetimeoffset(3)    NULL,
    RerunCount                smallint             NOT NULL CONSTRAINT DF_Orders_RerunCount DEFAULT (0),
    SyncedVersion             smallint             NULL,
    CreatedAt                 datetimeoffset(3)    NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_Orders PRIMARY KEY (Id),
    CONSTRAINT UQ_Orders_PlatformOrderId_Platform UNIQUE (PlatformOrderId, Platform),   -- ID first: searchable alone
    CONSTRAINT FK_Orders_PosCustomers_PosCustomerId FOREIGN KEY (PosCustomerId) REFERENCES dbo.PosCustomers (PosCustomerId),
    CONSTRAINT FK_Orders_PosStores_PosStoreId       FOREIGN KEY (PosStoreId)    REFERENCES dbo.PosStores (PosStoreId),
    CONSTRAINT CK_Orders_Status CHECK (Status IN
        ('RECEIVED','QUEUED','RETRY_SCHEDULED','COMPLETED','REJECTED','REQUIRE_SETUP','FAILED')),
    CONSTRAINT CK_Orders_ReasonCode CHECK (
           (Status IN ('RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED') AND ReasonCode IS NOT NULL)
        OR (Status IN ('RECEIVED','QUEUED','COMPLETED')                    AND ReasonCode IS NULL)),
    CONSTRAINT CK_Orders_NextTryAt CHECK (
           (Status =  'RETRY_SCHEDULED' AND NextTryAt IS NOT NULL)
        OR (Status <> 'RETRY_SCHEDULED' AND NextTryAt IS NULL)),
    CONSTRAINT CK_Orders_Completed CHECK (
        Status <> 'COMPLETED' OR (SyncedVersion IS NOT NULL AND PosOrderId IS NOT NULL)),
    CONSTRAINT CK_Orders_PosStore CHECK (
           (PosStoreId IS NULL     AND PosCustomerId IS NULL)
        OR (PosStoreId IS NOT NULL AND PosCustomerId IS NOT NULL)),
    CONSTRAINT CK_Orders_AttemptCount CHECK (AttemptCount >= 0),
    CONSTRAINT CK_Orders_RerunCount   CHECK (RerunCount >= 0),
    CONSTRAINT CK_Orders_StatusChangedAt_Utc CHECK (DATEPART(TZOFFSET, StatusChangedAt) = 0),
    CONSTRAINT CK_Orders_NextTryAt_Utc       CHECK (DATEPART(TZOFFSET, NextTryAt) = 0),
    CONSTRAINT CK_Orders_LeaseExpiresAt_Utc  CHECK (DATEPART(TZOFFSET, LeaseExpiresAt) = 0),
    CONSTRAINT CK_Orders_CreatedAt_Utc       CHECK (DATEPART(TZOFFSET, CreatedAt) = 0)
);

-- Unique only once filled in: a UNIQUE constraint treats every empty PosOrderId as equal.
-- PosOrderId leads, so support can also search by the POS order number alone.
CREATE UNIQUE INDEX UQ_Orders_PosOrderId_PosCustomerId
    ON dbo.Orders (PosOrderId, PosCustomerId) WHERE PosOrderId IS NOT NULL;
```

**Identity**

- **`Id` stays internal.** Outside the database, an order is named by `Platform` plus `PlatformOrderId`. Queue messages carry them as two fields ([ADR-0003 §4](../adr/order-plane/0003-order-plane.md#4-messages-carry-identifiers-never-contents)), and logs and the portal's link join them into the order key `grab:123-CYNKLPCVRN5`. Storing the parts means nothing ever has to split a combined value on `:`.
- **Grab sends two order numbers, and each has its own job** ([GrabFood API](https://developer.grab.com/docs/grabfood/api/v1-1-3#section/Order/What's-the-difference-between-orderID-and-shortOrderNumber)).
  - `PlatformOrderId` holds `orderID`, which is unique, and it's the duplicate guard: a resend fails on the unique constraint, and the webhook treats that as "already stored" ([ADR-0003 §3](../adr/order-plane/0003-order-plane.md#3-duplicate-deliveries)). The key puts `PlatformOrderId` first, so support can paste an order ID without choosing a platform ([PRD OPS-2](../product/prd.md#72-ops-portal-page)). Putting `Platform` first gained nothing, because no search uses the platform alone through this key. If two platforms ever share an ID string, the search simply lists both orders.
  - `PlatformShortOrderNumber` holds `shortOrderNumber`, which is "unique for each merchant per day" and is what's shown on the tablet and receipt. Support searches by it within a day or a period ([screens](../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#filters-and-search)). It's never unique, because a unique rule would drop real orders, and it can be empty, because a platform without one must never block an order being saved.
- **`PlatformStoreId` has no foreign key.** An order for a store that isn't set up yet must still be saved; it waits as `REQUIRE_SETUP`. It isn't nullable: a body without Grab's `merchantID` is treated as unreadable and gets 400 ([ADR-0003 §2](../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send)).
- **`PosCustomerId` and `PosStoreId` record who the order was processed for.** The processor saves them in its result write once it finds the store ([ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order)), so a past order stays with its merchant even if the store later moves. They have foreign keys, because they're only ever copied from setup rows that exist. Until the store is found they're empty, and the portal falls back to looking it up, or shows the order under **Not set up**.
  - `CK_Orders_PosStore` keeps the two set together.
  - There's deliberately no foreign key on the pair to `PosStores`. If a store moves to another customer, its past orders must keep the customer they were processed for, and such a key would block the move.
- **`PosOrderId` is the number the POS gives the order when it creates it.** It's unique per merchant and never reused, so it's unique together with `PosCustomerId`. That also guards against two Grab orders landing on one POS order. It's a filtered unique index rather than a constraint, because SQL Server treats empty values as equal for uniqueness ([unique index guidelines](https://learn.microsoft.com/sql/relational-databases/sql-server-index-design-guide#unique-index-design-guidelines)). It's set once: an edit updates the same POS order.

**State**

- **`Status`** is one of the seven statuses in [ADR-0003 §8](../adr/order-plane/0003-order-plane.md#8-order-statuses). Stuck is never stored; it's worked out from timestamps. There's no default: the webhook writes `RECEIVED` explicitly. A typo such as `COMPLETE` would break "the cards always add up" ([PRD OPS-3](../product/prd.md#72-ops-portal-page)), which is why the `CHECK` exists.
- **`ReasonCode` says why the order is in its current status,** as an error-catalog code ([PRD CAT-1](../product/prd.md#75-error-catalog)), for example `POS_ERROR`, `POS_UNREACHABLE`, `TIMEOUT`, `RATE_LIMITED`, `POS_KEY_REFUSED`, `POS_REJECTED`, `STORE_NOT_SET_UP`, `POS_KEY_MISSING` or `MAPPING_FAILED` ([M1.11a](../superpowers/order-plane/specs/2026-12-08-m1-11a-processor-design.md#how-each-answer-ends)). `CK_Orders_ReasonCode` enforces "every failure carries a code" ([PRD ORD-4](../product/prd.md#71-order-plane)). Past reasons stay in `ProcessingResults`.
- **`StatusChangedAt`, not `UpdatedAt`.** Stuck means "the next step is late": `RECEIVED` or `QUEUED` past a margin since `StatusChangedAt`, or `RETRY_SCHEDULED` past `NextTryAt` plus a margin. `UpdatedAt` would move on every lease claim, so a processor that keeps crashing would make the order look fresh forever. `CreatedAt` would be wrong too, because an order waiting hours behind an open breaker is old but not Stuck.
- **`AttemptCount` counts the POS's tries at the order since its last fresh start, the successful try included,** so "completed on try 3" reads as 3.
  - A 2xx, 400, 409, 422, 500 or timeout counts. A 429 (the POS is busy), a 401 or 403 (a setup problem) and a run without a POS call don't count.
  - An edit, a re-run or a saved setup is a fresh start, and resets it to 0.
  - The order becomes `FAILED` when a failed try brings it to the limit ([ADR-0003 §7](../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)).
- **`NextTryAt` is when a `RETRY_SCHEDULED` order is due again.** The processor's claim, the Stuck rule and the portal ("next try at 13:10") all read it. It has the same value as the retry message's `OutboxMessages.ScheduledAt` when written, but it's the order's current state and is cleared when the order moves on, while the outbox row is history.
  - `CK_Orders_NextTryAt` refuses a retry with no time. Such a row would never be due, and never flagged Stuck either, because a comparison with an empty value is never true.
- **`LeaseExpiresAt` is a "reserved until" sign,** so only one processor works on an order at a time ([ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order)). Messages arrive at least once, so one order can have an edit's message and a resent copy at the same moment.
  - The claim sets it and reads the stored value back with `OUTPUT`. The result write applies only `WHERE LeaseExpiresAt = @mine`.
  - A processor that finds the sign up reschedules its message rather than skipping it or changing the status. It's held for one run only, never while the order waits.
- **`RerunCount`** is part of the idempotency key (`…:v1:r1`), so every admin re-run is a new request to the POS. It never resets.
- **`SyncedVersion`** says which version the POS has. While an edit is on its way the status is `RECEIVED`, and only this column tells support that the kitchen still has the older version.
- **The checks force clean status changes.** An edit moving an order back to `RECEIVED` must clear `ReasonCode` and `NextTryAt` in the same `UPDATE`, or SQL refuses it.
- **Not stored:** `ReceivedAt` (the same as `CreatedAt`) and `PreviousStatus`. The full history is in `OrderVersions`, `OutboxMessages` and `ProcessingResults`.

#### `dbo.OrderVersions`

One row per payload a platform sent for an order. The original is version 1, and each edit is the next version. Rows are insert-only.

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `bigint IDENTITY(1,1)` | No | `200731` | `PK_OrderVersions` |
| `OrderId` | `bigint` | No | `100245` | `FK_OrderVersions_Orders_OrderId` |
| `Version` | `smallint` | No | `2` | `UQ_OrderVersions_OrderId_Version`, 1 or more |
| `IsEdit` | `bit` | No | `1` | A version after the first is always an edit |
| `RawPayload` | `varchar(max)`, UTF-8 collation | No | `{"orderID":"123-CYNKLPCVRN5",…}` | Stored off the main row |
| `PayloadHash` | `binary(32)`, computed | No | `0x9F86D081…B0F00A08` | `UQ_OrderVersions_OrderId_PayloadHash` |
| `CreatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.200 +00:00` | When the payload arrived |

```sql
CREATE TABLE dbo.OrderVersions (
    Id           bigint IDENTITY(1,1)  NOT NULL,
    OrderId      bigint                NOT NULL,
    Version      smallint              NOT NULL,
    IsEdit       bit                   NOT NULL,
    RawPayload   varchar(max) COLLATE Latin1_General_100_CI_AS_SC_UTF8 NOT NULL,
    PayloadHash  AS CAST(HASHBYTES('SHA2_256', RawPayload) AS binary(32)) PERSISTED NOT NULL,
    CreatedAt    datetimeoffset(3)     NOT NULL CONSTRAINT DF_OrderVersions_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_OrderVersions PRIMARY KEY (Id),
    CONSTRAINT FK_OrderVersions_Orders_OrderId FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id),
    CONSTRAINT UQ_OrderVersions_OrderId_Version     UNIQUE (OrderId, Version),
    CONSTRAINT UQ_OrderVersions_OrderId_PayloadHash UNIQUE (OrderId, PayloadHash),
    CONSTRAINT CK_OrderVersions_Version CHECK (Version >= 1),
    CONSTRAINT CK_OrderVersions_IsEdit  CHECK (Version = 1 OR IsEdit = 1),
    CONSTRAINT CK_OrderVersions_CreatedAt_Utc CHECK (DATEPART(TZOFFSET, CreatedAt) = 0)
);

-- Payloads live on their own pages, so queries that don't read them stay fast
EXEC sys.sp_tableoption 'dbo.OrderVersions', 'large value types out of row', 1;
```

- **`Version` is numbered per order by the webhook, not by `IDENTITY`,** which counts across the whole table and can skip numbers. The webhook inserts `ISNULL(MAX(Version), 0) + 1` after the edit's `UPDATE` on the `Orders` row, which locks that row, so two edits take turns; the unique constraint is the backstop.
  - The number is the order in which payloads were stored. An edit that arrives before its original becomes version 1: Grab sends an edit as the complete latest order, so the POS gets the right order, and the original's late resend is ignored as older content ([ADR-0003 §3](../adr/order-plane/0003-order-plane.md#3-duplicate-deliveries)).
- **`IsEdit` can't be worked out from `Version`.** A version 1 with `IsEdit = 1` tells support the original never arrived first. The adapter reads the flag, because its path in the payload differs on every platform. `CK_OrderVersions_IsEdit` enforces that a resend without the edit flag never creates a version.
- **The payload stays in SQL, not in Blob Storage.** Microsoft's [Claim Check pattern](https://learn.microsoft.com/azure/architecture/patterns/claim-check), a blob plus a pointer, was considered and rejected, because most of its costs don't depend on payload size:
  - a second system breaks the one-transaction save that makes a 2xx truthful ([ADR-0003 §2](../adr/order-plane/0003-order-plane.md#2-ingest-save-then-send));
  - it adds a dependency inside Grab's 10 seconds;
  - blobs can be overwritten unless immutability is configured;
  - it widens the portal's access to customer data;
  - and blobs drift from SQL's point-in-time restore.
- **The concerns that prompted the idea have other answers.**
  - A query tool truncating a long value is a display limit: SSMS shows at most 65,535 characters per grid cell ([SSMS limits](https://learn.microsoft.com/troubleshoot/sql/ssms/exception-you-execute-query)).
  - Network cost appears only when a query reads the payload, and the portal's list never does.
  - Sizes vary by order and platform, so they're measured with `DATALENGTH(RawPayload)` rather than guessed, and the webhook logs a warning above about 256 KB.
  - ADR-0003 records when to revisit: payloads regularly above about 1 MB, or tight storage.
- **`PayloadHash` is computed by SQL**, so it can never disagree with the payload, and the webhook has no hashing code.
  - It has to be a column, because a `max` type can't be an index key ([index design guide](https://learn.microsoft.com/sql/relational-databases/sql-server-index-design-guide#general-index-design-guidelines)).
  - It's unique together with `OrderId`: "the same payload for the same order". A global rule would assume every platform puts its order ID in the body, and starting with `OrderId` keeps new index entries near the end of the index.
  - The webhook must store the body exactly as received, never parsed and re-serialized, or the hash changes.

#### `dbo.OutboxMessages`

One row per message to send to the `orders` queue: the transactional outbox. Each row is written in the same transaction as the change that needs it and then sent, so a message can be late but never lost ([ADR-0003 §5](../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows)).

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `bigint IDENTITY(1000,1)` | No | `8812345` | `PK_OutboxMessages`. Also the Service Bus `MessageId`. |
| `OrderId` | `bigint` | No | `100245` | `FK_OutboxMessages_Orders_OrderId` |
| `ProcessingType` | `varchar(20)` | No | `RETRY` | One of seven values |
| `Body` | `varchar(1000)` | No | `{"platform":"grab","platformOrderId":"123-CYNKLPCVRN5","platformShortOrderNumber":"GF-123","processingType":"RETRY"}` | Valid JSON, with a `processingType` that matches the column |
| `ScheduledAt` | `datetimeoffset(3)` | No | `2026-12-01 05:10:00.000 +00:00` | Default: now |
| `TraceParent` | `char(55)` | Yes | `00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01` | W3C `traceparent` |
| `SubmittedAt` | `datetimeoffset(3)` | Yes | `2026-12-01 05:05:12.410 +00:00` | Empty until Service Bus accepts it |
| `SendFailureCount` | `smallint` | No | `3` | Default 0, never negative |
| `LastSendError` | `nvarchar(1000)` | Yes | `The messaging entity could not be found.` | The latest failure, cut to length |
| `CreatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:05:12.360 +00:00` | Row timestamp |

```sql
CREATE TABLE dbo.OutboxMessages (
    Id                bigint IDENTITY(1000,1)  NOT NULL,
    OrderId           bigint                   NOT NULL,
    ProcessingType    varchar(20)              NOT NULL,
    Body              varchar(1000)            NOT NULL,
    ScheduledAt       datetimeoffset(3)        NOT NULL CONSTRAINT DF_OutboxMessages_ScheduledAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    TraceParent       char(55)                 NULL,
    SubmittedAt       datetimeoffset(3)        NULL,
    SendFailureCount  smallint                 NOT NULL CONSTRAINT DF_OutboxMessages_SendFailureCount DEFAULT (0),
    LastSendError     nvarchar(1000)           NULL,
    CreatedAt         datetimeoffset(3)        NOT NULL CONSTRAINT DF_OutboxMessages_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_OutboxMessages PRIMARY KEY (Id),
    CONSTRAINT FK_OutboxMessages_Orders_OrderId FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id),
    CONSTRAINT CK_OutboxMessages_ProcessingType CHECK (ProcessingType IN
        ('NEW_ORDER','EDIT','RETRY','RERUN','SETUP_RELEASE','REQUEUE','HEALTH_CHECK')),
    CONSTRAINT CK_OutboxMessages_Body CHECK (
        ISJSON(Body) = 1 AND JSON_VALUE(Body, '$.processingType') = ProcessingType),
    CONSTRAINT CK_OutboxMessages_SendFailureCount CHECK (SendFailureCount >= 0),
    CONSTRAINT CK_OutboxMessages_ScheduledAt_Utc CHECK (DATEPART(TZOFFSET, ScheduledAt) = 0),
    CONSTRAINT CK_OutboxMessages_SubmittedAt_Utc CHECK (DATEPART(TZOFFSET, SubmittedAt) = 0),
    CONSTRAINT CK_OutboxMessages_CreatedAt_Utc   CHECK (DATEPART(TZOFFSET, CreatedAt) = 0)
);
```

- **`Id` is also the Service Bus `MessageId`,** sent as text (`"8812345"`). A `MessageId` is "an application-defined value… a free-form string" of up to 128 characters, which "can reflect a GUID or an identifier derived from the application context" ([ServiceBusMessage.MessageId](https://learn.microsoft.com/dotnet/api/azure.messaging.servicebus.servicebusmessage.messageid)).
  - A resent copy carries the same `MessageId`, and a message leads straight back to its row.
  - Service Bus Standard's duplicate detection would catch resends if the tier ever changes.
  - Numbering starts at 1000, the owner's choice.
- **Every message is about one order,** including a health check, which carries the order whose failure opened the breaker.
- **`ProcessingType` says why the message was sent:** `NEW_ORDER`, `EDIT`, `RETRY`, `RERUN`, `SETUP_RELEASE`, `REQUEUE` or `HEALTH_CHECK` ([ADR-0003 §4](../adr/order-plane/0003-order-plane.md#4-messages-carry-identifiers-never-contents)). Every type except `HEALTH_CHECK` means "this order changed, sync it".
- **`Body` is kept by the owner's decision,** as an exact record of what was sent, even though it could be rebuilt from `Orders` at send time. `CK_OutboxMessages_Body` refuses malformed JSON, and keeps the copy of the processing type inside it equal to the column.
- **`ScheduledAt` is when the processor should receive the message.** It's now for most types, and a future time for `RETRY` and `HEALTH_CHECK`, and for a row waiting for another run's lease, which keeps its message's type ([ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order)).
  - The writer chooses the wait. The shared `OutboxSender` sets `ScheduledEnqueueTime` only when the time is still in the future; an overdue row sent by the sweep goes out at once.
  - Service Bus stores a scheduled message straight away, but receivers can't take it until then ([scheduled messages](https://learn.microsoft.com/azure/service-bus-messaging/message-sequencing#scheduled-messages)). Waiting messages also feed the `ScheduledMessages` alert.
- **`TraceParent` is the trace of the operation that wrote the row.** The runtime creates the trace and the writer copies `Activity.Current?.Id`.
  - A writer that sends at once needs nothing more: the SDK stamps the trace on the message as `Diagnostic-Id` ([Service Bus tracing](https://learn.microsoft.com/azure/service-bus-messaging/service-bus-end-to-end-tracing)).
  - The sweep runs later as its own operation, so it starts its send under this value, and the order's journey stays one trace.
  - An order has many traces, so no other table stores a `traceparent`.
- **`SubmittedAt` means "Service Bus accepted it", not "processed".** It's empty until then, and that's the sweep's only filter. The sender sets it after a successful send (`WHERE SubmittedAt IS NULL`), and the webhook's same update moves the order from `RECEIVED` to `QUEUED` (`WHERE Status = 'RECEIVED'`).
  - The processor can receive the message before that update runs. Its claim accepts `RECEIVED` for this reason, so an order can go straight from `RECEIVED` to `COMPLETED`.
  - The portal's timeline still shows "Queued", because the timeline is built from events, not statuses.
  - If the update never runs, the sweep sends a second copy, and the lease and duplicate rules make it harmless.
  - `QUEUED` doesn't promise that no row is left unsent. An edit can save its row while an earlier send is still marking the order `QUEUED`, and the edit's own send can fail. The sweep sends that row, and if it never goes out, the order shows as Stuck after the margin ([M2](../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#the-outbox-sweep)).
- **`SendFailureCount` and `LastSendError` explain an order stuck in `RECEIVED`**, for example "send failed 3 times: *The messaging entity could not be found*". This is the raw error that [PRD OPS-5](../product/prd.md#72-ops-portal-page) shows. Only the latest error is kept, because the logs hold the rest.

#### `dbo.ProcessingResults`

One row per processor run that reached a result. Either the POS was called and answered or timed out, or the run stopped before calling it (store not set up, POS key missing, mapping error, breaker open). Rows are insert-only.

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `bigint IDENTITY(1,1)` | No | `500812` | `PK_ProcessingResults` |
| `OrderId` | `bigint` | No | `100245` | `FK_ProcessingResults_Orders_OrderId` |
| `Version` | `smallint` | No | `2` | `(OrderId, Version)` exists in `OrderVersions` |
| `PosCall` | `varchar(20)` | No | `NO_ANSWER` | `NOT_CALLED`, `ANSWERED` or `NO_ANSWER` |
| `PosHttpResponseStatusCode` | `smallint` | Yes | `500` | 100 to 599. Set exactly when `ANSWERED`. |
| `IdempotencyKey` | `varchar(128)` | Yes | `grab:123-CYNKLPCVRN5:v2:r0` | Set exactly when the POS was called. Not unique. |
| `PosCallDurationMs` | `int` | Yes | `350` | Set exactly when the POS was called. Never negative. |
| `ResultStatus` | `varchar(20)` | No | `RETRY_SCHEDULED` | `COMPLETED`, `RETRY_SCHEDULED`, `REJECTED`, `REQUIRE_SETUP` or `FAILED` |
| `ReasonCode` | `varchar(50)` | Yes | `POS_ERROR` | Required unless `COMPLETED` |
| `AttemptNumber` | `smallint` | Yes | `2` | Which try this was, if it counted. 1 or more. |
| `ErrorDetail` | `nvarchar(2000)` | Yes | `{"error":"menu item FD001 not found"}` | The POS's error text, or the error message, cut to length |
| `TraceId` | `char(32)` | Yes | `4bf92f3577b34da6a3ce929d0e0e4736` | W3C trace ID of the run |
| `CreatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:32:00.470 +00:00` | When the result was written |

```sql
CREATE TABLE dbo.ProcessingResults (
    Id                         bigint IDENTITY(1,1)  NOT NULL,
    OrderId                    bigint                NOT NULL,
    Version                    smallint              NOT NULL,
    PosCall                    varchar(20)           NOT NULL,
    PosHttpResponseStatusCode  smallint              NULL,
    IdempotencyKey             varchar(128)          NULL,
    PosCallDurationMs          int                   NULL,
    ResultStatus               varchar(20)           NOT NULL,
    ReasonCode                 varchar(50)           NULL,
    AttemptNumber              smallint              NULL,
    ErrorDetail                nvarchar(2000)        NULL,
    TraceId                    char(32)              NULL,
    CreatedAt                  datetimeoffset(3)     NOT NULL CONSTRAINT DF_ProcessingResults_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_ProcessingResults PRIMARY KEY (Id),
    CONSTRAINT FK_ProcessingResults_Orders_OrderId FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id),
    CONSTRAINT FK_ProcessingResults_OrderVersions_OrderId_Version FOREIGN KEY (OrderId, Version) REFERENCES dbo.OrderVersions (OrderId, Version),
    CONSTRAINT CK_ProcessingResults_PosCall CHECK (
           (PosCall = 'NOT_CALLED' AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NULL
                                   AND PosCallDurationMs IS NULL             AND AttemptNumber IS NULL)
        OR (PosCall = 'NO_ANSWER'  AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NOT NULL
                                   AND PosCallDurationMs IS NOT NULL)
        OR (PosCall = 'ANSWERED'   AND PosHttpResponseStatusCode IS NOT NULL AND IdempotencyKey IS NOT NULL
                                   AND PosCallDurationMs IS NOT NULL)),
    CONSTRAINT CK_ProcessingResults_PosHttpResponseStatusCode CHECK (PosHttpResponseStatusCode BETWEEN 100 AND 599),
    CONSTRAINT CK_ProcessingResults_PosCallDurationMs CHECK (PosCallDurationMs >= 0),
    CONSTRAINT CK_ProcessingResults_ResultStatus CHECK (ResultStatus IN
        ('COMPLETED','RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED')),
    CONSTRAINT CK_ProcessingResults_ReasonCode CHECK (ResultStatus = 'COMPLETED' OR ReasonCode IS NOT NULL),
    CONSTRAINT CK_ProcessingResults_AttemptNumber CHECK (AttemptNumber >= 1),
    CONSTRAINT CK_ProcessingResults_CreatedAt_Utc CHECK (DATEPART(TZOFFSET, CreatedAt) = 0)
);
```

- **One row per result, not per POS call.** The earlier design (`Attempts`, one row per POS call) lost outcomes that happened without a call. After a re-run, the timeline then forgot entries such as "rejected at 12:01: unmapped item".
  - A run that does nothing writes no row: a message for an order that isn't due or is already completed, or a processor that finds another's lease.
  - A health check writes no row either. It doesn't sync its order, and its outcome is the breaker's state.
- **The name.** `Attempts` no longer fitted: some rows aren't POS attempts, and the name clashed with `Orders.AttemptCount`.
- **Our own failures never produce a row.** An exception before a result (a bug, or SQL or Key Vault being down) commits nothing. Service Bus delivers the message again, and after the maximum it goes to the dead-letter queue, with alerts. The evidence is in Sentry, where every trace carries the order key.
  - Writing a row for our own bug was rejected: it would need a catch-all, it would fail exactly when SQL is the problem, and it would write a row per redelivery.
- **`PosCall` removes an ambiguity.** On its own, an empty status code would mean both "timed out" and "never called". `CK_ProcessingResults_PosCall` defines which columns each of the three shapes has.
  - No status code is ever invented for `NOT_CALLED`, because that would make our failure look like the POS's. The reason is in `ReasonCode`.
- **One run can make several POS calls, and still writes one row.** After a 409, the run looks up the existing POS order and updates it ([ADR-0003 §6](../adr/order-plane/0003-order-plane.md#6-processing-an-order)).
  - The row holds the final outcome: status 200, `ReasonCode = ALREADY_IN_POS`, and the total duration. Each individual call is in the trace.
  - The update sends the stored key plus `:update`, because it's a different request from the create.
- **`IdempotencyKey` is stored rather than rebuilt,** because `Orders.RerunCount` moves on after later re-runs. It's exactly what was sent, so it can be matched against the POS's logs. It isn't unique, because every retry of a version sends the same key on purpose.
- **`ResultStatus` is the status this result leads to.** If an edit arrived during the call, the order's own status is left for the edit's message, but this row still records what the run reached for its version.
- **`AttemptNumber`, rather than a yes/no flag, shows which try this was:** "try 2", or empty if it didn't count. It's history: `Orders.AttemptCount` resets on a fresh start.
- **`ErrorDetail` may hold customer data that the POS echoes back,** so it's treated like payload text. Admins see it raw, while everyone else gets it masked ([ADR-0014 §5](../adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)).
- **`TraceId` takes an engineer from a row straight to its trace** in Sentry.
- **Two times, not three.** `PosCallDurationMs` tells support "the POS is slow" without opening the trace. There's no `StartedAt`, because it would be `CreatedAt` minus a few milliseconds.

### Indexes

Each primary key is the clustered index on `Id`. The unique constraints in the tables above are indexes too. The rest are listed here, each for a query it serves. The portal always filters by a time range, so most of its queries start from `IX_Orders_CreatedAt`.

| Index | Keys (included columns) | Serves |
|---|---|---|
| `UQ_Orders_PlatformOrderId_Platform` | `PlatformOrderId, Platform` | The webhook's duplicate guard; the processor finding the order named in a message; search by platform order ID, with or without the platform |
| `UQ_Orders_PosOrderId_PosCustomerId`, filtered on `PosOrderId IS NOT NULL` | `PosOrderId, PosCustomerId` | One POS order per Grab order; search by POS order number |
| `IX_Orders_CreatedAt` | `CreatedAt` (`Status, ReasonCode, StatusChangedAt, NextTryAt, Platform, PlatformStoreId, PosCustomerId, PosStoreId`) | The page's table, cards (Stuck included) and filters for a time range; the daily check |
| `IX_Orders_InFlight`, filtered on `Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED')` | `Status, StatusChangedAt` (`NextTryAt`) | Stuck orders at any age, for the system strip and the daily check |
| `IX_Orders_RequireSetup`, filtered on `Status = 'REQUIRE_SETUP'` | `Platform, PlatformStoreId` (`PosCustomerId, PosStoreId`) | Releasing parked orders ([ADR-0003 §9](../adr/order-plane/0003-order-plane.md#9-automatic-recovery)): by platform store when a store link is saved, by customer when a POS key is saved, and by POS store when one of its orders completes |
| `IX_Orders_PlatformShortOrderNumber` | `PlatformShortOrderNumber, CreatedAt` | Support searching "GF-123" on a given day |
| `UQ_OrderVersions_OrderId_Version` | `OrderId, Version` | The latest version of an order; numbering versions; the key `ProcessingResults` points to |
| `UQ_OrderVersions_OrderId_PayloadHash` | `OrderId, PayloadHash` | The duplicate guard for edits |
| `IX_OutboxMessages_Unsent`, filtered on `SubmittedAt IS NULL` | `Id` | The sweep: only the few unsent rows, however big the table grows |
| `IX_OutboxMessages_OrderId` | `OrderId` | The order's timeline; the foreign key |
| `IX_ProcessingResults_OrderId` | `OrderId` | The order's timeline; the foreign keys |
| `UQ_PlatformStores_Platform_PlatformStoreId` | `Platform, PlatformStoreId` | The processor's store lookup, for every order |
| `IX_PlatformStores_PosStoreId` | `PosStoreId` | A store's platform IDs, for releasing its parked orders; the foreign key |
| `IX_PosStores_PosCustomerId` | `PosCustomerId` | A merchant's stores, for the portal's filter list; the foreign key |
| `UQ_PosStoreBreakers_PosStoreId` | `PosStoreId` | The processor's breaker check |

```sql
CREATE INDEX IX_Orders_CreatedAt ON dbo.Orders (CreatedAt)
    INCLUDE (Status, ReasonCode, StatusChangedAt, NextTryAt, Platform, PlatformStoreId, PosCustomerId, PosStoreId);
CREATE INDEX IX_Orders_InFlight ON dbo.Orders (Status, StatusChangedAt) INCLUDE (NextTryAt)
    WHERE Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED');
CREATE INDEX IX_Orders_RequireSetup ON dbo.Orders (Platform, PlatformStoreId)
    INCLUDE (PosCustomerId, PosStoreId)
    WHERE Status = 'REQUIRE_SETUP';
CREATE INDEX IX_Orders_PlatformShortOrderNumber ON dbo.Orders (PlatformShortOrderNumber, CreatedAt);
CREATE INDEX IX_OutboxMessages_Unsent ON dbo.OutboxMessages (Id) WHERE SubmittedAt IS NULL;
CREATE INDEX IX_OutboxMessages_OrderId ON dbo.OutboxMessages (OrderId);
CREATE INDEX IX_ProcessingResults_OrderId ON dbo.ProcessingResults (OrderId);
CREATE INDEX IX_PlatformStores_PosStoreId ON dbo.PlatformStores (PosStoreId);
CREATE INDEX IX_PosStores_PosCustomerId ON dbo.PosStores (PosCustomerId);
```

- **Filtered indexes** cover the small, well-defined subsets that recurring jobs look for: unsent messages, orders in flight, and parked orders. They stay tiny while the table grows ([filtered indexes](https://learn.microsoft.com/sql/relational-databases/indexes/create-filtered-indexes)).
  - The optimizer uses one only when the query itself proves its rows are inside the filter. So these queries write their statuses as fixed values (`WHERE Status = 'REQUIRE_SETUP'`), never as parameters.
  - It can't see through `IsStuck`'s `CASE`, so a Stuck count also says `Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED')`.
- **Filters by merchant, store or platform go through `IX_Orders_CreatedAt`.** The portal always has a time range, so SQL jumps to that range and checks the merchant, store and platform from the index's included columns, without reading the table.
  - A separate index on `Orders.PosCustomerId` or `Orders.PosStoreId` couldn't help. The portal filters on `ops.OrderList`'s merged value (the saved customer, or else the live setup lookup), and SQL can't jump on a computed value.
  - Their only other use, checking a delete of a store or customer, is rare and done by hand.
- **`ProcessingResults` has no index on `CreatedAt`.** The system strip's "last result" reads the newest row by `Id` (`TOP (1) … ORDER BY Id DESC`), which is one jump to the end of the table, because `Id` and `CreatedAt` grow together. Two results written in the same instant could be a few milliseconds out of order, which can't matter for a time shown in minutes.
- **Every index costs a little on each write.** Orders are written a handful of times each, so this set is cheap at the expected volume. Query Store and the missing-index views will show whether it needs to change.

### Portal reads: the `ops` schema

The portal reads only these objects, never the tables ([ADR-0014 §3](../adr/ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views)). They're the contract between the two apps: the order plane can change its tables without breaking the portal, as long as these keep their columns.

| Object | Kind | One row per | Used for |
|---|---|---|---|
| `ops.OrderList(@Now, @QueuedStuckSeconds, @RetryStuckSeconds)` | Inline table-valued function | Order | The page's table, cards and filters; choosing orders for a bulk re-run; the daily check's Stuck count |
| `ops.OrderTimeline` | View | Event in an order's life: a version received, a message sent, a result | The order panel's timeline ([PRD OPS-5](../product/prd.md#72-ops-portal-page)) |
| `ops.OrderPayloads` | View | Stored payload | The panel's payload. The portal masks it before it leaves the server. |
| `ops.Stores` | View | POS store, with its merchant | The merchant and store filter list |
| `ops.SystemStatus` | View | One row | The system strip: last order received (`MAX(Orders.CreatedAt)`), last result (the newest row by `Id`, see [indexes](#indexes)), and the number of POS stores whose breaker is open |

**Why `ops.OrderList` is a function, not a view.** Stuck depends on two margins, which are configuration like every other number ([ADR-0003 §11](../adr/order-plane/0003-order-plane.md#11-data-model)). A view can't take them as parameters. An inline table-valued function is a view with parameters: the portal and the daily check pass the same configured values, and tests pass tiny ones. `SELECT` on the `ops` schema covers it.

`@Now` is a parameter too, so one page's table and cards are counted at the same moment ("Counted at 13:05"). The caller's clock is accurate enough for this, because the margins are minutes.

**Until M3 builds the `ops` schema,** the daily check applies the same Stuck rule straight to `dbo.Orders`, in the order plane's own repository ([M2](../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#the-daily-run)). It moves onto `ops.OrderList` when that function exists.

```sql
CREATE FUNCTION ops.OrderList (@Now datetimeoffset(3), @QueuedStuckSeconds int, @RetryStuckSeconds int)
RETURNS TABLE
AS RETURN
SELECT  o.Id AS OrderId, o.Platform, o.PlatformOrderId, o.PlatformShortOrderNumber, o.PlatformStoreId, o.PosOrderId,
        COALESCE(o.PosCustomerId, live.PosCustomerId) AS PosCustomerId,   -- empty: shown under "Not set up"
        c.Name                                        AS MerchantName,
        COALESCE(o.PosStoreId, live.PosStoreId)       AS PosStoreId,
        s.Name                                        AS StoreName,
        o.Status, o.ReasonCode, o.AttemptCount, o.RerunCount, o.SyncedVersion,
        o.NextTryAt, o.StatusChangedAt, o.CreatedAt,
        CAST(CASE
               WHEN o.Status IN ('RECEIVED','QUEUED')
                    AND o.StatusChangedAt < DATEADD(second, -@QueuedStuckSeconds, @Now) THEN 1
               WHEN o.Status = 'RETRY_SCHEDULED'
                    AND o.NextTryAt       < DATEADD(second, -@RetryStuckSeconds,  @Now) THEN 1
               ELSE 0
             END AS bit)                              AS IsStuck
FROM    dbo.Orders o
OUTER APPLY (   -- before the processor saves the store, look it up live
        SELECT ps.PosCustomerId, ps.PosStoreId
        FROM   dbo.PlatformStores pls
        JOIN   dbo.PosStores ps ON ps.PosStoreId = pls.PosStoreId
        WHERE  o.PosStoreId IS NULL
          AND  pls.Platform = o.Platform AND pls.PlatformStoreId = o.PlatformStoreId) live
LEFT JOIN dbo.PosCustomers c ON c.PosCustomerId = COALESCE(o.PosCustomerId, live.PosCustomerId)
LEFT JOIN dbo.PosStores    s ON s.PosStoreId    = COALESCE(o.PosStoreId,    live.PosStoreId);
```

`ops.OrderTimeline` joins three sources into one list of events:

| Event (`EventType`) | Source | Columns it fills |
|---|---|---|
| Version received (`VERSION_RECEIVED`) | `OrderVersions` | `Version`, `IsEdit` |
| Message queued, or still unsent (`MESSAGE_QUEUED`) | `OutboxMessages` | `ProcessingType`, `ScheduledAt`, `SubmittedAt`, `SendFailureCount`, `LastSendError` |
| Processing result (`RESULT`) | `ProcessingResults` | `Version`, `PosCall`, `PosHttpResponseStatusCode`, `ResultStatus`, `ReasonCode`, `AttemptNumber`, `PosCallDurationMs`, `ErrorDetail`, `TraceId` |

Each row also has `OrderId`, `SourceId` (the source row's `Id`), `EventAt` (the source row's `CreatedAt`) and `EventType`. The view has no order: the reader sorts by `EventAt`, then received, queued and result, then `SourceId`, because one transaction can write a version and its message in the same millisecond.

```sql
CREATE VIEW ops.OrderTimeline
WITH SCHEMABINDING
AS
SELECT  v.OrderId, v.Id AS SourceId, v.CreatedAt AS EventAt, CAST('VERSION_RECEIVED' AS varchar(20)) AS EventType,
        v.Version, v.IsEdit,
        CAST(NULL AS varchar(20)) AS ProcessingType, CAST(NULL AS datetimeoffset(3)) AS ScheduledAt,
        CAST(NULL AS datetimeoffset(3)) AS SubmittedAt, CAST(NULL AS smallint) AS SendFailureCount,
        CAST(NULL AS nvarchar(1000)) AS LastSendError,
        CAST(NULL AS varchar(20)) AS PosCall, CAST(NULL AS smallint) AS PosHttpResponseStatusCode,
        CAST(NULL AS varchar(20)) AS ResultStatus, CAST(NULL AS varchar(50)) AS ReasonCode,
        CAST(NULL AS smallint) AS AttemptNumber, CAST(NULL AS int) AS PosCallDurationMs,
        CAST(NULL AS nvarchar(2000)) AS ErrorDetail, CAST(NULL AS char(32)) AS TraceId
FROM    dbo.OrderVersions v
UNION ALL
SELECT  m.OrderId, m.Id, m.CreatedAt, 'MESSAGE_QUEUED',
        NULL, NULL,
        m.ProcessingType, m.ScheduledAt, m.SubmittedAt, m.SendFailureCount, m.LastSendError,
        NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL
FROM    dbo.OutboxMessages m
UNION ALL
SELECT  r.OrderId, r.Id, r.CreatedAt, 'RESULT',
        r.Version, NULL,
        NULL, NULL, NULL, NULL, NULL,
        r.PosCall, r.PosHttpResponseStatusCode, r.ResultStatus, r.ReasonCode,
        r.AttemptNumber, r.PosCallDurationMs, r.ErrorDetail, r.TraceId
FROM    dbo.ProcessingResults r;
```

Re-run entries come from `RERUN` messages, and who re-ran the order comes from the ops database's audit entries, read only for orders with `RerunCount > 0`.

`ops.OrderPayloads` gives each stored payload exactly as the platform sent it. The portal masks it for anyone not allowed to see personal data ([ADR-0014 §5](../adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)), so the view itself carries no masking.

```sql
CREATE VIEW ops.OrderPayloads
WITH SCHEMABINDING
AS
SELECT  v.OrderId, v.Version, v.IsEdit, v.RawPayload, v.CreatedAt
FROM    dbo.OrderVersions v;
```

## Ops portal: `ops` database

### Diagram

The audit entries refer to orders in another database. Azure SQL can't enforce a foreign key across databases, so the link is by value, with matching types.

```mermaid
erDiagram
    RelayOrders["Orders in relay"] {
        varchar(20) Platform UK
        varchar(64) PlatformOrderId UK
    }
    AuditEntries {
        bigint Id PK "IDENTITY"
        uniqueidentifier BatchId "one per confirmed action"
        varchar(100) UserId "provider ID, never e-mail"
        varchar(20) UserRole
        varchar(20) ActionType
        varchar(20) Platform
        varchar(64) PlatformOrderId
        varchar(20) Outcome
        nvarchar(500) OutcomeReason
        smallint RerunNumber "set when QUEUED"
        datetimeoffset(3) CreatedAt
    }

    RelayOrders ||..o{ AuditEntries : "Platform and PlatformOrderId, no FK"
```

### `dbo.AuditEntries`

One row per order per re-run action, written by the portal even when the call to the order plane fails. It's the only record of who acted, because the order plane stores no people ([ADR-0014 §6](../adr/ops-portal/0014-ops-portal.md#6-audit-log-in-its-own-free-database)). Rows are insert-only, and that's enforced by permissions.

| Column | Type | Null | Example | Rule |
|---|---|---|---|---|
| `Id` | `bigint IDENTITY(1,1)` | No | `3051` | `PK_AuditEntries` |
| `BatchId` | `uniqueidentifier` | No | `5f1c2a9e-0b7d-4c3a-9e21-7d6b1f0a8c44` | The same for every entry from one confirmed action |
| `UserId` | `varchar(100)` | No | `aad\|8f2e…\|41c7…` | The sign-in provider's ID, never an e-mail address |
| `UserRole` | `varchar(20)` | No | `ADMIN` | `ADMIN` or `SUPPORT` |
| `ActionType` | `varchar(20)` | No | `RERUN` | `RERUN` |
| `Platform` | `varchar(20)` | No | `grab` | The same type as in `relay` |
| `PlatformOrderId` | `varchar(64)` | No | `123-CYNKLPCVRN5` | The same type as in `relay` |
| `Outcome` | `varchar(20)` | No | `QUEUED` | `QUEUED`, `SKIPPED` or `FAILED` |
| `OutcomeReason` | `nvarchar(500)` | Yes | `Already COMPLETED` | Required when `SKIPPED` or `FAILED` |
| `RerunNumber` | `smallint` | Yes | `1` | Set exactly when `QUEUED` |
| `CreatedAt` | `datetimeoffset(3)` | No | `2026-12-01 05:30:02.118 +00:00` | When the action happened |

```sql
CREATE TABLE dbo.AuditEntries (
    Id               bigint IDENTITY(1,1)  NOT NULL,
    BatchId          uniqueidentifier      NOT NULL,
    UserId           varchar(100)          NOT NULL,
    UserRole         varchar(20)           NOT NULL,
    ActionType       varchar(20)           NOT NULL,
    Platform         varchar(20)           NOT NULL,
    PlatformOrderId  varchar(64)           NOT NULL,
    Outcome          varchar(20)           NOT NULL,
    OutcomeReason    nvarchar(500)         NULL,
    RerunNumber      smallint              NULL,
    CreatedAt        datetimeoffset(3)     NOT NULL CONSTRAINT DF_AuditEntries_CreatedAt DEFAULT (TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
    CONSTRAINT PK_AuditEntries PRIMARY KEY (Id),
    CONSTRAINT CK_AuditEntries_UserRole   CHECK (UserRole IN ('ADMIN','SUPPORT')),
    CONSTRAINT CK_AuditEntries_ActionType CHECK (ActionType IN ('RERUN')),
    CONSTRAINT CK_AuditEntries_Outcome CHECK (
           (Outcome = 'QUEUED'              AND RerunNumber IS NOT NULL)
        OR (Outcome IN ('SKIPPED','FAILED') AND RerunNumber IS NULL AND OutcomeReason IS NOT NULL)),
    CONSTRAINT CK_AuditEntries_RerunNumber CHECK (RerunNumber >= 1),
    CONSTRAINT CK_AuditEntries_CreatedAt_Utc CHECK (DATEPART(TZOFFSET, CreatedAt) = 0)
);

CREATE INDEX IX_AuditEntries_PlatformOrderId_Platform ON dbo.AuditEntries (PlatformOrderId, Platform);

GRANT SELECT, INSERT ON dbo.AuditEntries TO [app-ops-portal];   -- no UPDATE or DELETE
```

- **Renamed from `AuditLog`.** Tables are named after what one row is: one entry. The earlier column names `At`, `Action` and `Role` were reserved or future keywords; they became `CreatedAt`, `ActionType` and `UserRole`.
- **The order is stored as `Platform` and `PlatformOrderId`,** not as the combined key `grab:123-…`. That follows the same rule as `Orders`, and the types match `relay` exactly. A foreign key across databases isn't possible.
- **`BatchId` groups one confirmed action.** A bulk re-run of five orders writes five entries with one `BatchId`, so "who re-ran which orders, in one click" can be answered ([PRD RUN-2, RUN-3](../product/prd.md#73-re-run)).
- **`UserId` is the provider's ID in the form `provider|tenant|object`**, never an e-mail address, which can be spoofed ([ADR-0023 §2](../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)). No display name is stored. Reviewers see "re-run by an admin".
- **Insert-only by permissions,** like the order plane's history tables. The portal's identity can only insert and read, so even a bug in the portal can't rewrite who did what.
- **The order panel reads entries only for orders with `RerunCount > 0`,** so viewing orders rarely wakes this database. `IX_AuditEntries_PlatformOrderId_Platform` serves that lookup, in the same column order as the key on `Orders`.

### Assistant chat history

| Table | Columns | Rules |
|---|---|---|
| `dbo.AssistantConversations` | `Id`, `OwnerUserId`, `Title`, `UpdatedAt` | The owner is the portal's signed-in user ID. The owner's newest chats are listed by `UpdatedAt`. |
| `dbo.AssistantTurns` | `Id`, `ConversationId`, `Number`, `Question`, `Answer`, `SourcesJson`, `UsageNote`, `CreatedAt` | Each row contains one completed question and reply. Turn IDs are stable across retries. The conversation ID and turn number are unique together. |

The portal writes a turn and updates its conversation in one save. Reopening a chat loads the displayed text and citations. When answering a follow-up, the API takes the most recent four turns from the signed-in user's chat. Order-panel attachments stay in the active page, and raw tool results stay out of the transcript tables. See [ADR-0014 §6](../adr/ops-portal/0014-ops-portal.md#6-audit-log-in-its-own-free-database).

## DBA notes

- **Isolation.** Azure SQL Database runs with `READ_COMMITTED_SNAPSHOT` on by default, so reads use row versions and don't block writes ([row versioning guide](https://learn.microsoft.com/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide#locking-and-row-versioning-basics)).
  - Writes still lock the rows they change. That's what the claim, the result write and version numbering rely on: an edit's `UPDATE` on the `Orders` row makes a second edit wait, and the next statement then sees the first edit's committed version.
- **Session settings.** Filtered indexes and the indexed computed `PayloadHash` need `ANSI_NULLS`, `ANSI_PADDING`, `ANSI_WARNINGS`, `ARITHABORT`, `CONCAT_NULL_YIELDS_NULL` and `QUOTED_IDENTIFIER` on, and `NUMERIC_ROUNDABORT` off, for every insert and update. Otherwise the statement fails ([CREATE INDEX](https://learn.microsoft.com/sql/t-sql/statements/create-index-transact-sql#filtered-indexes)).
  - .NET's SqlClient and SqlPackage use these by default. `ANSI_WARNINGS` on implies `ARITHABORT` at this compatibility level.
  - Hand-run scripts must use them too: `sqlcmd`, for example, needs `-I` for `QUOTED_IDENTIFIER`.
- **Payload encoding.** The webhook must send `RawPayload` as an `nvarchar` parameter, which is SqlClient's default for a C# `string`. SQL Server converts a `varchar` parameter to the code page of the database's default collation first, so Chinese characters would become `?` even though the column is UTF-8 ([string encoding](https://learn.microsoft.com/sql/connect/python/mssql-python/string-unicode#encoding-considerations)). The stored payload would no longer be what Grab sent, with no error. A test with a non-Latin payload guards it ([ADR-0021](../adr/order-plane/0021-order-plane-testing.md)).
- **Capacity.** An order uses about 6 to 10 KB in all: its payload (about 4 KB, more with edits), two or three outbox rows, one to three results, and the index entries.
  - At the 2,000 orders a day in the [discovery](../product/discovery.md), that's about 15 to 20 MB a day, or 5 to 7 GB a year, inside the free tier's 32 GB. Demo traffic is far smaller.
  - An alert on the database's "data space used percent" warns before storage gets tight.
- **Retention.** Nothing is deleted today. If storage passes about half, the history tables can be trimmed by age. Their clustered keys grow with time, so "older than a date" is simply "`Id` below a number".
- **Personal data.** `RawPayload` and `ProcessingResults.ErrorDetail` can contain customer names, phone numbers and addresses. They leave the database only through the `ops` read objects, and the portal masks them for everyone but admins ([ADR-0014 §5](../adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)). They're never logged, except the webhook's incoming body ([architecture §8](architecture.md#8-observability)).
- **Revisit when:**
  - payloads regularly pass about 1 MB, which would move large payloads to Blob Storage ([ADR-0003](../adr/order-plane/0003-order-plane.md#consequences));
  - storage passes about half the limit, which would start retention;
  - a second platform goes live, to check `PlatformStores` and `PosStoreBreakers` for one store sold on two platforms;
  - Query Store shows a slow portal query, to adjust the indexes.
