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

3. Store the connection string in user secrets (it is not checked in) and run the API. Use the `POSTGRES_USER`, `POSTGRES_PASSWORD` and `POSTGRES_DB` values from your `.env`; the database name must match `POSTGRES_DB`:

   ```sh
   dotnet user-secrets --project src/TestFactory.Api set "ConnectionStrings:ExpenseDb" "Host=localhost;Port=5432;Database=<POSTGRES_DB>;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>"
   dotnet run --project src/TestFactory.Api
   ```

   The values in `.env` only take effect when the `pgdata` volume is created. To change the credentials or database name later, either recreate the volume (`docker compose down -v`, which deletes the data) or change them in PostgreSQL itself (for example `ALTER USER ... PASSWORD ...`), then update the user secret to match.

4. Check the database connection:

   ```sh
   curl http://localhost:5157/health
   ```

   It returns `Healthy` (HTTP 200) when the database is reachable and `Unhealthy` (HTTP 503) when it is not, for example after `docker compose stop`.

In other environments, set the connection string with the `ConnectionStrings__ExpenseDb` environment variable. The API does not start without it.

## Database migrations

The API uses EF Core with Npgsql (`AppDbContext` in `src/TestFactory.Api/Data/`). Table and column names are snake_case. Each entity's mapping lives in its own class in `Data/Configurations/`, and all of them are picked up automatically. Migrations live in `src/TestFactory.Api/Data/Migrations/`.

Migrations are **not** applied when the API starts. Apply them by hand. The `dotnet-ef` version is pinned in `.config/dotnet-tools.json`, so restore it once:

```sh
dotnet tool restore
```

The `dotnet ef` commands read the connection string from the same place as the API (user secrets or the `ConnectionStrings__ExpenseDb` environment variable, see "Run locally"). Check that the context is found and the database is reachable:

```sh
dotnet ef dbcontext info --project src/TestFactory.Api
```

Add a migration after changing entities or their configuration:

```sh
dotnet ef migrations add <MigrationName> --project src/TestFactory.Api --output-dir Data/Migrations
```

Apply all pending migrations to the database:

```sh
dotnet ef database update --project src/TestFactory.Api
```

Remove the latest migration if it has not been applied yet:

```sh
dotnet ef migrations remove --project src/TestFactory.Api
```

## Test

```sh
dotnet test
```

## Factory spike sandbox

This repo is also the sandbox for evaluating Factory Droids: issue → PR, automatic review, CI babysitting, guardrailed auto-merge, parallel runs and custom subagents. See [docs/spike/README.md](docs/spike/README.md) for setup and the QA test plan, and [docs/spike/write-up.md](docs/spike/write-up.md) for results.
