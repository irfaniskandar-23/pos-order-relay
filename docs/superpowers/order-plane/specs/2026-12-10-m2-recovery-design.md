# M2: Recovery

**Milestone:** [M2 Recovery](../../../product/prd.md#phase-1-milestones), with exit scenarios [S2](../../../product/prd.md#s2), [S5](../../../product/prd.md#s5) and [S7](../../../product/prd.md#s7) (the check). **Asked by the owner, 2026-12-10:** all of M2 in one pull request, with small commits, and no questions until the review. So every choice below that the ADRs don't already make is a **builder's call**, listed as `Open:` in the pull request for the owner to settle.

## Why

M1 delivers an order when the POS answers on the first try. Anything else parks the order: `RETRY_SCHEDULED` waits with nobody to send the retry, a failed send waits for a later run, and `REQUIRE_SETUP` waits for a person. M2 makes the order plane **recover by itself** ([PRD ORD-3](../../../product/prd.md#71-order-plane)), and say so when it can't ([ORD-6, ORD-7](../../../product/prd.md#71-order-plane)). That removes [P1](../../../product/prd.md#p1) (outages piling into a dead-letter queue) and [P3](../../../product/prd.md#p3) (silent stalls).

## Goals

- **Retries** are sent as scheduled messages, with backoff and jitter. An order whose attempts run out is `FAILED` ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)).
- **A circuit breaker per POS store** waits out an outage without using attempts, and a health check closes it ([ADR-0003 §9](../../../adr/order-plane/0003-order-plane.md#9-automatic-recovery)).
- **Setup release:** when an order completes, the store's parked `REQUIRE_SETUP` orders are released, and the daily run tries one parked order per store ([ADR-0003 §9](../../../adr/order-plane/0003-order-plane.md#9-automatic-recovery)).
- **The outbox sweep** sends rows whose send failed: a minute after the failure, at the end of each processor run, and once a day ([ADR-0003 §5](../../../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows)).
- **The daily check** counts Stuck orders and each store's failure rate for the previous day, and alerts ([ORD-6](../../../product/prd.md#71-order-plane)).
- **Alerts:** free metric alerts on scheduled and dead-lettered messages, and on the daily check's findings ([ADR-0003 §10](../../../adr/order-plane/0003-order-plane.md#10-alerts)).
- **The mock POS's failure-mode switches**, protected from strangers ([PRD DEMO-2](../../../product/prd.md#76-demo-data-and-failure-modes), [Q5](../../../open-questions.md#to-decide)).
- **A runbook** for every alert ([Q22](../../../open-questions.md#to-decide)).

## Not in M2

| Topic | Where it goes |
|---|---|
| Releasing parked orders when setup is saved through the admin API | M4, with the admin endpoints ([ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)). M2 releases on a completed order and in the daily run. |
| Re-run and the dead-letter re-queue command | M4 |
| The function-failure alert | Waits for Application Insights, [Q17](../../../open-questions.md#to-decide) (M3). Flex Consumption has no platform metric for failed executions: only billing counts ([Learn](https://learn.microsoft.com/azure/azure-functions/monitor-functions#analyze-monitoring-data)). |
| The `ops` schema (`ops.OrderList` and the other portal reads) | M3 ([ADR-0026 §3](../../../adr/order-plane/0026-order-plane-code-structure.md#3-schema-changes-ef-core-migrations-applied-by-the-deploy)). Until then the daily check applies the same Stuck rule straight to `dbo.Orders`. |
| Final numbers ([Q7](../../../open-questions.md#to-decide)) | Stays open, non-blocking. The values below are provisional configuration. |
| The `CanNotDelete` lock ([Q20](../../../open-questions.md#to-decide)) | Stays open, owner's call, non-blocking |

## Approaches

The ADRs already decide the shape of recovery: retries as scheduled outbox messages, a breaker in SQL, a sweep triggered by a Storage queue, and free metric alerts. What's left is how M2 delivers it.

| Approach | Trade-off | Chosen? |
|---|---|---|
| **One PR, one commit per recovery mechanism**, each with its own tests, then the infra, the scenario tests and the runbook | Matches the owner's request. Each commit is reviewable alone and leaves the build green. The PR is bigger than one sitting, so the description gives a reading order. | **Yes** (owner) |
| One PR per mechanism, stacked | Smaller reviews, but the owner asked for one PR | No |
| A recovery worker that polls SQL | Breaks the database's wake budget ([ADR-0003 §5](../../../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows), "No timer polls SQL") | No |

How the daily check's alert reaches support ([Q3](../../../open-questions.md#to-decide)):

| Option | Trade-off | Chosen? |
|---|---|---|
| **The check sends one message to a `daily-check-alerts` Service Bus queue, and a free metric alert fires on its active messages.** The message expires after 12 hours, which clears the alert. | Uses the e-mail action group and the free metric-alert allowance that exist already. Costs one queue (cents) and one alert rule. The e-mail says only that the check found something; the message and the logs hold the counts. | **Builder's call** |
| A custom metric with a metric alert | Needs Application Insights, which [Q17](../../../open-questions.md#to-decide) hasn't decided | No |
| A direct e-mail from the app | Needs an e-mail service and its secret, and isn't free | No |
| A banner on the ops page only | Nobody is told. The page only exists from M3. | No |

How the failure-mode switches are protected ([Q5](../../../open-questions.md#to-decide)):

| Option | Trade-off | Chosen? |
|---|---|---|
| **A switch key**, separate from the POS keys, sent in an `X-Switch-Key` header. Live, it's a Key Vault secret read by App Service, like the POS keys. With no key set, the switches don't exist (404). | Nothing new to learn: the same pattern as the POS keys ([ADR-0022 §3](../../../adr/order-plane/0022-order-plane-security.md#3-processor--pos-the-poss-contract)). The order plane's POS key can't flip a switch. | **Builder's call** |
| Reuse a POS key | Anyone holding a customer's key could break every customer's demo | No |
| Entra ID sign-in | An app registration and token checks for a stand-in, more than a demo needs ([CLAUDE.md rule 6](../../../../CLAUDE.md#rules)) | No |

## Design

### Retries and `FAILED`

- **Every `RETRY_SCHEDULED` result writes a `RETRY` outbox row** in its result-write transaction, scheduled at the order's new `NextTryAt`. The processor sends it after the commit, as a Service Bus scheduled message ([ADR-0003 §5](../../../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows)). That covers a POS error, a timeout, a 429 and an open breaker.
- **Backoff:** the wait after try *n* is `FirstRetryDelay × 2^(n−1)`, capped at `MaxRetryDelay`, then multiplied by a random factor between 0.8 and 1.2. *(Builder's call: ±20% spreads a burst without making a single order's timing unreadable.)*
- **A 429** waits for the POS's `Retry-After`, plus up to 20% more *(builder's call)*.
- **`FAILED`:** a failed try that uses an attempt (POS error or timeout) and brings `AttemptCount` to `AttemptLimit` makes the order `FAILED` with the same reason code, and writes no retry row.
- **A newer version during the call** leaves the status alone ([ADR-0003 §6](../../../adr/order-plane/0003-order-plane.md#6-processing-an-order), step 7), but the retry row is still written. *(Builder's call: the edit's own message syncs the newer version, and a spare retry message does nothing, because the claim finds the order completed or syncs the latest version. Skipping it would need another read in the write.)*

### The circuit breaker

The breaker row is created with its POS store ([data model](../../../architecture/data-model.md#dboposstorebreakers)). There's no admin API yet, so the test and demo setup scripts add it. A store with no breaker row is treated as closed and never opens; the processor logs a warning *(builder's call: the processor never inserts a breaker row, as the data model requires)*.

1. **Check.** After the store is found and before mapping, the processor reads the store's breaker. If it's open, the order becomes `RETRY_SCHEDULED` (`POS_UNAVAILABLE`) at `NextHealthCheckAt` plus a random wait of up to one `HealthCheckInterval`. No attempt is used, the POS isn't called, and a `NOT_CALLED` result row is written.
2. **Count.** After a POS call, the run's final answer decides the breaker's change ([ADR-0003 §7](../../../adr/order-plane/0003-order-plane.md#7-classifying-results-did-the-pos-answer)):
   - **Down:** no answer (timeout or refused connection), or a 5xx. One `UPDATE … WHERE IsOpen = 0` adds 1 to `ConsecutiveFailureCount`. When the count reaches `BreakerThreshold`, the same statement also opens the breaker, setting `OpenedAt` and `NextHealthCheckAt = now + HealthCheckInterval`. It reads back whether it opened the breaker (`OUTPUT deleted.IsOpen, inserted.IsOpen`).
   - **Up:** a 2xx, including the update after a 409. The count goes to 0, and an open breaker closes *(builder's call: a success proves the POS answers)*.
   - **Anything else** (400, 401, 403, 404, 422, 429) leaves the breaker alone.
3. **Open.** Only the run whose update opened the breaker writes a `HEALTH_CHECK` outbox row, for its own order, scheduled at `NextHealthCheckAt`. So an outage produces exactly one health check at a time. Steps 2 and 3 are in the result-write transaction.
4. **Health check.** The processor function sends a `HEALTH_CHECK` message to its own service, `HealthCheckService`, instead of `ProcessingService`. It takes no lease and writes no `ProcessingResults` row ([data model](../../../architecture/data-model.md#dboprocessingresults)).
   - It reads the order's saved POS store and customer, and the breaker. If the breaker isn't open, it does nothing.
   - It maps the order's latest version to get the POS's external order ID, gets the POS key, and looks the order up in the POS.
   - **Any answer other than a 5xx or no answer closes the breaker** ([ADR-0003 §9](../../../adr/order-plane/0003-order-plane.md#9-automatic-recovery)). A missing POS key or a mapping error also closes it *(builder's call: the health check can't test the POS, and each waiting order will then meet its own problem on its next try, rather than waiting forever)*.
   - **Otherwise it schedules the next health check:** `NextHealthCheckAt = now + wait`, where the wait is half the time since `OpenedAt`, kept between `HealthCheckInterval` and `MaxHealthCheckInterval`. That way the wait grows with the outage, with no extra counter ([data model](../../../architecture/data-model.md#dboposstorebreakers)). In the same transaction, it writes the next `HEALTH_CHECK` row.
   - **Both writes are guarded** by `WHERE IsOpen = 1 AND NextHealthCheckAt = @seen`. A redelivered health check then changes nothing and writes no second row.
5. **After it closes,** waiting orders wake at their own spread-out `NextTryAt`. A waking order that finds the breaker still open is rescheduled again. It uses no attempt.

### Setup release

- **When an order completes,** the same transaction releases the store's other parked orders. These are the `REQUIRE_SETUP` orders whose saved POS store is this one, plus those (such as `STORE_NOT_SET_UP`) whose platform store now links to it. Each release does the same three things ([ADR-0003 §8](../../../adr/order-plane/0003-order-plane.md#8-order-statuses)):
  - one guarded `UPDATE … WHERE Status = 'REQUIRE_SETUP'` sets `QUEUED`, clears the reason, resets `AttemptCount` and reads back the released orders;
  - each released order gets a `SETUP_RELEASE` outbox row in the same transaction;
  - after the commit, the processor sends their rows.
- **The daily run** releases the oldest parked order of each platform store. If it completes, the rule above releases the rest.
- The query uses `IX_Orders_RequireSetup`, with the status written as a fixed value ([data model: indexes](../../../architecture/data-model.md#indexes)).

### The outbox sweep

- **A failed send posts a sweep request.** When the outbox sender fails to send a writer's row, it posts a message on the `sweep-requests` queue in the Functions host's own storage account, hidden for 1 minute ([ADR-0003 §5](../../../adr/order-plane/0003-order-plane.md#5-who-sends-outbox-rows)). A failure to post is logged; the row then waits for the next processor run or the daily sweep.
- **`SweepFunction`** is triggered by that queue and calls `SweepService`, which sends every unsent row older than `Sweep:MinimumAge`. If any send fails, it throws. The runtime then retries the request (`visibilityTimeout` 1 minute, `maxDequeueCount` 5 in host.json), and after the last try it moves the request to `sweep-requests-poison` ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-storage-queue-trigger#poison-messages)). The sweep never posts a new request ([ADR-0003](../../../adr/order-plane/0003-order-plane.md#other-alternatives), "Post a new, longer-delayed request").
- **`Sweep:MinimumAge`** (default 10 seconds) leaves a just-written row to its own writer, so the sweep doesn't race the writer's send *(builder's call: a double send is harmless, but it puts two messages on the queue for nothing)*.
- **At the end of each processor run,** after the message is completed, the processor function asks `ProcessingService` to sweep. A failure there is only logged: the message is already settled.
- **The sweep continues the order's trace.** It sends each row under an activity whose parent is the row's `TraceParent` ([data model](../../../architecture/data-model.md#dbooutboxmessages)).
- **The queue client** reads the Functions host's storage connection (`AzureWebJobsStorage`): a connection string locally, and the account name with the app's managed identity in Azure. The app's identity gets **Storage Queue Data Contributor** on the account, which covers sending, the trigger and its poison queue ([Learn](https://learn.microsoft.com/azure/storage/queues/authorize-access-azure-active-directory#assign-azure-roles-for-access-rights)). Messages are Base64-encoded, the trigger's default `messageEncoding` ([Learn](https://learn.microsoft.com/azure/azure-functions/functions-bindings-storage-queue#hostjson-settings)).
- **[Q21](../../../open-questions.md#to-decide), decided:** `QUEUED` doesn't also require that no unsent row is left *(builder's call)*. The sweep sends the row, and an order whose row never goes out shows as Stuck after the margin. The answer goes into the [data model](../../../architecture/data-model.md#dbooutboxmessages), and Q21 is deleted.

### The daily run

`DailyFunction` is a timer trigger, once a day at 19:00 UTC (03:00 in Malaysia, UTC+8) *(builder's call: after the day's orders, before the next day's)*. It runs `DailyService`, which uses one database wake for three jobs, in this order:

1. **The sweep**, as above.
2. **Setup release:** one parked order per platform store.
3. **The daily check** ([ORD-6](../../../product/prd.md#71-order-plane)), which counts:
   - **Stuck orders of any age**, by the [data model](../../../architecture/data-model.md#dboorders)'s rule: `RECEIVED` or `QUEUED` past `QueuedStuckMargin` since `StatusChangedAt`, or `RETRY_SCHEDULED` past `NextTryAt` plus `RetryStuckMargin`.
   - **Each platform store's failure rate for the previous day** (midnight to midnight at `Daily:TimeZoneOffset`, default +08:00, like the portal). The rate is failed orders divided by orders received, where "failed" means `FAILED`, `REJECTED`, `REQUIRE_SETUP` or Stuck *(builder's call: every order that didn't reach the POS, as [S7](../../../product/prd.md#s7) counts them)*. It groups by platform store, not POS store, so orders for a store that isn't set up count too.
   - **When any order is Stuck, or a store's rate is above `FailureRateThreshold` (default 2%),** it sends one `DailyCheckAlertDto` message with the counts to `daily-check-alerts`. It stores nothing and never re-runs anything.

If the sweep fails, the other two jobs still run, and the function throws at the end.

### Alerts

All alerts are metric alerts on the existing `pos-order-relay-alerts` action group. Together with the database's alert, that makes four monitored time series, inside Azure Monitor's free allowance for metric alerts ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)).

| Alert | Metric | Rule |
|---|---|---|
| Orders waiting on retries or a POS that's down | `ScheduledMessages` on `orders` | Minimum above 0 over 5 minutes, checked every minute *(builder's call: "stays high" from ADR-0003 §10 read as "never empty for 5 minutes")* |
| Our own side failing | `DeadletteredMessages` on `orders` | Maximum above 0 over 5 minutes |
| The daily check found something | `ActiveMessages` on `daily-check-alerts` | Maximum above 0 over 5 minutes |

Both metrics exist on Service Bus Basic, per queue ([Learn](https://learn.microsoft.com/azure/azure-monitor/reference/supported-metrics/microsoft-servicebus-namespaces-metrics)). The `daily-check-alerts` queue's messages live 12 hours, so the alert clears by itself. The app's identity gets **Azure Service Bus Data Sender** on that queue only.

### The failure-mode switches

The switches are endpoints on the mock POS, with no screens ([DEMO-2](../../../product/prd.md#76-demo-data-and-failure-modes)). They're protected by the switch key above. They keep their state in memory, so a restart (or F1's sleep) turns them all off.

| What the demo needs | How | Status it produces |
|---|---|---|
| A POS outage | `PUT /switches/pos-outage`: every order call answers 503 | `RETRY_SCHEDULED` (`POS_UNAVAILABLE` once the breaker opens), then `COMPLETED` once switched off |
| An expired POS key | `PUT /switches/expired-key`: every order call answers 401 | `REQUIRE_SETUP` (`POS_KEY_REFUSED`), released once switched off and an order completes |
| A POS error on one order | The item code `ZZERR1`, which already always fails ([M1.9](2026-12-08-m1-9-mock-pos-design.md)) | `FAILED` (`POS_ERROR`) |
| An unmapped item | The item code `ZZBAD1`: the mock's menu check answers 422 | `REJECTED` (`POS_REJECTED`) |
| A paused processor | The Functions setting `AzureWebJobs.ProcessorFunction.Disabled = true` ([Learn](https://learn.microsoft.com/azure/azure-functions/disable-function)), which needs nothing built | Stuck in `QUEUED` |

- **Each switch** takes `{ "on": true }` and, optionally, a `posCustomerId`. With a customer, only that customer's calls are affected. The scenario tests use their own customers, so a switch never breaks a test running alongside. *(Builder's call.)*
- **`GET /switches`** lists what's on.
- **The PRD names "a paused sweep" for Stuck.** Stuck needs an order whose next step never happens, and pausing the processor is the switch that exists already. *(Builder's call; the PRD line is reworded to "a paused processor".)*

### Numbers (configuration, provisional until [Q7](../../../open-questions.md#to-decide))

| Setting | Live default | Scenario tests (AppHost) |
|---|---|---|
| `Processor:AttemptLimit` | 5 | 3 |
| `Processor:FirstRetryDelay` | 1 minute | 2 seconds |
| `Processor:MaxRetryDelay` | 10 minutes | 5 seconds |
| `Processor:BreakerThreshold` | 5 | 5 |
| `Processor:HealthCheckInterval` | 1 minute | 3 seconds |
| `Processor:MaxHealthCheckInterval` | 15 minutes | 10 seconds |
| `Sweep:MinimumAge` | 10 seconds | 2 seconds |
| `Daily:QueuedStuckMargin`, `Daily:RetryStuckMargin` | 10 minutes each, longer than the 45-second lease ([ADR-0003 §8](../../../adr/order-plane/0003-order-plane.md#8-order-statuses)) | unchanged |
| `Daily:FailureRateThreshold` | 0.02 | unchanged |
| `Daily:TimeZoneOffset` | +08:00 | unchanged |

### Where the code goes

Following [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md) and the [order-plane rules](../../../../order-plane/CLAUDE.md):

| Zone | New or changed |
|---|---|
| `Core/Rules/` | `RetrySchedule` (backoff and jitter), `BreakerRules` (which answer is up or down, the health check's wait), `ResultRules` (the attempt limit) |
| `Core/Processing/` | `ProcessingService`: the breaker check, retry rows, breaker updates, release, the end-of-run sweep |
| `Core/Recovery/` | `HealthCheckService`, `SweepService`, `DailyService` |
| `Core/Outbox/` | `OutboxSender`: posts a sweep request on a failed send, and sends every unsent row for the sweep |
| `Core/Ports/` | `IBreakerRepository`, `IRecoveryRepository` (release and the daily check), `ISweepRequests`, `IAlerts` |
| `Adapters/Sql/` | `BreakerRepository`, `RecoveryRepository`, and the outbox repository's sweep query. **No migration.** |
| `Adapters/Queues/` | `StorageSweepRequests` (Queue Storage), `ServiceBusAlerts` |
| `Functions/Recovery/` | `SweepFunction` (queue trigger), `DailyFunction` (timer trigger) |
| `Functions/Processing/` | `ProcessorFunction` sends a `HEALTH_CHECK` message to `HealthCheckService`, and sweeps after settling |
| `simulators/MockPos/` | `FailureSwitches`, the switch endpoints, the `ZZBAD1` menu check |
| `aspire/AppHost/` | Two more local POS customers for the switch tests, the switch key, the `daily-check-alerts` queue, the compressed numbers |
| `infra/` | The two roles, the queue, three alerts, the switch key setting, `secrets.ps1 -Action SwitchKey`; the stale V4 comment ([M1 exit](../../general/specs/2026-12-10-m1-exit-v1-v4-design.md)) |

New packages: `Microsoft.Azure.Functions.Worker.Extensions.Storage.Queues`, `Microsoft.Azure.Functions.Worker.Extensions.Timer`, `Azure.Storage.Queues`, and `Testcontainers.Azurite` for the integration tests ([Q16](../../../open-questions.md#to-decide)).

## Tests

| Level | What |
|---|---|
| Unit | Backoff, jitter bounds, attempt limit, breaker up/down; each new `ProcessingService` branch (breaker open, opening writes one health check, retry row, `FAILED`, release on completion); `HealthCheckService` (closes on any answer, reschedules on 5xx or no answer, ignores a closed breaker); `OutboxSender` posting a sweep request; `SweepService` throwing on a failed send; `DailyService` alerting only when something is found |
| Integration (SQL Server) | The breaker's guarded updates: count, open once, reset, close, reschedule once; release by POS store and by linked platform store; the sweep's unsent-row query and its age limit; the daily check's counts |
| Integration (Azurite, [Q16](../../../open-questions.md#to-decide)) | A sweep request lands on `sweep-requests`, hidden for its delay |
| Integration (Service Bus emulator) | The daily-check alert lands on `daily-check-alerts` |
| Scenario | **S2:** an outage for one customer opens its breaker, orders wait without using up their attempts, and all complete once it's switched off, each in the POS exactly once. **FAILED:** `ZZERR1` fails after the attempt limit. **S5:** `ZZBAD1` is `REJECTED` on the first try. **Setup release:** an expired key parks an order; once switched off, another order completes and releases it. **Sweep:** an order whose row was never sent completes after the next processor run's sweep. **S7 (the check):** a Stuck order makes the daily run send an alert message. |

The alerts themselves fire only in Azure ([PRD §8](../../../product/prd.md#8-acceptance-scenarios)); the live check is in the runbook.

## Docs changed with the code

- [ADR-0003](../../../adr/order-plane/0003-order-plane.md) §5 (the sweep's minimum age), §10 (the daily check's queue and alert; the function-failure alert waits for Q17), revised date.
- [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md): the switches and their key; Azurite in the integration tests; action item 4 done.
- [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md): the alert row counts the time series.
- [Data model](../../../architecture/data-model.md): Q21's answer; the daily check reads `dbo.Orders` until M3.
- [PRD DEMO-2](../../../product/prd.md#76-demo-data-and-failure-modes): "a paused processor".
- [Open questions](../../../open-questions.md): Q3, Q5, Q16, Q21 and Q22 deleted; Q17 gains the function-failure alert.
- A new [runbook](../../../engineering/runbook.md) ([Q22](../../../open-questions.md#to-decide)); the [demo](../../../engineering/demo.md) names the real switches.
