#!/usr/bin/env python3
"""Evaluate every route step against a decrypted Hollow Knight save.

Usage:
  python3 tools/test_save_conditions.py /path/to/user3.json
"""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
STEPS = json.loads((ROOT / "CompletionistsCompass" / "Resources" / "steps.json").read_text())["steps"]

CHARMS = {
    1: 6, 5: 2, 6: 1, 10: 20, 16: 12, 17: 5, 22: 19, 23: 18,
    24: 23, 25: 24, 26: 25, 29: 31, 32: 17, 35: 3, 42: 33, 47: 13,
    52: 4, 59: 34, 64: 38, 65: 21, 68: 22, 69: 14, 70: 8, 71: 7,
    73: 37, 74: 15, 81: 27, 87: 10, 89: 11, 102: 28, 111: 30,
    124: 39, 130: 32, 134: 26, 138: 9, 141: 16, 144: 29, 167: 35,
}

# Slot-3 checklist from the 0.1.4 test save, before the sync fix.
CHECKED = {
    *range(1, 41), *range(42, 78), 79, 80, 86, 87, 98, 99, 166, 183,
    41, 78, 81, 82, 83, 84,
}


def classify(save):
    """Return done steps, not-done steps, and undetectable steps for one decrypted save."""
    pd = save["playerData"]
    sd = save["sceneData"]

    def flag(name):
        return bool(pd.get(name))

    def number(name):
        try:
            return int(pd.get(name) or 0)
        except (TypeError, ValueError):
            return 0

    def masks():
        base = number("maxHealthBase") or 5
        return max(0, base - 5) * 4 + max(0, number("heartPieces"))

    def vessels():
        return (max(0, number("MPReserveMax")) // 33) * 3 + max(0, number("vesselFragments"))

    def rescued(scene):
        return sum(1 for entry in (pd.get("scenesGrubRescued") or []) if entry == scene)

    def activated(scene, contains):
        n = 0
        for item in sd.get("persistentBoolItems") or []:
            if item.get("sceneName") != scene or not item.get("activated"):
                continue
            item_id = item.get("id") or ""
            if not contains or contains.lower() in item_id.lower():
                n += 1
        return n

    def pickup(scene):
        return activated(scene, "Shiny Item") > 0 or activated(scene, "Battle Scene Ore") > 0 or activated(scene, "Ore") > 0

    def completed(field):
        value = pd.get(field)
        return isinstance(value, dict) and bool(value.get("completed"))

    grub_index = {}
    seen = {}
    for step in STEPS:
        if step["category"] != "Grub":
            continue
        seen[step["scene"]] = seen.get(step["scene"], 0) + 1
        grub_index[step["step"]] = seen[step["scene"]]

    def legacy(step):
        sid = step.get("id") or ""
        if sid.startswith("r"):
            return int(sid[1:])
        return None

    def stations_open():
        return (
            flag("openedTown") and flag("openedCrossroads") and flag("openedGreenpath")
            and flag("openedFungalWastes") and flag("openedRuins1") and flag("openedRuins2")
            and flag("openedRestingGrounds") and flag("openedDeepnest")
            and (flag("openedRoyalGardens") or flag("openedGardensStagStation"))
            and flag("openedHiddenStation")
        )

    def met(step):
        sid = step.get("id") or ""
        stag = {
            "stag-dirtmouth": flag("openedTownBuilding") or flag("metStag"),
            "stag-crossroads": flag("openedCrossroads"),
            "stag-greenpath": flag("openedGreenpath"),
            "stag-queens-station": flag("openedFungalWastes"),
            "stag-city-storerooms": flag("openedRuins1"),
            "stag-kings-station": flag("openedRuins2"),
            "stag-resting-grounds": flag("openedRestingGrounds"),
            "stag-distant-village": flag("openedDeepnest"),
            "stag-queens-gardens": flag("openedRoyalGardens") or flag("openedGardensStagStation"),
            "stag-hidden-station": flag("openedHiddenStation"),
        }
        if sid in stag:
            return stag[sid]
        n = legacy(step)
        if n is None:
            return None
        if n in CHARMS:
            return flag("gotCharm_" + str(CHARMS[n]))
        if step["category"] == "Grub":
            if number("grubsCollected") >= 46:
                return True
            if step["scene"] == "Ruins2_11":
                collector = flag("killedJarCollector") or flag("collectorDefeated")
                if collector and rescued("Ruins2_11") >= 1:
                    return True
                others = 0
                for other in STEPS:
                    if other["category"] != "Grub" or other["scene"] == "Ruins2_11":
                        continue
                    if rescued(other["scene"]) >= 1 or activated(other["scene"], "Grub Bottle") >= 1:
                        others += 1
                return number("grubsCollected") - others >= grub_index[step["step"]]
            need = grub_index[step["step"]]
            return rescued(step["scene"]) >= need or activated(step["scene"], "Grub Bottle") >= need
        checks = {
            4: flag("killedBigFly"),
            8: flag("falseKnightDefeated") or flag("killedFalseKnight"),
            9: flag("hasSpell") or number("fireballLevel") >= 1,
            14: flag("hornet1Defeated"),
            15: flag("hasDash"),
            20: flag("slyShellFrag1") or masks() >= 1,
            21: activated("Crossroads_38", "Reward 5") > 0 or masks() >= 2,
            28: flag("hasWalljump"),
            30: masks() >= 3,
            31: flag("brettaRescued"),
            34: masks() >= 4,
            36: masks() >= 5,
            37: flag("mawlekDefeated") or flag("killedMawlek"),
            38: masks() >= 6,
            39: number("nailSmithUpgrades") >= 1,
            41: activated("Ruins1_17", "Shiny Item") > 0,
            43: flag("mageLordDefeated") or flag("killedMageLord"),
            44: number("quakeLevel") >= 1,
            46: flag("defeatedMantisLords") or flag("killedMantisLord"),
            48: vessels() >= 1,
            49: flag("hasLantern"),
            50: flag("slyShellFrag2") or masks() >= 7,
            51: flag("slyVesselFrag1") or vessels() >= 2,
            55: flag("hasSlykey") or flag("gaveSlykey"),
            57: flag("hasSuperDash"),
            62: number("quakeLevel") >= 2,
            63: flag("hasDreamNail"),
            67: number("xeroDefeated") > 0 or flag("killedGhostXero"),
            72: flag("gaveSlykey") or flag("hasWhiteKey"),
            75: flag("slyShellFrag3") or masks() >= 8,
            76: flag("slyShellFrag4") or masks() >= 9,
            77: flag("slyVesselFrag2") or vessels() >= 3,
            79: flag("hasCyclone"),
            80: number("aladarSlugDefeated") > 0 or flag("killedGhostAladar"),
            82: flag("nightmareLanternLit") or flag("troupeInTown"),
            83: flag("gotCharm_40") or flag("carefreeShield"),
            84: number("fireballLevel") >= 2,
            86: flag("defeatedDungDefender") or flag("killedDungDefender"),
            88: masks() >= 10,
            90: pickup("Abyss_17"),
            92: activated("Abyss_20", "Shiny Item") > 0,
            93: flag("killedInfectedKnight"),
            94: flag("hasDoubleJump"),
            96: number("nailSmithUpgrades") >= 2,
            99: vessels() >= 4,
            100: flag("hasAcidArmour"),
            103: flag("hasDashSlash"),
            104: vessels() >= 5,
            106: number("noEyesDefeated") > 0 or flag("killedGhostNoEyes"),
            107: masks() >= 11,
            108: number("screamLevel") >= 1,
            109: number("elderHuDefeated") > 0 or flag("killedGhostHu"),
            110: flag("dreamReward3"),
            112: number("guardiansDefeated") >= 2 or masks() >= 12,
            114: pickup("Mines_34"),
            115: number("nailSmithUpgrades") >= 3,
            116: masks() >= 13,
            118: flag("hasTramPass"),
            121: flag("killedMimicSpider") or completed("statueStateNosk") or activated("Deepnest_32", "Battle") > 0 or activated("Deepnest_32", "Battle Scene") > 0 or activated("Deepnest_32", "Nosk") > 0,
            122: pickup("Deepnest_32"),
            123: number("galienDefeated") > 0 or flag("killedGhostGalien"),
            127: flag("hegemolDefeated"),
            128: vessels() >= 6,
            129: flag("hasUpwardSlash"),
            135: flag("hornetOutskirtsDefeated"),
            136: flag("hasKingsBrand"),
            137: vessels() >= 7,
            139: number("screamLevel") >= 2,
            140: flag("hasShadowDash"),
            143: flag("killedHiveKnight"),
            145: masks() >= 14,
            147: number("markothDefeated") > 0 or flag("killedGhostMarkoth"),
            148: number("mumCaterpillarDefeated") > 0 or flag("killedGhostMarmu"),
            151: flag("hasLoveKey") or flag("openedLoveDoor") or pickup("Fungus3_39"),
            152: flag("killedTraitorLord"),
            154: flag("gotQueenFragment") or number("royalCharmState") >= 1,
            155: stations_open() and (flag("vesselFragStagNest") or flag("openedStagNest") or vessels() >= 8),
            157: flag("defeatedMegaJelly") or flag("killedMegaJellyfish"),
            158: flag("monomonDefeated"),
            160: flag("killedBlackKnight"),
            161: flag("lurienDefeated"),
            162: flag("collectorDefeated") or flag("killedJarCollector"),
            166: activated("Crossroads_38", "Reward 31") > 0,
            168: flag("colosseumBronzeCompleted"),
            169: flag("colosseumSilverCompleted"),
            170: number("nailSmithUpgrades") >= 4,
            171: flag("colosseumGoldCompleted"),
            172: flag("infectedKnightDreamDefeated"),
            173: flag("mageLordDreamDefeated"),
            174: flag("dreamReward5") or vessels() >= 9,
            175: flag("dreamReward7") or masks() >= 15,
            176: flag("dreamNailUpgraded"),
            177: flag("falseKnightDreamDefeated"),
            178: flag("whiteDefenderDefeated"),
            179: flag("mothDeparted"),
            180: masks() >= 16,
            181: flag("gotKingFragment") or number("royalCharmState") >= 2 or flag("gotCharm_36"),
            182: number("royalCharmState") >= 3 or flag("gotShadeCharm"),
            183: flag("killedGrimm") or (flag("gotCharm_40") and number("grimmChildLevel") >= 3),
            184: flag("killedNightmareGrimm") or flag("destroyedNightmareLantern") or flag("carefreeShield"),
            185: flag("godseekerUnlocked"),
            186: completed("bossDoorStateTier1"),
            187: completed("bossDoorStateTier2"),
            188: completed("bossDoorStateTier3"),
            189: completed("bossDoorStateTier4"),
            190: flag("killedHollowKnight") or flag("killedFinalBoss"),
        }
        if n not in checks:
            return None
        return checks[n]

    def by_legacy(n):
        return next(s for s in STEPS if legacy(s) == n)

    undetectable = []
    done = []
    not_done = []
    should_uncheck = []
    should_check = []
    for step in STEPS:
        result = met(step)
        if result is None:
            undetectable.append(step["step"])
            continue
        (done if result else not_done).append(step["step"])
        checked = step["step"] in CHECKED
        if checked and not result:
            should_uncheck.append(step["step"])
        if (not checked) and result:
            should_check.append(step["step"])

    return {
        "done": done,
        "notDone": not_done,
        "undetectable": undetectable,
        "shouldUncheck": should_uncheck,
        "shouldCheck": should_check,
        "met": met,
        "byLegacy": by_legacy,
        "pd": pd,
        "flag": flag,
        "number": number,
        "pickup": pickup,
        "rescued": rescued,
        "activated": activated,
        "masks": masks,
        "vessels": vessels,
    }


def main():
    if len(sys.argv) != 2:
        print("usage: test_save_conditions.py SAVE.json", file=sys.stderr)
        return 2
    save = json.loads(Path(sys.argv[1]).read_text())
    classified = classify(save)
    pd = classified["pd"]
    done = classified["done"]
    not_done = classified["notDone"]
    undetectable = classified["undetectable"]
    should_uncheck = classified["shouldUncheck"]
    should_check = classified["shouldCheck"]
    met = classified["met"]
    by_legacy = classified["byLegacy"]
    flag = classified["flag"]
    number = classified["number"]
    pickup = classified["pickup"]
    rescued = classified["rescued"]
    activated = classified["activated"]
    masks = classified["masks"]
    vessels = classified["vessels"]

    def legacy(step):
        sid = step.get("id") or ""
        if sid.startswith("r"):
            return int(sid[1:])
        return None

    print("steps", len(STEPS))
    print("detectable", len(STEPS) - len(undetectable))
    print("undetectable", undetectable)
    print("save done", len(done))
    print("save not done", len(not_done))
    print("checked but not done", should_uncheck)
    print("done but not checked", should_check)
    for n in (41, 78, 81, 82, 83, 84, 86, 87):
        step = by_legacy(n)
        print(f"step {step['step']} {step['item']}: {'done' if met(step) else 'not done'}")

    assert not undetectable, undetectable
    if number("dreamOrbs") == 599 and flag("dreamReward1"):
        old = {
            110: flag("dreamReward5"),
            174: flag("dreamReward6") or vessels() >= 9,
            175: flag("dreamReward7") or masks() >= 15,
        }
        changed = []
        for step in STEPS:
            n = legacy(step)
            before = old[n] if n in old else met(step)
            after = met(step)
            if before != after:
                changed.append((step["step"], step["item"], before, after))
        print("changed evaluations:")
        if not changed:
            print("  none")
        for n, item, before, after in changed:
            print(f"  {n} {item}: {'done' if before else 'not done'} -> {'done' if after else 'not done'}")
        print("dreamReward2", flag("dreamReward2"), "glade", flag("gladeDoorOpened"))
        print("dreamReward3", flag("dreamReward3"), "ore", number("ore"))
        print("dreamReward4", flag("dreamReward4"), "dream wielder", flag("gotCharm_30"))
        print("dreamReward5", flag("dreamReward5"), "vessel fragments", vessels())
        print("dreamReward5b", flag("dreamReward5b"), "dream gate", flag("hasDreamGate"))
        if flag("dreamReward3"):
            assert met(by_legacy(110)) is True
            assert met(by_legacy(111)) is True
            assert [n for n, _, _, _ in changed] == [by_legacy(110)["step"]], changed
        else:
            assert met(by_legacy(110)) is False
            assert changed == [], changed
        assert met(by_legacy(174)) is False
        print("ok")
        return 0

    if number("ore") == 0 and pickup("Abyss_17") and number("nailSmithUpgrades") == 2:
        old = {
            21: number("grubRewards") >= 1 or masks() >= 2,
            90: number("ore") >= 1 or number("nailSmithUpgrades") >= 4,
            110: flag("dreamReward5") or number("ore") >= 2 or (number("dreamOrbs") >= 300 and number("nailSmithUpgrades") >= 4),
            114: number("ore") >= 3 or number("nailSmithUpgrades") >= 4,
            122: number("ore") >= 4 or number("nailSmithUpgrades") >= 4,
            151: flag("hasLoveKey"),
            166: number("grubRewards") >= 4 or number("ore") >= 5 or number("nailSmithUpgrades") >= 4,
        }
        changed = []
        for step in STEPS:
            n = legacy(step)
            before = old[n] if n in old else met(step)
            after = met(step)
            if before != after:
                changed.append((step["step"], step["item"], before, after))
        print("changed evaluations:")
        if not changed:
            print("  none")
        for n, item, before, after in changed:
            print(f"  {n} {item}: {'done' if before else 'not done'} -> {'done' if after else 'not done'}")
        print("mask shards", masks(), "vessel fragments", vessels())
        print("simple keys in inventory", number("simpleKeys"), "rancid eggs", number("rancidEggs"))
        print("love key", flag("hasLoveKey"), "opened love door", flag("openedLoveDoor"))
        print("elegant key", flag("hasWhiteKey"), "used", flag("usedWhiteKey"))
        print("shopkeeper key held", flag("hasSlykey"), "given", flag("gaveSlykey"))
        print("city crest", flag("hasCityKey"))
        print("relics held", number("trinket1"), number("trinket2"), number("trinket3"), number("trinket4"))
        assert met(by_legacy(90)) is True
        assert met(by_legacy(41)) is True
        assert met(by_legacy(92)) is True
        assert met(by_legacy(166)) is False
        if flag("hasDashSlash") and not flag("hasUpwardSlash"):
            assert met(by_legacy(103)) is True
            assert met(by_legacy(129)) is False
            assert met(by_legacy(79)) is True
            print("great slash", flag("hasDashSlash"), "dash slash", flag("hasUpwardSlash"), "cyclone", flag("hasCyclone"))
            print("nailmaster glory", flag("gotCharm_26"))
            print("hornet sentinel", flag("hornetOutskirtsDefeated"), "first hornet", flag("hornet1Defeated"), "killedHornet", flag("killedHornet"))
        else:
            assert [n for n, _, _, _ in changed] == [by_legacy(90)["step"], by_legacy(166)["step"]], changed
        print("ok")
        return 0

    if number("grubsCollected") == 46 and flag("killedJarCollector"):
        grub_steps = [s for s in STEPS if s["category"] == "Grub"]
        missing = [s["step"] for s in grub_steps if not met(s)]
        print("grub steps", len(grub_steps), "missing", missing)
        print("Ruins2_11 rescued", rescued("Ruins2_11"), "bottles", activated("Ruins2_11", "Grub Bottle"))
        assert len(grub_steps) == 46, len(grub_steps)
        assert missing == [], missing
        for sid in ("r110", "r121", "r122", "r164", "r165"):
            step = next(s for s in STEPS if s.get("id") == sid)
            print(sid, step["item"], "done" if met(step) else "not done")
            assert met(step), sid
        modded_path = ROOT / "tools" / "fixtures" / "user2.modded.json"
        if modded_path.exists():
            modded = json.loads(modded_path.read_text())
            compass = modded["modData"]["CompletionistsCompass"]
            if isinstance(compass, str):
                compass = json.loads(compass)
            manual = list(compass.get("ManualDoneIds") or [])
            disagreements = []
            for sid in manual:
                step = next(s for s in STEPS if s.get("id") == sid)
                if not met(step):
                    disagreements.append(sid)
            print("manual ids", manual)
            print("disagreements", disagreements)
            assert disagreements == [], disagreements
        print("ok")
        return 0

    if number("dreamOrbs") == 1319 and flag("dreamReward4") and not flag("dreamReward5"):
        missing = []
        for sid, label in (
            ("r048", "Crossroads_37"),
            ("r051", "Sly vessel 1"),
            ("r077", "Sly vessel 2"),
            ("r099", "Ruins2_09"),
            ("r104", "Fungus1_13"),
            ("r128", "Deepnest_38"),
            ("r137", "Abyss_04"),
            ("r155", "Stag Nest"),
            ("r174", "Seer 700"),
        ):
            step = next(s for s in STEPS if s.get("id") == sid)
            print(f"vessel {label}: {'done' if met(step) else 'missing'}")
            if not met(step):
                missing.append(label)
        print("slyVesselFrag1", flag("slyVesselFrag1"), "slyVesselFrag2", flag("slyVesselFrag2"))
        print("hidden station", flag("openedHiddenStation"), "stag nest", flag("openedStagNest"), flag("vesselFragStagNest"))
        assert missing == ["Stag Nest", "Seer 700"], missing
        print("ok")
        return 0

    assert all(met(by_legacy(n)) is False for n in (78, 81, 82, 83, 84))
    assert all(met(by_legacy(n)) is True for n in (41, 86, 87))
    assert should_uncheck == [by_legacy(n)["step"] for n in (78, 81, 82, 83, 84)], should_uncheck
    assert should_check == [], should_check
    print("ok")
    return 0


if __name__ == "__main__":
    sys.exit(main())
