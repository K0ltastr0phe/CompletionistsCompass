using System;
using System.Collections.Generic;

namespace CompletionistsCompass
{
    public sealed class TopGeom
    {
        public string Name = "";
        public float Y;
        public float MinX;
        public float MaxX;
    }

    /// <summary>
    /// Walkable-top classifier shared by the live explore and the offline CI check.
    /// A top is a near-horizontal edge with solid just below and clear space above.
    /// </summary>
    public sealed class TopScene
    {
        readonly List<Box> boxes = new List<Box>();
        readonly List<Poly> polys = new List<Poly>();
        readonly List<Edge> edges = new List<Edge>();

        public void AddBox(string name, float minX, float maxX, float minY, float maxY)
        {
            boxes.Add(new Box { Name = name ?? "", MinX = minX, MaxX = maxX, MinY = minY, MaxY = maxY });
            edges.Add(new Edge { Name = name ?? "", X1 = minX, Y1 = maxY, X2 = maxX, Y2 = maxY });
        }

        public void AddPoly(string name, float[] xy)
        {
            if (xy == null || xy.Length < 4) return;
            var poly = new Poly { Name = name ?? "", XY = xy };
            polys.Add(poly);
            int n = xy.Length / 2;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                edges.Add(new Edge
                {
                    Name = name ?? "",
                    X1 = xy[i * 2],
                    Y1 = xy[i * 2 + 1],
                    X2 = xy[j * 2],
                    Y2 = xy[j * 2 + 1]
                });
            }
        }

        public readonly List<string> AboveSamples = new List<string>();

        public List<TopGeom> Classify(out int edgesSeen, out int rejectShort, out int rejectBelow, out int rejectAbove, out int rejectHead)
        {
            edgesSeen = 0;
            rejectShort = 0;
            rejectBelow = 0;
            rejectAbove = 0;
            rejectHead = 0;
            AboveSamples.Clear();
            var tops = new List<TopGeom>();
            foreach (var edge in edges)
            {
                if (Math.Abs(edge.Y1 - edge.Y2) > 0.08f) continue;
                edgesSeen++;
                float minX = Math.Min(edge.X1, edge.X2);
                float maxX = Math.Max(edge.X1, edge.X2);
                if (maxX - minX < 0.45f)
                {
                    rejectShort++;
                    continue;
                }
                float y = (edge.Y1 + edge.Y2) * 0.5f;
                float mid = (minX + maxX) * 0.5f;
                if (!SolidAt(mid, y - 0.08f))
                {
                    rejectBelow++;
                    continue;
                }
                if (SolidAt(mid, y + 0.45f) && SolidAt(mid, y + 0.95f))
                {
                    rejectAbove++;
                    if (AboveSamples.Count < 5)
                        AboveSamples.Add(edge.Name + " x=" + mid.ToString("0.00") + " y=" + y.ToString("0.00"));
                    continue;
                }
                if (SolidAt(mid, y + 0.7f) || SolidAt(mid, y + 1.35f))
                {
                    rejectHead++;
                    continue;
                }
                tops.Add(new TopGeom { Name = edge.Name, Y = y, MinX = minX, MaxX = maxX });
            }
            return tops;
        }

        public bool SolidAt(float x, float y)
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

        public bool FloorAt(float x, float fromY, out float floor)
        {
            floor = fromY;
            for (float y = fromY; y > fromY - 1.3f; y -= 0.04f)
            {
                if (!SolidAt(x, y)) continue;
                floor = y;
                return true;
            }
            return false;
        }

        public bool FindLaunch(TopGeom top, float feet, out float launch, out int dir, out string reject)
        {
            launch = 0f;
            dir = 1;
            reject = "";
            float bestClear = -1f;
            bool found = false;
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side < 0 ? top.MinX : top.MaxX;
                int toward = -side;
                for (float gap = 2.2f; gap <= 6.01f; gap += 0.4f)
                {
                    float x = edge + side * gap;
                    float floor;
                    if (!FloorAt(x, feet + 0.35f, out floor) || Math.Abs(floor - feet) > 0.45f)
                    {
                        if (reject.Length < 160) reject += " x=" + x.ToString("0.00") + " no floor;";
                        continue;
                    }
                    if (SolidAt(x, feet + 1.5f) || SolidAt(x, feet + 2.4f))
                    {
                        if (reject.Length < 160) reject += " x=" + x.ToString("0.00") + " headroom;";
                        continue;
                    }
                    if (!DriftClears(top, x, feet, toward))
                    {
                        if (reject.Length < 160) reject += " x=" + x.ToString("0.00") + " arc under or short;";
                        continue;
                    }
                    float clear = feet + 2.4f;
                    if (!found || clear > bestClear)
                    {
                        launch = x;
                        dir = toward;
                        bestClear = clear;
                        found = true;
                    }
                }
            }
            if (!found && reject.Length == 0) reject = "no candidate";
            return found;
        }

        bool ArcBeside(float launch, float feet, int dir, TopGeom top)
        {
            if (top.Y - feet > 5.59f) return false;
            float near = dir > 0 ? top.MinX : top.MaxX;
            for (int i = 1; i <= 52; i++)
            {
                float t = i * 0.02f;
                float x = launch + dir * 8.3f * t;
                float y = feet + JumpFeet(t);
                if (BoxHitsPlatformSide(x, y, top)) return false;
                bool past = dir > 0 ? x + 0.3f >= near : x - 0.3f <= near;
                if (past && y < top.Y + 0.5f) return false;
                if (t > 1.05f) break;
            }
            float reach = launch + dir * 8.3f * 0.7f;
            return dir > 0 ? reach >= near - 0.1f : reach <= near + 0.1f;
        }

        bool BoxHitsPlatformSide(float x, float feet, TopGeom top)
        {
            float half = 0.25f;
            float head = feet + 1.28f;
            bool overlapX = x + half > top.MinX && x - half < top.MaxX;
            if (!overlapX) return false;
            if (feet >= top.Y - 0.08f) return false;
            return head > top.Y - 1.9f && feet < top.Y - 0.08f;
        }

        public bool DriftClears(TopGeom top, float launch, float feet, int dir)
        {
            float x = launch;
            for (int i = 1; i <= 70; i++)
            {
                float t = i * 0.02f;
                float y = feet + JumpFeet(t);
                if (y > top.Y + 0.5f) x += dir * 8.3f * 0.02f;
                if (BoxHitsPlatformSide(x, y, top)) return false;
                bool over = x > top.MinX - 0.05f && x < top.MaxX + 0.05f;
                if (over && y <= top.Y + 0.35f && y >= top.Y - 0.05f && t > 0.35f) return true;
                if (t > 1.2f) break;
            }
            return false;
        }

        static float JumpFeet(float t)
        {
            if (t < 0.52f)
            {
                float u = t / 0.52f;
                return 5.59f * (2f * u - u * u);
            }
            float fall = (t - 0.52f) / 0.50f;
            return Math.Max(0f, 5.59f * (1f - fall * fall));
        }

        public string Connect(float startX, float startFeet, float chestX, float chestY)
        {
            var tops = Classify(out _, out _, out _, out _, out _);
            var nodes = new List<TopGeom>(tops);
            nodes.Add(new TopGeom { Name = "spawn", Y = startFeet, MinX = startX - 0.4f, MaxX = startX + 0.4f });
            var seen = new bool[nodes.Count];
            var queue = new Queue<int>();
            int start = nodes.Count - 1;
            seen[start] = true;
            queue.Enqueue(start);
            int reached = 1;
            bool chest = false;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                var from = nodes[i];
                if (Math.Abs(from.Y + 1.39f - chestY) < 2.2f && chestX >= from.MinX - 2f && chestX <= from.MaxX + 2f)
                    chest = true;
                for (int j = 0; j < nodes.Count; j++)
                {
                    if (seen[j]) continue;
                    var to = nodes[j];
                    if (to.Y < from.Y - 0.4f || to.Y > from.Y + 5.59f) continue;
                    float launch;
                    int dir;
                    string reject;
                    bool linked = Math.Abs(to.Y - from.Y) < 0.45f && Math.Abs(to.MinX - from.MaxX) < 1.2f;
                    if (!linked) linked = FindLaunch(to, from.Y, out launch, out dir, out reject);
                    if (!linked) continue;
                    seen[j] = true;
                    queue.Enqueue(j);
                    reached++;
                }
            }
            return "top graph reached " + reached + "/" + nodes.Count + " chest " + (chest ? "connected" : "not connected");
        }

        sealed class Box
        {
            public string Name;
            public float MinX, MaxX, MinY, MaxY;
        }

        sealed class Edge
        {
            public string Name;
            public float X1, Y1, X2, Y2;
        }

        sealed class Poly
        {
            public string Name;
            public float[] XY;
            public bool Contains(float x, float y)
            {
                bool inside = false;
                int n = XY.Length / 2;
                int j = n - 1;
                for (int i = 0; i < n; i++)
                {
                    float xi = XY[i * 2], yi = XY[i * 2 + 1];
                    float xj = XY[j * 2], yj = XY[j * 2 + 1];
                    if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi + 0.0000001f) + xi) inside = !inside;
                    j = i;
                }
                return inside;
            }
        }
    }
}
