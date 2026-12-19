# M5: the Grab simulator and the outage demo script

- **Milestone:** [M5 Demo ready](../../../product/prd.md#phase-1-milestones), second of three PRs: the [demo day](2026-12-17-m5-demo-day-design.md), then this one, then the README.
- **Requirements:** [DEMO-4](../../../product/prd.md#76-demo-data-and-failure-modes) (a demo script built on the scenarios), [SM-2](../../../product/prd.md#9-success-metrics) (the demo tally: 0 lost, 0 duplicated).
- **Decided in:** [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos) (the simulator), [ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) and [§5](../../../adr/order-plane/0022-order-plane-security.md#5-the-simulators-secret) (the warm-up and the simulator's secret), [ADR-0008](../../../adr/general/0008-zero-cost-hosting.md) (the warm-up), [ADR-0024](../../../adr/general/0024-monorepo-layout.md) (where it lives), [demo.md](../../../engineering/demo.md#the-outage-script) (the story).
- **Decisions:** the owner asked Claude to settle every question from the ADRs and the PRD. Calls the documents didn't settle are marked *Claude's call*.

## Goal

Anyone can run one Grab scenario at a time, in any order, against the local stack or Azure. `demo.ps1 outage` runs the whole outage story in order and ends with a tally that shows nothing was lost or duplicated.

## Approaches

| Approach | Trade-off | Chosen? |
|---|---|---|
| **A console tool with one command per scenario, and a PowerShell script that tells the story** | What [ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos) decided. Works on any OS, locally and on Azure, with nothing new to learn. | **Yes** |
| A WPF window with a button per scenario | Builds only on Windows, while CI builds the solution on Ubuntu. Adds XAML for a tool that's never deployed. ADR-0021 says "no UI". | No |
| Buttons in the Aspire dashboard (custom resource commands) | One click each, but the dashboard only exists while `aspire run` runs, so Azure would still need the console. | No |

## The two pieces

- **`simulators/GrabSimulator`** plays Grab: one command per scenario, run in any order.
- **`simulators/demo.ps1`** tells the story: it runs the commands in [demo.md](../../../engineering/demo.md#the-outage-script)'s order and says what each step shows.

| Command | What it sends | Proves |
|---|---|---|
| `ready` | Calls `/health/ready` until it answers 200, which wakes the free-tier database | — |
| `burst [count]` | A lunch rush, 10 orders by default, each with its reply time | [S1](../../../product/prd.md#s1) |
| `resend` | One new order, sent three times | [S3](../../../product/prd.md#s3) |
| `edit` | A new order, an edit to 2 cups, an edit to 3 cups, then the 2-cup edit again | [S4](../../../product/prd.md#s4) |
| `invalid` | An order with an add-on, which the processor can't map | [S5](../../../product/prd.md#s5) |
| `pos-error [count]` | Orders with item `ZZERR1`, which the mock POS always fails, so they end `FAILED`; 3 by default | — |
| `pos-outage on` / `off` | Turns the mock POS's outage switch on or off for customer 1042 | [S2](../../../product/prd.md#s2) |
| `tally` | Checks every order the simulator sent at the mock POS | [SM-2](../../../product/prd.md#9-success-metrics) |
| `clear` | Starts a new record | — |

- **The orders** go to the two Kopi Kita stores (customer 1042), with items from their menu and made-up Malaysian customers. `GrabSimulator__Stores` sends to any other demo store instead; every demo merchant has a POS key, locally and live ([demo day](2026-12-17-m5-demo-day-design.md#the-merchants-and-stores)). The tally holds only Kopi Kita's key, so it checks Kopi Kita's orders.
- *Claude's call:* **the demo store list moves from `simulators/DemoData` to `simulators/GrabOrders`**, so the simulator and the demo day use one list. GrabOrders is already the library both reference ([CLAUDE.md](../../../../CLAUDE.md#rules), rule 4).
- **A `.http` file** next to the simulator sends one order by hand against the local stack ([ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md#stand-ins-for-grab-and-the-pos)).

## Local and Azure

| | Local (the default) | Azure (`-Target Azure`) |
|---|---|---|
| Addresses | `localhost`, the ports in each app's launch settings | Looked up by `demo.ps1` with the presenter's `az login` |
| Grab's client ID and secret | The AppHost's local client | `Simulator--ClientId` and `Simulator--ClientSecret` in Key Vault ([ADR-0022 §5](../../../adr/order-plane/0022-order-plane-security.md#5-the-simulators-secret)) |
| The POS key and the switch key | The AppHost's local keys | `PosKeys--1042` and `MockPos--SwitchKey` in Key Vault |
| The warm-up's admin token | Signed with the AppHost's local admin key, as the portal does in Development | An Entra token for the admin API, from `az` |

- **Local needs no setup.** The simulator reads the AppHost's `appsettings.json`, linked into its build, so the local keys keep one home.
- *Claude's call:* **nothing about Azure is committed.** The deploy keeps the tenant and subscription IDs as secrets so public logs hide them, so `demo.ps1` finds the addresses and reads the secrets at run time and hands them to the simulator. Only someone with access to the Key Vault can run against Azure.
- **One scenario on Azure** goes through the same lookup: `demo.ps1 burst -Target Azure` runs the simulator's `burst` there. Locally, the simulator can be run directly.
- **Locally, the Kopi Kita stores exist once the demo day has been written:** press Start on `demo-data` in the Aspire dashboard first. Without it the orders wait for setup.

## The warm-up: `/health/ready`

[ADR-0008](../../../adr/general/0008-zero-cost-hosting.md) and [ADR-0022 §4](../../../adr/order-plane/0022-order-plane-security.md#4-ops-app-and-owners-laptop--admin-endpoints-and-healthready) plan it; this PR builds it.

- **An admin function:** `GET /health/ready`, behind the admin door's token and `Orders.Admin` check, like the re-run.
- It opens a connection to the relay database and answers 200 when the database answers, or 503 when it doesn't. A paused free database wakes within about a minute.
- The simulator's `ready` asks every 5 seconds for up to 2 minutes.

## The tally

- **The simulator records every order it sends**, with what should become of it: in the POS, or kept out (the invalid order and the `ZZERR1` orders). Each run of `demo.ps1 outage` gets its own record. Single commands share one record per target, and `tally` names its file.
- *Claude's call:* **`clear` starts a new record.** The mock POS keeps its orders in memory, so after the stack restarts an old record's orders would show as lost.
- **`tally` asks the mock POS for each recorded order** (`GET /orders/{orderID}` with customer 1042's key). It waits until every order that should be in the POS is there, or until time runs out: 3 minutes locally, 20 on Azure, where retries and health checks are minutes apart. Then it prints:

```
Orders sent:   21 (27 webhooks, counting resends and edits)
In the POS:    17 of 17, each once; edited orders hold their newest edit
Kept out:      4 on purpose (1 invalid, 3 POS error): the ops page shows each with its reason
Lost:          0
```

- **Lost** means an order that should be in the POS still isn't when time runs out. The tally ends with an error when anything is lost, or when a kept-out order turns up in the POS.
- **Duplicates can't hide:** the mock POS answers 409 to a second order with the same ID ([M1.9 design](../../order-plane/specs/2026-12-08-m1-9-mock-pos-design.md)), and the tally checks that edits hold the newest quantity.
- *Claude's call:* **the tally reads the mock POS, not the relay database or the portal.** The live database only lets in Azure and the workflows' short-lived firewall rules, and the portal needs a browser sign-in. So the tally doesn't read reasons: step 8 shows them on the ops page.

## The outage story

`demo.ps1 outage` follows [demo.md](../../../engineering/demo.md#the-outage-script) step by step.

- *Claude's call:* **it pauses twice:**
  - before switching the POS back on, so the presenter picks how long the outage lasts (on Azure the orders-waiting alert takes about 5 minutes);
  - at steps 8–9, which happen by hand on the ops page.
- **Step 9 re-runs a whole cause of `FAILED` orders.** The seeded lunchtime POS errors ([DEMO-3](../../../product/prd.md#76-demo-data-and-failure-modes)) recover. The `ZZERR1` orders fail again, because the POS still refuses them, so they stay kept out with their reason.
- **On Azure the timing is real:** an order uses its 5 tries over about 15 minutes before it's `FAILED`, and waiting orders drain within the health check's interval, at most 15 minutes. The seeded failures are there to re-run in the meantime.

## Tests

- **Scenario tests** ([ADR-0021](../../../adr/order-plane/0021-order-plane-testing.md)): `/health/ready` answers 200 with an admin token, and 401 without one.
- **The simulator has no automated tests:** the owner's call. The scenarios it sends are already proven by the S1–S5 scenario tests, and the simulator is a demo tool that's never deployed.
- **By hand:** `demo.ps1 outage` against the local stack, start to finish, ending in a clean tally.

## Not in this PR

- The recording and the README (the third M5 PR).
- A live run against Azure: `/health/ready` reaches Azure with the deploy after merge.
- Reading each kept-out order's reason in the tally: the ops page shows it.
