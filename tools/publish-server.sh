#!/usr/bin/env bash
# Builds the dedicated server as a single file that runs without .NET installed,
# and packs it with a start script, ready to copy to a VPS:
#
#   tools/publish-server.sh                 # linux-x64 (most VPS)
#   tools/publish-server.sh linux-arm64     # ARM servers (Raspberry Pi, Oracle Ampere...)
#   tools/publish-server.sh win-x64         # Windows
#
# Result: dist/brewstone-server-<runtime>/ and dist/brewstone-server-<runtime>.tar.gz (.zip for Windows).
# Card data is not included (it's Blizzard's): the server downloads it on first start,
# or copy your cards-cache/ folder next to the executable.
set -euo pipefail

runtime="${1:-linux-x64}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
name="brewstone-server-${runtime}"
out="${root}/dist/${name}"

rm -rf "${out}"
dotnet publish "${root}/server/BrewStone.Server/BrewStone.Server.csproj" \
  -c Release -r "${runtime}" -o "${out}" "${@:2}"

if [[ "${runtime}" == win-* ]]; then
  cat > "${out}/start.bat" <<'BAT'
@echo off
rem Starts the BrewStone server. Options: --port 7777 --format standard-2017-12 --cheats --show-decks
cd /d "%~dp0"
BrewStone.Server.exe %*
pause
BAT
else
  cat > "${out}/start.sh" <<'SH'
#!/usr/bin/env sh
# Starts the BrewStone server. Options: --port 7777 --format standard-2017-12 --cheats --show-decks
cd "$(dirname "$0")"
exec ./BrewStone.Server "$@"
SH
  chmod +x "${out}/start.sh" "${out}/BrewStone.Server"
fi

# Debug symbols are embedded in the executable; the referenced projects' .pdb files aren't needed.
find "${out}" -maxdepth 1 -name '*.pdb' -delete
cp "${root}/server/BrewStone.Server/README-server.txt" "${out}/README.txt"

cd "${root}/dist"
if [[ "${runtime}" == win-* ]]; then
  rm -f "${name}.zip"
  (command -v zip >/dev/null && zip -qr "${name}.zip" "${name}") || echo "zip not found: pack ${out} yourself"
  echo "Done: dist/${name}/ and dist/${name}.zip"
else
  tar -czf "${name}.tar.gz" "${name}"
  echo "Done: dist/${name}/ and dist/${name}.tar.gz"
fi
