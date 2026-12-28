# PRD: POS Order Relay

| | |
|---|---|
| **Status** | Draft 4, for review |
| **Date** | 2026-11-30 |
| **Owner** | Project owner (product and engineering) |
| **Input** | [Discovery document](discovery.md) |
| **Decides** | What gets built, for whom, in which phase, and what "done" means |
| **Doesn't decide** | How it's built: that's the [architecture](../architecture/architecture.md) and the [ADRs](../adr/README.md) |

## 1. Summary

Restaurants that use our POS take orders from delivery platforms such as GrabFood. When the integration between them fails, it fails **silently**:
- nobody is alerted;
- support can't see why;
- merchants reconcile by hand;
- every question lands on one engineer.

**Phase 1** builds two products:

1. **The order plane** gets every order into the POS exactly once, recovers from POS outages by itself, and records why any order didn't make it.
2. **The ops portal** is one page where support sees every order, why it failed and what to do next. An engineer can also **re-run** failed orders there, with one confirmed and audited action.

An **AI support assistant** comes in **Phase 2** ([§10](#10-release-plan)). Nothing in Phase 1 depends on it.

Everything runs live on Azure free tiers for about $0 a month. GrabFood is simulated from its public API documentation, and the POS is a mock.

## 2. Problem statement

**Who is affected, and how often.** Every day, IT support agents and integration engineers deal with orders that left the delivery platform but never reached the POS.
- In the [discovery document](discovery.md#a2), a platform recorded 2,000 orders in a day while the POS captured 500. Nobody could say which orders were missing, or why.
- Merchants reconcile platform reports against the POS by hand, every day.
- Every unanswered question escalates to the one engineer who knows the integration.

**The cost of not solving it.** Lost revenue, merchants' trust worn down by unexplained mismatches, and an engineering team pulled off its roadmap by interruptions.

### Problems from discovery

| ID | Problem | Phase 1 answer |
|---|---|---|
| [A1](discovery.md#a1) | Each platform has its own setup procedure, and routine setups escalate to engineers | Partly. Orders for a store with incomplete setup wait as `REQUIRE_SETUP` with the reason, and flow by themselves once it's fixed. A setup checklist comes later. |
| [A2](discovery.md#a2) | Silent failures: nobody knows which orders are missing, or why | Every order has a status and a reason, and the ops portal shows them |
| [A3](discovery.md#a3) | Merchants reconcile by hand every day | The portal counts each store's orders for any day, and a daily check alerts on stuck or failing orders |
| [B1](discovery.md#b1) | One engineer is a single point of failure | Support answers "what happened to order X?" alone, and escalates to an engineer with the order's payload |
| [B2](discovery.md#b2) | Documentation is scattered and engineering-only | Partly. The error catalog explains every failure in plain language. A knowledge base comes with the Phase 2 assistant. |
| [B3](discovery.md#b3) | Fragile code, silent regressions, manual tests and manual releases | The order plane's design, automated tests and CI/CD |

### Failure modes the order plane must remove

These are common when such integrations are built under delivery pressure.

| ID | Failure mode | What it looks like |
|---|---|---|
| <a id="p1"></a>P1 | An outage becomes a pile-up, then a dead end | While the POS is down, messages retry until the queue gives up and dead-letters them. Recovery means exporting messages and running scripts. |
| <a id="p2"></a>P2 | Bad data wastes retries | An invalid order is retried like a valid one, then lands in the dead-letter queue mixed with good orders |
| <a id="p3"></a>P3 | Nobody knows until a customer complains | No alert fires when processing stops |
| <a id="p4"></a>P4 | No answer to "what happened to order X?" | Finding the cause means pulling messages off the queue by hand |
| <a id="p5"></a>P5 | Duplicate orders | "Check, then create" lets two close retries both create the order |
| <a id="p6"></a>P6 | Testing needs a real cloud queue | Developers test against shared cloud queues, and local traffic leaks into real ones |

How each one is removed is in [ADR-0003](../adr/order-plane/0003-order-plane.md) (P1–P5) and [ADR-0009](../adr/general/0009-local-development.md) (P6).

## 3. Users and personas

| Persona | Phase 1? | Needs |
|---|---|---|
| **IT support agent** (primary) | ✅ | See what happened to an order or a store, in plain language, and escalate with evidence when an engineer is needed |
| **Integration engineer** (admin) | ✅ | Re-run failed orders safely, get alerted before merchants complain, and receive full evidence on escalation |
| **Portfolio reviewer** | ✅ | Sign in and explore a populated demo within 2 minutes, read-only |
| **F&B merchant** | Later | See their own orders without calling support |

In Phase 1 only the owner is admin, and nobody holds the support role yet, so reviewers play support ([ADR-0023 §2](../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)).

**Glossary**

| Term | Meaning |
|---|---|
| Platform | A delivery platform: GrabFood now, foodpanda and ShopeeFood later. Its short code (`grab`) is used everywhere in the system. |
| Merchant | A restaurant business. It's one POS customer, with one or more stores. |
| Store | One outlet. It has a POS store ID, plus one store ID on each platform it sells on. |
| Order key | Platform plus the platform's order ID, for example `grab:123-CYNKLPCVRN5` |
| Status, Stuck | The seven order statuses and the derived Stuck state ([ADR-0003 §8](../adr/order-plane/0003-order-plane.md#8-order-statuses)) |
| Re-run | Sending a failed order to the POS again, from its stored payload |

## 4. Goals

| ID | Goal | Kind | Measured by |
|---|---|---|---|
| G1 | **No silent failure.** Every order we receive is accounted for within 24 hours: it's in the POS, or it's failed, waiting or stuck, with a reason and a next step. | User | [SM-2](#9-success-metrics), [S7](#s7) |
| G2 | **Support answers alone.** "What happened to order X?" or "How is store Y today?" takes under 2 minutes, with no SQL and no engineer. | User | [SM-3](#9-success-metrics) |
| G3 | **Safe recovery.** Engineers re-run failed orders from the portal, one at a time or a whole cause at once. Every re-run is confirmed and audited, and no scripts are needed. | User | [S8](#s8) |
| G4 | **Outages clear by themselves.** POS outages and setup gaps resolve without anyone stepping in. Only orders that are actually broken reach an engineer. | Business | [S2](#s2) |
| G5 | **Free to run, always live.** The system stays verifiable at any time for $0 a month. | Business | [SM-6](#9-success-metrics) |

## 5. Non-goals and guardrails

**Non-goals for Phase 1**

| Non-goal | Why it's out of scope |
|---|---|
| The AI support assistant | It's Phase 2, and it builds on Phase 1's data and queries |
| Finding orders the platform never sent us | It needs each platform's order-list API. The portal's "last order received" time is the visible hint when orders stop arriving. |
| Re-running `FAILED` or `REJECTED` orders automatically | It can loop on a permanent failure. A re-run is a person's decision. |
| Pages that update by themselves | Polling would use up the free database's wake allowance. Pages load when they're opened or refreshed. |
| Merchant self-service, menu mapping, payments, a consumer app, auto-cancelling late orders | These are separate product areas. Self-service also needs each merchant's data kept apart. |
| Real Grab or foodpanda connections | Both are simulated from public documentation |

**Guardrails: Phase 1 has failed if any of these is true**

- An order disappears without an alert or a record.
- Recovery needs someone to write a script.
- The demo only shows the happy path.
- The author can't explain the code.
- Stopping or breaking the ops portal affects order ingestion.
- A reviewer sees customer personal data.
- The Azure bill rises above $0.

## 6. User stories

**IT support agent**

- **US-1.** As a support agent, I want to find an order by its short order number, platform order ID or POS order number, so that I can tell a merchant what happened to it without asking an engineer. *(OPS-2, OPS-5)*
- **US-2.** As a support agent, I want today's orders for a merchant, or one of its stores, grouped into Sending, Retrying, Synced and Needs attention, so that I can see at a glance whether a merchant has a problem. *(OPS-2, OPS-3)*
- **US-3.** As a support agent, I want every failure explained in business language, with who can fix it, so that I know whether to act, tell the merchant, or escalate. *(CAT-1, OPS-5)*
- **US-4.** As a support agent, I want to copy an order's payload, so that I can paste it into an escalation. *(OPS-7)*
- **US-5.** As a support agent, I want orders for a store that isn't fully set up to wait rather than fail, so that finishing the setup is enough to deliver them. *(ORD-3, ORD-8)*
- **US-6.** As a support agent, when a period has no orders, I want to be told and pointed to the latest day that has orders, so that I don't mistake an empty page for an outage. *(OPS-4)*

**Integration engineer (admin)**

- **US-7.** As an engineer, I want POS outages to clear by themselves, so that I'm involved only when an order is actually broken. *(ORD-3)*
- **US-8.** As an engineer, I want an alert when processing stalls or failures rise, so that I hear about it before a merchant complains. *(ORD-6, ORD-7)*
- **US-9.** As an engineer, I want to re-run every order that failed for one cause in one confirmed action, so that recovering from an incident needs no scripts. *(RUN-2)*
- **US-10.** As an engineer, I want every re-run recorded with who, what and when, so that I can show what was done to an order. *(RUN-3)*
- **US-11.** As an engineer, I want to run the whole system on my laptop with throwaway queues and databases, so that I never test against shared cloud resources. *(NFR-7)*

**Portfolio reviewer**

- **US-12.** As a reviewer, I want to sign in with a Microsoft account and explore a populated demo within 2 minutes, so that I can judge the work without setting anything up. *(ACC-1, DEMO-1)*
- **US-13.** As a reviewer, I want customer personal data masked, so that the demo shows the privacy policy working. *(OPS-8)*

## 7. Requirements

**P0** means Phase 1 can't ship without it. **P1** is planned for Phase 1, but the core works without it, so it's cut first if time runs short. **P2**, future considerations, are listed in [§10](#10-release-plan). Acceptance scenarios S1–S10 are in [§8](#8-acceptance-scenarios).

### 7.1 Order plane

| ID | Pri | Requirement | Acceptance |
|---|---|---|---|
| ORD-1 | P0 | **Ingest.** WHEN a valid order webhook arrives, THE SYSTEM SHALL reply 2xx within 10 seconds once the order is saved, and create exactly one POS order. An unreadable body gets 400. | [S1](#s1) |
| ORD-2 | P0 | **No duplicates.** Resends, repeated edits, late retries of older edits, and two messages for one order arriving together never create a second POS order, and never leave the POS holding an older version. | [S3](#s3), [S4](#s4) |
| ORD-3 | P0 | **Recovers by itself.** Temporary POS failures retry on a short schedule. A per-store circuit breaker waits out POS outages without using attempts. Orders for a store with incomplete setup wait as `REQUIRE_SETUP` and are released automatically once it's fixed. | [S2](#s2) |
| ORD-4 | P0 | **Every failure has a reason.** Invalid orders are `REJECTED` on the first attempt. Orders that use up their attempts are `FAILED`. Every failure carries an error-catalog code. | [S5](#s5) |
| ORD-5 | P0 | **Re-run endpoint.** An admin endpoint takes a list of orders and re-runs those still `FAILED` or `REJECTED`, from the stored raw payload. It reports each order as queued (with its re-run number) or skipped (with the reason). | [S8](#s8) |
| ORD-6 | P0 | **Daily check.** Once a day, sharing the daily sweep's database wake, THE SYSTEM SHALL count Stuck orders and the failure rate per store for the previous day. WHEN any order is Stuck, or a store's failure rate is above the threshold (default 2%), THE SYSTEM SHALL raise an alert. It stores nothing and never re-runs an order. A failed check fires the function-failure alert. | [S7](#s7) |
| ORD-7 | P0 | **Real-time alerts.** Free metric alerts fire within about 5 minutes for orders waiting on retries, for dead-lettered messages and for function failures. | [S2](#s2) |
| ORD-8 | P0 | **Store setup.** An admin endpoint saves a store's outlet setting (platform store ID → POS store and POS customer) and a POS customer's key. Saving setup releases the parked orders it fixes. | Given `REQUIRE_SETUP` orders for a store, when its setup is saved, then they become `QUEUED` and reach the POS without a re-run. |

### 7.2 Ops portal page

One page: a filtered, paginated table of orders, with summary cards on top and a side panel for one order. Every screen, including the landing page, waking up, errors and no access, is in the [screens spec](../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md). *(The names and numbers in the sketch are made up.)*

```
Order Relay · Ops               Malaysia time (UTC+8) · v1.4.2 · name@example.com Reviewer ▾
Last order received 1:02 PM · Last processed 1:02 PM · POS down at 1 store · Counted at 1:05 PM [Refresh]
Orders  Today, Sunday 14 December 2026                                   [All merchants ▾]
┌All orders 120┐ ┌Sending 0┐┌Retrying 2┐┌Synced 112┐┌Needs attention 6 (1 stuck)┐
                                                    │ Kopitiam Bangsar 5 · Nasi PJ 1 │
[Search order no. or ID ___] [Today ▾] [All platforms ▾] [Store ▾] [Status ▾] [Reason ▾]
 Status  Platform  Order no.  Store             Received  Reason     │┌ GF-1043 ─────────── ✕┐
 Failed  GrabFood  GF-1043    Kopitiam Bangsar  12:41 PM  POS kept…  ││ ✓ 12:41 PM Received  │
 Failed  GrabFood  GF-1051    Kopitiam Bangsar  12:44 PM  POS kept…  ││ ✗ Try 3: POS error   │
                    ‹ 1 2 › 10 per page                              ││ ▶ Safe to re-run     │
 [Re-run all 5 matching]*                                            ││ [Copy payload]       │
 * admin only                                                        ││ [Re-run]*            │
```

| ID | Pri | Requirement | Acceptance |
|---|---|---|---|
| OPS-1 | P0 | **One page, loaded on demand.** Sign-in is required. The header shows the deployed version. A system strip shows the last order received, the last order processed, how many stores' POS is down (breaker open), and "Counted at HH:MM" with a Refresh button. THE SYSTEM SHALL NOT refresh by itself. | Given the page is open, when no one clicks Refresh, then no request is sent. |
| OPS-2 | P0 | **Filters:** search by short order number, platform order ID or POS order number (a short number repeats across merchants, stores and days, so it's searched in the chosen merchant, store and period only) · merchant (one POS customer), chosen at the top of the page, or one of its stores · platform · time (last hour, today, yesterday, last 7 days, or a chosen date) · status (the seven statuses plus Stuck) · reason (catalog code). An order whose platform store isn't set up yet belongs to no merchant, so the merchant filter has a **Not set up** group that lists such orders by the platform's store ID. An order stays with the merchant it was processed for, even if its store moves to another merchant later. Filters are kept in the URL, so a view can be shared as a link. The time zone is one portal-wide setting, UTC+8 by default, and decides which orders belong to "today". | Given a filtered URL, when it's opened in another browser, then the same view loads. Given an order for a store that isn't set up, it's listed under Not set up and under no merchant. |
| OPS-3 | P0 | **Summary cards** for the chosen time and merchant or store, in the order an order moves: `All orders = Sending + Retrying + Synced + Needs attention`. No order is in two groups, so the cards always add up. The API calls All orders `received` and Sending `processing`; the page shows the plain words, because "received" and "processed" already mean other things on the page. **Needs attention** is `FAILED`, `REJECTED`, `REQUIRE_SETUP` and Stuck, with the Stuck count in red. Under it are the stores with the most orders needing attention. Clicking a card or a store sets the filter. | Given any period, the four groups sum to All orders, and every merchant's All orders plus Not set up's sum to the unfiltered All orders. |
| OPS-4 | P0 | **Table.** Paginated on the server: 10, 25 or 50 rows per page, 10 by default. Columns: status, platform, short order number, platform order ID, store, time received, and reason (the catalog's title). Times are 12-hour, Malaysia time. WHEN the chosen period has no orders, THE SYSTEM SHALL say so and link to the latest day that has orders. | Given an empty period, the page names the latest day with orders. |
| OPS-5 | P0 | **Order panel.** Clicking a row opens a side panel, and the URL gains `?order=` with the platform and its order ID, for example `?order=grab/123-CYNKLPCVRN5`. It opens with the order's status, its reason, and whether the reason came from the POS or the relay. Then comes its journey, oldest first: received, each attempt (time, result, reason, how long the POS call took), each edit as a new version, and each re-run ("by an admin" for reviewers). While the order is still moving, it shows the next step ("Attempt 2 scheduled 1:05:10 PM", "On hold: the POS is down, so sending is paused"). When a person must act, the catalog's explanation, the recommended action, who can fix it and whether a re-run helps come first. A Technical details switch shows the queued messages, and the HTTP status, milliseconds and raw error under each attempt. | [S6](#s6) |
| OPS-7 | P1 | **Copy payload** copies what the person can see: raw for admins, masked for everyone else. | [S9](#s9) |
| OPS-8 | P0 | **Masking.** Customer personal data (name, phone, address, free-text notes) is masked on the server before it reaches a reviewer's browser. Each platform has a list of the fields that are **safe** to show, and every other field is masked as `[masked: N chars]`, so a field the platform adds later is masked by default. | [S9](#s9) |
| OPS-9 | P1 | **Light and dark mode.** A moon button in the header switches between light and dark with one click. The page starts light, and remembers the choice in that browser ([dark mode spec](../superpowers/ops-portal/specs/2026-12-18-dark-mode-design.md)). | Given dark mode is on, when the page is reloaded, then it opens dark with no light flash. |

### 7.3 Re-run

| ID | Pri | Requirement | Acceptance |
|---|---|---|---|
| RUN-1 | P0 | **One order.** Admins see a Re-run button on `FAILED` and `REJECTED` orders. For a `REJECTED` order, the confirmation shows the catalog's "fix this first" step, because a re-run repeats the failure until the cause is fixed. | Given a reviewer, the button isn't shown. Given an admin, it is. |
| RUN-2 | P0 | **A whole cause.** WHEN the filter is one re-runnable status plus one cause, admins see "Re-run all N matching". N counts every matching order, not just the current page. The server fixes the exact order IDs before the confirmation, which shows the count, the cause, and whether a re-run helps. WHEN the admin confirms, THE SYSTEM SHALL re-run exactly those orders and report how many were queued and how many skipped. | [S8](#s8) |
| RUN-3 | P0 | **Audit.** Every re-run writes one audit entry per order: who, role, what, when, the outcome and the re-run number, even when the call fails. | [S8](#s8) |
| RUN-4 | P0 | **Never re-run** a Stuck order (part of the system has stalled, so escalate instead) or a `REQUIRE_SETUP` order (it's released automatically once setup is fixed). | Given a Stuck or `REQUIRE_SETUP` order, no re-run is offered, and the endpoint skips it. |

### 7.4 Access and roles

| ID | Pri | Requirement | Acceptance |
|---|---|---|---|
| ACC-1 | P0 | **Sign in with a Microsoft account**, open to any Microsoft account for now. The browser holds only a session cookie, never a token. Anonymous visitors see only a landing page, which shows no order data. Signed-in people can sign out from the account menu. | Given an anonymous visitor, no API returns order data. |
| ACC-2 | P0 | **Three roles.** **Reviewer** is the default for anyone who signs in: read-only, with personal data masked. **Support** is kept for later and nobody holds it in Phase 1; it also sees masked data. **Admin** also sees unmasked data and can re-run orders, and only the owner holds it in Phase 1. Roles are matched on the provider's user ID, never on e-mail. | Given a reviewer, every payload is masked and no re-run is possible. |
| ACC-3 | P0 | **Only synthetic data.** All merchants and orders are seeded or simulated. No real customer data exists anywhere in the system. | — |

### 7.5 Error catalog

| ID | Pri | Requirement | Acceptance |
|---|---|---|---|
| CAT-1 | P0 | **A version-controlled catalog file** maps every failure code to a business title, a plain explanation, likely causes, who can fix it (support, merchant or engineering), whether a re-run helps (re-run now, fix first, or escalate), the recommended action, and the statuses it can explain, so the reason filter only offers reasons that fit the picked status. | Every code shown in the portal has an entry. |
| CAT-2 | P0 | An unknown code shows as "Unclassified: escalate" and is counted, because it marks a gap in the catalog. | — |
| CAT-3 | P0 | A CI test fails if the code can produce a failure code that isn't in the catalog. | — |

### 7.6 Demo data and failure modes

| ID | Pri | Requirement | Acceptance |
|---|---|---|---|
| DEMO-1 | P0 | **Seeded data:** three demo merchants with five stores and a realistic day of orders covering every status, so a reviewer sees a populated page without running anything. The admin can regenerate it. | Given a fresh deploy, every status appears on the page. |
| DEMO-2 | P0 | **Failure-mode switches**, as admin endpoints with no screens: a POS outage (orders wait and drain by themselves), a POS error on one order (`FAILED`), an expired POS key (`REQUIRE_SETUP`), an unmapped item (`REJECTED`), and a paused processor (Stuck). Some need no endpoint: an item code picks the one order, and the Functions setting that disables a function pauses the processor ([M2](../superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#the-failure-mode-switches)). Retry and breaker timings are configuration, so the demo compresses minutes into seconds. | Each switch produces its status in a scenario test. |
| DEMO-3 | P1 | **An incident with one cause**, such as a burst of POS errors at lunchtime, so grouping by cause and bulk re-run can be shown | — |
| DEMO-4 | P0 | **A demo script** built on the scenarios ([demo.md](../engineering/demo.md)). Every step except the alert e-mail is also an automated test. | — |
| DEMO-5 | P1 | **Daily orders:** every day, 100 new orders for each active merchant go through the live webhook, covering the scenarios that need no switch. A new merchant with 5 to 10 stores joins every second day, up to 10 merchants. Nothing is sent when a free limit is close ([design](../superpowers/general/specs/2026-12-28-daily-orders-design.md)). | A green run means every order sent that day was received and finished. |

### 7.7 Non-functional requirements

| ID | Pri | Area | Requirement |
|---|---|---|---|
| NFR-1 | P0 | Reliability | Scenarios S1–S6 pass while the ops portal is stopped ([S10](#s10)). |
| NFR-2 | P0 | Performance | When everything is awake, the webhook acknowledges within 10 seconds and the page loads in 3 seconds or less. After an idle period, App Service and SQL both have to wake, which can take 60–90 seconds, and the page shows a "waking up" state. |
| NFR-3 | P0 | Security | Managed identity for every Azure hop, and secrets in Key Vault. The ops portal can only read the relay database's `ops` views, and it changes orders only through the order plane's admin endpoint. State-changing requests are same-origin POSTs only ([ADR-0010](../adr/general/0010-security-boundaries.md), [ADR-0023](../adr/ops-portal/0023-ops-portal-security.md)). |
| NFR-4 | P0 | Privacy | Masking as in OPS-8, with its own tests |
| NFR-5 | P0 | Cost | The Azure bill stays at $0, with the $1 budget alert ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)) |
| NFR-6 | P0 | Observability | Every order's journey can be traced end to end across both apps ([architecture §8](../architecture/architecture.md#8-observability)) |
| NFR-7 | P0 | Maintainability | Unit, integration and scenario tests, plus component tests for the page, running locally and in CI with no shared cloud resources ([ADR-0009](../adr/general/0009-local-development.md), [ADR-0021](../adr/order-plane/0021-order-plane-testing.md)). Every pull request follows the [AI development lifecycle](../process/ai-development-lifecycle.md). |
| NFR-8 | P1 | Accessibility | The page meets WCAG 2.2 AA in light and dark mode: keyboard navigation, contrast and labels |

## 8. Acceptance scenarios

Each scenario is written in EARS style ("WHEN … THE SYSTEM SHALL …"), so it becomes an automated test directly, named after its ID. The [demo](../engineering/demo.md) is built from the same scenarios. CI proves every scenario except the alert parts of S2 and S7, which can only fire in real Azure. The live demo and its recording prove those.

| ID | Scenario | Proves |
|---|---|---|
| <a id="s1"></a>S1 | **Happy path.** WHEN a valid, authenticated GrabFood order webhook arrives, THE SYSTEM SHALL reply with 2xx within 10 seconds and create exactly one order in the POS. | ORD-1 |
| <a id="s2"></a>S2 | **POS outage.** WHILE the POS is unavailable, THE SYSTEM SHALL keep accepting webhooks, hold orders without using their attempts, and raise an alert within about 5 minutes. WHEN the POS recovers, THE SYSTEM SHALL deliver every waiting order with no loss and no duplicates, with nobody stepping in. | ORD-3, ORD-7, [P1](#p1), [P3](#p3) |
| <a id="s3"></a>S3 | **Duplicate webhook.** WHEN GrabFood resends an order whose `orderID` was already received, THE SYSTEM SHALL NOT create a second POS order. | ORD-2, [P5](#p5) |
| <a id="s4"></a>S4 | **Order edit.** WHEN an order arrives with `featureFlags.isMexEditOrder = true` for an existing `orderID`, THE SYSTEM SHALL update the existing POS order and SHALL NOT create a new one. WHEN the same edit, or an older edit, arrives again, THE SYSTEM SHALL keep the newest version in the POS. | ORD-2, [P5](#p5) |
| <a id="s5"></a>S5 | **Invalid order.** IF an order can't be mapped, or the POS rejects it as invalid, THEN THE SYSTEM SHALL mark it `REJECTED` with the reason on the first attempt, without retrying. | ORD-4, [P2](#p2) |
| <a id="s6"></a>S6 | **Order journey.** WHEN someone looks up an order by its GrabFood `orderID`, THE SYSTEM SHALL show its whole journey: received, queued, each attempt and the outcome. | OPS-5, [P4](#p4) |
| <a id="s7"></a>S7 | **Nothing missed.** WHEN the daily check runs, THE SYSTEM SHALL count every order received the previous day that didn't reach the POS, and SHALL raise an alert if any order is Stuck or a store's failure rate is above the threshold. WHEN anyone filters the ops page to that day, THE SYSTEM SHALL list every such order with its reason. | ORD-6, [A2](discovery.md#a2), [A3](discovery.md#a3) |
| <a id="s8"></a>S8 | **Confirmed bulk re-run.** WHEN an admin confirms "Re-run all N matching" for one cause of `FAILED` orders, THE SYSTEM SHALL re-run exactly the N orders shown, deliver each one to the POS exactly once, and write one audit entry per order. | ORD-5, RUN-2, RUN-3, [P1](#p1) |
| <a id="s9"></a>S9 | **Masking.** WHEN a reviewer opens an order or copies its payload, THE SYSTEM SHALL mask every payload field that isn't on the adapter's safe list, including fields it has never seen before. | OPS-7, OPS-8 |
| <a id="s10"></a>S10 | **Isolation.** WHILE the ops portal is stopped, THE SYSTEM SHALL keep passing S1–S6. | NFR-1 |

**Known exception.** The free Azure SQL tier pauses after 15 minutes without connections and takes about a minute to resume. So the first webhook after a quiet period can miss S1's 10-second window. GrabFood makes 4 attempts, the retries at most 5 seconds apart ([GrabFood FAQ](https://developer.grab.com/docs/grabfood/api/v1-1-3/#section/Order/What-is-the-retry-mechanism-if-the-Submit-Order-and-Push-Order-State-webhook-API-request-fails)), so it gives up after about 50 seconds. A resume that takes the full minute can outlast every attempt, and that order never arrives. When a retry does get through, S3 ensures that only one order is created. For this demo the risk is accepted ([ADR-0008](../adr/general/0008-zero-cost-hosting.md)). A missed order can still be fetched with GrabFood's List orders endpoint, which keeps 30 days ([GrabFood FAQ](https://developer.grab.com/docs/grabfood/api/v1-1-3/#section/Order/How-can-I-retrieve-the-order-received-throughout-a-specified-period)).

## 9. Success metrics

| ID | Metric | Kind | Target | Measured by | When |
|---|---|---|---|---|---|
| SM-1 | Scenario pass rate | Leading | 100% of S1–S10 on every pull request (alert parts in the live demo) | CI | Every PR |
| SM-2 | Orders accounted for | Leading | In the demo tally, received = in the POS + failed, waiting or stuck with a reason. 0 lost, 0 duplicated. After a bulk re-run, every recoverable order is in the POS exactly once. | The demo script's final tally | Each demo run |
| SM-3 | Time to answer "what happened to order X?" | Leading | Under 2 minutes, with no SQL and no engineer | A timed walkthrough by someone new to the system | Before Phase 1 sign-off |
| SM-4 | Webhook acknowledgement time | Leading | p95 under 10 seconds while warm | Sentry | Weekly |
| SM-5 | Page load time | Leading | 3 seconds or less while warm | The browser's developer tools, by hand | Before each demo |
| SM-6 | Azure cost | Lagging | $0 every month | Azure Cost Management and the $1 budget alert | Monthly |
| SM-7 | Wake budget left at month end | Lagging | 25% or more of the relay database's free allowance | The free-amount-remaining metric | Monthly |

## 10. Release plan

### Phases

| Phase | Delivers | Answers |
|---|---|---|
| **1** | The order plane (GrabFood), the ops portal (one page), admin re-run with an audit log, the daily check and alerts, the error catalog, sign-in and roles, seeded demo data with failure modes, and CI/CD | A2, A3, B1, B3, P1–P6, G1–G5 |
| **2** | The AI support assistant: an Assistant page, opened from the menu or from an order, that answers setup, GrabFood and "what happened?" questions from live data and a knowledge base written for non-engineers, and drafts an escalation to engineering when it can't. Its scope is [below](#phase-2-scope-the-ai-support-assistant). Its design is decided after Phase 1. | A1, B1, B2 |
| **Later** | The future considerations below | — |

### Phase 1 milestones

Each milestone ends with its scenarios passing in CI.

| Milestone | Delivers | Exit criteria |
|---|---|---|
| **M0 Foundations** | Monorepo and solution structure, CI/CD, Bicep skeleton, a local run with Aspire, empty apps deployed from `main` | P6 solved, and the pipeline goes green on an empty build |
| **M1 Orders flow** | Token endpoint, webhook, outbox, processor, the Grab adapter and the mock POS | [S1](#s1), [S3](#s3), [S4](#s4) |
| **M2 Recovery** | Retries, the circuit breaker, setup release, the sweep, alerts, the daily check and the failure-mode switches | [S2](#s2), [S5](#s5), [S7](#s7) (the check) |
| **M3 Ops portal** | Sign-in and roles, the page, masking and the error catalog | [S6](#s6), [S7](#s7) (the page), [S9](#s9), [S10](#s10) |
| **M4 Re-run** | The admin re-run endpoint, bulk re-run and the audit log | [S8](#s8) |
| **M5 Demo ready** | Seeded data, the demo script, a recording and the README | [SM-2](#9-success-metrics), [SM-3](#9-success-metrics) |

**Dependencies:**
- an Azure subscription with the free SQL offer;
- a Microsoft Entra app registration for sign-in;
- GrabFood API v1.1.3 documentation.

There are no hard deadlines. Phase 1 scope is fixed: new ideas go to the list below.

### Phase 2 scope: the AI support assistant

**Goal:** support answers setup, GrabFood and "what happened?" questions alone, instead of asking the one engineer who knows ([A1](discovery.md#a1), [B1](discovery.md#b1), [B2](discovery.md#b2)). This section decides what the assistant does. How it's built is decided after Phase 1, and what's still open is in [open-questions.md](../open-questions.md#to-decide).

| ID | Support asks | The assistant |
|---|---|---|
| AI-1 | "Why are this store's orders rejected, and how do I fix its setup?" | Explains the reason from the store's orders and the [error catalog](#75-error-catalog), and walks through the fix from the setup guide. It links to the ops page filtered to the orders an admin should re-run once the setup is fixed. |
| AI-2 | "How does GrabFood handle …?" | Answers with a plain-words summary of GrabFood's partner documentation, with the link to Grab's page underneath as its source. A link alone is never an answer. |
| AI-3 | "What do we tell the merchant, and how do we stop it happening again?" | Drafts the explanation and the steps that prevent a repeat, which are mostly setup. Support writes and sends the final message. |
| AI-4 | "What happened to this store between … and …?" | Writes an incident report for support about outages or processing stalls caused by the order plane. It gives times, counts and causes supported by the relay's records. It states that the report covers only orders the relay received. |
| AI-5 | A question its sources don't answer | Says so, and drafts a message to the engineering team's Slack channel. Support or an admin sends it. The engineer's reply becomes a suggested knowledge-base entry in plain words, which the engineer approves, edits or rejects in one click. An approved answer names its source, for example "Learned from engineering, approved 12 Dec". |

The first test question, and the first preset question on the page: *"How do I set up a GrabFood store so its orders sync to the POS?"* Answering it needs the GrabFood setup guide, so that guide is Phase 2's first piece of work.

**Rules**
- **Guidance only.** The assistant explains and drafts, and a person acts. Re-running stays the admin's button ([RUN-1](#73-re-run)), setup is done where it's done today, and sending to Slack is a person's click.
- **Numbers come from data, never from the AI.** Counts and times in answers and reports come from Phase 1's queries, and match the ops page for the same store and period.
- **Live order answers use only the relay's records.** The assistant's access to GrabFood is limited to its public partner documentation ([ADR-0031](../adr/ops-portal/0031-assistant-document-lookup.md)).
- **It sees only what the person sees.** Live data reaches it through the same roles and masking as the page ([ACC-2](#74-access-and-roles), [ADR-0030](../adr/ops-portal/0030-assistant-live-order-data.md)). What goes to Slack is masked for every role, because Slack messages get forwarded.
- **Every Order Relay answer shows its source:** a catalog entry, a setup guide, a GrabFood page, live data or an approved engineering answer. With no source, it says so and offers AI-5. The assistant can briefly answer general questions and greetings. The portal shows a usage note on those replies because they count toward the person's daily allowance and the project's shared Gemini quota.
- **GrabFood only**, like Phase 1.

**Where it lives.** An **Assistant** page in the menu, with preset questions, for general questions. An **Ask the assistant about this** button in the order panel opens the page already knowing the order and store.

**Who can use it.** Everyone who signs in, with a daily allowance of questions per person. The model runs on a free tier whose quota is the cost cap: when the quota or a person's allowance runs out, the assistant pauses with a friendly message until it refills, and nothing is billed ([ADR-0029](../adr/ops-portal/0029-assistant-ai-provider.md)). Reviewers see an escalation draft but can't send it. Support and admins can. The demo recording shows the whole AI-5 loop.

**What it knows.** The error catalog, live order data, GrabFood's partner documentation, setup guides written for support in Phase 2, and approved engineering answers. [ADR-0031](../adr/ops-portal/0031-assistant-document-lookup.md) defines document lookup.

**Outages.** The page's [status strip](../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#status-strip) shows current status. AI-4 covers past order-plane incidents supported by relay records.

**Phase 2 is done when:**
- on a fixed set of Order Relay test questions, each supported answer cites its source and each unsupported question gets an escalation draft.
- a general question gets a short reply and the portal shows the usage note.
- an escalated question, once its answer is approved, is answered with that source the next time it's asked;
- counts in answers and reports match the ops page for the same store and period;
- the assistant adds nothing to the $0 a month ([G5](#4-goals)).

**Non-goals for Phase 2:** the assistant taking any action (re-runs, setup changes, sending to Slack); platforms other than GrabFood; reports sent to merchants as they are; live outage detection.

**Guardrails: Phase 2 has failed if any of these is true**
- Support passes a wrong answer with no source to a merchant.
- A reviewer sees unmasked data through the assistant.
- The assistant costs money, or reads real merchant data while on the free tier ([ADR-0029 §3](../adr/ops-portal/0029-assistant-ai-provider.md#3-free-tier-prompts-may-be-read-by-google-so-only-demo-data-goes-to-it)).

### Future considerations (P2)

These are out of scope for Phase 1, but the design shouldn't block them:
- A store setup checklist and a connection test ([A1](discovery.md#a1))
- Store health badges, sync rate and a 7-day trend
- Ticking individual orders for a re-run, and marking an order "handled outside the system"
- CSV export of a store's failed orders
- Semantic versions, release notes and a releases page ([B3](discovery.md#b3))
- A foodpanda adapter ([ADR-0007](../adr/order-plane/0007-platform-adapters.md)), order cancellations, and accepting or rejecting orders back to the platform
- Merchant self-service
- An animated assistant on the landing page, once the Phase 2 assistant exists
- Sentry incidents in the assistant's answers and incident reports ([AI-4](#phase-2-scope-the-ai-support-assistant)), once Sentry's free plan is checked for it
- Company accounts only for sign-in ([ADR-0023 §2](../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal))
- Browser telemetry: the page's JavaScript errors and load times in Sentry, joined to the API call they caused, through a separate browser project. Until then, the page catches a crash with a "Something went wrong" screen and reports nothing.

## 11. Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| **Reviewer traffic uses up the relay database's monthly free allowance** (about 200 wakes, shared with ingestion), so it pauses until the 1st | Low | **Accepted for a demo.** Sign-in is required, nothing polls, the free-amount alert e-mails the owner, and `AllowPublicReviewers` turns reviewer access off ([ADR-0014 §3](../adr/ops-portal/0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views)). |
| App Service or SQL sleep slows a live demo | High | A warm-up call before the demo, and a "waking up" state on the page |
| Scope creep for one developer | Medium | Phase 1 is fixed. New ideas go to the P2 list. |
| TypeScript is a second language to read line by line | Medium | Keep the frontend thin and the logic on the server |
| Simulated partners don't match the real ones | Medium | Build from the public specs, add contract tests, and label the simulation clearly |

## 12. Open questions

Open questions, each with an owner and whether it blocks work, are tracked in [open-questions.md](../open-questions.md).

## 13. From the discovery proposal to this PRD

| Proposed in [discovery](discovery.md) | Here | Phase |
|---|---|---|
| Health dashboard ("real-time") | Summary cards and system strip, loaded on open or Refresh, never live | 1 |
| Failed-order detection and triage | The page's filters, cause filter and bulk re-run | 1 |
| Single-order journey with business-level messages | The order panel. Messages come from the error catalog, never invented. | 1 |
| AI assistant: setup guides, how-to answers, diagnostic summaries | The AI support assistant | 2 |
| Centralised knowledge base | Comes with the assistant | 2 |
| Adapter per partner | [ADR-0007](../adr/order-plane/0007-platform-adapters.md) | 1 |
| Queues, idempotency, retries, dead-letter queues | [ADR-0003](../adr/order-plane/0003-order-plane.md) | 1 |
| Automated tests | [ADR-0009](../adr/general/0009-local-development.md), [ADR-0021](../adr/order-plane/0021-order-plane-testing.md) | 1 |
| ADRs and documentation | This `docs` folder | 1 |
| CI/CD with versioning and release notes | CI/CD in Phase 1; versioning and release notes later | 1, Later |
| Merchant self-service | — | Later |
