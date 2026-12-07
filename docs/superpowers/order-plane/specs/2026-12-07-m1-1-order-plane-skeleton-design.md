# M1.1 Order plane skeleton: design

- **Group:** order-plane
- **Builds on:** [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md) (ports and adapters, wiring only in `Program.cs`), [ADR-0009](../../../adr/general/0009-local-development.md) (telemetry set up once, with OpenTelemetry), the [M0.2 local run](../../general/specs/2026-12-05-m0-2-local-run-design.md) (`shared/ServiceDefaults`)
- **Plan:** [M1.1 order plane skeleton](../plans/2026-12-07-m1-1-order-plane-skeleton.md)

## Why

Every function in the order plane needs the same things around it:
- an HTTP call that fails gets a clean `500`, never a stack trace;
- settings are read into typed classes and checked when the app starts.

This skeleton wires them once, in `Program.cs`, so a function holds only its own job.

## Goals

- `Program.cs` reads as a short list of `Add…` and `Use…` calls, in the style of the owner's [OpenTelemetry project](https://github.com/irfaniskandar-23/opentelemetry/blob/main/src/OpenTelemetry.Api/Program.cs).
- An unhandled exception in an **HTTP** function is logged once and gets `500` with a ProblemDetails body.
- A helper registers an options class, bound to its configuration section and validated at startup.

## How a call travels

A Function App is two processes. The **host** is Microsoft's runtime: it receives the trigger, runs the bindings and scales the app, and is configured by `host.json`. The **worker** is our .NET code, configured by `Program.cs`. Neither one's settings affect the other ([Learn](https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#troubleshooting)).

```mermaid
sequenceDiagram
    autonumber
    participant C as Caller
    participant H as Functions host<br/>(host.json)
    participant M as HttpExceptionMiddleware<br/>(worker, HTTP triggers only)
    participant F as Function<br/>(worker)

    C->>H: HTTP request
    H->>M: Invocation
    M->>F: next()
    F-->>M: Reply, or an exception
    alt An exception
        M->>M: Log once
        M-->>H: 500 ProblemDetails, no exception text
    else A reply
        M-->>H: The function's reply
    end
    H-->>C: Response
```

A queue trigger skips the middleware. Its exception must reach the runtime, which abandons the message so Service Bus retries it ([ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)).

## What it builds

```
order-plane/src/OrderPlane.Functions/
├── Program.cs                          the wiring: a list of Add… and Use… calls
├── Extensions/OptionsExtensions.cs     AddValidatedOptions<T>(sectionName)
├── Middleware/HttpExceptionMiddleware.cs
└── host.json                           + "telemetryMode": "OpenTelemetry"
```

### `Program.cs`, the wiring

`Program.cs` is the only place that names the real classes ([ADR-0026 §5](../../../adr/order-plane/0026-order-plane-code-structure.md#5-wiring-dependency-injection)). Its shape after this step:

```csharp
FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();                         // already there: ASP.NET Core types for HTTP
builder.AddServiceDefaults();                                       // already there: OpenTelemetry, logging, health checks

// HTTP triggers only: a queue trigger must throw, so the runtime retries its message (ADR-0026 §1).
builder.UseWhen<HttpExceptionMiddleware>(context =>
    context.FunctionDefinition.InputBindings.Values
        .First(binding => binding.Type.EndsWith("Trigger", StringComparison.Ordinal)).Type == "httpTrigger");

builder.Build().Run();
```

| Call | Comes from | Source |
|---|---|---|
| `ConfigureFunctionsWebApplication()`, `AddServiceDefaults()` | M0.2, unchanged | [M0.2 spec](../../general/specs/2026-12-05-m0-2-local-run-design.md) |
| `UseWhen<T>(predicate)` | The worker's middleware pipeline | [Learn](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#middleware) |

Settings get one line each, `builder.Services.AddValidatedOptions<T>(T.SectionName)`, added with the code that reads them.

### `HttpExceptionMiddleware`

It calls `next()` inside a `try`. On an exception, it:
1. logs the exception once, at error level;
2. replies `500` with ProblemDetails. The body never carries the exception's message or stack trace, because callers are outside parties and a message can name a table or a vault. The detail stays in the log.

It sets the reply as the function's result (`context.GetInvocationResult().Value`, an `ObjectResult`), not by writing the response after `next()`, which Learn says isn't reliable with ASP.NET Core integration ([Learn](https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#middleware)). An `ObjectResult` needs no `AddProblemDetails()`.

It follows the owner's `GlobalExceptionHandler`, moved from ASP.NET Core's exception handler to the worker's pipeline. It's named for what it catches: HTTP calls only, so not "global".

### `OptionsExtensions.AddValidatedOptions<T>(sectionName)`

It binds the section, validates its data annotations, and validates on start, so a missing setting stops the app at startup instead of failing a call later ([Learn](https://learn.microsoft.com/dotnet/core/extensions/options-library-authors#configuration-section-path-parameter)). It's the owner's helper, unchanged.

An options class lives next to the code that reads it, not in a shared folder: when `Core/` reads one, it stays in `Core/`, which never depends on anything outside it ([ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)). Only the registration is in `Program.cs`.

A live setting that comes from Key Vault exists only once the vault does. Validating it on start would stop the live app, and fail the deploy's alive check ([ADR-0025 §7](../../../adr/general/0025-ci-cd-and-deployment.md#7-after-a-deploy-the-alive-check-when-something-breaks-revert)), so whoever adds such a setting decides how it's checked.

### `host.json`

It gets `"telemetryMode": "OpenTelemetry"`, so the host is ready for the telemetry work in [Q17](../../../open-questions.md#to-decide). By default the host sends its telemetry with the classic Application Insights SDK, which can't join our code's spans ([Learn](https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto)). Nothing in the worker changes for it now. Log levels follow the same split: `host.json` filters the host's logs, and the worker's `appsettings.json` filters ours.

### Docs in the same pull request

[ADR-0026 §1](../../../adr/order-plane/0026-order-plane-code-structure.md#1-ports-and-adapters-in-one-project)'s folder tree and [`order-plane/CLAUDE.md`](../../../../order-plane/CLAUDE.md) gain `Extensions/` and `Middleware/`.

## Approaches

| Choice | Options | Picked | Why |
|---|---|---|---|
| Error handling | **A.** ASP.NET Core's `UseExceptionHandler` with an `IExceptionHandler`, as in the owner's Web API. **B.** A Functions worker middleware. | B | A Function App has no `WebApplication` to call `UseExceptionHandler` on. Its invocations run through the worker's own middleware pipeline. |
| Where the middleware runs | **A.** Every function. **B.** HTTP triggers only. | B | Catching a queue trigger's exception would stop Service Bus retrying it, and lose orders. |
| Registering the middleware | **A.** An extension method of its own. **B.** One `UseWhen` line in `Program.cs`. | B | The extension would wrap a single call. The owner's `Program.cs` calls `UseExceptionHandler()` directly too. |
| Telemetry | **A.** Wire it now: the host's switch, plus the worker's invocation spans. **B.** Only the host's switch in `host.json`. | B | The owner's call: telemetry is decided as a whole in [Q17](../../../open-questions.md#to-decide). `AddServiceDefaults()` already gives the worker OpenTelemetry and logging ([ADR-0009](../../../adr/general/0009-local-development.md)). |
| Folders | `Setup/`; or `Extensions/` and `Middleware/` | `Extensions/` and `Middleware/` | A folder is named after what's in it. |
| Where an options class lives | **A.** A top-level `Configuration/` folder, as in the owner's project. **B.** Next to the code that reads it. | B | `Core/` never depends on anything outside it. |

## Not in M1.1

| Item | Why |
|---|---|
| `Functions/`, `Core/` and `Adapters/` folders, and any options class | Each arrives with the first code that goes in it |
| Tests for the middleware | The owner's call: it's a thin layer over .NET's own pieces |
| Joining the host's and the worker's spans (`UseFunctionsWorkerDefaults()`), and marking a failed call's span | With the rest of the telemetry, [Q17](../../../open-questions.md#to-decide) |
| Sending live telemetry to Application Insights | Decided before M3, as [Q17](../../../open-questions.md#to-decide) |

## How it's checked

- The build passes, with `.editorconfig`'s rules.
- The existing scenario test still passes, so the app still starts with the host's new telemetry mode.

## Left to the builder

- Exact package versions: the latest stable releases when the plan runs, in `Directory.Packages.props` only.
- How the middleware reaches `HttpContext` in the worker, following Learn's middleware page.

## Notes

- **The host will likely see a caught exception as a success.** The middleware replies instead of throwing, so the Functions host is expected to record the invocation as succeeded. The `500` and the error log still show the failure.
