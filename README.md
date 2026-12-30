# LLM Gateway

One HTTP address that applications call instead of calling language model providers directly. It checks who is asking, keeps each application inside its daily budget, and moves to another provider when one fails. Written in C# with ASP.NET Core, with a React dashboard.

![The way of one request through the gateway](docs/pictures/request.png)

**Live:** https://gateway.aflah.xyz/ · **Documentation:** https://gateway.aflah.xyz/documentation/ · **Paper:** [docs/PAPER.md](docs/PAPER.md)

| Budgets after 40 requests at once | Measured time and budget, dark theme | Documentation in the site |
|---|---|---|
| ![Budgets after 40 requests at once](docs/pictures/budgets.png) | ![Measured time and budget, dark theme](docs/pictures/measurements-dark.png) | ![Documentation in the site](docs/pictures/documentation.png) |

## Features

- Gives each application its own key, daily money budget, rate limit and list of allowed models. Only a hash of the key is stored
- Hides provider models behind public names such as `fast` and `careful`, and tries them in the order you set
- Moves to the next provider after a timeout, a 429 or a server error, but not when the request itself is wrong
- Leaves a provider alone after repeated failures, then sends one trial call to see if it is back
- Never overspends a budget when many requests arrive together: it sets aside the most a call can cost first, then keeps only the real cost
- Reuses the answer to an identical request, separately for each application
- Records every decision with its reason, without keeping what people wrote
- Runs in two places from the same C# code: the server, and the demo page through WebAssembly

## Run it

The [live demo](https://gateway.aflah.xyz/) runs the gateway in your browser with three simulated providers. No model is called.

To run the server you need the .NET 11 SDK, and Node.js 20 or newer for the dashboard:

```bash
cd web && npm install && npm run build && cd ..
export GATEWAY_ADMIN_KEY=choose-at-least-16-characters
dotnet run --project src/Gateway.Server
```

Open http://localhost:5080, enter the admin key and add an application. It gets a key that is shown once. Then:

```bash
curl http://localhost:5080/v1/chat \
  -H "Authorization: Bearer gw_YOUR_KEY" \
  -d '{"model": "fast", "messages": [{"role": "user", "content": "Hello"}]}'
```

The providers in the standard settings are simulated too. To add a real Claude model under the name `claude`, which costs money:

```bash
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
dotnet run --project src/Gateway.Server --environment Claude
```

## Measured

Run on GitHub on 2026-12-29 (4 processors, Ubuntu 26.04.1 LTS, .NET 11.0.1). Brackets hold the 95% range. The numbers are in `results/measurements.json`.

**Time added to each request.** 10,000 pairs of calls, one at a time, to a stand-in provider that answers at once.

| Call | Median | 95th percentile |
|---|---|---|
| Directly to the provider | 0.073 ms (0.072 to 0.073) | 0.180 ms (0.178 to 0.182) |
| Through the gateway | 0.314 ms (0.312 to 0.315) | 0.690 ms (0.679 to 0.707) |
| Added by the gateway | 0.240 ms (0.239 to 0.241) | 0.523 ms (0.514 to 0.531) |
| Inside the gateway's own code, without HTTP | 0.077 ms (0.076 to 0.077) | 0.134 ms (0.131 to 0.138) |

The median added time was 0.222 to 0.462 ms across the 5 rounds. The first round was the slowest, even after its warm-up calls.

**Budget under a burst.** 300 trials, each with 100 callers starting at the same moment and trying 8 times, on a budget for 10 calls at their highest cost. The provider keeps its own bill.

| Method | Trials that overspent | Middle bill, share of the budget | Highest bill, share of the budget |
|---|---|---|---|
| This gateway | 0 of 300 (0.0% to 1.3%) | 90.3% | 99.0% |
| Check first, add the cost afterwards | 300 of 300 (98.7% to 100.0%) | 540.0% | 626.0% |

The second row is a comparison without the gateway, to show that the test catches overspending. The gateway's own count was below the provider's bill in 0 of 300 trials.

## Test it

```bash
dotnet test
cd web && npm install && npm test
```

With both parts built, `bash tests/smoke.sh` starts the real server and sends it a request. To repeat the measurements: `dotnet run -c Release --project measure/Gateway.Measure -- results/measurements.json`.

## How it works

![Architecture of LLM Gateway](docs/architecture.svg)

1. The key is hashed and looked up. The application must be allowed to use the model name.
2. A token bucket checks the rate. It allows a short burst and refills steadily.
3. If this application asked exactly the same before, the saved answer is returned at no cost.
4. For the next provider in the list, the gateway works out the most the call can cost and sets that money aside in one locked step. If it does not fit in today's budget, the request is refused.
5. The provider is called with a time limit. On success the real cost replaces the money set aside. On a clean failure all of it is freed and the next provider is tried.
6. If a call was sent but no answer came back, it may still be billed, so the whole amount counts as spent.

The rules live in `src/Gateway.Core`, which knows nothing about HTTP or files. Time and randomness are passed in, so the tests control the clock.

## Limits

- The Claude connection is tested against a stand-in and has not been run with a real API key
- The budget guarantee depends on correct prices in the settings, and on a token never standing for less than one byte of text
- Money set aside for running calls cannot be used by others, so in a burst some requests are refused that would have fitted at their real cost
- Calls that time out count at their highest possible cost, so a slow provider can use up a budget faster than its real bill
- Run one gateway for each database. A lock file stops a second one from starting on it
- A power cut can lose the last few entries in the database. A crash of the program alone does not
- Saved answers, rate limits and breaker states are kept in memory, so a restart clears them
- Two identical requests at the same moment are both sent, because neither has a saved answer yet
- Replies are sent whole. There is no streaming, and no tools or images
- The server listens on your own computer over plain HTTP. Put it behind HTTPS before other machines use it
- The measurements use a stand-in provider on the same computer, so they leave out real network conditions

## Documentation

| Page | What it answers |
|---|---|
| [Overview](https://gateway.aflah.xyz/documentation/overview/) | What the gateway does, why it exists and how one request passes through it. |
| [Run it](https://gateway.aflah.xyz/documentation/run/) | Start the server, add an application and send the first request. |
| [API](https://gateway.aflah.xyz/documentation/api/) | Every address, field and error of the server. |
| [Failures and storage](https://gateway.aflah.xyz/documentation/failures/) | Which failures move on to the next provider, what they cost, and what survives a restart. |
| [Measurements](https://gateway.aflah.xyz/documentation/measurements/) | How much time the gateway adds, whether a budget holds under a burst, and how both were measured. |
| [Code and tests](https://gateway.aflah.xyz/documentation/code/) | Where everything is and how to test it. |
| [Safety and limits](https://gateway.aflah.xyz/documentation/limits/) | What protects the server, and what the gateway does not do. |
| [Research paper](https://gateway.aflah.xyz/documentation/paper/) | Question, method, data, results, failures and references. |

The pages are built from this file and [docs/DOCUMENTATION.md](docs/DOCUMENTATION.md) by `node site/build.mjs`, and the tests fail when they are out of date.

## Credits

- Typeface [Public Sans](https://github.com/uswds/public-sans), SIL Open Font Licence, and icons from [Phosphor](https://phosphoricons.com), MIT
- [ASP.NET Core and .NET](https://github.com/dotnet/aspnetcore), MIT
- [Anthropic C# SDK](https://github.com/anthropics/anthropic-sdk-csharp), MIT
- [SQLite](https://sqlite.org), public domain, through [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore), MIT
- [React](https://react.dev), MIT, and [xUnit](https://xunit.net), Apache 2.0
- Providers, models, applications and messages in the demo are invented

## Support

Questions or bugs: [support@aflah.xyz](mailto:support@aflah.xyz)

## Licence and copyright

Copyright © 2026 Mohammed Aflah ([aflah.xyz](https://aflah.xyz)). Released under the [MIT Licence](LICENSE). Third-party parts keep their own licences.
