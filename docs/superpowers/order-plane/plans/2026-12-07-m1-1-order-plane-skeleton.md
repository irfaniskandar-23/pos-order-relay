# M1.1 Order plane skeleton: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Function App gets its wiring: an HTTP-only exception middleware, a helper for validated options, and the host's telemetry mode.

**Architecture:** `Program.cs` stays the only place that names real classes ([ADR-0026 §5](../../../adr/order-plane/0026-order-plane-code-structure.md#5-wiring-dependency-injection)). The middleware runs in the worker's own pipeline, registered with `UseWhen` for HTTP triggers only.

**Tech Stack:** Azure Functions isolated worker with ASP.NET Core integration (`Microsoft.Azure.Functions.Worker`, `…Extensions.Http.AspNetCore`), `Microsoft.Extensions.Options`. No new packages.

**Spec:** [M1.1 order plane skeleton: design](../specs/2026-12-07-m1-1-order-plane-skeleton-design.md). Read it first.

## Global Constraints

- No package versions in any `.csproj`; none are added in this step.
- `TreatWarningsAsErrors` and `.editorconfig` are enforced by the build: it must show `0 Warning(s)`.
- No `Functions/`, `Core/` or `Adapters/` folders, no options class, no telemetry in the worker (the spec's "Not in M1.1").
- No tests for the middleware (the owner's call).
- Nothing is committed until the owner has reviewed the change.

## Review Focus

1. **A queue trigger's exception must still reach the runtime.** No queue trigger exists yet, so nothing runs it; the reviewer checks that the `UseWhen` predicate matches only a function whose trigger binding is `httpTrigger`, as in [Learn's example](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#middleware).
2. **The `500` body never carries the exception's message or stack trace.** Pinned by the manual check in Task 1, step 4.
3. **A function that doesn't throw is untouched.** Pinned by `/alive` still answering `200` (Task 1, step 4, and the scenario test's health wait).
4. **The reply is set through the invocation result, not written after `next()`.** Learn warns that writing the response after `next()` isn't reliable with ASP.NET Core integration. Checked in review.
5. **A client that disconnects** raises `OperationCanceledException`, which this middleware logs as an error and answers `500` to a caller that has gone. Accepted for now; not pinned.

---

### Task 1: The wiring

**Files:**
- Create: `order-plane/src/OrderPlane.Functions/Middleware/HttpExceptionMiddleware.cs`
- Create: `order-plane/src/OrderPlane.Functions/Extensions/OptionsExtensions.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Program.cs`, `order-plane/src/OrderPlane.Functions/host.json`
- Modify (docs): [ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)'s folder tree, [`order-plane/CLAUDE.md`](../../../../order-plane/CLAUDE.md)

**Interfaces:**
- Produces: `public static OptionsBuilder<T> AddValidatedOptions<T>(this IServiceCollection services, string sectionName) where T : class`, in namespace `Microsoft.Extensions.DependencyInjection`, as in the owner's project.
- Produces: `internal sealed class HttpExceptionMiddleware(ILogger<HttpExceptionMiddleware> logger) : IFunctionsWorkerMiddleware`.

- [ ] **Step 1: Add `HttpExceptionMiddleware`**

`Invoke(FunctionContext context, FunctionExecutionDelegate next)` awaits `next(context)` in a `try`. On an exception:
- log it once: `logger.LogError(exception, "Request failed: {ExceptionType}", exception.GetType().Name)`;
- set `context.GetInvocationResult().Value` to an `ObjectResult` with `StatusCode = 500` and a `ProblemDetails` of `Status = 500`, `Title = "An unexpected error occurred."`, `Detail = "The request could not be completed."`. Nothing from the exception goes in it.

A comment says why it doesn't rethrow, and why it sets the invocation result instead of writing the response ([Learn's tip](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#middleware)).

- [ ] **Step 2: Add `OptionsExtensions.AddValidatedOptions<T>`**

`AddOptions<T>().BindConfiguration(sectionName).ValidateDataAnnotations().ValidateOnStart()`, with the owner's summary and [Learn link](https://learn.microsoft.com/dotnet/core/extensions/options-library-authors#configuration-section-path-parameter).

- [ ] **Step 3: Wire `Program.cs` and `host.json`**

`Program.cs` takes the spec's shape, minus `AddProblemDetails()`: the middleware's `ObjectResult` doesn't need it. The predicate follows Learn's example:

```csharp
// HTTP triggers only: a queue trigger must throw, so the runtime retries its message (ADR-0026 §1).
builder.UseWhen<HttpExceptionMiddleware>(context =>
    context.FunctionDefinition.InputBindings.Values
        .First(binding => binding.Type.EndsWith("Trigger", StringComparison.Ordinal)).Type == "httpTrigger");
```

`host.json` gains `"telemetryMode": "OpenTelemetry"` at the root, next to `version`.

Run: `dotnet build PosOrderRelay.slnx`
Expected: `Build succeeded`, `0 Warning(s)`, `0 Error(s)`.

- [ ] **Step 4: Check it by hand, then remove the trial function**

Add a temporary HTTP function, `GET /throw`, that throws `InvalidOperationException("secret table name")`. With `aspire run` (Docker running), call both:
- `GET /throw` answers `500`, and its body is the ProblemDetails above, without "secret table name". The order plane's console log shows the error once.
- `GET /alive` still answers `200`.

Delete the trial function. Run `dotnet build PosOrderRelay.slnx` again: `0 Warning(s)`.

- [ ] **Step 5: Run the scenario test**

Run: `dotnet test aspire/ScenarioTests` (Docker running)
Expected: passed. The app still starts with the host's new telemetry mode.

- [ ] **Step 6: Update the docs**

- ADR-0026 §1's tree gains `Extensions/` ("helpers `Program.cs` calls to register things") and `Middleware/` ("worker middleware, such as the HTTP exception handler"). The date line adds "Revised 2026-12-07: `Extensions/` and `Middleware/`".
- `order-plane/CLAUDE.md` rule 9 names the two folders.
- The spec's `Program.cs` shape drops `AddProblemDetails()`, with the reason.

Run: `python .github/scripts/check_links.py .`
Expected: `all links and anchors resolve`.

- [ ] **Step 7: Stop for the owner's review.** No commit.
