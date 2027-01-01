using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal static class StepConditions
    {
        private static readonly Dictionary<int, int> CharmByStep = new Dictionary<int, int>
        {
            {1, 6}, {5, 2}, {6, 1}, {10, 20}, {16, 12}, {17, 5}, {22, 19}, {23, 18},
            {24, 23}, {25, 24}, {26, 25}, {29, 31}, {32, 17}, {35, 3}, {42, 33}, {47, 13},
            {52, 4}, {59, 34}, {64, 38}, {65, 21}, {68, 22}, {69, 14}, {70, 8}, {71, 7},
            {73, 37}, {74, 15}, {81, 27}, {87, 10}, {89, 11}, {102, 28}, {111, 30},
            {124, 39}, {130, 32}, {134, 26}, {138, 9}, {141, 16}, {144, 29}, {167, 35}
        };

        private static readonly Dictionary<string, int> GrubIndexInScene = new Dictionary<string, int>();
        private static bool _grubIndexReady;

        public static bool HasSaveCondition(RouteStep step)
        {
            if (step == null) return false;
            if (step.Category == "Stag") return true;
            int legacy = LegacyStep(step);
            if (CharmByStep.ContainsKey(legacy)) return true;
            if (step.Category == "Grub") return true;
            switch (legacy)
            {
                case 4: case 8: case 9: case 14: case 15: case 20: case 21: case 28:
                case 30: case 31: case 34: case 36: case 37: case 38: case 39: case 41:
                case 43: case 44: case 46: case 48: case 49: case 50: case 51: case 55:
                case 57: case 62: case 63: case 67: case 72: case 75: case 76: case 77:
                case 79: case 80: case 82: case 83: case 84: case 86: case 88: case 90:
                case 92: case 93: case 94: case 96: case 99: case 100: case 103: case 104:
                case 106: case 107: case 108: case 109: case 110: case 112: case 114: case 115:
                case 116: case 118: case 121: case 122: case 123: case 127: case 128: case 129:
                case 135: case 136: case 137: case 139: case 140: case 143: case 145: case 147:
                case 148: case 151: case 152: case 154: case 155: case 157: case 158: case 160:
                case 161: case 162: case 166: case 168: case 169: case 170: case 171: case 172:
                case 173: case 174: case 175: case 176: case 177: case 178: case 179: case 180:
                case 181: case 182: case 183: case 184: case 185: case 186: case 187: case 188:
                case 189: case 190:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsMet(RouteStep step)
        {
            if (step == null || !PlayerDataUtil.Ready) return false;
            EnsureGrubIndex();

            // openedTown is true on a new save. The Dirtmouth station is open only after its building unlocks.
            if (step.Id == "stag-dirtmouth") return PlayerDataUtil.Bool("openedTownBuilding") || PlayerDataUtil.Bool("metStag");
            if (step.Id == "stag-crossroads") return PlayerDataUtil.Bool("openedCrossroads");
            if (step.Id == "stag-greenpath") return PlayerDataUtil.Bool("openedGreenpath");
            if (step.Id == "stag-queens-station") return PlayerDataUtil.Bool("openedFungalWastes");
            if (step.Id == "stag-city-storerooms") return PlayerDataUtil.Bool("openedRuins1");
            if (step.Id == "stag-kings-station") return PlayerDataUtil.Bool("openedRuins2");
            if (step.Id == "stag-resting-grounds") return PlayerDataUtil.Bool("openedRestingGrounds");
            if (step.Id == "stag-distant-village") return PlayerDataUtil.Bool("openedDeepnest");
            if (step.Id == "stag-queens-gardens") return PlayerDataUtil.Bool("openedRoyalGardens") || PlayerDataUtil.Bool("openedGardensStagStation");
            if (step.Id == "stag-hidden-station") return PlayerDataUtil.Bool("openedHiddenStation");

            int legacy = LegacyStep(step);
            int charm;
            if (CharmByStep.TryGetValue(legacy, out charm))
            {
                return PlayerDataUtil.Bool("gotCharm_" + charm);
            }

            switch (legacy)
            {
                case 2: case 3: case 7: case 11: case 12: case 13: case 18: case 19:
                case 27: case 33: case 40: case 45: case 53: case 54: case 56: case 58:
                case 60: case 61: case 66: case 78: case 85: case 91: case 95: case 97:
                case 98: case 101: case 105: case 113: case 117: case 119: case 120:
                case 125: case 126: case 131: case 132: case 133: case 142: case 146:
                case 149: case 150: case 153: case 156: case 159: case 163: case 164:
                case 165:
                    return GrubRescued(step);

                case 4: return PlayerDataUtil.Bool("killedBigFly");
                case 8: return PlayerDataUtil.Bool("falseKnightDefeated") || PlayerDataUtil.Bool("killedFalseKnight");
                case 9: return PlayerDataUtil.Bool("hasSpell") || PlayerDataUtil.Int("fireballLevel") >= 1;
                case 14: return PlayerDataUtil.Bool("hornet1Defeated");
                case 15: return PlayerDataUtil.Bool("hasDash");
                case 20: return PlayerDataUtil.Bool("slyShellFrag1") || PlayerDataUtil.TotalMaskShards() >= 1;
                case 21: return PlayerDataUtil.ScenePersistentActivated("Crossroads_38", "Reward 5") || PlayerDataUtil.TotalMaskShards() >= 2;
                case 28: return PlayerDataUtil.Bool("hasWalljump");
                case 30: return PlayerDataUtil.TotalMaskShards() >= 3;
                case 31: return PlayerDataUtil.Bool("brettaRescued");
                case 34: return PlayerDataUtil.TotalMaskShards() >= 4;
                case 36: return PlayerDataUtil.TotalMaskShards() >= 5;
                case 37: return PlayerDataUtil.Bool("mawlekDefeated") || PlayerDataUtil.Bool("killedMawlek");
                case 38: return PlayerDataUtil.TotalMaskShards() >= 6;
                case 39: return PlayerDataUtil.Int("nailSmithUpgrades") >= 1;
                case 41: return SimpleKeyCollected("Ruins1_17");
                case 43: return PlayerDataUtil.Bool("mageLordDefeated") || PlayerDataUtil.Bool("killedMageLord");
                case 44: return PlayerDataUtil.Int("quakeLevel") >= 1;
                case 46: return PlayerDataUtil.Bool("defeatedMantisLords") || PlayerDataUtil.Bool("killedMantisLord");
                case 48: return PlayerDataUtil.TotalVesselFragments() >= 1;
                case 49: return PlayerDataUtil.Bool("hasLantern");
                case 50: return PlayerDataUtil.Bool("slyShellFrag2") || PlayerDataUtil.TotalMaskShards() >= 7;
                case 51: return PlayerDataUtil.Bool("slyVesselFrag1") || PlayerDataUtil.TotalVesselFragments() >= 2;
                case 55: return PlayerDataUtil.Bool("hasSlykey") || PlayerDataUtil.Bool("gaveSlykey");
                case 57: return PlayerDataUtil.Bool("hasSuperDash");
                case 62: return PlayerDataUtil.Int("quakeLevel") >= 2;
                case 63: return PlayerDataUtil.Bool("hasDreamNail");
                case 67: return PlayerDataUtil.Int("xeroDefeated") > 0 || PlayerDataUtil.Bool("killedGhostXero");
                case 72: return PlayerDataUtil.Bool("gaveSlykey") || PlayerDataUtil.Bool("hasWhiteKey");
                case 75: return PlayerDataUtil.Bool("slyShellFrag3") || PlayerDataUtil.TotalMaskShards() >= 8;
                case 76: return PlayerDataUtil.Bool("slyShellFrag4") || PlayerDataUtil.TotalMaskShards() >= 9;
                case 77: return PlayerDataUtil.Bool("slyVesselFrag2") || PlayerDataUtil.TotalVesselFragments() >= 3;
                case 79: return PlayerDataUtil.Bool("hasCyclone");
                case 80: return PlayerDataUtil.Int("aladarSlugDefeated") > 0 || PlayerDataUtil.Bool("killedGhostAladar");
                case 82: return PlayerDataUtil.Bool("nightmareLanternLit") || PlayerDataUtil.Bool("troupeInTown");
                case 83: return PlayerDataUtil.Bool("gotCharm_40") || PlayerDataUtil.Bool("carefreeShield");
                case 84: return PlayerDataUtil.Int("fireballLevel") >= 2;
                case 86: return PlayerDataUtil.Bool("defeatedDungDefender") || PlayerDataUtil.Bool("killedDungDefender");
                case 88: return PlayerDataUtil.TotalMaskShards() >= 10;
                case 90: return PaleOrePickedUp("Abyss_17");
                case 92: return SimpleKeyCollected("Abyss_20");
                case 93: return PlayerDataUtil.Bool("killedInfectedKnight");
                case 94: return PlayerDataUtil.Bool("hasDoubleJump");
                case 96: return PlayerDataUtil.Int("nailSmithUpgrades") >= 2;
                case 99: return PlayerDataUtil.TotalVesselFragments() >= 4;
                case 100: return PlayerDataUtil.Bool("hasAcidArmour");
                case 103: return PlayerDataUtil.Bool("hasDashSlash");
                case 104: return PlayerDataUtil.TotalVesselFragments() >= 5;
                case 106: return PlayerDataUtil.Int("noEyesDefeated") > 0 || PlayerDataUtil.Bool("killedGhostNoEyes");
                case 107: return PlayerDataUtil.TotalMaskShards() >= 11;
                case 108: return PlayerDataUtil.Int("screamLevel") >= 1;
                case 109: return PlayerDataUtil.Int("elderHuDefeated") > 0 || PlayerDataUtil.Bool("killedGhostHu");
                case 110: return PlayerDataUtil.Bool("dreamReward3");
                case 112: return PlayerDataUtil.Int("guardiansDefeated") >= 2 || PlayerDataUtil.TotalMaskShards() >= 12;
                case 114: return PaleOrePickedUp("Mines_34");
                case 115: return PlayerDataUtil.Int("nailSmithUpgrades") >= 3;
                case 116: return PlayerDataUtil.TotalMaskShards() >= 13;
                case 118: return PlayerDataUtil.Bool("hasTramPass");
                case 121: return NoskDefeated();
                case 122: return PaleOrePickedUp("Deepnest_32");
                case 123: return PlayerDataUtil.Int("galienDefeated") > 0 || PlayerDataUtil.Bool("killedGhostGalien");
                case 127: return PlayerDataUtil.Bool("hegemolDefeated");
                case 128: return PlayerDataUtil.TotalVesselFragments() >= 6;
                case 129: return PlayerDataUtil.Bool("hasUpwardSlash");
                case 135: return PlayerDataUtil.Bool("hornetOutskirtsDefeated");
                case 136: return PlayerDataUtil.Bool("hasKingsBrand");
                case 137: return PlayerDataUtil.TotalVesselFragments() >= 7;
                case 139: return PlayerDataUtil.Int("screamLevel") >= 2;
                case 140: return PlayerDataUtil.Bool("hasShadowDash");
                case 143: return PlayerDataUtil.Bool("killedHiveKnight");
                case 145: return PlayerDataUtil.TotalMaskShards() >= 14;
                case 147: return PlayerDataUtil.Int("markothDefeated") > 0 || PlayerDataUtil.Bool("killedGhostMarkoth");
                case 148: return PlayerDataUtil.Int("mumCaterpillarDefeated") > 0 || PlayerDataUtil.Bool("killedGhostMarmu");
                case 151: return PlayerDataUtil.Bool("hasLoveKey") || PlayerDataUtil.Bool("openedLoveDoor") || PaleOrePickedUp("Fungus3_39");
                case 152: return PlayerDataUtil.Bool("killedTraitorLord");
                case 154: return PlayerDataUtil.Bool("gotQueenFragment") || PlayerDataUtil.Int("royalCharmState") >= 1;
                case 155: return AllStationsOpen() && (PlayerDataUtil.Bool("vesselFragStagNest") || PlayerDataUtil.Bool("openedStagNest") || PlayerDataUtil.TotalVesselFragments() >= 8);
                case 157: return PlayerDataUtil.Bool("defeatedMegaJelly") || PlayerDataUtil.Bool("killedMegaJellyfish");
                case 158: return PlayerDataUtil.Bool("monomonDefeated");
                case 160: return PlayerDataUtil.Bool("killedBlackKnight");
                case 161: return PlayerDataUtil.Bool("lurienDefeated");
                case 162: return PlayerDataUtil.Bool("collectorDefeated") || PlayerDataUtil.Bool("killedJarCollector");
                case 166: return PlayerDataUtil.ScenePersistentActivated("Crossroads_38", "Reward 31");
                case 168: return PlayerDataUtil.Bool("colosseumBronzeCompleted");
                case 169: return PlayerDataUtil.Bool("colosseumSilverCompleted");
                case 170: return PlayerDataUtil.Int("nailSmithUpgrades") >= 4;
                case 171: return PlayerDataUtil.Bool("colosseumGoldCompleted");
                case 172: return PlayerDataUtil.Bool("infectedKnightDreamDefeated");
                case 173: return PlayerDataUtil.Bool("mageLordDreamDefeated");
                case 174: return PlayerDataUtil.Bool("dreamReward5") || PlayerDataUtil.TotalVesselFragments() >= 9;
                case 175: return PlayerDataUtil.Bool("dreamReward7") || PlayerDataUtil.TotalMaskShards() >= 15;
                case 176: return PlayerDataUtil.Bool("dreamNailUpgraded");
                case 177: return PlayerDataUtil.Bool("falseKnightDreamDefeated");
                case 178: return PlayerDataUtil.Bool("whiteDefenderDefeated");
                case 179: return PlayerDataUtil.Bool("mothDeparted");
                case 180: return PlayerDataUtil.TotalMaskShards() >= 16;
                case 181: return PlayerDataUtil.Bool("gotKingFragment") || PlayerDataUtil.Int("royalCharmState") >= 2 || PlayerDataUtil.Bool("gotCharm_36");
                case 182: return PlayerDataUtil.Int("royalCharmState") >= 3 || PlayerDataUtil.Bool("gotShadeCharm");
                // killsGrimm starts at 1 on a new save, so it is not a clear flag.
                case 183: return PlayerDataUtil.Bool("killedGrimm") || PlayerDataUtil.Bool("gotCharm_40") && PlayerDataUtil.Int("grimmChildLevel") >= 3;
                case 184: return PlayerDataUtil.Bool("killedNightmareGrimm") || PlayerDataUtil.Bool("destroyedNightmareLantern") || PlayerDataUtil.Bool("carefreeShield");
                case 185: return PlayerDataUtil.Bool("godseekerUnlocked");
                case 186: return PlayerDataUtil.CompletionCompleted("bossDoorStateTier1");
                case 187: return PlayerDataUtil.CompletionCompleted("bossDoorStateTier2");
                case 188: return PlayerDataUtil.CompletionCompleted("bossDoorStateTier3");
                case 189: return PlayerDataUtil.CompletionCompleted("bossDoorStateTier4");
                case 190: return PlayerDataUtil.Bool("killedHollowKnight") || PlayerDataUtil.Bool("killedFinalBoss");
                default: return false;
            }
        }

        internal static int LegacyStep(RouteStep step)
        {
            if (step == null) return 0;
            if (!string.IsNullOrEmpty(step.Id) && step.Id.Length > 1 && step.Id[0] == 'r')
            {
                int n;
                if (int.TryParse(step.Id.Substring(1), out n)) return n;
            }
            return step.Step;
        }

        private static bool AllStationsOpen()
        {
            return PlayerDataUtil.Bool("openedTown")
                && PlayerDataUtil.Bool("openedCrossroads")
                && PlayerDataUtil.Bool("openedGreenpath")
                && PlayerDataUtil.Bool("openedFungalWastes")
                && PlayerDataUtil.Bool("openedRuins1")
                && PlayerDataUtil.Bool("openedRuins2")
                && PlayerDataUtil.Bool("openedRestingGrounds")
                && PlayerDataUtil.Bool("openedDeepnest")
                && (PlayerDataUtil.Bool("openedRoyalGardens") || PlayerDataUtil.Bool("openedGardensStagStation"))
                && PlayerDataUtil.Bool("openedHiddenStation");
        }

        private static bool SimpleKeyCollected(string scene)
        {
            // The key can be spent later, so the pickup itself is the completion flag.
            return PlayerDataUtil.ScenePersistentActivated(scene, "Shiny Item");
        }

        private static bool PaleOrePickedUp(string scene)
        {
            // Ore and keys can be spent. The world pickup stays activated.
            return PlayerDataUtil.ScenePersistentActivated(scene, "Shiny Item")
                || PlayerDataUtil.ScenePersistentActivated(scene, "Shiny Item Stand")
                || PlayerDataUtil.ScenePersistentActivated(scene, "Battle Scene Ore")
                || PlayerDataUtil.ScenePersistentActivated(scene, "Ore");
        }

        private static bool GrubRescued(RouteStep step)
        {
            int needed;
            if (!GrubIndexInScene.TryGetValue(step.Step.ToString(), out needed))
            {
                needed = 1;
            }
            // The Tower of Love stores one scene entry and one Grub Bottle for all three jars.
            if (step.Scene == "Ruins2_11")
            {
                return TowerGrubRescued(needed);
            }
            if (PlayerDataUtil.Int("grubsCollected") >= 46) return true;
            if (PlayerDataUtil.CountInList("scenesGrubRescued", step.Scene) >= needed) return true;
            return PlayerDataUtil.CountActivated(step.Scene, "Grub Bottle") >= needed;
        }

        private static bool TowerGrubRescued(int needed)
        {
            if (PlayerDataUtil.Int("grubsCollected") >= 46) return true;
            bool collector = PlayerDataUtil.Bool("killedJarCollector") || PlayerDataUtil.Bool("collectorDefeated");
            if (collector && PlayerDataUtil.CountInList("scenesGrubRescued", "Ruins2_11") >= 1) return true;

            int others = 0;
            foreach (var step in RouteCatalog.Steps)
            {
                if (step.Category != "Grub" || step.Scene == "Ruins2_11") continue;
                if (PlayerDataUtil.CountInList("scenesGrubRescued", step.Scene) >= 1
                    || PlayerDataUtil.CountActivated(step.Scene, "Grub Bottle") >= 1)
                {
                    others++;
                }
            }
            int freed = PlayerDataUtil.Int("grubsCollected") - others;
            if (CompassMod.LS != null && CompassMod.LS.TowerGrubsFreed > freed)
            {
                freed = CompassMod.LS.TowerGrubsFreed;
            }
            return freed >= needed;
        }

        private static bool NoskDefeated()
        {
            if (PlayerDataUtil.Bool("killedMimicSpider")) return true;
            if (PlayerDataUtil.CompletionCompleted("statueStateNosk")) return true;
            if (PlayerDataUtil.ScenePersistentActivated("Deepnest_32", "Battle")) return true;
            if (PlayerDataUtil.ScenePersistentActivated("Deepnest_32", "Battle Scene")) return true;
            if (PlayerDataUtil.ScenePersistentActivated("Deepnest_32", "Nosk")) return true;
            return false;
        }

        private static void EnsureGrubIndex()
        {
            if (_grubIndexReady) return;
            var seen = new Dictionary<string, int>();
            foreach (var step in RouteCatalog.Steps)
            {
                if (step.Category != "Grub") continue;
                int n;
                seen.TryGetValue(step.Scene, out n);
                n++;
                seen[step.Scene] = n;
                GrubIndexInScene[step.Step.ToString()] = n;
            }
            _grubIndexReady = true;
        }
    }
}
