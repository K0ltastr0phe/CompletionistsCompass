using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

static class LaunchSearch
{
    public static void AssertLaunches()
    {
        var shared = LoadShared(FindFixture());
        int edges, shortReject, below, above, head;
        var tops = shared.Classify(out edges, out shortReject, out below, out above, out head);
        Console.WriteLine("walkable tops " + tops.Count + " edges " + edges
            + " reject short " + shortReject + " below " + below + " above " + above + " head " + head);
        if (!HasSharedTop(tops, "plat_float_09", 12.96f))
            throw new Exception("plat_float_09 top y=12.96 was not classified as a walkable top");
        if (HasSharedTop(tops, "Chunk 0 1", 14.0f) || HasSharedTop(tops, "Chunk 0 2", 14.0f))
            throw new Exception("Chunk 0 1 or Chunk 0 2 y=14 was classified as a walkable top");
        float launch;
        int dir;
        string reject;
        var plat = FindTop(tops, "plat_float_09", 12.96f);
        if (!shared.FindLaunch(plat, 10.80f, out launch, out dir, out reject))
            throw new Exception("plat_float_09 has no launch: " + reject);
        Console.WriteLine("launch plat_float_09 from " + launch.ToString("0.00") + " dir " + dir);
        Console.WriteLine(shared.Connect(34.5f, 10.02f, 179.44f, 16.97f));
        Console.WriteLine("launch search ok");
    }

    static bool HasSharedTop(System.Collections.Generic.List<CompletionistsCompass.TopGeom> tops, string name, float y)
    {
        return FindTop(tops, name, y) != null;
    }

    static CompletionistsCompass.TopGeom FindTop(System.Collections.Generic.List<CompletionistsCompass.TopGeom> tops, string name, float y)
    {
        foreach (var top in tops)
        {
            if (top.Name.IndexOf(name, StringComparison.Ordinal) >= 0 && Math.Abs(top.Y - y) < 0.08f) return top;
        }
        return null;
    }

    static CompletionistsCompass.TopScene LoadShared(string path)
    {
        var scene = new CompletionistsCompass.TopScene();
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(path));
        foreach (var collider in doc.RootElement.GetProperty("colliders").EnumerateArray())
        {
            if (!collider.GetProperty("active").GetBoolean() || !collider.GetProperty("enabled").GetBoolean()) continue;
            if (collider.GetProperty("isTrigger").GetBoolean() || collider.GetProperty("layer").GetInt32() != 8) continue;
            string name = collider.GetProperty("path").GetString() ?? "";
            var bounds = collider.GetProperty("bounds");
            string type = collider.GetProperty("type").GetString() ?? "";
            if (type == "BoxCollider2D")
            {
                scene.AddBox(name, bounds.GetProperty("minX").GetSingle(), bounds.GetProperty("maxX").GetSingle(),
                    bounds.GetProperty("minY").GetSingle(), bounds.GetProperty("maxY").GetSingle());
                continue;
            }
            if (!collider.TryGetProperty("points", out var points) || points.GetArrayLength() < 2) continue;
            var xy = new float[points.GetArrayLength() * 2];
            int i = 0;
            foreach (var point in points.EnumerateArray())
            {
                xy[i++] = point[0].GetSingle();
                xy[i++] = point[1].GetSingle();
            }
            scene.AddPoly(name, xy);
        }
        return scene;
    }

    static void Check(Dump scene, string name, float minX, float maxX, float top, float fromX, float feet)
    {
        var reasons = new List<string>();
        float launch;
        int dir;
        if (scene.FindLaunch(minX, maxX, top, feet, reasons, out launch, out dir))
        {
            Console.WriteLine("launch " + name + " from " + launch.ToString("0.00") + " dir " + dir);
            return;
        }
        foreach (var reason in reasons)
            Console.WriteLine("reject " + name + " " + reason);
        throw new Exception(name + " has no launch from feet " + feet.ToString("0.00") + " near x " + fromX.ToString("0.00"));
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

    sealed class Dump
    {
        readonly List<Seg> segs = new List<Seg>();
        readonly List<Box> boxes = new List<Box>();
        readonly List<Poly> polys = new List<Poly>();

        public static Dump Load(string path)
        {
            var dump = new Dump();
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var collider in doc.RootElement.GetProperty("colliders").EnumerateArray())
            {
                if (!Flag(collider, "active") || !Flag(collider, "enabled") || Flag(collider, "isTrigger")) continue;
                if (collider.GetProperty("layer").GetInt32() != 8) continue;
                string name = collider.GetProperty("path").GetString() ?? "";
                var bounds = collider.GetProperty("bounds");
                float minX = bounds.GetProperty("minX").GetSingle();
                float maxX = bounds.GetProperty("maxX").GetSingle();
                float minY = bounds.GetProperty("minY").GetSingle();
                float maxY = bounds.GetProperty("maxY").GetSingle();
                string type = collider.GetProperty("type").GetString() ?? "";
                if (type == "BoxCollider2D")
                {
                    dump.boxes.Add(new Box { Name = name, MinX = minX, MaxX = maxX, MinY = minY, MaxY = maxY });
                    continue;
                }
                if (!collider.TryGetProperty("points", out var points) || points.GetArrayLength() < 2) continue;
                float px = 0f, py = 0f;
                bool first = true;
                var poly = new Poly { Name = name };
                foreach (var point in points.EnumerateArray())
                {
                    float x = point[0].GetSingle();
                    float y = point[1].GetSingle();
                    poly.Add(x, y);
                    if (!first) dump.segs.Add(new Seg { Name = name, X1 = px, Y1 = py, X2 = x, Y2 = y });
                    first = false;
                    px = x;
                    py = y;
                }
                if (poly.Count >= 3) dump.polys.Add(poly);
            }
            return dump;
        }

        public void AssertTops()
        {
            var tops = WalkableTops();
            Console.WriteLine("walkable tops " + tops.Count);
            if (!HasTop(tops, "plat_float_09", 12.96f))
                throw new Exception("plat_float_09 top y=12.96 was not classified as a walkable top");
            if (HasTop(tops, "Chunk 0 1", 14.0f))
                throw new Exception("Chunk 0 1 y=14 is a ceiling underside, not a walkable top");
            if (HasTop(tops, "Chunk 0 2", 14.0f))
                throw new Exception("Chunk 0 2 y=14 is a ceiling underside, not a walkable top");
        }

        static bool HasTop(List<Top> tops, string name, float y)
        {
            foreach (var top in tops)
            {
                if (top.Name.IndexOf(name, StringComparison.Ordinal) >= 0 && Math.Abs(top.Y - y) < 0.08f)
                    return true;
            }
            return false;
        }

        List<Top> WalkableTops()
        {
            var tops = new List<Top>();
            foreach (var seg in segs)
            {
                if (Math.Abs(seg.Y1 - seg.Y2) > 0.08f) continue;
                float minX = Math.Min(seg.X1, seg.X2);
                float maxX = Math.Max(seg.X1, seg.X2);
                if (maxX - minX < 0.45f) continue;
                float y = (seg.Y1 + seg.Y2) * 0.5f;
                float mid = (minX + maxX) * 0.5f;
                if (!InsideSolid(mid, y - 0.08f) || InsideSolid(mid, y + 0.12f)) continue;
                if (InsideSolid(mid, y + 0.7f)) continue;
                tops.Add(new Top { Name = seg.Name, Y = y, MinX = minX, MaxX = maxX });
            }
            foreach (var box in boxes)
            {
                float mid = (box.MinX + box.MaxX) * 0.5f;
                if (box.MaxX - box.MinX < 0.45f) continue;
                if (InsideSolid(mid, box.MaxY + 0.12f)) continue;
                tops.Add(new Top { Name = box.Name, Y = box.MaxY, MinX = box.MinX, MaxX = box.MaxX });
            }
            return tops;
        }

        bool InsideSolid(float x, float y)
        {
            foreach (var box in boxes)
            {
                if (x >= box.MinX && x <= box.MaxX && y >= box.MinY && y <= box.MaxY) return true;
            }
            foreach (var poly in polys)
            {
                if (poly.Contains(x, y)) return true;
            }
            return false;
        }

        public bool FindLaunch(float minX, float maxX, float top, float feet, List<string> reasons, out float launch, out int dir)
        {
            launch = 0f;
            dir = 1;
            float[] speeds = { 8.3f, 4.15f, 0f };
            float[] holds = { 0.52f, 0.36f };
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side < 0 ? minX : maxX;
                int toward = -side;
                for (float gap = 0.5f; gap <= 6.01f; gap += 0.5f)
                {
                    float x = edge + side * gap;
                    float floor;
                    string floorName;
                    if (!TopAt(x, feet + 0.8f, 1.2f, out floor, out floorName))
                    {
                        reasons.Add("x=" + x.ToString("0.00") + " no floor at launch x");
                        continue;
                    }
                    if (Math.Abs(floor - feet) > 0.45f)
                    {
                        reasons.Add("x=" + x.ToString("0.00") + " no floor at launch x, floor " + floor.ToString("0.00") + " " + Short(floorName));
                        continue;
                    }
                    float ceiling = Ceiling(x, feet + 1.35f);
                    if (ceiling < 1.6f)
                    {
                        reasons.Add("x=" + x.ToString("0.00") + " headroom " + ceiling.ToString("0.00"));
                        continue;
                    }
                    bool any = false;
                    foreach (float speed in speeds)
                    {
                        foreach (float hold in holds)
                        {
                            string hit = ArcHit(x, feet, toward, speed, hold, minX, maxX, top);
                            if (hit == null)
                            {
                                launch = x;
                                dir = toward;
                                return true;
                            }
                            if (!any)
                            {
                                reasons.Add("x=" + x.ToString("0.00") + " " + hit);
                                any = true;
                            }
                        }
                    }
                }
            }
            return false;
        }

        string ArcHit(float launch, float feet, int dir, float speed, float hold, float minX, float maxX, float top)
        {
            float near = dir > 0 ? minX : maxX;
            bool cleared = speed <= 0.01f;
            for (int i = 1; i <= 60; i++)
            {
                float t = i * 0.02f;
                float x = launch + dir * speed * t;
                float rise = JumpFeet(t, hold);
                float y = feet + rise;
                if (!cleared)
                {
                    bool past = dir > 0 ? x + 0.25f >= near : x - 0.25f <= near;
                    if (past)
                    {
                        if (y < top + 0.3f) return "arc edge feet " + y.ToString("0.00") + " below top";
                        cleared = true;
                    }
                }
                bool over = x >= minX - 0.2f && x <= maxX + 0.2f;
                if (x > minX && x < maxX && y < top + 0.05f) return "arc passes under platform";
                if (y > feet + 0.4f && !(over && y <= top + 0.7f))
                {
                    string hit = BoxHit(x, y, minX, maxX, top, feet);
                    if (hit != null) return "arc collision with " + Short(hit);
                }
                if (t > 1.15f) break;
            }
            if (!cleared && speed > 0.01f)
            {
                float reach = launch + dir * speed * 1.02f;
                bool canReach = dir > 0 ? reach >= minX : reach <= maxX;
                if (!canReach) return "out of reach";
            }
            if (feet + JumpFeet(hold, hold) < top + 0.15f && hold < 0.5f) return "out of reach";
            if (top - feet > 5.59f) return "out of reach";
            return cleared || speed <= 0.01f ? null : "out of reach";
        }

        static float JumpFeet(float t, float hold)
        {
            float apex = Math.Min(0.52f, Math.Max(0.18f, hold));
            float height = hold >= 0.5f ? 5.59f : 3.4f;
            if (t < apex)
            {
                float u = t / apex;
                return height * (2f * u - u * u);
            }
            float fall = (t - apex) / 0.50f;
            return Math.Max(0f, height * (1f - fall * fall));
        }

        string BoxHit(float x, float feet, float minX, float maxX, float top, float floor)
        {
            float[] ox = { -0.22f, 0f, 0.22f };
            float[] oy = { 0.1f, 0.6f, 1.15f };
            foreach (float dx in ox)
            {
                foreach (float dy in oy)
                {
                    string hit = SolidAt(x + dx, feet + dy);
                    if (hit == null) continue;
                    if (feet + dy <= floor + 0.2f) continue;
                    if (x >= minX - 0.3f && x <= maxX + 0.3f && feet + dy >= top - 0.15f && feet <= top + 0.8f) continue;
                    return hit;
                }
            }
            return null;
        }

        string SolidAt(float x, float y)
        {
            foreach (var box in boxes)
            {
                if (x >= box.MinX && x <= box.MaxX && y >= box.MinY && y <= box.MaxY) return box.Name;
            }
            return null;
        }

        bool TopAt(float x, float fromY, float dist, out float top, out string name)
        {
            top = 0f;
            name = "";
            bool found = false;
            foreach (var seg in segs)
            {
                float y;
                if (!HitDown(seg, x, fromY, dist, out y)) continue;
                if (!found || y > top)
                {
                    top = y;
                    name = seg.Name;
                    found = true;
                }
            }
            foreach (var box in boxes)
            {
                if (x < box.MinX || x > box.MaxX) continue;
                if (box.MaxY <= fromY && box.MaxY >= fromY - dist && (!found || box.MaxY > top))
                {
                    top = box.MaxY;
                    name = box.Name;
                    found = true;
                }
            }
            return found;
        }

        float Ceiling(float x, float fromY)
        {
            float best = 99f;
            foreach (var seg in segs)
            {
                float y;
                if (!HitUp(seg, x, fromY, 4f, out y)) continue;
                float gap = y - fromY;
                if (gap < best) best = gap;
            }
            foreach (var box in boxes)
            {
                if (x < box.MinX || x > box.MaxX) continue;
                if (box.MinY >= fromY && box.MinY - fromY < best) best = box.MinY - fromY;
            }
            return best;
        }

        static bool HitDown(Seg seg, float x, float fromY, float dist, out float y)
        {
            y = 0f;
            if (Math.Abs(seg.X2 - seg.X1) < 0.001f) return false;
            if (x < Math.Min(seg.X1, seg.X2) - 0.01f || x > Math.Max(seg.X1, seg.X2) + 0.01f) return false;
            float t = (x - seg.X1) / (seg.X2 - seg.X1);
            y = seg.Y1 + t * (seg.Y2 - seg.Y1);
            return y <= fromY && y >= fromY - dist;
        }

        static bool HitUp(Seg seg, float x, float fromY, float dist, out float y)
        {
            y = 0f;
            if (Math.Abs(seg.X2 - seg.X1) < 0.001f) return false;
            if (x < Math.Min(seg.X1, seg.X2) - 0.01f || x > Math.Max(seg.X1, seg.X2) + 0.01f) return false;
            float t = (x - seg.X1) / (seg.X2 - seg.X1);
            y = seg.Y1 + t * (seg.Y2 - seg.Y1);
            return y >= fromY && y <= fromY + dist;
        }

        static string Short(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash >= 0 ? path.Substring(slash + 1) : path;
        }

        static bool Flag(JsonElement element, string name)
        {
            return element.TryGetProperty(name, out var value) && value.GetBoolean();
        }
    }

    sealed class Seg
    {
        public string Name;
        public float X1, Y1, X2, Y2;
    }

    sealed class Box
    {
        public string Name;
        public float MinX, MaxX, MinY, MaxY;
    }

    sealed class Top
    {
        public string Name;
        public float Y, MinX, MaxX;
    }

    sealed class Poly
    {
        public string Name;
        readonly List<float> xy = new List<float>();
        public int Count { get { return xy.Count / 2; } }
        public void Add(float x, float y) { xy.Add(x); xy.Add(y); }
        public bool Contains(float x, float y)
        {
            bool inside = false;
            int n = Count;
            int j = n - 1;
            for (int i = 0; i < n; i++)
            {
                float xi = xy[i * 2], yi = xy[i * 2 + 1];
                float xj = xy[j * 2], yj = xy[j * 2 + 1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi + 0.0000001f) + xi) inside = !inside;
                j = i;
            }
            return inside;
        }
    }
}
