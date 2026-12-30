# LLM Gateway: documentation

## Files

| Folder | Purpose |
|---|---|
| `src/Gateway.Core` | All the rules. `ModelGateway.cs` is the path of one request, `BudgetLedger.cs` is the budget |
| `src/Gateway.Server` | HTTP addresses, SQLite storage and the Claude provider |
| `src/Gateway.Browser` | The same Core compiled to WebAssembly for the demo |
| `web` | The React page. `npm run build` makes the dashboard, `bash web/engine.sh` and `npm run build:demo` make the demo |
| `site` | Menu, address and chapters of the web page, and `build.mjs`, which writes the documentation pages |
| `docs/PAPER.md` | The research paper: question, method, data, results, limits and references |
| `tests` | xUnit tests and the smoke test |
| `measure` | The measurements |

## Sending a request

`POST /v1/chat` with the header `Authorization: Bearer gw_...`

| Field | Meaning |
|---|---|
| `model` | A public model name from the settings |
| `messages` | 1 to 100 messages with `role` (`user` or `assistant`) and `content`. The last one must be from the user |
| `system` | Optional instructions for the model |
| `maxTokens` | Longest reply, 1 to 16,000. Standard 1,024. It also limits the cost |
| `cache` | `false` asks for a new answer. Standard `true` |

An unknown field is an error, so a misspelt limit is never ignored. The reply:

```json
{
  "id": "0199a1b2c3d4...",
  "model": "fast",
  "text": "...",
  "finish": "complete",
  "answeredBy": { "provider": "Northgate", "model": "wren-small" },
  "usage": { "inputTokens": 21, "outputTokens": 160 },
  "cost": 0.000821,
  "fromCache": false
}
```

`finish` is `complete`, `length` when the reply hit `maxTokens`, or `declined` when the model refused.

Problems look like `{"id": "...", "error": {"code": "budget_exhausted", "message": "..."}}`:

| Status | Code | Meaning |
|---|---|---|
| 400 | `invalid_request` | The body is wrong. The message says where |
| 401 | `unknown_key` | The key is missing or not known |
| 402 | `budget_exhausted` | The call might not fit in today's budget |
| 403 | `model_not_allowed` | This key may not use this model name |
| 422 | `rejected_by_provider` | The provider says the request is not valid |
| 429 | `rate_limited` | Too many requests. `Retry-After` says when to try again |
| 503 | `providers_unavailable` | Every provider failed or is paused |

## Admin addresses

All need `Authorization: Bearer` with the value of `GATEWAY_ADMIN_KEY`. Without that variable they stay shut.

| Address | Purpose |
|---|---|
| `GET /admin/status` | Budgets, providers, running requests and the latest usage records |
| `POST /admin/apps` | Adds an application: `name`, `dailyBudget`, `requestsPerMinute`, `burst`, `models`. Returns its key once |
| `DELETE /admin/apps/{id}` | Removes an application |
| `PUT /admin/simulated/{name}` | Changes a simulated provider: `delayMs`, `fault`, `faultShare` |

`fault` is `None`, `ServerError`, `RateLimited`, `Hangs` or `RejectsRequest`.

## Settings

Models, prices, time limits and simulated providers are in `src/Gateway.Server/appsettings.json`. Prices are US dollars for a million tokens. `appsettings.Claude.json` adds Claude Opus 5.6 at $4 and $20. Check current prices before relying on it. That model needs 30-day data retention on the API account.

| Option | Standard | Meaning |
|---|---|---|
| `FailuresToOpen` | 3 | Failures in a row before a provider is left alone |
| `BreakerPause` | 30 s | How long before the trial call |
| `CacheLifetime` | 10 min | How long an answer is reused |
| `CacheCapacity` | 1000 | How many answers are kept |
| `KeepPrompts` | false | Whether usage records hold the messages |

## Which failures move on

| What happened | Next provider? | Budget | Breaker |
|---|---|---|---|
| 429, 5xx, 408, 409 | Yes | Nothing spent | Counts as a failure |
| Other 4xx such as 401 or 404: the gateway's own key or model name is wrong | Yes | Nothing spent | Counts as a failure |
| Could not connect | Yes | Nothing spent | Counts as a failure |
| Time limit passed, or the connection broke after sending | Yes | Full amount spent | Counts as a failure |
| 400, 413, 422 | No | Nothing spent | Counts as working |
| The application hung up | No | Full amount spent | Not counted |

This assumes providers do not bill for error replies.

## Storage

SQLite holds the applications, the charges and the newest 100,000 usage records. A charge is written at its highest cost before the call and corrected afterwards. If the program stops in between, the high amount stays, so a restart cannot create extra budget. The database is in write-ahead mode without a full disk sync for each write. That is fast, but a power cut can lose the last few writes.

Answers are saved in memory only. The question is kept only as a hash that includes the application.

## The Claude provider

It uses Anthropic's official C# SDK with its own retries switched off, because each attempt needs its own money set aside. Thinking counts towards `maxTokens`, so a very small limit can use it all before any text appears. The effort level is set to low. Anthropic's own fallback to another model after a refusal is not used, because that model could cost more than the amount set aside. The refusal is returned as `declined`.

## How the measurements work

**Added time.** A stand-in provider on its own local HTTP port answers at once. Each pair times one call directly to it and one through the real server on another port, with SQLite storage, taking turns to go first. The difference is the added time. There are 5 rounds of 2,000 pairs, each with fresh servers and 5,000 warm-up pairs left out. A server that has just started is slower: in a first run with 1,000 warm-up pairs the first round added 0.59 ms at the median and the last 0.31 ms. The first round is still the slowest with the longer warm-up. Everything runs in one process on one shared GitHub computer, one call at a time. The 95% ranges use ranks and treat the pairs as independent, so the spread between the rounds is given too.

**Budget.** In each of 300 trials, 100 callers start together and each sends 8 requests in turn over HTTP, for one application whose budget covers 10 worst cases. After a refusal a caller waits 25 ms, so later turns try to use the last part of the budget. The stand-in keeps its own bill, takes 0 to 20 ms, fails one call in ten without billing it, and bills one in twenty but answers too late. The breaker is set high so it does not end a trial early. A trial counts as overspent if the stand-in's bill is above the budget. The same is done with the obvious method, checking what is spent before a call and adding the cost afterwards, to show that the test can catch overspending. It runs without the gateway and calls the stand-in directly.

## Safety

- The server listens on 127.0.0.1 and answers only to the host names in `AllowedHosts`, which stops other websites reaching it through a changed name.
- Bodies are limited to 1 MB. Errors never include internal details.
- Application keys are 256 random bits. The admin key needs at least 16 characters and there is no limit on guesses, so use a long random one.
- The dashboard keeps the admin key in memory only.

## Support

support@aflah.xyz

Copyright © 2026 Mohammed Aflah
