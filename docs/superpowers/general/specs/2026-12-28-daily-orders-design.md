# Daily orders through the live system

- **Requirement:** [DEMO-5](../../../product/prd.md#76-demo-data-and-failure-modes) (new orders every day, and a daily proof that the live system is up).
- **Decided in:** [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md) (what a run may use), [ADR-0025 §4](../../../adr/general/0025-ci-cd-and-deployment.md#4-deploy-only-what-changed) (the workflow), [ADR-0022 §5](../../../adr/order-plane/0022-order-plane-security.md#5-the-simulators-secret) (the secret it reads), [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos) (the stand-ins).
- **Limits:** the owner confirmed both on 2026-12-28.

## Goal

Every morning, each active merchant gets 100 new orders through the real webhook. A green run means the live system took in every order and finished with it. A new merchant with 5 to 10 stores joins every second day, up to 10 merchants.

## Where it runs

| Option | Trade-off | Chosen? |
|---|---|---|
| **A scheduled GitHub Actions workflow** | Sits next to the code, and already signs in to Azure for the deploy and the demo day | **Yes** |
| A Claude scheduled task | Each run is a full Claude session that uses the plan's limits ([docs](https://code.claude.com/docs/en/routines)), for a job that needs no judgement | No |
| A timer in the order plane | Puts demo code in the product, and can't report that the product is down | No |

It runs at 11:45 Malaysia time. GitHub can delay scheduled runs, most often at the start of an hour ([GitHub](https://docs.github.com/actions/using-workflows/events-that-trigger-workflows)).

## One run

1. **Check the limits.** If either check fails, nothing is sent and the run fails with the reason:
   - **Storage:** the relay database's used data space is below 80% of the free 32 GB, which is 25.6 GB. It stops there so there's time to act before the database is full.
   - **Compute:** at least 25,000 of the month's 100,000 free vCore-seconds are left, read from the `free_amount_remaining` metric ([Learn](https://learn.microsoft.com/azure/azure-monitor/reference/supported-metrics/microsoft-sql-servers-databases-metrics)). This goes first, because it doesn't wake the database. Running out stops the live demo until the 1st, so daily orders must never use the last of it.
2. **Set up the active merchants and stores** that are missing.
3. **Send the orders** through the webhook, about 3 a second.
4. **Check the result** in the relay database: every order sent is there, and has reached the status its scenario should end in. It asks every 5 minutes for up to 30 minutes. For an edited order, the POS must hold the newest version. A missing or unfinished order fails the run.

The storage check reads used space, not allocated space, because space freed inside the files is used again ([Learn](https://learn.microsoft.com/azure/azure-sql/database/file-space-manage#understand-types-of-storage-space-for-a-database)):

```sql
SELECT SUM(CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint)) * 8192 AS UsedBytes
FROM   sys.database_files
WHERE  type_desc = 'ROWS';
```

## The merchants

- **A fixed list of 10** in `simulators/GrabOrders`: the three demo merchants, then seven new ones (1045 to 1051) with 5 to 10 stores each.
- **The active count is worked out from the date:** `min(10, 3 + days since the first day / 2)`. Nothing is stored, and a missed run corrects itself the next day. All 10 are active after two weeks.
- **Why a fixed list:** each merchant needs a POS key in Key Vault and a setting on the mock POS ([ADR-0022 §3](../../../adr/order-plane/0022-order-plane-security.md)). The owner creates the seven keys once, before the deploy that adds the settings.
- **Why 10:** compute runs out long before storage does (see [What it uses](#what-it-uses)).
- The demo day keeps its own three merchants. Regenerating it deletes that day's orders at their stores, daily orders included.

## The orders

| Scenario | How many | Ends as |
|---|---|---|
| Normal | the rest of each merchant's 100 | Synced |
| Edited, with an older edit arriving late ([S4](../../../product/prd.md#s4)) | 5 per merchant | Synced, holding the newest edit |
| Sent three times ([S3](../../../product/prd.md#s3)) | 5 per merchant | Synced, once |
| Can't be mapped ([S5](../../../product/prd.md#s5)) | 1 per merchant | Rejected |
| The POS always fails it | 3 a day, at three merchants that change daily | Failed, after its retries |
| Store not set up | 3, on Mondays, on top of the 100s | Setup required |

- **Retrying** shows for a few minutes after a run, because the mock POS also fails some orders at random.
- **Not covered:** Stuck, which needs the processor paused, and a POS outage, which would leave the POS down if a run stopped halfway. The demo day and `demo.ps1 outage` show those.

## Keeping the alerts quiet

Planned failures must not send an e-mail every day, or a real alert gets ignored. Three live settings or limits do that:

- **The daily check's failure-rate threshold goes from 2% to 15%, live only.** At the smallest store, with 10 orders, one planned failure is already 10%. Planned failures are spread over a merchant's stores. This is one of [Q7](../../../open-questions.md)'s provisional numbers.
- **The live mock POS fails 3% of orders at random, instead of 20%.** At 20%, about 200 of 1,000 orders would wait on a retry, and the "orders waiting" alert fires when more than 5 wait for 5 minutes.
- **Only 3 always-failing orders a day**, below that alert's limit.

Mondays are the exception: the store that isn't set up raises the daily check's alert, which proves once a week that the e-mail still works.

## What it uses

Estimates at 10 merchants, or about 1,000 orders a day:

| Limit | A day | A month | Free each month |
|---|---|---|---|
| Storage, at up to 10 KB an order ([data model](../../../architecture/data-model.md)) | 10 MB | 0.3 GB, added each month | 32 GB in all, so 80% is about 7 years away |
| Database compute, awake about 35 minutes at the 0.5 vCore minimum | 1,050 vCore-s | 32,000 | 100,000 |
| Function executions, about 2.5 an order | 2,500 | 75,000 | 250,000 |
| Function memory-time | not estimated | — | 100,000 GB-s |

Compute is the limit to watch, not storage. The database row is a minimum: real load can use more than 0.5 vCore.

## The owner's setup

Once, from the owner's laptop. Until both are done, the scheduled runs fail:

1. Before merging: a POS key for each new merchant, `infra/secrets.ps1 -Action PosKey` for 1045 to 1051.
2. Any time: `infra/secrets.ps1 -Action DailyOrders`, which lets the workflow read the simulator's ID and secret.

## Tests

- **Unit:** the active count by date (first day, day 1, day 2, day 14, day 100), and each merchant's 100 orders by scenario.
- **Integration (Testcontainers SQL):** the storage check reads a size and refuses above the limit; setting up stores twice changes nothing; the result check passes a finished day, and fails on a missing order and on an unfinished one.
- **Live:** one manual run, as soon as the owner's setup is done.

## To verify during the build

- `free_amount_remaining` still returns a recent value while the database is paused. If there's no value, the run goes on, because the alert at 10% still guards the allowance.
- The function memory-time and database compute used after the first full week, before all 10 merchants are active. If either would pass 60% of its free amount in a month, lower the cap.
- Whether GitHub switches off schedules in a public repository after a quiet period, and how the owner is told.
- No alert e-mail arrives from an ordinary day.
