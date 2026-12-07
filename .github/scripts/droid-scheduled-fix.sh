#!/usr/bin/env bash
# Scheduled PR fixer: for every open same-repo PR that still has unresolved Droid review threads,
# posts "@droid fix" (handled by droid.yml) at most once per interval and at most MAX_ATTEMPTS times
# per PR, then reports what it did to Slack. Called by .github/workflows/droid-scheduled-fix.yml.
#
# Env:
#   GH_TOKEN             token that can read PRs, comments and check runs (GITHUB_TOKEN)
#   PAT                  DROID_PR_TOKEN: posts the comments, so they trigger droid.yml
#   INTERVAL_MINUTES     minimum time between two scheduled requests on the same PR (default 120)
#   MAX_ATTEMPTS         scheduled requests per PR before it is handed to a human (default 3)
#   ONLY_PR              optional PR number to limit the run to
#   FORCE                "true" ignores the interval (manual runs)
#   SLACK_WEBHOOK_URL    optional Slack incoming webhook; the channel is the one the webhook posts to
#   GITHUB_REPOSITORY, GITHUB_SERVER_URL, GITHUB_RUN_ID, GITHUB_STEP_SUMMARY
#
# PRs are skipped when they are drafts, come from forks, have a skip label, have no unresolved
# Droid threads, or are being reviewed right now (the "Droid Review" check is not completed).
set -euo pipefail

interval="${INTERVAL_MINUTES:-}"; interval="${interval:-120}"
max="${MAX_ATTEMPTS:-}"; max="${max:-3}"
[[ "$interval" =~ ^[0-9]+$ ]] || { echo "::error::DROID_FIX_INTERVAL_MINUTES must be a whole number of minutes"; exit 1; }
[[ "$max" =~ ^[0-9]+$ ]] || { echo "::error::DROID_FIX_MAX_ATTEMPTS must be a whole number"; exit 1; }

if [ -z "${PAT:-}" ]; then
  echo "::warning::DROID_PR_TOKEN is not set: comments posted with GITHUB_TOKEN do not trigger droid.yml, so nothing can be fixed."
  exit 0
fi

droid_login="factory-droid"
skip_labels=",do-not-merge,no-droid-fix,"
marker="<!-- droid-scheduled-fix -->"
gave_up_marker="<!-- droid-scheduled-fix-gave-up -->"
owner="${GITHUB_REPOSITORY%/*}"
repo="${GITHUB_REPOSITORY#*/}"
run_url="${GITHUB_SERVER_URL:-https://github.com}/$GITHUB_REPOSITORY/actions/runs/${GITHUB_RUN_ID:-}"
now=$(date -u +%s)

report=()   # Slack lines: "<url|#n title>: what happened"
summary=()  # job summary lines, including skips

slack_escape() { sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g'; }

unresolved_threads() {
  gh api graphql --paginate -F owner="$owner" -F repo="$repo" -F pr="$1" -f query='
    query($owner: String!, $repo: String!, $pr: Int!, $endCursor: String) {
      repository(owner: $owner, name: $repo) {
        pullRequest(number: $pr) {
          reviewThreads(first: 100, after: $endCursor) {
            pageInfo { hasNextPage endCursor }
            nodes { isResolved opener: comments(first: 1) { nodes { author { login } } } }
          }
        }
      }
    }' \
    --jq "[.data.repository.pullRequest.reviewThreads.nodes[]
      | select((.isResolved | not) and .opener.nodes[0].author.login == \"$droid_login\")] | length" \
    | awk '{s+=$1} END {print s+0}'
}

prs=$(gh pr list --repo "$GITHUB_REPOSITORY" --state open --limit 200 \
  --json number,title,url,isDraft,isCrossRepository,headRefOid,labels \
  --jq '.[] | [.number, .isDraft, .isCrossRepository, .headRefOid, ([.labels[].name] | join(",")), .url, .title] | @tsv')

# fd 3, so gh calls in the loop cannot read the PR list from stdin.
while IFS=$'\t' read -r -u 3 n draft fork sha labels url title; do
  [ -n "$n" ] || continue
  if [ -n "${ONLY_PR:-}" ] && [ "$n" != "$ONLY_PR" ]; then continue; fi
  link="<$url|#$n $(printf '%s' "$title" | slack_escape)>"

  if [ "$draft" = "true" ] || [ "$fork" = "true" ]; then summary+=("#$n: skipped (draft or fork)"); continue; fi
  skip=""
  IFS=',' read -ra pr_labels <<< "$labels"
  for l in "${pr_labels[@]}"; do
    case "$skip_labels" in *",$l,"*) skip="$l" ;; esac
  done
  if [ -n "$skip" ]; then summary+=("#$n: skipped (label $skip)"); continue; fi

  open=$(unresolved_threads "$n")
  if [ "$open" -eq 0 ]; then summary+=("#$n: no unresolved Droid threads"); continue; fi

  review_status=$(gh api "repos/$GITHUB_REPOSITORY/commits/$sha/check-runs?check_name=Droid%20Review" \
    --jq '[.check_runs[]] | sort_by(.started_at) | last | .status // "none"')
  if [ "$review_status" != "completed" ] && [ "$review_status" != "none" ]; then
    summary+=("#$n: skipped, Droid Review is $review_status on ${sha:0:7}"); continue
  fi

  comments=$(gh api --paginate "repos/$GITHUB_REPOSITORY/issues/$n/comments" \
    --jq ".[] | select(.body | contains(\"$marker\") or contains(\"$gave_up_marker\"))
      | [(if (.body | contains(\"$gave_up_marker\")) then \"gave_up\" else \"request\" end), .created_at] | @tsv")
  attempts=$(printf '%s\n' "$comments" | grep -c '^request' || true)
  gave_up=$(printf '%s\n' "$comments" | grep -c '^gave_up' || true)
  last=$(printf '%s\n' "$comments" | awk -F'\t' '$1 == "request" {t = $2} END {print t}')

  if [ "$attempts" -ge "$max" ]; then
    if [ "$gave_up" -eq 0 ]; then
      GH_TOKEN="$PAT" gh pr comment "$n" --repo "$GITHUB_REPOSITORY" --body "Scheduled Droid fixer: $open Droid review threads are still unresolved after $attempts automatic fix requests, so it stops here. A person needs to fix or resolve them. $gave_up_marker" > /dev/null
      report+=(":warning: $link: still $open unresolved Droid threads after $attempts scheduled fixes. Needs a human.")
    fi
    summary+=("#$n: $open unresolved, attempts exhausted ($attempts/$max)"); continue
  fi

  if [ -n "$last" ] && [ "${FORCE:-false}" != "true" ]; then
    age=$(( (now - $(date -u -d "$last" +%s)) / 60 ))
    if [ "$age" -lt "$interval" ]; then
      summary+=("#$n: $open unresolved, last scheduled request ${age} min ago (interval $interval min)"); continue
    fi
  fi

  attempt=$((attempts + 1))
  GH_TOKEN="$PAT" gh pr comment "$n" --repo "$GITHUB_REPOSITORY" --body "@droid fix

Scheduled request $attempt/$max: $open Droid review threads are unresolved on ${sha:0:7}. $marker" > /dev/null
  report+=(":wrench: $link: requested \`@droid fix\` ($attempt/$max) for $open unresolved Droid threads.")
  summary+=("#$n: requested fix $attempt/$max ($open unresolved threads)")
done 3<<< "$prs"

{
  echo "### Scheduled Droid fixer"
  echo "Interval: $interval min, max attempts per PR: $max${ONLY_PR:+, only PR #$ONLY_PR}$([ "${FORCE:-}" = true ] && echo ", interval ignored")"
  echo
  if [ ${#summary[@]} -eq 0 ]; then echo "No open PRs."; else printf -- '- %s\n' "${summary[@]}"; fi
} | tee -a "${GITHUB_STEP_SUMMARY:-/dev/null}"

if [ ${#report[@]} -gt 0 ]; then
  if [ -z "${SLACK_WEBHOOK_URL:-}" ]; then
    echo "::notice::SLACK_WEBHOOK_URL is not set; not posting to Slack."
  else
    text=$(printf '%s\n' "*Scheduled Droid fixer* (<$run_url|run>)" "${report[@]}")
    payload=$(jq -n --arg text "$text" '{text: $text}')
    if ! curl -fsS -X POST -H 'Content-type: application/json' --data "$payload" "$SLACK_WEBHOOK_URL" > /dev/null; then
      echo "::warning::Posting to Slack failed."
    fi
  fi
fi
