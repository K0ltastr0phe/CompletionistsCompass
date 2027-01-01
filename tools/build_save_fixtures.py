#!/usr/bin/env python3
"""Copy known saves into tests/fixtures/saves and write expectation files."""

import json
import shutil
import subprocess
from pathlib import Path

import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from test_save_conditions import classify

SAVES = ROOT / "tests" / "fixtures" / "saves"
STEPS = json.loads((ROOT / "CompletionistsCompass" / "Resources" / "steps.json").read_text())["steps"]
ALIASES = json.loads((ROOT / "CompletionistsCompass" / "Resources" / "scene-aliases.json").read_text())

SOURCES = {
    "user2-0541": Path("/home/ubuntu/.cursor/projects/workspace/uploads/user2-0541_e14f.json"),
    "user2-0620": ROOT / "tools" / "fixtures" / "user2-0620.json",
    "user2-1020": ROOT / "tools" / "fixtures" / "user2-1020.json",
    "user2-2240": ROOT / "tools" / "fixtures" / "user2-2240.json",
    "user2-2348": ROOT / "tools" / "fixtures" / "user2-2348.json",
    "user2-2351": ROOT / "tools" / "fixtures" / "user2-2351.json",
    "user3": Path("/home/ubuntu/.cursor/projects/workspace/uploads/user3_0dcd.json"),
}

SCHEMATICS = {
    ("Crossroads_01", 71): "crossroads-to-resting-grounds",
    ("Deepnest_East_11", 178): "kingdoms-edge-to-colosseum",
    ("Crossroads_01", 14): "crossroads-to-greenpath",
    ("Ruins1_02", 141): "city-to-basin",
    ("Fungus2_02", 152): "queens-station-to-gardens",
}


def canon(scene):
    return ALIASES.get(scene, scene)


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
    line = proc.stdout.strip().splitlines()[-1]
    return json.loads(line)


def disagreements(folder, done):
    modded = folder / "user2.modded.json"
    if not modded.exists():
        return []
    data = json.loads(modded.read_text())
    compass = data["modData"]["CompletionistsCompass"]
    if isinstance(compass, str):
        compass = json.loads(compass)
    done_ids = {step["id"] for step in STEPS if step["step"] in set(done)}
    found = []
    for sid in compass.get("ManualDoneIds") or []:
        if sid not in done_ids:
            found.append(sid)
    return found


def main():
    SAVES.mkdir(parents=True, exist_ok=True)
    modded_src = ROOT / "tools" / "fixtures" / "user2.modded.json"
    for name, source in SOURCES.items():
        folder = SAVES / name
        folder.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, folder / "save.json")
        if name == "user2-0620":
            shutil.copyfile(modded_src, folder / "user2.modded.json")
        save = json.loads((folder / "save.json").read_text())
        classified = classify(save)
        done = classified["done"]
        selected = selected_step(done)
        start = canon(save["playerData"].get("respawnScene") or "Town")
        routes = []
        targets = [("selected", selected, start)]
        if name in ("user2-0620", "user2-0541"):
            targets.extend([
                ("crossroads-to-resting-grounds", 71, "Crossroads_01"),
                ("kingdoms-edge-to-colosseum", 178, "Deepnest_East_11"),
                ("crossroads-to-greenpath", 14, "Crossroads_01"),
                ("city-to-basin", 141, "Ruins1_02"),
                ("queens-station-to-gardens", 152, "Fungus2_02"),
            ])
        for label, step_no, route_start in targets:
            step = STEPS[step_no - 1]
            planned = route(folder / "save.json", route_start, step["scene"])
            routes.append({
                "name": label,
                "start": route_start,
                "targetStep": step_no,
                "targetScene": canon(step["scene"]),
                "found": planned["found"],
                "scenes": planned["scenes"],
                "schematic": SCHEMATICS.get((route_start, step_no)),
                "noStraightLineFallback": True,
            })
            print(name, label, planned["found"], " -> ".join(planned["scenes"][:8]), "..." if len(planned["scenes"]) > 8 else "")
        expectations = {
            "done": done,
            "notDone": classified["notDone"],
            "selectedStep": selected,
            "saveDisagrees": disagreements(folder, done),
            "routes": routes,
        }
        (folder / "expectations.json").write_text(json.dumps(expectations, indent=2) + "\n")
        print("wrote", folder)


if __name__ == "__main__":
    main()
