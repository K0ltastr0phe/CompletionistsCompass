using System;
using System.Collections.Generic;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Samples layer-8 terrain, classifies ceilings, walls, and ledges, and
    /// follows an A* path built from those surfaces.
    /// </summary>
    internal static class RoomNav
    {
        private const int TerrainMask = (1 << 8) | (1 << 18);
        private static NavWorld _world;
        private static List<NavHazard> _hazards = new List<NavHazard>();
        private static string _scene = "";
        private static string _emptyLog = "";
        private static float _builtAt = -999f;
        private static List<int> _path = new List<int>();
        private static int _pathIndex;
        private static string _followAction = "walk";
        private static Vector3 _plannedGoal;
        private static string _edgeKeyNow = "";
        private static float _edgeStarted;
        private static Vector3 _edgePos;
        public static System.Action<string> FailedEdgeLog;
        public static System.Action<string> EdgeLog;
        private static readonly HashSet<string> FailedEdges = new HashSet<string>();
        private static int _edgeFails;
        private static string _edgeKey = "";

        public static string FollowAction
        {
            get { return _followAction; }
        }

        public static void Invalidate()
        {
            _world = null;
            _path.Clear();
            _pathIndex = 0;
            _scene = "";
        }

        public static float Physics2DGravity()
        {
            try
            {
                var physics = Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics != null)
                {
                    var prop = physics.GetProperty("gravity");
                    if (prop != null)
                    {
                        var gravity = (Vector2)prop.GetValue(null, null);
                        if (Math.Abs(gravity.y) > 1f) return Math.Abs(gravity.y);
                    }
                }
            }
            catch
            {
            }
            return 60f;
        }

        public static NavPhysics ReadPhysics()
        {
            var physics = NavPhysics.Default();
            var hero = HeroController.instance;
            if (hero == null) return physics;
            if (hero.RUN_SPEED > 0.1f) physics.RunSpeed = hero.RUN_SPEED;
            if (hero.JUMP_SPEED > 0.1f) physics.JumpSpeed = hero.JUMP_SPEED;
            if (hero.JUMP_STEPS > 0) physics.JumpSteps = hero.JUMP_STEPS;
            if (hero.BOUNCE_VELOCITY > 0.1f) physics.BounceVelocity = hero.BOUNCE_VELOCITY;
            if (hero.BOUNCE_TIME > 0.01f) physics.BounceTime = hero.BOUNCE_TIME;
            float gravityScale = hero.DEFAULT_GRAVITY > 0.05f ? hero.DEFAULT_GRAVITY : 0.79f;
            physics.Gravity = Physics2DGravity() * gravityScale;
            physics.Dt = Time.fixedDeltaTime > 0.001f ? Time.fixedDeltaTime : 0.02f;
            physics.KnightHeight = 1.45f;
            return physics;
        }

        public static TerrainKind Classify(Vector3 pos, bool towardRight)
        {
            var physics = ReadPhysics();
            Vector2 ceilingPoint;
            string ceilingName;
            bool ceiling = Raycast(pos + Vector3.up * 0.35f, Vector2.up, 1.5f, out ceilingPoint, out ceilingName);
            Vector2 wallPoint;
            string wallName;
            Vector2 ahead = towardRight ? Vector2.right : Vector2.left;
            bool wall = Raycast(pos + Vector3.up * 0.55f, ahead, 1.15f, out wallPoint, out wallName)
                || Raycast(pos + Vector3.up * 1.15f, ahead, 1.15f, out wallPoint, out wallName);
            float wallHeight = 0f;
            if (wall)
            {
                wallHeight = MeasureWallHeight(pos, towardRight);
            }
            Vector3 probe = pos + (towardRight ? Vector3.right : Vector3.left) * 1.1f;
            Vector2 floorPoint;
            string floorName;
            bool floor = Raycast(probe + Vector3.up * 0.4f, Vector2.down, 4.5f, out floorPoint, out floorName);
            return NavGraph.ClassifyHits(ceiling, wall, floor, floor ? floorPoint.y : pos.y, pos.y, wallHeight, physics.JumpHeight());
        }

        public static bool HasTerrainEvidence(Vector3 pos, bool towardRight)
        {
            return Classify(pos, towardRight) != TerrainKind.Clear;
        }

        public static bool CeilingAbove(Vector3 pos)
        {
            Vector2 point;
            string name;
            return Raycast(pos + Vector3.up * 0.35f, Vector2.up, 1.5f, out point, out name);
        }

        public static bool FloorAheadLower(Vector3 pos, bool towardRight)
        {
            Vector3 probe = pos + (towardRight ? Vector3.right : Vector3.left) * 1.2f;
            Vector2 floorPoint;
            string floorName;
            if (!Raycast(probe + Vector3.up * 0.35f, Vector2.down, 5f, out floorPoint, out floorName)) return false;
            return floorPoint.y < pos.y - 1.1f;
        }

        public static bool JumpArcClear(Vector3 from, Vector3 to)
        {
            var physics = ReadPhysics();
            float dir = to.x >= from.x ? 1f : -1f;
            float x = from.x;
            float y = from.y + 0.2f;
            float vx = dir * physics.RunSpeed;
            float vy = physics.JumpSpeed;
            int steps = 0;
            int maxSteps = physics.JumpSteps + 40;
            while (steps < maxSteps)
            {
                if (steps < physics.JumpSteps) vy = physics.JumpSpeed;
                else vy -= physics.Gravity * physics.Dt;
                float nx = x + vx * physics.Dt;
                float ny = y + vy * physics.Dt;
                Vector2 hit;
                string name;
                Vector2 delta = new Vector2(nx - x, ny - y);
                float dist = delta.magnitude;
                if (dist > 0.001f && Raycast(new Vector2(x, y), delta / dist, dist + 0.05f, out hit, out name))
                {
                    return false;
                }
                x = nx;
                y = ny;
                steps++;
                if (vy < 0f && y <= to.y + 0.15f && Math.Abs(x - to.x) < 0.8f) return true;
                if (y < from.y - 6f) break;
            }
            Vector2 land;
            string landName;
            return Raycast(new Vector2(to.x, to.y + 1.2f), Vector2.down, 2.4f, out land, out landName);
        }

        public static void Follow(HeroController hero, Vector3 goal)
        {
            if (hero == null) return;
            EnsureGraph();
            Vector3 pos = hero.transform.position;
            if (_world == null || _world.Nodes.Count == 0)
            {
                SteerFallback(hero, goal);
                return;
            }
            if (_path.Count == 0 || _pathIndex >= _path.Count || (goal - _plannedGoal).sqrMagnitude > 1f)
            {
                bool disconnected;
                _path = NavGraph.FindPathOrNearest(_world, pos.x, FeetY(hero), goal.x, goal.y, FailedEdges, out disconnected);
                _pathIndex = 0;
                _plannedGoal = goal;
                _edgeKeyNow = "";
                if (disconnected && EdgeLog != null)
                {
                    string note = "goal disconnected " + ExplainEmpty(new Vector3(pos.x, FeetY(hero), 0f), goal);
                    if (_path.Count > 0)
                    {
                        var near = _world.Nodes[_path[_path.Count - 1]];
                        note += " fallback " + near.X.ToString("0.00") + "," + near.Y.ToString("0.00");
                    }
                    if (note != _emptyLog)
                    {
                        EdgeLog(note);
                        _emptyLog = note;
                    }
                }
                else if (!disconnected) _emptyLog = "";
            }
            if (_path.Count == 0)
            {
                if (EdgeLog != null)
                {
                    string note = "empty path " + ExplainEmpty(new Vector3(pos.x, FeetY(hero), 0f), goal);
                    if (note != _emptyLog)
                    {
                        EdgeLog(note);
                        _emptyLog = note;
                    }
                }
                SteerFallback(hero, NearestReachablePoint(hero, goal));
                return;
            }
            float feet = FeetY(hero);
            if (_pathIndex < _path.Count - 1)
            {
                var here = _world.Nodes[_path[_pathIndex]];
                if (hero.cState.onGround && Math.Abs(pos.x - here.X) < 0.35f && Math.Abs(feet - here.Y) <= 0.25f)
                {
                    LogEdge("success", hero, new Vector3(here.X, here.Y, 0f), _followAction);
                    _pathIndex++;
                }
            }
            int nextId = _path[Math.Min(_pathIndex, _path.Count - 1)];
            var next = _world.Nodes[nextId];
            int prevId = _pathIndex > 0 ? _path[_pathIndex - 1] : nextId;
            _followAction = _pathIndex > 0 ? NavGraph.ActionBetween(_world, prevId, nextId) : "walk";
            var waypoint = new Vector3(next.X, next.Y, 0f);
            if (_edgeKeyNow != NavGraph.EdgeKey(prevId, nextId))
            {
                _edgeKeyNow = NavGraph.EdgeKey(prevId, nextId);
                _edgeStarted = Time.realtimeSinceStartup;
                _edgePos = pos;
                DriveEdge(hero, waypoint, _followAction);
                LogEdge("start", hero, waypoint, _followAction);
                return;
            }
            else if (Time.realtimeSinceStartup - _edgeStarted > (_followAction == "pogo" ? 4.5f : 2f) && (pos - _edgePos).sqrMagnitude < 0.04f)
            {
                FailedEdges.Add(_edgeKeyNow);
                if (FailedEdgeLog != null) FailedEdgeLog(_edgeKeyNow + " at " + pos.x.ToString("0.00") + "," + pos.y.ToString("0.00"));
                LogEdge("fail", hero, waypoint, _followAction);
                _path.Clear();
                _pathIndex = 0;
                _edgeKeyNow = "";
                return;
            }
            DriveEdge(hero, waypoint, _followAction);
        }

        public static void EnsureGraph()
        {
            string scene = GameManager.instance != null ? GameManager.instance.sceneName : "";
            if (_world != null && scene == _scene) return;
            Rebuild();
        }

        public static void Rebuild()
        {
            _scene = GameManager.instance != null ? GameManager.instance.sceneName : "";
            _builtAt = Time.realtimeSinceStartup;
            var samples = SampleFloors();
            SampleColliderSurfaces(samples);
            var solids = CollectSolids();
            _hazards = CollectHazards();
            NavGraph.DropHazardSamples(samples, _hazards);
            DropBoundaryAndUnderside(samples);
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                if (!NavGraph.StandingClear(samples[i].X, samples[i].Y, solids)) samples.RemoveAt(i);
            }
            var physics = ReadPhysics();
            var platforms = NavGraph.Merge(samples);
            _world = NavGraph.Build(platforms, physics, samples);
            NavGraph.PruneBlockedArcs(_world, solids, physics);
            NavGraph.PruneHazardArcs(_world, _hazards, physics);
            NavGraph.AddBreaks(_world, CollectDoorXs());
            NavGraph.AddPogos(_world, _hazards, physics);
            var hero = HeroController.instance;
            if (hero != null) NavGraph.KeepReachable(_world, hero.transform.position.x, FeetY(hero));
            _path.Clear();
            _pathIndex = 0;
        }

        public static void Repath()
        {
            _path.Clear();
            _pathIndex = 0;
            _edgeKeyNow = "";
        }

        public static void FailCurrentEdgeNow()
        {
            if (_world == null || _path.Count < 2)
            {
                Repath();
                return;
            }
            int from = _path[Math.Min(_pathIndex, _path.Count - 2)];
            int to = _path[Math.Min(_pathIndex + 1, _path.Count - 1)];
            string key = NavGraph.EdgeKey(from, to);
            FailedEdges.Add(key);
            if (FailedEdgeLog != null) FailedEdgeLog(key);
            _path.Clear();
            _pathIndex = 0;
            _edgeKeyNow = "";
        }

        public static string CurrentNodeKey(HeroController hero)
        {
            if (_world != null && _path.Count > 0)
            {
                int id = _path[Math.Min(_pathIndex, _path.Count - 1)];
                if (id >= 0 && id < _world.Nodes.Count) return "n" + id;
            }
            if (hero == null) return "";
            return hero.transform.position.x.ToString("0") + "," + FeetY(hero).ToString("0");
        }

        public static void FailCurrentEdge()
        {
            if (_world == null || _path.Count < 2) return;
            int from = _path[Math.Min(_pathIndex, _path.Count - 2)];
            int to = _path[Math.Min(_pathIndex + 1, _path.Count - 1)];
            string key = NavGraph.EdgeKey(from, to);
            if (key == _edgeKey) _edgeFails++;
            else
            {
                _edgeKey = key;
                _edgeFails = 1;
            }
            if (_edgeFails >= 2)
            {
                FailedEdges.Add(key);
                if (FailedEdgeLog != null) FailedEdgeLog(key);
            }
            _path.Clear();
            _pathIndex = 0;
        }

        public static string DescribePath(Vector3 from, Vector3 goal)
        {
            EnsureGraph();
            if (_world == null) return "";
            bool disconnected;
            var path = NavGraph.FindPathOrNearest(_world, from.x, from.y, goal.x, goal.y, FailedEdges, out disconnected);
            var parts = new List<string>();
            for (int i = 0; i < path.Count; i++)
            {
                var node = _world.Nodes[path[i]];
                parts.Add(node.X.ToString("0.00") + "," + node.Y.ToString("0.00"));
            }
            return string.Join(" ", parts.ToArray());
        }

        public static void WriteGraph(Newtonsoft.Json.Linq.JObject room)
        {
            WriteGraph(room, Vector3.zero);
        }

        public static void WriteGraph(Newtonsoft.Json.Linq.JObject room, Vector3 near)
        {
            if (room == null || _world == null) return;
            var nodes = new Newtonsoft.Json.Linq.JArray();
            var path = new Newtonsoft.Json.Linq.JArray();
            for (int i = 0; i < _path.Count; i++)
            {
                var node = _world.Nodes[_path[i]];
                path.Add(new Newtonsoft.Json.Linq.JObject { ["x"] = node.X, ["y"] = node.Y });
            }
            for (int i = 0; i < _world.Nodes.Count; i++)
            {
                var node = _world.Nodes[i];
                float dx = node.X - near.x;
                float dy = node.Y - near.y;
                if (dx * dx + dy * dy > 100f) continue;
                nodes.Add(new Newtonsoft.Json.Linq.JObject { ["x"] = node.X, ["y"] = node.Y, ["lowCeiling"] = node.LowCeiling });
            }
            var failed = new Newtonsoft.Json.Linq.JArray();
            foreach (var edge in FailedEdges) failed.Add(edge);
            room["navPath"] = path;
            room["navNodes"] = nodes;
            room["failedEdges"] = failed;
        }

        public static int NodeCount
        {
            get { return _world != null ? _world.Nodes.Count : 0; }
        }

        private static bool NeedsRepath(Vector3 pos, Vector3 goal)
        {
            if (_path.Count == 0 || _world == null) return true;
            var end = _world.Nodes[_path[_path.Count - 1]];
            float dx = end.X - goal.x;
            float dy = end.Y - goal.y;
            return dx * dx + dy * dy > 4f;
        }

        private static void DropBoundaryAndUnderside(List<NavSample> samples)
        {
            if (samples == null) return;
            float minX = 0f;
            float minY = 0f;
            float maxX = 0f;
            float maxY = 0f;
            var gm = GameManager.instance;
            if (gm != null && gm.sceneWidth > 1f && gm.sceneHeight > 1f)
            {
                maxX = gm.sceneWidth;
                maxY = gm.sceneHeight;
            }
            else if (!SceneBounds(out minX, out maxX, out minY, out maxY))
            {
                return;
            }
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                var sample = samples[i];
                if (NavGraph.IsBoundarySample(sample.X, sample.Y, minX, maxX, minY, maxY) || Underside(sample.X, sample.Y))
                {
                    samples.RemoveAt(i);
                }
            }
        }

        private static bool Underside(float x, float y)
        {
            Vector2 hit;
            string name;
            // A walkable floor has open space above it. A hit immediately above the
            // sample means this point is the underside or the inside of terrain.
            return Raycast(new Vector3(x, y + 0.04f, 0f), Vector2.up, 0.28f, out hit, out name);
        }

        private static List<NavSample> SampleFloors()
        {
            var samples = new List<NavSample>();
            float minX, maxX, minY, maxY;
            if (!SceneBounds(out minX, out maxX, out minY, out maxY)) return samples;
            var physics = ReadPhysics();
            float step = NavGraph.SampleStep;
            for (float x = minX; x <= maxX; x += step)
            {
                float cursor = maxY + 1.5f;
                float ceilingBottom = cursor;
                int guard = 0;
                while (cursor > minY - 1f && guard++ < 24)
                {
                    Vector2 hit;
                    string name;
                    float bottom;
                    if (!RaycastDown(new Vector2(x, cursor), cursor - (minY - 2f), out hit, out name, out bottom)) break;
                    float headroom = ceilingBottom - hit.y;
                    if (headroom >= physics.KnightHeight && !HazardNamed(name))
                    {
                        samples.Add(new NavSample { X = x, Y = hit.y });
                    }
                    ceilingBottom = bottom;
                    cursor = bottom - 0.06f;
                }
            }
            return samples;
        }

        private static List<NavSolid> CollectSolids()
        {
            var solids = new List<NavSolid>();
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return solids;
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy || !IsTerrainObject(item.gameObject) || IsBreakableSolid(item)) continue;
                foreach (var component in item.GetComponents<Component>())
                {
                    if (component == null) continue;
                    string type = component.GetType().Name;
                    if (type.IndexOf("EdgeCollider2D", StringComparison.Ordinal) >= 0 || type.IndexOf("PolygonCollider2D", StringComparison.Ordinal) >= 0)
                    {
                        var points = component.GetType().GetProperty("points").GetValue(component, null) as Vector2[];
                        if (points == null) continue;
                        for (int i = 1; i < points.Length; i++)
                        {
                            Vector3 a = item.TransformPoint(points[i - 1]);
                            Vector3 b = item.TransformPoint(points[i]);
                            solids.Add(new NavSolid { X0 = a.x, Y0 = a.y, X1 = b.x, Y1 = b.y, Box = false });
                        }
                    }
                    else if (type.IndexOf("BoxCollider2D", StringComparison.Ordinal) >= 0 || type.IndexOf("Collider2D", StringComparison.Ordinal) >= 0)
                    {
                        var trigger = component.GetType().GetProperty("isTrigger");
                        if (trigger != null && (bool)trigger.GetValue(component, null)) continue;
                        var boundsProp = component.GetType().GetProperty("bounds");
                        if (boundsProp == null) continue;
                        var bounds = (Bounds)boundsProp.GetValue(component, null);
                        if (bounds.size.x > 40f || bounds.size.y > 40f) continue;
                        solids.Add(new NavSolid { X0 = bounds.min.x, Y0 = bounds.min.y, X1 = bounds.max.x, Y1 = bounds.max.y, Box = true });
                    }
                }
            }
            return solids;
        }

        private static List<float> CollectDoorXs()
        {
            var doors = new List<float>();
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return doors;
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                if (!IsBreakableSolid(item)) continue;
                if (item.name.IndexOf("Hero_Solid", StringComparison.OrdinalIgnoreCase) >= 0 || item.name.IndexOf("Tute Door", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    doors.Add(item.position.x);
                }
            }
            return doors;
        }

        public static bool IsBreakableSolid(Transform item)
        {
            var walk = item;
            while (walk != null)
            {
                string name = walk.name ?? "";
                if (name.IndexOf("Tute Door", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (name.IndexOf("Hero_Solid", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (name.IndexOf("Breakable", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                walk = walk.parent;
            }
            return false;
        }

        public static string ExplainEmpty(Vector3 from, Vector3 goal)
        {
            if (_world == null || _world.Nodes.Count == 0) return "no graph";
            int start = 0;
            int goalNode = 0;
            float bestS = float.MaxValue;
            float bestG = float.MaxValue;
            for (int i = 0; i < _world.Nodes.Count; i++)
            {
                float ds = (_world.Nodes[i].X - from.x) * (_world.Nodes[i].X - from.x) + (_world.Nodes[i].Y - from.y) * (_world.Nodes[i].Y - from.y);
                float dg = (_world.Nodes[i].X - goal.x) * (_world.Nodes[i].X - goal.x) + (_world.Nodes[i].Y - goal.y) * (_world.Nodes[i].Y - goal.y);
                if (ds < bestS) { bestS = ds; start = i; }
                if (dg < bestG) { bestG = dg; goalNode = i; }
            }
            var seen = new bool[_world.Nodes.Count];
            var q = new Queue<int>();
            q.Enqueue(start);
            seen[start] = true;
            int nearest = start;
            float nearestD = float.MaxValue;
            int reached = 0;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                reached++;
                float dx = _world.Nodes[cur].X - goal.x;
                float dy = _world.Nodes[cur].Y - goal.y;
                float d = dx * dx + dy * dy;
                if (d < nearestD) { nearestD = d; nearest = cur; }
                foreach (var edge in _world.Edges[cur])
                {
                    if (seen[edge.To]) continue;
                    seen[edge.To] = true;
                    q.Enqueue(edge.To);
                }
            }
            var s = _world.Nodes[start];
            var g = _world.Nodes[goalNode];
            var n = _world.Nodes[nearest];
            return "start " + s.X.ToString("0.00") + "," + s.Y.ToString("0.00")
                + " goal " + g.X.ToString("0.00") + "," + g.Y.ToString("0.00")
                + " reached " + reached + "/" + _world.Nodes.Count
                + " nearest " + n.X.ToString("0.00") + "," + n.Y.ToString("0.00")
                + (seen[goalNode] ? " connected" : " disconnected");
        }

        private static void SampleColliderSurfaces(List<NavSample> samples)
        {
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return;
            var physics = ReadPhysics();
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy || !IsTerrainObject(item.gameObject)) continue;
                foreach (var component in item.GetComponents<Component>())
                {
                    if (component == null) continue;
                    string type = component.GetType().Name;
                    if (type.IndexOf("EdgeCollider2D", StringComparison.Ordinal) < 0 && type.IndexOf("PolygonCollider2D", StringComparison.Ordinal) < 0) continue;
                    var pointsProp = component.GetType().GetProperty("points");
                    if (pointsProp == null) continue;
                    var points = pointsProp.GetValue(component, null) as Vector2[];
                    if (points == null || points.Length < 2) continue;
                    for (int i = 1; i < points.Length; i++)
                    {
                        Vector3 a = item.TransformPoint(points[i - 1]);
                        Vector3 b = item.TransformPoint(points[i]);
                        if (Math.Abs(a.y - b.y) > 0.55f) continue;
                        float x0 = Math.Min(a.x, b.x);
                        float x1 = Math.Max(a.x, b.x);
                        float y = (a.y + b.y) * 0.5f;
                        for (float x = x0; x <= x1 + 0.01f; x += NavGraph.SampleStep)
                        {
                            Vector2 hit;
                            string name;
                            bool ceiling = Raycast(new Vector3(x, y + 0.2f, 0f), Vector2.up, physics.KnightHeight, out hit, out name);
                            if (HazardNamed(item.name)) continue;
                            if (ceiling) samples.Add(new NavSample { X = x, Y = y, LowCeiling = true });
                            else samples.Add(new NavSample { X = x, Y = y });
                        }
                    }
                }
            }
        }

        private static bool SceneBounds(out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = float.PositiveInfinity;
            maxX = float.NegativeInfinity;
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return false;
            bool any = false;
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy || !IsTerrainObject(item.gameObject)) continue;
                Bounds bounds;
                if (!TryBounds(item.gameObject, out bounds)) continue;
                any = true;
                if (bounds.min.x < minX) minX = bounds.min.x;
                if (bounds.max.x > maxX) maxX = bounds.max.x;
                if (bounds.min.y < minY) minY = bounds.min.y;
                if (bounds.max.y > maxY) maxY = bounds.max.y;
            }
            if (!any) return false;
            var gm = GameManager.instance;
            if (gm != null && gm.sceneWidth > 1f && gm.sceneHeight > 1f)
            {
                if (minX < 0f) minX = 0f;
                if (minY < 0f) minY = 0f;
                if (maxX > gm.sceneWidth) maxX = gm.sceneWidth;
                if (maxY > gm.sceneHeight) maxY = gm.sceneHeight;
            }
            minX -= 0.5f;
            maxX += 0.5f;
            return maxX > minX && maxY > minY;
        }

        private static float MeasureWallHeight(Vector3 pos, bool towardRight)
        {
            float dir = towardRight ? 1f : -1f;
            float height = 0f;
            for (float y = 0.3f; y <= 6f; y += 0.35f)
            {
                Vector2 hit;
                string name;
                if (Raycast(pos + new Vector3(0f, y, 0f), towardRight ? Vector2.right : Vector2.left, 1.2f, out hit, out name))
                {
                    height = y;
                }
                else if (height > 0f) break;
            }
            return height;
        }

        private static void DriveEdge(HeroController hero, Vector3 waypoint, string action)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null || hero == null) return;
            var actions = handler.inputActions;
            Vector3 pos = hero.transform.position;
            bool inBand = Math.Abs(waypoint.x - pos.x) < 0.35f;
            bool right = !inBand && waypoint.x > pos.x;
            bool left = !inBand && waypoint.x < pos.x;
            bool ceiling = CeilingAbove(pos);
            _heldRight = right;
            _heldLeft = left;
            Hold(actions.right, right);
            Hold(actions.left, left);
            Hold(actions.attack, false);
            Hold(actions.down, false);
            if (action == "jump")
            {
                if (hero.cState.onGround) BeginHoldJump();
                bool jumpHeld = Time.realtimeSinceStartup < _jumpHoldUntil || !hero.cState.onGround;
                Hold(actions.jump, jumpHeld);
                if (EdgeLog != null && jumpHeld != _jumpWasHeld)
                {
                    EdgeLog((jumpHeld ? "jump press " : "jump release ") + Time.realtimeSinceStartup.ToString("0.00"));
                    _jumpWasHeld = jumpHeld;
                }
            }
            else if (action == "break")
            {
                Hold(actions.jump, false);
                if (Math.Abs(waypoint.x - pos.x) <= 1.2f) Hold(actions.attack, (Time.frameCount / 4) % 2 == 0);
            }
            else if (action == "pogo")
            {
                DrivePogo(hero, actions, waypoint);
            }
            else if (action == "drop")
            {
                Hold(actions.jump, false);
                if (!hero.cState.onGround) Hold(actions.down, waypoint.y < pos.y - 0.4f);
            }
            else
            {
                Hold(actions.jump, false);
            }
            if (right && !hero.cState.facingRight) hero.FaceRight();
            if (left && hero.cState.facingRight) hero.FaceLeft();
        }

        private static float _jumpHoldUntil;
        private static bool _jumpWasHeld;
        private static bool _heldRight;
        private static bool _heldLeft;

        public static float FeetY(HeroController hero)
        {
            if (hero == null) return 0f;
            foreach (var component in hero.GetComponents<Component>())
            {
                if (component == null) continue;
                if (component.GetType().Name.IndexOf("Collider2D", StringComparison.Ordinal) < 0) continue;
                var boundsProp = component.GetType().GetProperty("bounds");
                if (boundsProp == null) continue;
                var bounds = (Bounds)boundsProp.GetValue(component, null);
                return bounds.min.y;
            }
            return hero.transform.position.y - 1.4f;
        }

        public static string ProbeRight(HeroController hero)
        {
            if (hero == null) return "";
            float feet = FeetY(hero);
            float[] heights = { feet + 0.15f, feet + 0.7f, feet + 1.35f };
            string[] labels = { "feet", "mid", "head" };
            Vector2[] dirs = { Vector2.right, new Vector2(1f, 0.6f).normalized, new Vector2(1f, -0.6f).normalized };
            string[] dirNames = { "right", "up-right", "down-right" };
            var parts = new List<string>();
            for (int h = 0; h < heights.Length; h++)
            {
                for (int d = 0; d < dirs.Length; d++)
                {
                    Vector2 point;
                    string name;
                    int layer;
                    if (RaycastAny(new Vector2(hero.transform.position.x, heights[h]), dirs[d], 2.2f, out point, out name, out layer))
                    {
                        parts.Add(labels[h] + "/" + dirNames[d] + "=" + name + " L" + layer + " @" + point.x.ToString("0.00") + "," + point.y.ToString("0.00"));
                    }
                    else parts.Add(labels[h] + "/" + dirNames[d] + "=none");
                }
            }
            return string.Join("; ", parts.ToArray());
        }

        private static void BeginHoldJump()
        {
            _jumpHoldUntil = Time.realtimeSinceStartup + ReadPhysics().FullJumpHold();
            var handler = InputHandler.Instance;
            if (handler != null && handler.inputActions != null)
                TestInput.BeginFullJump(handler.inputActions.jump, ReadPhysics().FullJumpHold());
        }

        private static void LogEdge(string phase, HeroController hero, Vector3 waypoint, string action)
        {
            if (EdgeLog == null || hero == null) return;
            float vx = 0f;
            float vy = 0f;
            try
            {
                var body = hero.gameObject.GetComponent("Rigidbody2D");
                if (body != null)
                {
                    var vel = (Vector2)body.GetType().GetProperty("velocity").GetValue(body, null);
                    vx = vel.x;
                    vy = vel.y;
                }
            }
            catch
            {
            }
            EdgeLog("edge " + phase + " " + action
                + " at " + hero.transform.position.x.ToString("0.00") + "," + hero.transform.position.y.ToString("0.00")
                + " -> " + waypoint.x.ToString("0.00") + "," + waypoint.y.ToString("0.00")
                + " move_input=" + hero.move_input.ToString("0.00")
                + " vel=" + vx.ToString("0.00") + "," + vy.ToString("0.00")
                + " feet=" + FeetY(hero).ToString("0.00")
                + " right=" + _heldRight
                + " left=" + _heldLeft);
        }

        private static void SteerAlong(HeroController hero, Vector3 waypoint, string action)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            var actions = handler.inputActions;
            Vector3 pos = hero.transform.position;
            bool ceiling = CeilingAbove(pos);
            bool right = waypoint.x > pos.x + 0.25f;
            bool left = waypoint.x < pos.x - 0.25f;
            bool jump = action == "jump" || waypoint.y > pos.y + 0.7f;
            bool drop = action == "drop" || waypoint.y < pos.y - 1.3f;
            if (ceiling && jump) jump = false;
            Hold(actions.right, right);
            Hold(actions.left, left);
            Hold(actions.down, drop && !hero.cState.onGround);
            Hold(actions.jump, jump && !ceiling);
            Hold(actions.attack, drop && !hero.cState.onGround && (Time.frameCount / 5) % 2 == 0);
            if (right) Face(hero, 1f);
            if (left) Face(hero, -1f);
        }

        public static bool HazardAhead(Vector3 pos, bool towardRight)
        {
            if (_hazards == null) return false;
            float x = pos.x + (towardRight ? 1.2f : -1.2f);
            return NavGraph.OverlapsHazard(x, pos.y - 1.4f, _hazards) || NavGraph.OverlapsHazard(pos.x, pos.y - 1.4f, _hazards);
        }

        private static Vector3 NearestReachablePoint(HeroController hero, Vector3 goal)
        {
            if (_world == null || hero == null) return goal;
            bool disconnected;
            var path = NavGraph.FindPathOrNearest(_world, hero.transform.position.x, FeetY(hero), goal.x, goal.y, FailedEdges, out disconnected);
            if (path.Count == 0) return goal;
            var node = _world.Nodes[path[path.Count - 1]];
            return new Vector3(node.X, node.Y, 0f);
        }

        private static void DrivePogo(HeroController hero, HeroActions actions, Vector3 waypoint)
        {
            if (hero == null || actions == null) return;
            Vector3 pos = hero.transform.position;
            float feet = FeetY(hero);
            float vy = ReadVelocityY(hero);
            bool right = waypoint.x > pos.x + 0.15f;
            bool left = waypoint.x < pos.x - 0.15f;
            Hold(actions.right, right);
            Hold(actions.left, left);
            if (hero.cState.onGround)
            {
                BeginHoldJump();
                Hold(actions.jump, true);
                Hold(actions.down, false);
                Hold(actions.attack, false);
                return;
            }
            Hold(actions.jump, Time.realtimeSinceStartup < _jumpHoldUntil);
            bool slash = !hero.cState.bouncing && vy < 1.2f && (HazardInDownslash(pos.x, feet) || HazardBelow(pos.x, feet));
            Hold(actions.down, slash || vy < 0f);
            Hold(actions.attack, slash && (Time.frameCount / 3) % 2 == 0);
            if (slash && EdgeLog != null && Time.frameCount % 12 == 0)
            {
                EdgeLog("pogo slash at " + pos.x.ToString("0.00") + "," + feet.ToString("0.00") + " vy=" + vy.ToString("0.00"));
            }
        }

        private static bool HazardInDownslash(float x, float feet)
        {
            if (_hazards == null) return false;
            for (int i = 0; i < _hazards.Count; i++)
            {
                var hazard = _hazards[i];
                if (!hazard.Pogo) continue;
                float x0 = Math.Min(hazard.X0, hazard.X1) - 0.35f;
                float x1 = Math.Max(hazard.X0, hazard.X1) + 0.35f;
                float top = Math.Max(hazard.Y0, hazard.Y1);
                if (x < x0 || x > x1) continue;
                // DownSlash reaches about 1.6 units below the feet.
                if (feet >= top - 0.15f && feet <= top + 1.7f) return true;
            }
            return false;
        }

        private static bool HazardBelow(float x, float feet)
        {
            if (_hazards == null) return false;
            for (int i = 0; i < _hazards.Count; i++)
            {
                var hazard = _hazards[i];
                if (!hazard.Pogo) continue;
                float x0 = Math.Min(hazard.X0, hazard.X1);
                float x1 = Math.Max(hazard.X0, hazard.X1);
                float top = Math.Max(hazard.Y0, hazard.Y1);
                if (x < x0 - 0.2f || x > x1 + 0.2f) continue;
                if (feet > top && feet < top + 3.4f) return true;
            }
            return false;
        }

        private static float ReadVelocityY(HeroController hero)
        {
            try
            {
                var body = hero.gameObject.GetComponent("Rigidbody2D");
                if (body == null) return 0f;
                var vel = (Vector2)body.GetType().GetProperty("velocity").GetValue(body, null);
                return vel.y;
            }
            catch
            {
                return 0f;
            }
        }

        private static List<NavHazard> CollectHazards()
        {
            var hazards = new List<NavHazard>();
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return hazards;
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                bool pogo;
                if (!IsHazardObject(item.gameObject, out pogo)) continue;
                Bounds bounds;
                if (!TryHazardBounds(item.gameObject, out bounds)) continue;
                if (bounds.size.x > 40f || bounds.size.y > 30f) continue;
                hazards.Add(new NavHazard
                {
                    X0 = bounds.min.x,
                    Y0 = bounds.min.y,
                    X1 = bounds.max.x,
                    Y1 = bounds.max.y,
                    Pogo = pogo
                });
            }
            return hazards;
        }

        private static bool IsHazardObject(GameObject go, out bool pogo)
        {
            pogo = false;
            if (go == null) return false;
            var damage = go.GetComponent<DamageHero>();
            if (damage != null && damage.hazardType == (int)GlobalEnums.HazardType.SPIKES)
            {
                pogo = true;
                return true;
            }
            if (damage != null && (damage.hazardType == (int)GlobalEnums.HazardType.ACID || damage.hazardType == (int)GlobalEnums.HazardType.LAVA || damage.hazardType == (int)GlobalEnums.HazardType.PIT))
            {
                return true;
            }
            string layer = "";
            try { layer = LayerMask.LayerToName(go.layer) ?? ""; } catch { layer = ""; }
            string tag = "";
            try { tag = go.tag ?? ""; } catch { tag = ""; }
            if (HazardNamed(layer) || HazardNamed(tag) || HazardNamed(go.name))
            {
                pogo = HazardNamed(go.name) || HazardNamed(layer) || HazardNamed(tag);
                if (go.name.IndexOf("Acid", StringComparison.OrdinalIgnoreCase) >= 0) pogo = false;
                return true;
            }
            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) continue;
                string type = component.GetType().Name;
                if (type.IndexOf("TinkEffect", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pogo = true;
                    return true;
                }
            }
            return false;
        }

        private static bool HazardNamed(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Spike", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Hazard", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Tink", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryHazardBounds(GameObject go, out Bounds bounds)
        {
            bounds = new Bounds(go.transform.position, Vector3.zero);
            bool any = false;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) continue;
                if (component.GetType().Name.IndexOf("Collider2D", StringComparison.Ordinal) < 0) continue;
                var enabled = component.GetType().GetProperty("enabled");
                if (enabled != null && !(bool)enabled.GetValue(component, null)) continue;
                var boundsProp = component.GetType().GetProperty("bounds");
                if (boundsProp == null) continue;
                var next = (Bounds)boundsProp.GetValue(component, null);
                if (!any) bounds = next;
                else bounds.Encapsulate(next);
                any = true;
            }
            return any;
        }

        private static void SteerFallback(HeroController hero, Vector3 goal)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            var actions = handler.inputActions;
            Vector3 pos = hero.transform.position;
            bool towardRight = goal.x >= pos.x;
            var kind = Classify(pos, towardRight);
            Hold(actions.attack, false);
            Hold(actions.down, false);
            if (kind == TerrainKind.Ceiling)
            {
                Hold(actions.right, !towardRight);
                Hold(actions.left, towardRight);
                Hold(actions.jump, false);
                return;
            }
            if (kind == TerrainKind.Ledge && FloorAheadLower(pos, towardRight))
            {
                Hold(actions.right, towardRight);
                Hold(actions.left, !towardRight);
                Hold(actions.jump, JumpArcClear(pos, goal));
                return;
            }
            bool jump = goal.y > pos.y + 0.8f || kind == TerrainKind.Wall;
            if (CeilingAbove(pos)) jump = false;
            Hold(actions.right, towardRight && Math.Abs(goal.x - pos.x) > 0.25f);
            Hold(actions.left, !towardRight && Math.Abs(goal.x - pos.x) > 0.25f);
            Hold(actions.jump, jump);
        }

        private static void Face(HeroController hero, float dx)
        {
            if (hero == null || hero.cState == null) return;
            if (dx > 0.15f && !hero.cState.facingRight) hero.FaceRight();
            if (dx < -0.15f && hero.cState.facingRight) hero.FaceLeft();
        }

        private static void Hold(InControl.PlayerAction action, bool pressed)
        {
            TestInput.Hold(action, pressed);
        }

        private static bool RaycastAny(Vector2 origin, Vector2 direction, float distance, out Vector2 point, out string name, out int layer)
        {
            point = origin;
            name = "";
            layer = -1;
            try
            {
                var physics = Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return false;
                var method = physics.GetMethod("Raycast", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return false;
                object hit = method.Invoke(null, new object[] { origin, direction, distance });
                if (hit == null) return false;
                var collider = hit.GetType().GetProperty("collider").GetValue(hit, null);
                if (collider == null) return false;
                var trigger = collider.GetType().GetProperty("isTrigger");
                if (trigger != null && (bool)trigger.GetValue(collider, null)) return false;
                point = (Vector2)hit.GetType().GetProperty("point").GetValue(hit, null);
                var go = collider.GetType().GetProperty("gameObject").GetValue(collider, null) as GameObject;
                if (go != null)
                {
                    name = go.name;
                    layer = go.layer;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool Raycast(Vector3 origin, Vector2 direction, float distance, out Vector2 point, out string name)
        {
            point = origin;
            name = "";
            object hit;
            if (!InvokeRaycast(origin, direction, distance, out hit)) return false;
            return ReadHit(hit, out point, out name);
        }

        private static bool RaycastDown(Vector2 origin, float distance, out Vector2 point, out string name, out float bottom)
        {
            point = origin;
            name = "";
            bottom = origin.y;
            object hit;
            if (!InvokeRaycast(origin, Vector2.down, distance, out hit)) return false;
            if (!ReadHit(hit, out point, out name)) return false;
            bottom = point.y;
            try
            {
                var collider = hit.GetType().GetProperty("collider").GetValue(hit, null);
                if (collider != null)
                {
                    var bounds = collider.GetType().GetProperty("bounds").GetValue(collider, null);
                    var min = (Vector3)bounds.GetType().GetProperty("min").GetValue(bounds, null);
                    bottom = min.y;
                }
            }
            catch
            {
            }
            return true;
        }

        private static bool InvokeRaycast(Vector2 origin, Vector2 direction, float distance, out object hit)
        {
            hit = null;
            try
            {
                var physics = Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return false;
                var method = physics.GetMethod("Raycast", new[] { typeof(Vector2), typeof(Vector2), typeof(float), typeof(int) });
                if (method == null) return false;
                hit = method.Invoke(null, new object[] { origin, direction, distance, TerrainMask });
                Vector2 ignored;
                string ignoredName;
                if (ReadHit(hit, out ignored, out ignoredName)) return true;
                var any = physics.GetMethod("Raycast", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (any == null) return hit != null;
                hit = any.Invoke(null, new object[] { origin, direction, distance });
                return hit != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool ReadHit(object hit, out Vector2 point, out string name)
        {
            point = Vector2.zero;
            name = "";
            if (hit == null) return false;
            var colliderProp = hit.GetType().GetProperty("collider");
            if (colliderProp == null) return false;
            var collider = colliderProp.GetValue(hit, null);
            if (collider == null) return false;
            var trigger = collider.GetType().GetProperty("isTrigger");
            if (trigger != null && (bool)trigger.GetValue(collider, null)) return false;
            GameObject go = null;
            try
            {
                go = collider.GetType().GetProperty("gameObject").GetValue(collider, null) as GameObject;
            }
            catch
            {
            }
            if (go != null && !IsTerrainObject(go) && !IsTerrainCollider(collider)) return false;
            point = (Vector2)hit.GetType().GetProperty("point").GetValue(hit, null);
            if (go != null) name = go.name;
            return true;
        }

        public static bool IsTerrainObject(GameObject go)
        {
            if (go == null) return false;
            if (go.layer == 8 || go.layer == 18) return true;
            foreach (var component in go.GetComponents<Component>())
            {
                if (IsTerrainCollider(component)) return true;
            }
            return false;
        }

        private static bool IsTerrainCollider(object component)
        {
            if (component == null) return false;
            string type = component.GetType().Name;
            return type.IndexOf("TilemapCollider2D", StringComparison.Ordinal) >= 0
                || type.IndexOf("CompositeCollider2D", StringComparison.Ordinal) >= 0
                || type.IndexOf("EdgeCollider2D", StringComparison.Ordinal) >= 0;
        }

        private static bool TryBounds(GameObject go, out Bounds bounds)
        {
            bounds = new Bounds(go.transform.position, Vector3.zero);
            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) continue;
                if (component.GetType().Name.IndexOf("Collider2D", StringComparison.Ordinal) < 0) continue;
                var trigger = component.GetType().GetProperty("isTrigger");
                var enabled = component.GetType().GetProperty("enabled");
                if (trigger != null && (bool)trigger.GetValue(component, null)) continue;
                if (enabled != null && !(bool)enabled.GetValue(component, null)) continue;
                var boundsProp = component.GetType().GetProperty("bounds");
                if (boundsProp == null) continue;
                bounds = (Bounds)boundsProp.GetValue(component, null);
                return true;
            }
            return false;
        }
    }
}
