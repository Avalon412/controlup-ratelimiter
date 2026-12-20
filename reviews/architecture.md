# Architecture review — 2026-12-20, commit 6bf6ec0

Scope: assignment ([assignment.md](../.github/skills/review-architecture/references/assignment.md)) vs. repository content. Working tree differs from HEAD only under `.github/`. `dotnet test`: 65/65 passed (Testcontainers Redis). `docker compose config`: valid. Stack not started (`docker compose up` not run).

## Verdict
**Sufficient with caveats.** The design is sound and defensible. It uses an exact sliding log in a Redis ZSET. Prune, count, record and Retry-After are computed in one Lua script with Redis `TIME`, behind nginx and 3 replicas. Tests prove no race leaks across 3 connections, rolling-window behaviour across a clock-second boundary and an honest Retry-After. The caveats are about delivery and one failure mode, not the algorithm. `README.md` is a single heading, so an evaluator gets no run, test or key instructions and no design rationale. Also, a slow or hung Redis yields a 500, not the 503 the design otherwise uses for store failures. Both are cheap to fix.

## Requirement traceability
| Req | Where | Met? | Notes |
|-----|-------|------|-------|
| R1 Plans, per-key budget | `src/RateLimiter.Core/RateLimiting/RateLimitPolicy.cs` L21-26, key `ratelimit:{apiKey}` in `RedisSlidingWindowRateLimiter.cs` L13, seed `src/RateLimiter.Web/apikeys.json` (100 keys, 50 Pro) | Yes | High confidence; isolation tested (`AcquireAsync_KeepsIndependentBudgets_WhenKeysDiffer`). |
| R2 Sliding window | `SlidingWindow.lua` L10-16 (ZREMRANGEBYSCORE `(now-window]` + ZCARD + ZADD) | Yes | Exact log, not an approximation. Clock-boundary test present. |
| R3 Distribution | Single shared Redis, atomic Lua script; `docker-compose.yml` L11-24 (`replicas: 3`), `nginx.conf` L10-12 | Yes | Atomicity tested with 3 multiplexers × 150 parallel calls. No automated test goes through nginx (manual only). |
| R4 Headers | `RateLimitingMiddleware.cs` L36-37 (Limit/Remaining on 200 and 429), L46-49 (Retry-After + Retry-After-Ms) | Mostly | 503 responses for a valid key carry no `X-RateLimit-*` headers (finding #4). |
| R5 `/api/ping` 200, 401 | `Program.cs` L47-55, `ApiKeyAuthenticationMiddleware.cs` L18-24 | Yes | nginx proxies `/` on host port 80. |
| C1 No race leaks | Single `EVAL` per request, no read-then-write in C# | Yes | High confidence. |
| C2 Honest Retry-After | `SlidingWindow.lua` L20-21 (oldest + window − now, ceil ms), middleware ceil to seconds, min 1 | Yes | Waiting exactly that long frees the slot because the prune is inclusive (`<= now-window`). Tested. |
| D1 `docker compose up` starts and tests | `docker-compose.yml`, `Dockerfile` | Partly | The stack starts. Automated tests need `docker compose --profile test run --rm tests` (comment at compose L36 only). The README has no instructions, keys or curl examples (finding #1). |

## Strengths (keep these)
- One round trip per request. The script uses a single key, so it is Redis-Cluster-safe as written (`KEYS[1]` passed properly).
- Redis `TIME` as the only clock, so instance clock skew cannot affect correctness.
- Only allowed requests are recorded (`SlidingWindow.lua` L13-18). The log is bounded at N entries and a client sending above the limit still gets exactly N per window, with no starvation.
- `PEXPIRE` = window on every allowed write, so idle keys clean themselves up (L15).
- Fail-closed via `RateLimiterUnavailableException` → 503 with a JSON body. Lazy Redis connect (`AbortOnConnectFail=false`), so the app starts without Redis.
- `Retry-After-Ms` is a thoughtful addition: with a 1 s window, `Retry-After` is always `1`.
- Strong limiter tests: parallel multi-instance, window slide, clock boundary, no starvation, honest retry, TTL, unreachable Redis.

## Findings
| # | Severity | Area | Finding | Evidence | Recommendation |
|---|----------|------|---------|----------|----------------|
| 1 | Blocker | Deliverable | The README is empty. An evaluator has no run or test steps, no seed key names (`free-001`, `pro-001`), no mention of the `test` profile, and no design rationale or trade-offs (algorithm, fail-closed, Redis as SPOF, only-allowed-counts, nginx restart after scaling). | `README.md` (1 line) | Add: quick start (`docker compose up --build`, `curl -H "X-Api-Key: free-001" localhost/api/ping`, a burst loop), test command, Swagger at `/swagger`, design and trade-offs section. |
| 2 | Major | Failure modes | A slow or hung Redis gives 500, not 503. `RedisTimeoutException` derives from `System.TimeoutException`, not `RedisException`, so the catch misses it. A paused Redis (or a timeout above 1 s) surfaces as an unhandled exception and a 500 with no `ErrorResponse` body. | `RedisSlidingWindowRateLimiter.cs` L25 (`catch (RedisException)`), `DependencyInjection.cs` L32 (`AsyncTimeout = 1000`), StackExchange.Redis `Exceptions.cs` (`RedisTimeoutException : TimeoutException`) | Catch `RedisException or RedisTimeoutException` and add a test (e.g. `CLIENT PAUSE` or a very small AsyncTimeout against a `DEBUG SLEEP`). |
| 3 | Major | Availability | A single Redis is a SPOF, and fail-closed takes the whole API down with it. This is a reasonable choice, but nothing in the deliverable explains it. Redis has no persistence or replica, which is fine for a limiter, but should be stated. | `docker-compose.yml` L2-9, `RateLimitingMiddleware.cs` L29-33 | Document the choice and the upgrade path (Sentinel or a managed Redis, or fail-open per plan as a business decision). No code change needed. |
| 4 | Minor | R4 headers | 503 responses for a valid key carry no `X-RateLimit-Limit`, though the limit is known from the policy. Under a strict reading of "every response to a request with a valid key", this is a gap. | `RateLimitingMiddleware.cs` L29-33 | Set `X-RateLimit-Limit` (and arguably omit Remaining) on 503, or justify the omission in the README. |
| 5 | Minor | Correctness | Any `/api/*` path consumes budget, including unknown routes that end in 404. | `Program.cs` L47-53 (`UseWhen` on `/api` prefix) | Acceptable. Mention it, or limit to mapped endpoints via endpoint metadata. |
| 6 | Minor | Correctness | If the client aborts, `WaitAsync(cancellationToken)` abandons the await, but the script may already have run and recorded a slot. nginx retrying a GET after a replica dies mid-request (default `proxy_next_upstream error timeout`) can likewise count one logical request twice. | `RedisSlidingWindowRateLimiter.cs` L20, `nginx.conf` L16-23 | Talking point only. Over-counting is the safe direction. |
| 7 | Minor | LB ops | nginx resolves `web` once at startup. Scaling or a replica getting a new IP needs `docker compose restart nginx`. `web` has no healthcheck, so nginx may proxy to a replica that is not listening yet (brief 502s at startup). | `nginx.conf` L8-12, `docker-compose.yml` L32-33 | Add a web healthcheck and `condition: service_healthy`, and document the scaling caveat. |
| 8 | Minor | Performance | Upstream keepalive is off: `proxy_http_version 1.1` without an `upstream { keepalive N; }` block and `Connection ""`, so every request opens a new TCP connection to a replica. | `nginx.conf` L10-19 | Add `keepalive 32;` and `proxy_set_header Connection "";` if load tests are discussed. |
| 9 | Minor | Docs/contract | The `IRateLimiter` XML doc says "Records one attempt", but only allowed attempts are recorded. | `src/RateLimiter.Core/RateLimiting/IRateLimiter.cs` L5 | Fix the wording. |
| 10 | Minor | Deliverable | Host port 80 may be taken or privileged on the evaluator's machine. | `docker-compose.yml` L30-31 | Consider `8080:80`, or document it. |
| 11 | Note | Build | `docker compose up` builds the runtime image through the shared `build` stage, which restores and compiles all test projects. | `Dockerfile` L6-16 | Slower first start but harmless. You could build only the Web project in the publish path. |
| 12 | Note | Retry-After | Retry-After is honest for a single waiting client. If several parallel rejected requests on the same key wait the same Retry-After, only one slot frees, so the rest get 429 again. This is inherent and acceptable because the budget is per key (one client). | `SlidingWindow.lua` L20-21 | Interview talking point. |

## Over-engineering candidates
| Item | Cost | Benefit | Keep / Simplify / Remove |
|------|------|---------|--------------------------|
| 3 src projects (Core / Infrastructure / Web) for about 250 LOC | 3 csproj, DI extension | Clear seam for unit-testing the middleware against `IRateLimiter`, Redis kept out of Web | Keep (borderline, but cheap and easy to explain) |
| `IRateLimiter` / `IApiKeyStore` single implementations | 2 interfaces | Enable `Web.Tests` with substitutes | Keep |
| OpenAPI + Swagger UI (2 packages, about 30 lines of transformer) | Small | Evaluator can try keys in a browser via `localhost/swagger` | Keep, and mention it in the README |
| `Retry-After-Ms` header | 2 lines | Makes honesty observable with a 1 s window | Keep |
| `ErrorResponse` JSON body + catalog | Small | Consistent 401/429/503 bodies | Keep |
| `TreatWarningsAsErrors` / `.editorconfig` style enforcement | Build-time only | Hygiene | Keep |
| `ConfigApiKeyStore` seed validation (dupes, blank, unknown plan) | About 20 lines | Fail-fast on bad config | Keep |
| 3 test projects | Project overhead | Mirrors src, but Core.Tests only covers `RateLimitPolicy` | Keep (could merge Core.Tests into Web.Tests, low value either way) |

Nothing out of scope (metrics, TLS, admin, DB, k8s, CI) was built. Overall the solution is right-sized.

## Scaling path
- **Aggregate RPS on one Redis** breaks first. Every request is one `EVAL` on one node. Next step: Redis Cluster. The script is already single-key and slot-safe, so it only needs a cluster connection string. Hash tags are unnecessary.
- **Limits grow 100× (e.g. 10 000/min)**: the log is O(limit) memory per active key (about 10k members, each a 32-char GUID plus a score). With many hot keys, memory grows linearly. Next step: switch that policy to a bucketed sliding counter (e.g. 60 × 1 s buckets in a hash), trading exactness for O(buckets). The `IRateLimiter` and `RateLimitPolicy` seam makes this a contained change.
- **Millions of keys**: TTL-based cleanup already handles idle keys. The in-memory `FrozenDictionary` key store is fine up to millions; beyond that you need an external store (out of scope).
- **50 instances**: each holds one multiplexer, which is fine. nginx static resolution needs a restart per scale event. Next step: a `resolver` + `resolve` with tuned retries, or a service-discovery-aware LB.
- **New plans or per-endpoint limits**: `RateLimitPolicy.ForPlan` is hardcoded. Next step: bind policies from config, and add the route to the Redis key (`ratelimit:{key}:{endpoint}`).

## Likely interview questions
1. *Why a sliding log rather than a sliding-window counter or token bucket?* Requirement R2 demands exactness over any rolling period. The log is exact, and at 10 and 100 req/s its O(limit) memory is trivial. The counter approximates, and a token bucket has different burst semantics.
2. *How do you prevent two instances from both admitting the 11th request?* Prune, count, add and Retry-After run in one Lua script, which Redis executes atomically. There is no read-then-write in C#. The 3-connection parallel test checks this.
3. *Why don't rejected requests count?* Counting them would let a client sending above the limit starve itself forever, and the log stays bounded at N.
4. *What happens when Redis is down? When it is slow?* Down: 503 (fail closed). Slow: currently a 500, because `RedisTimeoutException` is not caught (finding #2).
5. *Is Retry-After honest when clients hit different instances?* Yes. The wait is computed in Redis from the oldest entry using Redis time, with ceil to ms and then to seconds, so any instance sees the same state.
6. *What changes for 10 000 requests/minute or a Redis cluster?* See Scaling path. The script is already cluster-safe. Memory per key is what pushes toward bucketed counters.
