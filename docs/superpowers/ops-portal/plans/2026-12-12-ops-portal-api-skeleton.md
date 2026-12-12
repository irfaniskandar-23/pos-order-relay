# The ops portal API's skeleton: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give `OpsPortal.Api` its rules, a test project, and Problem Details for every error, before any feature lands.

**Architecture:** `Program.cs` gains controllers and the three Problem Details calls. A new test project starts the real app in memory with `WebApplicationFactory`, as Production, and checks the error shape.

**Tech Stack:** ASP.NET Core 10, xUnit v3 on Microsoft.Testing.Platform, `Microsoft.AspNetCore.Mvc.Testing`.

**Spec:** [2026-12-12-ops-portal-api-skeleton-design.md](../specs/2026-12-12-ops-portal-api-skeleton-design.md)

## Global Constraints

- Package versions only in `Directory.Packages.props`; a `.csproj` never sets one (CLAUDE.md, Building rule 5).
- Code follows `.editorconfig` and [.claude/rules/](../../../../.claude/rules/code-style.md): no ternary, one step per line, `///` comments only where they explain why.
- The build must show `0 Error(s)` before any push.
- Tests run the app as **Production**, never Development.
- No route that throws ships in `OpsPortal.Api`.

## Review Focus

1. **A browser asking for HTML** (`Accept: text/html`) gets an error with no body: the Problem Details writer only writes JSON ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling-api#iproblemdetailsservice-fallback)). Accepted: React's `fetch` sends `*/*`. No test.
2. **An unknown route outside `/api`**, such as `/nope`, also gets a `404` Problem Details. Covered by the same pipeline; the `/api` test pins the behaviour.
3. **The exception text must not leak.** Pinned by Task 3's `A_throwing_route_hides_the_exception`.

---

### Task 1: Record Q10's API half

**Files:**
- Modify: `docs/adr/ops-portal/0027-ops-portal-code-structure.md` (§5's last bullet, a new §7, action items, date line)
- Modify: `docs/open-questions.md` (Q10 row)
- Add: this plan and its spec

- [ ] **Step 1:** In ADR-0027 §5, replace "How each piece is tested is Q10." with a link to §7.
- [ ] **Step 2:** Add `### 7. Tests` after §6: unit tests for services with hand-written fakes of the layer below; API tests in `OpsPortal.ApiTests` start the real app in memory with `WebApplicationFactory`, as Production, through the real pipeline; swapping our handler for a test handler is rejected because the handler is our own security code; database tests in Testcontainers come with the `ops` views; the React test runner is Q10.
- [ ] **Step 3:** Split action item 2 into "the error handling and the API test project, in the skeleton pull request" (ticked here, as is item 1, `ops-portal/CLAUDE.md`) and "the identity handler, in the pull request after it" (unticked).
- [ ] **Step 4:** Date line: `Revised 2026-12-12: how the API is tested (§7).`
- [ ] **Step 5:** Q10 row: only the React component test runner remains, blocking the React app, linking ADR-0027 §7 for the API half.
- [ ] **Step 6:** Run `python .github/scripts/check_links.py .` Expected: `all links and anchors resolve`.
- [ ] **Step 7:** Commit `docs: record how the ops portal API is tested`.

### Task 2: `ops-portal/CLAUDE.md`

**Files:**
- Create: `ops-portal/CLAUDE.md`

- [ ] **Step 1:** Write it in the shape of [order-plane/CLAUDE.md](../../../../order-plane/CLAUDE.md): a one-line pointer to ADR-0027, the controller → service → repository diagram, and numbered rules taken from ADR-0027 §1 to §5 and §7 (five folders named after their pattern; a folder appears with its second file; controllers hold no logic; interfaces on services and repositories, none on the masker and catalog; one repository per database; all SQL in `Repositories/`, read-only over `ops`; every `/api` route locked; errors are Problem Details; how it's tested).
- [ ] **Step 2:** Run the link check. Expected: `all links and anchors resolve`.
- [ ] **Step 3:** Commit `docs: add the ops portal's code rules`.

### Task 3: The API test project and Problem Details

**Files:**
- Modify: `Directory.Packages.props` (add `Microsoft.AspNetCore.Mvc.Testing`, matching the ASP.NET Core 10 runtime's patch)
- Create: `ops-portal/tests/OpsPortal.ApiTests/OpsPortal.ApiTests.csproj` (Web SDK, `OutputType` Exe, `xunit.v3`, `Microsoft.AspNetCore.Mvc.Testing`, reference to `OpsPortal.Api`)
- Create: `ops-portal/tests/OpsPortal.ApiTests/PortalFactory.cs`
- Create: `ops-portal/tests/OpsPortal.ApiTests/ErrorTests.cs`
- Modify: `PosOrderRelay.slnx` (the project, under `/ops-portal/`)
- Modify: `ops-portal/src/OpsPortal.Api/Program.cs`
- Modify: `.github/workflows/pull-request.yml`, `.github/workflows/deploy.yml` (run the project after the order plane's unit tests)

**Interfaces:**
- Produces: `PortalFactory : WebApplicationFactory<Program>`, which runs the app as `Production` and adds the test assembly's controllers with `AddApplicationPart`. The next pull request's sign-in tests reuse it.
- Produces: `ThrowingController` (test project only), `GET /api/test/throw`, throws `InvalidOperationException("secret detail")`.

- [ ] **Step 1: Write the failing tests** in `ErrorTests.cs`, a class using `IClassFixture<PortalFactory>`:
  - `An_unknown_route_answers_problem_details`: `GET /api/nope` → `404`, content type `application/problem+json`.
  - `A_throwing_route_hides_the_exception`: `GET /api/test/throw` → `500`, content type `application/problem+json`, body doesn't contain `"secret detail"`.
  - `The_alive_check_still_answers`: `GET /alive` → `200`.
- [ ] **Step 2:** Run `dotnet test --project ops-portal/tests/OpsPortal.ApiTests`. Expected: the first two fail (no Problem Details, no controllers); `/alive` passes.
- [ ] **Step 3:** In `Program.cs`: `AddControllers()`, `AddProblemDetails()`; after `Build()`: `UseExceptionHandler()`, `UseStatusCodePages()`, then the existing endpoints and `MapControllers()`. Keep "Hello World" at `/`.
- [ ] **Step 4:** Run the tests. Expected: 3 passed.
- [ ] **Step 5:** Add the CI lines: `dotnet test --project ops-portal/tests/OpsPortal.ApiTests --no-build` in pull-request.yml's build job, and the same with `--configuration Release` in deploy.yml.
- [ ] **Step 6:** Run `dotnet build PosOrderRelay.slnx`. Expected: `0 Warning(s)`, `0 Error(s)`.
- [ ] **Step 7:** Run the app (`dotnet run --project ops-portal/src/OpsPortal.Api`) and `curl` `/api/nope`. Expected: a `404` with a Problem Details body.
- [ ] **Step 8:** Commit `feat(ops-portal): answer every error with Problem Details`.
