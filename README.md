# test-factory

ASP.NET Core Web API (.NET 10) with an xUnit unit test project.

```
TestFactory.slnx
src/TestFactory.Api/              Web API (controllers)
tests/TestFactory.Api.Tests/      xUnit unit tests
```

## Run

```sh
dotnet run --project src/TestFactory.Api
```

`GET /weatherforecast?days=5` returns a forecast for 1–14 days (default 5); other values return `400` with problem details.
In Development, the OpenAPI document is served at `/openapi/v1.json`.

## Test

```sh
dotnet test
```

## Factory spike sandbox

This repo is also the sandbox for evaluating Factory Droids: issue → PR, automatic review, CI babysitting, guardrailed auto-merge, parallel runs and custom subagents. See [docs/spike/README.md](docs/spike/README.md) for setup and the QA test plan, and [docs/spike/write-up.md](docs/spike/write-up.md) for results.
