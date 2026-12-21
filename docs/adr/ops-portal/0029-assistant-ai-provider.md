# ADR-0029: Ops portal: the assistant's AI model runs on Gemini's free tier

- **Status:** Accepted
- **Date:** 2026-12-20. Revised 2026-12-21 to record the demo model, daily allowances and Azure settings.
- **Deciders:** Project owner

## Context

Phase 2 adds an AI support assistant to the ops portal ([PRD Phase 2 scope](../../product/prd.md#phase-2-scope-the-ai-support-assistant)). Every question to it is a call to an AI model, and model providers charge per token. Phase 1 runs for $0 a month ([G5](../../product/prd.md#4-goals), [ADR-0008](../general/0008-zero-cost-hosting.md)). This ADR decides which provider the assistant calls, and how its cost stays at $0. [ADR-0030](0030-assistant-live-order-data.md) covers how the assistant reads live data.

**Forces**
- **G5: $0 a month, and the Azure bill proves it** ([SM-6](../../product/prd.md#9-success-metrics)). A model billed to the Azure subscription would end that proof.
- **Anyone with a Microsoft account can sign in as a reviewer** ([ACC-2](../../product/prd.md#74-access-and-roles)), so the worst case must cost nothing, not just a little.
- **All demo data is made up:** the merchants, stores and orders are seeded, and GrabFood is simulated. No real customer's data reaches the model.
- **Prefer the option that needs nothing built** ([CLAUDE.md](../../../CLAUDE.md) rule 6).

## Decision

### 1. The assistant calls Google's Gemini API on its free tier

- **The free tier's Flash models cost nothing.** Input and output tokens are *"Free of charge"* ([Gemini pricing](https://aistudio.google.com/docs/pricing)).
- **It never turns paid by itself.** A project moves to a paid tier only when someone clicks **Set up billing** and prepays ([Gemini billing](https://aistudio.google.com/docs/billing)). The project stays without billing, so G5 holds.

### 2. The free quota is the cost cap

- **Google limits requests per minute, tokens per minute and requests per day, per project** ([Gemini rate limits](https://aistudio.google.com/docs/rate-limits)). Every user of the demo shares one project's quota.
- **Planning figures from 2026-12-20**, from the demo project's [AI Studio dashboard](https://aistudio.google.com/rate-limit):

  | Model | Requests per minute | Input tokens per minute | Requests per day |
  |---|---:|---:|---:|
  | Gemini 3.5 Flash-Lite | 15 | 250,000 | 500 |
  | Gemini 3.8 Flash | 5 | 250,000 | 20 |

  The [model's active limits](../../open-questions.md#to-verify-during-the-build) are checked again when the model is selected.
- **At a limit, the call is refused, not billed.** The daily count resets at midnight Pacific time, about 3–4 pm in Malaysia. The assistant then says it's resting until the quota refills.
- The demo uses **Gemini 3.5 Flash-Lite** with a daily allowance of **50 questions per admin** and **40 per reviewer**. One active admin and four active reviewers can send 210 questions, using up to 420 model requests at two requests per question. Google's quota is shared across all users of the project.
- **The PRD's monthly cap is this quota.** No spending limit needs building.

### 3. Free-tier prompts may be read by Google, so only demo data goes to it

- Google uses free-tier content *"to provide, improve, and develop Google products"*, and *"human reviewers may read"* it ([Gemini terms](https://aistudio.google.com/docs/terms)).
- That's accepted for made-up demo data. **The assistant must move to a paid tier before it ever reads real merchant data.** Paid-tier prompts aren't used to improve Google's products (same page).
- The portal's model connection is off by default. Enable it on a synthetic demo instance with `Gemini:DemoEnabled`, a server-side key and model ID, and explicit daily limits for both roles. The first integration tracks allowance in the API process, so restarting that process clears the per-person count. Google's project quota still applies.
- In Azure, [Bicep](../../../infra/main.bicep) supplies the model and allowances and points `Gemini__ApiKey` to the existing Key Vault. App Service resolves that reference with the portal's managed identity. The [Azure demo setup](../../engineering/developer-experience.md#connecting-gemini-to-the-azure-demo) describes how to provision the secret and enable the connection. [Microsoft Learn](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)

## Options considered

| Option | Rejected, and why |
|---|---|
| **Claude API** | No free tier and no free credits; the first call needs at least $5 of prepaid credit ([Anthropic pricing](https://platform.claude.com/docs/en/about-claude/pricing#frequently-asked-questions)). The owner's Claude Pro plan doesn't include API credits (Max, Ultra and Team do). |
| **OpenAI API** | Its "Free" usage tier is a spending limit, not free credit ([OpenAI rate limits](https://developers.openai.com/api/docs/guides/rate-limits)). API credits come with ChatGPT Pro and Business, not the owner's Plus plan ([OpenAI API credits](https://developers.openai.com/api/docs/guides/chatgpt-api-credits)). |
| **Azure OpenAI in Microsoft Foundry** | "Free tier (Tier 0)" is a quota level, and usage is billed per token ([Learn: quota tiers](https://learn.microsoft.com/azure/foundry/openai/quotas-limits#quota-tiers), [Learn: billing](https://learn.microsoft.com/azure/foundry/concepts/billing-concepts#billing-models)). It would also land on the Azure bill that proves G5. |
| **GitHub Models** | Retired on 30 July 2026 ([GitHub docs](https://docs.github.com/en/github-models/use-github-models/prototyping-with-ai-models)). |
| **A paid provider on a $5 prepaid balance** | A good fallback, and the first one to try if the free models fail the test questions. It would change G5. |

## Consequences

- G5 and SM-6 stay as they are: Phase 2 adds no cost.
- Only Gemini's free models are available, not Google's top models. The Phase 2 test questions ([done when](../../product/prd.md#phase-2-scope-the-ai-support-assistant)) show whether they're good enough. If not, the fallback above changes G5, and this ADR is edited first.
- Google can change the free limits. The worst case is that the assistant pauses until the quota resets.
- The project's active free-tier numbers are shown in the [AI Studio dashboard](https://aistudio.google.com/rate-limit) ([V9](../../open-questions.md#to-verify-during-the-build)).

## Action items

1. [x] Create the Gemini API project and key in AI Studio, without billing.
2. [ ] Confirm the free-tier limits for the selected Flash model in AI Studio ([V9](../../open-questions.md#to-verify-during-the-build)).
