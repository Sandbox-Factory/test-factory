#!/usr/bin/env bash
# Runs one Droid per GitHub issue IN PARALLEL from the local CLI, each in its own git worktree
# and branch, then reports exit status, Factory credits, tokens, duration, changed files and any
# file touched by more than one run (= the runs stepped on each other).
#
# Usage:
#   scripts/droid-parallel.sh [--open-prs] [--auto low|medium|high] [--model <id>] <issue> <issue> [...]
#
#   --auto       default medium. Use high for the subagents (implementer, test-writer, reviewer):
#                droid exec only allows the Task tool at high. High also allows force pushes and
#                other risky commands with YOUR local credentials, so watch those runs.
#   --model      Factory model ID, or a BYOK model from .factory/byok.json such as
#                custom:openrouter-sonnet (needs OPENROUTER_API_KEY in the environment).
#                Without --model, the repository variables decide, as in CI: DROID_BYOK_MODEL when
#                BYOK is configured, else DROID_MODEL, else Factory's default model. A BYOK model
#                without OPENROUTER_API_KEY falls back to DROID_MODEL (Factory credits) with a warning.
#   --open-prs   commit, push and open a PR per run that changed files (adds the "automerge"
#                label to the PR when the issue has it).
#
# Needs: bash 4+, droid (logged in, or FACTORY_API_KEY set), gh (authenticated), git, node.
# Output: .droid-runs/<timestamp>/ (prompts, JSON results, summary.md). Worktrees are created
# next to the repo in ../<repo>-worktrees/ and kept for inspection; remove them with
#   git worktree remove <path>   (or: git worktree prune after deleting the folder)
set -euo pipefail

open_prs=false
auto=medium
model=""
issues=()
while [ $# -gt 0 ]; do
  case "$1" in
    --open-prs) open_prs=true ;;
    --auto) auto="$2"; shift ;;
    --model) model="$2"; shift ;;
    -h|--help) sed -n '2,20p' "$0"; exit 0 ;;
    *) issues+=("$1") ;;
  esac
  shift
done
[ ${#issues[@]} -ge 1 ] || { echo "usage: $0 [--open-prs] [--auto level] [--model id] <issue> [<issue> ...]" >&2; exit 2; }

root=$(git rev-parse --show-toplevel)
repo_name=$(basename "$root")
stamp=$(date +%Y%m%d-%H%M%S)
out="$root/.droid-runs/$stamp"
wt_root="$(dirname "$root")/$repo_name-worktrees"
mkdir -p "$out" "$wt_root"

# Same model selection and BYOK fallback as CI (.github/scripts/droid-model.sh).
default_model=$(gh variable get DROID_MODEL 2> /dev/null || true)
byok_model=""
case "$model" in
  "") byok_model=$(gh variable get DROID_BYOK_MODEL 2> /dev/null || true) ;;
  custom:*) byok_model="$model" ;;
  *) default_model="$model" ;;
esac
GITHUB_OUTPUT="$out/model.out" RUNNER_TEMP="$out" DEFAULT_MODEL="$default_model" BYOK_MODEL="$byok_model" \
  BYOK_FILE="$root/.factory/byok.json" KEY_MODE=env bash "$root/.github/scripts/droid-model.sh"
model=$(sed -n 's/^model=//p' "$out/model.out")
settings=$(sed -n 's/^settings=//p' "$out/model.out")
model_label=$(sed -n 's/^label=//p' "$out/model.out")
model_args=()
if [ -n "$model" ]; then model_args+=(-m "$model"); fi
if [ -n "$settings" ]; then model_args+=(--settings "$settings"); fi

git -C "$root" fetch --quiet origin main

declare -A pids wts branches starts
for n in "${issues[@]}"; do
  branch="droid/local-issue-$n-$stamp"
  wt="$wt_root/issue-$n-$stamp"
  git -C "$root" worktree add --quiet -b "$branch" "$wt" origin/main

  gh issue view "$n" --json number,title,body \
    --jq '"You are implementing GitHub issue #\(.number): \(.title)\n\nWork as the orchestrator described in AGENTS.md (delegate to the implementer, test-writer and reviewer droids with the Task tool).\nDo not commit, push or switch branches. Run dotnet build and dotnet test before finishing.\nEnd with a short summary that lists which subagents you invoked.\n\n## Issue description\n\(.body)"' \
    > "$out/issue-$n.prompt.md"

  echo "Starting Droid for issue #$n in $wt"
  starts[$n]=$(date +%s)
  ( droid exec --auto "$auto" --cwd "$wt" "${model_args[@]}" -f "$out/issue-$n.prompt.md" -o json \
      > "$out/issue-$n.json" 2> "$out/issue-$n.stderr.log"
    echo $? > "$out/issue-$n.exit" ) &
  pids[$n]=$!
  wts[$n]=$wt
  branches[$n]=$branch
done

echo "Waiting for ${#issues[@]} Droids..."
for n in "${issues[@]}"; do wait "${pids[$n]}" || true; done

summary="$out/summary.md"
{
  echo "# Parallel Droid run $stamp"
  echo
  echo "Model: $model_label"
  echo
  echo "| Issue | Exit | Error | Factory credits | Input tokens | Output tokens | Turns | Wall time | Files changed | PR |"
  echo "|---|---|---|---|---|---|---|---|---|---|"
} > "$summary"

: > "$out/all-files.txt"
for n in "${issues[@]}"; do
  wt=${wts[$n]}
  git -C "$wt" add -A
  # Ignore anything Droid committed itself: compare against the starting point.
  files=$(git -C "$wt" diff --cached --name-only origin/main)
  printf '%s\n' "$files" | sed "/^$/d; s/^/$n\t/" >> "$out/all-files.txt"
  nfiles=$(printf '%s\n' "$files" | sed '/^$/d' | wc -l | tr -d ' ')

  stats=$(node -e '
    const fs = require("fs");
    let r = {};
    try { r = JSON.parse(fs.readFileSync(process.argv[1], "utf8")); } catch {}
    const u = r.usage || {};
    const v = (x) => (x === undefined || x === null ? "n/a" : x);
    console.log([v(r.is_error), v(u.factory_credits), v(u.input_tokens), v(u.output_tokens), v(r.num_turns)].join("|"));
  ' "$out/issue-$n.json")
  wall=$(( $(stat -c %Y "$out/issue-$n.exit" 2>/dev/null || date +%s) - ${starts[$n]} ))

  pr="-"
  if $open_prs && [ "$nfiles" -gt 0 ] && [ "$(cat "$out/issue-$n.exit")" = "0" ]; then
    title=$(gh issue view "$n" --json title --jq .title)
    git -C "$wt" commit --quiet -m "$title" -m "Implemented by Droid (local parallel run $stamp) for #$n."
    git -C "$wt" push --quiet -u origin "${branches[$n]}"
    label_args=()
    if gh issue view "$n" --json labels --jq '.labels[].name' | grep -qx automerge; then label_args=(--label automerge); fi
    pr=$(gh pr create --head "${branches[$n]}" --base main --title "$title" \
      --body "Closes #$n

Opened by \`scripts/droid-parallel.sh\` (run $stamp, $nfiles files).

$(node -e 'try{const r=JSON.parse(require("fs").readFileSync(process.argv[1],"utf8"));console.log((r.result||"").slice(0,4000))}catch{}' "$out/issue-$n.json")" \
      "${label_args[@]}")
  fi

  echo "| #$n | $(cat "$out/issue-$n.exit") | ${stats//|/ | } | ${wall}s | $nfiles | $pr |" >> "$summary"
done

overlaps=$(cut -f2 "$out/all-files.txt" | sort | uniq -d)
{
  echo
  if [ -n "$overlaps" ]; then
    echo "## Files changed by more than one Droid (likely merge conflicts)"
    for f in $overlaps; do
      echo "- \`$f\`: issues $(awk -F'\t' -v f="$f" '$2 == f {printf "#%s ", $1}' "$out/all-files.txt")"
    done
  else
    echo "No file was changed by more than one Droid."
  fi
  echo
  echo "Worktrees: $wt_root"
  echo "Raw output: $out"
} >> "$summary"

cat "$summary"
