---
name: review-code
description: 'Independent overall code review of the distributed API rate limiter interview task before submission. Use when asked for a code review, PR-style review, pre-submission check, or to find major flaws, bugs, security issues, concurrency or async problems, Redis/Lua mistakes, Docker/compose/nginx problems, or things worth a second look. Read-only: produces MUST-fix and SHOULD-consider lists, does not edit code.'
argument-hint: 'Optional scope, e.g. a folder, file, or "docker only"'
---

# Code Review (Rate Limiter Interview Task)

Act as the interviewer reading this submission line by line. Separate what **must** be fixed before submission from what is merely worth a look. Prefer few high-signal findings over a long list.

## Ground rules

- **Read-only, except the report.** The only file you write is `reviews/code.md` (overwrite it). Do not edit anything else. You may run `dotnet build`, `dotnet test`, `docker compose config` and other non-destructive commands. Ask before `docker compose up` (it starts containers and binds ports).
- **Assignment is the source of truth**: [assignment.md](./references/assignment.md). Read it first.
- **Be independent.** Ignore `.github/instructions/**` completely: do not open them, and if they were auto-loaded into context, do not use their content as evidence, rationale or grading criteria. Do not read earlier files in `reviews/`. README and code comments are part of the deliverable: verify their claims in code; do not soften a finding because a comment says the choice was deliberate.
- **Evidence or nothing.** Every finding has a file link with line(s), a concrete failure scenario (input / sequence -> wrong outcome), and a suggested fix. No scenario -> downgrade to SHOULD or drop it.
- **Respect scope.** Do not ask for out-of-scope features (real auth, metrics, TLS, k8s, CI/CD, admin, DB).
- Architecture and test-suite depth belong to the `review-architecture` and `review-tests` skills; mention them here only when they produce a concrete defect.

## Procedure

1. **Read the assignment**, then all of `src/**`, `Dockerfile`, `docker-compose.yml`, `nginx.conf`, `.dockerignore`, `appsettings*.json`, seed data, `README.md`. Skim tests only to understand intended behaviour.
2. **Build.** Run `dotnet build`; any warning or error is a finding.
3. **Walk the request path** for each case and check status, headers and body:
   - no key / empty key / unknown key / key with different casing or whitespace;
   - valid Free and Pro key under limit, at limit, over limit;
   - concurrent requests from several instances for one key;
   - store unavailable, slow, or recovering;
   - non-`/api` paths and unknown `/api/*` paths (do they get limited, 401, 404?).
4. **Checklist** — look specifically for:
   - **Correctness:** off-by-one at the limit, window boundary inclusive/exclusive, `Remaining` going negative or wrong on 429, `Retry-After` rounding/units, integer overflow, timestamp precision and member collisions in a sorted set (two requests in the same microsecond).
   - **Atomicity:** any read-then-write in C# instead of inside the script; script caching / `NOSCRIPT` handling; Redis Cluster key rules.
   - **Async and resources:** `.Result`/`.Wait()`, missing `CancellationToken` flow, `ConnectionMultiplexer` lifetime (singleton, disposed), headers written after the response started, exceptions swallowed or leaking stack traces to clients.
   - **Security (OWASP-relevant for this scope):** API keys written to logs or error bodies, timing of key lookup if relevant, header injection, error details exposed, containers running as root, secrets in compose files.
   - **HTTP semantics:** correct status codes, `Retry-After` integer seconds, content type of error bodies, headers present on every valid-key response including 429 and 503 where applicable.
   - **Deliverable:** clean-clone `docker compose up` works (build context, `.dockerignore`, ports, depends_on/health, restart), LB really spreads load across >= 3 instances, how an evaluator runs the tests.
   - **Maintainability:** dead code, misleading names or comments, magic numbers, config that is read but unused, inconsistent style that the build does not catch.
5. **Classify** each finding with the rubric below, then drop anything you cannot back with evidence.

## Severity rubric

| Level | Use when |
|-------|----------|
| MUST fix | Requirement or deliverable broken, reachable bug, race, security issue, build fails, or something an interviewer would treat as a red flag. |
| SHOULD consider | Real but non-blocking: robustness, clarity, consistency, small perf issues, docs gaps that confuse an evaluator. |
| Nit | Style or taste; list briefly, at most 5. |

## Output format

Write the report to `reviews/code.md` (create the folder if missing), then reply in chat with the summary and the MUST-fix titles, plus a link to the file.

```
# Code review — <YYYY-MM-DD>, commit <short sha from `git rev-parse --short HEAD`>

## Summary
One paragraph: overall quality and whether it is ready to submit.

## MUST fix
1. **<title>** — [file](path#Lx-Ly)
   Scenario: ...
   Fix: ...

## SHOULD consider
1. **<title>** — [file](path#Lx)  — why, and suggested change.

## Nits
- ...

## Done well
3-5 bullets of things the interviewer will likely appreciate.
```

If there are no MUST-fix items, say so explicitly rather than promoting SHOULD items.
