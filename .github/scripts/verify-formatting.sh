#!/usr/bin/env bash
# Fails when ReSharper CleanupCode would change a file.
#
# Usage: verify-formatting.sh [base] [solution]
#   base      Commit to compare HEAD with; only the C# files that differ from it are checked.
#             Without it, the whole solution is checked.
#   solution  Roxy.slnx, the default, or Roxy.Stride.slnx.
set -euo pipefail

base="${1:-}"
solution="${2:-Roxy.slnx}"
options=(--profile="Built-in: Full Cleanup")

case "$solution" in
  Roxy.slnx) files=('*.cs' ':(exclude)tests/Roxy.Entities.Godot.Smoke/' ':(exclude)*/Roxy.Entities.Stride*') ;;
  Roxy.Stride.slnx) files=('*/Roxy.Entities.Stride*.cs') ;;
  *)
    echo "Unknown solution '${solution}'." >&2
    exit 1
    ;;
esac

if [[ -n "$base" ]]; then
  # CleanupCode fails when it finds nothing to clean, so files outside the solution are left out.
  # Assigned on its own so that an unknown base stops the script instead of looking like an empty list.
  changed=$(git -c core.quotePath=false diff --name-only --diff-filter=d "$base" HEAD -- "${files[@]}")
  if [[ -z "$changed" ]]; then
    echo "No changed C# files to check."
    exit 0
  fi

  printf 'Checking changed C# files:\n%s\n' "$changed"
  options+=(--include="${changed//$'\n'/;}")
fi

dotnet jb cleanupcode "${options[@]}" "$solution"
git diff --exit-code
