---
name: review-guidelines
description: Repository-specific checks added to every Droid code review in this repo.
---

Additional checks for this codebase:

- Input validation belongs in controllers; invalid input returns `400` with problem details, not `500`.
- New or changed behaviour must have xUnit tests covering boundaries and invalid input. Flag missing tests as P1.
- Time-dependent code must use the injected `TimeProvider`, never `DateTime.Now`/`UtcNow`.
- Flag as P0 any real secret, token, private key or non-local credential. Placeholder or local-development credentials (e.g. `localhost` connection strings in `appsettings.Development.json`, `.env.example`) are at most P2: suggest user secrets or environment variables.
- Do not raise findings just because a change touches a protected area (auth, migrations, `appsettings*.json`, package references, infrastructure, PHI). CODEOWNERS and branch protection already route those PRs to a human. Review the code itself, and apply extra scrutiny to auth and PHI handling.
- Flag changes that go beyond what the PR description or linked issue asks for.
