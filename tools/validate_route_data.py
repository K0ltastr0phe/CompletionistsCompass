#!/usr/bin/env python3
"""Sanity-check embedded route data. Does not need the game."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "CompletionistsCompass" / "Resources"
steps = json.loads((root / "steps.json").read_text())["steps"]
logic = json.loads((root / "route-logic.json").read_text())
aliases = json.loads((root / "scene-aliases.json").read_text())

assert len(steps) == 200, len(steps)
assert [s["step"] for s in steps] == list(range(1, 201))
assert len({s["id"] for s in steps}) == 200
assert sum(1 for s in steps if s.get("category") == "Stag") == 10
total = sum(s["value"] for s in steps)
assert abs(total - 112.0) < 1e-6, total
assert all(s["item"] and s["scene"] for s in steps)
assert "defs" in logic and "transitions" in logic
assert len(logic["transitions"]) > 100
dirs = {t.get("dir") for t in logic["transitions"].values()}
assert dirs <= {"Left", "Right", "Top", "Bot", "Door"}, dirs

def door_on_rect(center, size, direction):
    x, y = center
    w, h = size
    if direction == "Left":
        x = center[0] - w / 2
    elif direction == "Right":
        x = center[0] + w / 2
    elif direction == "Top":
        y = center[1] + h / 2
    elif direction == "Bot":
        y = center[1] - h / 2
    assert center[0] - w / 2 - 1e-6 <= x <= center[0] + w / 2 + 1e-6
    assert center[1] - h / 2 - 1e-6 <= y <= center[1] + h / 2 + 1e-6
    return x, y

# Door edges sit on the same room rectangle GameMap uses for the compass.
samples = [
    ("Ruins1_05", "Ruins1_09", "Ruins1_05[right1]", "Right"),
    ("Ruins1_05", "Ruins1_31", "Ruins1_05[top1]", "Top"),
    ("Ruins1_05", "Ruins1_05c", "Ruins1_05[bot1]", "Bot"),
    ("Town", "Tutorial_01", "Town[left1]", "Left"),
    ("Crossroads_01", "Town", "Crossroads_01[top1]", "Top"),
]
for scene, nxt, term, direction in samples:
    tr = logic["transitions"][term]
    assert tr["scene"] == scene, term
    assert tr["dir"] == direction, (term, tr["dir"])
    assert (tr.get("target") or "").startswith(nxt + "["), (term, tr.get("target"))
    x, y = door_on_rect((0.0, 0.0), (2.0, 4.0), direction)
    if direction == "Right":
        assert x == 1.0 and y == 0.0
    if direction == "Bot":
        assert y == -2.0 and x == 0.0
print("door samples", len(samples))
missing = [s["scene"] for s in steps if s["scene"] not in aliases and s["scene"] not in logic["transitions"] and not any(k.startswith(s["scene"] + "[") for k in logic["transitions"])]
print("steps", len(steps), "percent", total, "aliases", len(aliases), "unmapped scenes", missing)
print("ok")
