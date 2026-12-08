# ADR-0007: One adapter per delivery platform

- **Status:** Accepted
- **Date:** 2026-10-30. Revised 2026-11-30: "channel" renamed to "platform" everywhere. Revised 2026-12-03: the safe-field lists moved out of the adapter into `shared/SafeFields`. Revised 2026-12-06: `CanonicalOrder` renamed `StandardOrder`, a plain name. Revised 2026-12-08: the mapping returns an `OrderMapping`, a standard order or the reason it can't be mapped.
- **Deciders:** Project owner

## Context

One POS has to accept orders from several delivery platforms: GrabFood first, then foodpanda and ShopeeFood. Each platform has its own authentication, payload shape and API. If platform differences leak into the pipeline, every stage grows branches like this one, and adding a platform risks breaking the others ([B3](../../product/discovery.md#b3)):

```csharp
if (platform == "grab") { /* ... */ } else if (platform == "foodpanda") { /* ... */ }
```

**Constraints**
- Phase 1 ships GrabFood only. The design must still prove that a second platform needs no pipeline change.
- One Function App hosts the whole order plane ([ADR-0001](../general/0001-platform-and-runtime.md)).

## Decision

Each platform gets **one adapter** behind a shared interface (the Strategy pattern). Everything platform-specific lives inside its adapter, and the rest of the pipeline only ever sees a platform code and a standard order: every platform's order in our one shape.

```mermaid
flowchart LR
    R["/webhooks/{platform}/orders"] --> K{"Adapter registry<br/>(keyed by platform)"}
    K -- grab --> GA["GrabAdapter"]
    K -. later: foodpanda .-> FA["FoodpandaAdapter"]
    GA --> P["Shared pipeline:<br/>outbox · processor · retries · re-run"]
    FA -.-> P
```

The final shape is settled during the build. Illustratively:

```csharp
public interface IPlatformAdapter
{
    string Platform { get; }                            // short code: "grab"
    InboundEnvelope ReadEnvelope(string rawBody);       // ingest: order ID, store ID, edit flag, optional short order number
    OrderMapping ToStandardOrder(string rawPayload);    // processor: a standard order, or why it can't be mapped
}
```

- **The platform code is the same everywhere:** `grab` (later `foodpanda` and `shopeefood`) appears in the route, the token's `platform` claim, `Orders.Platform` and `PlatformStores.Platform`. "GrabFood" is only a display name ([ADR-0003 §11](0003-order-plane.md#11-data-model)).
- **Adapters are registered by key**, for example `services.AddKeyedSingleton<IPlatformAdapter, GrabAdapter>("grab")`. A single route, `/webhooks/{platform}/orders`, picks the adapter.
- **Each platform's safe-to-show fields live in `shared/SafeFields`, not in the adapter.** Only the ops portal's masker uses them ([ADR-0014 §5](../ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform)), so the portal doesn't have to reference order-plane code ([ADR-0024](../general/0024-monorepo-layout.md#3-code-two-projects-need-goes-into-a-small-project-of-its-own)). A pull request that changes an adapter checks that platform's list too.
- **Phase 1 ships GrabFood only.** A fake adapter in the tests proves that a second platform can be added without touching the pipeline.

## Options considered

### Option A: One adapter per platform behind an interface (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Low: one interface and one class per platform |
| Cost | None |
| Scalability | Each new platform is one adapter plus its tests |
| Team familiarity | High: Strategy and keyed DI are standard .NET |

**Pros:**
- Platforms are isolated from each other.
- The pipeline is written and tested once.

**Cons:**
- The standard order shape has to be general enough for several platforms, and only Grab's shape is known today.

### Option B: `if`/`else` per platform in each stage

| Dimension | Assessment |
|---|---|
| Complexity | Low at first, then grows with each platform |
| Cost | None |
| Scalability | Poor: every new platform touches every stage |
| Team familiarity | High |

**Pros:**
- No abstraction to learn.

**Cons:**
- This is the regression-prone code that [B3](../../product/discovery.md#b3) describes.

### Option C: A separate Function App per platform

| Dimension | Assessment |
|---|---|
| Complexity | High: the outbox, retries, re-run and telemetry are duplicated |
| Cost | More resources to deploy, secure and pay for |
| Scalability | Strong isolation |
| Team familiarity | Medium |

**Pros:**
- A failure on one platform can't touch another.

**Cons:**
- The whole pipeline is duplicated per platform.

## Trade-off analysis

Option A isolates platforms at the boundary, where their differences actually are, and keeps one copy of the hard parts (the outbox, retries and re-run). Option C isolates more, but it pays for that with a duplicated pipeline, which is far too much for one developer. Option B costs nothing today and a lot later.

## Consequences

- **Easier:** adding a platform means writing one adapter plus its tests.
- **Harder:** a platform's knowledge sits in two places, its adapter and its list in `shared/SafeFields`. Forgetting the list is safe, because an unlisted field stays masked.
- **Harder:** the standard order shape must stay general, and it's checked against a second platform's shape only when one is added.
- **Revisit when:** a second platform's authentication can't fit the order plane's token endpoint ([ADR-0022 §1](0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)).

## Action items

1. [x] Define `IPlatformAdapter`, `InboundEnvelope` and `StandardOrder`: the envelope in M1.7, the standard order in M1.10 ([M1.10 design](../../superpowers/order-plane/specs/2026-12-08-m1-10-grab-mapping-design.md)).
2. [ ] Write the Grab adapter from GrabFood API v1.1.3, with contract tests.
3. [ ] Write a fake adapter test proving that the pipeline needs no change for a second platform.
