#!/usr/bin/env bash
# Starts the client without a screen (Xvfb) and passes the rest to DevDriver: screenshots,
# clicks and so on for checking the client by hand or by Claude (see tools/README.md).
#
#   GODOT=/path/to/godot-mono tools/shot.sh [--resolution WxH] -- --quickstart --shots "8;12" --shot-prefix /tmp/x --quit-after 13
#
# Needs xvfb-run (package xvfb). GODOT defaults to "godot".
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
godot="${GODOT:-godot}"
resolution="1920x1080"
if [[ "${1:-}" == "--resolution" ]]; then
    resolution="$2"
    shift 2
fi
[[ "${1:-}" == "--" ]] && shift

cd "$root/client"
exec xvfb-run -a -s "-screen 0 ${resolution}x24" "$godot" --path . --resolution "$resolution" -- "$@"
