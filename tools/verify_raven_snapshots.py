#!/usr/bin/env python3
"""Download/check the pinned raw HearthstoneJSON snapshots; no engine import."""

import argparse
import hashlib
import json
from pathlib import Path
import sys
from urllib.request import Request, urlopen


ROOT = Path(__file__).resolve().parent.parent
MANIFEST = ROOT / "docs/year-of-raven-hsjson.json"
LOCALIZED_FIELDS = {
    "name", "text", "flavor", "targetingArrowText", "collectionText",
    "howToEarn", "howToEarnGolden",
}


def validate(raw, entry):
    label = f"{entry['build']}/{entry['locale']}"
    if len(raw) != entry["bytes"]:
        raise ValueError(f"{label}: byte count differs from the manifest")
    if hashlib.sha256(raw).hexdigest() != entry["sha256"]:
        raise ValueError(f"{label}: SHA-256 differs from the manifest")
    cards = json.loads(raw)
    if not isinstance(cards, list) or len(cards) != entry["cards"]:
        raise ValueError(f"{label}: card count differs from the manifest")
    indexed = {}
    for card in cards:
        if not isinstance(card, dict) or not isinstance(card.get("id"), str):
            raise ValueError(f"{label}: card without a string id")
        if card["id"] in indexed:
            raise ValueError(f"{label}: duplicate id {card['id']}")
        indexed[card["id"]] = card
    return indexed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--download", action="store_true",
                        help="fetch all sources again; validate before replacing cached files")
    parser.add_argument("--cache", type=Path, default=ROOT / "cards-cache/raven-sources")
    args = parser.parse_args()
    manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
    snapshots = {}
    for entry in manifest["sources"]:
        build, locale = entry["build"], entry["locale"]
        path = args.cache / f"{build}-{locale}.json"
        if args.download:
            url = manifest["url_template"].format(build=build, locale=locale)
            request = Request(url, headers={"User-Agent": "BrewStone-snapshot-verifier/1.0"})
            with urlopen(request, timeout=30) as response:
                raw = response.read()
            cards = validate(raw, entry)
            path.parent.mkdir(parents=True, exist_ok=True)
            temporary = path.with_suffix(".json.download")
            temporary.write_bytes(raw)
            temporary.replace(path)
        else:
            cards = validate(path.read_bytes(), entry)
        snapshots.setdefault(build, {})[locale] = cards
        print(f"OK {build}/{locale}: {len(cards)} cards, SHA-256 matches")

    for build, locales in snapshots.items():
        english, russian = locales["enUS"], locales["ruRU"]
        if english.keys() != russian.keys():
            raise ValueError(f"{build}: enUS/ruRU card ids differ")
        for card_id in english:
            left = {k: v for k, v in english[card_id].items() if k not in LOCALIZED_FIELDS}
            right = {k: v for k, v in russian[card_id].items() if k not in LOCALIZED_FIELDS}
            if left != right:
                raise ValueError(f"{build}/{card_id}: non-localized fields differ")
        print(f"OK {build}: enUS/ruRU ids and non-localized fields match")
    print("Verified 12 sources for 6 snapshots. Engine behavior is not checked.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        sys.exit(1)
