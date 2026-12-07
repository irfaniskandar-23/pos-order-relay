# M1.5 Request shape check: design

- **Group:** order-plane
- **Builds on:** [ADR-0022](../../../adr/order-plane/0022-order-plane-security.md), [ADR-0026](../../../adr/order-plane/0026-order-plane-code-structure.md) (`Middleware/`), [M1.2](2026-12-07-m1-2-token-endpoint-design.md)
- **Plan:** [M1.5 Request shape check](../plans/2026-12-07-m1-5-request-shape-check.md)

## Why

Junk is refused at the door, before any function or order processing runs. The coming Grab webhook, and the token endpoint today, only ever see requests that carry a JSON body.

## Goals

- A POST, PUT or PATCH whose `Content-Type` isn't JSON gets `415 Unsupported Media Type`.
- A POST, PUT or PATCH that can't have a body gets `400 Bad Request`.
- Neither reaches the function. Every HTTP function, including ones not written yet, gets the check without asking for it.
- Every reply with a body is JSON: `application/json`, or `application/problem+json` for errors ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)). Tests hold it, because a function returning a `string` would silently reply `text/plain`.

## Not in M1.5

| Item | Why |
|---|---|
| Checking `Content-Length` against the body | The web server already refuses an invalid, repeated or short `Content-Length` with `400`, before the app runs ([Learn: Kestrel security](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/security-considerations#content-length-validation)). Nothing to build. |
| A body size limit | [Q15](../../../open-questions.md), unchanged |
| Whether the door runs before or after the webhook's token check | Decided with the webhook. Today the door comes first, so junk without a token gets `415` or `400` before `401`. The body is never read, so nothing leaks either way. |
| Validating the JSON itself | Each function's job: the token endpoint already answers `400 invalid_request` |

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **Chosen** | Worker middleware in `Middleware/`, registered in `Program.cs` for HTTP triggers only, like `HttpExceptionMiddleware` | One place, and new functions are covered automatically |
| | A helper each function calls first | Easy to forget, and a function holds no logic ([order-plane/CLAUDE.md](../../../../order-plane/CLAUDE.md) rule 3) |
| | The content-type check inside the token function only | Smallest, but the webhook would need its own copy |

## Design

`Middleware/RequestShapeMiddleware.cs`, registered by `UseRequestShapeCheck()` after `UseHttpExceptionHandling()`:

| Step | Refuses when | Reply |
|---|---|---|
| Method | Only POST, PUT and PATCH are checked. Every other method passes. | |
| Body | `IHttpRequestBodyDetectionFeature.CanHaveBody` is `false`: no `Content-Length` and no chunked encoding, or `Content-Length: 0` ([Learn](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.http.features.ihttprequestbodydetectionfeature.canhavebody)) | `400` |
| Content type | The media type isn't `application/json`. Parameters such as `; charset=utf-8` and any letter case are accepted, so Grab's real orders are never refused for spelling. | `415` |

- **The reply is a `ProblemDetails`**, set as the invocation result without calling the function, the same way `HttpExceptionMiddleware` writes its `500`.
- **The body check comes first:** a request with no body has nothing to describe, so its content type doesn't matter.
- **ADR-0022 first:** a short "What the door refuses" part, including why `Content-Length` is the server's job.

## Tests

Scenario tests against the token endpoint through Aspire: `text/plain` gets `415`, `application/json; charset=utf-8` gets through, and an empty POST gets `400`.

Every scenario test that gets a reply with a body also checks its `Content-Type` is `application/json` or `application/problem+json`: the token's `200`, `400` and `401`, the door's `400` and `415`, and `/alive`. Middleware can't force the header, because writing the response after the function runs isn't reliable with ASP.NET Core integration (the same reason `HttpExceptionMiddleware` sets a result).

## Left to the builder

- The `ProblemDetails` titles' wording.
- Confirming in the plan that the worker's `HttpContext` carries `IHttpRequestBodyDetectionFeature` under ASP.NET Core integration, or using the equivalent `Content-Length` and `Transfer-Encoding` check if it doesn't.
