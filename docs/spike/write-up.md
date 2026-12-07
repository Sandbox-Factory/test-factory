# Spike write-up: Factory as our software factory

> Status: **draft**. Rows marked _TBD_ are filled in from the QA runs in [README.md](README.md#qa-test-plan). Statements marked **(docs)** come from Factory's documentation and the `Factory-AI/droid-action` source; confirm or correct them with test evidence.

## Summary

- Recommendation: _TBD: go / no-go / go with conditions_
- One line on why: _TBD_

## 1. Auto-merging PRs

### Which mechanism merges

- **(docs)** Factory does not merge PRs. `droid-action` reviews, comments, fixes and publishes a `Droid Review` check, and "Droid never approves or requests changes". The Factory App's Code Review screen lets a human merge.
- In this sandbox the merge is done by **GitHub native auto-merge**. `auto-merge.yml` arms it (`gh pr merge --auto --squash`, as `github-actions[bot]`) only for PRs that pass our guardrails. GitHub merges once branch protection is satisfied.
- Gating checks on `main`: `Build and Unit Tests` (GitHub Actions), `Droid Review` (Factory), conversation resolution, and code-owner review for protected paths.
- Evidence (PR timeline): _TBD: link to the merged PR, "auto-merge enabled by ...", "merged by ..."_

### Review as a gate

- **(docs)** `Droid Review` is *success* when clean, *neutral* for non-blocking findings **or review errors**, and *failure* only at a configured threshold. GitHub counts *neutral* as passing, so **a review that errors out does not block merge**. Mitigation: _TBD (e.g. a check that the review actually ran, or a manual review for anything the review errored on)_.
- Our gate (since PR #14): findings never fail the check (`fail_on_severity: ""`, security blocking off in `.factory/review.yaml`, read from the base branch). Every finding, P0 to P2 and security included, is an inline thread, and branch protection requires conversation resolution, so **any unresolved Droid thread blocks merge**. `Droid Review` stays a required check only so that auto-merge waits until the review has finished and posted its threads. Before PR #14 the check failed on P0/P1 and high/critical security findings; a person resolving a thread did not turn the failed check green, so a stale finding needed a new commit or a re-review.
- Observed: _TBD: false positives / false negatives on the T5 bug, review time, number of comments_
- False positive (PR #6, review of `0af9493`): the P1 finding "The health endpoint's HTTP contract lacks xUnit coverage" stayed open, although that commit added `HealthEndpointTests.cs` with `WebApplicationFactory` tests that request `/health` and assert 200/503. P1 findings fail the `Droid Review` check, so a stale finding like this blocks auto-merge until a person resolves the thread. Possible cause: the incremental review (`review_incremental: true`) re-checked the existing finding against the old evidence instead of the new test file. Incremental review is now turned off (`review_incremental: false` in `.factory/review.yaml`). _TBD: does the false positive recur, and how much do full re-reviews add to review time and credits?_
- Seen on PR #6: Droid also raised P1 "requires human review" findings for protected paths, because of our own early review guideline. Droid can't fix those, and they kept the check failing. The guideline was changed so CODEOWNERS handles human review instead.

### Babysitting (fixing CI and review comments)

- **(docs)** There is no product called "PR Babysitter" in the current docs. The closest features are **CI Steward** (`ci_steward` mode of `droid-action`: retries flaky jobs, diagnoses failures, optionally commits a fix, with budgets and protected paths) and the **`@droid fix`** command for review findings.
- In this sandbox: CI Steward runs on failed `PR Build and Unit Tests`. For review findings there are two fixers, each switched by a repository variable:
  - The instant "Request Droid fix" job posts `@droid fix` right after a review that leaves Droid threads unresolved (max 2 per PR; `DROID_INSTANT_FIX=false` turns it off).
  - The scheduled fixer (`droid-scheduled-fix.yml`, opt-in with `DROID_SCHEDULED_FIX=true`) checks every 30 minutes. It asks once per `DROID_FIX_INTERVAL_MINUTES` per PR, at most `DROID_FIX_MAX_ATTEMPTS` times. It then hands the PR to a person with a PR comment and a Slack message (`SLACK_WEBHOOK_URL`).
  - The scheduled fixer batches fixes and makes them visible in one channel, at the cost of latency. GitHub cron cannot read variables and can start late, so the interval is approximate. _TBD: compare both on the same kind of PR (rounds, time to green, credits)._
- Observed limits of `@droid fix` (droid-action, Dec 2026):
  - It refuses to publish with the Factory app token ("contents: write access is required"), even though the app has contents write. Workaround: use a personal token (PAT) for fix commands only, set in `droid.yml`.
  - It refuses to edit any file containing text that looks like a credential, such as `password=...`: "Fix source requires credential redaction; refusing a destructive replacement". This is by design; Droid only sees redacted content. So findings about secrets or connection strings always need a human (or a local Droid session) to fix.
  - `@droid fix` only sees and edits the files named in the selected findings (the finding's path plus its `also_at` locations). It cannot create files or touch other files, and it does not run tests ("⚠️ Tests were not run"). A finding whose remedy is "add tests" can therefore never be fixed by it. Example: PR #6, finding `f-health-http-contract-untested` on `Program.cs:27`, where the reply was "proposals may only edit existing selected finding files … left open for a manual test addition".
  - Side effect of the PAT workaround: Droid's replies to fix commands are posted as the PAT owner, not `factory-droid[bot]`.
  - Corollary: a top-level `@droid fix` fails as a whole if any one of its files is blocked (credential check). Replying `@droid fix` inside a single finding's thread limits it to that finding.
  - "Droid could not publish this fix. Fix may modify each selected finding file only once": the proposed fix listed one file twice, or touched a file outside the selected findings. This is the same file restriction again; reply `@droid fix` in a single finding's thread instead.
  - **Comment loop (incident, PR #8):** because of the PAT workaround, Droid's replies are posted as a user, and a reply quoting "Comment @droid fix again…" re-triggered `droid.yml`, which matched any comment *containing* `@droid`. It posted 100+ replies on a merged PR until the workflow was disabled. Fix: `droid.yml` and `droid-issue.yml` now react only to comments that *start* with `@droid`, from owners, members or collaborators, and `droid.yml` also only on open PRs. Lesson: any bot running with a PAT needs an explicit loop guard.
- Review auto-resolve (`review_auto_resolve: true`) does not fully work: on a new commit the review replies "✅ Fixed in <sha>." but the resolve call fails with "Resource not accessible by integration", because its app token is narrowed to contents: read. The threads stay open, which blocks merging under "require conversation resolution". Workaround: a `Resolve fixed Droid threads` job in `droid-review.yml` resolves those threads with `DROID_PR_TOKEN`, so they show as resolved by the PAT's owner.
- Lead to check: the Droid CLI (1.27.0) has `SetPrAutofix` / `SetWorkstreamPrAutofix` ("Set PR Auto-fix") and automation tools (`CreateAutomation`, `RunAutomation`). These look like Factory's own hosted PR babysitting, outside GitHub Actions. Try them from the CLI or the Factory app and compare with CI Steward. _TBD_
- Observed: _TBD: did it get the PR green? how many rounds? any bad fixes (weakened tests)?_

### Guardrails

| Rule | Where enforced |
|---|---|
| Opt-in `automerge` label, no `do-not-merge` | `auto-merge.yml` |
| Same-repo branch, not draft | `auto-merge.yml` |
| ≤ 30 files, ≤ 1200 lines (repo variables `AUTOMERGE_MAX_FILES` / `AUTOMERGE_MAX_LINES`) | `auto-merge.yml` |
| Protected paths never auto-merge: `.github/`, `.factory/`, build/deps, `appsettings*`, auth, migrations, infra, PHI | `auto-merge.yml` + CODEOWNERS (human approval) + CI Steward `protected_paths` |
| Required checks: build/tests, Droid Review; conversations resolved | Branch protection |
| Policy can't be changed by the PR it applies to | eligibility script and paths checked out from the base commit; base-branch `review.yaml`/`droid-ci.yml`; edits to `.github/` need a code owner |
| Kill switch | repo variable `AUTOMERGE_ENABLED=false` |
| Rollback | `gh pr revert <n>` → normal PR flow |

Proposed for production: _TBD (e.g. team CODEOWNERS, merge queue for parallel PRs, require "strict" up-to-date branches, max auto-merges per day, PHI path list from the real codebase)_

## 2. Multiple agents and subagents

### Parallel Droids

| Mode | How | Ran in parallel? | Conflicts | Limits observed |
|---|---|---|---|---|
| GitHub Actions | one `droid-issue.yml` job per issue | _TBD_ | _TBD_ | _TBD_ |
| CLI | `scripts/droid-parallel.sh` (git worktree per run) | _TBD_ | _TBD_ | _TBD_ |
| Web (app.factory.ai) | separate sessions | _TBD_ | _TBD_ | _TBD_ |

- **(docs)** `droid exec` supports parallel runs (shell `&`, `xargs -P`, Actions matrix) and `--worktree` isolation.
- Agents don't edit each other's files at run time: each run has its own branch or worktree. Conflicts show up at **merge time**, when two PRs touch the same file. Mitigation: _TBD (merge queue / strict branch protection / ticket slicing)_.

### Custom droids (subagents)

- Defined in `.factory/droids/`: `implementer` (src only), `test-writer` (tests only), `reviewer` (read-only). The parent is told in `AGENTS.md` to delegate with the `Task` tool.
- **(docs)** Subagents can't spawn subagents, run non-interactively, and with `tools: read-only` never run above low autonomy.
- **Subagents need `--auto high` in `droid exec`.** The first CI run at `--auto medium` invoked none; the Droid reported "The Task tool … was not available in this run" and did everything itself (59 turns, 349 s, 464,636 credits). `droid exec --list-tools` (CLI 1.27.0) shows `Task` blocked at low and medium and allowed only at high, and `--add-tools Task` does not change that. `droid-issue.yml` now uses `--auto high`. The extra risk is contained because that job has no git or GitHub credentials. For local runs, `--auto high` also allows force pushes with your own credentials.
- Observed: _TBD: with `--auto high`, were all three invoked? did the parent follow the order? quality vs. a single Droid? extra cost?_

## 3. Cost per PR

| PR | Ticket | Implementation credits | Review + fix credits | CI Steward credits | Total credits | ≈ USD | Actions minutes | Wall time ticket → merge |
|---|---|---|---|---|---|---|---|---|
| _TBD_ | | | | | | | | |

Notes: implementation credits come from the PR body (*Droid usage*). The review, fix and steward actions don't print usage, so read them from the Factory dashboard.

### Bring your own key (BYOK)

Droid can run on your own provider account: `customModels` in a settings file passed with `droid exec --settings`, the key from an environment variable, and the model chosen with `-m custom:<id>`. Here this is `.factory/byok.json` plus the `DROID_MODEL` variable and `OPENROUTER_API_KEY` secret in `droid-issue.yml`.

Measured on Dec 7, 2026 (local `droid exec`, one-line prompt "Reply with the single word: pong"):

| | Factory default model | Claude Haiku 5.5 via OpenRouter (BYOK) |
|---|---|---|
| `factory_credits` | 45,308 | **0** |
| Input tokens | 4 (+15,331 written to cache) | 15,287 (no caching) |
| Output tokens | 4 | 67 (+63 thinking) |
| Provider cost | in credits | about $0.0016 at OpenRouter list price |

- BYOK runs use no Factory credits; the provider bills the tokens. The docs don't say whether Factory charges a seat or platform fee for BYOK, and a Factory key is still needed: the run still checks in with Factory and reports token counts to its billing API.
- Every run starts with about 15k tokens of Droid's own instructions. Through the OpenAI-compatible provider type (`generic-chat-completion-api`), nothing was cached. On a multi-turn ticket that context is resent every turn, so compare a real ticket on both models before drawing cost conclusions. _TBD_
- A missing key fails fast in `droid exec`: "Custom model credentials reference an environment variable that is not set", with 0 credits used and no silent fallback to a Factory model. The workflows therefore check BYOK before running (`.github/scripts/droid-model.sh`). If `DROID_BYOK_MODEL` is set but the key or the `byok.json` entry is missing, they fall back to the default model `DROID_MODEL` (Factory credits) with a warning instead of failing.
- BYOK in `droid-action` (review, `@droid review/security`, CI Steward) is not documented, but the source supports it: the `settings` input is merged into Droid's settings, `review_model` / `steward_model` accept `custom:` IDs (its model-policy check knows them), and the org allows custom models. Two catches. First, review steps run Droid under `env -i`, so for the action the key must be written into the settings file instead of referenced as `${VAR}`; `droid-model.sh` does this under `RUNNER_TEMP`. Second, command mode (`@droid fix`, `resolve`, thread questions) forces `settings` to `{}` and has no model input, so those always use Factory's default model. _TBD: confirm with a real review run that `factory_credits` is 0 and the review quality is acceptable._
- Factory says only the official Anthropic and OpenAI APIs are fully tested. Models through OpenRouter and other providers may behave differently.

## 4. Evidence

| AC | Test | Link(s) | Result |
|---|---|---|---|
| Droid opens a PR from a ticket | T1 | _TBD_ | _TBD_ |
| Automatic review with inline comments | T2 | _TBD_ | _TBD_ |
| PR merged with no merge click; mechanism + gating checks | T3 | _TBD_ | _TBD_ |
| Failing CI / review → not merged | T4, T5 | _TBD_ | _TBD_ |
| 2+ Droids in parallel without interference | T6 | _TBD_ | _TBD_ |
| 2+ custom droids invoked by a parent | T7 | _TBD_ | _TBD_ |
| End-to-end on a real low-risk task | T8 | _TBD_ | _TBD_ |

## 5. Risks

- **A review error passes the gate:** a neutral `Droid Review` (including review errors) counts as passing (see §1).
- **Prompt injection via tickets:** issue text goes straight into the Droid prompt, and Droid runs with `FACTORY_API_KEY` in its environment and executes repo code (`dotnet test`). Only org members and collaborators can trigger it; keep it that way.
- **PAT scope:** `DROID_PR_TOKEN` acts as a person. PRs it opens are authored by that person, who then can't approve them as code owner. Prefer a GitHub App or a bot account.
- **Fixes that game CI:** CI Steward or `@droid fix` could weaken tests to go green. CI Steward is told not to, and `test-writer` is scoped to tests only, but check its diffs in T4.
- **Workflow changes skip review:** `droid-action` refuses to run when the PR changes the workflow that calls it ("Workflow file differs from the version on the default branch"). Such a PR gets no Droid review. Its job still ends green but logs `The template is not valid ... action.yml (Line: 959, Col: 23): Error reading JToken`, an upstream bug in the skip path, seen in `v14` and `main`. Once `Droid Review` is required, these PRs need an admin to merge them. They touch `.github/` and need a human anyway.
- **`pull_request_target` is blocked by default** in public repos (GitHub, enforced since Dec 2, 2026). `auto-merge.yml` failed to start on every run until it moved to `pull_request`. Any Factory template that relies on `pull_request_target` would need an Actions policy that allows the event.
- **Action pinning:** workflows use `Factory-AI/droid-action@main`. Pin to a release tag or SHA before production use.
- **Ruleset interaction:** the `base` ruleset's `require_extra_approval_for_unattributed_changes` may require approval for bot-pushed commits. _TBD: observed?_
- _TBD: others found during testing_

## 6. Recommendation and next steps

- Go / no-go: _TBD_
- Next steps: _TBD (e.g. pilot on one real repo with docs/test-only PRs eligible; GitHub App instead of PAT; merge queue; cost budget per month; review the false-negative rate after N PRs)_
