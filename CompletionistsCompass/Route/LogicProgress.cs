using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal static class LogicProgress
    {
        private static readonly string[] CharmNames =
        {
            "", "Gathering_Swarm", "Wayward_Compass", "Grubsong", "Stalwart_Shell", "Baldur_Shell",
            "Fury_of_the_Fallen", "Quick_Focus", "Lifeblood_Heart", "Lifeblood_Core", "Defender's_Crest",
            "Flukenest", "Thorns_of_Agony", "Mark_of_Pride", "Steady_Body", "Heavy_Blow", "Sharp_Shadow",
            "Spore_Shroom", "Longnail", "Shaman_Stone", "Soul_Catcher", "Soul_Eater", "Glowing_Womb",
            "Fragile_Heart", "Fragile_Greed", "Fragile_Strength", "Nailmaster's_Glory", "Joni's_Blessing",
            "Shape_of_Unn", "Hiveblood", "Dream_Wielder", "Dashmaster", "Quick_Slash", "Spell_Twister",
            "Deep_Focus", "Grubberfly's_Elegy", "Kingsoul", "Sprintmaster", "Dreamshield", "Weaversong",
            "Grimmchild"
        };

        public static void FromPlayerData(out Dictionary<string, double> prog, out List<string> forced)
        {
            prog = new Dictionary<string, double>();
            forced = new List<string>();
            if (!PlayerDataUtil.Ready)
            {
                prog["FOCUS"] = 1;
                prog["NONRANDOMELEVATORS"] = 1;
                prog["LEFTSLASH"] = 1;
                prog["RIGHTSLASH"] = 1;
                prog["UPSLASH"] = 1;
                prog["DOWNSLASH"] = 1;
                return;
            }

            if (PlayerDataUtil.Bool("hasDash")) { prog["LEFTDASH"] = 1; prog["RIGHTDASH"] = 1; }
            if (PlayerDataUtil.Bool("hasShadowDash")) { prog["LEFTDASH"] = 2; prog["RIGHTDASH"] = 2; }
            if (PlayerDataUtil.Bool("hasWalljump")) { prog["LEFTCLAW"] = 1; prog["RIGHTCLAW"] = 1; }
            if (PlayerDataUtil.Bool("hasSuperDash")) { prog["LEFTSUPERDASH"] = 1; prog["RIGHTSUPERDASH"] = 1; }
            if (PlayerDataUtil.Bool("hasDoubleJump")) prog["WINGS"] = 1;
            if (PlayerDataUtil.Bool("hasAcidArmour")) { prog["ACID"] = 1; prog["SWIM"] = 1; }

            int fireball = PlayerDataUtil.Int("fireballLevel");
            if (PlayerDataUtil.Bool("hasSpell") && fireball < 1) fireball = 1;
            prog["FIREBALL"] = fireball;
            prog["QUAKE"] = PlayerDataUtil.Int("quakeLevel");
            prog["SCREAM"] = PlayerDataUtil.Int("screamLevel");
            prog["SPELLS"] = System.Math.Max(fireball, System.Math.Max(PlayerDataUtil.Int("quakeLevel"), PlayerDataUtil.Int("screamLevel")));

            if (PlayerDataUtil.Bool("hasDreamNail")) prog["DREAMNAIL"] = PlayerDataUtil.Bool("dreamNailUpgraded") ? 2 : 1;
            if (PlayerDataUtil.Bool("hasDreamGate") || PlayerDataUtil.Bool("dreamReward5b")) prog["HASDREAMGATE"] = 1;
            if (PlayerDataUtil.Bool("hasCyclone")) prog["Cyclone_Slash"] = 1;
            // Hollow Knight stores these names swapped: hasDashSlash is Great Slash, hasUpwardSlash is Dash Slash.
            if (PlayerDataUtil.Bool("hasUpwardSlash")) prog["Dash_Slash"] = 1;
            if (PlayerDataUtil.Bool("hasDashSlash")) prog["Great_Slash"] = 1;
            prog["LEFTSLASH"] = 1; prog["RIGHTSLASH"] = 1; prog["UPSLASH"] = 1; prog["DOWNSLASH"] = 1;
            if (PlayerDataUtil.Bool("hasLantern")) prog["LANTERN"] = 1;
            if (PlayerDataUtil.Bool("hasTramPass")) prog["TRAM"] = 1;
            if (PlayerDataUtil.Bool("hasCityKey") || PlayerDataUtil.Bool("visitedRuins") || PlayerDataUtil.Bool("openedCityGate")) prog["CREST"] = 1;
            if (PlayerDataUtil.Bool("hasSlykey") || PlayerDataUtil.Bool("gaveSlykey")) prog["SHOPKEY"] = 1;
            prog["SIMPLE"] = PlayerDataUtil.Int("simpleKeys");
            if (PlayerDataUtil.Bool("hasLoveKey") || PlayerDataUtil.Bool("openedLoveDoor")) prog["Love_Key"] = 1;
            if (PlayerDataUtil.Bool("hasKingsBrand")) prog["King's_Brand"] = 1;
            if (PlayerDataUtil.Bool("hasWhiteKey")) prog["ELEGANT"] = 1;
            prog["DREAMER"] = (PlayerDataUtil.Bool("lurienDefeated") ? 1 : 0)
                + (PlayerDataUtil.Bool("monomonDefeated") ? 1 : 0)
                + (PlayerDataUtil.Bool("hegemolDefeated") ? 1 : 0);
            prog["ESSENCE"] = PlayerDataUtil.Int("dreamOrbs");
            prog["FOCUS"] = 1;
            prog["NONRANDOMELEVATORS"] = 1;

            for (int i = 1; i <= 40; i++)
            {
                if (PlayerDataUtil.Bool("gotCharm_" + i)) prog["charm:" + i] = 1;
                if (PlayerDataUtil.Bool("equippedCharm_" + i)) prog["charm:" + CharmNames[i]] = 1;
            }

            if (PlayerDataUtil.Bool("crossroadsMawlekWall")) forced.Add("Opened_Mawlek_Wall");
            if (PlayerDataUtil.Bool("slyRescued")) forced.Add("Rescued_Sly");
            if (PlayerDataUtil.Bool("brettaRescued")) forced.Add("Rescued_Bretta");
            if (PlayerDataUtil.Bool("gladeDoorOpened")) forced.Add("Opened_Glade_Door");
            if (PlayerDataUtil.Bool("defeatedMantisLords")) forced.Add("Defeated_Mantis_Lords");
            if (PlayerDataUtil.Bool("falseKnightDefeated")) forced.Add("Defeated_False_Knight");
            if (PlayerDataUtil.Bool("hornet1Defeated")) forced.Add("Defeated_Hornet_1");
            if (PlayerDataUtil.Bool("mawlekDefeated")) forced.Add("Defeated_Brooding_Mawlek");
            if (PlayerDataUtil.Bool("openedWaterwaysManhole")) forced.Add("Opened_Waterways_Manhole");
            if (PlayerDataUtil.Bool("nightmareLanternLit")) forced.Add("Nightmare_Lantern_Lit");
        }
    }
}
