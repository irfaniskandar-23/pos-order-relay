# ADR-0031: The assistant looks up documents through the portal

- **Status:** Accepted
- **Date:** 2026-12-20. Revised 2026-12-20 to record how the assistant reads GrabFood's public guide.
- **Deciders:** Project owner

## Context

An order's reason code tells the portal which error catalog entry to use. A question like "How do I fix the store mapping?" also needs the relevant part of a setup guide. The assistant needs both pieces of evidence and their sources to answer in plain words ([PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant)).

## Decision

- When a live lookup returns a reason code, the portal uses the existing [error catalog](../../product/prd.md#75-error-catalog) to get its explanation.
- For our setup guides, Gemini can request a topic from the short list the portal makes available. The portal resolves the topic and returns the relevant text and its source using [Gemini function calling](https://aistudio.google.com/docs/function-calling#how-it-works), the same pattern used for [live order data](0030-assistant-live-order-data.md).
- For GrabFood questions, the portal supplies the official [GrabFood Partner API guide URL](https://developer.grab.com/docs/grabfood/api/v1-1-3/) to Gemini. Gemini reads the public guide directly with [URL Context](https://aistudio.google.com/docs/url-context) and cites the relevant section in its answer. Google lists URL Context as free on the [Gemini free tier](https://aistudio.google.com/docs/pricing#pricing-for-tools), and the retrieved text counts toward the model's input tokens.
- The answer cites the sources it used. If the guide cannot be retrieved or the available sources do not cover an Order Relay question, the assistant follows the escalation flow in [AI-5](../../product/prd.md#phase-2-scope-the-ai-support-assistant).

Retrieval and citation of the exact GrabFood retry FAQ on the demo's free-tier Gemini project are checked during the build ([V10](../../open-questions.md#to-verify-during-the-build)).

The first connected flow exposes the setup guide, reason catalog, and a summary of the attached order. The portal keeps the links to these sources and supplies them to the UI. Gemini gets only the guide excerpts, the catalog entries, or selected fields from the order panel. The public GrabFood lookup stays gated by V10.

For greetings and questions outside Order Relay, Gemini can return a short general reply in its first response. The portal adds the usage note and counts the question against the person's daily allowance. An Order Relay question still requires evidence from a source.

## Options considered

### Option A: Look up the catalog and setup guides through the portal (chosen)

| Dimension | Assessment |
|---|---|
| Complexity | Reuses the catalog and the portal's function-calling flow. The portal maintains a short list of supported topics. |
| Cost | Uses the existing portal and Gemini free tier ([ADR-0029](0029-assistant-ai-provider.md)). |
| Scalability | Fits the demo's small collection of sources. |
| Team familiarity | Builds on the existing .NET catalog and the design for live lookups. |

**Pros:** The portal can identify the source of each excerpt and send just the material needed for the question.

**Cons:** A new topic needs an entry in the list, and a lookup can add another model round trip.

### Other alternatives

| Option | Why it was set aside |
|---|---|
| **B. Send all available guide text with each question** | Simple with one guide. As the collection grows, each request sends more unrelated text and uses more of the shared token quota. |
| **C. Gemini File Search** | Searches uploaded material and can return citations. It adds an upload and indexing step for the demo's small collection ([Google File Search](https://aistudio.google.com/docs/file-search)). |
| **Fetch GrabFood's guide in the portal** | This would duplicate the public URL retrieval already offered by Gemini and leave the portal responsible for extracting text from Grab's page. |
| **Keep reviewed notes for GrabFood topics** | The demo could answer while Grab's site is unavailable, but someone would have to review and update the notes whenever the official guide changes. |

## Trade-off analysis

The existing catalog can answer by exact reason code. A short topic list lets Gemini request the relevant setup guide section. For public GrabFood questions, direct URL retrieval is less work to maintain and gives the answer an official source.

## Consequences

- The portal maintains the topic list and the source attached to each document result.
- The [merchant and store setup guide](../../engineering/store-setup-guide.md) provides the source for the first preset and test question defined in the [PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant).
- GrabFood answers depend on Gemini being able to retrieve the official guide and find the relevant section.

## Action items

1. [ ] Wire the catalog and document lookups when implementing the assistant.
2. [ ] Verify that a setup answer cites the relevant guide and that a question the sources do not cover offers escalation.
