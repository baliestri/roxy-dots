#!/usr/bin/env bash
# Fails when ReSharper InspectCode reports a finding in the projects that only Roxy.Stride.slnx has.
# The solution must be built in Debug.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."
report=artifacts/inspection/stride.sarif
mkdir -p "$(dirname "$report")"

# Roxy.slnx inspects the runtime and the generator, with the projects that use them.
dotnet jb inspectcode Roxy.Stride.slnx --no-build --properties:Configuration=Debug --format=Sarif --output="$report" \
  --include="source/Roxy.Entities.Stride/**;tests/Roxy.Entities.Stride.Tests/**;tests/Roxy.Entities.Stride.Smoke/**"
jq -r '.runs[].results[] | "\(.locations[0].physicalLocation.artifactLocation.uri):\(.locations[0].physicalLocation.region.startLine // 1) [\(.ruleId)] \(.message.text)"' "$report"
[ "$(jq '[.runs[].results[]] | length' "$report")" -eq 0 ]
