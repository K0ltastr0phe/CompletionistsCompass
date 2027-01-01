using System;
using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal sealed class ShortcutEdge
    {
        public string FromScene;
        public string ToScene;
        public string ItemScene;
        public string ItemId;
        public bool OpenFromItemSide;
    }

    internal static class WorldState
    {
        // Lever is on the Fungus2_18 side. Closed, it can only be opened from there.
        // Open, the gate back to the Queen's Station bench is two-way.
        private static readonly ShortcutEdge[] Shortcuts =
        {
            new ShortcutEdge
            {
                FromScene = "Fungus2_18",
                ToScene = "Fungus2_02",
                ItemScene = "Fungus2_18",
                ItemId = "Mantis Lever",
                OpenFromItemSide = true
            }
        };

        public static void AddLogicFlags(Dictionary<string, double> prog, List<string> forced)
        {
            if (!PlayerDataUtil.Ready) return;

            Flag(forced, "Opened_Mawlek_Wall", PlayerDataUtil.Bool("crossroadsMawlekWall"));
            Flag(forced, "Opened_Glade_Door", PlayerDataUtil.Bool("gladeDoorOpened"));
            Flag(forced, "Opened_Waterways_Manhole", PlayerDataUtil.Bool("openedWaterwaysManhole"));
            Flag(forced, "Opened_Dung_Defender_Wall", PlayerDataUtil.Bool("dungDefenderWallBroken"));
            Flag(forced, "Lever-Dung_Defender", PlayerDataUtil.Bool("waterwaysGate"));
            Flag(forced, "Opened_Pleasure_House_Wall", PlayerDataUtil.Bool("bathHouseWall") || PlayerDataUtil.Bool("bathHouseOpened"));
            Flag(forced, "Opened_Resting_Grounds_Catacombs_Wall", PlayerDataUtil.Bool("restingGroundsCryptWall"));
            Flag(forced, "Opened_Black_Egg_Temple", PlayerDataUtil.Bool("openedBlackEggPath") || PlayerDataUtil.Bool("openedBlackEggDoor"));
            Flag(forced, "Opened_Shaman_Pillar", PlayerDataUtil.ScenePersistentActivated("Crossroads_ShamanTemple", "Bone Gate"));
            Flag(forced, "Opened_Archives_Exit_Wall", PlayerDataUtil.ScenePersistentActivated("Fungus3_02", "Breakable Wall") || PlayerDataUtil.ScenePersistentActivated("Fungus3_40", "Breakable Wall"));
            Flag(forced, "Opened_Waterways_Exit", PlayerDataUtil.ScenePersistentActivated("Fungus2_23", "Collapser") || PlayerDataUtil.ScenePersistentActivated("Waterways_09", "Break"));
            Flag(forced, "Opened_Tramway_Exit_Gate", PlayerDataUtil.ScenePersistentActivated("Deepnest_26", "Gate") || PlayerDataUtil.Bool("openedTramLower"));
            Flag(forced, "Opened_Gardens_Stag_Exit", PlayerDataUtil.Bool("openedGardensStagStation") || PlayerDataUtil.ScenePersistentActivated("Fungus3_13", "Gate"));
            Flag(forced, "Opened_Lower_Kingdom's_Edge_Wall", PlayerDataUtil.ScenePersistentActivated("Deepnest_East_03", "Breakable Wall"));
            Flag(forced, "Opened_Emilitia_Door", PlayerDataUtil.ScenePersistentActivated("Ruins2_04", "Gate") || PlayerDataUtil.ScenePersistentActivated("Room_Ruin_House_03", "Door"));
            Flag(forced, "Opened_Resting_Grounds_Floor", PlayerDataUtil.ScenePersistentActivated("RestingGrounds_02", "Break Floor") || PlayerDataUtil.ScenePersistentActivated("RestingGrounds_02", "Collapser"));
            Flag(forced, "Broke_Camp_Bench_Wall", PlayerDataUtil.ScenePersistentActivated("Deepnest_East_11", "Breakable Wall"));
            Flag(forced, "Broke_Sanctum_Glass_Floor", PlayerDataUtil.ScenePersistentActivated("Ruins1_30", "Break Floor") || PlayerDataUtil.Bool("brokenMageWindow"));
            Flag(forced, "City_Toll", PlayerDataUtil.Bool("tollBenchCity"));
            Flag(forced, "Basin_Toll", PlayerDataUtil.Bool("tollBenchAbyss"));
            Flag(forced, "Gardens_Toll", PlayerDataUtil.Bool("tollBenchQueensGardens"));

            AddDefeats(forced);
            AddBreakFloors(forced);
            AddStags(prog, forced);
            AddBenches(forced);

            if (PlayerDataUtil.Bool("hasTramPass")) prog["TRAM"] = 1;
            if (PlayerDataUtil.Bool("metStag") && PlayerDataUtil.Int("stationsOpened") > 0) prog["STAG"] = 1;
            if (PlayerDataUtil.Bool("openedTramLower") || PlayerDataUtil.Bool("tramOpenedDeepnest") || PlayerDataUtil.Bool("tramOpenedCrossroads"))
            {
                forced.Add("Opened_Lower_Tram");
            }
        }

        public static List<ShortcutEdge> UsableShortcuts(string fromScene)
        {
            var open = new List<ShortcutEdge>();
            foreach (var edge in Shortcuts)
            {
                bool unlocked = PlayerDataUtil.ScenePersistentActivated(edge.ItemScene, edge.ItemId);
                if (fromScene == edge.FromScene && (unlocked || edge.OpenFromItemSide))
                {
                    open.Add(edge);
                }
                else if (unlocked && fromScene == edge.ToScene)
                {
                    open.Add(new ShortcutEdge
                    {
                        FromScene = edge.ToScene,
                        ToScene = edge.FromScene,
                        ItemScene = edge.ItemScene,
                        ItemId = edge.ItemId,
                        OpenFromItemSide = edge.OpenFromItemSide
                    });
                }
            }
            return open;
        }

        public static List<string> OpenedStations()
        {
            var stations = new List<string>();
            if (!PlayerDataUtil.Ready) return stations;
            AddStation(stations, "Room_Town_Stag_Station", PlayerDataUtil.Bool("openedTown"));
            AddStation(stations, "Crossroads_47", PlayerDataUtil.Bool("openedCrossroads"));
            AddStation(stations, "Fungus1_16_alt", PlayerDataUtil.Bool("openedGreenpath"));
            AddStation(stations, "Fungus2_02", PlayerDataUtil.Bool("openedFungalWastes"));
            AddStation(stations, "Ruins1_29", PlayerDataUtil.Bool("openedRuins1"));
            AddStation(stations, "Ruins2_08", PlayerDataUtil.Bool("openedRuins2"));
            AddStation(stations, "RestingGrounds_09", PlayerDataUtil.Bool("openedRestingGrounds"));
            AddStation(stations, "Deepnest_09", PlayerDataUtil.Bool("openedDeepnest"));
            AddStation(stations, "Fungus3_40", PlayerDataUtil.Bool("openedRoyalGardens") || PlayerDataUtil.Bool("openedGardensStagStation"));
            AddStation(stations, "Abyss_22", PlayerDataUtil.Bool("openedHiddenStation"));
            return stations;
        }

        private static void AddStation(List<string> stations, string scene, bool opened)
        {
            if (opened) stations.Add(scene);
        }

        public static string Signature()
        {
            if (!PlayerDataUtil.Ready) return "";
            var bits = new List<string>();
            bits.Add("stations=" + PlayerDataUtil.Int("stationsOpened"));
            bits.Add("stag=" + (PlayerDataUtil.Bool("metStag") ? "1" : "0"));
            bits.Add("tram=" + (PlayerDataUtil.Bool("hasTramPass") ? "1" : "0"));
            bits.Add("tramLower=" + (PlayerDataUtil.Bool("openedTramLower") ? "1" : "0"));
            bits.Add("tramRG=" + (PlayerDataUtil.Bool("openedTramRestingGrounds") ? "1" : "0"));
            foreach (var edge in Shortcuts)
            {
                bits.Add(edge.ItemScene + ":" + edge.ItemId + "=" + (PlayerDataUtil.ScenePersistentActivated(edge.ItemScene, edge.ItemId) ? "1" : "0"));
            }
            bits.Add("walls=" + CountOpenedShortcuts());
            return string.Join(";", bits.ToArray());
        }

        private static int CountOpenedShortcuts()
        {
            int n = 0;
            try
            {
                if (SceneData.instance == null || SceneData.instance.persistentBoolItems == null) return 0;
                foreach (var item in SceneData.instance.persistentBoolItems)
                {
                    if (item == null || !item.activated || item.id == null) continue;
                    if (IsShortcutId(item.id)) n++;
                }
            }
            catch
            {
            }
            return n;
        }

        private static bool IsShortcutId(string id)
        {
            string lower = id.ToLowerInvariant();
            return lower.Contains("one way") || lower.Contains("breakable wall") || lower.Contains("break wall")
                || lower.Contains("collapser") || lower.Contains("gate switch") || lower.Contains("shortcut")
                || lower.Contains("toll") || lower.Contains("remasker") || lower.Contains("lever")
                || lower.Contains("break floor");
        }

        private static void AddDefeats(List<string> forced)
        {
            Flag(forced, "Defeated_Gruz_Mother", PlayerDataUtil.Bool("killedBigFly"));
            Flag(forced, "Defeated_False_Knight", PlayerDataUtil.Bool("falseKnightDefeated") || PlayerDataUtil.Bool("killedFalseKnight"));
            Flag(forced, "Defeated_Hornet_1", PlayerDataUtil.Bool("hornet1Defeated"));
            Flag(forced, "Defeated_Hornet_2", PlayerDataUtil.Bool("hornetOutskirtsDefeated"));
            Flag(forced, "Defeated_Brooding_Mawlek", PlayerDataUtil.Bool("mawlekDefeated") || PlayerDataUtil.Bool("killedMawlek"));
            Flag(forced, "Defeated_Mantis_Lords", PlayerDataUtil.Bool("defeatedMantisLords") || PlayerDataUtil.Bool("killedMantisLord"));
            Flag(forced, "Defeated_Soul_Master", PlayerDataUtil.Bool("mageLordDefeated") || PlayerDataUtil.Bool("killedMageLord"));
            Flag(forced, "Defeated_Dung_Defender", PlayerDataUtil.Bool("defeatedDungDefender") || PlayerDataUtil.Bool("killedDungDefender"));
            Flag(forced, "Defeated_Broken_Vessel", PlayerDataUtil.Bool("killedInfectedKnight"));
            Flag(forced, "Defeated_Nosk", PlayerDataUtil.CompletionCompleted("statueStateNosk") || PlayerDataUtil.ScenePersistentActivated("Deepnest_32", "Battle"));
            Flag(forced, "Defeated_Hive_Knight", PlayerDataUtil.Bool("killedHiveKnight"));
            Flag(forced, "Defeated_Traitor_Lord", PlayerDataUtil.Bool("killedTraitorLord"));
            Flag(forced, "Defeated_Uumuu", PlayerDataUtil.Bool("defeatedMegaJelly") || PlayerDataUtil.Bool("killedMegaJellyfish"));
            Flag(forced, "Defeated_Watcher_Knights", PlayerDataUtil.Bool("killedBlackKnight"));
            Flag(forced, "Defeated_Collector", PlayerDataUtil.Bool("collectorDefeated") || PlayerDataUtil.Bool("killedJarCollector"));
            Flag(forced, "Defeated_Flukemarm", PlayerDataUtil.Bool("flukeMotherDefeated") || PlayerDataUtil.Bool("killedFlukeMother"));
            Flag(forced, "Defeated_Crystal_Guardian", PlayerDataUtil.Int("guardiansDefeated") >= 1);
            Flag(forced, "Defeated_Enraged_Guardian", PlayerDataUtil.Int("guardiansDefeated") >= 2);
            Flag(forced, "Defeated_Shrumal_Ogre_Arena", PlayerDataUtil.ScenePersistentActivated("Fungus2_05", "Battle Scene"));
            Flag(forced, "Defeated_Sanctum_Warrior", PlayerDataUtil.ScenePersistentActivated("Ruins1_31b", "Battle") || PlayerDataUtil.Bool("mageLordDefeated"));
            Flag(forced, "Defeated_Xero", PlayerDataUtil.Int("xeroDefeated") > 0);
            Flag(forced, "Defeated_Gorb", PlayerDataUtil.Int("aladarSlugDefeated") > 0);
            Flag(forced, "Defeated_No_Eyes", PlayerDataUtil.Int("noEyesDefeated") > 0);
            Flag(forced, "Defeated_Elder_Hu", PlayerDataUtil.Int("elderHuDefeated") > 0);
            Flag(forced, "Defeated_Galien", PlayerDataUtil.Int("galienDefeated") > 0);
            Flag(forced, "Defeated_Markoth", PlayerDataUtil.Int("markothDefeated") > 0);
            Flag(forced, "Defeated_Marmu", PlayerDataUtil.Int("mumCaterpillarDefeated") > 0);
            Flag(forced, "Defeated_Colosseum_1", PlayerDataUtil.Bool("colosseumBronzeCompleted"));
            Flag(forced, "Defeated_Colosseum_2", PlayerDataUtil.Bool("colosseumSilverCompleted"));
        }

        private static void AddBreakFloors(List<string> forced)
        {
            Flag(forced, "Broke_Goam_Entry_Quake_Floor", PlayerDataUtil.ScenePersistentActivated("Crossroads_13", "Break Floor"));
            Flag(forced, "Broke_Crystal_Peak_Entrance_Quake_Floor", PlayerDataUtil.ScenePersistentActivated("Mines_01", "Break Floor") || PlayerDataUtil.Bool("brokeMinersWall"));
            Flag(forced, "Broke_Resting_Grounds_Quake_Floor", PlayerDataUtil.ScenePersistentActivated("RestingGrounds_05", "Break Floor"));
            Flag(forced, "Broke_Dung_Defender_Quake_Floor", PlayerDataUtil.ScenePersistentActivated("Waterways_05", "Break Floor"));
            Flag(forced, "Broke_Flukemarm_Quake_Floor", PlayerDataUtil.ScenePersistentActivated("Waterways_12", "Break Floor") || PlayerDataUtil.ScenePersistentActivated("Waterways_04", "Break Floor"));
            Flag(forced, "Broke_Oro_Quake_Floor_1", PlayerDataUtil.ScenePersistentActivated("Deepnest_East_16", "Break Floor"));
            Flag(forced, "Broke_Oro_Quake_Floor_2", PlayerDataUtil.ScenePersistentActivated("Deepnest_East_14", "Break Floor") || PlayerDataUtil.ScenePersistentActivated("Deepnest_East_14", "Quake Floor"));
            Flag(forced, "Broke_Oro_Quake_Floor_3", PlayerDataUtil.ScenePersistentActivated("Deepnest_East_14", "Break Floor (1)") || PlayerDataUtil.ScenePersistentActivated("Deepnest_East_14", "Quake Floor (1)"));
            Flag(forced, "Broke_Waterways_Bench_Quake_Floor_1", PlayerDataUtil.ScenePersistentActivated("Waterways_04", "Break Floor"));
            Flag(forced, "Broke_Waterways_Bench_Quake_Floor_2", PlayerDataUtil.ScenePersistentActivated("Waterways_04", "Break Floor (1)"));
            Flag(forced, "Broke_Waterways_Bench_Quake_Floor_3", PlayerDataUtil.ScenePersistentActivated("Waterways_02", "Break Floor"));
            Flag(forced, "Broke_Lower_Edge_Quake_Floor", PlayerDataUtil.ScenePersistentActivated("Deepnest_East_02", "Break Floor"));
            Flag(forced, "Broke_Crypts_One_Way_Floor", PlayerDataUtil.ScenePersistentActivated("RestingGrounds_10", "Break Floor") || PlayerDataUtil.ScenePersistentActivated("RestingGrounds_10", "Collapser"));
        }

        private static void AddStags(Dictionary<string, double> prog, List<string> forced)
        {
            Station(forced, "Dirtmouth_Stag", "Room_Town_Stag_Station");
            Station(forced, "Crossroads_Stag", "Crossroads_47");
            Station(forced, "Greenpath_Stag", "Fungus1_16_alt");
            Station(forced, "Queen's_Station_Stag", "Fungus2_02");
            Station(forced, "Queen's_Gardens_Stag", "Fungus3_40");
            Station(forced, "City_Storerooms_Stag", "Ruins1_29");
            Station(forced, "King's_Station_Stag", "Ruins2_08");
            Station(forced, "Resting_Grounds_Stag", "RestingGrounds_09");
            Station(forced, "Distant_Village_Stag", "Deepnest_09");
            Station(forced, "Hidden_Station_Stag", "Abyss_22");
            Station(forced, "Stag_Nest_Stag", "Cliffs_03");
            if (PlayerDataUtil.Bool("openedHiddenStation")) forced.Add("Hidden_Station_Stag");
            if (PlayerDataUtil.Bool("openedGardensStagStation")) forced.Add("Queen's_Gardens_Stag");
            if (PlayerDataUtil.Bool("openedStagNest")) forced.Add("Stag_Nest_Stag");
        }

        private static void AddBenches(List<string> forced)
        {
            Bench(forced, "Bench-Queen's_Station", "Fungus2_02");
            Bench(forced, "Bench-Dirtmouth", "Town");
            Bench(forced, "Bench-Crossroads_Stag", "Crossroads_47");
            Bench(forced, "Bench-Greenpath_Stag", "Fungus1_16_alt");
            Bench(forced, "Bench-Grounds_Stag", "RestingGrounds_09");
        }

        private static void Station(List<string> forced, string flag, string scene)
        {
            if (PlayerDataUtil.CountInList("scenesVisited", scene) > 0) forced.Add(flag);
        }

        private static void Bench(List<string> forced, string flag, string scene)
        {
            if (PlayerDataUtil.CountInList("scenesEncounteredBench", scene) > 0) forced.Add(flag);
        }

        private static void Flag(List<string> forced, string name, bool on)
        {
            if (on && !forced.Contains(name)) forced.Add(name);
        }
    }
}
