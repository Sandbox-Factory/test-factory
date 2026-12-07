#!/usr/bin/env bash
# Decides whether a pull request may be auto-merged (GitHub native auto-merge).
#
# Usage: check-eligibility.sh <pr-number>
# Needs: gh (authenticated via GH_TOKEN), GITHUB_REPOSITORY=owner/repo.
# Prints the reasons; writes eligible=true|false and auto_merge_enabled=true|false
# to $GITHUB_OUTPUT when set. Exit code is 0 either way.
#
# Eligible only if ALL hold:
#   - PR is from a branch in this repository (not a fork) and is not a draft
#   - it has the opt-in label "automerge" and not the label "do-not-merge"
#   - at most AUTOMERGE_MAX_FILES files and AUTOMERGE_MAX_LINES changed lines
#     (defaults 30 / 1200; auto-merge.yml takes them from the repository variables of the same name)
#   - no changed path matches .github/automerge/protected-paths.txt
# Being eligible only arms auto-merge: GitHub still waits for the required checks
# (build/tests, Droid Review) and resolved conversations before merging.
set -euo pipefail

pr="${1:?usage: check-eligibility.sh <pr-number>}"
repo="${GITHUB_REPOSITORY:?set GITHUB_REPOSITORY=owner/repo}"
max_files="${AUTOMERGE_MAX_FILES:-30}"
max_lines="${AUTOMERGE_MAX_LINES:-1200}"
opt_in_label="${AUTOMERGE_LABEL:-automerge}"
block_label="${AUTOMERGE_BLOCK_LABEL:-do-not-merge}"
policy="$(cd "$(dirname "$0")" && pwd)/protected-paths.txt"

info=$(gh pr view "$pr" --repo "$repo" \
  --json isDraft,isCrossRepository,state,additions,deletions,changedFiles,labels,autoMergeRequest \
  --jq '[.isDraft, .isCrossRepository, .state, .additions + .deletions, .changedFiles,
         ([.labels[].name] | join(",")), (.autoMergeRequest != null)] | @tsv')
IFS=$'\t' read -r is_draft is_fork state lines files labels auto_merge_enabled <<<"$info"

reasons=()
[ "$state" = "OPEN" ] || reasons+=("PR is $state")
[ "$is_fork" = "false" ] || reasons+=("PR comes from a fork")
[ "$is_draft" = "false" ] || reasons+=("PR is a draft")
case ",$labels," in *",$opt_in_label,"*) ;; *) reasons+=("missing opt-in label '$opt_in_label'") ;; esac
case ",$labels," in *",$block_label,"*) reasons+=("has label '$block_label'") ;; esac
[ "$files" -le "$max_files" ] || reasons+=("$files files changed (limit $max_files)")
[ "$lines" -le "$max_lines" ] || reasons+=("$lines lines changed (limit $max_lines)")

# Current and previous (renamed-from) paths, so moving a protected file out is caught too.
paths=$(gh api --paginate "repos/$repo/pulls/$pr/files" --jq '.[] | .filename, (.previous_filename // empty)')
patterns=$(grep -v -E '^[[:space:]]*(#|$)' "$policy")
protected=$(printf '%s\n' "$paths" | grep -E -f <(printf '%s\n' "$patterns") | sort -u || true)
if [ -n "$protected" ]; then
  reasons+=("touches protected paths (needs a human): $(printf '%s' "$protected" | paste -sd ',' - | sed 's/,/, /g')")
fi

if [ ${#reasons[@]} -eq 0 ]; then
  eligible=true
  echo "PR #$pr is eligible for auto-merge ($files files, $lines lines)."
else
  eligible=false
  echo "PR #$pr is NOT eligible for auto-merge:"
  printf -- '- %s\n' "${reasons[@]}"
fi

if [ -n "${GITHUB_OUTPUT:-}" ]; then
  {
    echo "eligible=$eligible"
    echo "auto_merge_enabled=$auto_merge_enabled"
    echo "has_opt_in_label=$(case ",$labels," in *",$opt_in_label,"*) echo true ;; *) echo false ;; esac)"
    echo "reasons<<EOF"
    if [ ${#reasons[@]} -gt 0 ]; then printf -- '- %s\n' "${reasons[@]}"; fi
    echo "EOF"
  } >> "$GITHUB_OUTPUT"
fi
