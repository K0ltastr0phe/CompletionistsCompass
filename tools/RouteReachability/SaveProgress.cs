using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

static class SaveProgress
{
    public static void FromSave(JObject save, out Dictionary<string, double> prog, out List<string> forced)
    {
        prog = new Dictionary<string, double>();
        forced = new List<string>();
        var pd = (JObject)save["playerData"];
        var sd = save["sceneData"] as JObject;

        if (Bool(pd, "hasDash")) { prog["LEFTDASH"] = 1; prog["RIGHTDASH"] = 1; }
        if (Bool(pd, "hasShadowDash")) { prog["LEFTDASH"] = 2; prog["RIGHTDASH"] = 2; }
        if (Bool(pd, "hasWalljump")) { prog["LEFTCLAW"] = 1; prog["RIGHTCLAW"] = 1; }
        if (Bool(pd, "hasSuperDash")) { prog["LEFTSUPERDASH"] = 1; prog["RIGHTSUPERDASH"] = 1; }
        if (Bool(pd, "hasDoubleJump")) prog["WINGS"] = 1;
        if (Bool(pd, "hasAcidArmour")) { prog["ACID"] = 1; prog["SWIM"] = 1; }

        int fireball = Int(pd, "fireballLevel");
        if (Bool(pd, "hasSpell") && fireball < 1) fireball = 1;
        prog["FIREBALL"] = fireball;
        prog["QUAKE"] = Int(pd, "quakeLevel");
        prog["SCREAM"] = Int(pd, "screamLevel");
        prog["SPELLS"] = Math.Max(fireball, Math.Max(Int(pd, "quakeLevel"), Int(pd, "screamLevel")));
        if (Bool(pd, "hasDreamNail")) prog["DREAMNAIL"] = Bool(pd, "dreamNailUpgraded") ? 2 : 1;
        if (Bool(pd, "hasCyclone")) prog["Cyclone_Slash"] = 1;
        if (Bool(pd, "hasUpwardSlash")) prog["Dash_Slash"] = 1;
        if (Bool(pd, "hasDashSlash")) prog["Great_Slash"] = 1;
        prog["LEFTSLASH"] = 1; prog["RIGHTSLASH"] = 1; prog["UPSLASH"] = 1; prog["DOWNSLASH"] = 1;
        if (Bool(pd, "hasLantern")) prog["LANTERN"] = 1;
        if (Bool(pd, "hasTramPass")) prog["TRAM"] = 1;
        if (Bool(pd, "hasCityKey") || Bool(pd, "visitedRuins") || Bool(pd, "openedCityGate")) prog["CREST"] = 1;
        if (Bool(pd, "hasSlykey") || Bool(pd, "gaveSlykey")) prog["SHOPKEY"] = 1;
        prog["SIMPLE"] = Int(pd, "simpleKeys");
        if (Bool(pd, "hasLoveKey") || Bool(pd, "openedLoveDoor")) prog["Love_Key"] = 1;
        if (Bool(pd, "hasKingsBrand")) prog["King's_Brand"] = 1;
        if (Bool(pd, "hasWhiteKey")) prog["ELEGANT"] = 1;
        prog["DREAMER"] = (Bool(pd, "lurienDefeated") ? 1 : 0) + (Bool(pd, "monomonDefeated") ? 1 : 0) + (Bool(pd, "hegemolDefeated") ? 1 : 0);
        prog["ESSENCE"] = Int(pd, "dreamOrbs");
        prog["FOCUS"] = 1;
        prog["NONRANDOMELEVATORS"] = 1;
        if (Int(pd, "healthBlue") > 0 || Bool(pd, "equippedCharm_8") || Bool(pd, "equippedCharm_9")) prog["LIFEBLOOD"] = 1;
        if (Bool(pd, "hasXunFlower") || Bool(pd, "xunFlowerBroken")) prog["FLOWER"] = 1;
        if (Bool(pd, "metStag") && Int(pd, "stationsOpened") > 0) prog["STAG"] = 1;

        Flag(forced, "Opened_Mawlek_Wall", Bool(pd, "crossroadsMawlekWall"));
        Flag(forced, "Opened_Glade_Door", Bool(pd, "gladeDoorOpened"));
        Flag(forced, "Opened_Waterways_Manhole", Bool(pd, "openedWaterwaysManhole"));
        Flag(forced, "Opened_Dung_Defender_Wall", Bool(pd, "dungDefenderWallBroken"));
        Flag(forced, "Lever-Dung_Defender", Bool(pd, "waterwaysGate"));
        Flag(forced, "Opened_Pleasure_House_Wall", Bool(pd, "bathHouseWall") || Bool(pd, "bathHouseOpened"));
        Flag(forced, "Opened_Resting_Grounds_Catacombs_Wall", Bool(pd, "restingGroundsCryptWall"));
        Flag(forced, "Opened_Black_Egg_Temple", Bool(pd, "openedBlackEggPath") || Bool(pd, "openedBlackEggDoor"));
        Flag(forced, "Opened_Shaman_Pillar", Activated(sd, "Crossroads_ShamanTemple", "Bone Gate"));
        Flag(forced, "Opened_Archives_Exit_Wall", Activated(sd, "Fungus3_02", "Breakable Wall") || Activated(sd, "Fungus3_40", "Breakable Wall"));
        Flag(forced, "Opened_Waterways_Exit", Activated(sd, "Fungus2_23", "Collapser") || Activated(sd, "Waterways_09", "Break"));
        Flag(forced, "Opened_Tramway_Exit_Gate", Activated(sd, "Deepnest_26", "Gate") || Bool(pd, "openedTramLower"));
        Flag(forced, "Opened_Gardens_Stag_Exit", Bool(pd, "openedGardensStagStation") || Activated(sd, "Fungus3_13", "Gate"));
        Flag(forced, "Opened_Lower_Kingdom's_Edge_Wall", Activated(sd, "Deepnest_East_03", "Breakable Wall"));
        Flag(forced, "Opened_Emilitia_Door", Activated(sd, "Ruins2_04", "Gate") || Activated(sd, "Room_Ruin_House_03", "Door"));
        Flag(forced, "Opened_Resting_Grounds_Floor", Activated(sd, "RestingGrounds_02", "Break Floor") || Activated(sd, "RestingGrounds_02", "Collapser"));
        Flag(forced, "Broke_Camp_Bench_Wall", Activated(sd, "Deepnest_East_11", "Breakable Wall"));
        Flag(forced, "Broke_Sanctum_Glass_Floor", Activated(sd, "Ruins1_30", "Break Floor") || Bool(pd, "brokenMageWindow"));
        Flag(forced, "City_Toll", Bool(pd, "tollBenchCity"));
        Flag(forced, "Basin_Toll", Bool(pd, "tollBenchAbyss"));
        Flag(forced, "Gardens_Toll", Bool(pd, "tollBenchQueensGardens"));
        Flag(forced, "Defeated_Gruz_Mother", Bool(pd, "killedBigFly"));
        Flag(forced, "Defeated_False_Knight", Bool(pd, "falseKnightDefeated") || Bool(pd, "killedFalseKnight"));
        Flag(forced, "Defeated_Hornet_1", Bool(pd, "hornet1Defeated"));
        Flag(forced, "Defeated_Hornet_2", Bool(pd, "hornetOutskirtsDefeated"));
        Flag(forced, "Defeated_Mantis_Lords", Bool(pd, "defeatedMantisLords") || Bool(pd, "killedMantisLord"));
        Flag(forced, "Defeated_Soul_Master", Bool(pd, "mageLordDefeated") || Bool(pd, "killedMageLord"));
        Flag(forced, "Defeated_Dung_Defender", Bool(pd, "defeatedDungDefender") || Bool(pd, "killedDungDefender"));
        Flag(forced, "Defeated_Broken_Vessel", Bool(pd, "killedInfectedKnight"));
        Flag(forced, "Defeated_Collector", Bool(pd, "collectorDefeated") || Bool(pd, "killedJarCollector"));
        Flag(forced, "Defeated_Watcher_Knights", Bool(pd, "killedBlackKnight"));
        Flag(forced, "Defeated_Uumuu", Bool(pd, "defeatedMegaJelly") || Bool(pd, "killedMegaJellyfish"));
        Flag(forced, "Broke_Resting_Grounds_Quake_Floor", Activated(sd, "RestingGrounds_05", "Break Floor"));
        Flag(forced, "Broke_Oro_Quake_Floor_1", Activated(sd, "Deepnest_East_16", "Break Floor"));
        Flag(forced, "Broke_Flukemarm_Quake_Floor", Activated(sd, "Waterways_12", "Break Floor") || Activated(sd, "Waterways_04", "Break Floor"));
        Flag(forced, "Broke_Dung_Defender_Quake_Floor", Activated(sd, "Waterways_05", "Break Floor"));
        Flag(forced, "Broke_Crypts_One_Way_Floor", Activated(sd, "RestingGrounds_10", "Break Floor") || Activated(sd, "RestingGrounds_10", "Collapser"));
        if (Bool(pd, "slyRescued")) forced.Add("Rescued_Sly");
        if (Bool(pd, "brettaRescued")) forced.Add("Rescued_Bretta");
        if (Visited(pd, "Room_Town_Stag_Station")) forced.Add("Dirtmouth_Stag");
        if (Visited(pd, "Crossroads_47")) forced.Add("Crossroads_Stag");
        if (Visited(pd, "RestingGrounds_09")) forced.Add("Resting_Grounds_Stag");
        if (Bool(pd, "openedStagNest")) forced.Add("Stag_Nest_Stag");
    }

    public static void ApplyToggle(JObject save, ref Dictionary<string, double> prog, ref List<string> forced, string toggle)
    {
        if (string.IsNullOrEmpty(toggle) || toggle.IndexOf('=') < 0) return;
        string[] parts = toggle.Split('=');
        string name = parts[0];
        bool on = parts[1] != "0" && parts[1].ToLowerInvariant() != "false";
        var pd = (JObject)save["playerData"];
        pd[name] = on;
        FromSave(save, out prog, out forced);
        if (name == "hasWalljump") { prog["LEFTCLAW"] = on ? 1 : 0; prog["RIGHTCLAW"] = on ? 1 : 0; }
        if (name == "hasDash") { prog["LEFTDASH"] = on ? Math.Max(1, Get(prog, "LEFTDASH")) : 0; prog["RIGHTDASH"] = prog["LEFTDASH"]; }
        if (name == "hasShadowDash") { prog["LEFTDASH"] = on ? 2 : (Bool(pd, "hasDash") ? 1 : 0); prog["RIGHTDASH"] = prog["LEFTDASH"]; }
        if (name == "hasDoubleJump") prog["WINGS"] = on ? 1 : 0;
        if (name == "hasSuperDash") { prog["LEFTSUPERDASH"] = on ? 1 : 0; prog["RIGHTSUPERDASH"] = on ? 1 : 0; }
        if (name == "hasAcidArmour") { prog["ACID"] = on ? 1 : 0; prog["SWIM"] = on ? 1 : 0; }
        if (name == "hasLantern") prog["LANTERN"] = on ? 1 : 0;
        if (name == "hasTramPass") prog["TRAM"] = on ? 1 : 0;
        if (name == "quakeLevel") prog["QUAKE"] = on ? Math.Max(1, Int(pd, "quakeLevel")) : 0;
    }

    static double Get(Dictionary<string, double> prog, string key)
    {
        double value;
        return prog.TryGetValue(key, out value) ? value : 0;
    }

    static bool Bool(JObject pd, string name)
    {
        var token = pd[name];
        return token != null && token.Type == JTokenType.Boolean && token.Value<bool>();
    }

    static int Int(JObject pd, string name)
    {
        var token = pd[name];
        if (token == null) return 0;
        int value;
        return int.TryParse(token.ToString(), out value) ? value : 0;
    }

    static bool Visited(JObject pd, string scene)
    {
        var list = pd["scenesVisited"] as JArray;
        if (list == null) return false;
        foreach (var item in list) if (item.ToString() == scene) return true;
        return false;
    }

    static bool Activated(JObject sd, string scene, string contains)
    {
        if (sd == null) return false;
        var items = sd["persistentBoolItems"] as JArray;
        if (items == null) return false;
        foreach (var item in items)
        {
            if (item.Value<string>("sceneName") != scene) continue;
            if (item.Value<bool?>("activated") != true) continue;
            string id = item.Value<string>("id") ?? "";
            if (id.IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    static void Flag(List<string> forced, string name, bool on)
    {
        if (on && !forced.Contains(name)) forced.Add(name);
    }
}
