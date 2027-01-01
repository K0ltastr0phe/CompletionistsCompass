using System.Collections.Generic;

namespace CompletionistsCompass
{
    /// <summary>
    /// In-room actions for a route step whose target is already the current scene.
    /// A same-scene walk is not complete just because no door has to be crossed.
    /// </summary>
    internal static class IntraScenePath
    {
        public static List<string> Plan(string scene, int step)
        {
            return Plan(scene, step, null);
        }

        public static List<string> Plan(string scene, int step, IList<string> breakables)
        {
            var path = new List<string>();
            if (scene == "Tutorial_01" && step == 1)
            {
                path.Add("nav-graph");
                path.Add("walk-right");
                if (breakables == null || breakables.Count == 0) path.Add("break-wall");
                else
                {
                    foreach (var name in breakables)
                    {
                        if (IsPathBlockerName(name)) path.Add("break:" + name);
                    }
                    if (path.Count == 1) path.Add("break-wall");
                }
                path.Add("jump");
                path.Add("pogo-spikes");
                path.Add("break-chest");
                path.Add("interact-shiny");
            }
            return path;
        }

        public static bool IsPathBlockerName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            if (lower.Contains("health plant") || lower.Contains("statue") || lower.Contains("pole") || lower.Contains("grass")) return false;
            return lower.Contains("breakable wall") || lower.Contains("break_wall") || lower.Contains("tute door");
        }
    }
}
