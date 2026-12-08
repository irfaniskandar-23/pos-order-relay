# M1.11b: the processor in Azure

**Milestone:** [M1 Orders flow](../../../product/prd.md#phase-1-milestones). **Chosen by the owner, 2026-12-08:** the processor gets Azure Service Bus Data Receiver on the `orders` queue only, not Data Owner; the owner inserts the one demo store by hand with the SQL below; the processor switches on in this same PR, accepting the short gap described in §6.

## Why

[M1.11a](2026-12-08-m1-11a-processor-design.md) built the processor and proved [S1](../../../product/prd.md#s1) locally, but left it switched off in Azure. This step switches it on, so a Grab order sent to the live webhook ends `COMPLETED` in Azure SQL and in the live mock POS. It completes M1's order flow in Azure.

## Goals

- The processor reads the live `orders` queue with the order plane's identity and nothing else: no keys, no broader role.
- It finds the POS key for customer 1042 in Key Vault and calls the live mock POS.
- A live order ends `COMPLETED`, proved in Azure SQL and by the mock POS's `GET /orders/{id}`.

## Not in M1.11b

| Topic | Where it goes |
|---|---|
| Retries of parked orders, the breaker, `FAILED` | M2 |
| Accurate scaling counts (needs Data Owner) | Not planned: peek estimates suit a demo ([rule 6](../../../../CLAUDE.md#rules)) |
| Store setup through an admin endpoint ([ORD-8](../../../product/prd.md#71-order-plane)) | M4; it replaces the manual insert |
| Seeded demo data ([DEMO-1](../../../product/prd.md#76-demo-data-and-failure-modes)) | M5 |
| 409 and edits | M1.12 |

## Approaches

**The queue role** (owner's call):

| Approach | Trade-off | Chosen? |
|---|---|---|
| **Data Receiver on the `orders` queue** | Least privilege. The trigger can't read the queue's admin counts, so scaling falls back to peek estimates ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-service-bus-trigger#scaling-permissions)), which suit a handful of demo orders | **Yes** |
| Data Owner on the namespace | Accurate scaling, but full control of every queue: far more than reading one queue | No |

**The demo store** (owner's call):

| Approach | Trade-off | Chosen? |
|---|---|---|
| **The owner runs the SQL below by hand** | Nothing built; the SQL lives here, so a rebuilt environment can run it again | **Yes** |
| A script in `infra/`, like `secrets.ps1` | Repeatable, but code for a stopgap M4 replaces | No |
| A deploy step | Automatic, but starts M5's seeding early and puts demo rows in the production deploy | No |
| A migration with seed data | Demo rows become permanent schema history | No |

## Design

### 1. The trigger's connection

The trigger uses an identity-based connection named `servicebus` ([Learn](https://learn.microsoft.com/dotnet/api/overview/azure/microsoft.azure.webjobs.extensions.servicebus-readme#identity-based-authentication)):

| Setting | Value |
|---|---|
| `servicebus__fullyQualifiedNamespace` | `{namespace}.servicebus.windows.net` |
| `servicebus__credential` | `managedidentity` |
| `servicebus__clientId` | the order plane identity's client ID |

Today `ConnectionStrings__servicebus` holds the bare host name for the app's own sender (M1.8). Learn doesn't say whether the trigger reads `ConnectionStrings:servicebus` before `servicebus__…`, and a bare host name read as a connection string fails. So in Azure the sender's namespace moves to Aspire's own setting for the client, and `ConnectionStrings__servicebus` is removed: the trigger then has only one place to look. Locally nothing changes: Aspire still gives both the emulator's connection string, as M1.11a's tests proved. *(Builder's call; the plan confirms Aspire's setting name on aspire.dev.)*

### 2. The role

Azure Service Bus Data Receiver (`4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0`, [Learn](https://learn.microsoft.com/azure/role-based-access-control/built-in-roles/integration#azure-service-bus-data-receiver)) for the order plane identity, scoped to the `orders` queue, beside its Data Sender. A role takes up to five minutes to reach the service. Until then the trigger can't open the queue, so it keeps retrying and no message is taken or counted.

### 3. The POS keys

`PrefixedSecretManager` also loads `PosKeys--`, so `PosKeys--1042` becomes `PosKeys:1042`, which M1.11a's `ConfiguredPosKeys` reads ([ADR-0022 §3](../../../adr/order-plane/0022-order-plane-security.md)). The order plane already reads the whole vault (Key Vault Secrets User), so no role changes.

### 4. The POS address

`Pos__BaseAddress` is `https://{mock POS host}/`, with the trailing slash, so the client's relative `orders` lands on `/orders`.

### 5. The queue's settings

The `orders` queue sets `lockDuration: 'PT1M'` and `maxDeliveryCount: 10` explicitly, as the AppHost does. Both are Basic's defaults, so nothing changes live; the values stop depending on a default.

### 6. Switching it on

`AzureWebJobs.ProcessorFunction.Disabled` is removed from the app settings. Bicep replaces the whole settings list, so removing it switches the processor on with this deploy.

**The gap (accepted by the owner).** The deploy runs Bicep before it deploys the code. For those few minutes the processor is on but still runs M1.11a's code, which doesn't load `PosKeys--`. Orders it takes then end `REQUIRE_SETUP` `POS_KEY_MISSING` and wait for M2's retries or M4's setup release. Splitting the switch-on into a second PR would avoid it; the owner chose one PR, and the proof uses orders sent after the deploy.

### 7. The demo store

The owner runs this against `relay` in the portal's Query editor, signed in through the SQL admin group `pos-order-relay-sql-admins`; if the editor offers to add the owner's IP to the firewall, they accept it and may remove the rule afterwards (Bicep doesn't manage it). Before the deploy is better: orders already waiting in the queue (about 20 from M1.8) then find the store, though the gap in §6 may still park some of them.

```sql
DECLARE @posStoreId uniqueidentifier = 'b1d5c0de-1042-4a11-9d0e-000000000001';

IF NOT EXISTS (SELECT 1 FROM dbo.PosCustomers WHERE PosCustomerId = 1042)
    INSERT dbo.PosCustomers (PosCustomerId, Name) VALUES (1042, N'Demo customer');

IF NOT EXISTS (SELECT 1 FROM dbo.PosStores WHERE PosStoreId = @posStoreId)
    INSERT dbo.PosStores (PosStoreId, PosCustomerId, Name) VALUES (@posStoreId, 1042, N'Demo store KL');

IF NOT EXISTS (SELECT 1 FROM dbo.PlatformStores WHERE Platform = 'grab' AND PlatformStoreId = '1-CYNGRUNGSBCCC')
    INSERT dbo.PlatformStores (Platform, PlatformStoreId, PosStoreId) VALUES ('grab', '1-CYNGRUNGSBCCC', @posStoreId);
```

`1-CYNGRUNGSBCCC` is the store the samples and the order blaster send.

### 8. The live proof

After the deploy, with the owner's store in place:
1. Wake the mock POS with `GET /alive`: it runs on the free plan without Always On, and a cold start can outlast the 10 s POS timeout.
2. After the deploy has finished (code included), send a few new orders with the blaster.
3. In Azure SQL, at least one order is `COMPLETED` with a `PosOrderId`; the mock POS's `GET /orders/{id}` with the key returns that number.
4. Others may end `RETRY_SCHEDULED` (`POS_ERROR` or `TIMEOUT`): the live mock POS fails some calls on purpose ([M1.9](2026-12-08-m1-9-mock-pos-design.md)). They wait for M2's retries.
5. The queue's dead-letter count is 0.

## Tests

Nothing new runs locally: the code change is one prefix. A unit test proves `PosKeys--1042` loads as `PosKeys:1042`. `dotnet build infra` and CI's infra preview check the Bicep. The live proof above is the scenario test for this step.

## Doc changes

- [ADR-0010 §1](../../../adr/general/0010-security-boundaries.md#1-our-code--azure-resources-managed-identity): the order plane's identity gets Data Sender and Data Receiver on the `orders` queue only, never Data Owner; the cost is peek-based scaling estimates.

## Left to the builder

The exact name of Aspire's client setting; the log or portal view used for the proof.
