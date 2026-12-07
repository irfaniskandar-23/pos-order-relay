# M1.5 Request shape check: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The order plane refuses a POST, PUT or PATCH without a JSON body before any function runs, and every reply with a body is JSON.

**Architecture:** One worker middleware in `Middleware/`, registered for HTTP triggers only, sets a `ProblemDetails` result instead of calling the function. Scenario tests through Aspire prove the refusals and the reply types.

**Tech Stack:** .NET 10 Azure Functions isolated worker with ASP.NET Core integration, Aspire testing, xUnit v3.

**Spec:** [M1.5 Request shape check: design](../specs/2026-12-07-m1-5-request-shape-check-design.md). Read it first.

**Branch:** `feat/m1-5-request-shape-check`, from `main`.

## Global Constraints

- Code follows [.claude/rules/code-style.md](../../../../.claude/rules/code-style.md) and [comments.md](../../../../.claude/rules/comments.md): block bodies, no ternary, one step per line, `///` only.
- Only POST, PUT and PATCH are checked. Every other method passes untouched.
- The media type must be `application/json`, compared ignoring case. Parameters (`; charset=utf-8`) are allowed.
- No body: `400`. Not JSON: `415`. The body check runs first.
- Replies with a body are `application/json` or `application/problem+json`.
- `dotnet build PosOrderRelay.slnx` passes with no warnings before every commit.

## Review Focus

- A body sent chunked, with no `Content-Length`, must pass: `CanHaveBody` is `true` for it. Test in Task 2.
- A body with no `Content-Type` header at all must get `415`. Test in Task 2.
- `Application/JSON` in mixed case must pass. Test in Task 2.
- Setting the invocation result **without** calling `next` must reach the caller under ASP.NET Core integration. `HttpExceptionMiddleware` only sets it after `next` threw. The `415` and `400` tests prove it. If they get the function's reply instead, stop and report.
- `GET /alive` sends no body and no content type, and must still answer `200`. The existing `/alive` test covers it, with Task 3's content-type assertion added.

---

### Task 1: ADR-0022 records what the door refuses

**Files:**
- Modify: `docs/adr/order-plane/0022-order-plane-security.md`: a new `### 7. What the door refuses` after §6, and the date line.
- Add: the spec and this plan, already written.

- [ ] **Step 1: Write §7.** Three bullets:
  - A POST, PUT or PATCH that can't have a body gets `400`; one whose media type isn't `application/json` gets `415`. Parameters and letter case are ignored, so a real Grab order is never refused for spelling. A worker middleware does it before any function runs.
  - A mismatched, repeated or short `Content-Length` is the web server's job: Kestrel refuses it before the app runs ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/security-considerations#content-length-validation)).
  - `Accept` isn't checked: every reply is JSON whatever the caller asks for, and refusing `Accept: */*` could block real orders.
- [ ] **Step 2: Append to the date line:** `Revised 2026-12-07: what the door refuses (§7).`
- [ ] **Step 3: Run the link check.** Run: `python .github/scripts/check_links.py .` Expected: `all links and anchors resolve`.
- [ ] **Step 4: Commit.**

```bash
git add docs/adr/order-plane/0022-order-plane-security.md docs/superpowers/order-plane/specs/2026-12-07-m1-5-request-shape-check-design.md docs/superpowers/order-plane/plans/2026-12-07-m1-5-request-shape-check.md
git commit -m "docs(order-plane): record what the door refuses (M1.5)"
```

### Task 2: the request shape middleware

**Files:**
- Create: `order-plane/src/OrderPlane.Functions/Middleware/RequestShapeMiddleware.cs`
- Modify: `order-plane/src/OrderPlane.Functions/Extensions/MiddlewareExtensions.cs`: add `UseRequestShapeCheck`.
- Modify: `order-plane/src/OrderPlane.Functions/Program.cs`: call it after `UseHttpExceptionHandling()`.
- Create: `aspire/ScenarioTests/RequestShapeTests.cs`
- Create: `aspire/ScenarioTests/Replies.cs`

**Interfaces:**
- Produces: `internal static class Replies` with `public static void AssertJson(HttpResponseMessage response)`, used by Task 3. It asserts `response.Content.Headers.ContentType?.MediaType` is `application/json` or `application/problem+json`.
- Produces: `public static FunctionsApplicationBuilder UseRequestShapeCheck(this FunctionsApplicationBuilder builder)`.

- [ ] **Step 1: Write `Replies.AssertJson`**, then the failing tests in `RequestShapeTests(RunningSystem system)`. Each posts to `/oauth/token` with `system.App.CreateHttpClient("order-plane")`, using a valid token request body built as in `TokenEndpointTests.AskForToken`:

| Test | Request | Asserts |
|---|---|---|
| `Text_that_isnt_json_is_refused` | Body as `StringContent(json, UTF8, "text/plain")` | `415`, `Replies.AssertJson` |
| `A_body_without_a_content_type_is_refused` | `ByteArrayContent` of the JSON, no `Content-Type` | `415` |
| `An_empty_post_is_refused` | `PostAsync("/oauth/token", null)` | `400`, `Replies.AssertJson` |
| `Json_with_a_charset_gets_through` | `StringContent(json, UTF8, "application/json")`, which sends `; charset=utf-8` | `200` |
| `Json_in_mixed_case_gets_through` | Content type set to `MediaTypeHeaderValue("Application/JSON")` | `200` |
| `A_chunked_json_body_gets_through` | `StreamContent` over the JSON bytes, `application/json`, `Headers.TransferEncodingChunked = true` on the request | `200` |

- [ ] **Step 2: Run the tests to see them fail.** Run: `dotnet test --project aspire/ScenarioTests` (Docker must be running). Expected: the three refusal tests FAIL (they get `400 invalid_request` or `200` from the function). The three pass-through tests already pass.

- [ ] **Step 3: Implement `RequestShapeMiddleware : IFunctionsWorkerMiddleware`**, `internal sealed`, in `OrderPlane.Functions.Middleware`.
  - `Invoke(FunctionContext context, FunctionExecutionDelegate next)`: read `context.GetHttpContext()`. If it's null, or the method isn't POST, PUT or PATCH (`HttpMethods.IsPost`, `IsPut`, `IsPatch`), call `next`.
  - **Body:** `HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()`. If the feature is missing, treat the body as present when `ContentLength > 0` or `Transfer-Encoding` contains `chunked`. No body: refuse with `400`.
  - **Media type:** `MediaTypeHeaderValue.TryParse(request.ContentType, out ...)` (`Microsoft.Net.Http.Headers`), then compare `MediaType` with `application/json` using `StringComparison.OrdinalIgnoreCase`. Otherwise, refuse with `415`.
  - **Refuse:** set `context.GetInvocationResult().Value` to an `ObjectResult` holding a `ProblemDetails` with `Status` and a short `Title`, and don't call `next`. The same shape as `HttpExceptionMiddleware.CreateServerError`.
  - `/// <summary>`: refuses a request without a JSON body before the function runs (ADR-0022 §7).
- [ ] **Step 4: Add `UseRequestShapeCheck`** in `MiddlewareExtensions`, `builder.UseWhen<RequestShapeMiddleware>(IsHttpTrigger)`, with the one-line summary "Refuses a POST, PUT or PATCH without a JSON body (ADR-0022 §7)." Call it in `Program.cs` on the line after `builder.UseHttpExceptionHandling();`.
- [ ] **Step 5: Run the tests to see them pass.** Run: `dotnet build PosOrderRelay.slnx`, then `dotnet test --project aspire/ScenarioTests`. Expected: all pass, including the existing `TokenEndpointTests` and `LocalRunTests`.
- [ ] **Step 6: Commit.**

```bash
git add order-plane/src/OrderPlane.Functions aspire/ScenarioTests/RequestShapeTests.cs aspire/ScenarioTests/Replies.cs
git commit -m "feat(order-plane): refuse requests without a JSON body (M1.5)"
```

### Task 3: every reply is JSON

**Files:**
- Modify: `aspire/ScenarioTests/TokenEndpointTests.cs`
- Modify: `aspire/ScenarioTests/LocalRunTests.cs`

**Interfaces:**
- Consumes: `Replies.AssertJson(HttpResponseMessage)` from Task 2.

- [ ] **Step 1: Add `Replies.AssertJson(response)`** to `The_local_client_gets_a_token` (`200`) and `A_wrong_secret_is_refused` (`401`).
- [ ] **Step 2: Add `A_request_missing_fields_is_refused`** to `TokenEndpointTests`: post `{}` as `application/json`, then assert `400`, `invalid_request` and `Replies.AssertJson`.
- [ ] **Step 3: In `LocalRunTests`**, replace `GetFromJsonAsync` for `/alive` with `GetAsync`, call `Replies.AssertJson`, then read the body with `ReadFromJsonAsync<AliveResponseDto>`, keeping the existing equality assertion.
- [ ] **Step 4: Run.** Run: `dotnet test --project aspire/ScenarioTests`. Expected: all pass. If one reply isn't JSON, fix the function, not the test.
- [ ] **Step 5: Commit.**

```bash
git add aspire/ScenarioTests
git commit -m "test(scenario): every reply with a body is JSON (M1.5)"
```
