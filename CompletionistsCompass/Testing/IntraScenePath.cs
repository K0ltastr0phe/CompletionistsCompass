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
                path.Add("walk-right");
                if (breakables == null || breakables.Count == 0) path.Add("break-wall");
                else
                {
                    foreach (var name in breakables) path.Add("break:" + name);
                }
                path.Add("jump");
                path.Add("pogo-spikes");
                path.Add("interact-shiny");
            }
            return path;
        }
    }
}
