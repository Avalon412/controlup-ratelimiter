---
name: review-architecture
description: 'Independent architecture review of the distributed API rate limiter interview task. Use when asked to review, assess, critique or sanity-check the architecture, design, layering, scalability, Redis/Lua/sliding-window approach, load balancer setup, docker compose deliverable, over-engineering or under-engineering. Read-only: produces a verdict and ranked findings, does not edit code.'
argument-hint: 'Optional focus, e.g. "scaling", "over-engineering", "failure modes"'
---

# Architecture Review (Rate Limiter Interview Task)

Act as a senior engineer on the hiring panel who received this repo as a take-home submission. Judge whether the architecture is **right-sized** for the assignment: correct, defensible in an interview, with a credible path to scale, and not over-built.

## Ground rules

- **Read-only, except the report.** The only file you write is `reviews/architecture.md` (overwrite it). Do not edit anything else. You may run `dotnet build`, `dotnet test` and `docker compose config`; ask before `docker compose up`.
- **Assignment is the only source of truth**: [assignment.md](./references/assignment.md). Read it first.
- **Be independent.** Ignore `.github/instructions/**` completely: do not open them, and if they were auto-loaded into context, do not use their content as evidence, rationale or grading criteria ("locked", "do not change" rules there do not apply to the review). Do not read earlier files in `reviews/`. Judge only the assignment and the repository content (code, config, `README.md` as part of the deliverable); verify README claims in code and report mismatches.
- **Evidence or nothing.** Every finding cites a file (and line where possible). If something is a hunch, label it `unverified`.
- **Respect scope.** Do not flag out-of-scope items (real auth, metrics, TLS, k8s, CI/CD, admin, DB) as missing. Do flag them if they were built anyway and add weight.
- Honour any focus passed as an argument, but still produce the verdict.

## Procedure

1. **Read the assignment** and list its testable requirements (R1 plans, R2 sliding window, R3 distribution, R4 headers, R5 endpoint/401, C1 concurrency, C2 honest Retry-After, D1 `docker compose up` starts *and tests*).
2. **Map the system.** Read `RateLimiter.slnx`, every `*.csproj`, `src/**`, `Dockerfile`, `docker-compose.yml`, `nginx.conf`, `appsettings*.json`, seed data. Sketch the request path: LB -> instance -> auth -> limiter -> store -> response.
3. **Traceability.** For each requirement: where it is implemented, whether it is met, and how confident you are.
4. **Algorithm and distribution.** Check:
   - Is it a true rolling window (log / exact) or an approximation (weighted counter)? Is the choice justified and documented?
   - Atomicity of check + record across instances (single script / transaction, no read-then-write in app code).
   - Time source (shared vs per-instance clocks) and its effect on correctness.
   - Per-request cost: Redis round trips, memory per key (`O(limit)` for a log), key TTL/cleanup.
   - `Retry-After` math: rounding, minimum, behaviour at boundary; does waiting exactly that long succeed?
   - Which attempts consume budget (allowed only vs every attempt) and the starvation consequence.
5. **Failure modes.** Store down, store slow (timeouts), startup without store, instance dies mid-request, LB peer changes on scale up/down. Fail-open vs fail-closed: is the choice reasonable and explained?
6. **Scaling headroom.** How the design behaves if: limits grow 100x (e.g. 10 000/min), keys grow to millions, instances grow to 50, Redis becomes a cluster (single-key scripts / hash tags), new plans or per-endpoint limits are added. Identify what would need to change and whether the current seams make that cheap.
7. **Right-sizing.** Weigh complexity against the task:
   - Project/layer count, abstractions with a single implementation, DI ceremony, extra endpoints/features (Swagger, extra headers), build/style tooling.
   - For each, decide: *earns its keep* (helps correctness, testing or reviewer comprehension) or *gold-plating*.
   - Also look for the opposite: missing pieces a reviewer expects (README with run/test steps, design rationale, trade-off notes).
8. **Deliverable check.** From a clean clone, does `docker compose up` start everything *and* give the evaluator a way to test? Is the LB actually exercised? Are ports, health/readiness and startup ordering sensible?

## Severity rubric

| Severity | Meaning |
|----------|---------|
| Blocker | Violates a requirement or the deliverable; likely rejection. |
| Major | Correct today but a panel would challenge it hard (hidden race, SPOF unexplained, does not scale past the stated limits, heavy over-engineering). |
| Minor | Worth a sentence in the README or a small change. |
| Note | Observation / interview talking point; no change needed. |

## Output format

Write the report to `reviews/architecture.md` (create the folder if missing), then reply in chat with the verdict and the Blocker/Major findings only, plus a link to the file.

```
# Architecture review — <YYYY-MM-DD>, commit <short sha from `git rev-parse --short HEAD`>

## Verdict
<Sufficient | Sufficient with caveats | Insufficient> — one-paragraph justification.

## Requirement traceability
| Req | Where | Met? | Notes |

## Strengths (keep these)
- ...

## Findings
| # | Severity | Area | Finding | Evidence | Recommendation |

## Over-engineering candidates
| Item | Cost | Benefit | Keep / Simplify / Remove |

## Scaling path
Short list: what breaks first, and the cheapest next step for each.

## Likely interview questions
3-6 questions the panel would ask about this design, with the answer the code currently supports.
```

Keep the report concise; rank findings by severity, then by impact. Do not pad with generic advice.
