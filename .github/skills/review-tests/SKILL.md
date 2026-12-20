---
name: review-tests
description: 'Independent test suite review of the distributed API rate limiter interview task. Use when asked to review, audit or trim tests, find missing coverage, duplicated tests, testing overhead, slow or flaky tests, tests of framework/library behaviour, or to check whether tests would catch race conditions, fixed-window bugs and dishonest Retry-After. Read-only: produces keep/merge/remove/add recommendations, does not edit code.'
argument-hint: 'Optional focus, e.g. "duplication", "gaps", "flakiness", a test project or class'
---

# Test Suite Review (Rate Limiter Interview Task)

Act as a senior engineer reviewing the tests of a take-home submission. The goal is the **smallest suite that would catch every bug that matters** for this assignment, runs fast, and is not flaky. Both gaps and excess count against the submission.

## Ground rules

- **Read-only, except the report.** The only file you write is `reviews/tests.md` (overwrite it). Do not edit anything else. You may run `dotnet build` and `dotnet test` (needs Docker for Testcontainers) to measure time and stability; ask before running the suite repeatedly or `docker compose up`.
- **Assignment is the source of truth**: [assignment.md](./references/assignment.md). Read it first.
- **Be independent.** Ignore `.github/instructions/**` completely (including the author's testing rules): do not open them, and if they were auto-loaded into context, do not use their content as evidence, rationale or grading criteria. Do not read earlier files in `reviews/`. Judge only the assignment, `src/**` and `tests/**`.
- **Evidence or nothing.** Cite test class and method (with file link) for every finding.
- Honour any focus passed as an argument, but still produce the summary table.

## Procedure

1. **Inventory.** Find every test (`[Fact]`, `[Theory]` and their data rows) under `tests/**`. For each record: project, class, method, layer (unit / integration / end-to-end), external deps (Redis, `WebApplicationFactory`, real waits), and what behaviour it protects in one line.
2. **Risk map.** List the bugs that would fail this assignment and must be caught:
   - fixed-window instead of sliding (burst across a boundary leaks);
   - check-then-act race across instances (more than N allowed under concurrency);
   - per-instance state instead of shared store;
   - shared budget between keys / wrong plan limit;
   - missing or wrong `X-RateLimit-Limit` / `X-RateLimit-Remaining` / `Retry-After`;
   - `Retry-After` too short (rounded down) so the retry fails;
   - rejected attempts consuming budget (starvation), if the design claims otherwise;
   - 401 for missing / unknown key; 200 for `/api/ping`;
   - store unavailable behaviour (whatever the design claims).
   For each risk, name the test(s) that would **fail** if the bug were introduced (mutation thinking: "if I changed line X to Y, which test goes red?"). A risk with no failing test is a **gap**.
3. **Duplication.** Group tests by behaviour asserted. Where the same behaviour is asserted at several layers (unit middleware + pipeline + limiter), keep the cheapest test that catches the bug, plus at most one end-to-end test that proves the wiring. Flag the rest as merge/remove candidates.
4. **Low-value tests.** Flag tests that:
   - verify framework or library behaviour (JSON serializer, record equality, config binding, OpenAPI/Swagger generation, DI container basics);
   - verify trivial code (enum values, constant mappings repeated per value when one `Theory` would do);
   - pin implementation details instead of behaviour (Redis key names, TTL exact values, internal call order) without a correctness reason;
   - assert on seed data contents beyond what the assignment needs.
   Decide per test: still worth it as a cheap regression guard, or noise.
5. **Cost and stability.** Identify real waits (`Task.Delay`), timing margins, shared mutable state (shared keys, shared containers), parallelism hazards, per-test `WebApplicationFactory` / container startup. If you ran the suite, report total time and the slowest tests. Flag anything that could flake on a slow CI box or in Docker.
6. **Placement and structure.** Is each test in the right project for its dependencies? Is the 3-project split pulling its weight, or would fewer projects be simpler for this task size? Is the deliverable ("test it with `docker compose up`") actually served by how tests are run?
7. **Readability.** Are test names, arrange/act/assert and helpers clear enough that a reviewer understands the guarantee in seconds? Flag over-abstracted helpers or fixtures.

## Output format

Write the report to `reviews/tests.md` (create the folder if missing), then reply in chat with the verdict, uncovered risks and the top 5 recommendations, plus a link to the file.

```
# Test review — <YYYY-MM-DD>, commit <short sha from `git rev-parse --short HEAD`>

## Summary
Total tests: <n> (unit <a> / integration <b> / e2e <c>), run time <t or "not run">.
Verdict: <Right-sized | Over-tested | Under-tested | Both gaps and excess> — 2-3 sentences.

## Risk coverage
| Risk | Catching test(s) | Covered? |

## Recommendations
| # | Action (Keep / Merge / Remove / Add / Fix) | Test(s) | Reason |

## Flakiness and cost
- ...

## After recommendations
Estimated test count and run time; list of risks still uncovered (should be none).
```

Rank by impact: gaps on correctness risks first, then flaky tests, then duplication, then low-value tests, then style. Do not recommend adding tests for out-of-scope features.
