using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal static class RouteEngineHost
    {
        private static RouteEngine _engine;

        public static void Load()
        {
            _engine = new RouteEngine();
            _engine.Load(RouteCatalog.ReadResource("CompletionistsCompass.Resources.route-logic.json"));
        }

        public static bool KnowsScene(string scene)
        {
            return _engine != null && _engine.KnowsScene(scene);
        }

        public static RoutePlan Plan(string startScene, string targetScene, string startSource)
        {
            var plan = new RoutePlan
            {
                StartScene = startScene,
                StartSource = startSource,
                TargetScene = targetScene
            };

            if (_engine == null)
            {
                plan.Status = "error";
                plan.Message = "Route engine is not loaded.";
                return plan;
            }

            startScene = RouteCatalog.CanonicalScene(startScene);
            targetScene = RouteCatalog.CanonicalScene(targetScene);
            plan.StartScene = startScene;
            plan.TargetScene = targetScene;

            if (string.IsNullOrEmpty(startScene))
            {
                plan.Status = "unknown-start";
                plan.Message = "Player room is unknown. Sit on a bench or enter a mapped room.";
                return plan;
            }

            Dictionary<string, double> prog;
            List<string> forced;
            LogicProgress.FromPlayerData(out prog, out forced);

            var result = _engine.Find(startScene, targetScene, prog, forced);
            if (result.Found)
            {
                plan.Found = true;
                plan.Status = result.Status;
                plan.Scenes = result.Scenes;
                plan.Message = result.Message + " Start: " + startSource + ".";
                return plan;
            }

            // Partial route: walk a fully-equipped path and keep the reachable prefix.
            var open = _engine.Find(startScene, targetScene, RouteEngine.FullAbilityProgress(), forced);
            var reachable = _engine.ReachableScenes(startScene, prog, forced);
            if (open.Found)
            {
                var prefix = new List<string>();
                foreach (var scene in open.Scenes)
                {
                    if (!reachable.Contains(scene) && prefix.Count > 0) break;
                    prefix.Add(scene);
                    if (!reachable.Contains(scene)) break;
                }
                if (prefix.Count == 0) prefix.Add(startScene);
                plan.Found = prefix.Count > 0;
                plan.Partial = true;
                plan.Status = "partial";
                plan.Scenes = prefix;
                plan.Message = result.Message + " Showing the reachable part of the route.";
                return plan;
            }

            plan.Status = result.Status;
            plan.Message = result.Message;
            plan.Scenes.Add(startScene);
            return plan;
        }
    }
}
