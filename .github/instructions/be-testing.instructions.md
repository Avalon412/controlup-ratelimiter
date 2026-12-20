---
applyTo: 'src/**,tests/**'
description: 'Backend testing strategy: workflow, tooling, placement, what to test and what to avoid. Read after implementing functionality in src/ and before writing or changing any test.'
---

# Backend Testing

## Workflow

- After implementing main functionality, **propose** tests for it before finishing the task: list the test cases, target project and folder for each, and any packages to add.
- Do not write the tests unless the developer agrees. The developer decides whether to implement tests now or later, after the whole feature is delivered.
- If tests are deferred, add the proposed cases to **Next** in `implementation-context.instructions.md` so they are not lost.

## Placement

Structure is locked (`be-project-structure.instructions.md`); tests mirror the folders of the project under test.

| Project                         | Scope                                                                                         |
|---------------------------------|-----------------------------------------------------------------------------------------------|
| `RateLimiter.Core.Tests`        | Pure Core logic only (plan -> limit mapping, result invariants). No tests for trivial records/enums. |
| `RateLimiter.Web.Tests`         | Middleware / `ErrorResponse` unit tests with `DefaultHttpContext` and faked Core abstractions. |
| `RateLimiter.Integration.Tests` | Infrastructure (incl. `ConfigApiKeyStore`, DI, seed file), Redis limiter + Lua, end-to-end pipeline. |

- There is no `Infrastructure.Tests` project: Infrastructure tests go to `Integration.Tests/Infrastructure/<Feature>/`, even when they need no Redis.

## Tooling

- **xUnit v3** (`xunit.v3`). Use `TestContext.Current.CancellationToken`; use an assembly fixture to share one Redis container.
- **Testcontainers.Redis** (+ `Testcontainers.Xunit`) for anything touching Redis.
- **Microsoft.AspNetCore.Mvc.Testing** (`WebApplicationFactory<Program>`) for in-process pipeline tests; Redis-backed ones live in Integration.Tests. If `Program` is not accessible, add `public partial class Program;`.
- **Fakes**: no hand-written fakes; use **NSubstitute** (`Substitute.For<IApiKeyStore>()`, `IRateLimiter`, `RequestDelegate` for the `next` delegate). `await` `Received(...)` checks on `Task`-returning members.
- **Assertions**: xUnit `Assert` (Shouldly or AwesomeAssertions acceptable).

## Naming

- Test methods: `<Subject>_<WhatShouldHappen>[_<Precondition>]`, parts separated by underscores, words inside a part in PascalCase.
- `Subject` is the method under test (`InvokeAsync`, `AcquireAsync`, `Find`), or the class/entity/endpoint for end-to-end tests (`GetPing`, `OpenApiDocument`).
- `Precondition` starts with `When` (or `For` for theory inputs) and may be omitted when there is none.
- Example: `InvokeAsync_Returns401WithoutCallingNext_WhenHeaderIsMissing`.

## Do

- Middleware unit tests: `DefaultHttpContext` with `Response.Body = new MemoryStream()`; assert status, headers, whether `next` was called, and `HttpContext.Items`.
- Assert the error contract on raw JSON (`JsonDocument`): camelCase names, no extra properties, `errors` is `[]`, `status` equals response status.
- Use a unique API key per Redis test (`$"test-{Guid.NewGuid():N}"`) so tests run in parallel without `FLUSHDB`.
- Tests that provoke an expected error (e.g. Redis unreachable -> 503) must silence logging on their own factory (`ConfigureLogging(l => l.ClearProviders())`), so any `Exception` in test output is a real problem.
- Tests that pause or stall the shared Redis (`CLIENT PAUSE`) go in a `DisableParallelization` collection so they cannot cause timeouts in parallel tests.
- Make the limiter window/limit injectable so integration tests can use short windows.
- Distributed behaviour: run the limiter through **3 separate `ConnectionMultiplexer`s** on one Redis container.
- Required limiter coverage (Integration.Tests, real Redis):
  - burst on a fresh key: exactly N allowed, then 429;
  - concurrency: N x 3 parallel requests (`Task.WhenAll`) across 3 instances -> exactly N allowed;
  - sliding window: exhausting the budget across a window boundary must not leak (would pass under fixed window);
  - honest `Retry-After-Ms`: wait exactly `Retry-After-Ms`, next request succeeds;
  - no starvation: sustained over-limit traffic still gets N allowed per window;
  - `X-RateLimit-Limit` / `X-RateLimit-Remaining` present on every valid-key response, `Remaining` decreasing.

## Avoid

- Mocking StackExchange.Redis (`IDatabase`) to test the Lua script — atomicity and Redis `TIME` only exist in real Redis.
- `FakeTimeProvider` / fake clocks for the limiter — time comes from Redis `TIME`.
- `Thread.Sleep` / real waits in unit tests; keep real waits to the few Retry-After / sliding-window integration tests.
- Shared seed keys (`free-001`, ...) in Redis tests — parallel tests drain each other's budget.
- Exact `Remaining` assertions in timing-sensitive tests; assert within a single burst or use bounds.
- Driving `docker compose` / nginx from xUnit; that is a manual smoke check.
- Eager Redis connection at startup in `AddRateLimiterInfrastructure` — it forces Redis on every `WebApplicationFactory` test; connect lazily or allow overriding the connection string.
- FluentAssertions v8 (commercial license) and Moq.
- Hand-written fakes/spies for Core abstractions (use NSubstitute).

## Build constraints

- `Directory.Build.props` applies to tests: `TreatWarningsAsErrors` makes xUnit analyzer warnings (e.g. xUnit1051 missing cancellation token, xUnit1031 blocking calls) and `IDE0005` unused usings fail the build.
- Run `dotnet format RateLimiter.slnx`, then `dotnet build` and `dotnet test`.
- Tests run on Microsoft.Testing.Platform (`global.json`): do not add `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio` or `coverlet.collector` (VSTest-only); use MTP options (`--filter-class`, `--filter-method`) instead of `--filter`.
