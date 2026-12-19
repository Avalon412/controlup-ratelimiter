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
- Plan limits (Free 10 / Pro 100) hardcoded in Core `RateLimitPolicy.ForPlan`. Rate limiting implemented: Infrastructure `RedisSlidingWindowRateLimiter` + embedded `SlidingWindow.lua` (sliding log in ZSET, Redis `TIME`, only allowed requests recorded, log <= N entries); Web `RateLimitingMiddleware` (runs after auth in the `/api` branch; `X-RateLimit-Limit/Remaining` on 200 and 429, `Retry-After` = whole seconds rounded up, min 1, plus `Retry-After-Ms` = exact wait in ms rounded up; Redis down -> 503 `ErrorResponse`). Redis connection: `ConnectionStrings:Redis` (appsettings `localhost:6379`, compose `redis:6379`), connected lazily on first request (`AbortOnConnectFail=false`).
- Tests (xUnit v3 4.0.4, 30 passing): Web.Tests (auth middleware, `ErrorResponse`), Integration.Tests (`ConfigApiKeyStore`, DI, `/api/ping`, OpenAPI/Swagger, seed keys via `WebApplicationFactory<Program>`); `PingEndpointTests` run against a Testcontainers Redis (`Infrastructure/RedisFixture`, assembly fixture; each test uses a different seed key). Core.Tests is empty. No limiter/middleware tests yet (see Next). `Program` is `public partial` for the factory.
- Tests run on Microsoft.Testing.Platform (`global.json` opts `dotnet test` in; VSTest packages removed). `dotnet test` runs all 30; `dotnet run --project tests/<Project> -- <options>` runs one project (filters: `--filter-class`, `--filter-method`).
- Endpoint docs use fluent metadata (`WithSummary`/`WithDescription`/`Produces`); `///` comments on lambdas are not picked up by OpenAPI.
- Docker: root `Dockerfile` (build / test / publish / runtime), `docker-compose.yml` (redis + `web` with `deploy.replicas: 3` + nginx on host port 80; Web gets `ConnectionStrings__Redis=redis:6379`), `nginx.conf` (round robin over `server web:8080`, resolved to all replica IPs once at startup; access log with `upstream=`). `docker compose up --build` starts the stack; after `docker compose up -d --scale web=N` run `docker compose restart nginx` to pick up the new replica set; `docker compose --profile test run --rm tests` runs all 30 tests in Docker.
- Verified in Docker: 401/200 via nginx, even rotation over 3 replicas (10/10/10 of 30), scale to 5 picked up without reload, stopped/restarted replica leaves and rejoins rotation, Redis `PONG`.
- Static peers chosen over nginx `resolve`: with `resolve`, a request in flight to a stopping replica could get a 502 ("no live upstreams") when the DNS refresh swapped the peer list mid-retry; static peers retry cleanly, at the cost of an nginx restart after scaling.
- Core.Tests has no tests, so MTP reports exit code 8 for that assembly; the overall `dotnet test` exit code is still 0.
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

## Next

- Run `docker compose --profile test run --rm tests` to confirm Testcontainers works from inside the container.
- Propose / write limiter tests (developer decides): Core.Tests (`ForPlan` mapping, policy validation); Web.Tests (`RateLimitingMiddleware` with fake `IRateLimiter`: headers on allow, 429 body + `Retry-After`/`Retry-After-Ms` rounding, 503 body without headers, `next` not called); Integration.Tests with real Redis (burst of exactly N, 3 multiplexers x N*3 parallel -> exactly N, window-boundary no leak, sustained over-limit traffic still gets N per window (no starvation), wait `Retry-After-Ms` then succeed, `Remaining` decreasing, log size <= N).
- README.
