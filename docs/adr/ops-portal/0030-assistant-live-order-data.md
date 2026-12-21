# ADR-0030: The assistant reads live order data through portal services

- **Status:** Accepted
- **Date:** 2026-12-20. Revised 2026-12-20 to make the relay-only order data boundary explicit.
- **Deciders:** Project owner

## Context

When a reviewer asks why a store's orders were rejected, the answer needs the same reasons and counts as the Orders page for that store and period. It also needs the same role checks and masking. A separate database connection could bypass those rules and would share the relay database's wake budget with ingestion ([PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant), [ADR-0014 §3](0014-ops-portal.md#3-reads-come-straight-from-the-relay-databases-ops-views)).

## Decision

The portal API exposes a short list of **read-only tools** to Gemini using [function calling](https://aistudio.google.com/docs/function-calling#how-it-works). Examples include looking up orders for a store and period, reading one order's timeline and getting order counts by status.

1. The portal sends the question and the tool descriptions to Gemini.
2. Gemini can request a tool by name and supply its inputs. The portal checks the tool name and inputs, applies the same access rules as the Orders page, and calls the existing read services inside the app under the current person's sign-in ([ADR-0027 §1](0027-ops-portal-code-structure.md#1-controller--service--repository-in-five-folders)).
3. The portal sends Gemini a small, structured result drawn from what the page can show, using the same queries and [masking rules](0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform). Counts come from those queries. The portal builds any link back to the Orders page from the filters it actually used.

The live-order tools can call only these read services and use only orders recorded by the relay ([PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant)). They run on demand and share the database's wake budget with the Orders page and ingestion.

Google lists function calling for [Gemini 3.8 Flash](https://aistudio.google.com/docs/models/gemini-3.8-flash) and [Gemini 3.5 Flash-Lite](https://aistudio.google.com/docs/models/gemini-3.5-flash-lite), both with [free-tier input and output](https://aistudio.google.com/docs/pricing). Provider and demo-data rules come from [ADR-0029](0029-assistant-ai-provider.md).

## Options considered

### Option A: Read-only tools inside the portal API (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | The portal validates tool requests and calls its read services directly. |
| Cost | Uses the existing deployment and the Gemini free tier. |
| Scalability | Fits a demo with a short list of lookups and the portal as the only client. |
| Team familiarity | The read services are existing .NET code. Gemini function calling is new. |

**Pros:** The Orders page and assistant share the same queries, roles and masking. Gemini can ask for another lookup when the question needs it.

**Cons:** Each round of tool calls can add database work, latency and Gemini requests.

### Other alternatives

| Option | Why it was set aside |
|---|---|
| **B. Separate MCP server that calls the portal API** | It could serve other AI clients. The demo has one client, so a second deployment and forwarding each person's sign-in would add work for the same reads. |
| **C. Fixed facts gathered by the portal for each use case** | It simplifies the Gemini call, but a free-form question can need a lookup the initial set of facts didn't cover. |

## Trade-off analysis

Function calling lets the model ask for the facts it needs while the portal controls each lookup. The extra work is validating and running those requests in the same app that already serves the Orders page.

## Consequences

- The existing services remain the source of order facts, counts and role-based masking for both pages.
- Gemini needs another model call after it receives a tool result. These calls share the project's [free quota](0029-assistant-ai-provider.md#2-the-free-quota-is-the-cost-cap).

## Action items

1. [ ] Define and wire the read-only tool list in the portal API during the Phase 2 build.
2. [ ] Verify that the assistant's counts match the Orders page for the same store and period and that its tool results respect the person's role ([PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant)).
