using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Walks the live room with real inputs and records every standing spot
    /// the Knight can reach, plus the collider that blocked a failed move.
    /// </summary>
    internal sealed partial class TestMode
    {
        private IEnumerator Explore(TestStep step)
        {
            if (!HeroReady())
            {
                string sceneName = GameManager.instance != null ? GameManager.instance.sceneName : "";
                yield return WaitForHero("explore", 30f, sceneName);
            }
            var hero = HeroController.instance;
            if (!HeroReady() || hero == null)
            {
                Log("explore needs the Knight ready.");
                _runFailed = true;
                yield break;
            }

            var reached = new JArray();
            var blocked = new JArray();
            var seen = new HashSet<string>();
            var queue = new Queue<Vector2>();
            Vector2 start = new Vector2(hero.transform.position.x, hero.transform.position.y);
            queue.Enqueue(start);
            seen.Add(Key(start));
            float deadline = Time.realtimeSinceStartup + Mathf.Max(60f, step.MaxSeconds);

            while (queue.Count > 0 && Time.realtimeSinceStartup < deadline && reached.Count < 80)
            {
                Vector2 spot = queue.Dequeue();
                yield return GoTo(hero, spot);
                reached.Add(new JObject { ["x"] = hero.transform.position.x, ["y"] = hero.transform.position.y });
                string[] moves = { "walk-right", "walk-left", "jump-right", "jump-left", "tap-right", "nail", "pogo" };
                foreach (string move in moves)
                {
                    Vector2 before = hero.transform.position;
                    yield return TryMove(hero, move);
                    Vector2 after = hero.transform.position;
                    string key = Key(after);
                    if (!seen.Contains(key) && hero.cState != null && hero.cState.onGround)
                    {
                        seen.Add(key);
                        queue.Enqueue(after);
                    }
                    else if (Vector2.Distance(before, after) < 0.35f)
                    {
                        blocked.Add(new JObject
                        {
                            ["fromX"] = before.x,
                            ["fromY"] = before.y,
                            ["move"] = move,
                            ["collider"] = BlockingName(hero.transform.position, move)
                        });
                    }
                    yield return GoTo(hero, spot);
                }
            }

            TestInput.Clear();
            var root = new JObject
            {
                ["reached"] = reached,
                ["blocked"] = blocked,
                ["reachedCount"] = reached.Count
            };
            string path = Path.Combine(_plan.ResultsDir ?? ".", "explore.json");
            Directory.CreateDirectory(_plan.ResultsDir ?? ".");
            File.WriteAllText(path, root.ToString(Formatting.Indented));
            Log("Explore reached " + reached.Count + " spots, wrote " + path);
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "explore" : step.Label,
                ["path"] = path,
                ["reached"] = reached.Count,
                ["ok"] = File.Exists(path)
            });
        }

        private static string Key(Vector2 point)
        {
            return Mathf.RoundToInt(point.x * 2f) + ":" + Mathf.RoundToInt(point.y * 2f);
        }

        private IEnumerator GoTo(HeroController hero, Vector2 spot)
        {
            var handler = InputHandler.Instance;
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until && hero != null && Mathf.Abs(hero.transform.position.x - spot.x) > 0.35f)
            {
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, hero.transform.position.x < spot.x);
                    Hold(handler.inputActions.left, hero.transform.position.x > spot.x);
                }
                yield return new WaitForFixedUpdate();
            }
            if (handler != null && handler.inputActions != null)
            {
                Hold(handler.inputActions.left, false);
                Hold(handler.inputActions.right, false);
            }
        }

        private IEnumerator TryMove(HeroController hero, string move)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            bool right = move.EndsWith("right") || move == "nail" || move == "pogo";
            if (move == "nail")
            {
                Hold(handler.inputActions.attack, true);
                for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
                Hold(handler.inputActions.attack, false);
                yield break;
            }
            if (move.StartsWith("walk"))
            {
                Hold(handler.inputActions.right, right);
                Hold(handler.inputActions.left, !right);
                for (int i = 0; i < 18; i++) yield return new WaitForFixedUpdate();
                Hold(handler.inputActions.right, false);
                Hold(handler.inputActions.left, false);
                yield break;
            }
            Hold(handler.inputActions.right, right && move != "pogo");
            Hold(handler.inputActions.left, !right && move != "pogo");
            if (!move.StartsWith("tap")) TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            Hold(handler.inputActions.jump, true);
            int hold = move.StartsWith("tap") ? 4 : 30;
            for (int i = 0; i < 70; i++)
            {
                if (i == hold) Hold(handler.inputActions.jump, false);
                if (move == "pogo" && i > 12)
                {
                    Hold(handler.inputActions.down, true);
                    Hold(handler.inputActions.attack, true);
                }
                yield return new WaitForFixedUpdate();
                if (i > 8 && hero.cState != null && hero.cState.onGround) break;
            }
            TestInput.Clear();
        }

        private static string BlockingName(Vector3 from, string move)
        {
            float dir = move.Contains("left") ? -1f : 1f;
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return "";
                var method = physics.GetMethod("Raycast", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return "";
                object hit = method.Invoke(null, new object[] { (Vector2)from, new Vector2(dir, 0f), 1.4f });
                if (hit == null) return "";
                var colliderProp = hit.GetType().GetProperty("collider");
                var collider = colliderProp != null ? colliderProp.GetValue(hit, null) as Component : null;
                return collider != null ? collider.gameObject.name : "";
            }
            catch
            {
                return "";
            }
        }
    }
}
