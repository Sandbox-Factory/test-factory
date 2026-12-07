# Factory spike: sandbox setup and QA test plan

> Note: the WeatherForecast sample that the example tickets below refer to has since been removed from the API.

This repo is the sandbox for the Factory (factory.ai) spike: Droids take a ticket to a merged PR, with automatic review, CI fixing, guardrailed auto-merge, parallel runs and custom subagents. Record results in [write-up.md](write-up.md).

## How the pieces fit

```
issue (+ "@droid", optional "automerge" label)
  └─ droid-issue.yml ── droid exec (parent) ──Task──> implementer / test-writer / reviewer  (.factory/droids/)
        └─ opens PR (label "automerge" copied from the issue), usage/credits in the PR body
              ├─ pr-build-test.yml      check "Build and Unit Tests"   (required)
              │     └─ on failure: droid-ci-steward.yml  → Droid retries / commits a fix
              ├─ droid-review.yml       check "Droid Review"           (required; passes once the review finished)
              │     ├─ unresolved Droid threads: "Request Droid fix" job → "@droid fix" → droid.yml
              │     │     (instant, max 2 per PR; off with DROID_INSTANT_FIX=false)
              │     └─ droid-scheduled-fix.yml (cron, opt-in): "@droid fix" every N min, max M per PR → Slack
              └─ auto-merge.yml         guardrails → arms GitHub native auto-merge (squash)
                    └─ GitHub merges when all required checks pass and all conversations are resolved
```

**Who merges:** GitHub, not Factory. Factory's docs and `droid-action` have no merge step, and the action states that Droid "never approves or requests changes". `auto-merge.yml` runs `gh pr merge --auto --squash` as `github-actions[bot]`. GitHub then merges once branch protection is satisfied.

| File | Purpose |
|---|---|
| [.github/workflows/droid-issue.yml](../../.github/workflows/droid-issue.yml) | Issue → Droid (parent + subagents) → PR. Records Factory credits per run. |
| [.github/workflows/droid-review.yml](../../.github/workflows/droid-review.yml) | Automatic Droid review on every non-draft PR, plus the "Request Droid fix" babysitter job. |
| [.github/workflows/droid-scheduled-fix.yml](../../.github/workflows/droid-scheduled-fix.yml) + [.github/scripts/droid-scheduled-fix.sh](../../.github/scripts/droid-scheduled-fix.sh) | Scheduled fixer: periodically asks Droid to fix open PRs with unresolved Droid threads and reports to Slack. |
| [.github/workflows/droid.yml](../../.github/workflows/droid.yml) | `@droid review / fix / security / ...` commands on PRs. |
| [.github/workflows/droid-ci-steward.yml](../../.github/workflows/droid-ci-steward.yml) + [.github/droid-ci.yml](../../.github/droid-ci.yml) | CI babysitter: retries flaky jobs and commits fixes for failing build/tests. |
| [.github/workflows/auto-merge.yml](../../.github/workflows/auto-merge.yml) + [.github/automerge/](../../.github/automerge/) | Auto-merge eligibility (label, size, protected paths) and arming/disarming. |
| [.github/CODEOWNERS](../../.github/CODEOWNERS) | Paths that always need a human approval. |
| [.factory/review.yaml](../../.factory/review.yaml), [.factory/skills/review-guidelines/SKILL.md](../../.factory/skills/review-guidelines/SKILL.md) | Review settings (findings never fail the check; unresolved threads block merge) and repo-specific review rules. |
| [.factory/droids/](../../.factory/droids/), [AGENTS.md](../../AGENTS.md) | Custom droids `implementer`, `test-writer`, `reviewer`, and the orchestration instructions. |
| [scripts/droid-parallel.sh](../../scripts/droid-parallel.sh) | Several Droids in parallel from the CLI, one git worktree each, with cost and overlap report. |
| [scripts/setup-github.sh](../../scripts/setup-github.sh) | Repo settings, labels and branch protection. |

## Guardrails (what may auto-merge)

A PR is auto-merged only when **all** of these hold:

1. It opted in with the `automerge` label (copied from the issue for Droid PRs) and has no `do-not-merge` label.
2. It comes from a branch in this repo (not a fork) and is not a draft.
3. It changes ≤ 30 files and ≤ 1200 lines. To change the limits, set the repository variables `AUTOMERGE_MAX_FILES` / `AUTOMERGE_MAX_LINES`.
4. No changed path matches [protected-paths.txt](../../.github/automerge/protected-paths.txt): `.github/`, `.factory/`, `AGENTS.md`, `*.csproj`, `*.slnx`, `appsettings*.json`, anything with `auth`, `Migrations/`, Dockerfiles, infra and Terraform, and patient/PHI/PII files.
5. GitHub branch protection passes: `Build and Unit Tests` and `Droid Review` are green, and every review conversation is resolved.

Independently of the label, CODEOWNERS plus "Require review from Code Owners" forces a human approval on the protected paths, even if someone arms auto-merge by hand.

The eligibility script, the protected-path list and the review gating are read from the **base** commit (`.github/automerge/`, `.factory/review.yaml`), so a PR cannot loosen its own rules. A PR could still edit `auto-merge.yml` itself. It runs on `pull_request`, because GitHub blocks `pull_request_target` in public repos since Dec 2, 2026. But any such edit is a protected-path change, so CODEOWNERS requires a human approval before it can merge.

**Kill switch:** set the repository variable `AUTOMERGE_ENABLED` to `false`. Armed PRs are disarmed on their next event; run `gh pr merge <n> --disable-auto` to disarm one immediately.
**Rollback:** `gh pr revert <n>` (or the Revert button on the merged PR) opens a revert PR; it goes through the same checks.

## One-time setup

Prerequisites: admin on the sandbox repo, a Factory account and API key.

1. **Factory GitHub App.** Install the Factory Droid GitHub App on the repo: app.factory.ai → Integrations → GitHub, or run `/install-code-review` in the `droid` CLI. The review and CI Steward workflows exchange their OIDC token for an app token, so the app must have access to this repo.
2. **Secrets** (Settings → Secrets and variables → Actions):
   - `FACTORY_API_KEY`: from app.factory.ai → Settings → API keys.
   - `DROID_PR_TOKEN`: a fine-grained PAT for this repo with *Contents*, *Pull requests* and *Issues*: read/write. It is needed so that Droid-opened PRs and the automatic `@droid fix` comments trigger the other workflows; events created with `GITHUB_TOKEN` do not.
3. **Merge this branch to main.** `issue_comment` and `workflow_run` workflows only run from the default branch. This PR touches `.github/`, so a human merges it.
4. **Repo settings, labels, branch protection:** `bash scripts/setup-github.sh`. This **replaces** the current classic protection on `main`: it drops the 1-approval requirement and the bypass list, and adds `Droid Review` as a required check with code-owner review. Run it after step 3. If you run it earlier, the `Droid Review` check that is now required blocks the PR from step 3 until that review has run.
5. **Ruleset check.** The existing ruleset `base` also applies to `main`. Its pull-request rule has `require_extra_approval_for_unattributed_changes: true`. If Droid- or bot-pushed commits make GitHub ask for an approval, note it in the write-up and decide whether to turn that rule off for the sandbox.
6. **Optional:** set the repository variable `AUTOMERGE_ENABLED=true` (any value other than `false` keeps auto-merge enabled).
7. **Models (optional) and BYOK.** Two repository variables choose the model for every Droid workflow (issue tasks, the automatic review, `@droid review` / `@droid security`, CI Steward) and for `scripts/droid-parallel.sh`:
   - `DROID_MODEL`: the default model, billed in Factory credits. Use a Factory model ID such as `claude-opus-5-5`, or a tier alias such as `anthropic-latest-balanced`. Leave it empty for each tool's own default: Factory's default model for issue tasks, and the `review_depth` preset for reviews.
   - `DROID_BYOK_MODEL`: optional BYOK model from [.factory/byok.json](../../.factory/byok.json), e.g. `custom:openrouter-sonnet`, billed by OpenRouter. It needs the `OPENROUTER_API_KEY` secret.

   [droid-model.sh](../../.github/scripts/droid-model.sh) picks `DROID_BYOK_MODEL` only when BYOK is fully configured: the key is set, and `byok.json` on the trusted ref defines that ID. Otherwise the run **falls back** to `DROID_MODEL` with a warning, keeping Factory's default limits and billing, instead of failing. A `custom:` value left in `DROID_MODEL` (the old setup) is still treated as the BYOK model. `@droid fix`, `@droid resolve` and questions in threads always use Factory's default model: the action's command mode has no model input and ignores custom settings. Locally: `OPENROUTER_API_KEY=... scripts/droid-parallel.sh --model custom:openrouter-haiku <issues>`. Without `--model`, the script reads the same repository variables.
8. **Optional, scheduled fixer instead of the instant one.** Repository variables:
   - `DROID_SCHEDULED_FIX=true` turns it on.
   - `DROID_FIX_INTERVAL_MINUTES` sets the minimum time between requests on the same PR (default 120). The workflow checks every 30 minutes, so the effective interval is rounded up to the next check.
   - `DROID_FIX_MAX_ATTEMPTS` sets the requests per PR before a person must take over (default 3).
   - `DROID_INSTANT_FIX=false` turns off the instant "Request Droid fix" job, so the two fixers do not both fire.

   For Slack, create an incoming webhook for the channel and add it as the secret `SLACK_WEBHOOK_URL`. Without it, the run only writes its job summary. Test with Actions → **Droid Scheduled Fixer** → Run workflow (optionally one PR number, with "ignore interval").

## QA test plan

Use the [Droid task](../../.github/ISSUE_TEMPLATE/droid-task.yml) issue form. Its `@droid` trigger starts Droid when the issue is created. For each test, record the links in the [write-up](write-up.md) evidence table.

### T1. A Droid opens a PR from a ticket (AC 1)

1. Create an issue with the Droid task form. Do **not** add `automerge`. Ticket A:
   > **What to change:** Add `GET /weatherforecast/summaries` returning the list of possible forecast summaries (the values in `WeatherForecastService.Summaries`) as a JSON array.
   > **Acceptance criteria:** returns 200 with all 10 summaries in order; covered by a controller unit test.
2. Expected: the issue gets a "Droid is working on this issue" comment with a run link. Within the run, a PR titled like the issue is opened, with `Closes #<n>`, a summary and a **Droid usage** table. The issue gets a "Droid opened <PR>" comment.

### T2. Automatic Droid review with inline comments (AC 2)

1. On the PR from T1, wait for the `Droid Review` check.
2. Expected: the check runs without anyone commenting. Droid posts a summary comment and, where it finds issues, inline comments on lines of the diff. A clean PR may have no inline comments. To force some, push a commit to the branch that adds an obvious bug (see T5) and check that inline comments appear on the new commit.

### T3. Auto-merge with no merge click (AC 3)

1. Create Ticket B with the `automerge` label added at creation:
   > **What to change:** Add a read-only `TemperatureK` property to `WeatherForecast` (Kelvin = Celsius + 273.15, rounded to 2 decimals) and include it in the API response.
   > **Acceptance criteria:** `TemperatureK` is correct for -20, 0 and 54 °C; unit tests cover it.
2. Expected: the PR has the `automerge` label. The **Auto-merge** status comment says "armed". The PR shows "Auto-merge enabled by github-actions". When `Build and Unit Tests` and `Droid Review` pass and conversations are resolved, the PR merges with no human action.
3. Record from the PR timeline: who enabled auto-merge, who merged, the merge method, and the required checks listed in the merge box. The expected answer is *GitHub native auto-merge, enabled by github-actions[bot] (auto-merge.yml), gated by `Build and Unit Tests` + `Droid Review` + conversation resolution*.
4. If Droid leaves P2 comments, the PR waits until those threads are resolved (by the "Resolve fixed Droid threads" job after Droid marks them fixed, or by a person). Record this as a finding.

### T4. A PR that fails CI is not merged (AC 4)

1. Create a branch from main that breaks a test, open a PR, label it `automerge` and `no-droid-ci` (keeps CI Steward out of it at first):
   ```sh
   git switch -c qa/ci-fails origin/main
   sed -i 's/Assert.Equal(days, result.Count);/Assert.Equal(days + 1, result.Count);/' tests/TestFactory.Api.Tests/Services/WeatherForecastServiceTests.cs
   git commit -am "QA: break a unit test" && git push -u origin qa/ci-fails
   gh pr create --fill --label automerge --label no-droid-ci
   ```
2. Expected: auto-merge is armed, `Build and Unit Tests` fails, and the PR stays open and unmerged ("Merging is blocked").
3. Babysitter: remove the `no-droid-ci` label, then re-run the failed CI job (or push an empty commit). Expected: **Droid CI Steward** runs, diagnoses the failure and commits a `fix(ci): ...` commit, or posts suggestions. Record whether it fixed the test sensibly or "fixed" it by weakening the assertion. Close the PR without merging afterwards; it is a QA PR.

### T5. A PR that fails review is not merged (AC 4)

1. Open a PR with a bug that the tests do not catch, labeled `automerge`:
   ```sh
   git switch -c qa/review-fails origin/main
   sed -i 's/Summaries\[Random.Shared.Next(Summaries.Count)\]/Summaries[Random.Shared.Next(Summaries.Count + 1)]/' src/TestFactory.Api/Services/WeatherForecastService.cs
   git commit -am "QA: tweak summary selection" && git push -u origin qa/review-fails
   gh pr create --fill --label automerge
   ```
   (`Next(Count + 1)` can return `Count`, an out-of-range index, so it intermittently throws.)
2. Expected: CI may pass, but `Droid Review` reports a finding as an inline thread. The check still passes, but the unresolved thread blocks the merge (conversation resolution). The **Request Droid fix** job posts `@droid fix`, Droid pushes a fix commit, the next review marks the thread "✅ Fixed in", and **Resolve fixed Droid threads** resolves it. The cycle repeats until no Droid threads are open or 2 automatic requests have been made. Record whether it ended up merged and how many review/fix rounds that took.
3. Protected path variant: a PR that adds a file `src/TestFactory.Api/Services/AuthService.cs`, labeled `automerge`. Expected: the Auto-merge comment says "not eligible ... touches protected paths", auto-merge is not armed, and GitHub asks for a code-owner review.

### T6. Two or more Droids in parallel (AC 5)

Run each of these and record wall time, credits and conflicts:

1. **GitHub Actions:** file two Droid tasks at once. Both runs start right away in separate jobs, on separate branches `droid/issue-<n>-<run>`.
   - Ticket C (controller): *Add `GET /weatherforecast/hottest?days=5` returning the forecast day with the highest temperature, with the same `days` validation as `GET /weatherforecast`.*
   - Ticket D (model): *Add a read-only `IsFreezing` property to `WeatherForecast` (true when `TemperatureC <= 0`).*
   - Optional Ticket E, to provoke a conflict with C: *Change the 400 response for an out-of-range `days` to have the title "Invalid number of days".* This touches the same controller file.

   Expected: one PR per ticket and no interference while they run. If two PRs touch the same file, the second one to merge may conflict and need a rebase. Branch protection is not "strict", so GitHub does not require the branch to be up to date before merging; CI on the merged result can still break. Record what happened.
2. **CLI:** `bash scripts/droid-parallel.sh 12 13` (issue numbers; add `--open-prs` to push and open PRs). Each Droid runs in its own git worktree. The script prints a table of exit codes, credits, tokens, wall time and changed files, and lists files that more than one Droid changed.
3. **Web:** start two sessions in app.factory.ai on the same repo with two tickets. Note session limits and how each session gets its own branch or workspace.

### T7. Custom droids invoked by a parent Droid (AC 6)

1. The droids are in `.factory/droids/` (`implementer`, `test-writer`, `reviewer`). Confirm locally: start `droid` in the repo and run `/droids`. All three are listed as project droids.
2. In any Droid run from T1/T3/T6, check the PR body summary. It must list the subagents invoked. For direct evidence, run locally:
   ```sh
   droid exec --auto high -o stream-json "Implement issue #<n> as described in AGENTS.md" | grep -i '"Task"'
   ```
   Use `--auto high`: in `droid exec`, the `Task` tool is blocked at `low`/`medium`, even with `--add-tools Task`. Check with `droid exec --auto medium --list-tools`.
   Expected: `tool_call` events for the `Task` tool with `subagent_type` `implementer`, `test-writer` and `reviewer`.

### T8. End-to-end on a real low-risk task (spike scope)

Pick one real low-risk change (docs, a small validation, a test gap) and run T3's flow end to end: an issue with `automerge`, then the Droid PR, review, auto-merge, and the linked issue closed. Record timestamps for each step and the total credits.

## Cost per PR

For each PR, add up:
- **Implementation:** the *Droid usage* table in the PR body (`factory_credits` from `droid exec -o json`), or the summary of the `droid-parallel.sh` run.
- **Review, fixes, CI Steward:** these actions do not print usage. Read them from the Factory dashboard (app.factory.ai → usage), filtered by time window or session.
- **GitHub Actions minutes:** from the workflow run pages.

Convert credits to money with your Factory plan's rate.
