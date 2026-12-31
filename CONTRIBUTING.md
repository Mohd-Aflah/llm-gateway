# Contributing

Small changes with one purpose are the easiest to review.

## What you need

- The .NET 11 SDK
- Node.js 20 or newer, for the dashboard in `web`

## Check your change

GitHub runs these on every push and pull request, see `.github/workflows/test.yml`. Run them from the main folder before you send a change.

```bash
dotnet format --verify-no-changes
dotnet build
dotnet test --no-build
cd web
npm ci --ignore-scripts
npm run site -- --check
npm test
npm run build
cd ..
bash tests/smoke.sh
```

- `dotnet format --verify-no-changes` fails when a file is not formatted. `dotnet format` formats it.
- The build treats warnings as errors.
- `npm run site -- --check` fails when the documentation pages are out of date. They are built from `README.md` and `docs/DOCUMENTATION.md`.
- `bash tests/smoke.sh` needs both builds. It starts the real server on port 5080, opens the dashboard, sends one request and stops the server.

## Tests

- The tests need no key, no secret and no network. Keep it that way. Use the simulated providers and the fake clock.
- Name a test as a sentence that says what must hold, such as `A_refused_request_does_not_use_up_the_refill`.
- For a fault, write the failing test first and then the fix.

## What a change starts on `main`

- A change under `src/Gateway.Core`, `src/Gateway.Server` or `measure` runs the measurements again and saves `results/measurements.json`.
- A change under `web`, `site`, `docs`, `results`, `src/Gateway.Core` or `src/Gateway.Browser`, or to `README.md`, publishes the site again.

## Style

- Plain, short sentences in text, comments and commit messages
- British spelling, as in "licence"
- Spaces, not tabs: four in C#, two elsewhere. See `.editorconfig`

## Security problems

Do not open a public issue. See [SECURITY.md](SECURITY.md).
