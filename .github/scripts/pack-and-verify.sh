#!/usr/bin/env bash
# Packs every published project into artifacts/packages and checks what each package contains.
# Usage: pack-and-verify.sh [expected-version]
#        pack-and-verify.sh --stride
# The solution must be restored. Without an expected version, the one resolved from Git is used.
# With --stride, only Roxy.Entities.Stride is packed: it belongs to Roxy.Stride.slnx and is not released yet.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."
stride=false
if [ "${1:-}" = --stride ]; then
  stride=true
  shift
fi
expected_version="${1:-}"
output=artifacts/packages

fail() {
  echo "::error::$1"
  exit 1
}

require_entry() {
  local nupkg=$1 entries=$2 entry=$3
  if ! grep -Fxq "$entry" <<<"$entries"; then
    printf '%s\n' "$entries" >&2
    fail "Package '${nupkg}' is missing required entry '${entry}'."
  fi
}

# Packs one project and leaves its package path in $nupkg and its manifest in $nuspec.
pack() {
  local project="source/$1/$1.csproj"
  shift
  dotnet pack "$project" -c Release --no-restore -o "$output"

  local properties package_id version target_frameworks
  properties=$(dotnet msbuild "$project" -t:GetVersionFromGit -getProperty:PackageId,PackageVersion,TargetFrameworks)
  package_id=$(jq -r '.Properties.PackageId' <<<"$properties")
  version=$(jq -r '.Properties.PackageVersion' <<<"$properties")
  target_frameworks=$(jq -r '.Properties.TargetFrameworks' <<<"$properties")

  expected_version="${expected_version:-$version}"
  if [ "$version" != "$expected_version" ]; then
    fail "'${package_id}' resolved PackageVersion='${version}', expected '${expected_version}'."
  fi

  nupkg="${output}/${package_id}.${version}.nupkg"
  [ -f "$nupkg" ] || fail "Expected package '${nupkg}' was not produced."

  nuspec=$(unzip -p "$nupkg" "${package_id}.nuspec")
  grep -Fq "<version>${version}</version>" <<<"$nuspec" || fail "The manifest of '${nupkg}' is not at '${version}'."

  grep -Fq '<icon>icon.png</icon>' <<<"$nuspec" || fail "The manifest of '${nupkg}' does not declare its icon."

  local entries frameworks framework entry
  entries=$(unzip -Z1 "$nupkg")
  IFS=';' read -ra frameworks <<<"$target_frameworks"
  [ "${#frameworks[@]}" -gt 0 ] || fail "No target framework was resolved for '${package_id}'."
  for framework in "${frameworks[@]}"; do
    require_entry "$nupkg" "$entries" "lib/${framework}/${package_id}.dll"
  done
  for entry in README.md LICENSE.md icon.png "$@"; do
    require_entry "$nupkg" "$entries" "$entry"
  done
}

# The exact text also proves that the dependency does not exclude the generator and analyzers.
require_runtime() {
  if ! grep -Fq "<dependency id=\"Roxy.Entities\" version=\"$1\" include=\"All\" />" <<<"$nuspec"; then
    printf '%s\n' "$nuspec" >&2
    fail "'${nupkg}' must depend on all of Roxy.Entities $1."
  fi
}

rm -rf "$output"

if [ "$stride" = true ]; then
  pack Roxy.Entities.Stride
  # The beta of Stride makes this package a preview of the version that the others have.
  require_runtime "${expected_version%-preview}"
  if grep -Fq 'Stride.AssetCompiler' <<<"$nuspec"; then
    fail "'${nupkg}' must leave the asset compiler to the application."
  fi
  exit 0
fi

pack Roxy.Entities \
  analyzers/dotnet/cs/Roxy.Entities.CodeAnalysis.dll \
  analyzers/dotnet/cs/Roxy.Entities.CodeAnalysis.CodeFixes.dll
if grep -Eq 'GodotSharp|Stride' <<<"$nuspec"; then
  fail "'${nupkg}' must not depend on an engine."
fi
if grep -Fq 'Roxy.Entities.Transforms' <<<"$nuspec"; then
  fail "'${nupkg}' must not depend on the package of hierarchies."
fi

pack Roxy.Entities.Godot
require_runtime "$expected_version"

pack Roxy.Entities.Transforms
require_runtime "$expected_version"
if grep -Eq 'GodotSharp|Stride' <<<"$nuspec"; then
  fail "'${nupkg}' must not depend on an engine."
fi
