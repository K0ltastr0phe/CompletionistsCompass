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

        public static RouteEngine Engine
        {
            get { return _engine; }
        }

        public static string ProgressSignature()
        {
            Dictionary<string, double> prog;
            List<string> forced;
            LogicProgress.FromPlayerData(out prog, out forced);
            var sb = new System.Text.StringBuilder(128);
            foreach (var key in SignatureKeys)
            {
                double v;
                prog.TryGetValue(key, out v);
                sb.Append(key).Append('=').Append(v.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }
            forced.Sort();
            foreach (var f in forced) sb.Append(f).Append(';');
            sb.Append(WorldState.Signature());
            return sb.ToString();
        }

        private static readonly string[] SignatureKeys =
        {
            "LEFTDASH", "LEFTCLAW", "WINGS", "LEFTSUPERDASH", "ACID", "QUAKE", "FIREBALL", "SCREAM",
            "DREAMNAIL", "LANTERN", "TRAM", "CREST", "SIMPLE", "Love_Key", "King's_Brand", "ELEGANT", "DREAMER"
        };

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

            string rideTarget = StagRideTarget(targetScene);
            if (rideTarget != null)
            {
                string station = NearestOpenedStation(startScene, prog, forced);
                if (!string.IsNullOrEmpty(station))
                {
                    targetScene = station;
                    plan.TargetScene = station;
                }
            }

            var result = _engine.Find(startScene, targetScene, prog, forced);
            if (result.Found)
            {
                plan.Found = true;
                plan.Status = result.Status;
                plan.Scenes = result.Scenes;
                plan.Terms = result.Terms;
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
                plan.Terms = open.Terms;
                string missing = _engine.MissingRequirement(startScene, targetScene, prog, new HashSet<string>(forced));
                plan.Message = missing + " Showing the reachable part of the route.";
                return plan;
            }

            plan.Found = false;
            plan.Status = "nopath";
            plan.Message = "no known path";
            plan.Scenes.Clear();
            if (CompassMod.Instance != null)
            {
                CompassMod.Instance.Log("No known path from " + startScene + " to " + targetScene + " (" + result.Status + ").");
            }
            return plan;
        }

        private static string StagRideTarget(string targetScene)
        {
            if (targetScene == "Cliffs_03") return targetScene;
            var step = RouteCatalog.Get(CompassState.SelectedStep);
            if (step == null) return null;
            string location = step.Location ?? "";
            if (location.IndexOf("any stag station", System.StringComparison.OrdinalIgnoreCase) >= 0) return targetScene;
            if (location.IndexOf("riding the Last Stag", System.StringComparison.OrdinalIgnoreCase) >= 0) return targetScene;
            return null;
        }

        private static string NearestOpenedStation(string startScene, Dictionary<string, double> prog, List<string> forced)
        {
            var walk = new Dictionary<string, double>(prog);
            walk["STAG"] = 0;
            string best = null;
            int bestLen = int.MaxValue;
            foreach (var station in WorldState.OpenedStations())
            {
                var path = _engine.Find(startScene, station, walk, forced);
                if (!path.Found || path.Scenes == null || path.Scenes.Count == 0) continue;
                int len = path.Scenes.Count;
                if (len < bestLen)
                {
                    bestLen = len;
                    best = station;
                }
            }
            return best;
        }
    }
}
