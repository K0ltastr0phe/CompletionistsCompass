#!/usr/bin/env python3
"""Sanity-check embedded route data. Does not need the game."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "CompletionistsCompass" / "Resources"
steps = json.loads((root / "steps.json").read_text())["steps"]
logic = json.loads((root / "route-logic.json").read_text())
aliases = json.loads((root / "scene-aliases.json").read_text())

assert len(steps) == 190, len(steps)
assert [s["step"] for s in steps] == list(range(1, 191))
total = sum(s["value"] for s in steps)
assert abs(total - 112.0) < 1e-6, total
assert all(s["item"] and s["scene"] for s in steps)
assert "defs" in logic and "transitions" in logic
assert len(logic["transitions"]) > 100
missing = [s["scene"] for s in steps if s["scene"] not in aliases and s["scene"] not in logic["transitions"] and not any(k.startswith(s["scene"] + "[") for k in logic["transitions"])]
print("steps", len(steps), "percent", total, "aliases", len(aliases), "unmapped scenes", missing)
print("ok")
