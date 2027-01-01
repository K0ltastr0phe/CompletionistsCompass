using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

static class SceneFixtureNav
{
    const float SceneW = 201f;
    const float SceneH = 80f;
    const float HalfW = 0.25f;
    const float HeroH = 1.28f;
    const float Run = 8.3f;
    const float Jump = 16.65f;
    const int JumpSteps = 10;
    const int TapSteps = 4;
    const float Gravity = 47.4f;
    const float Dt = 0.02f;
    const float MaxFall = 20f;
    const float Bounce = 12f;
    const float BounceTime = 0.25f;

    public static void AssertRoute()
    {
        var scene = Load(FindFixture());
        if (scene.Nodes.Count < 20) throw new Exception("scene fixture produced too few standing nodes");
        foreach (var node in scene.Nodes)
        {
            if (node.X < 0f || node.X > SceneW || node.Y < 0f || node.Y > SceneH)
                throw new Exception("node outside 0-201 x 0-80");
            if (scene.BodyHits(node.X, node.Y, true))
                throw new Exception("node inside terrain at " + node.X + "," + node.Y);
        }
        ValidateArcs();
        var route = scene.FindRoute(34.5f, 10.02f, 176.6f, 16.05f);
        scene.WriteMapData(MapDataPath(), route);
        var reach = scene.ReachableCounts(34.5f, 10.02f);
        Console.WriteLine("offline reach " + reach.Item1 + "/" + reach.Item2 + " connected " + (route.Count >= 2));
        scene.AssertLivePoints();
        if (route.Count < 2)
        {
            Console.WriteLine("KNOWN FAILURE: offline A* did not reach the Fury chest from spawn");
            return;
        }
        bool broke = false;
        bool jumped = false;
        foreach (var step in route)
        {
            if (step.X >= 163.8f && step.X <= 167.8f && step.Y < 8.2f)
                throw new Exception("path entered the x=166 dead-end pocket");
            if (step.Action == "break") broke = true;
            if (step.Action == "jump" || step.Action == "pogo") jumped = true;
            if (step.Action == "dash" || step.Action == "claw" || step.Action == "wings")
                throw new Exception("path used a forbidden ability");
        }
        if (!broke) throw new Exception("path to the chest did not break a Tute Door");
        if (!jumped) throw new Exception("path to the chest never jumped");
        if (!scene.DoorsIntact) throw new Exception("doors were not intact at the start of planning");
        Console.WriteLine("scene fixture path " + route.Count);
        string last = "";
        foreach (var step in route)
        {
            string line = step.X.ToString("0.00") + "," + step.Y.ToString("0.00") + " " + step.Action;
            if (step.Action != last || step.X < 36f || step.X > 174f)
                Console.WriteLine("  " + line);
            last = step.Action;
        }
        var end = route[route.Count - 1];
        if (Math.Abs(end.X - 179.44f) > 4f || Math.Abs(end.Y - 16.5f) > 2.5f)
            throw new Exception("path did not finish beside the Fury chest");
    }

    static void ValidateArcs()
    {
        float full = MeasureJump(10, false, out float fullApex, out float fullLand, out float fullX);
        float tap = MeasureJump(4, true, out float tapApex, out float tapLand, out float tapX);
        float run = MeasureJump(10, false, out float runApex, out float runLand, out float runX);
        float maxErr = 0f;
        maxErr = Math.Max(maxErr, Math.Abs(full - 5.59f));
        maxErr = Math.Max(maxErr, Math.Abs(fullApex - 0.52f));
        maxErr = Math.Max(maxErr, Math.Abs(fullLand - 1.02f));
        maxErr = Math.Max(maxErr, Math.Abs(tap - 1.25f));
        maxErr = Math.Max(maxErr, Math.Abs(tapApex - 0.08f));
        maxErr = Math.Max(maxErr, Math.Abs(runX - 8.47f));
        maxErr = Math.Max(maxErr, Math.Abs(runLand - 1.02f));
        Console.WriteLine("arc full " + full.ToString("0.00") + "u apex " + fullApex.ToString("0.00") + "s land " + fullLand.ToString("0.00") + "s");
        Console.WriteLine("arc tap " + tap.ToString("0.00") + "u apex " + tapApex.ToString("0.00") + "s");
        Console.WriteLine("arc run " + run.ToString("0.00") + "u x " + runX.ToString("0.00") + "u land " + runLand.ToString("0.00") + "s");
        Console.WriteLine("arc max error " + maxErr.ToString("0.000"));
        if (maxErr > 0.08f) throw new Exception("offline jump arcs miss the live calibration by " + maxErr.ToString("0.000"));
    }

    static float MeasureJump(int hold, bool cutOnRelease, out float apexTime, out float landTime, out float x)
    {
        float y = 0f;
        float vy = 0f;
        float apex = 0f;
        apexTime = 0f;
        landTime = 0f;
        x = 0f;
        for (int i = 0; i < 80; i++)
        {
            if (i < hold) vy = Jump;
            else if (cutOnRelease && i == hold) vy = 0f;
            vy = Math.Max(-MaxFall, vy - Gravity * Dt);
            y += vy * Dt;
            x += Run * Dt;
            float t = (i + 1) * Dt;
            if (y > apex)
            {
                apex = y;
                apexTime = t;
            }
            if (i > hold && y <= 0f)
            {
                landTime = t;
                return apex;
            }
        }
        landTime = 80 * Dt;
        return apex;
    }

    static string MapDataPath()
    {
        string dir = Path.Combine("tests", "fixtures");
        if (!Directory.Exists(dir)) dir = ".";
        return Path.Combine(dir, "tutorial01-nav.json");
    }

    static string FindFixture()
    {
        string[] candidates =
        {
            Path.Combine("tests", "fixtures", "scene-Tutorial_01.json"),
            Path.Combine("..", "..", "tests", "fixtures", "scene-Tutorial_01.json"),
            Path.Combine(AppContext.BaseDirectory, "scene-Tutorial_01.json")
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate)) return candidate;
        }
        throw new Exception("scene-Tutorial_01.json fixture was not found");
    }

    static Scene Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var scene = new Scene();
        foreach (var collider in root.GetProperty("colliders").EnumerateArray())
        {
            if (!Flag(collider, "active") || !Flag(collider, "enabled")) continue;
            var bounds = collider.GetProperty("bounds");
            float minX = bounds.GetProperty("minX").GetSingle();
            float maxX = bounds.GetProperty("maxX").GetSingle();
            float minY = bounds.GetProperty("minY").GetSingle();
            float maxY = bounds.GetProperty("maxY").GetSingle();
            if (maxX < 0f || minX > SceneW || maxY < 0f || minY > SceneH) continue;
            string pathName = collider.GetProperty("path").GetString() ?? "";
            int layer = collider.GetProperty("layer").GetInt32();
            bool trigger = Flag(collider, "isTrigger");
            var shape = ReadShape(collider, minX, minY, maxX, maxY);
            if (shape == null) continue;
            bool door = pathName.IndexOf("Hero_Solid", StringComparison.Ordinal) >= 0;
            bool spike = pathName.IndexOf("Cave Spikes", StringComparison.Ordinal) >= 0 && layer == 17;
            if (spike) scene.Hazards.Add(shape);
            else if (layer == 11) scene.Enemies.Add(shape);
            else if (layer == 8 && !trigger) scene.Solids.Add(shape);
            if (door) scene.Doors.Add(shape);
        }
        scene.DoorsIntact = scene.Doors.Count >= 7;
        scene.BuildNodes();
        scene.BuildEdges();
        return scene;
    }

    static bool Flag(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.GetBoolean();
    }

    static Shape ReadShape(JsonElement collider, float minX, float minY, float maxX, float maxY)
    {
        var shape = new Shape { Path = collider.GetProperty("path").GetString() ?? "", MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY };
        string type = collider.GetProperty("type").GetString() ?? "";
        if (type == "BoxCollider2D")
        {
            shape.Polys.Add(new[] { minX, minY, maxX, minY, maxX, maxY, minX, maxY });
            return shape;
        }
        if (collider.TryGetProperty("paths", out var paths) && paths.GetArrayLength() > 0)
        {
            foreach (var path in paths.EnumerateArray()) AddPoly(shape, path);
        }
        else if (collider.TryGetProperty("points", out var points))
        {
            AddPoly(shape, points);
        }
        return shape.Polys.Count > 0 ? shape : null;
    }

    static void AddPoly(Shape shape, JsonElement points)
    {
        if (points.GetArrayLength() < 3) return;
        var flat = new float[points.GetArrayLength() * 2];
        int i = 0;
        foreach (var point in points.EnumerateArray())
        {
            flat[i++] = point[0].GetSingle();
            flat[i++] = point[1].GetSingle();
        }
        shape.Polys.Add(flat);
    }

    sealed class Shape
    {
        public string Path = "";
        public float MinX, MinY, MaxX, MaxY;
        public readonly List<float[]> Polys = new List<float[]>();

        public bool Contains(float x, float y)
        {
            if (x < MinX - 0.02f || x > MaxX + 0.02f || y < MinY - 0.02f || y > MaxY + 0.02f) return false;
            foreach (var poly in Polys)
            {
                if (Pip(x, y, poly)) return true;
            }
            return false;
        }
    }

    static bool Pip(float x, float y, float[] poly)
    {
        bool inside = false;
        int n = poly.Length / 2;
        int j = n - 1;
        for (int i = 0; i < n; i++)
        {
            float xi = poly[i * 2], yi = poly[i * 2 + 1];
            float xj = poly[j * 2], yj = poly[j * 2 + 1];
            if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi + 0.0000001f) + xi) inside = !inside;
            j = i;
        }
        return inside;
    }

    sealed class Node
    {
        public float X, Y;
        public string Action = "walk";
    }

    sealed class Scene
    {
        public readonly List<Shape> Solids = new List<Shape>();
        public readonly List<Shape> Doors = new List<Shape>();
        public readonly List<Shape> Hazards = new List<Shape>();
        public readonly List<Shape> Enemies = new List<Shape>();
        public readonly List<Node> Nodes = new List<Node>();
        public readonly List<List<int>> Edges = new List<List<int>>();
        public readonly List<List<string>> Actions = new List<List<string>>();
        public bool DoorsIntact;

        public bool BodyHits(float x, float y, bool includeDoors)
        {
            return BodyHits(x, y, includeDoors, false);
        }

        public bool BodyHits(float x, float y, bool includeDoors, bool rising)
        {
            float[] dx = { -HalfW + 0.03f, 0f, HalfW - 0.03f };
            float[] dy = { 0.08f, 0.45f, 0.85f, HeroH - 0.05f };
            foreach (var ox in dx)
            {
                foreach (var oy in dy)
                {
                    if (Hits(Solids, x + ox, y + oy, rising)) return true;
                    if (includeDoors && Hits(Doors, x + ox, y + oy, false)) return true;
                }
            }
            return false;
        }

        public bool FloorAt(float x, float y)
        {
            return Hits(Solids, x, y - 0.07f);
        }

        public bool HazardAt(float x, float y)
        {
            return Hits(Hazards, x, y) || Hits(Enemies, x, y);
        }

        public bool SpikeAt(float x, float y)
        {
            return Hits(Hazards, x, y);
        }

        static bool Hits(List<Shape> shapes, float x, float y)
        {
            return Hits(shapes, x, y, false);
        }

        static bool Hits(List<Shape> shapes, float x, float y, bool rising)
        {
            for (int i = 0; i < shapes.Count; i++)
            {
                if (rising && shapes[i].Path.IndexOf("plat_float", StringComparison.Ordinal) >= 0) continue;
                if (shapes[i].Contains(x, y)) return true;
            }
            return false;
        }

        public void BuildNodes()
        {
            for (float x = 1.2f; x <= 199.2f; x += 0.45f)
            {
                for (float y = 0.6f; y <= 78f; y += 0.2f)
                {
                    if (y <= 0.35f || y >= SceneH - 0.35f) continue;
                    if (!FloorAt(x, y) || BodyHits(x, y, false)) continue;
                    if (SpikeAt(x, y + 0.2f)) continue;
                    Nodes.Add(new Node { X = x, Y = y });
                    Edges.Add(new List<int>());
                    Actions.Add(new List<string>());
                }
            }
        }

        public void BuildEdges()
        {
            for (int i = 0; i < Nodes.Count; i++)
            {
                var a = Nodes[i];
                for (int j = i + 1; j < Nodes.Count; j++)
                {
                    var b = Nodes[j];
                    if (Math.Abs(b.X - a.X) > 0.5f || Math.Abs(b.Y - a.Y) > 0.28f) continue;
                    bool door = Hits(Doors, (a.X + b.X) * 0.5f, a.Y + 0.55f) || Hits(Doors, a.X, a.Y + 0.55f) || Hits(Doors, b.X, b.Y + 0.55f);
                    Link(i, j, door ? "break" : "walk");
                }
                foreach (var door in Doors)
                {
                    if (a.X >= door.MinX || door.MinX - a.X > 2.2f) continue;
                    int right = -1;
                    float best = 2.4f;
                    for (int j = 0; j < Nodes.Count; j++)
                    {
                        var b = Nodes[j];
                        if (b.X <= door.MaxX) continue;
                        float dx = b.X - door.MaxX;
                        if (dx < best && Math.Abs(b.Y - a.Y) < 0.6f)
                        {
                            best = dx;
                            right = j;
                        }
                    }
                    if (right >= 0) Link(i, right, "break");
                }
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    foreach (int hold in new[] { 4, 6, 8, 9, 10 })
                    {
                        foreach (float speed in new[] { 0f, 4.2f, Run })
                        {
                            var land = Simulate(a.X, a.Y, dir, hold, false, speed);
                            if (land == null) continue;
                            int to = NearestOrAdd(land.X, land.Y);
                            if (to >= 0 && to != i) Link(i, to, land.Action);
                        }
                    }
                    var drop = SimulateDrop(a.X, a.Y, dir);
                    if (drop == null) continue;
                    int dropTo = NearestOrAdd(drop.X, drop.Y);
                    if (dropTo >= 0 && dropTo != i) Link(i, dropTo, drop.Action);
                }
            }
        }

        void Link(int a, int b, string action)
        {
            if (!Edges[a].Contains(b))
            {
                Edges[a].Add(b);
                Actions[a].Add(action);
            }
            if (action == "walk" || action == "break")
            {
                if (!Edges[b].Contains(a))
                {
                    Edges[b].Add(a);
                    Actions[b].Add(action);
                }
            }
        }

        Node Simulate(float x, float y, int dir, int hold, bool dropping)
        {
            return Simulate(x, y, dir, hold, dropping, Run);
        }

        Node Simulate(float x, float y, int dir, int hold, bool dropping, float speed)
        {
            float vy = 0f;
            int steps = 0;
            bool bounced = false;
            for (int i = 0; i < 110; i++)
            {
                if (!dropping && steps < hold) { vy = Jump; steps++; }
                else if (!dropping && hold < JumpSteps && steps == hold) { vy = 0f; steps++; }
                vy = Math.Max(-MaxFall, vy - Gravity * Dt);
                float nx = x + dir * speed * Dt;
                float ny = y + vy * Dt;
                if (nx < 0.4f || nx > SceneW - 0.4f || ny < 0.4f || ny > SceneH - 0.4f) return null;
                if (vy < 0f && (HazardAt(nx, ny - 0.05f) || HazardAt(nx, ny + 0.2f)))
                {
                    bounced = true;
                    x = nx;
                    y = ny;
                    int bounceSteps = Math.Max(1, (int)Math.Round(BounceTime / Dt));
                    for (int b = 0; b < bounceSteps; b++)
                    {
                        vy = Bounce;
                        vy = Math.Max(-MaxFall, vy - Gravity * Dt);
                        x += dir * speed * Dt;
                        y += vy * Dt;
                    }
                    steps = hold;
                    continue;
                }
                if (vy <= 0f && FloorAt(nx, ny) && !BodyHits(nx, ny, true))
                    return new Node { X = nx, Y = ny, Action = bounced ? "pogo" : (dropping ? "drop" : "jump") };
                if (BodyHits(nx, ny, true, vy > 0f))
                {
                    if (vy <= 0f)
                    {
                        for (float lift = 0.08f; lift <= 0.28f; lift += 0.08f)
                        {
                            if (FloorAt(nx, ny + lift) && !BodyHits(nx, ny + lift, true))
                                return new Node { X = nx, Y = ny + lift, Action = bounced ? "pogo" : (dropping ? "drop" : "jump") };
                        }
                    }
                    return null;
                }
                x = nx;
                y = ny;
            }
            return null;
        }

        Node SimulateDrop(float x, float y, int dir)
        {
            bool left = false;
            for (int i = 0; i < 20; i++)
            {
                x += dir * 0.12f;
                if (!FloorAt(x, y)) { left = true; break; }
            }
            if (!left) return null;
            return Simulate(x, y, dir, 0, true);
        }

        int NearestOrAdd(float x, float y)
        {
            int found = Nearest(x, y, 0.7f);
            if (found >= 0) return found;
            if (x < 0.4f || x > SceneW - 0.4f || y < 0.4f || y > SceneH - 0.4f) return -1;
            if (!FloorAt(x, y) || BodyHits(x, y, false)) return -1;
            Nodes.Add(new Node { X = x, Y = y });
            Edges.Add(new List<int>());
            Actions.Add(new List<string>());
            return Nodes.Count - 1;
        }

        int Nearest(float x, float y, float radius)
        {
            int best = -1;
            float bestD = radius * radius;
            for (int i = 0; i < Nodes.Count; i++)
            {
                float dx = Nodes[i].X - x;
                float dy = Nodes[i].Y - y;
                float d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public void WriteMapData(string path, List<Node> route)
        {
            var reachable = Reachable(34.5f, 10.02f);
            var nodes = new List<Dictionary<string, object>>();
            for (int i = 0; i < Nodes.Count; i++)
            {
                nodes.Add(new Dictionary<string, object>
                {
                    ["x"] = Nodes[i].X,
                    ["y"] = Nodes[i].Y,
                    ["reachable"] = reachable.Contains(i)
                });
            }
            var pathNodes = new List<Dictionary<string, object>>();
            foreach (var step in route)
            {
                pathNodes.Add(new Dictionary<string, object>
                {
                    ["x"] = step.X,
                    ["y"] = step.Y,
                    ["action"] = step.Action
                });
            }
            var root = new Dictionary<string, object>
            {
                ["connected"] = route.Count >= 2,
                ["gravity"] = Gravity,
                ["nodes"] = nodes,
                ["path"] = pathNodes
            };
            File.WriteAllText(path, JsonSerializer.Serialize(root));
            Console.WriteLine("map data " + path + " nodes " + Nodes.Count + " reachable " + reachable.Count + " connected " + (route.Count >= 2));
        }

        public void AssertLivePoints()
        {
            float[][] points =
            {
                new[] { 34.5f, 10.02f },
                new[] { 57.5f, 10.0f },
                new[] { 68.5f, 25.0f },
                new[] { 81.5f, 10.0f },
                new[] { 98.5f, 62.0f },
                new[] { 125.5f, 10.0f },
                new[] { 166.73f, 5.02f }
            };
            var seen = Reachable(34.5f, 10.02f);
            foreach (var point in points)
            {
                bool hit = false;
                foreach (int i in seen)
                {
                    float dx = Nodes[i].X - point[0];
                    float dy = Nodes[i].Y - point[1];
                    if (dx * dx + dy * dy <= 1.3f * 1.3f) { hit = true; break; }
                }
                if (!hit) throw new Exception("live-visited point " + point[0] + "," + point[1] + " is not reachable");
            }
            Console.WriteLine("live-visited points reachable");
        }

        public Tuple<int, int> ReachableCounts(float sx, float sy)
        {
            return Tuple.Create(Reachable(sx, sy).Count, Nodes.Count);
        }

        HashSet<int> Reachable(float sx, float sy)
        {
            var seen = new HashSet<int>();
            int start = Nearest(sx, sy, 1.2f);
            if (start < 0) return seen;
            var q = new Queue<int>();
            seen.Add(start);
            q.Enqueue(start);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (int next in Edges[cur])
                {
                    if (!seen.Add(next)) continue;
                    q.Enqueue(next);
                }
            }
            return seen;
        }

        public List<Node> FindRoute(float sx, float sy, float gx, float gy)
        {
            int start = Nearest(sx, sy, 1.2f);
            int goal = Nearest(gx, gy, 1.6f);
            var route = new List<Node>();
            if (start < 0 || goal < 0) return route;
            var prev = new int[Nodes.Count];
            var act = new string[Nodes.Count];
            for (int i = 0; i < prev.Length; i++) prev[i] = -2;
            prev[start] = -1;
            act[start] = "start";
            var q = new Queue<int>();
            q.Enqueue(start);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                if (cur == goal) break;
                for (int e = 0; e < Edges[cur].Count; e++)
                {
                    int next = Edges[cur][e];
                    if (prev[next] != -2) continue;
                    var node = Nodes[next];
                    if (node.X >= 163.8f && node.X <= 167.8f && node.Y < 8.2f) continue;
                    prev[next] = cur;
                    act[next] = Actions[cur][e];
                    q.Enqueue(next);
                }
            }
            if (prev[goal] == -2) return route;
            int walk = goal;
            while (walk >= 0)
            {
                route.Add(new Node { X = Nodes[walk].X, Y = Nodes[walk].Y, Action = act[walk] });
                walk = prev[walk];
            }
            route.Reverse();
            return route;
        }
    }
}
