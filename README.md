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

## Run locally

Prerequisites: .NET 10 SDK and Docker (with Compose).

1. Create your local `.env` from the example. `.env` is git-ignored; keep real credentials out of the repo.

   ```sh
   cp .env.example .env
   ```

2. Start PostgreSQL 17 (data is kept in the `pgdata` volume across restarts) and wait until it reports `healthy`:

   ```sh
   docker compose up -d
   docker compose ps
   ```

3. Run the API. In Development it reads `ConnectionStrings:ExpenseDb` from `appsettings.Development.json`, which matches the values in `.env.example`. If you change the credentials in `.env`, override the connection string with user secrets:

   ```sh
   dotnet user-secrets --project src/TestFactory.Api init
   dotnet user-secrets --project src/TestFactory.Api set "ConnectionStrings:ExpenseDb" "Host=localhost;Port=5432;Database=expense_tracker;Username=<user>;Password=<password>"
   dotnet run --project src/TestFactory.Api
   ```

4. Check the database connection:

   ```sh
   curl http://localhost:5157/health
   ```

   It returns `Healthy` (HTTP 200) when the database is reachable and `Unhealthy` (HTTP 503) when it is not, for example after `docker compose stop`.

In other environments, set the connection string with the `ConnectionStrings__ExpenseDb` environment variable. The API does not start without it.
## Test

```sh
dotnet test
```

## Factory spike sandbox

This repo is also the sandbox for evaluating Factory Droids: issue → PR, automatic review, CI babysitting, guardrailed auto-merge, parallel runs and custom subagents. See [docs/spike/README.md](docs/spike/README.md) for setup and the QA test plan, and [docs/spike/write-up.md](docs/spike/write-up.md) for results.
