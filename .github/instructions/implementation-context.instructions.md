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
- No rate-limiting code or NuGet packages yet. `src/RateLimiter.Web/Program.cs` is still the template (`MapGet("/")`).
- Feature folders exist but are empty: Core `ApiKeys/`, `RateLimiting/`; Infrastructure `ApiKeys/`, `RateLimiting/`; Web `Middleware/`.
- Not created yet: `docker-compose.yml`, `nginx.conf`, Web `Dockerfile` (Dockerfile is not in the locked structure; add it to the structure file first).

## Conventions

- Code style is enforced on build: `.editorconfig` (utf-8, lf, spaces, sorted usings, `IDE0005` unused usings = error) + `Directory.Build.props` (`TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `GenerateDocumentationFile` with `CS1591` suppressed).
- `.gitattributes` uses `* text=auto eol=lf`.
- Fix style with `dotnet format RateLimiter.slnx`; verify with `dotnet build`.
- Tests: xUnit. Integration tests use Testcontainers Redis.
- Work is driven by the user's Jira tasks, one step at a time.

## Done

1. Architecture agreed and locked in `be-project-structure.instructions.md` (Core / Infrastructure / Web + Core.Tests / Web.Tests / Integration.Tests).
2. Scaffolded projects under `src/` and `tests/`, moved Web into `src/`, renamed solution to `RateLimiter.slnx`.
3. Added `.editorconfig`, `Directory.Build.props`, LF normalization in `.gitattributes`; verified `IDE0005` fails the build.

## Next

- Implement per Jira tasks (likely: Core domain types -> config key store -> Redis sliding-window limiter + Lua -> middleware + `/api/ping` -> tests -> docker-compose + nginx + Dockerfile -> README).
