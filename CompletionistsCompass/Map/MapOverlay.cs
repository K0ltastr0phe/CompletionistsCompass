using System.Collections.Generic;
using MapChanger;
using MapChanger.Map;
using UnityEngine;

namespace CompletionistsCompass
{
    internal static class MapOverlay
    {
        private static GameObject _root;
        private static GameObject _pin;
        private static Transform _mapRoot;
        private static readonly List<LineRenderer> _lines = new List<LineRenderer>();
        private static Sprite _pinSprite;
        private static string _lastKey = "";
        private static bool _mapOpen;
        private static readonly HashSet<string> RouteScenes = new HashSet<string>();
        private static LineRenderer _routeLine;
        private static readonly List<Vector3> _routePoints = new List<Vector3>();
        private static readonly System.Reflection.BindingFlags MapFlags =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        public static bool IsOpen
        {
            get { return _mapOpen; }
        }

        public static bool TryWorldOnMap(Vector3 world, out Vector3 local)
        {
            local = Vector3.zero;
            if (_root == null) return false;
            local = _root.transform.InverseTransformPoint(world);
            return true;
        }

        public static List<Vector3> RoutePoints()
        {
            return new List<Vector3>(_routePoints);
        }

        public static bool RouteLeavesRooms(RoutePlan plan)
        {
            if (plan == null || plan.Scenes == null || _routePoints.Count < 2) return false;
            for (int i = 1; i < _routePoints.Count; i++)
            {
                Vector3 a = _routePoints[i - 1];
                Vector3 b = _routePoints[i];
                int samples = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.15f));
                for (int s = 0; s <= samples; s++)
                {
                    Vector3 point = Vector3.Lerp(a, b, s / (float)samples);
                    if (!InsideAnyRoom(plan, point)) return true;
                }
            }
            return false;
        }

        private static bool InsideAnyRoom(RoutePlan plan, Vector3 point)
        {
            foreach (var scene in plan.Scenes)
            {
                Vector3 center;
                Vector2 size;
                if (!TryRoomRect(scene, out center, out size)) continue;
                if (Mathf.Abs(point.x - center.x) <= size.x * 0.55f && Mathf.Abs(point.y - center.y) <= size.y * 0.55f)
                {
                    return true;
                }
            }
            return false;
        }

        public static void EnsureMap()
        {
            if (_root != null) return;
            try
            {
                var maps = Resources.FindObjectsOfTypeAll<GameMap>();
                if (maps == null) return;
                foreach (var map in maps)
                {
                    if (map == null) continue;
                    Attach(map.gameObject);
                    if (_root != null) return;
                }
            }
            catch
            {
            }
        }

        public static void CaptureRoute()
        {
            EnsureMap();
            if (_root == null) return;
            bool wasOpen = _mapOpen;
            _mapOpen = true;
            Refresh(true);
            _mapOpen = wasOpen || _mapOpen;
        }

        public static void SetMapOpen(bool open)
        {
            _mapOpen = open;
            if (_root != null && !open) _root.SetActive(false);
            if (open) Refresh(true);
        }

        public static void Attach(GameObject goMap)
        {
            Clear();
            if (goMap == null) return;
            _mapRoot = goMap.transform;
            _root = new GameObject("CompletionistsCompass Overlay");
            _root.transform.SetParent(_mapRoot, false);
            _root.transform.localPosition = Vector3.zero;
            _root.transform.localRotation = Quaternion.identity;
            _root.transform.localScale = Vector3.one;
            _root.layer = 5;
            _pin = CreatePin(_root.transform);
            _mapOpen = false;
            _root.SetActive(false);
        }

        public static void Clear()
        {
            _mapOpen = false;
            _lines.Clear();
            if (_root != null)
            {
                Object.Destroy(_root);
            }
            _root = null;
            _pin = null;
            _mapRoot = null;
            _routeLine = null;
            _routePoints.Clear();
            _lastKey = "";
            RoomPath.Clear();
        }

        public static void Refresh(bool force = false)
        {
            if (_root == null) return;
            bool show = _mapOpen && CompassMod.GS.ShowRouteOnMap && MapIntegration.Available;
            _root.SetActive(show);
            if (!show) return;

            var plan = CompassState.CurrentPlan;
            var target = RouteCatalog.Get(CompassState.SelectedStep);
            // Include map openness in the key so quick-map and world-map transforms are resampled.
            string key = (plan == null ? "" : string.Join(">", plan.Scenes.ToArray()))
                + "|" + CompassState.SelectedStep
                + "|" + (_mapOpen ? "open" : "closed")
                + "|" + MapTransformKey();
            if (!force && key == _lastKey)
            {
                UpdateLiveStart();
                return;
            }
            _lastKey = key;
            RouteScenes.Clear();
            if (plan != null && plan.Scenes != null)
            {
                foreach (var scene in plan.Scenes) RouteScenes.Add(scene);
            }

            PlacePin(target, CompassState.CurrentPlan);
            DrawRoute(plan);
        }

        private static void UpdateLiveStart()
        {
            if (_routeLine == null || _routePoints.Count == 0) return;
            Vector3 live;
            if (!TryLiveLocalPosition(out live)) return;
            if ((_routePoints[0] - live).sqrMagnitude < 0.0004f) return;
            var plan = CompassState.CurrentPlan;
            if (plan == null) return;
            DrawRoute(plan);
        }

        public static Vector4? ColorForScene(string scene)
        {
            if (!CompassMod.GS.ShowRouteOnMap || string.IsNullOrEmpty(scene)) return null;
            var plan = CompassState.CurrentPlan;
            if (plan == null || plan.Scenes == null || plan.Scenes.Count == 0) return null;

            string canonical = RouteCatalog.CanonicalScene(scene);
            string pinScene = plan.TargetScene;
            if (string.IsNullOrEmpty(pinScene))
            {
                var target = RouteCatalog.Get(CompassState.SelectedStep);
                pinScene = target != null ? target.Scene : "";
            }
            if (!string.IsNullOrEmpty(pinScene) && (scene == pinScene || canonical == RouteCatalog.CanonicalScene(pinScene)))
            {
                return new Vector4(1f, 0.72f, 0.2f, 1f);
            }
            if (plan.Scenes.Count > 0 && (scene == plan.Scenes[0] || canonical == plan.Scenes[0]))
            {
                return new Vector4(0.45f, 0.85f, 1f, 1f);
            }
            if (RouteScenes.Contains(scene) || RouteScenes.Contains(canonical))
            {
                return new Vector4(0.95f, 0.82f, 0.35f, 1f);
            }
            return null;
        }

        private static void PlacePin(RouteStep target, RoutePlan plan)
        {
            if (_pin == null) return;
            string scene = plan != null && !string.IsNullOrEmpty(plan.TargetScene) ? plan.TargetScene : (target != null ? target.Scene : "");
            if (string.IsNullOrEmpty(scene))
            {
                _pin.SetActive(false);
                return;
            }

            Vector3 local;
            if (!TryRoomLocalPosition(scene, out local))
            {
                _pin.SetActive(false);
                return;
            }

            _pin.SetActive(true);
            _pin.transform.localPosition = new Vector3(local.x, local.y, -1.6f);
        }

        private static void DrawRoute(RoutePlan plan)
        {
            foreach (var line in _lines)
            {
                if (line != null) Object.Destroy(line.gameObject);
            }
            _lines.Clear();
            if (plan == null || !plan.Found || plan.Scenes == null || plan.Scenes.Count < 1) return;

            var points = BuildRoutePoints(plan);
            RoomPath.RemoveSpurs(points);
            ForceOrthogonal(points);
            if (points.Count < 2) return;
            _routePoints.Clear();
            _routePoints.AddRange(points);

            var go = new GameObject("Compass Route");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.layer = 5;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = points.Count;
            lr.SetPositions(points.ToArray());
            lr.startWidth = 0.08f;
            lr.endWidth = 0.08f;
            lr.numCapVertices = 4;
            lr.sortingLayerName = "HUD";
            lr.material = new Material(Shader.Find("Sprites/Default"));
            var color = plan.Partial ? new Color(1f, 0.55f, 0.2f, 0.9f) : new Color(1f, 0.84f, 0.3f, 0.95f);
            lr.startColor = color;
            lr.endColor = color;
            _lines.Add(lr);
            _routeLine = lr;
            DrawMissingRoomDashes(plan, points);
        }

        private static void DrawMissingRoomDashes(RoutePlan plan, List<Vector3> points)
        {
            if (plan == null || points.Count < 2) return;
            // Rooms with no map sprite are drawn again as a dashed orthogonal line.
            foreach (var scene in plan.Scenes)
            {
                var renderer = FindSprite(FindRoomTransform(scene));
                if (renderer != null && renderer.sprite != null) continue;
                Vector3 center;
                if (!TryRoomLocalPosition(scene, out center)) continue;
                for (int i = 1; i < points.Count; i++)
                {
                    if ((points[i] - center).sqrMagnitude > 4f && (points[i - 1] - center).sqrMagnitude > 4f) continue;
                    DrawDashedSegment(points[i - 1], points[i], planColor(plan));
                }
            }
        }

        private static void DrawDashedSegment(Vector3 a, Vector3 b, Color color)
        {
            float length = Vector3.Distance(a, b);
            if (length < 0.01f || _root == null) return;
            int dashes = Mathf.Max(1, Mathf.RoundToInt(length / 0.18f));
            for (int d = 0; d < dashes; d += 2)
            {
                float t0 = d / (float)dashes;
                float t1 = Mathf.Min(1f, (d + 1) / (float)dashes);
                var go = new GameObject("Compass Route Dash");
                go.transform.SetParent(_root.transform, false);
                go.layer = 5;
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.SetPosition(0, Vector3.Lerp(a, b, t0));
                lr.SetPosition(1, Vector3.Lerp(a, b, t1));
                lr.startWidth = 0.08f;
                lr.endWidth = 0.08f;
                lr.sortingLayerName = "HUD";
                lr.material = new Material(Shader.Find("Sprites/Default"));
                lr.startColor = color;
                lr.endColor = color;
                _lines.Add(lr);
            }
        }

        private static List<Vector3> BuildRoutePoints(RoutePlan plan)
        {
            var points = new List<Vector3>();
            Vector3 live;
            bool haveLive = TryLiveLocalPosition(out live);
            Vector3 cursor = haveLive ? live : Vector3.zero;
            bool haveCursor = haveLive;

            var scenes = new List<string>(plan.Scenes);
            string liveScene = CurrentRouteScene();
            if (!string.IsNullOrEmpty(liveScene) && (scenes.Count == 0 || RouteCatalog.CanonicalScene(scenes[0]) != liveScene))
            {
                scenes.Insert(0, liveScene);
            }

            for (int i = 0; i < scenes.Count; i++)
            {
                string scene = scenes[i];
                Vector3 entry;
                if (i == 0 && haveLive)
                {
                    entry = live;
                }
                else if (i > 0 && TryBestDoor(plan, scene, scenes[i - 1], haveCursor ? cursor : Vector3.zero, out entry))
                {
                }
                else if (!TryRoomLocalPosition(scene, out entry))
                {
                    continue;
                }

                Vector3 exit;
                if (i < scenes.Count - 1)
                {
                    if (!TryBestDoor(plan, scene, scenes[i + 1], entry, out exit) && !TryRoomLocalPosition(scene, out exit))
                    {
                        continue;
                    }
                }
                else
                {
                    string pinScene = plan != null && !string.IsNullOrEmpty(plan.TargetScene) ? plan.TargetScene : "";
                    if (string.IsNullOrEmpty(pinScene))
                    {
                        var target = RouteCatalog.Get(CompassState.SelectedStep);
                        pinScene = target != null ? target.Scene : "";
                    }
                    bool reachedPin = !string.IsNullOrEmpty(pinScene)
                        && (scene == pinScene || RouteCatalog.CanonicalScene(scene) == RouteCatalog.CanonicalScene(pinScene));
                    // A partial route stops in the last reachable room. Do not
                    // stretch that room's line across the map to the pin.
                    if (!reachedPin || !TryRoomLocalPosition(pinScene, out exit))
                    {
                        if (!TryRoomLocalPosition(scene, out exit)) exit = entry;
                    }
                }

                SpriteRenderer renderer = FindSprite(FindRoomTransform(scene));
                if (points.Count > 0 && (points[points.Count - 1] - entry).sqrMagnitude > 4f)
                {
                    if (CompassMod.Instance != null)
                    {
                        CompassMod.Instance.Log("No known path: " + scenes[i - 1] + " does not meet " + scene + ".");
                    }
                    points.Clear();
                    return points;
                }
                int before = points.Count;
                RoomPath.Append(points, scene, entry, exit, renderer, _root != null ? _root.transform : null);
                if (points.Count == before)
                {
                    if (CompassMod.Instance != null)
                    {
                        CompassMod.Instance.Log("No known path inside " + scene + ".");
                    }
                    points.Clear();
                    return points;
                }
                cursor = exit;
                haveCursor = true;
            }
            return points;
        }

        private static Color planColor(RoutePlan plan)
        {
            return plan != null && plan.Partial ? new Color(1f, 0.55f, 0.2f, 0.9f) : new Color(1f, 0.84f, 0.3f, 0.95f);
        }

        private static string CurrentRouteScene()
        {
            try
            {
                if (GameManager.instance == null) return "";
                string scene = RouteCatalog.CanonicalScene(GameManager.instance.sceneName);
                return RouteEngineHost.KnowsScene(scene) ? scene : "";
            }
            catch
            {
                return "";
            }
        }

        private static void ForceOrthogonal(List<Vector3> points)
        {
            for (int i = 1; i < points.Count; i++)
            {
                Vector3 a = points[i - 1];
                Vector3 b = points[i];
                if (Mathf.Abs(a.x - b.x) < 0.001f || Mathf.Abs(a.y - b.y) < 0.001f) continue;
                points.Insert(i, new Vector3(b.x, a.y, -1.5f));
                i++;
            }
        }

        private static bool TryBestDoor(RoutePlan plan, string scene, string otherScene, Vector3 near, out Vector3 local)
        {
            local = Vector3.zero;
            var engine = RouteEngineHost.Engine;
            if (engine == null) return false;

            string planned = PlannedTransition(plan, scene, otherScene);
            if (!string.IsNullOrEmpty(planned))
            {
                string doorScene, dir, gate, target;
                if (engine.TryGetTransition(planned, out doorScene, out dir, out gate, out target)
                    && TryDoorLocal(scene, dir, gate, otherScene, out local))
                {
                    return true;
                }
            }

            var terms = engine.TransitionsLeavingToward(RouteCatalog.CanonicalScene(scene), RouteCatalog.CanonicalScene(otherScene));
            if (terms.Count == 0)
            {
                terms = engine.TransitionsLeavingToward(scene, otherScene);
            }
            bool found = false;
            float best = float.MaxValue;
            foreach (var term in terms)
            {
                string doorScene, dir, gate, target;
                if (!engine.TryGetTransition(term, out doorScene, out dir, out gate, out target)) continue;
                Vector3 candidate;
                if (!TryDoorLocal(scene, dir, gate, otherScene, out candidate)) continue;
                float d = (candidate - near).sqrMagnitude;
                if (!found || d < best)
                {
                    best = d;
                    local = candidate;
                    found = true;
                }
            }
            return found;
        }

        private static string PlannedTransition(RoutePlan plan, string fromScene, string toScene)
        {
            var engine = RouteEngineHost.Engine;
            if (engine == null || plan == null || plan.Terms == null) return null;
            string from = RouteCatalog.CanonicalScene(fromScene);
            string to = RouteCatalog.CanonicalScene(toScene);
            foreach (var term in plan.Terms)
            {
                string scene, dir, gate, target;
                if (!engine.TryGetTransition(term, out scene, out dir, out gate, out target)) continue;
                if (RouteCatalog.CanonicalScene(scene) != from && scene != fromScene) continue;
                if (string.IsNullOrEmpty(target)) continue;
                string targetScene = engine.SceneOf(target);
                if (targetScene == to || RouteCatalog.CanonicalScene(targetScene) == to) return term;
            }
            return null;
        }

        private static bool TryDoorLocal(string scene, string dir, string gate, string otherScene, out Vector3 local)
        {
            local = Vector3.zero;
            if (TryLoadedTransitionLocal(scene, gate, out local)) return true;

            Vector3 center;
            Vector2 size;
            if (!TryRoomRect(scene, out center, out size)) return false;

            string d = dir ?? "";
            float x = center.x;
            float y = center.y;
            if (d == "Left") x = center.x - size.x * 0.5f;
            else if (d == "Right") x = center.x + size.x * 0.5f;
            else if (d == "Top") y = center.y + size.y * 0.5f;
            else if (d == "Bot") y = center.y - size.y * 0.5f;

            Vector3 neighbor;
            if (!string.IsNullOrEmpty(otherScene) && TryRoomLocalPosition(otherScene, out neighbor))
            {
                // The connecting room is the best stand-in for the real transition
                // when that room is not loaded. Snap later uses this point.
                if (d == "Left" || d == "Right")
                {
                    y = Mathf.Clamp(neighbor.y, center.y - size.y * 0.45f, center.y + size.y * 0.45f);
                }
                else if (d == "Top" || d == "Bot")
                {
                    x = Mathf.Clamp(neighbor.x, center.x - size.x * 0.45f, center.x + size.x * 0.45f);
                }
            }
            else
            {
                int index = GateIndex(gate);
                if (index > 1)
                {
                    if (d == "Left" || d == "Right")
                    {
                        y += size.y * 0.18f * (index - 1);
                        y = Mathf.Clamp(y, center.y - size.y * 0.45f, center.y + size.y * 0.45f);
                    }
                    else if (d == "Top" || d == "Bot")
                    {
                        x += size.x * 0.18f * (index - 1);
                        x = Mathf.Clamp(x, center.x - size.x * 0.45f, center.x + size.x * 0.45f);
                    }
                }
            }

            local = new Vector3(x, y, -1.5f);
            SpriteRenderer renderer = FindSprite(FindRoomTransform(scene));
            local = RoomPath.SnapDoor(scene, local, d, renderer, _root != null ? _root.transform : null);
            return true;
        }

        private static bool TryRoomRect(string scene, out Vector3 center, out Vector2 size)
        {
            center = Vector3.zero;
            size = Vector2.zero;
            Transform room = FindRoomTransform(scene);
            var sr = FindSprite(room);
            if (sr == null || sr.sprite == null || _root == null) return false;

            // Same rectangle GameMap uses for the compass: sprite size centered on the room transform.
            center = _root.transform.InverseTransformPoint(sr.transform.position);
            Vector3 bounds = sr.sprite.bounds.size;
            Vector3 corner = _root.transform.InverseTransformPoint(sr.transform.TransformPoint(sr.sprite.bounds.center + sr.sprite.bounds.extents));
            Vector3 opposite = _root.transform.InverseTransformPoint(sr.transform.TransformPoint(sr.sprite.bounds.center - sr.sprite.bounds.extents));
            size = new Vector2(Mathf.Abs(corner.x - opposite.x), Mathf.Abs(corner.y - opposite.y));
            if (size.x < 0.001f || size.y < 0.001f)
            {
                size = new Vector2(Mathf.Abs(bounds.x), Mathf.Abs(bounds.y));
            }
            return size.x > 0.001f && size.y > 0.001f;
        }

        private static bool TryLoadedTransitionLocal(string scene, string gate, out Vector3 local)
        {
            local = Vector3.zero;
            if (string.IsNullOrEmpty(gate) || GameManager.instance == null) return false;
            string current = GameManager.instance.sceneName;
            if (RouteCatalog.CanonicalScene(current) != RouteCatalog.CanonicalScene(scene) && current != scene) return false;

            TransitionPoint match = null;
            var points = Resources.FindObjectsOfTypeAll<TransitionPoint>();
            if (points == null) return false;
            foreach (var point in points)
            {
                if (point == null || point.gameObject == null) continue;
                if (point.gameObject.name != gate) continue;
                string pointScene = point.gameObject.scene.name;
                if (pointScene != current && RouteCatalog.CanonicalScene(pointScene) != RouteCatalog.CanonicalScene(scene)) continue;
                match = point;
                break;
            }
            if (match == null) return false;
            if (!TryMapWorldIntoRoom(scene, match.transform.position, out local)) return false;
            SpriteRenderer renderer = FindSprite(FindRoomTransform(scene));
            local = RoomPath.SnapDoor(scene, local, "", renderer, _root != null ? _root.transform : null);
            return true;
        }

        private static bool TryMapWorldIntoRoom(string scene, Vector3 world, out Vector3 local)
        {
            local = Vector3.zero;
            Vector3 center;
            Vector2 size;
            if (!TryRoomRect(scene, out center, out size)) return false;
            GameMap map = _mapRoot != null ? _mapRoot.GetComponent<GameMap>() : null;
            float width = GameManager.instance != null ? GameManager.instance.GetSceneWidth() : 0f;
            float height = GameManager.instance != null ? GameManager.instance.GetSceneHeight() : 0f;
            float offsetX = 0f;
            float offsetY = 0f;
            if (map != null)
            {
                width = ReadFloat(map, "sceneWidth", width);
                height = ReadFloat(map, "sceneHeight", height);
                offsetX = ReadFloat(map, "originOffsetX", 0f);
                offsetY = ReadFloat(map, "originOffsetY", 0f);
            }
            if (width <= 0.01f || height <= 0.01f) return false;

            // GameMap compass formula: room center, sprite size, hero/door world position plus origin offset.
            float u = Mathf.Clamp01((world.x + offsetX) / width);
            float v = Mathf.Clamp01((world.y + offsetY) / height);
            local = new Vector3(
                center.x - size.x * 0.5f + u * size.x,
                center.y - size.y * 0.5f + v * size.y,
                -1.5f);
            return true;
        }

        private static int GateIndex(string gate)
        {
            if (string.IsNullOrEmpty(gate)) return 1;
            int n = 0;
            bool any = false;
            for (int i = 0; i < gate.Length; i++)
            {
                if (gate[i] >= '0' && gate[i] <= '9')
                {
                    any = true;
                    n = n * 10 + (gate[i] - '0');
                }
            }
            return any ? n : 1;
        }

        private static bool TryLiveLocalPosition(out Vector3 local)
        {
            local = Vector3.zero;
            if (_root == null) return false;
            try
            {
                GameMap map = _mapRoot != null ? _mapRoot.GetComponent<GameMap>() : null;
                if (map != null)
                {
                    var iconField = typeof(GameMap).GetField("compassIcon", MapFlags);
                    var icon = iconField != null ? iconField.GetValue(map) as GameObject : null;
                    if (icon == null)
                    {
                        var t = iconField != null ? iconField.GetValue(map) as Transform : null;
                        if (t != null) icon = t.gameObject;
                    }
                    if (icon != null && icon.activeInHierarchy)
                    {
                        local = _root.transform.InverseTransformPoint(icon.transform.position);
                        return true;
                    }
                }

                if (HeroController.instance == null || GameManager.instance == null) return false;
                string scene = GameManager.instance.sceneName;
                Transform room = FindRoomTransform(scene);
                var sr = FindSprite(room);
                if (sr == null || sr.sprite == null) return false;

                float width = GameManager.instance.GetSceneWidth();
                float height = GameManager.instance.GetSceneHeight();
                if (map != null)
                {
                    width = ReadFloat(map, "sceneWidth", width);
                    height = ReadFloat(map, "sceneHeight", height);
                }
                if (width <= 0.01f || height <= 0.01f) return false;

                Vector3 hero = HeroController.instance.transform.position;
                float u = Mathf.Clamp01(hero.x / width);
                float v = Mathf.Clamp01(hero.y / height);
                Bounds b = sr.sprite.bounds;
                Vector3 worldMin = sr.transform.TransformPoint(b.min);
                Vector3 worldMax = sr.transform.TransformPoint(b.max);
                Vector3 world = new Vector3(
                    Mathf.Lerp(worldMin.x, worldMax.x, u),
                    Mathf.Lerp(worldMin.y, worldMax.y, v),
                    sr.transform.position.z);
                local = _root.transform.InverseTransformPoint(world);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static float ReadFloat(object obj, string field, float fallback)
        {
            try
            {
                var f = obj.GetType().GetField(field, MapFlags);
                if (f == null) return fallback;
                return System.Convert.ToSingle(f.GetValue(obj));
            }
            catch
            {
                return fallback;
            }
        }

        private static bool TryRoomLocalPosition(string scene, out Vector3 local)
        {
            local = Vector3.zero;
            Transform room = FindRoomTransform(scene);
            if (room == null || _root == null) return false;

            Vector3 world = RoomWorldCenter(room);
            local = _root.transform.InverseTransformPoint(world);
            return true;
        }

        private static Vector3 RoomWorldCenter(Transform room)
        {
            var sr = FindSprite(room);
            if (sr != null && sr.sprite != null)
            {
                // Inactive room sprites still have a valid local sprite bounds.
                // bounds.center is unreliable while the room object is hidden.
                return sr.transform.TransformPoint(sr.sprite.bounds.center);
            }
            return room.position;
        }

        private static SpriteRenderer FindSprite(Transform room)
        {
            if (room == null) return null;
            var sr = room.GetComponent<SpriteRenderer>();
            if (sr != null) return sr;
            for (int i = 0; i < room.childCount; i++)
            {
                var found = FindSprite(room.GetChild(i));
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindRoomTransform(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return null;
            string mapped = null;
            try { mapped = Finder.GetMappedScene(scene); } catch { }
            if (string.IsNullOrEmpty(mapped)) mapped = RouteCatalog.CanonicalScene(scene);

            Transform found = FindMappedRoom(mapped) ?? FindMappedRoom(scene);
            if (found != null) return found;

            if (_mapRoot == null) return null;
            return FindChildNamed(_mapRoot, mapped) ?? FindChildNamed(_mapRoot, scene);
        }

        private static Transform FindMappedRoom(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return null;
            try
            {
                if (BuiltInObjects.SelectableRooms != null)
                {
                    SelectableGroup<MapChanger.MonoBehaviours.RoomSprite> group;
                    if (BuiltInObjects.SelectableRooms.TryGetValue(scene, out group) && group != null)
                    {
                        foreach (var room in group.Selectables)
                        {
                            if (room != null) return room.transform;
                        }
                    }
                }
                if (BuiltInObjects.MappedRooms != null)
                {
                    MapChanger.MonoBehaviours.RoomSprite room;
                    if (BuiltInObjects.MappedRooms.TryGetValue(scene, out room) && room != null)
                    {
                        return room.transform;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static Transform FindChildNamed(Transform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name)) return null;
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChildNamed(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static string MapTransformKey()
        {
            if (_mapRoot == null) return "";
            var p = _mapRoot.position;
            var s = _mapRoot.lossyScale;
            return p.x.ToString("0.00") + "," + p.y.ToString("0.00") + "," + s.x.ToString("0.00") + "," + s.y.ToString("0.00");
        }

        private static GameObject CreatePin(Transform parent)
        {
            var go = new GameObject("Compass Target Pin");
            go.transform.SetParent(parent, false);
            go.layer = 5;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = PinSprite();
            sr.color = new Color(1f, 0.78f, 0.2f, 1f);
            sr.sortingLayerName = "HUD";
            go.transform.localScale = new Vector3(0.55f, 0.55f, 1f);
            return go;
        }

        private static Sprite PinSprite()
        {
            if (_pinSprite != null) return _pinSprite;
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            var center = new Vector2((size - 1) / 2f, (size - 1) / 2f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    float a = d < 11f ? 1f : (d < 14f ? 0.55f : 0f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            tex.filterMode = FilterMode.Bilinear;
            _pinSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
            return _pinSprite;
        }
    }
}
