# AGENTS.md

Instructions for Droids (and other coding agents) working in this repository.

## Project

- ASP.NET Core Web API on .NET 10. Solution: `TestFactory.slnx`.
- `src/TestFactory.Api/`: controllers, models and services. Services are registered in `Program.cs`.
- `tests/TestFactory.Api.Tests/`: xUnit tests, mirroring the `src` folder layout (`Controllers/`, `Models/`, `Services/`).
- Time-dependent code takes a `TimeProvider`; tests use `FixedTimeProvider`.

## Commands

```sh
dotnet build TestFactory.slnx
dotnet test TestFactory.slnx
```

Both must pass before work is finished.

## Conventions

- Primary constructors for services, `IReadOnlyList<T>` for returned collections, nullable enabled.
- Validate input at the controller boundary and return `400` with problem details for bad input.
- Test names: `Method_Condition_ExpectedResult`. Use `[Theory]` with `[InlineData]` for value ranges.
- Keep changes focused on the ticket. Do not reformat or refactor unrelated code.

## Out of bounds

Do not change these without a human explicitly asking for it. PRs that touch them are never auto-merged (see `.github/automerge/protected-paths.txt`):

- `.github/` (workflows, CODEOWNERS, auto-merge policy) and `.factory/`.
- Authentication or authorization code, anything named `*Auth*`.
- Database migrations, `appsettings*.json`, `*.csproj`/package versions, infrastructure files.
- Anything that handles patient data or PHI.

Never commit secrets. Use placeholders.

## Working a ticket with subagents

For a ticket (issue) that needs code changes, act as the orchestrator and delegate with the Task tool to the project droids in `.factory/droids/`:

1. `implementer`: makes the production code change.
2. `test-writer`: adds or updates xUnit tests for the change. It may run in parallel with `implementer` when the ticket fully specifies the behaviour.
3. `reviewer` (read-only): reviews the combined diff against the ticket and this file.

If `reviewer` reports blocking issues, send them back to `implementer` or `test-writer` once, then run `dotnet build` and `dotnet test` yourself. In your final summary, list which droids you invoked and what each one did.
