---
applyTo: '**'
description: 'Implementation log and current state of the distributed API rate limiter. Read at the start of every session; update after completing each task.'
---

# Implementation Context

Keep this file current: after finishing a task, update **Current state**, append to **Done**, and adjust **Next**.
Architecture and folder rules live in `be-project-structure.instructions.md`; do not duplicate them here.

## Assignment (summary)

- Header `X-Api-Key`; each key has its own budget, limit from its plan: Free = 10 req/s, Pro = 100 req/s.
- Keys/plans seeded from config; fixed at runtime. Missing/unknown key -> 401.
- Sliding window (exact over any rolling period; fixed window not acceptable).
- Consistent across >= 3 instances behind a load balancer.
- Every response with a valid key: `X-RateLimit-Limit`, `X-RateLimit-Remaining`; 429 also has `Retry-After`.
- `GET /api/ping` -> 200, called through the load balancer.
- No race leaks under concurrency; `Retry-After` must be honest (retry after waiting succeeds).
- Out of scope: real auth, key admin, DB, per-IP/endpoint/global limits, metrics, TLS, k8s, CI/CD.
- Deliverable: GitHub repo runnable and testable with `docker compose up`.

## Current state

- Solution `RateLimiter.slnx` (the only solution file) with 6 projects on `net11.0`, references wired per dependency rules, builds clean.
- Implemented: Core `Plan`/`ApiKeyInfo`/`IApiKeyStore`; Infrastructure `ConfigApiKeyStore` (fails fast on empty/duplicate/blank keys) + `AddRateLimiterInfrastructure`; Web `ApiKeyAuthenticationMiddleware` (401 on `/api/*`, stores `ApiKeyInfo` in `HttpContext.Items`), `ErrorResponse`, `GET /api/ping`, OpenAPI (`/openapi/v1.json`) + Swagger UI (`/swagger`, always on) with `X-Api-Key` security scheme.
- Seed keys: `src/RateLimiter.Web/apikeys.json` (`free-001..050`, `pro-001..050`), loaded via `AddJsonFile`.
- Error contract: `be-error-response.instructions.md`.
- Plan limits (Free 10 / Pro 100) hardcoded in Core `RateLimitPolicy.ForPlan`. Rate limiting implemented: Infrastructure `RedisSlidingWindowRateLimiter` + embedded `SlidingWindow.lua` (sliding log in ZSET, Redis `TIME`, only allowed requests recorded, log <= N entries); Web `RateLimitingMiddleware` (runs after auth in the `/api` branch; `X-RateLimit-Limit/Remaining` on 200 and 429, `Retry-After` = whole seconds rounded up, min 1, plus `Retry-After-Ms` = exact wait in ms rounded up; Redis down -> 503 `ErrorResponse` with `X-RateLimit-Limit` (from the plan) and `X-RateLimit-Remaining: 0`). Redis connection: `ConnectionStrings:Redis` (appsettings `localhost:6379`, compose `redis:6379`), connected lazily on first request (`AbortOnConnectFail=false`).
- Redis timeouts (`RedisTimeoutException`, not a `RedisException`) are wrapped into `RateLimiterUnavailableException` too -> 503.
- Tests (xUnit v3 4.0.4, 40 passing, trimmed per `reviews/tests.md`): Core.Tests (`RateLimitPolicy` plan mapping), Web.Tests (auth + rate-limiting middleware with NSubstitute substitutes for `IRateLimiter`/`IApiKeyStore`/`RequestDelegate`, `ErrorResponse.WriteAsync` contract shape), Integration.Tests (`ConfigApiKeyStore`, DI Redis limiter registration, `RedisSlidingWindowRateLimiter` against a real Redis incl. unreachable and timeout, `/api/ping` 401s, `RateLimitingPipelineTests` 200 headers + 429, via `WebApplicationFactory<Program>`). Redis tests share a Testcontainers container (`Infrastructure/RedisFixture`, assembly fixture, exposes `Connection` for assertions); each limiter test uses a unique `test-{guid}` key, pipeline tests use their own seed keys (`pipeline`: free-003/004, pro-002). `Program` is `public partial` for the factory.
- Tests run on Microsoft.Testing.Platform (`global.json` opts `dotnet test` in; VSTest packages removed). `dotnet test` runs all 40 (~11 s, Docker required); one project or class: `dotnet test --project tests/<Project> --filter-class "*<Class>"` (`dotnet run` does not accept the MTP filter options here).
- Endpoint docs use fluent metadata (`WithSummary`/`WithDescription`/`Produces`); `///` comments on lambdas are not picked up by OpenAPI.
- Docker: root `Dockerfile` (build / test / publish / runtime), `docker-compose.yml` (redis + `web` with `deploy.replicas: 3` + nginx on host port `${HTTP_PORT:-8080}` (default 8080); `web` has a bash TCP healthcheck and nginx waits for `service_healthy`; Web gets `ConnectionStrings__Redis=redis:6379`), `nginx.conf` (round robin over `server web:8080`, resolved to all replica IPs once at startup; access log with `upstream=`). `docker compose up --build` starts the stack; after `docker compose up -d --scale web=N` run `docker compose restart nginx` to pick up the new replica set; `docker compose --profile test run --rm tests` runs all tests in Docker (verified, Testcontainers works through the mounted Docker socket).
- Verified in Docker: 401/200 via nginx, even rotation over 3 replicas (10/10/10 of 30), scale to 5 picked up without reload, stopped/restarted replica leaves and rejoins rotation, Redis `PONG`.
- Static peers chosen over nginx `resolve`: with `resolve`, a request in flight to a stopping replica could get a 502 ("no live upstreams") when the DNS refresh swapped the peer list mid-retry; static peers retry cleanly, at the cost of an nginx restart after scaling.
- Timed limiter tests (sliding refresh, clock-second boundary, no starvation, honest retry-after) use real waits with >= 100 ms margins; stable over repeated runs.
- Future Redis tests (Testcontainers) inside the `tests` container need `/var/run/docker.sock` mounted and a Testcontainers host override: both are now configured on the compose `tests` service (not yet run in Docker).

## Conventions

- Code style is enforced on build: `.editorconfig` (utf-8, lf, spaces, sorted usings, `IDE0005` unused usings = error) + `Directory.Build.props` (`TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `GenerateDocumentationFile` with `CS1591` suppressed).
- `.gitattributes` uses `* text=auto eol=lf`.
- Fix style with `dotnet format RateLimiter.slnx`; verify with `dotnet build`.
- Tests: strategy, tooling and workflow in `be-testing.instructions.md` (propose tests after implementing functionality; developer decides now vs. later).
- Work is driven by the user's Jira tasks, one step at a time.

## Done

1. Architecture agreed and locked in `be-project-structure.instructions.md` (Core / Infrastructure / Web + Core.Tests / Web.Tests / Integration.Tests).
2. Scaffolded projects under `src/` and `tests/`, moved Web into `src/`, renamed solution to `RateLimiter.slnx`.
3. Added `.editorconfig`, `Directory.Build.props`, LF normalization in `.gitattributes`; verified `IDE0005` fails the build.
4. Added `be-error-response.instructions.md`; implemented API key auth (in-memory store seeded from `apikeys.json`, 100 keys 50/50), `GET /api/ping`, OpenAPI + Swagger UI. Verified: no/unknown key -> 401 with `ErrorResponse` body, valid key -> 200.
5. Added `be-testing.instructions.md` (test placement, tooling: xUnit v3 / Testcontainers / WebApplicationFactory / NSubstitute, do/avoid list, propose-tests workflow).
6. Covered existing code with tests (Web.Tests + Integration.Tests, 30 tests); switched test projects to xUnit v3, added `Mvc.Testing`; mutation check confirmed auth tests fail when auth is disabled.
7. Dockerized: Dockerfile, .dockerignore, docker-compose.yml, nginx.conf (structure file updated first); verified LB round robin, failover and tests in Docker.
8. Switched compose from `web1..3` to one `web` service with `deploy.replicas: 3`; nginx uses static peers for `web` (resolved at startup, `resolve` dropped after it caused 502s on replica stop); structure file updated first.
9. Rate limiting: Core policy/result/`IRateLimiter`, Redis sliding-log limiter + Lua, `RateLimitingMiddleware`, 429/503 in the error catalog, Redis wired into compose, ping tests moved to Testcontainers Redis. Verified via compose + nginx: Free 10x200 then 429 `Retry-After: 1`; 300 parallel Pro requests -> exactly 100x200; retry after 1 s succeeds; Redis stopped -> 503 body; recovers after Redis restart.
10. Switched to recording only allowed requests (every-attempt-counts starved clients sending above the limit: all requests rejected forever) and added `Retry-After-Ms` (exact wait; `Retry-After` alone is always `1` with a 1 s window).
11. Tests for rate limiting (65 total): Core policy, middleware with fake limiter, Redis limiter (burst, isolation, 3 instances x parallel, sliding refresh, clock-boundary, no starvation, honest retry-after, TTL, Redis unreachable), DI laziness, end-to-end pipeline (headers, 429, 401, 503). Verified locally and in Docker.
12. Test refactoring: hand-written fakes and the `next` counter in Web.Tests replaced with NSubstitute; all test methods renamed to `<Subject>_<WhatShouldHappen>[_<Precondition>]` (convention in `be-testing.instructions.md`).
13. Silenced the expected Redis-unavailable error log (with stack trace) in the 503 pipeline test via `ClearProviders()` on its factory; full test output now contains no `Exception` text.
14. Added independent review skills in `.github/skills/` (`review-architecture`, `review-tests`, `review-code`; each carries the verbatim assignment, ignores `.github/instructions/**`, writes its report to `reviews/<name>.md`); structure file updated first.
15. Fixed code review MUST: Redis timeouts escaped as 500; limiter now catches `RedisTimeoutException`. Test `RedisSlidingWindowRateLimiterTimeoutTests` pauses the shared Redis (`CLIENT PAUSE 3000 WRITE` via an admin connection) in a `DisableParallelization` collection; verified red before the fix, green after (66 total).
16. Code review SHOULD fixes: 503 now carries `X-RateLimit-Limit`/`Remaining: 0`; `IRateLimiter` doc says rejected requests are not recorded; `web` healthcheck gates nginx; host port configurable via `HTTP_PORT` (default 8080). README intentionally left for the final step. Verified in Docker (503 headers with Redis paused, recovery after unpause).
17. Trimmed the suite 66 -> 40 per `reviews/tests.md`: removed seed-data/OpenAPI/Swagger tests, config-binding DI tests, duplicate 200/401/503 e2e tests, constant-value `ErrorResponse` factory tests, `RateLimitPolicy` guard tests, trivial `Find` lookups, the zero-margin e2e retry test; merged blank-header rows; shortened the rejected-attempts loop (20 -> 10). Skipped: merging test projects (structure locked), compose smoke check (optional).
18. README: summary, Docker run instructions, `/api/ping` usage (requests, responses, headers, bodies), architecture diagrams (mermaid) and design decisions.
19. Fixed Swagger UI "Failed to fetch" behind nginx: `proxy_set_header Host $host` dropped the port, so the OpenAPI `servers` URL was `http://localhost` (port 80); switched to `$http_host` (keeps `localhost:8080`). Verified `servers` URL and `/api/ping` 200 via nginx.

## Next

- Run `dotnet test` before changing limiter/middleware code; mutation checks done: fixed-window cutoff (3 tests fail), recording rejected attempts (2 fail), `Math.Floor` for `Retry-After` (1 fails).
- Keep README in sync if endpoints, headers, compose commands or test counts change.
