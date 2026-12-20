# Coding Task: Distributed API Rate Limiter (verbatim)

## Context

You are building the rate-limiting layer of a public REST API. Clients authenticate with an X-Api-Key
header, and each key belongs to a plan that defines how many requests it may make. The service
runs as multiple instances (at least 3) behind a load balancer.

## Requirements

1. Plans. Each ApiKey has its own counter, and the limit comes from its plan (two keys on the same
   plan do not share a budget):
   - Free: 10 requests per second
   - Pro: 100 requests per second

   Keys and plans can be seeded from a config file or an in-memory store; no admin UI is needed.
2. Algorithm. Implement a Sliding Window. A naive Fixed Window is not acceptable: the limit must
   hold over any rolling period, not only over windows aligned to the clock.
3. Distribution. The limit for a key must be enforced consistently, no matter which instance serves
   a request.
4. Response headers. Every response to a request with a valid key carries X-RateLimit-Limit
   and X-RateLimit-Remaining. A 429 Too Many Requests response also carries Retry-After.
5. Endpoint and errors. Expose one simple endpoint, GET /api/ping returning 200. It serves as
   the example of how to utilize the load balancer: clients call it through the balancer. A missing or
   unknown key returns 401.

## Correctness expectations

- The limiter stays correct under concurrent requests: no extra requests slip through a race.
- Retry-After is honest: a client that waits that long and retries should succeed.

## Out of scope

- Authentication and key management: Key lookup (a missing or unknown key returns 401) is in
  scope; real authentication is not. Any key from your seed data counts as valid. No key issuance,
  rotation, expiry or secret storage.
- Key and plan administration: no admin API or UI, and no database for keys and plans. Plans
  stay fixed while the service runs.
- Business logic: the endpoint does no real work.
- Other kinds of limiting: no per-IP, per-endpoint or global limits.
- Operations: no metrics, tracing, dashboards, HTTPS/TLS, cloud deployment, Kubernetes or
  CI/CD.

## Deliverable

A link to a GitHub repository with your solution. We must be able to start and test it with docker
compose up.
