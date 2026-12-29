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
            if (!force && key == _lastKey) return;
            _lastKey = key;
            RouteScenes.Clear();
            if (plan != null && plan.Scenes != null)
            {
                foreach (var scene in plan.Scenes) RouteScenes.Add(scene);
            }

            PlacePin(target);
            DrawRoute(plan);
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
            if (plan == null || plan.Scenes == null || plan.Scenes.Count < 2) return;

            var points = new List<Vector3>();
            foreach (var scene in plan.Scenes)
            {
                Vector3 local;
                if (!TryRoomLocalPosition(scene, out local)) continue;
                // Skip rooms that have no map sprite rather than inventing an off-map point.
                if (points.Count > 0 && (points[points.Count - 1] - local).sqrMagnitude < 0.0001f) continue;
                points.Add(new Vector3(local.x, local.y, -1.5f));
            }
            if (points.Count < 2) return;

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
