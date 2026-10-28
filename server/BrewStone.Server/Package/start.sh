#!/usr/bin/env sh
# Starts the BrewStone server. Options: --port 7777 --format standard-2018-03,standard-2017-12 --cheats --show-decks
cd "$(dirname "$0")"
# A build made on Windows loses the executable bit.
[ -x ./BrewStone.Server ] || chmod +x ./BrewStone.Server
exec ./BrewStone.Server "$@"
