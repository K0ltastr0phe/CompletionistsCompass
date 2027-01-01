#!/usr/bin/env python3
"""A brand-new save must not mark Dirtmouth stag or Grimm done."""
import importlib.util
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("checks", ROOT / "tools" / "test_save_conditions.py")
checks = importlib.util.module_from_spec(spec)
spec.loader.exec_module(checks)

save = {
    "playerData": {
        "openedTown": True,
        "openedTownBuilding": False,
        "metStag": False,
        "killsGrimm": 1,
        "killedGrimm": False,
        "gotCharm_40": False,
        "grimmChildLevel": 1,
        "maxHealthBase": 5,
        "heartPieces": 0,
    },
    "sceneData": {"persistentBoolItems": []},
}
classified = checks.classify(save)
if 6 in classified["done"] or 193 in classified["done"]:
    raise SystemExit("fresh save marked step 6 or 193 done: " + str(classified["done"]))
if classified["done"]:
    raise SystemExit("fresh save marked steps done: " + str(classified["done"]))
print("fresh save ok")
