# controlup-ratelimiter

Distributed API rate limiter for ASP.NET Core (.NET 11), backed by Redis and running as 3 instances behind an nginx load balancer.

## 1. Summary

- **Authentication by API key.** The `X-Api-Key` header is checked against 100 keys loaded from [src/RateLimiter.Web/apikeys.json](src/RateLimiter.Web/apikeys.json): `free-001` … `free-050` on the Free plan and `pro-001` … `pro-050` on the Pro plan. A missing or unknown key gets `401`.
- **Limit per key, set by its plan.** Free allows 10 requests per rolling second and Pro allows 100. The limits are hardcoded in [RateLimitPolicy.cs](src/RateLimiter.Core/RateLimiting/RateLimitPolicy.cs).
- **Exact sliding window.** Each key has a sliding log in a Redis sorted set. One Lua script ([SlidingWindow.lua](src/RateLimiter.Infrastructure/RateLimiting/SlidingWindow.lua)) checks the log and adds to it atomically, using the Redis server clock (`TIME`), so the count stays correct across instances under concurrent load.
- **Rate-limit headers.** Every response for a valid key carries `X-RateLimit-Limit` and `X-RateLimit-Remaining`. A `429` also carries `Retry-After` (whole seconds, rounded up) and `Retry-After-Ms` (the exact wait in milliseconds, rounded up).
- **Accurate retry time.** The retry wait is taken from the oldest entry's expiry, so a retry after that wait succeeds. Rejected attempts don't use up budget, so a client sending over its limit still gets N requests through per window.
- **Fails closed.** If Redis is unreachable or times out, the API returns `503` and lets no requests through.
- **Deployment.** `docker compose up` starts Redis, 3 `web` replicas and nginx (round robin).
- **Tests.** 40 tests: unit tests (xUnit v3 + NSubstitute) and integration tests against a real Redis (Testcontainers), including a 3-instance concurrency test.

## 2. Running in Docker

Prerequisites: Docker Desktop (or Docker Engine) with Compose v2.

```bash
# Build and start redis + 3 web replicas + nginx
docker compose up --build

# API (through the load balancer)
#   http://localhost:8080/api/ping
# Swagger UI / OpenAPI
#   http://localhost:8080/swagger
#   http://localhost:8080/openapi/v1.json
```

Useful options:

| What | Command |
|------|---------|
| Use another host port | `HTTP_PORT=9090 docker compose up --build` (PowerShell: `$env:HTTP_PORT=9090; docker compose up --build`) |
| Run all tests in Docker | `docker compose --profile test run --rm tests` (uses the host Docker socket for Testcontainers) |
| See which replica served a request | `docker compose logs -f nginx` (each access log line contains `upstream=<replica-ip>:8080`) |
| Scale replicas | `docker compose up -d --scale web=5`, then `docker compose restart nginx` (nginx resolves `web` once at startup) |
| Stop and clean up | `docker compose down` |

Running locally without Docker: start Redis on `localhost:6379`, then run `dotnet run --project src/RateLimiter.Web`. Use `dotnet test` to run the tests (needs Docker for Testcontainers).

## 3. API usage

### `GET /api/ping`

| | |
|---|---|
| URL | `http://localhost:8080/api/ping` |
| Required header | `X-Api-Key: <key>` (e.g. `free-001`, `pro-001`) |
| Request body | none |

#### Examples

```bash
# 200
curl -i -H "X-Api-Key: free-001" http://localhost:8080/api/ping

# 401
curl -i http://localhost:8080/api/ping

# Burst of 12 on a Free key -> 10 x 200, then 429
for i in $(seq 1 12); do curl -s -o /dev/null -w "%{http_code}\n" -H "X-Api-Key: free-002" http://localhost:8080/api/ping; done
```

PowerShell (use `curl.exe`, not the `curl` alias):

```powershell
1..12 | ForEach-Object { curl.exe -s -o NUL -w "%{http_code}`n" -H "X-Api-Key: free-002" http://localhost:8080/api/ping }
```

#### Responses

All error bodies use the same JSON shape (`application/json`): `title`, `status`, `detail`, `errors` (always an array).

**200 OK**: the key is valid and within its limit. The body is empty.

```http
HTTP/1.1 200 OK
Content-Length: 0
X-RateLimit-Limit: 10
X-RateLimit-Remaining: 9
```

**401 Unauthorized**: `X-Api-Key` is missing, blank or unknown. This response has no rate-limit headers.

```http
HTTP/1.1 401 Unauthorized
Content-Type: application/json; charset=utf-8
```

```json
{
  "title": "Api key validation error",
  "status": 401,
  "detail": "Api key is empty or invalid",
  "errors": []
}
```

**429 Too Many Requests**: the key has used its budget for the rolling window.

```http
HTTP/1.1 429 Too Many Requests
Content-Type: application/json; charset=utf-8
X-RateLimit-Limit: 10
X-RateLimit-Remaining: 0
Retry-After: 1
Retry-After-Ms: 734
```

```json
{
  "title": "Rate limit exceeded",
  "status": 429,
  "detail": "Request rate limit exceeded for this api key",
  "errors": []
}
```

**503 Service Unavailable**: Redis is unreachable or timed out. The limiter fails closed.

```http
HTTP/1.1 503 Service Unavailable
Content-Type: application/json; charset=utf-8
X-RateLimit-Limit: 10
X-RateLimit-Remaining: 0
```

```json
{
  "title": "Rate limiter unavailable",
  "status": 503,
  "detail": "Rate limiting service is temporarily unavailable",
  "errors": []
}
```

#### Headers

| Header | Present on | Meaning |
|--------|-----------|---------|
| `X-RateLimit-Limit` | 200, 429, 503 | Plan limit per rolling 1 s window (Free `10`, Pro `100`) |
| `X-RateLimit-Remaining` | 200, 429, 503 | Requests left in the current rolling window (`0` on 429/503) |
| `Retry-After` | 429 | Seconds until one slot frees. RFC 9110 allows only whole seconds, so the value is rounded up (minimum `1`) |
| `Retry-After-Ms` | 429 | The same wait in milliseconds, rounded up, for clients that need precision |

## 4. Architecture

```mermaid
flowchart LR
    Client([Client]) -->|"GET /api/ping<br/>X-Api-Key"| Nginx["nginx<br/>:8080 → :80<br/>round robin"]

    subgraph Compose["docker compose"]
        Nginx --> W1["web #1"]
        Nginx --> W2["web #2"]
        Nginx --> W3["web #3"]

        subgraph Web["RateLimiter.Web (each replica)"]
            direction TB
            Auth["ApiKeyAuthenticationMiddleware<br/>401 if key missing/unknown"] --> RL["RateLimitingMiddleware<br/>headers / 429 / 503"]
            RL --> Ping["GET /api/ping → 200"]
        end

        W1 -.-> Web
        W2 -.-> Web
        W3 -.-> Web

        RL -->|"SlidingWindow.lua<br/>(atomic script)"| Redis[("Redis<br/>ZSET ratelimit:{key}<br/>TIME as clock")]
    end
```

### Projects and dependencies

```mermaid
flowchart LR
    Web["RateLimiter.Web<br/>host, middleware, endpoint,<br/>ErrorResponse"] --> Infra["RateLimiter.Infrastructure<br/>ConfigApiKeyStore,<br/>RedisSlidingWindowRateLimiter + Lua"]
    Infra --> Core["RateLimiter.Core<br/>Plan, ApiKeyInfo, IApiKeyStore,<br/>IRateLimiter, RateLimitPolicy, RateLimitResult"]
    Web --> Core
```

- **Core** contains the domain types and abstractions and has no ASP.NET or Redis dependencies. `RateLimitPolicy.ForPlan` maps a plan to its limit and window.
- **Infrastructure** implements the Core abstractions. `ConfigApiKeyStore` is an in-memory dictionary loaded from configuration; startup fails if the key list is empty, or a key is blank or duplicated. `RedisSlidingWindowRateLimiter` runs the embedded Lua script and turns Redis errors and timeouts into `RateLimiterUnavailableException`. The Redis connection opens lazily on the first request.
- **Web** is the composition root. The middleware pipeline is applied only to `/api/*`, so Swagger and OpenAPI stay public. Web handles everything HTTP-related: status codes, headers and the `ErrorResponse` body.

### Request flow

1. nginx forwards the request to one of the `web` replicas, in round-robin order.
2. `ApiKeyAuthenticationMiddleware` looks up `X-Api-Key`. If the key is unknown, it returns `401`. Otherwise it stores `ApiKeyInfo` in `HttpContext.Items`.
3. `RateLimitingMiddleware` gets the policy for the key's plan and calls `IRateLimiter.AcquireAsync`.
4. In Redis, one atomic Lua script runs these steps:
   1. `now = TIME` (microseconds)
   2. `ZREMRANGEBYSCORE key -inf (now - window)` removes entries that have left the window.
   3. `count = ZCARD key`
   4. If `count < limit`: `ZADD key now <uuid>`, `PEXPIRE key window`, then return allowed with `remaining = limit - count - 1`.
   5. Otherwise: return rejected with `retry = oldest + window - now`.
5. The middleware sets `X-RateLimit-*`. If the request is allowed, it calls the endpoint (`200`). If not, it returns `429` with `Retry-After` / `Retry-After-Ms`. If Redis fails, it returns `503`.

### Design decisions

| Decision | Reason |
|---|---|
| Sliding log (sorted set) instead of fixed window or approximate sliding counter | Exact over any rolling 1 s period, which is required. The memory cost is small: at most N entries per key (≤ 100). |
| A single Lua script for the check and the add | Redis runs it atomically, so concurrent requests from different instances can't both see "one slot left". |
| Redis `TIME` as the clock | One clock for all instances. Clock drift between instances can't widen or narrow the window. |
| Record only allowed requests | The log never has more than N entries, and clients sending over the limit still get N requests per window instead of being locked out. |
| `Retry-After` from the oldest entry's expiry, rounded up, plus `Retry-After-Ms` | The wait is accurate: retrying after it succeeds. `Retry-After` alone would always be `1` with a 1 s window. |
| Fail closed (503) when Redis is down | A rate limiter that lets everything through during an outage doesn't enforce any limit. |
| Custom middleware instead of the built-in `AddRateLimiter` | The built-in limiters keep state per process and can't enforce one shared budget across instances. |
| nginx with static peers (resolved at startup) | With the `resolve` option, nginx re-resolves DNS while running. When that swapped the replica list in the middle of a retry, requests to a stopping replica returned 502. Static peers retry cleanly. The cost is that nginx needs a restart after scaling. |
| `PEXPIRE` on every allowed request | Keys of idle clients disappear from Redis after one window. |