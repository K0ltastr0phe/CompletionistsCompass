#!/usr/bin/env python3
"""Diff a clean TestMode results.json against a modded run."""

import json
import sys
from pathlib import Path


def load(path):
    return json.loads(Path(path).read_text())


def index(results):
    return {record.get("label"): record for record in results.get("records") or []}


def main():
    if len(sys.argv) != 3:
        print("usage: compare_compass_results.py CLEAN.json MODDED.json", file=sys.stderr)
        return 2
    clean = index(load(sys.argv[1]))
    modded = index(load(sys.argv[2]))
    labels = sorted(set(clean) | set(modded))
    diffs = 0
    for label in labels:
        if label not in clean or label not in modded:
            print(label, "missing from", "clean" if label not in clean else "modded")
            diffs += 1
            continue
        left, right = clean[label], modded[label]
        for key in ("selectedStep", "done", "undone", "routeScenes", "leavesRoomBounds", "straightLineFallback", "scene"):
            if left.get(key) != right.get(key):
                print(label, key)
                print("  clean ", left.get(key))
                print("  modded", right.get(key))
                diffs += 1
        if left.get("polyline") != right.get("polyline"):
            print(label, "polyline differs", len(left.get("polyline") or []), "vs", len(right.get("polyline") or []))
            diffs += 1
    if diffs:
        print("differences", diffs)
        return 1
    print("results match", len(labels))
    return 0


if __name__ == "__main__":
    sys.exit(main())
