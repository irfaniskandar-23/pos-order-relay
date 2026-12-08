# M1.11b Processor in Azure Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** The processor runs in Azure: it reads the live `orders` queue with the order plane's identity, finds customer 1042's POS key in Key Vault, and calls the live mock POS.

**Architecture:** One code change: the Key Vault loader also loads `PosKeys--`. Everything else is Bicep: an identity connection for the trigger, a Data Receiver role on the one queue, the sender's namespace moved to Aspire's own setting, the POS address, explicit queue settings, and the switch-off setting removed.

**Tech Stack:** Azure Functions isolated worker, Aspire Service Bus client, Azure Key Vault configuration provider, Bicep, xUnit v3.

**Spec:** [M1.11b design](../specs/2026-12-08-m1-11b-processor-azure-design.md)

## Global Constraints

1. Role: Azure Service Bus Data Receiver `4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0`, scoped to `serviceBus::orders`, for the order plane identity. Never Data Owner.
2. Trigger connection `servicebus`: `servicebus__fullyQualifiedNamespace`, `servicebus__credential: 'managedidentity'`, `servicebus__clientId`.
3. `ConnectionStrings__servicebus` is removed from Azure; the sender's namespace goes in `Aspire__Azure__Messaging__ServiceBus__servicebus__FullyQualifiedNamespace` (Task 2 proves the name). Locally nothing changes.
4. `PosKeys--1042` loads as `PosKeys:1042`.
5. `Pos__BaseAddress: 'https://${mockPos.properties.defaultHostName}/'`, with the trailing slash.
6. Queue `orders`: `lockDuration: 'PT1M'`, `maxDeliveryCount: 10`.
7. `'AzureWebJobs.ProcessorFunction.Disabled'` is removed.
8. Code style: `.claude/rules/` (block bodies, no ternary, one step per line, `///` under 20 words linking the ADR). Bicep comments link their Learn page.

## Review Focus

1. **Both connection forms in Azure.** If `ConnectionStrings__servicebus` survived, the trigger would read the bare host name as a connection string and fail. Check the final settings list has no `ConnectionStrings__servicebus`.
2. **Base address without the trailing slash.** `https://host` plus relative `orders` still works, but `https://host/api` would drop `api`. Check that the Bicep value ends in `/`.
3. **The local run.** Aspire still sets `ConnectionStrings__servicebus` to the emulator's string, which wins over the settings section. The full scenario suite runs once before the PR (Task 3, step 6).
4. **Role propagation.** For up to 5 minutes the trigger can't open the queue and keeps retrying, but no message is taken, so none is counted or dead-lettered. `maxDeliveryCount` 10 guards failures after a message is taken.
5. **An empty POS key secret.** `ConfiguredPosKeys` already returns null for an empty value, so the order parks as `POS_KEY_MISSING` rather than sending an empty key. No change, but the reviewer confirms.

---

### Task 1: Load the POS keys from Key Vault

**Files:**
- Modify: `order-plane/src/OrderPlane.Functions/Extensions/PrefixedSecretManager.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Extensions/KeyVaultExtensions.cs`
- Test: `order-plane/tests/OrderPlane.UnitTests/KeyVault/PrefixedSecretManagerTests.cs`

**Interfaces:**
- Produces: `public static PrefixedSecretManager ForOrderPlane()` on `PrefixedSecretManager`, the one list of prefixes the app loads.

- [x] **Step 1: Make the test use the app's own list**

`_manager = PrefixedSecretManager.ForOrderPlane();`. Today the test builds its own list, so a new prefix in the app could never fail it.

- [x] **Step 2: Add `ForOrderPlane()` with today's two prefixes**

Move `OAuthClientsPrefix` and `TokensPrefix` from `KeyVaultExtensions` into `PrefixedSecretManager`. `AddKeyVaultSecrets` uses `PrefixedSecretManager.ForOrderPlane()`. This is a refactor: no behaviour changes.

- [x] **Step 3: Run the tests: green**

Run: `dotnet test order-plane/tests/OrderPlane.UnitTests --filter "FullyQualifiedName~KeyVault" > <workspace>/t1.txt`
Expected: all pass, with nothing loaded that wasn't before.

- [x] **Step 4: Write the failing rows**

Add `[InlineData("PosKeys--1042")]` to `The_order_planes_secrets_are_loaded`. Remove `PosKeys--customer-1` from `Other_secrets_are_not_loaded`; `Simulator--ClientSecret` stays.

Add a test that loads the key and checks its configuration key:

```csharp
[Fact]
public void A_pos_key_becomes_its_customers_setting()
{
    KeyVaultSecret secret = new("PosKeys--1042", "value");

    string key = _manager.GetKey(secret);

    Assert.Equal("PosKeys:1042", key);
}
```

- [x] **Step 5: Run: red**

Expected: `The_order_planes_secrets_are_loaded(name: "PosKeys--1042")` fails, because `Load` returns false. `A_pos_key_becomes_its_customers_setting` passes already: `GetKey` belongs to the base `KeyVaultSecretManager`, which turns `--` into `:`. It stays as the proof of spec §3's mapping.

- [x] **Step 6: Add `PosKeysPrefix = "PosKeys--"` to `ForOrderPlane()`**

Update the `AddKeyVaultSecrets` summary to name the POS keys (ADR-0022 §3).

- [x] **Step 7: Run: green**

Same command. Expected: all pass.

- [x] **Step 8: Commit**

`feat(order-plane): load the POS keys from Key Vault (M1.11b)`

### Task 2: Pin the sender's namespace setting

**Files:**
- Create: `order-plane/tests/OrderPlane.UnitTests/Queues/OrderQueueSetupTests.cs`

**Interfaces:**
- Produces: the proven setting name `Aspire:Azure:Messaging:ServiceBus:servicebus:FullyQualifiedNamespace`, which Task 3 writes in Bicep as `Aspire__Azure__Messaging__ServiceBus__servicebus__FullyQualifiedNamespace`.

aspire.dev shows named sections under `Aspire:Azure:Messaging:ServiceBus`, but not this property by name. The package's own docs (17.0.1) list `AzureMessagingServiceBusSettings.FullyQualifiedNamespace`. This test proves the two fit together in our version, so a wrong Bicep name fails locally, not in Azure.

- [x] **Step 1: Write the test**

```csharp
[Fact]
public void The_sender_finds_its_namespace_in_aspires_setting()
{
    HostApplicationBuilder builder = Host.CreateApplicationBuilder();
    builder.Configuration["Aspire:Azure:Messaging:ServiceBus:servicebus:FullyQualifiedNamespace"] = "relay-test.servicebus.windows.net";
    builder.Configuration["Identity:ClientId"] = "00000000-0000-0000-0000-000000000001";
    builder.AddOrderQueue();
    using IHost host = builder.Build();

    ServiceBusClient client = host.Services.GetRequiredService<ServiceBusClient>();

    Assert.Equal("relay-test.servicebus.windows.net", client.FullyQualifiedNamespace);
}
```

Building the client opens no connection, so the test needs no Azure.

- [x] **Step 2: Watch it fail with a wrong name**

This test pins library behaviour, so no code change follows. To prove it can fail, run it once with the key misspelled (`FullyQualifiedNamespac`). Expected: `InvalidOperationException` (neither connection string nor namespace given). Restore the key.

- [x] **Step 3: Run: green**

Run: `dotnet test order-plane/tests/OrderPlane.UnitTests --filter "FullyQualifiedName~Queues" > <workspace>/t2.txt`
Expected: pass.

- [x] **Step 4: Commit**

`test(order-plane): pin the sender's namespace setting (M1.11b)`

### Task 3: Switch the processor on in Azure

**Files:**
- Modify: `infra/main.bicep` (role variables near line 22, the `orders` queue near line 219, the role assignments near line 226, the Function App settings near line 115)
- Modify: `docs/adr/general/0010-security-boundaries.md` (date line, §1)

**Interfaces:**
- Consumes: Task 1's `PosKeys--` loading (the vault secret `PosKeys--1042` already exists from M1.9); Task 2's setting name.

- [x] **Step 1: The role**

Add `var serviceBusDataReceiver = '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'` beside the sender variable. Add `orderPlaneReceivesOrders`, shaped like `orderPlaneSendsOrders`: name `guid(serviceBus::orders.id, orderPlaneIdentity.id, serviceBusDataReceiver)`, scope `serviceBus::orders`. Rewrite the sender's comment so the two read together: the order plane sends to and reads from this one queue, and holds nothing broader. Link [Learn's scaling permissions](https://learn.microsoft.com/azure/azure-functions/functions-bindings-service-bus-trigger#scaling-permissions) for why it isn't Data Owner.

- [x] **Step 2: The queue**

`properties: { lockDuration: 'PT1M', maxDeliveryCount: 10 }`. Replace the "stay at their defaults" comment: the values match the AppHost and Basic's defaults, set here so they don't depend on a default.

- [x] **Step 3: The settings**

- Remove `ConnectionStrings__servicebus` and the `AzureWebJobs.ProcessorFunction.Disabled` setting with their comments.
- Add `servicebus__fullyQualifiedNamespace`, `servicebus__credential: 'managedidentity'` and `servicebus__clientId: orderPlaneIdentity.properties.clientId`. The comment links [the identity-based connection page](https://learn.microsoft.com/dotnet/api/overview/azure/microsoft.azure.webjobs.extensions.servicebus-readme#identity-based-authentication) and says why there's no `ConnectionStrings__servicebus`: the trigger would read the bare host name as a connection string.
- Add `Aspire__Azure__Messaging__ServiceBus__servicebus__FullyQualifiedNamespace`, with a comment linking the aspire.dev Connect page. Keep the existing note on Linux setting names.
- Add `Pos__BaseAddress: 'https://${mockPos.properties.defaultHostName}/'`, with a comment that the trailing slash keeps the relative `orders` path.

- [x] **Step 4: Build the Bicep**

Run: `dotnet build infra`
Expected: build succeeded, 0 warnings.

- [x] **Step 5: ADR-0010**

In §1, add a bullet: the order plane's identity has Data Sender and Data Receiver on the `orders` queue only, never Data Owner; the cost is peek-based scaling estimates, which suit a demo. Append "Revised 2026-12-08: the order plane reads the orders queue (§1)." to the date line, merged with today's existing revision.
Run: `python .github/scripts/check_links.py .`
Expected: no broken links.

- [x] **Step 6: Run the whole suite**

Run: `dotnet build PosOrderRelay.slnx`, then `dotnet test PosOrderRelay.slnx > <workspace>/t3.txt` (Docker running).
Expected: 0 warnings, all tests pass. M1.11a's `ProcessorTests` prove the local connection is unchanged.

- [x] **Step 7: Commit**

`feat(infra): switch the processor on in Azure (M1.11b)`

## After the merge

These steps are for the owner and run against the live system. They are not part of the PR.

1. The owner runs spec §7's SQL, ideally before the deploy.
2. The live proof, spec §8:
   - Wake the mock POS with `/alive`.
   - After the deploy, send new orders with the blaster.
   - At least one order ends `COMPLETED`, with a `PosOrderId` that the mock POS's `GET /orders/{id}` matches.
   - The dead-letter count is 0.
