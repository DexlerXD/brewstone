#!/usr/bin/env bash
# Builds the dedicated server as a single file that runs without .NET installed,
# and packs it with a start script, ready to copy to a VPS:
#
#   tools/publish-server.sh                 # linux-x64 (most VPS)
#   tools/publish-server.sh linux-arm64     # ARM servers (Raspberry Pi, Oracle Ampere...)
#   tools/publish-server.sh win-x64         # Windows
#
# Result: build/brewstone-server-<runtime>/ and build/brewstone-server-<runtime>.tar.gz (.zip for Windows),
# next to the client exports (client/export_presets.cfg also writes to build/).
# Card data is not included (it's Blizzard's): the server downloads it on first start,
# or copy your cards-cache/ folder next to the executable.
set -euo pipefail

runtime="${1:-linux-x64}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
name="brewstone-server-${runtime}"
out="${root}/build/${name}"

rm -rf "${out}"
dotnet publish "${root}/server/BrewStone.Server/BrewStone.Server.csproj" \
  -c Release -r "${runtime}" -o "${out}" "${@:2}"

# Start script and instructions: server/BrewStone.Server/Package/.
package="${root}/server/BrewStone.Server/Package"
if [[ "${runtime}" == win-* ]]; then
  cp "${package}/start.bat" "${out}/"
else
  cp "${package}/start.sh" "${out}/"
  chmod +x "${out}/start.sh" "${out}/BrewStone.Server"
fi
cp "${package}/README.txt" "${out}/README.txt"

# Debug symbols are embedded in the executable; the referenced projects' .pdb files aren't needed.
find "${out}" -maxdepth 1 -name '*.pdb' -delete

cd "${root}/build"
if [[ "${runtime}" == win-* ]]; then
  rm -f "${name}.zip"
  (command -v zip >/dev/null && zip -qr "${name}.zip" "${name}") || echo "zip not found: pack ${out} yourself"
  echo "Done: build/${name}/ and build/${name}.zip"
else
  tar -czf "${name}.tar.gz" "${name}"
  echo "Done: build/${name}/ and build/${name}.tar.gz"
fi
