using System.Collections;
using System.Collections.Generic;
using System.IO;
using GlobalEnums;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Walks, jumps, and breaks doors in the live room, recording standing
    /// spots, airborne peaks, and the solid collider that stopped a move.
    /// </summary>
    internal sealed partial class TestMode
    {
        private const float ExploreChestX = 179.44f;
        private const float ExploreChestY = 16.97f;

        private sealed class ExploreSpot
        {
            public Vector2 Pos;
            public int MoveIndex;
            public string[] Moves;
        }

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
            var peaks = new JArray();
            var doors = new JArray();
            var seen = new HashSet<string>();
            var jumped = new HashSet<string>();
            var frontier = new List<ExploreSpot>();
            Vector2 start = hero.transform.position;
            RememberSpot(frontier, seen, reached, start);
            float deadline = Time.realtimeSinceStartup + Mathf.Max(60f, step.MaxSeconds);
            float nextLog = Time.realtimeSinceStartup;
            float nextShot = Time.realtimeSinceStartup + 30f;
            int shot = 0;
            string action = "start";
            string resultsDir = _plan.ResultsDir ?? ".";
            Directory.CreateDirectory(resultsDir);

            while (frontier.Count > 0 && Time.realtimeSinceStartup < deadline)
            {
                if (Time.realtimeSinceStartup >= nextLog)
                {
                    Log("explore spots=" + reached.Count + " frontier=" + frontier.Count
                        + " pos=" + hero.transform.position.x.ToString("0.00") + "," + hero.transform.position.y.ToString("0.00")
                        + " action=" + action);
                    WriteExplore(resultsDir, reached, blocked, peaks, doors);
                    nextLog = Time.realtimeSinceStartup + 4f;
                }
                if (Time.realtimeSinceStartup >= nextShot)
                {
                    shot++;
                    Capture(Path.Combine(resultsDir, "explore-" + shot.ToString("00") + ".png"));
                    nextShot = Time.realtimeSinceStartup + 30f;
                }

                ExploreSpot spot = NearestChest(frontier);
                action = "goto";
                yield return NavigateExplore(hero, spot.Pos, blocked);
                if (Vector2.Distance(hero.transform.position, spot.Pos) > 2.4f)
                {
                    frontier.Remove(spot);
                    blocked.Add(new JObject
                    {
                        ["fromX"] = hero.transform.position.x,
                        ["fromY"] = hero.transform.position.y,
                        ["move"] = "goto",
                        ["collider"] = SolidHit(hero.transform.position, spot.Pos.x >= hero.transform.position.x ? 1f : -1f)
                    });
                    continue;
                }

                Breakable door = NextBreakable(hero.transform.position, ExploreChestX, null);
                if (door == null) door = NextBreakable(hero.transform.position, hero.transform.position.x + 3.5f, null);
                if (door != null && StillBlocking(door) && Mathf.Abs(FacingDelta(hero.transform.position, door)) < 3.2f)
                {
                    action = "break-door " + door.name;
                    Log("explore " + action + " at " + hero.transform.position.x.ToString("0.00"));
                    yield return BreakExploreDoor(hero, door);
                    bool gone = door == null || !StillBlocking(door);
                    doors.Add(new JObject
                    {
                        ["name"] = door != null ? door.name : "",
                        ["gone"] = gone,
                        ["x"] = hero.transform.position.x,
                        ["y"] = hero.transform.position.y
                    });
                    Log("explore door " + (door != null ? door.name : "") + " gone=" + gone);
                    if (gone)
                    {
                        RememberSpot(frontier, seen, reached, hero.transform.position);
                        spot.MoveIndex = 0;
                        spot.Moves = null;
                    }
                    continue;
                }

                if (spot.Moves == null) spot.Moves = ExploreMoves(spot, jumped);
                string[] moves = spot.Moves;
                if (spot.MoveIndex >= moves.Length)
                {
                    frontier.Remove(spot);
                    continue;
                }

                string move = moves[spot.MoveIndex++];
                action = move;
                Vector2 before = hero.transform.position;
                yield return TryExploreMove(hero, move, peaks);
                Vector2 after = hero.transform.position;
                if (hero.cState != null && hero.cState.onGround)
                    RememberSpot(frontier, seen, reached, after);

                float moved = Vector2.Distance(before, after);
                if (moved < 0.35f)
                {
                    string solid = SolidHit(before, move.Contains("left") ? -1f : 1f);
                    if (!string.IsNullOrEmpty(solid))
                    {
                        blocked.Add(new JObject
                        {
                            ["fromX"] = before.x,
                            ["fromY"] = before.y,
                            ["move"] = move,
                            ["collider"] = solid
                        });
                    }
                }

                if (Vector3.Distance(hero.transform.position, new Vector3(ExploreChestX, ExploreChestY, 0f)) < 2.2f)
                {
                    action = "chest";
                    break;
                }
            }

            TestInput.Clear();
            WriteExplore(resultsDir, reached, blocked, peaks, doors);
            string path = Path.Combine(resultsDir, "explore.json");
            Log("Explore reached " + reached.Count + " spots, peaks " + peaks.Count + ", wrote " + path);
            Capture(Path.Combine(resultsDir, "explore-final.png"));
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "explore" : step.Label,
                ["path"] = path,
                ["reached"] = reached.Count,
                ["peaks"] = peaks.Count,
                ["ok"] = File.Exists(path)
            });
        }

        private static string[] ExploreMoves(ExploreSpot spot, HashSet<string> jumped)
        {
            string coarse = Mathf.RoundToInt(spot.Pos.x / 3f) + ":" + Mathf.RoundToInt(spot.Pos.y);
            if (!jumped.Add(coarse)) return new[] { "walk-right", "walk-left" };
            return new[]
            {
                "walk-right", "walk-left",
                "tap-right-0", "tap-right-8", "tap-right-16",
                "var-right-0", "var-right-8", "var-right-16",
                "full-right-0", "full-right-8", "full-right-16",
                "tap-left-0", "var-left-8", "full-left-16",
                "tap-up", "full-up",
                "pogo"
            };
        }

        private static ExploreSpot NearestChest(List<ExploreSpot> frontier)
        {
            ExploreSpot best = frontier[0];
            float bestDist = float.MaxValue;
            foreach (var spot in frontier)
            {
                float dx = spot.Pos.x - ExploreChestX;
                float dy = spot.Pos.y - ExploreChestY;
                float dist = dx * dx + dy * dy;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = spot;
                }
            }
            return best;
        }

        private static void RememberSpot(List<ExploreSpot> frontier, HashSet<string> seen, JArray reached, Vector2 pos)
        {
            string key = Key(pos);
            if (!seen.Add(key)) return;
            reached.Add(new JObject { ["x"] = pos.x, ["y"] = pos.y });
            frontier.Add(new ExploreSpot { Pos = pos });
        }

        private static string Key(Vector2 point)
        {
            return Mathf.RoundToInt(point.x * 2f) + ":" + Mathf.RoundToInt(point.y * 2f);
        }

        private void WriteExplore(string dir, JArray reached, JArray blocked, JArray peaks, JArray doors)
        {
            var root = new JObject
            {
                ["reached"] = reached,
                ["blocked"] = blocked,
                ["peaks"] = peaks,
                ["doors"] = doors,
                ["reachedCount"] = reached.Count
            };
            File.WriteAllText(Path.Combine(dir, "explore.json"), root.ToString(Formatting.Indented));
        }

        private IEnumerator NavigateExplore(HeroController hero, Vector2 spot, JArray blocked)
        {
            float until = Time.realtimeSinceStartup + 14f;
            while (Time.realtimeSinceStartup < until && hero != null)
            {
                Breakable door = NextBreakable(hero.transform.position, spot.x, null);
                if (door != null && StillBlocking(door) && BlocksWaypoint(hero.transform.position, spot.x, door))
                {
                    yield return BreakExploreDoor(hero, door);
                    continue;
                }
                if (Mathf.Abs(hero.transform.position.x - spot.x) <= 0.4f && Mathf.Abs(hero.transform.position.y - spot.y) <= 1.1f
                    && hero.cState != null && hero.cState.onGround)
                    yield break;

                var handler = InputHandler.Instance;
                if (handler == null || handler.inputActions == null) yield break;
                bool right = hero.transform.position.x < spot.x - 0.15f;
                bool left = hero.transform.position.x > spot.x + 0.15f;
                Hold(handler.inputActions.right, right);
                Hold(handler.inputActions.left, left);
                bool needJump = spot.y > hero.transform.position.y + 1.2f;
                string wall = SolidHit(hero.transform.position, right || !left ? 1f : -1f);
                if (!string.IsNullOrEmpty(wall) && hero.cState != null && hero.cState.onGround) needJump = true;
                if (needJump && hero.cState != null && hero.cState.onGround)
                {
                    TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
                    Hold(handler.inputActions.jump, true);
                }
                yield return new WaitForFixedUpdate();
            }
            TestInput.Clear();
        }

        private IEnumerator BreakExploreDoor(HeroController hero, Breakable door)
        {
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until && hero != null && door != null && StillBlocking(door))
            {
                float dx = FacingDelta(hero.transform.position, door);
                Face(hero, dx);
                var handler = InputHandler.Instance;
                if (handler != null && handler.inputActions != null)
                {
                    bool inReach = InNailReach(hero.transform.position, door);
                    Hold(handler.inputActions.right, !inReach && dx > 0.15f);
                    Hold(handler.inputActions.left, !inReach && dx < -0.15f);
                    if (inReach)
                    {
                        Hold(handler.inputActions.right, false);
                        Hold(handler.inputActions.left, false);
                        PulseAttack(null, AttackDirection.normal);
                    }
                }
                yield return new WaitForFixedUpdate();
            }
            TestInput.Clear();
            bool gone = door == null || !door.gameObject.activeInHierarchy || !StillBlocking(door);
            Log("explore break finished gone=" + gone + " active=" + (door != null && door.gameObject.activeInHierarchy));
        }

        private IEnumerator TryExploreMove(HeroController hero, string move, JArray peaks)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            if (move == "pogo")
            {
                yield return TryExplorePogo(hero, peaks);
                yield break;
            }

            bool left = move.Contains("left");
            bool right = move.Contains("right");
            int runFrames = 0;
            if (move.EndsWith("-8")) runFrames = 8;
            if (move.EndsWith("-16")) runFrames = 16;
            if (move.StartsWith("walk"))
            {
                Hold(handler.inputActions.right, right);
                Hold(handler.inputActions.left, left);
                for (int i = 0; i < 22; i++) yield return new WaitForFixedUpdate();
                Hold(handler.inputActions.right, false);
                Hold(handler.inputActions.left, false);
                yield break;
            }

            if (runFrames > 0)
            {
                Hold(handler.inputActions.right, right);
                Hold(handler.inputActions.left, left);
                for (int i = 0; i < runFrames; i++) yield return new WaitForFixedUpdate();
            }

            bool full = move.StartsWith("full");
            int hold = move.StartsWith("tap") ? 4 : (move.StartsWith("var") ? 8 : 36);
            if (full) TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            Hold(handler.inputActions.jump, true);
            Hold(handler.inputActions.right, right);
            Hold(handler.inputActions.left, left);
            float apex = hero.transform.position.y;
            Vector2 apexPos = hero.transform.position;
            for (int i = 0; i < 70; i++)
            {
                if (!full && i == hold) Hold(handler.inputActions.jump, false);
                yield return new WaitForFixedUpdate();
                if (hero.transform.position.y > apex)
                {
                    apex = hero.transform.position.y;
                    apexPos = hero.transform.position;
                }
                if (i > 8 && hero.cState != null && hero.cState.onGround) break;
            }
            peaks.Add(new JObject
            {
                ["move"] = move,
                ["x"] = apexPos.x,
                ["y"] = apexPos.y
            });
            TestInput.Clear();
            float landUntil = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < landUntil && hero != null && (hero.cState == null || !hero.cState.onGround))
                yield return new WaitForFixedUpdate();
        }

        private IEnumerator TryExplorePogo(HeroController hero, JArray peaks)
        {
            Component target = FindPogoCollider(hero.transform.position);
            if (target == null) yield break;
            float top, minX, maxX, midX;
            if (!ReadBounds(target, out top, out minX, out maxX, out midX)) yield break;
            if (Mathf.Abs(midX - hero.transform.position.x) > 3.5f) yield break;
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            Hold(handler.inputActions.jump, true);
            float apex = hero.transform.position.y;
            Vector2 apexPos = hero.transform.position;
            float lastSlash = -10f;
            int slashFrames = 0;
            for (int i = 0; i < 70; i++)
            {
                yield return new WaitForFixedUpdate();
                if (hero.transform.position.y > apex)
                {
                    apex = hero.transform.position.y;
                    apexPos = hero.transform.position;
                }
                ReadBounds(target, out top, out minX, out maxX, out midX);
                float feet = FeetY(hero);
                float vy = BodyVelocity(hero).y;
                float aim = midX + TargetVelocity(target).x * 0.15f;
                float dx = aim - hero.transform.position.x;
                bool close = Mathf.Abs(dx) < 0.4f;
                Hold(handler.inputActions.right, !close && dx > 0.1f);
                Hold(handler.inputActions.left, !close && dx < -0.1f);
                if (vy <= 0f) Hold(handler.inputActions.jump, false);
                if (hero.cState != null && !hero.cState.onGround && vy <= 0.1f && feet <= top + 1.55f
                    && Time.realtimeSinceStartup - lastSlash >= 0.41f)
                {
                    Hold(handler.inputActions.down, true);
                    Hold(handler.inputActions.attack, true);
                    lastSlash = Time.realtimeSinceStartup;
                    slashFrames = 3;
                }
                else if (slashFrames > 0)
                {
                    slashFrames--;
                    if (slashFrames == 0) Hold(handler.inputActions.attack, false);
                }
                if (vy > 8f) break;
                if (i > 8 && hero.cState != null && hero.cState.onGround) break;
            }
            peaks.Add(new JObject { ["move"] = "pogo", ["x"] = apexPos.x, ["y"] = apexPos.y });
            TestInput.Clear();
        }

        private static string SolidHit(Vector3 from, float dir)
        {
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return "";
                var method = physics.GetMethod("RaycastAll", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return "";
                float[] heights = { 0.15f, 0.55f, 1.05f };
                string best = "";
                float bestDist = float.MaxValue;
                foreach (float height in heights)
                {
                    object hits = method.Invoke(null, new object[] { new Vector2(from.x, from.y - 1.2f + height), new Vector2(dir, 0f), 1.6f });
                    var array = hits as System.Array;
                    if (array == null) continue;
                    foreach (var hit in array)
                    {
                        if (hit == null) continue;
                        var collider = hit.GetType().GetProperty("collider").GetValue(hit, null) as Component;
                        if (collider == null || !IsSolidBlocker(collider)) continue;
                        float dist = (float)hit.GetType().GetProperty("distance").GetValue(hit, null);
                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            best = SolidName(collider);
                        }
                    }
                }
                return best;
            }
            catch
            {
                return "";
            }
        }

        private static bool IsSolidBlocker(Component collider)
        {
            if (collider == null || !collider.gameObject.activeInHierarchy) return false;
            var trigger = collider.GetType().GetProperty("isTrigger");
            if (trigger != null && (bool)trigger.GetValue(collider, null)) return false;
            var enabled = collider.GetType().GetProperty("enabled");
            if (enabled != null && !(bool)enabled.GetValue(collider, null)) return false;
            string name = (collider.gameObject.name ?? "") + " " + (collider.transform.parent != null ? collider.transform.parent.name : "");
            string lower = name.ToLowerInvariant();
            if (lower.Contains("grass") || lower.Contains("decor") || lower.Contains("reminder") || lower.Contains("cameralock") || lower.Contains("camera lock"))
                return false;
            int layer = collider.gameObject.layer;
            if (layer == 8 || layer == 11 || layer == 17) return true;
            return HasSolidCollider(collider.gameObject);
        }

        private static string SolidName(Component collider)
        {
            string name = collider.gameObject.name ?? "";
            Transform parent = collider.transform.parent;
            if (name == "Hero_Solid" && parent != null)
            {
                Transform door = parent.parent != null ? parent.parent : parent;
                return door.name + "/Hero_Solid";
            }
            return name;
        }
    }
}
