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
        public float BounceVelocity;
        public float BounceTime;

        public static NavPhysics Default()
        {
            return new NavPhysics
            {
                RunSpeed = 9f,
                JumpSpeed = 14f,
                JumpSteps = 15,
                Gravity = 9.81f * 0.79f,
                Dt = 0.02f,
                KnightHeight = 1.45f,
                BounceVelocity = 12f,
                BounceTime = 0.25f
            };
        }

        public float FullJumpHold()
        {
            float dt = Dt > 0.001f ? Dt : 0.02f;
            int steps = JumpSteps > 0 ? JumpSteps : 15;
            float hold = steps * dt;
            float g = Gravity > 0.1f ? Gravity : 47.4f;
            float speed = JumpSpeed > 0.1f ? JumpSpeed : 16.65f;
            // jumpSteps only covers the held launch. The apex is later, when
            // vertical velocity reaches zero, and releasing earlier cuts the jump.
            hold += speed / g;
            if (hold < 0.5f) hold = 0.5f;
            if (hold > 0.7f) hold = 0.7f;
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
            if (rise > 6.2f) rise = 6.2f;
            if (rise < 2.2f) rise = 2.2f;
            return rise;
        }

        public float BounceHeight()
        {
            float g = Gravity > 0.1f ? Gravity : 7.75f;
            float velocity = BounceVelocity > 0.1f ? BounceVelocity : 12f;
            float hold = BounceTime > 0.01f ? BounceTime : 0.25f;
            // HeroController holds vertical velocity at BOUNCE_VELOCITY for BOUNCE_TIME,
            // then gravity takes over. The rise is about a short jump.
            float rise = velocity * hold + (velocity * velocity) / (2f * g);
            if (rise > 4.6f) rise = 4.6f;
            if (rise < 1.6f) rise = 1.6f;
            return rise;
        }

        public float PogoReach()
        {
            float g = Gravity > 0.1f ? Gravity : 7.75f;
            float velocity = BounceVelocity > 0.1f ? BounceVelocity : 12f;
            float hold = BounceTime > 0.01f ? BounceTime : 0.25f;
            float height = BounceHeight();
            float air = hold + velocity / g + (float)Math.Sqrt(2f * height / g);
            float reach = RunSpeed * air + 0.35f;
            if (reach > 9f) reach = 9f;
            if (reach < 2.4f) reach = 2.4f;
            return reach;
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

    internal struct NavSolid
    {
        public float X0;
        public float Y0;
        public float X1;
        public float Y1;
        public bool Box;
    }

    internal struct NavHazard
    {
        public float X0;
        public float Y0;
        public float X1;
        public float Y1;
        public bool Pogo;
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
                    if (Math.Abs(b.X - a.X) > 8.5f || Math.Abs(b.Y - a.Y) > 14f) continue;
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
                    if (dy > 0.35f && dy <= Math.Min(jumpHeight, 5.5f))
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

        public static void KeepReachable(NavWorld world, float startX, float startY)
        {
            if (world == null || world.Nodes.Count == 0) return;
            int start = Nearest(world, startX, startY);
            var seen = new bool[world.Nodes.Count];
            var q = new Queue<int>();
            q.Enqueue(start);
            seen[start] = true;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (var edge in world.Edges[cur])
                {
                    if (seen[edge.To]) continue;
                    seen[edge.To] = true;
                    q.Enqueue(edge.To);
                }
            }
            for (int i = 0; i < world.Edges.Count; i++)
            {
                if (!seen[i]) world.Edges[i].Clear();
                else world.Edges[i].RemoveAll(edge => !seen[edge.To]);
            }
        }

        public static bool StandingClear(float x, float surfaceY, IList<NavSolid> solids)
        {
            var buckets = HashSolids(solids);
            return !BoxHits(x, surfaceY, 0.28f, 1.35f, solids, buckets);
        }

        public static bool IsBoundarySample(float x, float y, float minX, float maxX, float minY, float maxY)
        {
            const float margin = 0.3f;
            if (y <= minY + margin || y >= maxY - margin) return true;
            if (x <= minX + margin || x >= maxX - margin) return true;
            return false;
        }

        public static bool PaceNeedsReplan(float elapsed, float minX, float maxX, bool atGoal)
        {
            return !atGoal && elapsed > 4f && maxX - minX < 2f;
        }

        public static bool OverlapsHazard(float x, float surfaceY, IList<NavHazard> hazards)
        {
            if (hazards == null) return false;
            float left = x - 0.28f;
            float right = x + 0.28f;
            float bottom = surfaceY + 0.02f;
            float top = surfaceY + 1.35f;
            for (int i = 0; i < hazards.Count; i++)
            {
                var hazard = hazards[i];
                float x0 = Math.Min(hazard.X0, hazard.X1);
                float x1 = Math.Max(hazard.X0, hazard.X1);
                float y0 = Math.Min(hazard.Y0, hazard.Y1);
                float y1 = Math.Max(hazard.Y0, hazard.Y1);
                if (right > x0 && left < x1 && top > y0 && bottom < y1) return true;
            }
            return false;
        }

        public static void DropHazardSamples(List<NavSample> samples, IList<NavHazard> hazards)
        {
            if (samples == null || hazards == null) return;
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                if (OverlapsHazard(samples[i].X, samples[i].Y, hazards)) samples.RemoveAt(i);
            }
        }

        public static void AddPogos(NavWorld world, IList<NavHazard> hazards, NavPhysics physics)
        {
            if (world == null || hazards == null || hazards.Count == 0) return;
            float jumpReach = physics.RunSpeed * physics.AirTime(0.4f) + 0.4f;
            if (jumpReach > 8f) jumpReach = 8f;
            float chainReach = physics.PogoReach() * 4f;
            for (int h = 0; h < hazards.Count; h++)
            {
                var hazard = hazards[h];
                if (!hazard.Pogo) continue;
                float x0 = Math.Min(hazard.X0, hazard.X1);
                float x1 = Math.Max(hazard.X0, hazard.X1);
                float top = Math.Max(hazard.Y0, hazard.Y1);
                for (int i = 0; i < world.Nodes.Count; i++)
                {
                    var a = world.Nodes[i];
                    if (a.Y > 20f || a.LowCeiling) continue;
                    bool nearLeft = a.X <= x0 + 0.8f && a.X >= x0 - jumpReach - 1.2f;
                    bool nearRight = a.X >= x1 - 0.8f && a.X <= x1 + jumpReach + 1.2f;
                    if (!nearLeft && !nearRight) continue;
                    if (a.Y + physics.JumpHeight() < top - 0.6f) continue;
                    if (a.Y - top > 5.5f) continue;
                    for (int j = 0; j < world.Nodes.Count; j++)
                    {
                        if (i == j) continue;
                        var b = world.Nodes[j];
                        if (b.Y > 20f) continue;
                        bool crosses = (a.X < x0 + 0.2f && b.X > x1 - 0.2f) || (a.X > x1 - 0.2f && b.X < x0 + 0.2f);
                        if (!crosses) continue;
                        float adx = Math.Abs(b.X - a.X);
                        if (adx < 0.8f || adx > chainReach) continue;
                        if (b.Y - a.Y > 5.5f) continue;
                        if (a.Y - b.Y > 8f) continue;
                        AddEdge(world, i, j, "pogo", adx + 1.4f);
                    }
                }
            }
        }

        public static void PruneHazardArcs(NavWorld world, IList<NavHazard> hazards, NavPhysics physics)
        {
            if (world == null || hazards == null || hazards.Count == 0) return;
            for (int i = 0; i < world.Edges.Count; i++)
            {
                var edges = world.Edges[i];
                for (int e = edges.Count - 1; e >= 0; e--)
                {
                    string action = edges[e].Action;
                    if (action != "jump" && action != "drop" && action != "walk") continue;
                    var a = world.Nodes[i];
                    var b = world.Nodes[edges[e].To];
                    if (ArcHitsHazard(a.X, a.Y, b.X, b.Y, action, hazards, physics)) edges.RemoveAt(e);
                }
            }
        }

        public static bool ArcHitsHazard(float x0, float y0, float x1, float y1, string action, IList<NavHazard> hazards, NavPhysics physics)
        {
            if (hazards == null || hazards.Count == 0) return false;
            float dir = x1 >= x0 ? 1f : -1f;
            float x = x0;
            float y = y0;
            float vx = dir * physics.RunSpeed;
            float vy = action == "jump" ? physics.JumpSpeed : 0f;
            int steps = 0;
            while (steps < 28)
            {
                if (action == "jump" && steps < physics.JumpSteps) vy = physics.JumpSpeed;
                else if (action != "walk") vy -= physics.Gravity * physics.Dt;
                float nx = action == "walk" ? x + dir * Math.Min(0.35f, Math.Abs(x1 - x)) : x + vx * physics.Dt;
                float ny = action == "walk" ? y0 : y + vy * physics.Dt;
                if (OverlapsHazard(nx, ny, hazards)) return true;
                x = nx;
                y = ny;
                steps++;
                if (action == "walk" && Math.Abs(x - x1) < 0.2f) break;
                if (action == "drop" && y <= y1 + 0.05f) break;
                if (action == "jump" && vy < 0f && y <= y1 + 0.08f && Math.Abs(x - x1) < 0.9f) break;
                if (y < Math.Min(y0, y1) - 2f) break;
            }
            return OverlapsHazard(x1, y1, hazards);
        }

        public static List<int> FindPathOrNearest(NavWorld world, float startX, float startY, float goalX, float goalY, HashSet<string> blocked, out bool disconnected)
        {
            disconnected = false;
            var path = FindPath(world, startX, startY, goalX, goalY, blocked);
            if (path.Count > 0) return path;
            disconnected = true;
            if (world == null || world.Nodes.Count == 0) return path;
            int start = Nearest(world, startX, startY);
            int nearest = NearestReachable(world, start, goalX, goalY, blocked);
            if (nearest < 0) return path;
            var node = world.Nodes[nearest];
            return FindPath(world, startX, startY, node.X, node.Y, blocked);
        }

        private static int NearestReachable(NavWorld world, int start, float goalX, float goalY, HashSet<string> blocked)
        {
            if (start < 0) return -1;
            var seen = new bool[world.Nodes.Count];
            var q = new Queue<int>();
            q.Enqueue(start);
            seen[start] = true;
            int best = start;
            float bestDist = float.PositiveInfinity;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                float dx = world.Nodes[cur].X - goalX;
                float dy = world.Nodes[cur].Y - goalY;
                float dist = dx * dx + dy * dy;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = cur;
                }
                foreach (var edge in world.Edges[cur])
                {
                    if (blocked != null && blocked.Contains(EdgeKey(cur, edge.To))) continue;
                    if (seen[edge.To]) continue;
                    seen[edge.To] = true;
                    q.Enqueue(edge.To);
                }
            }
            return best;
        }

        public static void AddBreaks(NavWorld world, IList<float> doorXs)
        {
            if (world == null || doorXs == null) return;
            for (int d = 0; d < doorXs.Count; d++)
            {
                float doorX = doorXs[d];
                int left = -1;
                int right = -1;
                float leftDx = 3f;
                float rightDx = 3f;
                for (int i = 0; i < world.Nodes.Count; i++)
                {
                    var node = world.Nodes[i];
                    if (node.Y > 20f) continue;
                    if (node.X < doorX && doorX - node.X < leftDx)
                    {
                        leftDx = doorX - node.X;
                        left = i;
                    }
                    if (node.X > doorX && node.X - doorX < rightDx)
                    {
                        rightDx = node.X - doorX;
                        right = i;
                    }
                }
                if (left >= 0 && right >= 0 && Math.Abs(world.Nodes[left].Y - world.Nodes[right].Y) <= 1.5f)
                {
                    AddEdge(world, left, right, "break", 4f);
                    AddEdge(world, right, left, "break", 4f);
                }
            }
        }

        public static void PruneBlockedArcs(NavWorld world, IList<NavSolid> solids, NavPhysics physics)
        {
            if (world == null || solids == null) return;
            var buckets = HashSolids(solids);
            for (int i = 0; i < world.Edges.Count; i++)
            {
                var edges = world.Edges[i];
                for (int e = edges.Count - 1; e >= 0; e--)
                {
                    string action = edges[e].Action;
                    if (action != "jump" && action != "drop") continue;
                    var a = world.Nodes[i];
                    var b = world.Nodes[edges[e].To];
                    if (!ArcClear(a.X, a.Y, b.X, b.Y, action, solids, physics, buckets)) edges.RemoveAt(e);
                }
            }
        }

        public static bool ArcClear(float x0, float y0, float x1, float y1, string action, IList<NavSolid> solids, NavPhysics physics)
        {
            return ArcClear(x0, y0, x1, y1, action, solids, physics, HashSolids(solids));
        }

        private static bool ArcClear(float x0, float y0, float x1, float y1, string action, IList<NavSolid> solids, NavPhysics physics, Dictionary<int, List<int>> buckets)
        {
            const float halfW = 0.28f;
            const float height = 1.35f;
            float dir = x1 >= x0 ? 1f : -1f;
            float x = x0;
            float y = y0;
            float vx = dir * physics.RunSpeed;
            float vy = action == "jump" ? physics.JumpSpeed : 0f;
            int steps = 0;
            int maxSteps = 16;
            while (steps < maxSteps)
            {
                if (action == "jump" && steps < physics.JumpSteps) vy = physics.JumpSpeed;
                else vy -= physics.Gravity * physics.Dt;
                float nx = x + vx * physics.Dt;
                float ny = y + vy * physics.Dt;
                if (BoxHits(nx, ny, halfW, height, solids, buckets)) return false;
                x = nx;
                y = ny;
                steps++;
                if (action == "drop" && y <= y1 + 0.05f) break;
                if (action == "jump" && vy < 0f && y <= y1 + 0.08f && Math.Abs(x - x1) < 0.9f) break;
                if (y < Math.Min(y0, y1) - 2f) break;
            }
            return true;
        }

        private static Dictionary<int, List<int>> HashSolids(IList<NavSolid> solids)
        {
            var buckets = new Dictionary<int, List<int>>();
            if (solids == null) return buckets;
            for (int i = 0; i < solids.Count; i++)
            {
                int key = (int)Math.Floor(Math.Min(solids[i].X0, solids[i].X1) / 4f);
                List<int> list;
                if (!buckets.TryGetValue(key, out list))
                {
                    list = new List<int>();
                    buckets[key] = list;
                }
                list.Add(i);
                int key2 = (int)Math.Floor(Math.Max(solids[i].X0, solids[i].X1) / 4f);
                if (key2 != key)
                {
                    if (!buckets.TryGetValue(key2, out list))
                    {
                        list = new List<int>();
                        buckets[key2] = list;
                    }
                    list.Add(i);
                }
            }
            return buckets;
        }

        private static bool BoxHits(float feetX, float feetY, float halfW, float height, IList<NavSolid> solids, Dictionary<int, List<int>> buckets)
        {
            float left = feetX - halfW;
            float right = feetX + halfW;
            float bottom = feetY + 0.05f;
            float top = feetY + height;
            int key = (int)Math.Floor(feetX / 4f);
            for (int k = key - 1; k <= key + 1; k++)
            {
                List<int> list;
                if (buckets == null || !buckets.TryGetValue(k, out list)) continue;
                for (int n = 0; n < list.Count; n++)
                {
                    var solid = solids[list[n]];
                    if (solid.Box)
                    {
                        float sx0 = Math.Min(solid.X0, solid.X1);
                        float sx1 = Math.Max(solid.X0, solid.X1);
                        float sy0 = Math.Min(solid.Y0, solid.Y1);
                        float sy1 = Math.Max(solid.Y0, solid.Y1);
                        if (right > sx0 && left < sx1 && top > sy0 && bottom < sy1) return true;
                    }
                    else if (SegmentHitsBox(solid.X0, solid.Y0, solid.X1, solid.Y1, left, bottom, right, top))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool SegmentHitsBox(float x0, float y0, float x1, float y1, float left, float bottom, float right, float top)
        {
            if (Math.Max(x0, x1) < left || Math.Min(x0, x1) > right || Math.Max(y0, y1) < bottom || Math.Min(y0, y1) > top) return false;
            return true;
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
