#!/usr/bin/env bash
# Fails when a package of a restored solution has a known vulnerability.
# Usage: audit-packages.sh <solution>
set -euo pipefail

report=$(dotnet list "$1" package --vulnerable --include-transitive --format json)
vuln_count=$(jq '[.projects[]?.frameworks[]? | (.topLevelPackages[]?, .transitivePackages[]?) | select(.vulnerabilities != null and (.vulnerabilities | length > 0))] | length' <<<"$report")
if [ "$vuln_count" -ne 0 ]; then
  printf '%s\n' "$report" >&2
  echo "::error::Found ${vuln_count} vulnerable package reference(s)."
  exit 1
fi
