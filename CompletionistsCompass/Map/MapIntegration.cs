using System;
using Modding;
using UnityEngine;

namespace CompletionistsCompass
{
    internal static class MapIntegration
    {
        private static bool _ready;

        public static bool Available
        {
            get { return _ready; }
        }

        public static void Initialize()
        {
            try
            {
                On.GameMap.Start += OnMapStart;
                On.GameMap.WorldMap += OnWorldMap;
                On.GameMap.CloseQuickMap += OnCloseQuickMap;
                On.GameMap.OnDisable += OnMapDisable;
                On.GameMap.QuickMapAncientBasin += OnQuickAncientBasin;
                On.GameMap.QuickMapCity += OnQuickCity;
                On.GameMap.QuickMapCliffs += OnQuickCliffs;
                On.GameMap.QuickMapCrossroads += OnQuickCrossroads;
                On.GameMap.QuickMapCrystalPeak += OnQuickCrystalPeak;
                On.GameMap.QuickMapDeepnest += OnQuickDeepnest;
                On.GameMap.QuickMapFogCanyon += OnQuickFogCanyon;
                On.GameMap.QuickMapFungalWastes += OnQuickFungalWastes;
                On.GameMap.QuickMapGreenpath += OnQuickGreenpath;
                On.GameMap.QuickMapKingdomsEdge += OnQuickKingdomsEdge;
                On.GameMap.QuickMapQueensGardens += OnQuickQueensGardens;
                On.GameMap.QuickMapRestingGrounds += OnQuickRestingGrounds;
                On.GameMap.QuickMapDirtmouth += OnQuickDirtmouth;
                On.GameMap.QuickMapWaterways += OnQuickWaterways;
                _ready = true;
                NoteOptionalMapMods();
            }
            catch (Exception e)
            {
                CompassMod.Instance.LogError("Map integration failed: " + e);
                _ready = false;
            }
        }

        private static void NoteOptionalMapMods()
        {
            // Soft detection only. These mods are not referenced, and the overlay
            // still draws on the vanilla GameMap when they are installed.
            string[] names = { "MapChanger", "MapChangerMod", "VanillaMapMod", "AdditionalMaps" };
            foreach (var name in names)
            {
                try
                {
                    if (ModHooks.GetMod(name) != null)
                    {
                        CompassMod.Instance.Log(name + " is installed. The compass overlay stays on the vanilla map.");
                    }
                }
                catch
                {
                }
            }
        }

        private static void OnMapStart(On.GameMap.orig_Start orig, GameMap self)
        {
            orig(self);
            Attach(self);
        }

        private static void OnWorldMap(On.GameMap.orig_WorldMap orig, GameMap self)
        {
            orig(self);
            Attach(self);
            MapOverlay.SetMapOpen(true);
        }

        private static void OnCloseQuickMap(On.GameMap.orig_CloseQuickMap orig, GameMap self)
        {
            orig(self);
            MapOverlay.SetMapOpen(false);
        }

        private static void OnMapDisable(On.GameMap.orig_OnDisable orig, GameMap self)
        {
            orig(self);
            MapOverlay.SetMapOpen(false);
        }

        private static void OpenQuick(GameMap self)
        {
            Attach(self);
            MapOverlay.SetMapOpen(true);
        }

        private static void OnQuickAncientBasin(On.GameMap.orig_QuickMapAncientBasin orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickCity(On.GameMap.orig_QuickMapCity orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickCliffs(On.GameMap.orig_QuickMapCliffs orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickCrossroads(On.GameMap.orig_QuickMapCrossroads orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickCrystalPeak(On.GameMap.orig_QuickMapCrystalPeak orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickDeepnest(On.GameMap.orig_QuickMapDeepnest orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickFogCanyon(On.GameMap.orig_QuickMapFogCanyon orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickFungalWastes(On.GameMap.orig_QuickMapFungalWastes orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickGreenpath(On.GameMap.orig_QuickMapGreenpath orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickKingdomsEdge(On.GameMap.orig_QuickMapKingdomsEdge orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickQueensGardens(On.GameMap.orig_QuickMapQueensGardens orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickRestingGrounds(On.GameMap.orig_QuickMapRestingGrounds orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickDirtmouth(On.GameMap.orig_QuickMapDirtmouth orig, GameMap self) { orig(self); OpenQuick(self); }
        private static void OnQuickWaterways(On.GameMap.orig_QuickMapWaterways orig, GameMap self) { orig(self); OpenQuick(self); }

        private static void Attach(GameMap map)
        {
            if (map == null) return;
            try
            {
                MapOverlay.Attach(map.gameObject);
            }
            catch (Exception e)
            {
                CompassMod.Instance.LogError(e);
            }
        }
    }
}
