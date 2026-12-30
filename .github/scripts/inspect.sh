#!/usr/bin/env bash
# Fails when ReSharper InspectCode reports a finding in Roxy.slnx, which must be built in Debug.
# The caches in artifacts/resharper make the next inspection several times faster. inspection-cache.yml saves them.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."
report=artifacts/inspection/inspectcode.sarif
mkdir -p "$(dirname "$report")"

dotnet jb inspectcode Roxy.slnx --no-build --properties:Configuration=Debug --format=Sarif --output="$report" \
  --caches-home=artifacts/resharper
jq -r '.runs[].results[] | "::error file=\(.locations[0].physicalLocation.artifactLocation.uri),line=\(.locations[0].physicalLocation.region.startLine // 1)::[\(.ruleId)] \(.message.text)"' "$report"
issue_count=$(jq '[.runs[].results[]] | length' "$report")
if [ "$issue_count" -ne 0 ]; then
  echo "InspectCode reported ${issue_count} finding(s)." >&2
  exit 1
fi
