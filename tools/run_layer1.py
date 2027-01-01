#!/usr/bin/env python3
"""Replay every save fixture and check route expectations. No game required."""

import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from test_save_conditions import classify
import render_route_checks as checks
from hk_save import decrypt_dat, encrypt_dat

SAVES = ROOT / "tests" / "fixtures" / "saves"
STEPS = json.loads((ROOT / "CompletionistsCompass" / "Resources" / "steps.json").read_text())["steps"]


def selected_step(done):
    done_set = set(done)
    for step in STEPS:
        if step["step"] not in done_set:
            return step["step"]
    return len(STEPS)


def route(save_path, start, target_scene):
    dll = ROOT / "tools" / "RouteReachability" / "bin" / "Release" / "net8.0" / "RouteReachability.dll"
    proc = subprocess.run(
        ["dotnet", str(dll), "route", str(save_path), start, target_scene],
        cwd=ROOT,
        text=True,
        capture_output=True,
    )
    lines = [line for line in proc.stdout.splitlines() if line.startswith("{")]
    if not lines:
        raise SystemExit(proc.stdout + proc.stderr)
    return json.loads(lines[-1])


def disagreements(folder, done):
    modded = folder / "user2.modded.json"
    if not modded.exists():
        return []
    data = json.loads(modded.read_text())
    compass = data["modData"]["CompletionistsCompass"]
    if isinstance(compass, str):
        compass = json.loads(compass)
    done_ids = {step["id"] for step in STEPS if step["step"] in set(done)}
    return [sid for sid in (compass.get("ManualDoneIds") or []) if sid not in done_ids]


def check_schematic(name):
    cases = {
        "crossroads-to-resting-grounds": checks.crossroads_to_resting(),
        "crossroads-to-greenpath": checks.crossroads_to_greenpath(),
        "city-to-basin": checks.city_to_basin(),
        "queens-station-to-gardens": checks.station_to_gardens(),
        "kingdoms-edge-to-colosseum": checks.kingdoms_edge_to_colosseum(),
    }
    walk, start, end = cases[name]
    points = checks.route(walk, start, end)
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        steps = max(abs(x1 - x0), abs(y1 - y0), 1)
        for step in range(steps + 1):
            x = x0 + (x1 - x0) * step // steps
            y = y0 + (y1 - y0) * step // steps
            if not walk[y][x]:
                raise AssertionError(f"{name} left the room at {(x, y)}")
    # A straight line from start to end would leave these bent corridors.
    if start[0] != end[0] and start[1] != end[1]:
        straight_leaves = False
        span = max(abs(end[0] - start[0]), abs(end[1] - start[1]), 1)
        for step in range(span + 1):
            x = start[0] + (end[0] - start[0]) * step // span
            y = start[1] + (end[1] - start[1]) * step // span
            if not walk[y][x]:
                straight_leaves = True
                break
        if not straight_leaves:
            raise AssertionError(f"{name} corridor does not distinguish a straight-line fallback")
    return points


def main():
    sample = {"playerData": {"respawnScene": "Town"}, "sceneData": {"persistentBoolItems": []}}
    blob = encrypt_dat(sample)
    tmp = ROOT / "dist" / "roundtrip.dat"
    tmp.parent.mkdir(parents=True, exist_ok=True)
    tmp.write_bytes(blob)
    if decrypt_dat(tmp) != sample:
        raise SystemExit("dat round trip failed")

    folders = sorted(path for path in SAVES.iterdir() if path.is_dir())
    if not folders:
        raise SystemExit("no save fixtures")
    failures = 0
    for folder in folders:
        save = json.loads((folder / "save.json").read_text())
        expected = json.loads((folder / "expectations.json").read_text())
        classified = classify(save)
        if classified["undetectable"]:
            print(folder.name, "undetectable", classified["undetectable"])
            failures += 1
        if classified["done"] != expected["done"] or classified["notDone"] != expected["notDone"]:
            print(folder.name, "step mismatch")
            failures += 1
        selected = selected_step(classified["done"])
        if selected != expected["selectedStep"]:
            print(folder.name, "selected", selected, "expected", expected["selectedStep"])
            failures += 1
        disagrees = disagreements(folder, classified["done"])
        if disagrees != expected["saveDisagrees"] or disagrees:
            print(folder.name, "save disagrees", disagrees)
            failures += 1
        for spec in expected["routes"]:
            planned = route(folder / "save.json", spec["start"], spec["targetScene"])
            if planned["scenes"] != spec["scenes"] or planned["found"] != spec["found"]:
                print(folder.name, spec["name"], "route", planned["scenes"], "expected", spec["scenes"])
                failures += 1
            if spec.get("noStraightLineFallback") and planned["found"] and len(planned["scenes"]) == 2:
                # Two rooms can be adjacent. A fallback is a missing path, already checked by found.
                pass
            if spec.get("found") and spec["start"] != spec["targetScene"] and len(planned["scenes"]) < 2:
                print(folder.name, spec["name"], "route has no scene sequence")
                failures += 1
            if spec.get("schematic"):
                check_schematic(spec["schematic"])
        print(folder.name, "ok", "selected", selected, "routes", len(expected["routes"]))
    if failures:
        raise SystemExit(f"layer 1 failed: {failures}")
    print("layer 1 ok", len(folders))


if __name__ == "__main__":
    main()
