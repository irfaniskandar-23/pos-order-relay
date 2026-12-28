# Daily orders: implementation plan

**Goal:** a scheduled workflow that checks the free limits, then sends 100 orders per active merchant through the live webhook and proves each one finished.

**Architecture:** the database steps join `simulators/DemoData`, which already writes to the relay database. The sending joins `simulators/GrabSimulator`, which already plays Grab. The merchant list goes in `simulators/GrabOrders`, which both reference. A new workflow, `daily-orders.yml`, runs them in order.

**Spec:** [daily orders through the live system](../specs/2026-12-28-daily-orders-design.md)

## Global constraints

- [Code style](../../../../.claude/rules/code-style.md) and [comments](../../../../.claude/rules/comments.md).
- No new projects and no new packages.
- Nothing about Azure is committed: the workflow looks up addresses and reads secrets at run time, and masks them in the public logs.

**One pull request:** the owner asked for the whole of it at once on 2026-12-28, so the three parts below are separate commits in one PR.

## Part 1: the merchants and the limit checks

- [x] **The list:** `DailyMerchants` in `GrabOrders`, with the seven new merchants, their stores with fixed IDs, and `ActiveOn(DateOnly firstDay, DateOnly today)`. `DemoStores.SetUp` stays as it is, so the demo day doesn't change.
- [x] **The storage check:** `DemoData check-storage` exits 1, with used and allowed GB in the message, at 80% of 32 GB or more.
- [x] **The setup:** `DemoData add-stores --first-day <date>`, sharing the store SQL in `DemoDaySeeder`. With no command, `DemoData` still writes the demo day.
- [x] **Azure:** in `infra/main.bicep`, the seven `PosKeys__` settings, the live mock POS odds (97, 2, 1) and `Daily__FailureRateThreshold` (0.15).
- [x] Unit and integration tests from the spec.
- [ ] **Owner, before merging:** run `./infra/secrets.ps1 -Action PosKey -PosCustomerId <n>` for 1045 to 1051. App Service caches a failed secret read for 24 hours, so the keys come first.

## Part 2: sending and checking

- [x] **Sending:** `GrabSimulator daily --first-day <date>` sends the day's mix at about 3 orders a second and records each order with the status it should end in. `ScenarioOrders` takes the store and its menu instead of always using Kopi Kita's.
- [x] **Slow starts:** a send that times out or gets a 5xx is tried again up to 3 times, as Grab does. The order's ID stays the same, so it's still saved once.
- [x] **Checking:** `DemoData check-orders --record <file>` compares the record with `dbo.Orders`, and lists each missing or unfinished order.
- [x] Unit and integration tests from the spec, then one run against a stand-in web server.

## Part 3: the workflow

- [x] **The secret:** `infra/secrets.ps1 -Action DailyOrders` gives the deployer *Key Vault Secrets User* on `Simulator--ClientId` and `Simulator--ClientSecret` only. The owner runs it once.
- [x] **`daily-orders.yml`**, scheduled at `17 0 * * *` (UTC) and with a manual button: the compute check, the firewall rule (its own name), `check-storage`, `add-stores`, `daily`, `check-orders`, then the firewall rule removed even when a step fails. It never runs at the same time as "Regenerate demo data", which would delete the orders being checked.
- [ ] **Owner:** one manual run on `main`. Read the results on the ops page.
- [ ] After a week, record the measured use in the spec's table and settle the cap.

## Review focus

1. A run that stops halfway must still remove its firewall rule.
2. Above the storage limit, no merchant is added and no order is sent.
3. A manual run on the same day adds another set of orders, and never fails on the first set.
4. No secret or host name shows in the public logs.
