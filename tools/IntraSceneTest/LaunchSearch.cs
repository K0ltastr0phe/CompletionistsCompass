using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

static class LaunchSearch
{
    public static void AssertLaunches()
    {
        var scene = Dump.Load(FindFixture());
        Check(scene, "plat_float_09", 146.13f, 147.98f, 12.96f, 141.0f, 10.80f);
        Check(scene, "Chunk 0 1", 51.0f, 57.0f, 15.0f, 48.0f, 10.02f);
        Check(scene, "Chunk 0 2", 64.0f, 86.0f, 14.0f, 62.0f, 10.02f);
        Check(scene, "plat_float_18", 149.65f, 152.16f, 16.96f, 147.05f, 12.96f);
        Console.WriteLine("launch search ok");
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
                float fx = 0f, fy = 0f;
                foreach (var point in points.EnumerateArray())
                {
                    float x = point[0].GetSingle();
                    float y = point[1].GetSingle();
                    if (!first) dump.segs.Add(new Seg { Name = name, X1 = px, Y1 = py, X2 = x, Y2 = y });
                    else { fx = x; fy = y; first = false; }
                    px = x;
                    py = y;
                }
            }
            return dump;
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
}
