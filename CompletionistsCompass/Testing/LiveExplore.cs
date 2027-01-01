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
            public float LaunchX;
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
            bool landedHere = false;
            Vector2 start = hero.transform.position;
            RememberSpot(frontier, seen, reached, start);
            float deadline = Time.realtimeSinceStartup + Mathf.Max(60f, step.MaxSeconds);
            float nextLog = Time.realtimeSinceStartup;
            float nextTopLog = Time.realtimeSinceStartup;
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
                if (Time.realtimeSinceStartup >= nextTopLog)
                {
                    FindPlatforms(hero);
                    nextTopLog = Time.realtimeSinceStartup + 30f;
                }
                if (Time.realtimeSinceStartup >= nextShot)
                {
                    shot++;
                    Capture(Path.Combine(resultsDir, "explore-" + shot.ToString("00") + ".png"));
                    nextShot = Time.realtimeSinceStartup + 30f;
                }

                ExploreSpot spot = BestFrontier(frontier, pocketDead);
                if (landedHere)
                {
                    spot = new ExploreSpot { Pos = hero.transform.position };
                    landedHere = false;
                    action = "chain";
                    Log("platform stay on landing x=" + hero.transform.position.x.ToString("0.00")
                        + " feet=" + FeetY(hero).ToString("0.00"));
                }
                else
                {
                    action = "goto";
                    yield return NavigateExplore(hero, spot.Pos, blocked);
                }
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

                string coarse = Mathf.RoundToInt(hero.transform.position.x / 3f) + ":" + Mathf.RoundToInt(FeetY(hero));
                if (action == "chain") platformTried.Remove(coarse);
                if (platformTried.Add(coarse))
                {
                    List<PlatformSurface> surfaces = FindPlatforms(hero);
                    surfaces.Sort(ComparePlatforms);
                    foreach (var surface in surfaces)
                    {
                        action = "platform " + surface.Name;
                        Vector2 from = hero.transform.position;
                        var attempt = new PlatformAttempt();
                        platformTraces++;
                        yield return JumpToPlatform(hero, surface, peaks, attempt, true);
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
                            ["launchX"] = attempt.LaunchX,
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
                            shot++;
                            Capture(Path.Combine(resultsDir, "land-" + shot.ToString("00") + ".png"));
                            Log("platform chain from feet=" + FeetY(hero).ToString("0.00")
                                + " x=" + hero.transform.position.x.ToString("0.00"));
                            landedHere = true;
                            break;
                        }
                        yield return NavigateExplore(hero, spot.Pos, blocked);
                    }
                    if (spot.Pos.x >= 158f && spot.Pos.y < 9f && surfaces.Count == 0)
                        pocketDead = true;
                    if (landedHere) continue;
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
            var scene = ReadLiveTops();
            int edges, shortReject, below, above, head;
            var tops = scene.Classify(out edges, out shortReject, out below, out above, out head);
            int heightDrop = 0;
            int reachDrop = 0;
            foreach (var top in tops)
            {
                if (top.Y < feet + 0.35f || top.Y > feet + 5.3f)
                {
                    heightDrop++;
                    continue;
                }
                if (top.MaxX < originX - 8.5f || top.MinX > originX + 8.5f)
                {
                    reachDrop++;
                    continue;
                }
                surfaces.Add(new PlatformSurface
                {
                    Name = top.Name,
                    Top = top.Y,
                    MinX = top.MinX,
                    MaxX = top.MaxX,
                    CenterX = (top.MinX + top.MaxX) * 0.5f
                });
            }
            string samples = "";
            for (int s = 0; s < scene.AboveSamples.Count; s++)
                samples += " [" + scene.AboveSamples[s] + " feet=" + feet.ToString("0.00") + "]";
            Log("above rejects" + samples);
            Log("tops live=" + tops.Count + " edges=" + edges
                + " reject short=" + shortReject + " below=" + below + " above=" + above + " head=" + head
                + " height=" + heightDrop + " reach=" + reachDrop
                + " candidates=" + surfaces.Count
                + " feet=" + feet.ToString("0.00")
                + " posY=" + hero.transform.position.y.ToString("0.00")
                + (surfaces.Count > 0 ? " chosen=" + surfaces[0].Name + " top=" + surfaces[0].Top.ToString("0.00") : " chosen=none"));
            return surfaces;
        }

        private static TopScene ReadLiveTops()
        {
            var scene = new TopScene();
            var colliderType = System.Type.GetType("UnityEngine.Collider2D, UnityEngine.Physics2DModule")
                ?? System.Type.GetType("UnityEngine.Collider2D, UnityEngine");
            if (colliderType == null) return scene;
            var found = Object.FindObjectsOfType(colliderType);
            if (found == null) return scene;
            foreach (var item in found)
            {
                var collider = item as Component;
                if (collider == null || !IsSolidBlocker(collider)) continue;
                string name = SolidName(collider);
                if (collider.GetType().Name.IndexOf("BoxCollider2D", System.StringComparison.Ordinal) >= 0)
                {
                    float top, minX, maxX, midX;
                    if (!ReadBounds(collider, out top, out minX, out maxX, out midX)) continue;
                    float bottom = top;
                    try
                    {
                        var bounds = (Bounds)collider.GetType().GetProperty("bounds").GetValue(collider, null);
                        bottom = bounds.min.y;
                    }
                    catch { }
                    scene.AddBox(name, minX, maxX, bottom, top);
                    continue;
                }
                var edges = EdgesOf(collider);
                if (edges.Count < 2) continue;
                var xy = new float[edges.Count * 2];
                for (int i = 0; i < edges.Count; i++)
                {
                    xy[i * 2] = edges[i].x;
                    xy[i * 2 + 1] = edges[i].y;
                }
                scene.AddPoly(name, xy);
            }
            return scene;
        }

        private static List<PlatformSurface> WalkableEdges()
        {
            var edges = new List<PlatformSurface>();
            var colliderType = System.Type.GetType("UnityEngine.Collider2D, UnityEngine.Physics2DModule")
                ?? System.Type.GetType("UnityEngine.Collider2D, UnityEngine");
            if (colliderType == null) return edges;
            var found = Object.FindObjectsOfType(colliderType);
            if (found == null) return edges;
            foreach (var item in found)
            {
                var collider = item as Component;
                if (collider == null || !IsSolidBlocker(collider)) continue;
                foreach (var edge in EdgesOf(collider))
                {
                    float minX = Mathf.Min(edge.x, edge.z);
                    float maxX = Mathf.Max(edge.x, edge.z);
                    if (maxX - minX < 0.45f) continue;
                    if (Mathf.Abs(edge.y - edge.w) > 0.08f) continue;
                    float top = (edge.y + edge.w) * 0.5f;
                    float mid = (minX + maxX) * 0.5f;
                    if (!SolidJustBelow(mid, top) || SolidJustAbove(mid, top)) continue;
                    edges.Add(new PlatformSurface
                    {
                        Name = SolidName(collider),
                        Top = top,
                        MinX = minX,
                        MaxX = maxX,
                        CenterX = mid
                    });
                }
            }
            return edges;
        }

        private static List<Vector4> EdgesOf(Component collider)
        {
            var edges = new List<Vector4>();
            string type = collider.GetType().Name;
            if (type.IndexOf("BoxCollider2D", System.StringComparison.Ordinal) >= 0)
            {
                float top, minX, maxX, midX;
                if (!ReadBounds(collider, out top, out minX, out maxX, out midX)) return edges;
                float bottom = top;
                try
                {
                    var bounds = (Bounds)collider.GetType().GetProperty("bounds").GetValue(collider, null);
                    bottom = bounds.min.y;
                }
                catch { }
                edges.Add(new Vector4(minX, top, maxX, top));
                edges.Add(new Vector4(minX, bottom, maxX, bottom));
                return edges;
            }
            try
            {
                var pathCountProp = collider.GetType().GetProperty("pathCount");
                if (pathCountProp != null)
                {
                    int paths = (int)pathCountProp.GetValue(collider, null);
                    var getPath = collider.GetType().GetMethod("GetPath", new[] { typeof(int) });
                    for (int p = 0; p < paths; p++)
                        AddPointEdges(edges, getPath.Invoke(collider, new object[] { p }) as System.Array, collider.transform);
                    return edges;
                }
                var pointsProp = collider.GetType().GetProperty("points");
                if (pointsProp != null)
                    AddPointEdges(edges, pointsProp.GetValue(collider, null) as System.Array, collider.transform);
            }
            catch { }
            return edges;
        }

        private static void AddPointEdges(List<Vector4> edges, System.Array points, Transform transform)
        {
            if (points == null || points.Length < 2) return;
            Vector2 prev = PointAt(points, points.Length - 1, transform);
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 next = PointAt(points, i, transform);
                edges.Add(new Vector4(prev.x, prev.y, next.x, next.y));
                prev = next;
            }
        }

        private static Vector2 PointAt(System.Array points, int index, Transform transform)
        {
            Vector2 local = (Vector2)points.GetValue(index);
            Vector3 world = transform.TransformPoint(new Vector3(local.x, local.y, 0f));
            return new Vector2(world.x, world.y);
        }

        private static bool SolidJustBelow(float x, float top)
        {
            float hit;
            string name;
            return RaycastSolid(new Vector2(x, top - 0.02f), Vector2.down, 0.18f, out hit, out name);
        }

        private static bool SolidJustAbove(float x, float top)
        {
            float hit;
            string name;
            return RaycastSolid(new Vector2(x, top + 0.04f), Vector2.up, 0.16f, out hit, out name);
        }

        private IEnumerator JumpToPlatform(HeroController hero, PlatformSurface surface, JArray peaks, PlatformAttempt attempt, bool trace)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            float startX = hero.transform.position.x;
            float floorFeet = FeetY(hero);
            float launchX;
            int dir;
            string reject = "";
            var launchScene = ReadLiveTops();
            var launchTop = new TopGeom { Name = surface.Name, Y = surface.Top, MinX = surface.MinX, MaxX = surface.MaxX };
            if (!launchScene.FindLaunch(launchTop, floorFeet, out launchX, out dir, out reject))
            {
                Log("platform validator " + surface.Name + " found no launch: " + reject);
                yield return FallbackJumps(hero, surface, peaks, attempt, floorFeet, trace);
                yield break;
            }
            attempt.LaunchX = launchX;
            float walkUntil = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < walkUntil && Mathf.Abs(hero.transform.position.x - launchX) > 0.18f)
            {
                Hold(handler.inputActions.right, hero.transform.position.x < launchX);
                Hold(handler.inputActions.left, hero.transform.position.x > launchX);
                yield return new WaitForFixedUpdate();
            }
            Hold(handler.inputActions.right, false);
            Hold(handler.inputActions.left, false);
            if (Mathf.Abs(hero.transform.position.x - launchX) > 0.45f || FeetY(hero) > floorFeet + 0.6f)
            {
                attempt.Blocker = "launch walk failed";
                yield break;
            }
            Face(hero, dir);
            bool wallEdge = Mathf.Abs(launchX - (dir > 0 ? surface.MinX : surface.MaxX)) <= 2.1f;
            Log("platform launch " + (wallEdge ? "wall-edge " : "") + surface.Name
                + " from " + hero.transform.position.x.ToString("0.00")
                + " toward " + surface.CenterX.ToString("0.00")
                + " top=" + surface.Top.ToString("0.00"));
            Hold(handler.inputActions.right, false);
            Hold(handler.inputActions.left, false);
            TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            Hold(handler.inputActions.jump, true);
            Log("platform jump-then-drift " + surface.Name + " until feet>" + (surface.Top + 0.5f).ToString("0.00"));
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
                if (feet < surface.Top + 0.5f && vy > 0f)
                {
                    Hold(handler.inputActions.right, false);
                    Hold(handler.inputActions.left, false);
                }
                else if (!over || vy < 0f)
                {
                    Hold(handler.inputActions.right, dx > 0.12f);
                    Hold(handler.inputActions.left, dx < -0.12f);
                }
                if (i > 4 && !grounded && vy < 1f && feet < surface.Top - 0.2f && string.IsNullOrEmpty(attempt.Blocker))
                    attempt.Blocker = ContactName(hero);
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
            if (!attempt.Landed && string.IsNullOrEmpty(attempt.Blocker))
                attempt.Blocker = ContactName(hero);
            if (!attempt.Landed && string.IsNullOrEmpty(attempt.Blocker))
                attempt.Blocker = SolidHit(hero.transform.position, dir);
        }

        private static bool WalkableTop(float x, float top)
        {
            float up;
            string ignored;
            if (RaycastSolid(new Vector2(x, top + 0.05f), Vector2.up, 1.4f, out up, out ignored)) return false;
            return !HeroBoxHits(new Vector2(x, top + 0.05f + 0.7f), 0.46f, 1.35f);
        }

        private static bool PickLaunch(HeroController hero, PlatformSurface surface, float floorFeet, out float launchX, out int dir, out string reject)
        {
            launchX = hero.transform.position.x;
            dir = 1;
            reject = "";
            float[] speeds = { 8.3f, 4.15f, 0f };
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side < 0 ? surface.MinX : surface.MaxX;
                int toward = -side;
                for (float gap = 0.5f; gap <= 6.01f; gap += 0.5f)
                {
                    float x = edge + side * gap;
                    float floorTop;
                    string floorName;
                    if (!SurfaceBelow(hero, x, floorFeet + 0.8f, out floorTop, out floorName) || Mathf.Abs(floorTop - floorFeet) > 0.45f)
                    {
                        if (reject.Length < 180) reject += " x=" + x.ToString("0.00") + " no floor;";
                        continue;
                    }
                    float ceiling = CeilingClearanceAt(x, floorFeet);
                    if (ceiling < 1.6f)
                    {
                        if (reject.Length < 180) reject += " x=" + x.ToString("0.00") + " headroom " + ceiling.ToString("0.00") + ";";
                        continue;
                    }
                    bool arcOk = false;
                    string arcWhy = "out of reach";
                    foreach (float speed in speeds)
                    {
                        string why = ArcWhy(x, floorFeet, toward, speed, surface);
                        if (why == null) { arcOk = true; break; }
                        arcWhy = why;
                    }
                    if (!arcOk)
                    {
                        if (reject.Length < 180) reject += " x=" + x.ToString("0.00") + " " + arcWhy + ";";
                        continue;
                    }
                    launchX = x;
                    dir = toward;
                    return true;
                }
            }
            if (reject.Length == 0) reject = "no candidate";
            return false;
        }

        private static string ArcWhy(float launchX, float floorFeet, int dir, float speed, PlatformSurface surface)
        {
            if (surface.Top - floorFeet > 5.59f) return "out of reach";
            float near = dir > 0 ? surface.MinX : surface.MaxX;
            bool cleared = speed < 0.1f;
            for (int i = 1; i <= 60; i++)
            {
                float t = i * 0.02f;
                float x = launchX + dir * speed * t;
                float feet = floorFeet + JumpFeet(t);
                if (!cleared)
                {
                    bool pastNear = dir > 0 ? x + 0.25f >= near : x - 0.25f <= near;
                    if (pastNear)
                    {
                        if (feet < surface.Top + 0.3f) return "arc edge below top";
                        cleared = true;
                    }
                }
                bool over = x >= surface.MinX - 0.25f && x <= surface.MaxX + 0.25f;
                if (x > surface.MinX && x < surface.MaxX && feet < surface.Top + 0.05f)
                    return "arc passes under platform";
                if (feet > floorFeet + 0.4f && !(over && feet <= surface.Top + 0.7f))
                {
                    string hit = HeroBoxHitName(new Vector2(x, feet + 0.64f), 0.46f, 1.22f);
                    if (!string.IsNullOrEmpty(hit) && hit != surface.Name) return "arc collision with " + hit;
                }
                if (t > 1.15f) break;
            }
            if (!cleared)
            {
                float reach = launchX + dir * speed * 1.02f;
                bool canReach = dir > 0 ? reach >= surface.MinX - 0.2f : reach <= surface.MaxX + 0.2f;
                if (!canReach) return "out of reach";
            }
            return null;
        }

        private static float JumpFeet(float t)
        {
            if (t <= 0f) return 0f;
            if (t < 0.52f)
            {
                float u = t / 0.52f;
                return 5.59f * (2f * u - u * u);
            }
            if (t < 1.02f)
            {
                float u = (t - 0.52f) / 0.50f;
                return 5.59f * (1f - u * u);
            }
            return 0f;
        }

        private static float CeilingClearanceAt(float x, float feet)
        {
            float hit;
            string name;
            if (!RaycastSolid(new Vector2(x, feet + 1.35f), Vector2.up, 6f, out hit, out name)) return 6f;
            return hit;
        }

        private static bool RaycastSolid(Vector2 origin, Vector2 direction, float distance, out float hitDistance, out string name)
        {
            hitDistance = distance;
            name = "";
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return false;
                var method = physics.GetMethod("RaycastAll", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return false;
                object hits = method.Invoke(null, new object[] { origin, direction, distance });
                var array = hits as System.Array;
                if (array == null) return false;
                bool found = false;
                foreach (var hit in array)
                {
                    if (hit == null) continue;
                    var collider = hit.GetType().GetProperty("collider").GetValue(hit, null) as Component;
                    if (collider == null || !IsSolidBlocker(collider)) continue;
                    float dist = (float)hit.GetType().GetProperty("distance").GetValue(hit, null);
                    if (!found || dist < hitDistance)
                    {
                        hitDistance = dist;
                        name = SolidName(collider);
                        found = true;
                    }
                }
                return found;
            }
            catch
            {
                return false;
            }
        }

        private IEnumerator FallbackJumps(HeroController hero, PlatformSurface surface, JArray peaks, PlatformAttempt attempt, float floorFeet, bool trace)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            float[] speeds = { 1f, 0.5f, 0f };
            float[] holds = { 1.2f, 0.7f };
            int jumps = 0;
            string lastBonk = "";
            int sameBonk = 0;
            for (int side = -1; side <= 1 && !attempt.Landed && jumps < 10; side += 2)
            {
                float edge = side < 0 ? surface.MinX : surface.MaxX;
                int dir = -side;
                for (float gap = 0.8f; gap <= 4.01f && !attempt.Landed && jumps < 10; gap += 0.8f)
                {
                    float launchX = edge + side * gap;
                    if (launchX > surface.MinX - 0.35f && launchX < surface.MaxX + 0.35f) continue;
                    float floorTop;
                    string floorName;
                    if (!SurfaceBelow(hero, launchX, floorFeet + 0.8f, out floorTop, out floorName)) continue;
                    if (Mathf.Abs(floorTop - floorFeet) > 0.45f) continue;
                    if (CeilingClearanceAt(launchX, floorFeet) < 1.6f) continue;
                    foreach (float speed in speeds)
                    {
                        foreach (float hold in holds)
                        {
                            if (attempt.Landed || jumps >= 10) break;
                            attempt.LaunchX = launchX;
                            attempt.Trace = new JArray();
                            Log("platform fallback " + surface.Name + " launch=" + launchX.ToString("0.00")
                                + " speed=" + speed.ToString("0.0") + " hold=" + hold.ToString("0.0"));
                            yield return WalkLaunch(hero, launchX);
                            if (Mathf.Abs(hero.transform.position.x - launchX) > 0.55f) continue;
                            jumps++;
                            yield return JumpToward(hero, surface, dir, speed, hold, peaks, attempt, trace);
                            string bonk = attempt.Landed ? "" : BonkKey(attempt);
                            if (!attempt.Landed && bonk == lastBonk)
                            {
                                sameBonk++;
                                if (sameBonk >= 1)
                                {
                                    Log("platform fallback stop repeated bonk " + bonk);
                                    attempt.Blocker = "repeated bonk " + bonk;
                                    yield break;
                                }
                            }
                            else sameBonk = 0;
                            lastBonk = bonk;
                        }
                    }
                }
            }
            if (!attempt.Landed && string.IsNullOrEmpty(attempt.Blocker))
                attempt.Blocker = "fallback jumps missed " + surface.Name + " after " + jumps;
        }

        private static string ContactName(HeroController hero)
        {
            string up = "";
            float hit;
            RaycastSolid(new Vector2(hero.transform.position.x, FeetY(hero) + 1.2f), Vector2.up, 0.8f, out hit, out up);
            if (!string.IsNullOrEmpty(up)) return up;
            string side = SolidHit(hero.transform.position, 1f);
            if (!string.IsNullOrEmpty(side)) return side;
            return SolidHit(hero.transform.position, -1f);
        }

        private static string BonkKey(PlatformAttempt attempt)
        {
            float peak = 0f;
            foreach (var item in attempt.Trace)
            {
                var row = item as JObject;
                if (row == null) continue;
                float feet = row.Value<float>("feetY");
                if (feet > peak) peak = feet;
            }
            return peak.ToString("0.00");
        }

        private IEnumerator WalkLaunch(HeroController hero, float launchX)
        {
            var handler = InputHandler.Instance;
            float until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until && hero != null && Mathf.Abs(hero.transform.position.x - launchX) > 0.18f)
            {
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, hero.transform.position.x < launchX);
                    Hold(handler.inputActions.left, hero.transform.position.x > launchX);
                }
                yield return new WaitForFixedUpdate();
            }
            if (handler != null && handler.inputActions != null)
            {
                Hold(handler.inputActions.right, false);
                Hold(handler.inputActions.left, false);
            }
        }

        private IEnumerator JumpToward(HeroController hero, PlatformSurface surface, int dir, float speed, float hold, JArray peaks, PlatformAttempt attempt, bool trace)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            Face(hero, dir == 0 ? 1 : dir);
            if (speed >= 0.9f)
            {
                Hold(handler.inputActions.right, dir > 0);
                Hold(handler.inputActions.left, dir < 0);
                for (int run = 0; run < 6; run++) yield return new WaitForFixedUpdate();
            }
            if (hold >= 1f) TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            Hold(handler.inputActions.jump, true);
            float started = Time.realtimeSinceStartup;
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
                if (hold < 1f && Time.realtimeSinceStartup - started >= hold) Hold(handler.inputActions.jump, false);
                bool over = hero.transform.position.x >= surface.MinX - 0.3f && hero.transform.position.x <= surface.MaxX + 0.3f;
                float dx = surface.CenterX - hero.transform.position.x;
                if (vy < 0f)
                {
                    Hold(handler.inputActions.right, dx > 0.15f);
                    Hold(handler.inputActions.left, dx < -0.15f);
                }
                else if (speed < 0.1f)
                {
                    Hold(handler.inputActions.right, false);
                    Hold(handler.inputActions.left, false);
                }
                else
                {
                    bool pulse = speed > 0.9f || (i % 2 == 0);
                    Hold(handler.inputActions.right, dir > 0 && pulse);
                    Hold(handler.inputActions.left, dir < 0 && pulse);
                }
                if (grounded && i > 6 && Mathf.Abs(feet - surface.Top) <= 0.15f)
                {
                    Hold(handler.inputActions.right, false);
                    Hold(handler.inputActions.left, false);
                    attempt.Landed = true;
                    break;
                }
                if (i > 8 && grounded) break;
            }
            peaks.Add(new JObject { ["move"] = "platform-fallback", ["x"] = apexPos.x, ["y"] = apexPos.y });
            TestInput.Clear();
        }

        private static string HeroBoxHitName(Vector2 center, float width, float height)
        {
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return "";
                var method = physics.GetMethod("OverlapBoxAll", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return "";
                object hits = method.Invoke(null, new object[] { center, new Vector2(width, height), 0f });
                var array = hits as System.Array;
                if (array == null) return "";
                foreach (var item in array)
                {
                    var collider = item as Component;
                    if (collider == null || !IsSolidBlocker(collider)) continue;
                    var hero = HeroController.instance;
                    if (hero != null && collider.transform.IsChildOf(hero.transform)) continue;
                    return SolidName(collider);
                }
                return "";
            }
            catch
            {
                return "";
            }
        }

        private static bool HeroBoxHits(Vector2 center, float width, float height)
        {
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return false;
                var method = physics.GetMethod("OverlapBoxAll", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return false;
                object hits = method.Invoke(null, new object[] { center, new Vector2(width, height), 0f });
                var array = hits as System.Array;
                if (array == null) return false;
                foreach (var item in array)
                {
                    var collider = item as Component;
                    if (collider == null || !IsSolidBlocker(collider)) continue;
                    var hero = HeroController.instance;
                    if (hero != null && collider.transform.IsChildOf(hero.transform)) continue;
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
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

        private IEnumerator PlatformTest(TestStep step)
        {
            if (!HeroReady())
            {
                string sceneName = GameManager.instance != null ? GameManager.instance.sceneName : "";
                yield return WaitForHero("platform-test", 30f, sceneName);
            }
            var hero = HeroController.instance;
            if (!HeroReady() || hero == null)
            {
                Log("platform-test needs the Knight ready.");
                _runFailed = true;
                yield break;
            }
            float deadline = Time.realtimeSinceStartup + Mathf.Max(60f, step.MaxSeconds);
            int broken = 0;
            int shotClimb = 0;
            float nextLog = Time.realtimeSinceStartup;
            float walkStarted = Time.realtimeSinceStartup;
            Log("platform-test start doors");
            while (Time.realtimeSinceStartup < deadline && broken < 5 && hero.transform.position.x < 140f)
            {
                if (Time.realtimeSinceStartup >= nextLog)
                {
                    Log("platform-test walk x=" + hero.transform.position.x.ToString("0.00")
                        + " broken=" + broken);
                    nextLog = Time.realtimeSinceStartup + 2f;
                }
                Breakable door = NextBreakable(hero.transform.position, hero.transform.position.x + 16f, null);
                if (door != null && StillBlocking(door) && Mathf.Abs(FacingDelta(hero.transform.position, door)) < 4f)
                {
                    Log("platform-test break " + door.name + " at " + hero.transform.position.x.ToString("0.00"));
                    float breakUntil = Time.realtimeSinceStartup + 12f;
                    yield return BreakExploreDoor(hero, door);
                    if (Time.realtimeSinceStartup > breakUntil)
                        Log("platform-test break timeout " + door.name);
                    if (!StillBlocking(door)) broken++;
                    else Log("platform-test door still blocking " + door.name);
                    walkStarted = Time.realtimeSinceStartup;
                    continue;
                }
                if (Time.realtimeSinceStartup - walkStarted > 8f)
                {
                    Log("platform-test walk timeout at " + hero.transform.position.x.ToString("0.00")
                        + " contact=" + ContactName(hero));
                    walkStarted = Time.realtimeSinceStartup;
                }
                var handler = InputHandler.Instance;
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, true);
                    Hold(handler.inputActions.left, false);
                }
                yield return new WaitForFixedUpdate();
            }
            TestInput.Clear();
            Log("platform-test doors done broken=" + broken + " x=" + hero.transform.position.x.ToString("0.00"));
            var climbPeaks = new JArray();
            for (int climb = 0; climb < 8 && hero.transform.position.x < 140.5f && Time.realtimeSinceStartup < deadline; climb++)
            {
                var options = FindPlatforms(hero);
                options.Sort(ComparePlatforms);
                Log("platform-test climb step " + climb + " x=" + hero.transform.position.x.ToString("0.00")
                    + " feet=" + FeetY(hero).ToString("0.00") + " candidates=" + options.Count);
                if (options.Count == 0)
                {
                    yield return WalkLaunch(hero, Mathf.Min(141f, hero.transform.position.x + 4f));
                    continue;
                }
                var climbAttempt = new PlatformAttempt();
                yield return JumpToPlatform(hero, options[0], climbPeaks, climbAttempt, true);
                Log("platform-test climb landed=" + climbAttempt.Landed + " feet=" + FeetY(hero).ToString("0.00")
                    + " blocker=" + climbAttempt.Blocker);
                if (climbAttempt.Landed)
                {
                    shotClimb++;
                    Capture(Path.Combine(_plan.ResultsDir ?? ".", "land-climb-" + shotClimb + ".png"));
                }
            }
            Log("platform-test goto launch 142.63 from " + hero.transform.position.x.ToString("0.00"));
            yield return WalkLaunch(hero, 142.63f);
            bool atLaunch = Mathf.Abs(hero.transform.position.x - 142.63f) <= 0.3f;
            Log(atLaunch
                ? "platform-test at launch " + hero.transform.position.x.ToString("0.00") + "," + hero.transform.position.y.ToString("0.00")
                    + " feet=" + FeetY(hero).ToString("0.00")
                : "platform-test NOT at launch x=" + hero.transform.position.x.ToString("0.00")
                    + " feet=" + FeetY(hero).ToString("0.00") + " contact=" + ContactName(hero));
            if (!atLaunch)
            {
                _runFailed = true;
                yield break;
            }
            var peaks = new JArray();
            var target = new PlatformSurface
            {
                Name = "plat_float_09",
                Top = 12.96f,
                MinX = 146.13f,
                MaxX = 147.98f,
                CenterX = 147.05f
            };
            var attempt = new PlatformAttempt();
            yield return JumpToPlatform(hero, target, peaks, attempt, true);
            Log("platform-test plat_float_09 landed=" + attempt.Landed + " feet=" + FeetY(hero).ToString("0.00")
                + " blocker=" + attempt.Blocker);
            var resultsDir = _plan.ResultsDir ?? ".";
            Directory.CreateDirectory(resultsDir);
            File.WriteAllText(Path.Combine(resultsDir, "platform-test.json"), new JObject
            {
                ["landed"] = attempt.Landed,
                ["launchX"] = attempt.LaunchX,
                ["feetY"] = FeetY(hero),
                ["x"] = hero.transform.position.x,
                ["y"] = hero.transform.position.y,
                ["trace"] = attempt.Trace
            }.ToString(Formatting.Indented));
            if (attempt.Landed)
            {
                for (int hop = 0; hop < 6 && Time.realtimeSinceStartup < deadline; hop++)
                {
                    var next = FindPlatforms(hero);
                    next.Sort(ComparePlatforms);
                    if (next.Count == 0) break;
                    var chosen = next[0];
                    Log("platform-test chain " + chosen.Name + " top=" + chosen.Top.ToString("0.00"));
                    var hopAttempt = new PlatformAttempt();
                    yield return JumpToPlatform(hero, chosen, peaks, hopAttempt, true);
                    if (!hopAttempt.Landed) break;
                }
            }
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "platform-test" : step.Label,
                ["landed"] = attempt.Landed,
                ["ok"] = attempt.Landed
            });
        }
    }
}
