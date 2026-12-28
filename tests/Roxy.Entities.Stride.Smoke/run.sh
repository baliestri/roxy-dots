#!/usr/bin/env bash
# Runs the smoke under the JIT and as a NativeAOT executable, on Linux x64 without a GPU: in a virtual display
# (xvfb-run), with the software Vulkan driver of Mesa (lavapipe). Roxy.Stride.slnx must be restored, and
# Roxy.Entities.Stride.Smoke.Restore before it.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."
project=tests/Roxy.Entities.Stride.Smoke
output=artifacts/stride

# devenv sets its own driver. Fedora adds the architecture to the name.
if [ -z "${VK_DRIVER_FILES:-}" ]; then
  drivers=(/usr/share/vulkan/icd.d/lvp_icd*.json)
  VK_DRIVER_FILES="${drivers[0]}"
fi
if [ ! -f "$VK_DRIVER_FILES" ]; then
  echo "The lavapipe Vulkan driver of Mesa is not installed." >&2
  exit 1
fi
export VK_DRIVER_FILES STRIDE_GRAPHICS_SOFTWARE_RENDERING=1 SDL_VIDEODRIVER=x11 ALSOFT_DRIVERS=null

check_run() {
  local folder=$1 result
  if ! result=$(cd "$folder" && timeout 120 xvfb-run -a -s '-screen 0 1280x720x24' ./Roxy.Entities.Stride.Smoke 2>&1); then
    printf '%s\n' "$result" >&2
    exit 1
  fi
  printf '%s\n' "$result"
  grep -Fq 'Stride smoke passed' <<<"$result"
}

rm -rf "$output"
dotnet build "$project" -c Release --no-restore
check_run "$project/bin/Release/net10.0/linux-x64"
dotnet publish "$project" -c Release --no-restore -o "$output"
# The managed assembly beside the executable would mean that this is not a native one.
[ ! -e "$output/Roxy.Entities.Stride.Smoke.dll" ]
check_run "$output"
