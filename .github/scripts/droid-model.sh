#!/usr/bin/env bash
# Picks the model for a Droid run and, for a BYOK model, builds the Droid settings file it needs.
# Used by droid-issue.yml (droid exec) and by the droid-action workflows (review, "@droid review" /
# "@droid security", CI Steward).
#
# Model selection (repository variables):
#   DROID_BYOK_MODEL  optional BYOK model "custom:<id>" from .factory/byok.json, billed by the provider.
#                     Used only when BYOK is fully configured: the OPENROUTER_API_KEY secret is set,
#                     byok.json can be read, and it defines that id.
#   DROID_MODEL       default model: a Factory model ID or tier alias (e.g. claude-opus-5-5,
#                     anthropic-latest-balanced), billed in Factory credits. Empty = the tool's own
#                     default (droid exec: Factory default model; droid-action: the review_depth preset).
#   If DROID_BYOK_MODEL is set but BYOK is not configured, the run falls back to DROID_MODEL with a
#   warning instead of failing, so it keeps Factory's default limits and billing.
#   Backward compatible: a custom:<id> value in DROID_MODEL is treated as DROID_BYOK_MODEL, with the
#   tool's own default as the fallback.
#
# Env in:  DEFAULT_MODEL (vars.DROID_MODEL), BYOK_MODEL (vars.DROID_BYOK_MODEL), OPENROUTER_API_KEY,
#          BYOK_FILE  path to byok.json, or
#          BYOK_REF   git ref to read .factory/byok.json from via the API (needs GH_TOKEN), so a PR
#                     cannot point the key at another endpoint by editing byok.json.
#          KEY_MODE   inline (default): write the key into the settings file. Needed for droid-action,
#                     which runs review steps under `env -i`, where ${OPENROUTER_API_KEY} would be empty.
#                     env: keep the ${OPENROUTER_API_KEY} reference (droid exec reads it from the env).
#          RUNNER_TEMP, GITHUB_OUTPUT, GITHUB_STEP_SUMMARY (optional), GITHUB_REPOSITORY.
# Outputs: model=<model or empty>  settings=<settings file or empty>  billing=byok|factory
#          label=<human-readable model, for logs and usage tables>
set -euo pipefail

default="${DEFAULT_MODEL:-}"
byok="${BYOK_MODEL:-}"

if [[ "$default" == custom:* ]]; then
  [ -n "$byok" ] || byok="$default"
  default=""
fi

model="$default"
settings=""
billing="factory"
fallback_reason=""

if [ -n "$byok" ]; then
  src=""
  if [[ "$byok" != custom:* ]]; then
    fallback_reason="DROID_BYOK_MODEL must be a custom:<id> model from .factory/byok.json"
  elif [ -z "${OPENROUTER_API_KEY:-}" ]; then
    fallback_reason="the OPENROUTER_API_KEY secret is not set"
  else
    umask 077
    src="${RUNNER_TEMP:-/tmp}/byok-source.json"
    if [ -n "${BYOK_FILE:-}" ]; then
      cp "$BYOK_FILE" "$src" 2> /dev/null || fallback_reason="$BYOK_FILE was not found"
    elif ! gh api "repos/$GITHUB_REPOSITORY/contents/.factory/byok.json${BYOK_REF:+?ref=$BYOK_REF}" \
        -H "Accept: application/vnd.github.raw" > "$src" 2> /dev/null; then
      fallback_reason=".factory/byok.json was not found${BYOK_REF:+ at $BYOK_REF}"
    fi
    if [ -z "$fallback_reason" ]; then
      # jq is on GitHub runners; locally (KEY_MODE=env) a plain text check is enough.
      if command -v jq > /dev/null; then
        jq -e --arg id "$byok" 'any(.customModels[]?; .id == $id)' "$src" > /dev/null 2>&1 \
          || fallback_reason="$byok is not defined in .factory/byok.json"
      elif [ "${KEY_MODE:-inline}" != "env" ]; then
        fallback_reason="jq is not installed"
      elif ! grep -Eq "\"id\"[[:space:]]*:[[:space:]]*\"$byok\"" "$src"; then
        fallback_reason="$byok is not defined in .factory/byok.json"
      fi
    fi
  fi

  if [ -z "$fallback_reason" ]; then
    settings="${RUNNER_TEMP:-/tmp}/droid-byok-settings.json"
    if [ "${KEY_MODE:-inline}" = "env" ]; then
      # Only customModels, with the ${OPENROUTER_API_KEY} reference left for droid exec to resolve.
      if command -v jq > /dev/null; then jq '{customModels}' "$src" > "$settings"; else cp "$src" "$settings"; fi
    else
      jq --arg key "$OPENROUTER_API_KEY" \
        '.customModels |= map(if .apiKey == "${OPENROUTER_API_KEY}" then .apiKey = $key else . end)
         | {customModels}' "$src" > "$settings"
    fi
    model="$byok"
    billing="byok"
  fi
  [ -z "$src" ] || rm -f "$src"
fi

if [ "$billing" = "byok" ]; then
  label="$model (BYOK, billed by the provider)"
else
  label="${model:-default model} (Factory credits)"
fi

if [ -n "$fallback_reason" ]; then
  msg="BYOK model $byok not used: $fallback_reason. Falling back to ${model:-the default model}, billed in Factory credits."
  echo "::warning::$msg"
  [ -z "${GITHUB_STEP_SUMMARY:-}" ] || echo "> $msg" >> "$GITHUB_STEP_SUMMARY"
fi
echo "Model: $label"

if [ -n "${GITHUB_OUTPUT:-}" ]; then
  {
    echo "model=$model"
    echo "settings=$settings"
    echo "billing=$billing"
    echo "label=$label"
  } >> "$GITHUB_OUTPUT"
fi
