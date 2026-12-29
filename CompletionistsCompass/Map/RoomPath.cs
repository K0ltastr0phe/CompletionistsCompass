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

        public static void Append(List<Vector3> points, string scene, Vector3 start, Vector3 end, SpriteRenderer renderer, Transform root)
        {
            var path = Find(scene, start, end, renderer, root);
            foreach (var point in path)
            {
                if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude < 0.0001f) continue;
                points.Add(point);
            }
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
                    exact[0] = new Vector3(start.x, start.y, -1.5f);
                    exact[exact.Count - 1] = new Vector3(end.x, end.y, -1.5f);
                }
                return exact;
            }

            List<Vector3> path = null;
            Mask mask = GetMask(scene, renderer);
            if (mask != null && root != null && renderer != null)
            {
                path = Trace(mask, renderer, root, start, end);
            }
            if (path == null || path.Count < 2)
            {
                path = OrthogonalFallback(start, end, renderer, root);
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
                    int sy = Mathf.Clamp(Mathf.FloorToInt((y + 0.5f) * srcH / height), 0, srcH - 1);
                    for (int x = 0; x < width; x++)
                    {
                        int sx = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) * srcW / width), 0, srcW - 1);
                        bool inside = pixels[sy * srcW + sx].a >= AlphaCut;
                        walk[y * width + x] = inside;
                        if (inside) open++;
                    }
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

            var cells = AStar(mask, sx, sy, ex, ey);
            if (cells == null || cells.Count == 0) return null;

            var raw = new List<Vector3>();
            raw.Add(new Vector3(start.x, start.y, -1.5f));
            foreach (var cell in cells)
            {
                raw.Add(CellToOverlay(mask, renderer, root, cell.x, cell.y));
            }
            raw.Add(new Vector3(end.x, end.y, -1.5f));
            return Simplify(raw, mask, renderer, root);
        }

        private static List<Vector2Int> AStar(Mask mask, int sx, int sy, int ex, int ey)
        {
            int w = mask.Width;
            int h = mask.Height;
            int n = w * h;
            var came = new int[n];
            var cost = new float[n];
            var closed = new bool[n];
            for (int i = 0; i < n; i++)
            {
                came[i] = -1;
                cost[i] = float.PositiveInfinity;
            }

            int start = sy * w + sx;
            int goal = ey * w + ex;
            cost[start] = 0f;
            var open = new List<int> { start };

            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

            while (open.Count > 0)
            {
                int best = 0;
                float bestScore = float.PositiveInfinity;
                for (int i = 0; i < open.Count; i++)
                {
                    int idx = open[i];
                    int cx = idx % w;
                    int cy = idx / w;
                    float score = cost[idx] + Mathf.Abs(cx - ex) + Mathf.Abs(cy - ey);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = i;
                    }
                }
                int current = open[best];
                open.RemoveAt(best);
                if (closed[current]) continue;
                closed[current] = true;
                if (current == goal) break;

                int x = current % w;
                int y = current / w;
                for (int i = 0; i < 8; i++)
                {
                    int nx = x + dx[i];
                    int ny = y + dy[i];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int next = ny * w + nx;
                    if (!mask.Walk[next] || closed[next]) continue;
                    if (dx[i] != 0 && dy[i] != 0)
                    {
                        if (!mask.Walk[y * w + nx] || !mask.Walk[ny * w + x]) continue;
                    }
                    float step = (dx[i] != 0 && dy[i] != 0) ? 1.4142f : 1f;
                    float nextCost = cost[current] + step;
                    if (nextCost + 0.0001f >= cost[next]) continue;
                    cost[next] = nextCost;
                    came[next] = current;
                    open.Add(next);
                }
            }

            if (came[goal] < 0 && goal != start) return null;
            var cells = new List<Vector2Int>();
            for (int at = goal; at >= 0; at = came[at])
            {
                cells.Add(new Vector2Int(at % w, at / w));
                if (at == start) break;
            }
            cells.Reverse();
            return cells;
        }

        private static List<Vector3> Simplify(List<Vector3> raw, Mask mask, SpriteRenderer renderer, Transform root)
        {
            if (raw.Count <= 2) return raw;
            var kept = new List<Vector3> { raw[0] };
            int anchor = 0;
            for (int i = 2; i < raw.Count; i++)
            {
                if (!SegmentWalkable(mask, renderer, root, raw[anchor], raw[i]))
                {
                    kept.Add(raw[i - 1]);
                    anchor = i - 1;
                }
            }
            kept.Add(raw[raw.Count - 1]);
            return kept;
        }

        private static bool SegmentWalkable(Mask mask, SpriteRenderer renderer, Transform root, Vector3 a, Vector3 b)
        {
            int steps = 8;
            for (int i = 1; i < steps; i++)
            {
                float t = i / (float)steps;
                Vector3 p = Vector3.Lerp(a, b, t);
                int x, y;
                if (!ToCell(mask, renderer, root, p, out x, out y)) return false;
                if (x < 0 || y < 0 || x >= mask.Width || y >= mask.Height) return false;
                if (!mask.Walk[y * mask.Width + x]) return false;
            }
            return true;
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
            if (mask.Walk[y * mask.Width + x]) return true;
            int best = int.MaxValue;
            int bx = x;
            int by = y;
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
                    }
                }
            }
            if (best == int.MaxValue) return false;
            x = bx;
            y = by;
            return true;
        }

        private static List<Vector3> OrthogonalFallback(Vector3 start, Vector3 end, SpriteRenderer renderer, Transform root)
        {
            var path = new List<Vector3>();
            path.Add(new Vector3(start.x, start.y, -1.5f));
            Vector3 corner = new Vector3(end.x, start.y, -1.5f);
            if (renderer != null && root != null && !InsideBounds(renderer, root, corner))
            {
                corner = new Vector3(start.x, end.y, -1.5f);
            }
            if ((corner - start).sqrMagnitude > 0.0001f && (corner - end).sqrMagnitude > 0.0001f)
            {
                path.Add(corner);
            }
            path.Add(new Vector3(end.x, end.y, -1.5f));
            return path;
        }

        private static bool InsideBounds(SpriteRenderer renderer, Transform root, Vector3 overlay)
        {
            if (renderer.sprite == null) return true;
            Vector3 local = renderer.transform.InverseTransformPoint(root.TransformPoint(overlay));
            Bounds bounds = renderer.sprite.bounds;
            return local.x >= bounds.min.x && local.x <= bounds.max.x && local.y >= bounds.min.y && local.y <= bounds.max.y;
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
