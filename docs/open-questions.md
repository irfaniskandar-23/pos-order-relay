# Open questions

The one list of what's still undecided. When a question is decided, its answer moves to its home document (an ADR, the PRD or the architecture), and the question is deleted from here.

**Blocking** means the question must be answered before the milestone named in the "Before" column ([PRD §10](product/prd.md#10-release-plan)).

## To decide

| # | Question | Owner | Before | Affects |
|---|---|---|---|---|
| Q3 | How does the daily check's alert reach support at $0? Options: a custom metric with a free metric alert, a direct e-mail, or a banner on the ops page only. | Engineering | M2 | [PRD ORD-6](product/prd.md#71-order-plane) |
| Q5 | How are the mock POS's failure-mode switches protected, so strangers can't break the demo? | Engineering | M2 | [PRD DEMO-2](product/prd.md#76-demo-data-and-failure-modes) |
| Q7 | Final numbers: the Stuck margins, the daily check's failure-rate threshold (default 2%), the retry schedule, the breaker threshold and health-check interval, and the lease. All are configuration. | Product owner | M2 (non-blocking) | [ADR-0003](adr/order-plane/0003-order-plane.md) |
| Q9 | **Signing in on a laptop:** App Service sign-in exists only in Azure, and today only the tests stand in for it, by setting the identity headers. How does sign-in work when the ops portal runs locally? | Engineering | M3 (blocking) | [ADR-0023 §1](adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf) |
| Q10 | **Ops portal testing:** which component test runner, and how are the masking rules ([PRD NFR-4](product/prd.md#77-non-functional-requirements)) and the ops API tested? | Engineering | M3 (blocking) | [ADR-0014](adr/ops-portal/0014-ops-portal.md) |
| Q11 | **Code structure inside the ops portal:** how the code inside `OpsPortal.Api` is organized, and which patterns it uses. The order plane's is decided in [ADR-0026](adr/order-plane/0026-order-plane-code-structure.md). Decided by brainstorming in the repository, before the portal's first feature code. | Engineering | M3 (blocking) | [ADR-0014](adr/ops-portal/0014-ops-portal.md), [ADR-0024](adr/general/0024-monorepo-layout.md) |
| Q15 | **Webhook body size limit:** today the webhook only logs a warning for bodies over about 256 KB ([ADR-0003](adr/order-plane/0003-order-plane.md#consequences)). Should it also reject bodies above a hard limit, and at what size? Only a caller with a valid token can reach it, so the risk is a misbehaving client filling the database, not an anonymous attacker. Check first what limit the Functions host already applies. | Engineering | M1 (non-blocking) | [ADR-0003 §2](adr/order-plane/0003-order-plane.md#2-ingest-save-then-send) |
| Q16 | **Testing the sweep request against a real queue:** the queues adapter also posts sweep requests to Queue Storage ([ADR-0026](adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)), but the integration tests cover only Service Bus ([ADR-0021](adr/order-plane/0021-order-plane-testing.md#test-levels)). Add a Queue Storage emulator (Azurite) to the integration tests when the sweep is built. | Engineering | M2 (blocking) | [ADR-0021](adr/order-plane/0021-order-plane-testing.md) |
| Q14 | **Showing outside text safely in the portal:** the portal shows payload text and the POS's error text, which came from outside. React escapes text by default, so the risk comes only from code that renders it as HTML (`dangerouslySetInnerHTML`, or a JSON viewer component that does). Proposal: a rule that outside text is only ever rendered as text, and a test that sends a `<script>` payload through the order page. Is that enough, or does the portal also need a Content-Security-Policy header? | Engineering | M3 (blocking) | [ADR-0014 §5](adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform), [ADR-0023](adr/ops-portal/0023-ops-portal-security.md#context) |

## To verify during the build

| # | Item | Before |
|---|---|---|
| V1 | GrabFood's webhook retry policy: how often it retries, and how many times. The cold-database exception in S1 relies on it. | M1 |
| V3 | GrabFood's accept/reject endpoint path. The docs show both `/order/prepare` and `/order/state`. Needed only in a later phase. | Later |
| V4 | Flex Consumption instance size (512 MB or 2,048 MB), and whether an always-ready instance is needed. Decide from measured webhook latency. | M1 |
| V6 | Which `SameSite` value App Service sets on its session cookie ([ADR-0023 §1](adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf), CSRF layer 4) | M3 |
