using System;
using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal enum TerrainKind
    {
        Clear,
        Ceiling,
        Wall,
        Ledge
    }

    internal struct NavPhysics
    {
        public float RunSpeed;
        public float JumpSpeed;
        public int JumpSteps;
        public float Gravity;
        public float Dt;
        public float KnightHeight;

        public static NavPhysics Default()
        {
            return new NavPhysics
            {
                RunSpeed = 9f,
                JumpSpeed = 14f,
                JumpSteps = 15,
                Gravity = 9.81f * 0.79f,
                Dt = 0.02f,
                KnightHeight = 1.45f
            };
        }

        public float FullJumpHold()
        {
            float dt = Dt > 0.001f ? Dt : 0.02f;
            int steps = JumpSteps > 0 ? JumpSteps : 15;
            float hold = steps * dt;
            if (hold < 0.35f) hold = 0.35f;
            if (hold > 0.45f) hold = 0.45f;
            return hold;
        }

        public float JumpHeight()
        {
            float dt = Dt > 0.001f ? Dt : 0.02f;
            int steps = JumpSteps > 0 ? JumpSteps : 1;
            float rise = JumpSpeed * steps * dt;
            float g = Gravity > 0.1f ? Gravity : 7.75f;
            rise += (JumpSpeed * JumpSpeed) / (2f * g);
            // A single Hollow Knight jump is a little over three units. Keep a bad
            // constant from connecting platforms the Knight cannot actually reach.
            if (rise > 4.1f) rise = 4.1f;
            if (rise < 2.2f) rise = 2.2f;
            return rise;
        }

        public float AirTime(float rise)
        {
            float g = Gravity > 0.1f ? Gravity : 7.75f;
            float height = JumpHeight();
            if (rise > height) rise = height;
            float up = JumpSteps * (Dt > 0.001f ? Dt : 0.02f) + JumpSpeed / g;
            float fallDrop = height - rise;
            if (fallDrop < 0f) fallDrop = 0f;
            float fall = (float)Math.Sqrt(2f * fallDrop / g);
            return up + fall;
        }
    }

    internal struct NavSample
    {
        public float X;
        public float Y;
        public bool LowCeiling;
    }

    internal sealed class NavPlatform
    {
        public float X0;
        public float X1;
        public float Y;
    }

    internal sealed class NavNode
    {
        public int Id;
        public float X;
        public float Y;
        public int Platform;
        public bool LowCeiling;
    }

    internal sealed class NavEdge
    {
        public int To;
        public string Action;
        public float Cost;
    }

    internal sealed class NavWorld
    {
        public readonly List<NavNode> Nodes = new List<NavNode>();
        public readonly List<List<NavEdge>> Edges = new List<List<NavEdge>>();
    }

    /// <summary>
    /// Room graph built from walkable platform surfaces.
    /// Walk, jump, and drop edges use the Knight's jump height and run speed.
    /// </summary>
    internal static class NavGraph
    {
        public const float SampleStep = 0.45f;
        public const float HeightJoin = 0.55f;

        public static TerrainKind Classify(bool ceiling, bool wallAhead, bool ledge, float wallHeight, float jumpHeight)
        {
            if (ceiling) return TerrainKind.Ceiling;
            if (wallAhead && wallHeight > jumpHeight + 0.15f) return TerrainKind.Wall;
            if (ledge) return TerrainKind.Ledge;
            if (wallAhead) return TerrainKind.Wall;
            return TerrainKind.Clear;
        }

        /// <summary>
        /// Terrain labels require a real layer-8 hit. A missed raycast is not a ledge.
        /// </summary>
        public static TerrainKind ClassifyHits(bool ceilingHit, bool wallHit, bool floorAheadHit, float floorAheadY, float posY, float wallHeight, float jumpHeight)
        {
            bool ledge = floorAheadHit && floorAheadY < posY - 1.1f;
            return Classify(ceilingHit, wallHit, ledge, wallHeight, jumpHeight);
        }

        public static bool BlocksPath(float heroX, float heroY, float waypointX, float minX, float maxX, float minY, float maxY)
        {
            if (maxY < heroY - 0.2f || minY > heroY + 1.7f) return false;
            float left = heroX < waypointX ? heroX : waypointX;
            float right = heroX < waypointX ? waypointX : heroX;
            if (maxX < left - 0.15f || minX > right + 0.15f) return false;
            if (waypointX >= heroX && heroX > maxX + 0.15f) return false;
            if (waypointX < heroX && heroX < minX - 0.15f) return false;
            return true;
        }

        public static bool InNailReach(float heroX, float colliderMinX, float colliderMaxX, bool facingRight, float reach)
        {
            float edge = facingRight ? colliderMinX : colliderMaxX;
            if (facingRight && heroX > colliderMaxX + 0.15f) return false;
            if (!facingRight && heroX < colliderMinX - 0.15f) return false;
            return Math.Abs(heroX - edge) <= reach;
        }

        public static List<NavPlatform> Merge(IList<NavSample> samples)
        {
            var platforms = new List<NavPlatform>();
            if (samples == null || samples.Count == 0) return platforms;
            var ordered = new List<NavSample>(samples);
            ordered.Sort(CompareSampleX);
            var counts = new List<int>();
            for (int i = 0; i < ordered.Count; i++)
            {
                var sample = ordered[i];
                int best = -1;
                float bestDy = HeightJoin;
                for (int p = 0; p < platforms.Count; p++)
                {
                    var platform = platforms[p];
                    float dy = Math.Abs(sample.Y - platform.Y);
                    if (dy > bestDy) continue;
                    if (sample.X + 0.01f < platform.X0) continue;
                    if (sample.X - platform.X1 > SampleStep * 2.2f) continue;
                    bestDy = dy;
                    best = p;
                }
                if (best < 0)
                {
                    platforms.Add(new NavPlatform { X0 = sample.X, X1 = sample.X, Y = sample.Y });
                    counts.Add(1);
                }
                else
                {
                    var platform = platforms[best];
                    if (sample.X > platform.X1) platform.X1 = sample.X;
                    counts[best]++;
                    platform.Y += (sample.Y - platform.Y) / counts[best];
                }
            }
            return platforms;
        }

        public static NavWorld Build(IList<NavPlatform> platforms, NavPhysics physics)
        {
            return Build(platforms, physics, null);
        }

        public static NavWorld Build(IList<NavPlatform> platforms, NavPhysics physics, IList<NavSample> samples)
        {
            var world = new NavWorld();
            if (platforms == null) return world;
            for (int p = 0; p < platforms.Count; p++)
            {
                var platform = platforms[p];
                if (platform.X1 < platform.X0) continue;
                float x = platform.X0;
                int guard = 0;
                while (x <= platform.X1 + 0.01f && guard++ < 4000)
                {
                    AddNode(world, x, platform.Y, p);
                    if (platform.X1 - x < SampleStep) break;
                    x += SampleStep;
                }
                if (world.Nodes.Count == 0 || Math.Abs(world.Nodes[world.Nodes.Count - 1].X - platform.X1) > 0.05f
                    || world.Nodes[world.Nodes.Count - 1].Platform != p)
                {
                    AddNode(world, platform.X1, platform.Y, p);
                }
            }

            MarkLowCeilings(world, samples);
            float jumpHeight = physics.JumpHeight();
            for (int i = 0; i < world.Nodes.Count; i++)
            {
                var a = world.Nodes[i];
                for (int j = 0; j < world.Nodes.Count; j++)
                {
                    if (i == j) continue;
                    var b = world.Nodes[j];
                    float dx = b.X - a.X;
                    float dy = b.Y - a.Y;
                    float adx = Math.Abs(dx);
                    if (a.LowCeiling && dy > 0.35f) continue;
                    if (a.Platform == b.Platform && adx <= SampleStep * 1.6f && Math.Abs(dy) <= HeightJoin)
                    {
                        AddEdge(world, i, j, "walk", adx);
                        continue;
                    }
                    if (adx <= SampleStep * 1.8f && Math.Abs(dy) <= 0.9f)
                    {
                        AddEdge(world, i, j, "walk", adx + Math.Abs(dy));
                        continue;
                    }
                    if (dy > 0.35f && dy <= jumpHeight + 0.2f)
                    {
                        float reach = physics.RunSpeed * physics.AirTime(dy) + 0.4f;
                        if (reach > 8f) reach = 8f;
                        if (adx <= reach) AddEdge(world, i, j, "jump", adx + dy + 0.4f);
                    }
                    else if (dy < -0.6f && dy > -14f && adx <= physics.RunSpeed * FallTime(-dy, physics) + 0.6f && adx <= 8f)
                    {
                        AddEdge(world, i, j, "drop", adx + 0.3f);
                    }
                    else if (!a.LowCeiling && Math.Abs(dy) <= 0.35f && adx > SampleStep * 1.6f && adx <= 6f)
                    {
                        AddEdge(world, i, j, "jump", adx + 0.5f);
                    }
                }
            }
            return world;
        }

        public static List<int> FindPath(NavWorld world, float startX, float startY, float goalX, float goalY)
        {
            return FindPath(world, startX, startY, goalX, goalY, null);
        }

        public static string EdgeKey(int from, int to)
        {
            return from + ">" + to;
        }

        public static List<int> FindPath(NavWorld world, float startX, float startY, float goalX, float goalY, HashSet<string> blocked)
        {
            var path = new List<int>();
            if (world == null || world.Nodes.Count == 0) return path;
            int start = Nearest(world, startX, startY);
            int goal = Nearest(world, goalX, goalY);
            if (start < 0 || goal < 0) return path;
            if (start == goal)
            {
                path.Add(start);
                return path;
            }

            int n = world.Nodes.Count;
            var came = new int[n];
            var gScore = new float[n];
            var closed = new bool[n];
            for (int i = 0; i < n; i++)
            {
                came[i] = -1;
                gScore[i] = float.PositiveInfinity;
            }
            gScore[start] = 0f;
            var open = new List<int> { start };
            while (open.Count > 0)
            {
                int best = 0;
                float bestF = float.PositiveInfinity;
                for (int i = 0; i < open.Count; i++)
                {
                    int id = open[i];
                    float f = gScore[id] + Dist(world.Nodes[id], world.Nodes[goal]);
                    if (f < bestF)
                    {
                        bestF = f;
                        best = i;
                    }
                }
                int current = open[best];
                open.RemoveAt(best);
                if (current == goal) break;
                if (closed[current]) continue;
                closed[current] = true;
                var edges = world.Edges[current];
                for (int e = 0; e < edges.Count; e++)
                {
                    int next = edges[e].To;
                    if (blocked != null && blocked.Contains(EdgeKey(current, next))) continue;
                    if (closed[next]) continue;
                    float tentative = gScore[current] + edges[e].Cost;
                    if (tentative + 0.0001f < gScore[next])
                    {
                        came[next] = current;
                        gScore[next] = tentative;
                        if (!open.Contains(next)) open.Add(next);
                    }
                }
            }
            if (came[goal] < 0 && start != goal) return path;
            int walk = goal;
            int guard = 0;
            while (walk >= 0 && guard++ < n + 2)
            {
                path.Add(walk);
                if (walk == start) break;
                walk = came[walk];
            }
            path.Reverse();
            if (path.Count == 0 || path[0] != start) path.Clear();
            return path;
        }

        public static string ActionBetween(NavWorld world, int from, int to)
        {
            if (world == null || from < 0 || from >= world.Edges.Count) return "walk";
            var edges = world.Edges[from];
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].To == to) return edges[i].Action;
            }
            return "walk";
        }

        public static bool JumpArcHitsCeiling(float startY, float ceilingY, NavPhysics physics)
        {
            return startY + physics.JumpHeight() > ceilingY + 0.05f && ceilingY - startY < physics.KnightHeight + 0.2f;
        }

        private static void MarkLowCeilings(NavWorld world, IList<NavSample> samples)
        {
            if (samples == null) return;
            for (int i = 0; i < world.Nodes.Count; i++)
            {
                var node = world.Nodes[i];
                for (int s = 0; s < samples.Count; s++)
                {
                    if (!samples[s].LowCeiling) continue;
                    if (Math.Abs(samples[s].X - node.X) <= SampleStep && Math.Abs(samples[s].Y - node.Y) <= HeightJoin)
                    {
                        node.LowCeiling = true;
                        break;
                    }
                }
            }
        }

        private static float FallTime(float drop, NavPhysics physics)
        {
            float g = physics.Gravity > 0.1f ? physics.Gravity : 7.75f;
            if (drop < 0.1f) drop = 0.1f;
            return (float)Math.Sqrt(2f * drop / g) + 0.15f;
        }

        private static void AddNode(NavWorld world, float x, float y, int platform)
        {
            var node = new NavNode { Id = world.Nodes.Count, X = x, Y = y, Platform = platform };
            world.Nodes.Add(node);
            world.Edges.Add(new List<NavEdge>());
        }

        private static void AddEdge(NavWorld world, int from, int to, string action, float cost)
        {
            var edges = world.Edges[from];
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].To == to) return;
            }
            edges.Add(new NavEdge { To = to, Action = action, Cost = cost < 0.05f ? 0.05f : cost });
        }

        private static int Nearest(NavWorld world, float x, float y)
        {
            int best = -1;
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < world.Nodes.Count; i++)
            {
                float dx = world.Nodes[i].X - x;
                float dy = world.Nodes[i].Y - y;
                float dist = dx * dx + dy * dy;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = i;
                }
            }
            return best;
        }

        private static float Dist(NavNode a, NavNode b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static int CompareSampleX(NavSample a, NavSample b)
        {
            int x = a.X.CompareTo(b.X);
            if (x != 0) return x;
            return a.Y.CompareTo(b.Y);
        }
    }
}
