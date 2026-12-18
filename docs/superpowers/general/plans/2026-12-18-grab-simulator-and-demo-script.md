# The Grab simulator and the outage demo script: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** run any one Grab scenario at a time, locally or on Azure, and tell the whole outage story with `demo.ps1 outage`, ending in a tally with nothing lost.

**Architecture:** the order plane gains `GET /health/ready` behind the admin door. `simulators/GrabSimulator` is a console tool with one command per scenario that records what it sends, and its `tally` asks the mock POS about each recorded order. `simulators/demo.ps1` looks up Azure's addresses and secrets with `az` when asked, and tells the story by calling the simulator.

**Tech stack:** .NET console app (no new packages beyond the root build files' pins), PowerShell 7, xUnit scenario tests on Aspire.

**Spec:** [the Grab simulator and the outage demo script](../specs/2026-12-18-grab-simulator-and-demo-script-design.md)

## Global constraints

- Code style: [.claude/rules/code-style.md](../../../../.claude/rules/code-style.md) and [comments](../../../../.claude/rules/comments.md): block bodies, no ternary, one step per line, `Dto` on wire types, `///` only.
- Plain words for names and messages ([CLAUDE.md](../../../../CLAUDE.md#rules), rule 5).
- Package versions only in `Directory.Packages.props`; a `.csproj` never sets one.
- The simulator references only `shared/` and `simulators/` ([ADR-0024](../../../adr/general/0024-monorepo-layout.md)).
- Nothing about Azure is committed: no tenant, subscription, host name or client ID.

## Review focus

1. A run on Azure where the database is paused: `ready` must keep asking for up to 2 minutes, not fail on the first 503 or timeout.
2. An edit's newest version reaching the POS after a resend of the older edit: the tally must compare the POS's lines with the newest edit, not the first order.
3. Two single commands in a row, then `tally`: both commands' orders are in the shared record, none counted twice.
4. A kept-out order that does reach the POS (a bug elsewhere): the tally must fail, not count it as fine.
5. `demo.ps1 -Target Azure` when `az` isn't signed in or the Key Vault read is refused: it must stop with a plain message before sending anything.

---

### Task 1: `/health/ready`

**Files:**
- Modify: `shared/AdminApi/AdminRoutes.cs` (add `Ready = "health/ready"`)
- Create: `order-plane/src/OrderPlane.Functions/Core/Ports/IReadyRepository.cs`, `Core/Admin/ReadyService.cs`, `Adapters/Sql/ReadyRepository.cs`, `Functions/Admin/ReadyFunction.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Extensions/AdminExtensions.cs` (register both)
- Modify: `aspire/AppHost/appsettings.json`, `aspire/AppHost/LocalAdminExtensions.cs` (the local admin audience moves from a constant to `LocalAdminKey:Audience`, so tests and the simulator read it from one home)
- Test: `aspire/ScenarioTests/ReadyTests.cs`

**Interfaces:**
- Produces: `IReadyRepository.IsDatabaseAnsweringAsync(CancellationToken) : Task<bool>`; `ReadyService.IsReadyAsync(CancellationToken) : Task<bool>`; function name `ops-ready`, `GET /health/ready`, 200 `{"status":"ready"}` or 503 `{"status":"not ready"}`.

- [ ] **Step 1: Write the failing tests** in `ReadyTests`: `Ready_answers_200_to_an_admin_token` (token signed with `LocalAdminKey:Key` for audience `LocalAdminKey:Audience`, role `Orders.Admin`, issuer `local-admin`) and `Ready_refuses_a_call_without_a_token` (401).
- [ ] **Step 2: Run them.** `dotnet test aspire/ScenarioTests --filter "FullyQualifiedName~ReadyTests"`. Expected: FAIL (404, no such route).
- [ ] **Step 3: Implement** the port, the repository (`RelayDbContext.Database.CanConnectAsync`), the service and the function, named with `RerunFunction.NamePrefix` so the admin middleware checks it.
- [ ] **Step 4: Run them again.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(order-plane): answer /health/ready behind the admin door`.

### Task 2: one list of demo stores

**Files:**
- Move: `simulators/DemoData/DemoStore.cs`, `DemoMenuItem.cs`, `DemoStores.cs` to `simulators/GrabOrders/` (namespace `GrabOrders`)
- Modify: the `DemoData` files that use them (`using GrabOrders;`)
- Test: `order-plane/tests/OrderPlane.IntegrationTests/DemoDayTests.cs` (unchanged; must stay green)

- [ ] **Step 1: Move the three files** with `git mv`, change their namespace, and add the `using` where `DemoData` needs it.
- [ ] **Step 2: Run** `dotnet test order-plane/tests/OrderPlane.IntegrationTests --filter "FullyQualifiedName~DemoDayTests"`. Expected: PASS, the same as before the move.
- [ ] **Step 3: Commit** `refactor(simulators): keep the demo stores in GrabOrders, for the simulator too`.

### Task 3: the simulator

**Files:**
- Modify: `simulators/GrabSimulator/GrabSimulator.csproj` (references `GrabOrders`, `shared/AdminApi`, `shared/PosApi`; package `Microsoft.IdentityModel.JsonWebTokens`; links `aspire/AppHost/appsettings.json` as `local-settings.json`)
- Create in `simulators/GrabSimulator/`: `Program.cs` (replaces Hello World), `SimulatorSettings.cs`, `GrabClient.cs`, `ScenarioOrders.cs`, `SentOrder.cs`, `OrderRecord.cs`, `MockPosClient.cs`, `ReadyCheck.cs`, `LocalAdminToken.cs`, `Tally.cs`, `TallyResult.cs`, `Scenarios.cs`
- Test: `aspire/ScenarioTests/SimulatorTests.cs`, with `ScenarioTests.csproj` referencing `GrabSimulator`

**Interfaces:**
- Produces: `SimulatorSettings.Load(IReadOnlyDictionary<string,string?> environment) : SimulatorSettings`; `Scenarios(SimulatorSettings settings, TextWriter output)` with `BurstAsync(int count)`, `ResendAsync()`, `EditAsync()`, `InvalidAsync()`, `PosErrorAsync(int count)`, `PosOutageAsync(bool on)`, `ReadyAsync()`, `TallyAsync() : Task<TallyResult>`; `TallyResult(int OrdersSent, int Webhooks, int InPos, int ExpectedInPos, int KeptOut, int Lost, int WronglyInPos)` with `IsClean`.
- Settings come from the local file, overridden by `GrabSimulator__*` environment variables: `OrderPlaneUrl`, `MockPosUrl`, `ClientId`, `ClientSecret`, `PosKey`, `SwitchKey`, `AdminToken`, `RecordFile`, `TallyWait`, `Stores` (comma-separated Grab store IDs).

- [ ] **Step 1: Write the failing tests** in `SimulatorTests`, each with its own store from `TestStores.AddAsync` and its own record file:
  - `A_burst_is_tallied_in_the_pos_with_none_lost`: `BurstAsync(3)`, then `TallyAsync()` gives `OrdersSent 3, InPos 3, Lost 0`, `IsClean`.
  - `A_resend_and_an_edit_leave_one_pos_order_holding_the_newest_edit`: `ResendAsync()`, `EditAsync()`, then the tally gives `OrdersSent 2, Webhooks 7, InPos 2, Lost 0`, `IsClean`.
  - `Invalid_and_pos_error_orders_are_tallied_as_kept_out`: `InvalidAsync()`, `PosErrorAsync(2)`, then `KeptOut 3, WronglyInPos 0`, `IsClean`.
- [ ] **Step 2: Run them.** `dotnet test aspire/ScenarioTests --filter "FullyQualifiedName~SimulatorTests"`. Expected: FAIL (the types don't exist).
- [ ] **Step 3: Implement** the settings, the Grab client (token cached for its lifetime, `POST /webhooks/grab/orders`, reply time), the scenario orders (Grab-like IDs, Kopi Kita menu, made-up Malaysian customers, `GrabOrderSamples.Order`), the record (JSON lines, one per webhook, appended), the mock POS client (`GET /orders/{id}` with `X-Api-Key`, `PUT /switches/pos-outage` with `X-Switch-Key` for customer 1042), the ready check (5-second steps, 2 minutes), the local admin token, the tally (polls every 5 seconds until settled or `TallyWait`), and `Program.cs`'s commands with exit code 1 on a refused call or an unclean tally.
- [ ] **Step 4: Run them again.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(simulators): send each Grab scenario on command and tally the orders at the POS`.

### Task 4: the story, by hand and in docs

**Files:**
- Create: `simulators/demo.ps1`, `simulators/GrabSimulator/GrabSimulator.http`
- Modify: `docs/engineering/demo.md`, `docs/engineering/developer-experience.md`, `docs/adr/order-plane/0021-order-plane-testing.md` (the simulator's commands and targets; scenario tests share the order builder; action item 2), `docs/adr/general/0024-monorepo-layout.md` (GrabOrders holds the demo stores)

- [ ] **Step 1: Write `demo.ps1`.** `param([string] $Scenario = 'outage', [ValidateSet('Local','Azure')] [string] $Target = 'Local', [Parameter(ValueFromRemainingArguments)] $Rest)`. It builds the simulator once, then for Azure looks up the order plane and mock POS host names, the Key Vault, the admin API's client ID and an admin token with `az`, and sets the `GrabSimulator__*` variables for the child process only. `outage` runs demo.md's steps 0–10 with the two pauses; any other name runs that one command.
- [ ] **Step 2: Write the `.http` file:** the token request, then one webhook, against `localhost:7071` with the local client.
- [ ] **Step 3: Update the docs** listed above, then run `python .github/scripts/check_links.py .`. Expected: all links resolve.
- [ ] **Step 4: Prove it runs:** `aspire run`, Start `demo-data`, then `./simulators/demo.ps1 outage` with Enter at each pause. Expected: the tally prints `Lost: 0` and exits 0.
- [ ] **Step 5: Commit** `feat(simulators): tell the outage story with demo.ps1`.
