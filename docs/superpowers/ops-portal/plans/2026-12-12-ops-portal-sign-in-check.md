# The ops portal API's sign-in check: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Lock `/api` behind a signed-in person with a role, from App Service's header in Azure or a pretend person on a laptop, and add `GET /api/me`.

**Architecture:** An ASP.NET Core authentication handler turns the identity into a `ClaimsPrincipal` with a role. `MapControllers()` requires a policy needing Admin or Reviewer.

**Tech Stack:** ASP.NET Core 10 authentication and authorization, xUnit v3, `WebApplicationFactory`.

**Spec:** [2026-12-12-ops-portal-sign-in-check-design.md](../specs/2026-12-12-ops-portal-sign-in-check-design.md)

## Global Constraints

- The only environment check is in `EasyAuthHandler`.
- The header is trusted only while `WEBSITE_AUTH_ENABLED` equals `True`, ignoring case.
- User IDs: `aad|<tid>|<oid>` from the header; `DevSignIn:UserId` as is on a laptop.
- Settings are read on each request, never cached at startup.
- Code follows [.claude/rules/](../../../../.claude/rules/code-style.md): block bodies, no ternary, one step per line, `///` only, under 20 words.
- The build must show `0 Error(s)`.

## Review Focus

1. **A header sent while Easy Auth is off is a forgery.** Pinned by `A_header_is_ignored_while_easy_auth_is_off`.
2. **A forged header on a laptop.** Pinned by `On_a_laptop_the_header_is_ignored`.
3. **A garbled header must not become a 500.** Pinned by `An_unreadable_header_gets_401`.
4. **A header with only one of the two claims** gets `401`. Pinned by `A_header_without_the_object_id_gets_401`.
5. **Role names are case-sensitive in `IsInRole`.** The handler and the policy share one set of constants.

---

### Task 1: Record Q9 and the sign-in design

**Files:** ADR-0023, ADR-0027, ADR README, open-questions.md, developer-experience.md, this plan and its spec.

- [ ] **Step 1:** ADR-0023 §1: replace "How sign-in works when the portal runs on a laptop is still open (Q9)" with the pretend person rule (Development only, `DevSignIn:UserId`, header ignored, the only environment check is the handler) and the `WEBSITE_AUTH_ENABLED` rule. §2: the owner opens `/api/me`. Options and Consequences: drop the Q9 links. Tick action item 1. Date line.
- [ ] **Step 2:** ADR-0027: §3's Q9 line points at ADR-0023 §1; §1 says the five pattern folders appear with their first file and any other folder with its second; tick action item 3; date line.
- [ ] **Step 3:** open-questions.md: delete Q9; Q23 says the owner's ID now comes from `/api/me`; add V7 (the claim names for the directory and object IDs, checked when sign-in is switched on, M3). ADR README: only Q10 remains.
- [ ] **Step 4:** developer-experience.md: a short "Signing in on a laptop" part with the three values of `DevSignIn:UserId`.
- [ ] **Step 5:** Run `python .github/scripts/check_links.py .` Expected: `all links and anchors resolve`.
- [ ] **Step 6:** Commit `docs: decide how the ops portal signs people in on a laptop`.

### Task 2: The handler, the lock and `/api/me`

**Files:**
- Create: `ops-portal/src/OpsPortal.Api/Middleware/EasyAuthHandler.cs`, `Middleware/AccessSettings.cs`, `Middleware/ClientPrincipalDto.cs`, `Middleware/PortalRoles.cs`
- Create: `ops-portal/src/OpsPortal.Api/Controllers/MeController.cs`, `Models/MeDto.cs`
- Modify: `Program.cs`, `appsettings.json`, `appsettings.Development.json`
- Create: `ops-portal/tests/OpsPortal.ApiTests/SignInTests.cs`, `Identity.cs`
- Modify: `PortalFactory.cs`, `ErrorTests.cs`

**Interfaces:**
- `EasyAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>`, `public const string SchemeName = "EasyAuth"`.
- `PortalRoles`: `Admin = "Admin"`, `Reviewer = "Reviewer"`, `PolicyName = "PortalUser"`.
- `AccessSettings`: `string[] AdminUserIds`, `bool AllowPublicReviewers`, bound to `Access`.
- `ClientPrincipalDto(IReadOnlyList<ClientPrincipalClaimDto> Claims)`, `ClientPrincipalClaimDto(string Typ, string Val)`, JSON names `claims`, `typ`, `val`.
- The principal: `ClaimTypes.NameIdentifier` = user ID, `ClaimTypes.Role` = role (none when shut out).
- `MeDto(string UserId, string Role)`, JSON `userId`, `role`.
- Tests: `Identity.Header(string tid, string oid)` and `Identity.ShortHeader(...)` build the Base64 header; `PortalFactory` sets `WEBSITE_AUTH_ENABLED=True` and `Access:AdminUserIds:0 = aad|<AdminTid>|<AdminOid>`.

- [ ] **Step 1: Write the failing tests** in `SignInTests.cs`, one per row of the spec's test table, plus `A_header_without_the_object_id_gets_401`. Variants use `portal.WithWebHostBuilder(b => b.UseSetting(...))` or `UseEnvironment("Development")`.
- [ ] **Step 2:** Run `dotnet test --project ops-portal/tests/OpsPortal.ApiTests`. Expected: the `/api/me` tests fail with `404` (no route yet).
- [ ] **Step 3:** Write the four `Middleware/` files, `MeController`, `MeDto`, and the settings. `Program.cs`: `Configure<AccessSettings>`, `AddAuthentication(SchemeName).AddScheme<...>`, `AddAuthorization` with the `PortalUser` policy (`RequireRole(Admin, Reviewer)`); after the error middleware, `UseAuthentication()` then `UseAuthorization()`; `MapControllers().RequireAuthorization(PolicyName)`.
- [ ] **Step 4:** Update `ErrorTests.A_throwing_route_hides_the_exception` to send an admin header.
- [ ] **Step 5:** Run the tests. Expected: all pass.
- [ ] **Step 6:** Run `dotnet build PosOrderRelay.slnx`. Expected: `0 Warning(s)`, `0 Error(s)`.
- [ ] **Step 7:** Run the app and `curl /api/me` (expected `200`, `dev-admin`, `Admin`); set `DevSignIn:UserId` to `dev-reviewer`, save, curl again without restarting (expected `Reviewer`); set it back.
- [ ] **Step 8:** Commit `feat(ops-portal): lock the API behind sign-in`.
