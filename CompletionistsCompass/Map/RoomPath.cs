using System.Collections.Generic;
using UnityEngine;

namespace CompletionistsCompass
{
    internal static class RoomPath
    {
        private const int MaxGrid = 48;
        private const float AlphaCut = 0.18f;

        private sealed class Mask
        {
            public int Width;
            public int Height;
            public bool[] Walk;
            public Vector3 LocalMin;
            public Vector3 LocalMax;
        }

        private static readonly Dictionary<string, Mask> Masks = new Dictionary<string, Mask>();
        private static readonly HashSet<string> MaskMisses = new HashSet<string>();
        private static readonly Dictionary<string, List<Vector3>> Paths = new Dictionary<string, List<Vector3>>();

        public static void Clear()
        {
            Masks.Clear();
            MaskMisses.Clear();
            Paths.Clear();
        }

        public static Vector3 SnapDoor(string scene, Vector3 point, string dir, SpriteRenderer renderer, Transform root)
        {
            Mask mask = GetMask(scene, renderer);
            if (mask == null || renderer == null || root == null) return point;
            int x, y;
            if (!ToCell(mask, renderer, root, point, out x, out y)) return point;
            int bx, by;
            if (NearestEdge(mask, x, y, dir, out bx, out by))
            {
                x = bx;
                y = by;
            }
            else if (!NearestWalkable(mask, ref x, ref y))
            {
                return point;
            }
            return CellToOverlay(mask, renderer, root, x, y);
        }

        public static void Append(List<Vector3> points, string scene, Vector3 start, Vector3 end, SpriteRenderer renderer, Transform root)
        {
            var path = Find(scene, start, end, renderer, root);
            foreach (var point in path)
            {
                if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude < 0.0001f) continue;
                points.Add(point);
            }
        }

        public static void RemoveSpurs(List<Vector3> points)
        {
            if (points == null || points.Count < 3) return;
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 64)
            {
                changed = false;
                for (int i = 1; i < points.Count - 1; i++)
                {
                    if ((points[i - 1] - points[i + 1]).sqrMagnitude < 0.0004f)
                    {
                        points.RemoveAt(i + 1);
                        points.RemoveAt(i);
                        changed = true;
                        break;
                    }
                    if (i + 2 < points.Count && Retraces(points[i - 1], points[i], points[i + 1], points[i + 2]))
                    {
                        points.RemoveAt(i + 1);
                        changed = true;
                        break;
                    }
                    Vector3 inbound = points[i] - points[i - 1];
                    if (inbound.sqrMagnitude < 0.0001f)
                    {
                        points.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
            }
            CollapseCollinear(points);
        }

        private static bool Retraces(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            // b->c reverses a->b, and the return lands on the earlier segment.
            Vector3 inbound = b - a;
            Vector3 outbound = c - b;
            if (inbound.sqrMagnitude < 0.0001f || outbound.sqrMagnitude < 0.0001f) return false;
            if (Vector3.Dot(inbound.normalized, outbound.normalized) > -0.95f) return false;
            return OnSegment(c, a, b) || OnSegment(d, a, b);
        }

        private static bool OnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len = ab.sqrMagnitude;
            if (len < 0.0001f) return (p - a).sqrMagnitude < 0.0004f;
            float t = Vector3.Dot(p - a, ab) / len;
            if (t < -0.02f || t > 1.02f) return false;
            Vector3 proj = a + ab * Mathf.Clamp01(t);
            return (p - proj).sqrMagnitude < 0.0008f;
        }

        private static List<Vector3> Find(string scene, Vector3 start, Vector3 end, SpriteRenderer renderer, Transform root)
        {
            string key = scene + "|" + Quant(start) + "|" + Quant(end) + "|" + TransformKey(root);
            List<Vector3> cached;
            if (Paths.TryGetValue(key, out cached))
            {
                var exact = new List<Vector3>(cached);
                if (exact.Count > 0)
                {
                    ReconnectEnds(exact, start, end);
                }
                return exact;
            }

            List<Vector3> path = null;
            Mask mask = GetMask(scene, renderer);
            if (mask != null && root != null && renderer != null)
            {
                path = Trace(mask, renderer, root, start, end);
                // A room with a walkable mask must stay inside that mask.
                // An L across the gap is what drew lines through empty map space.
                if (path == null || path.Count < 2) path = new List<Vector3>();
            }
            else if ((start - end).sqrMagnitude <= 0.36f)
            {
                path = OrthogonalFallback(start, end);
            }
            else
            {
                path = new List<Vector3>();
            }
            if (path.Count > 0)
            {
                path[0] = new Vector3(start.x, start.y, -1.5f);
                path[path.Count - 1] = new Vector3(end.x, end.y, -1.5f);
            }
            Paths[key] = path;
            return path;
        }

        private static Mask GetMask(string scene, SpriteRenderer renderer)
        {
            if (renderer == null || renderer.sprite == null || renderer.sprite.texture == null) return null;
            Mask cached;
            if (Masks.TryGetValue(scene, out cached)) return cached;
            if (MaskMisses.Contains(scene)) return null;

            try
            {
                Sprite sprite = renderer.sprite;
                Rect rect = sprite.textureRect;
                int srcW = Mathf.Max(1, Mathf.RoundToInt(rect.width));
                int srcH = Mathf.Max(1, Mathf.RoundToInt(rect.height));
                Color[] pixels = ReadPixels(sprite.texture, rect, srcW, srcH);
                if (pixels == null)
                {
                    MaskMisses.Add(scene);
                    return null;
                }

                int width = srcW;
                int height = srcH;
                if (width > MaxGrid || height > MaxGrid)
                {
                    float scale = Mathf.Min((float)MaxGrid / width, (float)MaxGrid / height);
                    width = Mathf.Max(4, Mathf.RoundToInt(width * scale));
                    height = Mathf.Max(4, Mathf.RoundToInt(height * scale));
                }

                var walk = new bool[width * height];
                int open = 0;
                for (int y = 0; y < height; y++)
                {
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(y * srcH / (float)height), 0, srcH - 1);
                    int y1 = Mathf.Clamp(Mathf.CeilToInt((y + 1) * srcH / (float)height) - 1, 0, srcH - 1);
                    for (int x = 0; x < width; x++)
                    {
                        int x0 = Mathf.Clamp(Mathf.FloorToInt(x * srcW / (float)width), 0, srcW - 1);
                        int x1 = Mathf.Clamp(Mathf.CeilToInt((x + 1) * srcW / (float)width) - 1, 0, srcW - 1);
                        bool inside = false;
                        for (int sy = y0; sy <= y1 && !inside; sy++)
                        {
                            for (int sx = x0; sx <= x1; sx++)
                            {
                                if (pixels[sy * srcW + sx].a >= AlphaCut)
                                {
                                    inside = true;
                                    break;
                                }
                            }
                        }
                        walk[y * width + x] = inside;
                        if (inside) open++;
                    }
                }
                // Map sprites are often an outline plus interior art. Alpha alone
                // leaves only the stroke walkable, so a path around a tall room
                // climbs the border. Fill the closed silhouette instead.
                FillSilhouette(walk, width, height);
                open = 0;
                for (int i = 0; i < walk.Length; i++)
                {
                    if (walk[i]) open++;
                }
                if (open < 4)
                {
                    MaskMisses.Add(scene);
                    return null;
                }

                Bounds bounds = sprite.bounds;
                var mask = new Mask
                {
                    Width = width,
                    Height = height,
                    Walk = walk,
                    LocalMin = bounds.min,
                    LocalMax = bounds.max
                };
                Masks[scene] = mask;
                return mask;
            }
            catch
            {
                MaskMisses.Add(scene);
                return null;
            }
        }

        private static Color[] ReadPixels(Texture2D texture, Rect rect, int width, int height)
        {
            RenderTexture rt = null;
            Texture2D copy = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                copy = new Texture2D(texture.width, texture.height, TextureFormat.ARGB32, false);
                copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                copy.Apply();
                int x = Mathf.Clamp(Mathf.RoundToInt(rect.x), 0, Mathf.Max(0, texture.width - width));
                int y = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, Mathf.Max(0, texture.height - height));
                if (x + width > texture.width || y + height > texture.height) return null;
                return copy.GetPixels(x, y, width, height);
            }
            catch
            {
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (copy != null) Object.Destroy(copy);
            }
        }

        private static List<Vector3> Trace(Mask mask, SpriteRenderer renderer, Transform root, Vector3 start, Vector3 end)
        {
            int sx, sy, ex, ey;
            if (!ToCell(mask, renderer, root, start, out sx, out sy)) return null;
            if (!ToCell(mask, renderer, root, end, out ex, out ey)) return null;
            if (!NearestWalkable(mask, ref sx, ref sy) || !NearestWalkable(mask, ref ex, ref ey)) return null;

            var cells = Search(mask, sx, sy, ex, ey);
            if (cells == null || cells.Count == 0) return null;

            CenterPath(mask, cells);
            if (!CellsConnected(mask, cells))
            {
                cells = Search(mask, sx, sy, ex, ey);
                if (cells == null || cells.Count == 0) return null;
            }
            var raw = new List<Vector3>();
            AddPoint(raw, start);
            foreach (var cell in cells)
            {
                Vector3 point = CellToOverlay(mask, renderer, root, cell.x, cell.y);
                AddOrthogonal(raw, raw[raw.Count - 1], point);
            }
            // End on the door or marker. Do not continue past it.
            AddOrthogonal(raw, raw[raw.Count - 1], end);
            CollapseCollinear(raw);
            RemoveSpurs(raw);
            return raw;
        }

        private static void ReconnectEnds(List<Vector3> path, Vector3 start, Vector3 end)
        {
            if (path.Count == 1)
            {
                path[0] = new Vector3(start.x, start.y, -1.5f);
                AddOrthogonal(path, path[0], end);
                return;
            }
            Vector3 next = path.Count > 1 ? path[1] : end;
            Vector3 prev = path.Count > 1 ? path[path.Count - 2] : start;
            path[0] = new Vector3(start.x, start.y, -1.5f);
            path[path.Count - 1] = new Vector3(end.x, end.y, -1.5f);
            if (Mathf.Abs(path[0].x - next.x) > 0.001f && Mathf.Abs(path[0].y - next.y) > 0.001f)
            {
                path.Insert(1, new Vector3(next.x, path[0].y, -1.5f));
            }
            if (Mathf.Abs(prev.x - path[path.Count - 1].x) > 0.001f && Mathf.Abs(prev.y - path[path.Count - 1].y) > 0.001f)
            {
                path.Insert(path.Count - 1, new Vector3(path[path.Count - 1].x, prev.y, -1.5f));
            }
            CollapseCollinear(path);
        }

        private static void CenterPath(Mask mask, List<Vector2Int> cells)
        {
            if (cells == null || cells.Count < 3) return;
            int i = 1;
            while (i < cells.Count - 1)
            {
                bool horizontal = cells[i].y == cells[i - 1].y;
                bool vertical = cells[i].x == cells[i - 1].x;
                int j = i;
                while (j + 1 < cells.Count - 1
                    && ((horizontal && cells[j + 1].y == cells[i].y) || (vertical && cells[j + 1].x == cells[i].x)))
                {
                    j++;
                }
                if (horizontal || vertical) ShiftRun(mask, cells, i, j, horizontal);
                i = j + 1;
            }
        }

        private static void ShiftRun(Mask mask, List<Vector2Int> cells, int from, int to, bool horizontal)
        {
            int best = horizontal ? cells[from].y : cells[from].x;
            var valid = new List<int>();
            int spanEnd = horizontal ? mask.Height - 1 : mask.Width - 1;
            for (int candidate = 0; candidate <= spanEnd; candidate++)
            {
                bool clear = true;
                for (int i = from; i <= to && clear; i++)
                {
                    int x = horizontal ? cells[i].x : candidate;
                    int y = horizontal ? candidate : cells[i].y;
                    if (!Walk(mask, x, y) || !SpanClear(mask, cells[i].x, cells[i].y, x, y)) clear = false;
                }
                if (clear) valid.Add(candidate);
            }
            if (valid.Count == 0) return;
            best = valid[valid.Count / 2];
            Vector2Int before = cells[from - 1];
            Vector2Int after = cells[to + 1];
            Vector2Int first = horizontal ? new Vector2Int(cells[from].x, best) : new Vector2Int(best, cells[from].y);
            Vector2Int last = horizontal ? new Vector2Int(cells[to].x, best) : new Vector2Int(best, cells[to].y);
            if (Mathf.Abs(before.x - first.x) + Mathf.Abs(before.y - first.y) != 1) return;
            if (Mathf.Abs(after.x - last.x) + Mathf.Abs(after.y - last.y) != 1) return;
            for (int i = from; i <= to; i++)
            {
                cells[i] = horizontal ? new Vector2Int(cells[i].x, best) : new Vector2Int(best, cells[i].y);
            }
        }

        private static bool SpanClear(Mask mask, int x0, int y0, int x1, int y1)
        {
            int x = x0;
            int y = y0;
            while (x != x1 || y != y1)
            {
                if (x != x1) x += x1 > x ? 1 : -1;
                else y += y1 > y ? 1 : -1;
                if (!Walk(mask, x, y)) return false;
            }
            return true;
        }

        private static bool CellsConnected(Mask mask, List<Vector2Int> cells)
        {
            for (int i = 1; i < cells.Count; i++)
            {
                int dx = Mathf.Abs(cells[i].x - cells[i - 1].x);
                int dy = Mathf.Abs(cells[i].y - cells[i - 1].y);
                if (dx + dy != 1) return false;
                if (!Walk(mask, cells[i].x, cells[i].y)) return false;
            }
            return cells.Count > 0 && Walk(mask, cells[0].x, cells[0].y);
        }

        private static List<Vector2Int> Search(Mask mask, int sx, int sy, int ex, int ey)
        {
            int w = mask.Width;
            int h = mask.Height;
            int n = w * h;
            var came = new int[n];
            var seen = new bool[n];
            for (int i = 0; i < n; i++) came[i] = -1;

            int start = sy * w + sx;
            int goal = ey * w + ex;
            var queue = new Queue<int>();
            queue.Enqueue(start);
            seen[start] = true;
            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (current == goal) break;
                int x = current % w;
                int y = current / w;
                for (int i = 0; i < 4; i++)
                {
                    int nx = x + dx[i];
                    int ny = y + dy[i];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int next = ny * w + nx;
                    if (!mask.Walk[next] || seen[next]) continue;
                    seen[next] = true;
                    came[next] = current;
                    queue.Enqueue(next);
                }
            }

            if (!seen[goal]) return null;
            var cells = new List<Vector2Int>();
            for (int at = goal; at >= 0; at = came[at])
            {
                cells.Add(new Vector2Int(at % w, at / w));
                if (at == start) break;
            }
            cells.Reverse();
            return cells;
        }

        private static void AddOrthogonal(List<Vector3> points, Vector3 from, Vector3 to)
        {
            AddPoint(points, from);
            if (Mathf.Abs(from.x - to.x) > 0.001f && Mathf.Abs(from.y - to.y) > 0.001f)
            {
                AddPoint(points, new Vector3(to.x, from.y, -1.5f));
            }
            AddPoint(points, to);
        }

        private static void AddPoint(List<Vector3> points, Vector3 point)
        {
            var p = new Vector3(point.x, point.y, -1.5f);
            if (points.Count > 0 && (points[points.Count - 1] - p).sqrMagnitude < 0.0001f) return;
            points.Add(p);
        }

        private static void CollapseCollinear(List<Vector3> points)
        {
            for (int i = points.Count - 2; i >= 1; i--)
            {
                Vector3 a = points[i - 1];
                Vector3 b = points[i];
                Vector3 c = points[i + 1];
                bool vertical = Mathf.Abs(a.x - b.x) < 0.001f && Mathf.Abs(b.x - c.x) < 0.001f;
                bool horizontal = Mathf.Abs(a.y - b.y) < 0.001f && Mathf.Abs(b.y - c.y) < 0.001f;
                if (vertical || horizontal) points.RemoveAt(i);
            }
        }

        private static bool ToCell(Mask mask, SpriteRenderer renderer, Transform root, Vector3 overlay, out int x, out int y)
        {
            x = 0;
            y = 0;
            Vector3 world = root.TransformPoint(overlay);
            Vector3 local = renderer.transform.InverseTransformPoint(world);
            float u = Mathf.InverseLerp(mask.LocalMin.x, mask.LocalMax.x, local.x);
            float v = Mathf.InverseLerp(mask.LocalMin.y, mask.LocalMax.y, local.y);
            x = Mathf.Clamp(Mathf.FloorToInt(u * mask.Width), 0, mask.Width - 1);
            y = Mathf.Clamp(Mathf.FloorToInt(v * mask.Height), 0, mask.Height - 1);
            return true;
        }

        private static Vector3 CellToOverlay(Mask mask, SpriteRenderer renderer, Transform root, int x, int y)
        {
            float u = (x + 0.5f) / mask.Width;
            float v = (y + 0.5f) / mask.Height;
            Vector3 local = new Vector3(
                Mathf.Lerp(mask.LocalMin.x, mask.LocalMax.x, u),
                Mathf.Lerp(mask.LocalMin.y, mask.LocalMax.y, v),
                0f);
            Vector3 world = renderer.transform.TransformPoint(local);
            Vector3 overlay = root.InverseTransformPoint(world);
            return new Vector3(overlay.x, overlay.y, -1.5f);
        }

        private static bool NearestWalkable(Mask mask, ref int x, ref int y)
        {
            if (Inside(mask, x, y) && mask.Walk[y * mask.Width + x]) return true;
            int best = int.MaxValue;
            int bx = x;
            int by = y;
            bool found = false;
            for (int yy = 0; yy < mask.Height; yy++)
            {
                for (int xx = 0; xx < mask.Width; xx++)
                {
                    if (!mask.Walk[yy * mask.Width + xx]) continue;
                    int d = (xx - x) * (xx - x) + (yy - y) * (yy - y);
                    if (d < best)
                    {
                        best = d;
                        bx = xx;
                        by = yy;
                        found = true;
                    }
                }
            }
            if (!found) return false;
            x = bx;
            y = by;
            return true;
        }

        private static bool NearestEdge(Mask mask, int x, int y, string dir, out int bx, out int by)
        {
            bx = -1;
            by = -1;
            int best = int.MaxValue;
            for (int yy = 0; yy < mask.Height; yy++)
            {
                for (int xx = 0; xx < mask.Width; xx++)
                {
                    if (!mask.Walk[yy * mask.Width + xx]) continue;
                    if (!IsEdge(mask, xx, yy, dir)) continue;
                    int d = (xx - x) * (xx - x) + (yy - y) * (yy - y);
                    if (d < best)
                    {
                        best = d;
                        bx = xx;
                        by = yy;
                    }
                }
            }
            return bx >= 0;
        }

        private static void FillSilhouette(bool[] walk, int width, int height)
        {
            var closed = new bool[walk.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!walk[y * width + x]) continue;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int nx = x + ox;
                            int ny = y + oy;
                            if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                            closed[ny * width + nx] = true;
                        }
                    }
                }
            }

            var exterior = new bool[walk.Length];
            var queue = new Queue<int>();
            for (int x = 0; x < width; x++)
            {
                SeedExterior(closed, exterior, queue, width, height, x, 0);
                SeedExterior(closed, exterior, queue, width, height, x, height - 1);
            }
            for (int y = 0; y < height; y++)
            {
                SeedExterior(closed, exterior, queue, width, height, 0, y);
                SeedExterior(closed, exterior, queue, width, height, width - 1, y);
            }

            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                int x = current % width;
                int y = current / width;
                for (int i = 0; i < 4; i++)
                {
                    int nx = x + dx[i];
                    int ny = y + dy[i];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    int next = ny * width + nx;
                    if (closed[next] || exterior[next]) continue;
                    exterior[next] = true;
                    queue.Enqueue(next);
                }
            }

            int filled = 0;
            for (int i = 0; i < walk.Length; i++)
            {
                walk[i] = !exterior[i];
                if (walk[i]) filled++;
            }
            // A fully open sprite has no exterior. Keep the original alpha mask.
            if (filled == walk.Length)
            {
                for (int i = 0; i < walk.Length; i++) walk[i] = closed[i];
            }
        }

        private static void SeedExterior(bool[] closed, bool[] exterior, Queue<int> queue, int width, int height, int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            int index = y * width + x;
            if (closed[index] || exterior[index]) return;
            exterior[index] = true;
            queue.Enqueue(index);
        }

        private static bool IsEdge(Mask mask, int x, int y, string dir)
        {
            if (dir == "Left") return !Walk(mask, x - 1, y);
            if (dir == "Right") return !Walk(mask, x + 1, y);
            if (dir == "Top") return !Walk(mask, x, y + 1);
            if (dir == "Bot") return !Walk(mask, x, y - 1);
            return !Walk(mask, x - 1, y) || !Walk(mask, x + 1, y) || !Walk(mask, x, y + 1) || !Walk(mask, x, y - 1);
        }

        private static bool Walk(Mask mask, int x, int y)
        {
            return Inside(mask, x, y) && mask.Walk[y * mask.Width + x];
        }

        private static bool Inside(Mask mask, int x, int y)
        {
            return x >= 0 && y >= 0 && x < mask.Width && y < mask.Height;
        }

        private static List<Vector3> OrthogonalFallback(Vector3 start, Vector3 end)
        {
            var path = new List<Vector3>();
            AddOrthogonal(path, start, end);
            return path;
        }

        private static string Quant(Vector3 point)
        {
            return point.x.ToString("0.00") + "," + point.y.ToString("0.00");
        }

        private static string TransformKey(Transform root)
        {
            if (root == null) return "";
            Vector3 p = root.position;
            Vector3 s = root.lossyScale;
            return p.x.ToString("0.00") + "," + p.y.ToString("0.00") + "," + s.x.ToString("0.00");
        }
    }
}
