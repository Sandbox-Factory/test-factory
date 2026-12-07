---
name: review-guidelines
description: Repository-specific checks added to every Droid code review in this repo.
---

Additional checks for this codebase:

- Input validation belongs in controllers; invalid input returns `400` with problem details, not `500`.
- New or changed behaviour must have xUnit tests covering boundaries and invalid input. Flag missing tests as P1.
- Time-dependent code must use the injected `TimeProvider`, never `DateTime.Now`/`UtcNow`.
- Flag as P0 any hard-coded secret, connection string or token.
- Flag as P1 any change to authentication/authorization, database migrations, `appsettings*.json`, package references, infrastructure or code that handles patient data (PHI). These need a human reviewer and are not eligible for auto-merge.
- Flag changes that go beyond what the PR description or linked issue asks for.
