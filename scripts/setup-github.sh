#!/usr/bin/env bash
# One-time GitHub setup for the Factory spike sandbox. Idempotent; re-run after changing it.
#
#   scripts/setup-github.sh [owner/repo]     (default: the repo of the current checkout)
#
# What it changes:
#   - repo: allow auto-merge, squash merges, delete head branches after merge
#   - labels: automerge, do-not-merge, droid, no-droid-ci
#   - branch protection on main (REPLACES the current classic protection):
#       required checks  "Build and Unit Tests" (CI) and "Droid Review" (Factory)
#       0 required approvals, but code-owner review required (CODEOWNERS = paths that need a human)
#       conversation resolution required (unresolved Droid threads block merge)
#       stale approvals dismissed on push; admins NOT enforced (an admin can still merge in an emergency)
#
# Not done here (do by hand, see docs/spike/README.md): installing the Factory Droid GitHub App,
# the FACTORY_API_KEY and DROID_PR_TOKEN secrets, and the AUTOMERGE_ENABLED kill-switch variable.
set -euo pipefail

repo="${1:-$(gh repo view --json nameWithOwner --jq .nameWithOwner)}"
echo "Configuring $repo"

gh api -X PATCH "repos/$repo" \
  -F allow_auto_merge=true -F allow_squash_merge=true -F delete_branch_on_merge=true > /dev/null
echo "- repo settings: auto-merge on, squash on, delete branch on merge"

label() { gh label create "$1" --repo "$repo" --color "$2" --description "$3" --force > /dev/null; echo "- label: $1"; }
label automerge     0e8a16 "Opt in: GitHub merges this PR automatically once guardrails and checks pass"
label do-not-merge  b60205 "Blocks auto-merge"
label droid         5319e7 "Work item for a Factory Droid"
label no-droid-ci   cfd3d7 "CI Steward skips this PR"

gh api -X PUT "repos/$repo/branches/main/protection" --input - > /dev/null <<'JSON'
{
  "required_status_checks": {
    "strict": false,
    "checks": [
      { "context": "Build and Unit Tests" },
      { "context": "Droid Review" }
    ]
  },
  "enforce_admins": false,
  "required_pull_request_reviews": {
    "required_approving_review_count": 0,
    "require_code_owner_reviews": true,
    "dismiss_stale_reviews": true,
    "require_last_push_approval": false
  },
  "restrictions": null,
  "required_conversation_resolution": true,
  "required_linear_history": false,
  "allow_force_pushes": false,
  "allow_deletions": false
}
JSON
echo "- branch protection on main: checks [Build and Unit Tests, Droid Review], code-owner review, conversation resolution"

echo
echo "Current protection:"
gh api "repos/$repo/branches/main/protection" --jq '{
  required_checks: [.required_status_checks.checks[].context],
  approvals: .required_pull_request_reviews.required_approving_review_count,
  code_owner_reviews: .required_pull_request_reviews.require_code_owner_reviews,
  conversation_resolution: .required_conversation_resolution.enabled,
  enforce_admins: .enforce_admins.enabled }'

echo
echo "Rulesets on this repo also apply (the stricter rule wins):"
gh api "repos/$repo/rulesets" --jq '.[] | "- \(.name) (\(.enforcement))"'
