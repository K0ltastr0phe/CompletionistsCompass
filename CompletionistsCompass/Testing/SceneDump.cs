using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Writes every scene Collider2D, plus hero and physics constants, so the
    /// nav graph can be checked offline against the real room.
    /// </summary>
    internal static class SceneDump
    {
        public static string Write(string resultsDir, Transform shiny)
        {
            string scene = GameManager.instance != null ? GameManager.instance.sceneName : "unknown";
            string path = Path.Combine(resultsDir ?? ".", "scene-" + scene + ".json");
            var root = new JObject
            {
                ["scene"] = scene,
                ["bounds"] = BoundsJson(),
                ["hero"] = HeroJson(),
                ["physics"] = PhysicsJson(),
                ["shiny"] = ShinyJson(shiny),
                ["colliders"] = CollidersJson()
            };
            Directory.CreateDirectory(resultsDir ?? ".");
            File.WriteAllText(path, root.ToString(Formatting.Indented));
            return path;
        }

        private static JObject BoundsJson()
        {
            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            foreach (var collider in SceneColliders())
            {
                Bounds bounds;
                if (!TryColliderBounds(collider, out bounds)) continue;
                if (bounds.min.x < minX) minX = bounds.min.x;
                if (bounds.max.x > maxX) maxX = bounds.max.x;
                if (bounds.min.y < minY) minY = bounds.min.y;
                if (bounds.max.y > maxY) maxY = bounds.max.y;
            }
            var gm = GameManager.instance;
            return new JObject
            {
                ["minX"] = Finite(minX),
                ["maxX"] = Finite(maxX),
                ["minY"] = Finite(minY),
                ["maxY"] = Finite(maxY),
                ["sceneWidth"] = gm != null ? gm.sceneWidth : 0f,
                ["sceneHeight"] = gm != null ? gm.sceneHeight : 0f
            };
        }

        private static JObject HeroJson()
        {
            var hero = HeroController.instance;
            var json = new JObject();
            if (hero == null) return json;
            json["x"] = hero.transform.position.x;
            json["y"] = hero.transform.position.y;
            json["feetY"] = RoomNav.FeetY(hero);
            foreach (var component in hero.GetComponents<Component>())
            {
                if (component == null || component.GetType().Name.IndexOf("Collider2D", StringComparison.Ordinal) < 0) continue;
                Bounds bounds;
                if (!TryColliderBounds(component, out bounds)) continue;
                json["collider"] = new JObject
                {
                    ["type"] = component.GetType().Name,
                    ["width"] = bounds.size.x,
                    ["height"] = bounds.size.y,
                    ["minX"] = bounds.min.x,
                    ["maxX"] = bounds.max.x,
                    ["minY"] = bounds.min.y,
                    ["maxY"] = bounds.max.y
                };
                break;
            }
            return json;
        }

        private static JObject PhysicsJson()
        {
            var physics = RoomNav.ReadPhysics();
            var hero = HeroController.instance;
            return new JObject
            {
                ["runSpeed"] = physics.RunSpeed,
                ["jumpSpeed"] = physics.JumpSpeed,
                ["jumpSteps"] = physics.JumpSteps,
                ["gravity"] = physics.Gravity,
                ["physics2dGravityY"] = -RoomNav.Physics2DGravity(),
                ["gravityScale"] = hero != null ? hero.DEFAULT_GRAVITY : 0.79f,
                ["defaultGravity"] = hero != null ? hero.DEFAULT_GRAVITY : 0.79f,
                ["maxFallVelocity"] = hero != null ? hero.MAX_FALL_VELOCITY : 0f,
                ["bounceVelocity"] = physics.BounceVelocity,
                ["bounceTime"] = physics.BounceTime,
                ["fixedDeltaTime"] = physics.Dt
            };
        }

        private static JObject ShinyJson(Transform shiny)
        {
            if (shiny == null) return new JObject { ["found"] = false };
            var flags = new JArray();
            foreach (var fsm in shiny.GetComponents<PlayMakerFSM>())
            {
                if (fsm == null) continue;
                flags.Add(new JObject
                {
                    ["fsm"] = fsm.FsmName,
                    ["active"] = fsm.enabled
                });
            }
            return new JObject
            {
                ["found"] = true,
                ["name"] = shiny.name,
                ["path"] = PathOf(shiny),
                ["x"] = shiny.position.x,
                ["y"] = shiny.position.y,
                ["active"] = shiny.gameObject.activeInHierarchy,
                ["activeSelf"] = shiny.gameObject.activeSelf,
                ["fsms"] = flags,
                ["gotCharm_6"] = PlayerData.instance != null && PlayerData.instance.GetBool("gotCharm_6")
            };
        }

        private static JArray CollidersJson()
        {
            var list = new JArray();
            foreach (var collider in SceneColliders())
            {
                var go = ColliderObject(collider);
                if (go == null) continue;
                var item = new JObject
                {
                    ["path"] = PathOf(go.transform),
                    ["name"] = go.name,
                    ["type"] = collider.GetType().Name,
                    ["layer"] = go.layer,
                    ["layerName"] = LayerName(go.layer),
                    ["tag"] = SafeTag(go),
                    ["enabled"] = BoolProp(collider, "enabled", true),
                    ["isTrigger"] = BoolProp(collider, "isTrigger", false),
                    ["active"] = go.activeInHierarchy,
                    ["components"] = ComponentsJson(go)
                };
                Bounds bounds;
                if (TryColliderBounds(collider, out bounds))
                {
                    item["bounds"] = new JObject
                    {
                        ["minX"] = bounds.min.x,
                        ["minY"] = bounds.min.y,
                        ["maxX"] = bounds.max.x,
                        ["maxY"] = bounds.max.y
                    };
                }
                item["points"] = PointsJson(collider, go.transform);
                item["paths"] = PathsJson(collider, go.transform);
                list.Add(item);
            }
            return list;
        }

        private static JObject ComponentsJson(GameObject go)
        {
            var json = new JObject();
            var damage = go.GetComponent<DamageHero>();
            if (damage == null && go.transform.parent != null) damage = go.transform.parent.GetComponent<DamageHero>();
            if (damage != null)
            {
                json["DamageHero"] = new JObject
                {
                    ["hazardType"] = damage.hazardType,
                    ["damageDealt"] = damage.damageDealt
                };
            }
            if (go.GetComponent<Breakable>() != null || (go.transform.parent != null && go.transform.parent.GetComponent<Breakable>() != null))
            {
                json["Breakable"] = true;
            }
            if (go.GetComponent<HealthManager>() != null || (go.transform.parent != null && go.transform.parent.GetComponent<HealthManager>() != null))
            {
                json["HealthManager"] = true;
            }
            var fsms = new JArray();
            CollectFsms(go, fsms);
            if (go.transform.parent != null) CollectFsms(go.transform.parent.gameObject, fsms);
            if (fsms.Count > 0) json["PlayMakerFSM"] = fsms;
            return json;
        }

        private static void CollectFsms(GameObject go, JArray fsms)
        {
            foreach (var fsm in go.GetComponents<PlayMakerFSM>())
            {
                if (fsm == null) continue;
                fsms.Add(fsm.FsmName ?? fsm.name);
            }
        }

        private static JArray PointsJson(Component collider, Transform transform)
        {
            var points = ReadPoints(collider, "points");
            return WorldPoints(points, transform);
        }

        private static JArray PathsJson(Component collider, Transform transform)
        {
            var paths = new JArray();
            string type = collider.GetType().Name;
            if (type.IndexOf("PolygonCollider2D", StringComparison.Ordinal) < 0 && type.IndexOf("CompositeCollider2D", StringComparison.Ordinal) < 0)
            {
                return paths;
            }
            int pathCount = IntProp(collider, "pathCount", 0);
            var getPath = collider.GetType().GetMethod("GetPath", new[] { typeof(int), typeof(List<Vector2>) });
            if (getPath == null) return paths;
            for (int i = 0; i < pathCount; i++)
            {
                var local = new List<Vector2>();
                try { getPath.Invoke(collider, new object[] { i, local }); }
                catch { continue; }
                paths.Add(WorldPoints(local, transform));
            }
            return paths;
        }

        private static List<Vector2> ReadPoints(Component collider, string property)
        {
            var prop = collider.GetType().GetProperty(property);
            if (prop == null) return null;
            return prop.GetValue(collider, null) as Vector2[] != null
                ? new List<Vector2>((Vector2[])prop.GetValue(collider, null))
                : null;
        }

        private static JArray WorldPoints(IList<Vector2> points, Transform transform)
        {
            var array = new JArray();
            if (points == null) return array;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 world = transform.TransformPoint(points[i]);
                array.Add(new JArray(world.x, world.y));
            }
            return array;
        }

        private static List<Component> SceneColliders()
        {
            var found = new List<Component>();
            var all = Resources.FindObjectsOfTypeAll<Transform>();
            if (all == null) return found;
            foreach (var item in all)
            {
                if (item == null || item.gameObject == null) continue;
                if (!item.gameObject.scene.IsValid() || !item.gameObject.scene.isLoaded) continue;
                foreach (var component in item.GetComponents<Component>())
                {
                    if (component == null) continue;
                    if (component.GetType().Name.IndexOf("Collider2D", StringComparison.Ordinal) < 0) continue;
                    found.Add(component);
                }
            }
            return found;
        }

        private static bool TryColliderBounds(Component collider, out Bounds bounds)
        {
            bounds = new Bounds();
            var prop = collider.GetType().GetProperty("bounds");
            if (prop == null) return false;
            try
            {
                bounds = (Bounds)prop.GetValue(collider, null);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static GameObject ColliderObject(Component collider)
        {
            try { return collider.GetType().GetProperty("gameObject").GetValue(collider, null) as GameObject; }
            catch { return null; }
        }

        private static bool BoolProp(Component component, string name, bool fallback)
        {
            var prop = component.GetType().GetProperty(name);
            if (prop == null) return fallback;
            try { return (bool)prop.GetValue(component, null); }
            catch { return fallback; }
        }

        private static int IntProp(Component component, string name, int fallback)
        {
            var prop = component.GetType().GetProperty(name);
            if (prop == null) return fallback;
            try { return Convert.ToInt32(prop.GetValue(component, null)); }
            catch { return fallback; }
        }

        private static string LayerName(int layer)
        {
            try { return LayerMask.LayerToName(layer) ?? ""; }
            catch { return ""; }
        }

        private static string SafeTag(GameObject go)
        {
            try { return go.tag ?? ""; }
            catch { return ""; }
        }

        private static string PathOf(Transform item)
        {
            string path = item.name;
            var parent = item.parent;
            while (parent != null)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }

        private static float Finite(float value)
        {
            if (float.IsInfinity(value) || float.IsNaN(value)) return 0f;
            return value;
        }
    }
}
