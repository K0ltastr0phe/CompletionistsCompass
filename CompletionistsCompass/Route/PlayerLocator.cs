using System;
using System.Reflection;
using UnityEngine;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace CompletionistsCompass
{
    internal struct StartScene
    {
        public string Scene;
        public string Source;
    }

    internal static class PlayerLocator
    {
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static GameMap _gameMap;
        private static float _nextMapSearch;
        private static string _lastKnownScene;

        public static void NoteScene(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return;
            if (scene == "Menu_Title" || scene == "Pre_Menu_Intro" || scene == "Quit_To_Menu") return;
            _lastKnownScene = scene;
            var canonical = RouteCatalog.CanonicalScene(scene);
            if (RouteEngineHost.KnowsScene(canonical))
            {
                CompassMod.LS.LastEntranceScene = canonical;
            }
        }

        public static void NoteBench()
        {
            try
            {
                if (PlayerData.instance == null) return;
                string bench = PlayerData.instance.respawnScene;
                if (!string.IsNullOrEmpty(bench))
                {
                    CompassMod.LS.LastBenchScene = RouteCatalog.CanonicalScene(bench);
                }
            }
            catch
            {
            }
        }

        public static StartScene ResolveStartScene()
        {
            string live = CurrentSceneName();
            string canonical = CanonicalKnown(live);
            if (!string.IsNullOrEmpty(canonical))
            {
                return new StartScene { Scene = canonical, Source = "current room" };
            }

            string interiorParent = InteriorParentScene();
            canonical = CanonicalKnown(interiorParent);
            if (!string.IsNullOrEmpty(canonical))
            {
                return new StartScene { Scene = canonical, Source = "room entrance" };
            }

            canonical = CanonicalKnown(CompassMod.LS.LastEntranceScene);
            if (!string.IsNullOrEmpty(canonical))
            {
                return new StartScene { Scene = canonical, Source = "last entrance" };
            }

            canonical = CanonicalKnown(_lastKnownScene);
            if (!string.IsNullOrEmpty(canonical))
            {
                return new StartScene { Scene = canonical, Source = "last room" };
            }

            NoteBench();
            canonical = CanonicalKnown(CompassMod.LS.LastBenchScene);
            if (!string.IsNullOrEmpty(canonical))
            {
                return new StartScene { Scene = canonical, Source = "bench" };
            }

            try
            {
                if (PlayerData.instance != null)
                {
                    canonical = CanonicalKnown(PlayerData.instance.respawnScene);
                    if (!string.IsNullOrEmpty(canonical))
                    {
                        return new StartScene { Scene = canonical, Source = "bench" };
                    }
                }
            }
            catch
            {
            }

            return new StartScene { Scene = "", Source = "unknown" };
        }

        private static string CurrentSceneName()
        {
            try
            {
                if (GameManager.instance != null && !string.IsNullOrEmpty(GameManager.instance.sceneName))
                {
                    return GameManager.instance.sceneName;
                }
            }
            catch
            {
            }
            try
            {
                return UnitySceneManager.GetActiveScene().name;
            }
            catch
            {
                return _lastKnownScene;
            }
        }

        private static string CanonicalKnown(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return "";
            string canonical = RouteCatalog.CanonicalScene(scene);
            if (RouteEngineHost.KnowsScene(canonical) || RouteEngineHost.KnowsScene(scene))
            {
                return RouteEngineHost.KnowsScene(canonical) ? canonical : scene;
            }
            return "";
        }

        private static string InteriorParentScene()
        {
            try
            {
                if (_gameMap == null && Time.realtimeSinceStartup >= _nextMapSearch)
                {
                    _nextMapSearch = Time.realtimeSinceStartup + 5f;
                    var maps = Resources.FindObjectsOfTypeAll<GameMap>();
                    if (maps != null && maps.Length > 0) _gameMap = maps[0];
                }
                if (_gameMap == null) return "";
                var inRoom = typeof(GameMap).GetField("inRoom", Flags);
                var doorScene = typeof(GameMap).GetField("doorScene", Flags);
                if (inRoom == null || doorScene == null) return "";
                bool inside = (bool)inRoom.GetValue(_gameMap);
                if (!inside) return "";
                return doorScene.GetValue(_gameMap) as string ?? "";
            }
            catch
            {
                return "";
            }
        }
    }
}
