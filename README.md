# LLM Gateway

One HTTP address that applications call instead of calling language model providers directly. It checks who is asking, keeps each application inside its daily budget, and moves to another provider when one fails. Written in C# with ASP.NET Core, with a React dashboard.

![LLM Gateway screenshot](docs/screenshot.png)

**Live demo:** https://mohd-aflah.github.io/llm-gateway/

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

The [live demo](https://mohd-aflah.github.io/llm-gateway/) runs the gateway in your browser with three simulated providers. No model is called.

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

The first measurements are being made on GitHub.

## Test it

```bash
dotnet test
cd web && npm install && npm test
```

With both parts built, `bash tests/smoke.sh` starts the real server and sends it a request. To repeat the measurements: `dotnet run -c Release --project measure/Gateway.Measure -- results/measurements.json`.

## How it works

1. The key is hashed and looked up. The application must be allowed to use the model name.
2. A token bucket checks the rate. It allows a short burst and refills steadily.
3. If this application asked exactly the same before, the saved answer is returned at no cost.
4. For the next provider in the list, the gateway works out the most the call can cost and sets that money aside in one locked step. If it does not fit in today's budget, the request is refused.
5. The provider is called with a time limit. On success the real cost replaces the money set aside. On a clean failure all of it is freed and the next provider is tried.
6. If a call was sent but no answer came back, it may still be billed, so the whole amount counts as spent.

The rules live in `src/Gateway.Core`, which knows nothing about HTTP or files. Time and randomness are passed in, so the tests control the clock.

More detail is in [docs/DOCUMENTATION.md](docs/DOCUMENTATION.md).

## Limits

- The Claude connection is tested against a stand-in and has not been run with a real API key
- The budget guarantee depends on correct prices in the settings, and on a token never standing for less than one byte of text
- Calls that time out count at their highest possible cost, so a slow provider can use up a budget faster than its real bill
- Run one gateway for each database. The file is locked, so a second one will not start on it
- A power cut can lose the last few entries in the database. A crash of the program alone does not
- Saved answers, rate limits and breaker states are kept in memory, so a restart clears them
- Two identical requests at the same moment are both sent, because neither has a saved answer yet
- Replies are sent whole. There is no streaming, and no tools or images
- The server listens on your own computer over plain HTTP. Put it behind HTTPS before other machines use it
- The measurements use a stand-in provider on the same computer, so they leave out real network conditions

## Credits

- [ASP.NET Core and .NET](https://github.com/dotnet/aspnetcore), MIT
- [Anthropic C# SDK](https://github.com/anthropics/anthropic-sdk-csharp), MIT
- [SQLite](https://sqlite.org), public domain, through [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore), MIT
- [React](https://react.dev), MIT, and [xUnit](https://xunit.net), Apache 2.0
- Typeface: Sofia Sans Semi Condensed, SIL Open Font Licence
- Providers, models, applications and messages in the demo are invented

## Support

Questions or bugs: [support@aflah.xyz](mailto:support@aflah.xyz)

## Licence and copyright

Copyright © 2026 Mohammed Aflah ([aflah.xyz](https://aflah.xyz)). Released under the [MIT Licence](LICENSE). Third-party parts keep their own licences.
