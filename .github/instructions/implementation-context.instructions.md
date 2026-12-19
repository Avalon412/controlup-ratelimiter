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
- Plan limits (Free 10 / Pro 100), rate limiting and Redis are not implemented yet.
- Tests (xUnit v3 4.0.4, 30 passing): Web.Tests (auth middleware, `ErrorResponse`), Integration.Tests (`ConfigApiKeyStore`, DI, `/api/ping`, OpenAPI/Swagger, seed keys via `WebApplicationFactory<Program>`); Core.Tests is empty (no Core logic yet). `Program` is `public partial` for the factory.
- Tests run on Microsoft.Testing.Platform (`global.json` opts `dotnet test` in; VSTest packages removed). `dotnet test` runs all 30; `dotnet run --project tests/<Project> -- <options>` runs one project (filters: `--filter-class`, `--filter-method`).
- Endpoint docs use fluent metadata (`WithSummary`/`WithDescription`/`Produces`); `///` comments on lambdas are not picked up by OpenAPI.
- Not created yet: `docker-compose.yml`, `nginx.conf`, Web `Dockerfile` (Dockerfile is not in the locked structure; add it to the structure file first).
- Stray `RateLimiter.Web/obj/` folder at repo root is a leftover from moving Web into `src/`.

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

## Next

- Implement per Jira tasks (likely: Plan limits + Redis sliding-window limiter + Lua -> `RateLimitingMiddleware` (headers / 429 via `ErrorResponse`) -> tests -> docker-compose + nginx + Dockerfile -> README).
