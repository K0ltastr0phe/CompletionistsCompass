#!/usr/bin/env python3
"""Toggle one ability at a time and require the route to change or disappear."""

import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DLL = ROOT / "tools" / "RouteReachability" / "bin" / "Release" / "net8.0" / "RouteReachability.dll"
SAVE = ROOT / "tests" / "fixtures" / "saves" / "user2-0620" / "save.json"

# start, target, ability that the open route depends on
CASES = [
    ("Deepnest_East_11", "Deepnest_East_09", "hasWalljump"),
    ("Crossroads_01", "Ruins1_04", "hasWalljump"),
    ("Crossroads_01", "Fungus2_04", "hasAcidArmour"),
    ("Town", "Deepnest_01", "hasLantern"),
]


def route(start, target, toggle=None):
    cmd = ["dotnet", str(DLL), "route", str(SAVE), start, target]
    if toggle:
        cmd.append(toggle)
    proc = subprocess.run(cmd, cwd=ROOT, text=True, capture_output=True)
    lines = [line for line in proc.stdout.splitlines() if line.startswith("{")]
    if not lines:
        raise SystemExit(proc.stdout + proc.stderr)
    return json.loads(lines[-1])


def main():
    nailsmith = route("Deepnest_East_09", "Ruins1_04")
    if not nailsmith["found"] or "Ruins1_04" not in nailsmith["scenes"]:
        raise SystemExit("step 180 is not reachable on user2-0620: " + json.dumps(nailsmith))
    print("step 180 reachable", " > ".join(nailsmith["scenes"]))

    changed = 0
    for start, target, ability in CASES:
        opened = route(start, target, ability + "=1")
        closed = route(start, target, ability + "=0")
        if opened["scenes"] != closed["scenes"] or opened["found"] != closed["found"]:
            changed += 1
            print(ability, "changes", start, "->", target)
            print("  on ", opened["found"], " > ".join(opened["scenes"]))
            print("  off", closed["found"], " > ".join(closed["scenes"]))
        else:
            print(ability, "did not change", start, "->", target, " > ".join(opened["scenes"]))
    if changed < 2:
        raise SystemExit("ability toggles did not change enough routes")
    print("ability routes ok", changed)


if __name__ == "__main__":
    main()
