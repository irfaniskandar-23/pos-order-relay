# Open questions

The one list of what's still undecided. When a question is decided, its answer moves to its home document (an ADR, the PRD or the architecture), and the question is deleted from here.

**Blocking** means the question must be answered before the milestone named in the "Before" column ([PRD §10](product/prd.md#10-release-plan)).

## To decide

| # | Question | Owner | Before | Affects |
|---|---|---|---|---|
| Q7 | Final numbers: the Stuck margins, the daily check's failure-rate threshold (default 2%), the retry schedule, the breaker threshold and health-check interval, the lease, the POS call timeout and the first retry time (provisional values in the [M1.11a design](superpowers/order-plane/specs/2026-12-08-m1-11a-processor-design.md#numbers-configuration-provisional-until-q7) and the [M2 design](superpowers/order-plane/specs/2026-12-10-m2-recovery-design.md#numbers-configuration-provisional-until-q7)). All are configuration. | Product owner | M5 (non-blocking) | [ADR-0003](adr/order-plane/0003-order-plane.md) |
| Q10 | **The React page's component tests:** which test runner? How the API and the masking rules ([PRD NFR-4](product/prd.md#77-non-functional-requirements)) are tested is decided in [ADR-0027 §7](adr/ops-portal/0027-ops-portal-code-structure.md#7-tests). | Engineering | M3, when the React app is created | [ADR-0014](adr/ops-portal/0014-ops-portal.md) |
| Q15 | **Webhook body size limit:** today the webhook only logs a warning for bodies over about 256 KB ([ADR-0003](adr/order-plane/0003-order-plane.md#consequences)). Should it also reject bodies above a hard limit, and at what size? Only a caller with a valid token can reach it, so the risk is a misbehaving client filling the database, not an anonymous attacker. Check first what limit the Functions host already applies. | Engineering | M1 (non-blocking) | [ADR-0003 §2](adr/order-plane/0003-order-plane.md#2-ingest-save-then-send) |
| Q14 | **Showing outside text safely in the portal:** the portal shows payload text and the POS's error text, which came from outside. React escapes text by default, so the risk comes only from code that renders it as HTML (`dangerouslySetInnerHTML`, or a JSON viewer component that does). Proposal: a rule that outside text is only ever rendered as text, and a test that sends a `<script>` payload through the order page. Is that enough, or does the portal also need a Content-Security-Policy header? | Engineering | M3 (blocking) | [ADR-0014 §5](adr/ops-portal/0014-ops-portal.md#5-masking-on-the-server-with-an-allow-list-per-platform), [ADR-0023](adr/ops-portal/0023-ops-portal-security.md#context) |
| Q18 | **Rotating the signing key:** the app loads `Tokens--SigningKey` once, and the webhook must keep trusting the old public key until the last token it signed expires (1 hour, [ADR-0022 §1](adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect)). Options: keep the old public key as its own secret and restart the app, or reload the key with the configuration and trust both for an hour. `infra/secrets.ps1` creates the first key only. | Engineering | M5 (non-blocking) | [ADR-0022 §1](adr/order-plane/0022-order-plane-security.md#1-grab--order-plane-oauth-client-credentials-in-grabs-dialect) |

## To verify during the build

| # | Item | Before |
|---|---|---|
| V3 | GrabFood's accept/reject endpoint path. The docs show both `/order/prepare` and `/order/state`. Needed only in a later phase. | Later |
| V6 | Which `SameSite` value App Service sets on its session cookie ([ADR-0023 §1](adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf), CSRF layer 4) | M3 |
| V7 | Which claim names `X-MS-CLIENT-PRINCIPAL` uses for the directory ID and the object ID: the short `tid` and `oid`, or the mapped URIs. Claims mapping needs the token store, which stays off ([ADR-0023 §1](adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)), so the handler accepts both until this is checked with sign-in switched on. | M3 |
| V8 | Whether `@lottiefiles/dotlottie-react` downloads its WebAssembly engine from a CDN at run time. If it does, the engine is bundled with the app instead ([ADR-0014 §1](adr/ops-portal/0014-ops-portal.md#1-a-separate-app-on-the-free-app-service-f1-plan)). | M3, before the server-error picture is built |
