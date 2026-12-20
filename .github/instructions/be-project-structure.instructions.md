---
applyTo: '**'
description: 'Backend project structure and architecture rules for the distributed API rate limiter. Read before adding, moving, or renaming any project, folder, or file.'
---

# Backend Project Structure

## Structure is locked

- The folder/project structure below is **authoritative and frozen**.
- Do NOT add, remove, rename, or move projects, folders, or top-level files outside this structure.
- Structure may change ONLY when the task **explicitly** says to modify this instructions file. In that case:
  1. Update this file first.
  2. Then apply the structural change to match it exactly.
- If a task seems to require a structural change but does not explicitly allow it, stop and ask the user instead of improvising.
- Adding new code files inside an existing folder that matches its responsibility is allowed.

## Layout

```
.github/
  instructions/                       # agent instructions (this file, error contract, testing, implementation log)
  skills/                             # review-architecture, review-tests, review-code (independent review skills)
reviews/                              # reports written by the review skills (architecture.md, tests.md, code.md)
RateLimiter.slnx
.editorconfig                         # code style: utf-8, lf, spaces, sorted usings, unused usings = error
Directory.Build.props                 # TreatWarningsAsErrors + code style enforced on build for all projects
global.json                           # opts `dotnet test` into Microsoft.Testing.Platform (required by xUnit v3 on SDK 10+)
Dockerfile                            # multi-stage (build / test / publish / runtime), context = repo root
.dockerignore
docker-compose.yml                    # redis + web (deploy.replicas: 3) + nginx (load balancer) + tests (profile `test`)
nginx.conf                            # round-robin upstream over `web` replicas (resolved once at startup), access log with upstream address
src/
  RateLimiter.Core/                   # domain + abstractions; no external deps, no ASP.NET
    ApiKeys/                          # Plan, ApiKeyInfo, IApiKeyStore
    RateLimiting/                     # IRateLimiter, RateLimitPolicy (plan -> limit/window), RateLimitResult, RateLimiterUnavailableException
  RateLimiter.Infrastructure/         # implementations of Core abstractions
    ApiKeys/                          # ConfigApiKeyStore (in-memory, seeded from apikeys.json)
    RateLimiting/                     # RedisSlidingWindowRateLimiter, SlidingWindow.lua (embedded resource)
    DependencyInjection.cs            # AddRateLimiterInfrastructure(configuration)
  RateLimiter.Web/                    # host only: composition root, middleware, endpoints
    Errors/                           # ErrorResponse (shape: be-error-response.instructions.md)
    Middleware/                       # ApiKeyAuthenticationMiddleware (401), RateLimitingMiddleware (rate-limit headers / 429)
    apikeys.json                      # seed data: 100 keys (50 Free / 50 Pro)
    Program.cs                        # DI wiring + OpenAPI/Swagger + GET /api/ping
tests/
  RateLimiter.Core.Tests/             # unit tests for RateLimiter.Core
  RateLimiter.Web.Tests/              # unit tests for Web middleware (mocked Core abstractions)
  RateLimiter.Integration.Tests/      # Infrastructure + end-to-end tests against real Redis (Testcontainers)
```

## Dependency rules

- `Web -> Infrastructure -> Core`. Never reference in the opposite direction.
- `Core` must stay free of ASP.NET Core, Redis, and any infrastructure packages.
- `Web` depends on Core abstractions (`IRateLimiter`, `IApiKeyStore`), not on concrete Infrastructure types; Infrastructure is referenced only for DI registration.
- Test projects reference only the project(s) they test (Integration tests may reference all).

## Placement rules

- New domain types / interfaces -> `RateLimiter.Core` in the matching feature folder (`ApiKeys/`, `RateLimiting/`).
- New store/limiter implementations -> `RateLimiter.Infrastructure` in the matching feature folder; register them in `DependencyInjection.cs`.
- HTTP concerns (headers, status codes, middleware, endpoints) -> `RateLimiter.Web` only.
- Error response shape and delivery rules -> `be-error-response.instructions.md`.
- Tests mirror the folder structure of the project under test.

## Key design decisions (do not change without explicit instruction)

- Algorithm: sliding log in a Redis sorted set (exact over any rolling window). No fixed window, no approximate sliding counter.
- Check + add executed atomically in a single Lua script to prevent races across instances.
- Time source is Redis server `TIME`, not instance clocks.
- Custom middleware, not the built-in ASP.NET Core `AddRateLimiter`.
- `Retry-After` is computed from the oldest entry's expiry (the moment one slot frees), rounded up to whole seconds (minimum 1; RFC 9110 allows only integer seconds). `Retry-After-Ms` carries the same wait in milliseconds, rounded up, for precise clients.
- Only allowed requests are recorded; rejected attempts do not consume budget, so over-limit clients still get exactly N per window (no starvation). The log never exceeds N entries.
- Redis unavailable -> fail closed: Infrastructure throws `RateLimiterUnavailableException`, Web returns 503.
- Plan limits (Free 10 / Pro 100 per 1 s) are hardcoded in Core (`RateLimitPolicy.ForPlan`).
