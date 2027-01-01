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

        private sealed class PlatformSurface
        {
            public string Name;
            public float Top;
            public float MinX;
            public float MaxX;
            public float CenterX;
        }

        private sealed class PlatformAttempt
        {
            public bool Landed;
            public string Blocker = "";
            public JArray Trace = new JArray();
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
            var platforms = new JArray();
            var seen = new HashSet<string>();
            var jumped = new HashSet<string>();
            var platformTried = new HashSet<string>();
            int platformTraces = 0;
            var frontier = new List<ExploreSpot>();
            bool pocketDead = false;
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
                    WriteExplore(resultsDir, reached, blocked, peaks, doors, platforms);
                    nextLog = Time.realtimeSinceStartup + 4f;
                }
                if (Time.realtimeSinceStartup >= nextShot)
                {
                    shot++;
                    Capture(Path.Combine(resultsDir, "explore-" + shot.ToString("00") + ".png"));
                    nextShot = Time.realtimeSinceStartup + 30f;
                }

                ExploreSpot spot = BestFrontier(frontier, pocketDead);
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

                string coarse = Mathf.RoundToInt(spot.Pos.x / 3f) + ":" + Mathf.RoundToInt(spot.Pos.y);
                if (platformTried.Add(coarse))
                {
                    List<PlatformSurface> surfaces = FindPlatforms(hero);
                    surfaces.Sort(ComparePlatforms);
                    foreach (var surface in surfaces)
                    {
                        action = "platform " + surface.Name;
                        Vector2 from = hero.transform.position;
                        var attempt = new PlatformAttempt();
                        bool trace = platformTraces < 4;
                        if (trace) platformTraces++;
                        yield return JumpToPlatform(hero, surface, peaks, attempt, trace);
                        bool success = attempt.Landed;
                        string blocker = attempt.Blocker ?? "";
                        platforms.Add(new JObject
                        {
                            ["fromX"] = from.x,
                            ["fromY"] = from.y,
                            ["target"] = surface.Name,
                            ["top"] = surface.Top,
                            ["minX"] = surface.MinX,
                            ["maxX"] = surface.MaxX,
                            ["landed"] = success,
                            ["resultX"] = hero.transform.position.x,
                            ["resultY"] = hero.transform.position.y,
                            ["feetY"] = FeetY(hero),
                            ["blocker"] = blocker,
                            ["trace"] = attempt.Trace
                        });
                        Log("platform from " + from.x.ToString("0.00") + "," + from.y.ToString("0.00")
                            + " target " + surface.Name + " top=" + surface.Top.ToString("0.00")
                            + " x=" + surface.MinX.ToString("0.00") + "-" + surface.MaxX.ToString("0.00")
                            + " landed=" + success
                            + " feet=" + FeetY(hero).ToString("0.00")
                            + " blocker=" + blocker);
                        if (success)
                        {
                            RememberSpot(frontier, seen, reached, hero.transform.position);
                            break;
                        }
                        yield return NavigateExplore(hero, spot.Pos, blocked);
                    }
                    if (spot.Pos.x >= 158f && spot.Pos.y < 9f && surfaces.Count == 0)
                        pocketDead = true;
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
                        if (before.x > 164f && before.y < 9f) pocketDead = true;
                    }
                }

                if (Vector3.Distance(hero.transform.position, new Vector3(ExploreChestX, ExploreChestY, 0f)) < 2.2f)
                {
                    action = "chest";
                    break;
                }
            }

            TestInput.Clear();
            WriteExplore(resultsDir, reached, blocked, peaks, doors, platforms);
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

        private static ExploreSpot BestFrontier(List<ExploreSpot> frontier, bool pocketDead)
        {
            ExploreSpot best = frontier[0];
            float bestScore = float.MaxValue;
            foreach (var spot in frontier)
            {
                float score = -spot.Pos.y * 30f
                    + Mathf.Abs(spot.Pos.x - ExploreChestX)
                    + Mathf.Abs(spot.Pos.y - ExploreChestY) * 0.5f;
                if (pocketDead && spot.Pos.x >= 158f && spot.Pos.y < 9f) score += 140f;
                else if (spot.Pos.x >= 158f && spot.Pos.y < 9f) score += 40f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = spot;
                }
            }
            return best;
        }

        private static int ComparePlatforms(PlatformSurface a, PlatformSurface b)
        {
            int height = b.Top.CompareTo(a.Top);
            if (height != 0) return height;
            float da = Mathf.Abs(a.CenterX - ExploreChestX);
            float db = Mathf.Abs(b.CenterX - ExploreChestX);
            return da.CompareTo(db);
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

        private void WriteExplore(string dir, JArray reached, JArray blocked, JArray peaks, JArray doors, JArray platforms)
        {
            var root = new JObject
            {
                ["reached"] = reached,
                ["blocked"] = blocked,
                ["peaks"] = peaks,
                ["doors"] = doors,
                ["platforms"] = platforms,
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
                if (hero.cState != null && !hero.cState.onGround)
                {
                    float dx = spot.x - hero.transform.position.x;
                    bool falling = BodyVelocity(hero).y < 0f;
                    Hold(handler.inputActions.right, dx > 0.2f);
                    Hold(handler.inputActions.left, dx < -0.2f);
                    if (falling && Mathf.Abs(dx) < 0.25f)
                    {
                        Hold(handler.inputActions.right, false);
                        Hold(handler.inputActions.left, false);
                    }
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
                if (hero.cState != null && !hero.cState.onGround && vy <= 0.35f && feet <= top + 2.05f
                    && Mathf.Abs(hero.transform.position.x - aim) < 1.15f
                    && Time.realtimeSinceStartup - lastSlash >= 0.41f)
                {
                    Hold(handler.inputActions.down, true);
                    Hold(handler.inputActions.attack, true);
                    hero.Attack(AttackDirection.downward);
                    lastSlash = Time.realtimeSinceStartup;
                    slashFrames = 3;
                    Log("explore pogo downslash down=true attack=true attacking=" + (hero.cState != null && hero.cState.attacking));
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

        private List<PlatformSurface> FindPlatforms(HeroController hero)
        {
            var surfaces = new List<PlatformSurface>();
            float feet = FeetY(hero);
            float originX = hero.transform.position.x;
            const float reach = 8.5f;
            PlatformSurface open = null;
            for (float x = originX - reach; x <= originX + reach; x += 0.45f)
            {
                float top;
                string name;
                if (!SurfaceBelow(hero, x, feet + 5.7f, out top, out name)) 
                {
                    open = null;
                    continue;
                }
                if (top < feet + 0.85f || top > feet + 5.59f)
                {
                    open = null;
                    continue;
                }
                if (open != null && Mathf.Abs(open.Top - top) < 0.35f && x - open.MaxX < 0.7f)
                {
                    open.MaxX = x;
                    open.CenterX = (open.MinX + open.MaxX) * 0.5f;
                    continue;
                }
                open = new PlatformSurface
                {
                    Name = name,
                    Top = top,
                    MinX = x,
                    MaxX = x,
                    CenterX = x
                };
                surfaces.Add(open);
            }
            for (int i = surfaces.Count - 1; i >= 0; i--)
            {
                if (surfaces[i].MaxX - surfaces[i].MinX < 0.4f) surfaces.RemoveAt(i);
            }
            return surfaces;
        }

        private IEnumerator JumpToPlatform(HeroController hero, PlatformSurface surface, JArray peaks, PlatformAttempt attempt, bool trace)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            float startX = hero.transform.position.x;
            bool fromLeft = startX <= surface.CenterX;
            float runUp = fromLeft ? surface.MinX - 1.6f : surface.MaxX + 1.6f;
            bool running = Mathf.Abs(surface.CenterX - startX) > 1.3f;
            if (running)
            {
                float walkUntil = Time.realtimeSinceStartup + 2.2f;
                while (Time.realtimeSinceStartup < walkUntil && Mathf.Abs(hero.transform.position.x - runUp) > 0.3f)
                {
                    Hold(handler.inputActions.right, hero.transform.position.x < runUp);
                    Hold(handler.inputActions.left, hero.transform.position.x > runUp);
                    yield return new WaitForFixedUpdate();
                }
                Hold(handler.inputActions.right, fromLeft);
                Hold(handler.inputActions.left, !fromLeft);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            }
            Log("platform run-up " + (running ? "running" : "standing") + " toward " + surface.Name
                + " from " + hero.transform.position.x.ToString("0.00"));
            TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            Hold(handler.inputActions.jump, true);
            float apex = hero.transform.position.y;
            Vector2 apexPos = hero.transform.position;
            for (int i = 0; i < 80; i++)
            {
                yield return new WaitForFixedUpdate();
                if (hero.transform.position.y > apex)
                {
                    apex = hero.transform.position.y;
                    apexPos = hero.transform.position;
                }
                float vy = BodyVelocity(hero).y;
                float feet = FeetY(hero);
                bool grounded = hero.cState != null && hero.cState.onGround;
                float dx = surface.CenterX - hero.transform.position.x;
                bool over = hero.transform.position.x >= surface.MinX - 0.35f && hero.transform.position.x <= surface.MaxX + 0.35f;
                if (trace)
                {
                    attempt.Trace.Add(new JObject
                    {
                        ["x"] = hero.transform.position.x,
                        ["y"] = hero.transform.position.y,
                        ["vy"] = vy,
                        ["onGround"] = grounded,
                        ["feetY"] = feet
                    });
                }
                if (grounded && i > 6 && Mathf.Abs(feet - surface.Top) <= 0.15f)
                {
                    Hold(handler.inputActions.right, false);
                    Hold(handler.inputActions.left, false);
                    Hold(handler.inputActions.jump, false);
                    attempt.Landed = true;
                    Log("platform land feet=" + feet.ToString("0.00") + " top=" + surface.Top.ToString("0.00")
                        + " x=" + hero.transform.position.x.ToString("0.00"));
                    break;
                }
                if (vy < 0f) Hold(handler.inputActions.jump, false);
                Hold(handler.inputActions.right, !over && dx > 0.12f);
                Hold(handler.inputActions.left, !over && dx < -0.12f);
                if (vy < 0f && over)
                {
                    Hold(handler.inputActions.right, false);
                    Hold(handler.inputActions.left, false);
                }
                if (i > 8 && grounded) break;
            }
            peaks.Add(new JObject { ["move"] = "platform", ["x"] = apexPos.x, ["y"] = apexPos.y });
            Hold(handler.inputActions.right, false);
            Hold(handler.inputActions.left, false);
            TestInput.Clear();
            if (!attempt.Landed)
            {
                float landUntil = Time.realtimeSinceStartup + 0.8f;
                while (Time.realtimeSinceStartup < landUntil && hero != null)
                {
                    yield return new WaitForFixedUpdate();
                    float feet = FeetY(hero);
                    bool grounded = hero.cState != null && hero.cState.onGround;
                    if (trace)
                    {
                        attempt.Trace.Add(new JObject
                        {
                            ["x"] = hero.transform.position.x,
                            ["y"] = hero.transform.position.y,
                            ["vy"] = BodyVelocity(hero).y,
                            ["onGround"] = grounded,
                            ["feetY"] = feet
                        });
                    }
                    if (grounded && Mathf.Abs(feet - surface.Top) <= 0.15f)
                    {
                        attempt.Landed = true;
                        break;
                    }
                    if (grounded) break;
                }
            }
            if (!attempt.Landed)
                attempt.Blocker = SolidHit(hero.transform.position, surface.CenterX >= startX ? 1f : -1f);
        }

        private static bool SurfaceBelow(HeroController hero, float x, float fromY, out float top, out string name)
        {
            top = 0f;
            name = "";
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return false;
                var method = physics.GetMethod("RaycastAll", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return false;
                object hits = method.Invoke(null, new object[] { new Vector2(x, fromY), Vector2.down, 6.4f });
                var array = hits as System.Array;
                if (array == null) return false;
                float bestY = float.NegativeInfinity;
                bool found = false;
                foreach (var hit in array)
                {
                    if (hit == null) continue;
                    var collider = hit.GetType().GetProperty("collider").GetValue(hit, null) as Component;
                    if (collider == null || !IsSolidBlocker(collider)) continue;
                    if (hero != null && collider.transform.IsChildOf(hero.transform)) continue;
                    if (collider.gameObject.layer != 8) continue;
                    var point = (Vector2)hit.GetType().GetProperty("point").GetValue(hit, null);
                    if (point.y > bestY)
                    {
                        bestY = point.y;
                        name = SolidName(collider);
                        found = true;
                    }
                }
                top = bestY;
                return found;
            }
            catch
            {
                return false;
            }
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
            if (lower.Contains("piece") || lower.Contains("debris") || lower.Contains("tutedoor"))
                return false;
            return collider.gameObject.layer == 8;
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
