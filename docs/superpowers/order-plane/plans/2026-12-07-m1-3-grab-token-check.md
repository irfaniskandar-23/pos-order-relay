# M1.3 Grab token check: implementation plan

**Spec:** [M1.3 Grab token check: design](../specs/2026-12-07-m1-3-grab-token-check-design.md). Read it first.

**Branch:** `feat/m1-3-grab-token-check`, stacked on `feat/m1-2-token-endpoint`.

## Task 1: the decision and the check

**Files:** `Functions/Access/AccessDecision.cs`, `Functions/Access/GrabTokenCheck.cs`

- [x] `AccessDecision`: `Allowed`, `MissingToken`, `InvalidToken`, `InsufficientScope`.
- [x] `GrabTokenCheck`: read the bearer token, validate it, then check `platform` and `scope`.

## Task 2: the wiring

**Files:** `Extensions/OAuthExtensions.cs`

- [x] Register `GrabTokenCheck` as a singleton, built with the signing key's public half.

## Task 3: tests

**Files:** `tests/OrderPlane.UnitTests/Access/GrabTokenCheckTests.cs`, `Access/OAuthWiringTests.cs`

- [x] One test per row of the spec's table, including a token signed with HS256 and one with `typ` `JWT`.
- [x] A token from `TokenService` passes the check, both built by `AddOAuth` in Development.
- [x] `dotnet build PosOrderRelay.slnx` and `dotnet test --project order-plane/tests/OrderPlane.UnitTests` pass.
