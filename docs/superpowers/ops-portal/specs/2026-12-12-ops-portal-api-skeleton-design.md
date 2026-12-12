# The ops portal API's skeleton

**Milestone:** [M3 Ops portal](../../../product/prd.md#phase-1-milestones). **Chosen by the owner, 2026-12-12:** the skeleton is its own pull request, and the sign-in check is the next one.

## Why

[ADR-0027](../../../adr/ops-portal/0027-ops-portal-code-structure.md) decides how the portal's API code is organized. Today `OpsPortal.Api` is a template app that answers "Hello World" and `/alive`. Before any feature lands, it needs the pieces every later pull request builds on: its rules for whoever works in it, a test project, and one shape for every error.

## Goals

- **Every error is Problem Details JSON**, never an HTML page or a stack trace ([ADR-0027 §4](../../../adr/ops-portal/0027-ops-portal-code-structure.md#4-errors-problem-details-never-a-stack-trace)). That covers an unknown route, an error result and an unhandled exception.
- **A test project, `OpsPortal.ApiTests`,** runs the real app in memory and sends it HTTP requests. It needs no database and no Docker, so CI runs it with the build.
- **`ops-portal/CLAUDE.md`** holds the portal's rules from ADR-0027, like [order-plane/CLAUDE.md](../../../../order-plane/CLAUDE.md) does for the order plane.
- **Q10's API half is recorded** in ADR-0027: unit tests with fakes, and in-memory API tests through the real pipeline.

## Not in this pull request

| Topic | Where it goes |
|---|---|
| The identity handler, `DevSignIn`, the `/api` lock and `GET /api/me` ([Q9](../../../open-questions.md)) | The next pull request |
| The unit test project | When the first service exists |
| Database tests in Testcontainers | With the `ops` views and the first orders endpoint |
| Q10's React half: the component test runner | When the React app is created |
| Returning the trace ID in an error ([Q19](../../../open-questions.md)) | With Application Insights ([Q17](../../../open-questions.md)) |

## Design

### Errors

`Program.cs` gets the three calls Learn gives for a controller API ([Learn: problem details service](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling-api?tabs=controllers#problem-details)):

| Call | What it does |
|---|---|
| `AddProblemDetails()` | Registers the service that writes Problem Details |
| `UseExceptionHandler()` | Turns an unhandled exception into a `500` Problem Details, with no exception text outside Development |
| `UseStatusCodePages()` | Gives a body to any error response that has none, such as the `404` for an unknown route, and the `401` the sign-in check will return |

- **`AddControllers()` and `MapControllers()` are added now**, so the first controller in the next pull request only adds a class. There are no controllers yet.
- **"Hello World" at `/` stays** until the React page replaces it.

### Tests

`ops-portal/tests/OpsPortal.ApiTests` starts the app with `WebApplicationFactory` ([Learn](https://learn.microsoft.com/aspnet/core/test/integration-tests)).

- **The tests run the app as Production.** `WebApplicationFactory` uses Development unless told otherwise, and Development shows exception details. Production is what Azure runs.
- **A throwing route exists only in the test project:** a small controller added to the app through `AddApplicationPart` in `ConfigureTestServices`. The app itself ships no route that throws.

| Test | Expected |
|---|---|
| An unknown `/api` route | `404`, `application/problem+json` |
| A route that throws | `500`, `application/problem+json`, and the body doesn't contain the exception's message |
| `/alive` | `200`, as before |

- **CI runs the project with the build**, in the pull request workflow and in the deploy workflow, next to the order plane's unit tests.

### Docs

- **ADR-0027:** a new §7, "Tests", records Q10's API half, and action item 2 is split between this pull request and the next.
- **[open-questions.md](../../../open-questions.md):** Q10 narrows to the React test runner.
