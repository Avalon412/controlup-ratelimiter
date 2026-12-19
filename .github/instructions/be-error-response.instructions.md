---
applyTo: 'src/**'
description: 'Backend error response contract: shape, content type, and how errors are produced and delivered. Read before adding or changing any code that returns an error (4xx/5xx).'
---

# Backend Error Responses

## Shape

Every error response (any 4xx/5xx produced by the API) has exactly this JSON body:

```json
{
  "title": "Api key validation error",
  "status": 401,
  "detail": "Api key is empty or invalid",
  "errors": []
}
```

| Field    | Type       | Rules                                                                                          |
|----------|------------|------------------------------------------------------------------------------------------------|
| `title`  | `string`   | Short, stable, human-readable name of the error category. Same for all occurrences of that error. |
| `status` | `number`   | HTTP status code; always equals the response status line.                                      |
| `detail` | `string`   | One sentence explaining this occurrence. Never contains stack traces, internals, or secrets (do not echo the submitted API key). |
| `errors` | `string[]` | Flat array of messages. `[]` when there is nothing to itemize. Never `null`, never omitted, never an object/dictionary. |

- Property names are camelCase.
- No extra properties (`type`, `instance`, `traceId`, ...) unless this file is updated first.

## Delivery

- Content type: `application/json`.
- The body is the `ErrorResponse` record in `RateLimiter.Web` (`Errors/`). Do not return `ProblemDetails`, `Results.Problem`, `Results.BadRequest(...)` or ad-hoc anonymous objects for errors.
- Errors are written through `ErrorResponse` helpers so status and body cannot disagree.
- Error responses are produced only in `RateLimiter.Web` (middleware/endpoints). `Core` and `Infrastructure` do not know about HTTP; they signal failure via return values or exceptions which Web translates.
- Endpoints that can return errors declare them in OpenAPI with `.Produces<ErrorResponse>(statusCode)`.
- Headers required by a specific error (e.g. `Retry-After` on 429) are set in addition to the body.

## Catalog

| Status | Title                      | Detail                                 | When                                      |
|--------|----------------------------|----------------------------------------|-------------------------------------------|
| 401    | `Api key validation error` | `Api key is empty or invalid`          | `X-Api-Key` missing, blank, or unknown    |
| 429    | `Rate limit exceeded`      | `Request rate limit exceeded for this api key` | Key has used its budget for the rolling window; also sends `Retry-After` and `Retry-After-Ms` |
| 503    | `Rate limiter unavailable` | `Rate limiting service is temporarily unavailable` | Redis unreachable or timed out (fail closed) |

Add a row here whenever a new error is introduced.
