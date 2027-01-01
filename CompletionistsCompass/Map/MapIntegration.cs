using System;
using MapChanger;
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
                if (ModHooks.GetMod("MapChangerMod") == null && ModHooks.GetMod("MapChanger") == null)
                {
                    if (TestMode.Requested)
                    {
                        throw new InvalidOperationException("MapChanger 1.5.9820 is required.");
                    }
                    CompassMod.Instance.LogWarn("MapChanger is not loaded; map overlay disabled.");
                    return;
                }
                if (TestMode.Requested && ModHooks.GetMod("MagicUI") == null)
                {
                    throw new InvalidOperationException("MagicUI is required.");
                }

                Events.OnEnterGame += OnEnterGame;
                Events.OnQuitToMenu += OnQuitToMenu;
                _ready = true;
            }
            catch (Exception e)
            {
                CompassMod.Instance.LogError("Map integration failed: " + e);
                _ready = false;
            }
        }

        private static void OnEnterGame()
        {
            try
            {
                ModeManager.AddModes(new MapMode[] { new CompassMapMode() });
                Events.OnSetGameMap += OnSetGameMap;
                Events.OnWorldMap += OnWorldMap;
                Events.OnQuickMap += OnQuickMap;
                Events.OnCloseMap += OnCloseMap;
            }
            catch (Exception e)
            {
                CompassMod.Instance.LogError(e);
            }
        }

        private static void OnQuitToMenu()
        {
            Events.OnSetGameMap -= OnSetGameMap;
            Events.OnWorldMap -= OnWorldMap;
            Events.OnQuickMap -= OnQuickMap;
            Events.OnCloseMap -= OnCloseMap;
            MapOverlay.SetMapOpen(false);
            MapOverlay.Clear();
        }

        private static void OnSetGameMap(GameObject goMap)
        {
            try
            {
                MapOverlay.Attach(goMap);
                MapOverlay.SetMapOpen(false);
            }
            catch (Exception e)
            {
                CompassMod.Instance.LogError(e);
            }
        }

        private static void OnWorldMap(GameMap map)
        {
            MapOverlay.SetMapOpen(true);
        }

        private static void OnQuickMap(GameMap map, GlobalEnums.MapZone zone)
        {
            MapOverlay.SetMapOpen(true);
        }

        private static void OnCloseMap(GameMap map)
        {
            MapOverlay.SetMapOpen(false);
        }
    }
}
