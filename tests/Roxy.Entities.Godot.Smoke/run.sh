#!/usr/bin/env bash
# Builds the smoke for each supported Godot line and runs it in the headless engine, on Linux x64.
# The engines are downloaded once into artifacts/godot. With --rendered, it also runs with OpenGL in a virtual
# display (xvfb-run and Mesa), where the engine interprets the buffer instead of only storing it.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."
project=tests/Roxy.Entities.Godot.Smoke
cache=artifacts/godot
rendered="${1:-}"

run_smoke() {
  local version=$1 runtime=$2 sha512=$3
  local name="Godot_v${version}-stable_mono_linux_x86_64"
  local engine="${cache}/${name}/Godot_v${version}-stable_mono_linux.x86_64"
  if [ ! -x "$engine" ]; then
    mkdir -p "$cache"
    curl -fsSL -o "${cache}/${name}.zip" \
      "https://github.com/godotengine/godot/releases/download/${version}-stable/${name}.zip"
    echo "${sha512}  ${cache}/${name}.zip" | sha512sum --check --strict -
    unzip -q -o "${cache}/${name}.zip" -d "$cache"
    rm "${cache}/${name}.zip"
  fi

  # Both versions build into the same .godot folder, for different target frameworks.
  rm -rf "${project}/.godot"
  dotnet build "$project" -c Debug "-p:GodotVersion=${version}.0"

  check_run "$version" "$runtime" "$engine" --headless
  if [ "$rendered" = --rendered ]; then
    check_run "$version" "$runtime" xvfb-run -a "$engine" --rendering-method gl_compatibility --audio-driver Dummy
  fi
}

check_run() {
  local version=$1 runtime=$2 output
  shift 2
  # Godot would load the newest .NET installed. A script that fails to load never quits, hence the timeout.
  if ! output=$(DOTNET_ROLL_FORWARD=LatestMinor timeout 120 "$@" --path "$project" 2>&1); then
    printf '%s\n' "$output" >&2
    exit 1
  fi
  printf '%s\n' "$output"
  grep -Fq "Godot smoke passed on ${version}" <<<"$output"
  grep -Fq ".NET ${runtime}." <<<"$output"
}

run_smoke 4.4 8 15bb5468174a538ed6339c831fb512b23f183f466dafde634879a755b54fd39695a2b3800f3b3ced7db610e9f34fe2042b34245fd25c056af4f85332e04282b4
run_smoke 4.8 10 1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c
