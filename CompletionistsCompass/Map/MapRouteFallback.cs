using System;
using System.Collections.Generic;

namespace CompletionistsCompass
{
    /// <summary>
    /// When a room has no in-room scene path, the map line still runs from the
    /// Knight to that room's exit and on through the room chain.
    /// </summary>
    public static class MapRouteFallback
    {
        public static bool HasSceneNav(string scene)
        {
            return string.Equals(scene, "Tutorial_01", StringComparison.Ordinal);
        }

        public static bool ShouldFallback(string scene, int pointsBefore, int pointsAfter)
        {
            return pointsAfter == pointsBefore && !HasSceneNav(scene);
        }

        public static void AppendExitLine(List<float[]> points, float entryX, float entryY, float exitX, float exitY)
        {
            Add(points, entryX, entryY);
            if (Math.Abs(entryX - exitX) > 0.001f || Math.Abs(entryY - exitY) > 0.001f)
                Add(points, exitX, exitY);
        }

        static void Add(List<float[]> points, float x, float y)
        {
            if (points.Count > 0)
            {
                float[] last = points[points.Count - 1];
                float dx = last[0] - x;
                float dy = last[1] - y;
                if (dx * dx + dy * dy < 0.0001f) return;
            }
            points.Add(new[] { x, y });
        }
    }
}
