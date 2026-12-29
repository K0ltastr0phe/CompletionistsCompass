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

            PlacePin(target);
            DrawRoute(plan);
        }

        private static void UpdateLiveStart()
        {
            if (_routeLine == null || _routePoints.Count == 0) return;
            Vector3 live;
            if (!TryLiveLocalPosition(out live)) return;
            if ((_routePoints[0] - live).sqrMagnitude < 0.0004f) return;
            _routePoints[0] = new Vector3(live.x, live.y, -1.5f);
            _routeLine.SetPosition(0, _routePoints[0]);
        }

        public static Vector4? ColorForScene(string scene)
        {
            if (!CompassMod.GS.ShowRouteOnMap || string.IsNullOrEmpty(scene)) return null;
            var plan = CompassState.CurrentPlan;
            if (plan == null || plan.Scenes == null || plan.Scenes.Count == 0) return null;

            string canonical = RouteCatalog.CanonicalScene(scene);
            var target = RouteCatalog.Get(CompassState.SelectedStep);
            if (target != null && (scene == target.Scene || canonical == RouteCatalog.CanonicalScene(target.Scene)))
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

        private static void PlacePin(RouteStep target)
        {
            if (_pin == null) return;
            if (target == null)
            {
                _pin.SetActive(false);
                return;
            }

            Vector3 local;
            if (!TryRoomLocalPosition(target.Scene, out local))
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
            if (plan == null || plan.Scenes == null || plan.Scenes.Count < 1) return;

            var points = BuildRoutePoints(plan);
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
        }

        private static List<Vector3> BuildRoutePoints(RoutePlan plan)
        {
            var points = new List<Vector3>();
            Vector3 live;
            if (TryLiveLocalPosition(out live)) points.Add(new Vector3(live.x, live.y, -1.5f));

            var scenes = plan.Scenes;
            for (int i = 0; i < scenes.Count; i++)
            {
                string scene = scenes[i];
                if (i > 0)
                {
                    AddDoor(points, scene, scenes[i - 1], liveOrLast(points));
                }
                if (i < scenes.Count - 1)
                {
                    AddDoor(points, scene, scenes[i + 1], liveOrLast(points));
                }
                else
                {
                    Vector3 end;
                    var target = RouteCatalog.Get(CompassState.SelectedStep);
                    if (target != null && TryRoomLocalPosition(target.Scene, out end))
                    {
                        AddPoint(points, end);
                    }
                    else if (TryRoomLocalPosition(scene, out end))
                    {
                        AddPoint(points, end);
                    }
                }
            }
            return points;
        }

        private static Vector3 liveOrLast(List<Vector3> points)
        {
            return points.Count > 0 ? points[points.Count - 1] : Vector3.zero;
        }

        private static void AddDoor(List<Vector3> points, string scene, string otherScene, Vector3 near)
        {
            Vector3 door;
            if (TryBestDoor(scene, otherScene, near, out door)) AddPoint(points, door);
            else
            {
                Vector3 center;
                if (TryRoomLocalPosition(scene, out center)) AddPoint(points, center);
            }
        }

        private static void AddPoint(List<Vector3> points, Vector3 local)
        {
            var p = new Vector3(local.x, local.y, -1.5f);
            if (points.Count > 0 && (points[points.Count - 1] - p).sqrMagnitude < 0.0001f) return;
            points.Add(p);
        }

        private static bool TryBestDoor(string scene, string otherScene, Vector3 near, out Vector3 local)
        {
            local = Vector3.zero;
            var engine = RouteEngineHost.Engine;
            if (engine == null) return false;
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
                if (!TryDoorLocal(scene, dir, gate, out candidate)) continue;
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

        private static bool TryDoorLocal(string scene, string dir, string gate, out Vector3 local)
        {
            local = Vector3.zero;
            Transform room = FindRoomTransform(scene);
            var sr = FindSprite(room);
            if (sr == null || sr.sprite == null || _root == null) return false;

            Bounds b = sr.sprite.bounds;
            Vector3 c = sr.transform.TransformPoint(b.center);
            Vector3 min = sr.transform.TransformPoint(b.min);
            Vector3 max = sr.transform.TransformPoint(b.max);
            Vector3 world = c;
            string d = dir ?? "";
            if (d == "Left") world = new Vector3(min.x, c.y, c.z);
            else if (d == "Right") world = new Vector3(max.x, c.y, c.z);
            else if (d == "Top") world = new Vector3(c.x, max.y, c.z);
            else if (d == "Bot") world = new Vector3(c.x, min.y, c.z);

            int index = GateIndex(gate);
            if (index > 1)
            {
                float spread = 0.12f * (index - 1);
                if (d == "Left" || d == "Right") world.y += spread;
                else world.x += spread;
            }

            local = _root.transform.InverseTransformPoint(world);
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
