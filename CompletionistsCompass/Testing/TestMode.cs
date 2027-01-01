using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GlobalEnums;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CompletionistsCompass
{
    internal sealed class TestPlan
    {
        public int Slot = 4;
        public string ResultsDir = "";
        public float TimeoutSeconds = 180f;
        public bool AllowSave = false;
        public bool Screenshot = true;
        public List<TestStep> Steps = new List<TestStep>();
    }

    internal sealed class TestStep
    {
        public string Action = "";
        public string Scene = "";
        public string Gate = "";
        public float WaitSeconds = 2f;
        public int Step = 0;
        public int TargetStep = 0;
        public float MaxSeconds = 90f;
        public int MaxSteps = 10;
        public float MaxSecondsPerStep = 90f;
        public float BossStallSeconds = 12f;
        public string Label = "";
    }

    internal sealed partial class TestMode : MonoBehaviour
    {
        private static TestMode _instance;
        private TestPlan _plan;
        private string _logPath;
        private readonly List<JObject> _records = new List<JObject>();
        private bool _finished;
        private bool _runFailed;
        private float _started;

        public static bool Active
        {
            get { return _instance != null; }
        }

        public static bool AllowSave
        {
            get { return _instance != null && _instance._plan != null && _instance._plan.AllowSave; }
        }

        public static bool Requested
        {
            get { return !string.IsNullOrEmpty(FindPlanPath()); }
        }

        public static void FailInit(string error)
        {
            string planPath = FindPlanPath();
            if (string.IsNullOrEmpty(planPath)) return;
            string resultsDir = "compass-test-results";
            try
            {
                if (File.Exists(planPath))
                {
                    var plan = JsonConvert.DeserializeObject<TestPlan>(File.ReadAllText(planPath));
                    if (plan != null && !string.IsNullOrEmpty(plan.ResultsDir)) resultsDir = plan.ResultsDir;
                }
                Directory.CreateDirectory(resultsDir);
                var results = new JObject
                {
                    ["ok"] = false,
                    ["error"] = error ?? "init failed",
                    ["records"] = new JArray()
                };
                File.WriteAllText(Path.Combine(resultsDir, "results.json"), results.ToString(Formatting.Indented));
                File.AppendAllText(Path.Combine(resultsDir, "compass-test.log"), "Init failed: " + error + "\n");
            }
            catch
            {
            }
            Application.Quit();
        }

        public static void Boot()
        {
            string planPath = FindPlanPath();
            if (string.IsNullOrEmpty(planPath) || !File.Exists(planPath)) return;

            var host = new GameObject("CompletionistsCompass TestMode");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<TestMode>();
            _instance.Begin(planPath);
        }

        private static string FindPlanPath()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-ccTest") return args[i + 1];
            }
            try
            {
                string dll = Assembly.GetExecutingAssembly().Location;
                string beside = Path.Combine(Path.GetDirectoryName(dll) ?? "", "CompassTest.json");
                if (File.Exists(beside)) return beside;
            }
            catch
            {
            }
            return null;
        }

        private void Begin(string planPath)
        {
            _started = Time.realtimeSinceStartup;
            try
            {
                _plan = JsonConvert.DeserializeObject<TestPlan>(File.ReadAllText(planPath)) ?? new TestPlan();
            }
            catch (Exception e)
            {
                _plan = new TestPlan();
                Log("Plan could not be read: " + e.Message);
            }
            if (_plan.Slot != 4)
            {
                Log("Refusing slot " + _plan.Slot + ". Test mode only loads slot 4.");
                Finish(false);
                return;
            }
            if (string.IsNullOrEmpty(_plan.ResultsDir))
            {
                _plan.ResultsDir = Path.Combine(Path.GetDirectoryName(planPath) ?? ".", "compass-test-results");
            }
            Directory.CreateDirectory(_plan.ResultsDir);
            _logPath = Path.Combine(_plan.ResultsDir, "compass-test.log");
            Log("Test mode started with " + planPath);
            TestInput.Install();
            StartCoroutine(Run());
        }

        private void Update()
        {
            if (_finished || _plan == null) return;
            if (Time.realtimeSinceStartup - _started > _plan.TimeoutSeconds)
            {
                Log("Hard timeout.");
                Finish(false);
            }
            TestInput.MaintainFullJump();
        }

        private IEnumerator Run()
        {
            yield return WaitForMenu();
            if (_finished) yield break;

            bool startsNew = _plan.Steps != null && _plan.Steps.Count > 0
                && string.Equals(_plan.Steps[0].Action, "newGame", StringComparison.OrdinalIgnoreCase);
            if (!startsNew)
            {
                Log("Loading slot 4.");
                GameManager.instance.LoadGameFromUI(4);
                yield return WaitForGameplay();
                if (_finished) yield break;
                if (!HeroReady())
                {
                    _runFailed = true;
                    Finish(false);
                    yield break;
                }
            }

            if (_plan.Steps == null || _plan.Steps.Count == 0)
            {
                _plan.Steps = new List<TestStep>
                {
                    new TestStep { Action = "record", Label = "after-load", WaitSeconds = 2f }
                };
            }

            foreach (var step in _plan.Steps)
            {
                if (_finished) yield break;
                yield return RunStep(step);
                if (_runFailed)
                {
                    Finish(false);
                    yield break;
                }
            }
            Finish(!_runFailed);
        }

        private IEnumerator RunStep(TestStep step)
        {
            string action = (step.Action ?? "").Trim().ToLowerInvariant();
            Log("Step " + action + " " + step.Label);
            if (action == "waitload" || action == "wait")
            {
                yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, step.WaitSeconds));
            }
            else if (action == "teleport")
            {
                yield return Teleport(step.Scene, step.Gate);
                yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, step.WaitSeconds));
            }
            else if (action == "selectstep")
            {
                if (step.Step >= 1) CompassState.ForceSelect(step.Step);
                yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, step.WaitSeconds));
            }
            else if (action == "openmap")
            {
                TryOpenMap();
                yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, step.WaitSeconds));
            }
            else if (action == "walkroute")
            {
                yield return WalkRoute(step);
            }
            else if (action == "newgame")
            {
                yield return StartFreshGame();
            }
            else if (action == "playroute")
            {
                yield return PlayRoute(step);
            }
            else if (action == "dumpscene")
            {
                yield return DumpScene(step);
            }
            else if (action == "calibrate")
            {
                yield return Calibrate(step);
            }
            else if (action == "explore")
            {
                yield return Explore(step);
            }
            else if (action == "platformtest")
            {
                yield return PlatformTest(step);
            }

            if (action == "record" || action == "teleport" || action == "selectstep" || action == "openmap" || action == "walkroute")
            {
                if (step.WaitSeconds > 0f && action == "record")
                {
                    yield return new WaitForSecondsRealtime(step.WaitSeconds);
                }
                Record(string.IsNullOrEmpty(step.Label) ? action : step.Label);
            }
        }

        private IEnumerator Teleport(string scene, string gate)
        {
            if (string.IsNullOrEmpty(scene) || GameManager.instance == null)
            {
                Log("Teleport skipped: no scene.");
                yield break;
            }
            var info = new GameManager.SceneLoadInfo
            {
                SceneName = scene,
                EntryGateName = gate ?? "",
                EntryDelay = 0f,
                Visualization = GameManager.SceneLoadVisualizations.Default,
                PreventCameraFadeOut = false,
                WaitForSceneTransitionCameraFade = true
            };
            Log("Teleport to " + scene + " gate " + gate);
            GameManager.instance.BeginSceneTransition(info);
            float until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until)
            {
                if (GameManager.instance != null && GameManager.instance.sceneName == scene && !GameManager.instance.IsInSceneTransition)
                {
                    yield break;
                }
                yield return null;
            }
            Log("Teleport timed out in " + (GameManager.instance != null ? GameManager.instance.sceneName : "?"));
        }

        private IEnumerator WaitForMenu()
        {
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until)
            {
                if (GameManager.instance != null && GameManager.instance.sceneName == "Menu_Title") yield break;
                yield return null;
            }
            Log("Menu did not appear.");
        }

        private IEnumerator WaitForGameplay()
        {
            yield return WaitForHero("gameplay", 90f, null);
        }

        private IEnumerator StartFreshGame()
        {
            if (_plan.Slot != 4)
            {
                Log("newGame refused slot " + _plan.Slot);
                _runFailed = true;
                yield break;
            }
            Log("Creating a new Normal save in slot 4.");
            GameManager.instance.profileID = 4;
            var ui = UIManager.instance;
            if (ui != null) ui.StartNewGame(false, false);
            else GameManager.instance.StartNewGame(false, false);

            bool ready = false;
            yield return WaitForHero("newGame", 180f, "Tutorial_01", ok => ready = ok);
            string scene = GameManager.instance != null ? GameManager.instance.sceneName : "";
            _records.Add(new Newtonsoft.Json.Linq.JObject
            {
                ["label"] = "newGame",
                ["scene"] = scene,
                ["slot"] = 4,
                ["hero"] = HeroReady(),
                ["ok"] = ready && GameManager.instance != null && GameManager.instance.profileID == 4
            });
            if (!ready)
            {
                Log("newGame did not reach Tutorial_01 with the Knight spawned.");
                Capture(System.IO.Path.Combine(_plan.ResultsDir, "newgame-failed.png"));
                _runFailed = true;
            }
        }

        private IEnumerator WaitForHero(string label, float seconds, string requiredScene)
        {
            bool ready = false;
            yield return WaitForHero(label, seconds, requiredScene, ok => ready = ok);
            if (!ready) Log(label + " did not finish loading.");
        }

        private IEnumerator WaitForHero(string label, float seconds, string requiredScene, System.Action<bool> done)
        {
            float until = Time.realtimeSinceStartup + seconds;
            string lastScene = "";
            while (Time.realtimeSinceStartup < until)
            {
                string scene = GameManager.instance != null ? GameManager.instance.sceneName : "";
                if (scene != lastScene)
                {
                    lastScene = scene;
                    Log(label + " scene " + scene);
                }
                if (scene == "Opening_Sequence" || scene == "Intro_Cutscene_Prologue")
                {
                    var handler = InputHandler.Instance;
                    if (handler != null && handler.inputActions != null)
                    {
                        Hold(handler.inputActions.skipCutscene, (Time.frameCount / 8) % 2 == 0);
                    }
                }
                bool sceneOk = string.IsNullOrEmpty(requiredScene) || scene == requiredScene;
                if (sceneOk && HeroReady())
                {
                    CompassState.TryLoadSync();
                    CompassState.RefreshIfNeeded(true);
                    Log(label + " ready in " + scene);
                    done(true);
                    yield break;
                }
                yield return null;
            }
            done(false);
        }

        private static bool HeroReady()
        {
            var gm = GameManager.instance;
            var hero = HeroController.instance;
            if (gm == null || hero == null || PlayerData.instance == null) return false;
            if (gm.IsInSceneTransition) return false;
            if (string.IsNullOrEmpty(gm.sceneName) || gm.sceneName == "Menu_Title" || gm.sceneName == "Pre_Menu_Intro" || gm.sceneName == "Opening_Sequence") return false;
            if (!hero.gameObject.activeInHierarchy) return false;
            return hero.acceptingInput && !hero.controlReqlinquished;
        }

        private IEnumerator DumpScene(TestStep step)
        {
            if (!HeroReady())
            {
                string sceneName = GameManager.instance != null ? GameManager.instance.sceneName : "";
                yield return WaitForHero("dumpScene", 30f, sceneName);
            }
            if (!HeroReady())
            {
                Log("dumpScene needs the Knight ready.");
                _runFailed = true;
                _records.Add(new JObject { ["label"] = step.Label ?? "dumpScene", ["ok"] = false });
                yield break;
            }
            string path = SceneDump.Write(_plan.ResultsDir, FindFuryShiny());
            bool ok = File.Exists(path);
            Log(ok ? "Scene dump " + path : "Scene dump failed");
            if (!ok) _runFailed = true;
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "dumpScene" : step.Label,
                ["path"] = path,
                ["ok"] = ok
            });
        }

        private IEnumerator WalkRoute(TestStep step)
        {
            yield return WalkRoute(step, true);
        }

        private IEnumerator WalkRoute(TestStep step, bool allowSkip)
        {
            int target = step.TargetStep > 0 ? step.TargetStep : step.Step;
            if (target >= 1) CompassState.ForceSelect(target);
            CompassState.RefreshIfNeeded(true);
            var plan = CompassState.CurrentPlan;
            if (plan == null || !plan.Found || plan.Scenes == null || plan.Scenes.Count == 0)
            {
                Log("walkRoute has no path.");
                _records.Add(new JObject { ["label"] = step.Label ?? "walk", ["ok"] = false, ["stuck"] = true, ["detail"] = "no known path" });
                yield break;
            }

            float limit = step.MaxSeconds > 1f ? step.MaxSeconds : 90f;
            float started = Time.realtimeSinceStartup;
            var rooms = new JArray();
            var machine = new WalkMachine(plan.Scenes, 6);
            string live = GameManager.instance != null ? GameManager.instance.sceneName : "";
            machine.Observe(RouteCatalog.CanonicalScene(live));
            var targetStep = RouteCatalog.Get(target);
            bool sameScene = targetStep != null && RouteCatalog.CanonicalScene(live) == RouteCatalog.CanonicalScene(targetStep.Scene);
            if (sameScene)
            {
                yield return WalkInsideRoom(targetStep, rooms, started + limit);
            }
            else
            {
                yield return WalkUntilDone(machine, rooms, started + limit, allowSkip);
            }
            bool moved = PathMoved(rooms);
            bool ok = AllRoomsOk(rooms) && moved;
            if (!moved) Log("walkRoute path is empty or the Knight did not move.");
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "walkRoute" : step.Label,
                ["targetStep"] = target,
                ["rooms"] = rooms,
                ["intraScene"] = sameScene ? new JArray(IntraScenePath.Plan(RouteCatalog.CanonicalScene(live), target).ToArray()) : new JArray(),
                ["ok"] = ok
            });
        }

        private static bool PathMoved(JArray rooms)
        {
            int points = 0;
            Vector3? first = null;
            Vector3? last = null;
            foreach (var room in rooms)
            {
                var path = room["path"] as JArray;
                if (path == null) continue;
                foreach (var point in path)
                {
                    var pos = new Vector3(point.Value<float>("x"), point.Value<float>("y"), 0f);
                    if (first == null) first = pos;
                    last = pos;
                    points++;
                }
            }
            if (points < 2 || first == null || last == null) return false;
            return (last.Value - first.Value).sqrMagnitude > 0.25f;
        }

        private IEnumerator WalkInsideRoom(RouteStep step, JArray rooms, float deadline)
        {
            var path = new JArray();
            var stuck = new JArray();
            var diverged = new JArray();
            string scene = GameManager.instance != null ? GameManager.instance.sceneName : "";
            var breakables = FindBreakables();
            breakables.Sort(CompareBreakablePos);
            var names = new List<string>();
            foreach (var item in breakables) names.Add(item.name);
            var actions = IntraScenePath.Plan(RouteCatalog.CanonicalScene(scene), step.Step, names);
            Log("Intra-scene path " + string.Join(",", actions.ToArray()));
            RoomNav.Invalidate();
            RoomNav.Rebuild();
            Log("Nav graph nodes " + RoomNav.NodeCount);
            Vector3 start = HeroController.instance != null ? HeroController.instance.transform.position : Vector3.zero;
            Transform startShiny = FindFuryShiny();
            Vector3 startGoal = startShiny != null ? startShiny.position : start + Vector3.right * 8f;
            if (startShiny != null) Log("Fury shiny " + startShiny.position.x.ToString("0.00") + "," + startShiny.position.y.ToString("0.00") + " active=" + startShiny.gameObject.activeInHierarchy);
            else Log("Fury shiny missing from " + (GameManager.instance != null ? GameManager.instance.sceneName : "?"));
            RoomNav.EdgeLog = Log;
            RoomNav.FailedEdgeLog = key => Log("failedEdge " + key);
            Log("Nav path " + RoomNav.DescribePath(start, startGoal));
            float walkStarted = Time.realtimeSinceStartup;
            float lastProgress = Time.realtimeSinceStartup;
            Vector3 lastPos = start;
            float nextShot = Time.realtimeSinceStartup + 10f;
            string action = "";
            float breakStarted = 0f;
            int replans = 0;
            var replanLog = new JArray();
            var passed = new HashSet<int>();
            int lastHealth = PlayerData.instance != null ? PlayerData.instance.health : 5;
            var fightMoves = new HashSet<string>();
            int failedJumps = 0;
            float paceStarted = Time.realtimeSinceStartup;
            float paceMin = start.x;
            float paceMax = start.x;
            int paceReplans = 0;
            string paceNode = "";
            while (Time.realtimeSinceStartup < deadline)
            {
                var hero = HeroController.instance;
                if (hero == null)
                {
                    yield return null;
                    continue;
                }
                Vector3 pos = hero.transform.position;
                path.Add(new JObject { ["x"] = pos.x, ["y"] = pos.y, ["scene"] = scene });
                if (hero.cState != null && (hero.cState.hazardRespawning || hero.cState.hazardDeath))
                {
                    Log("Hazard respawn at " + pos.x.ToString("0.00") + "," + pos.y.ToString("0.00"));
                    RoomNav.Repath();
                    lastProgress = Time.realtimeSinceStartup;
                    lastPos = pos;
                    yield return null;
                    continue;
                }
                if (Time.realtimeSinceStartup >= nextShot)
                {
                    Capture(Path.Combine(_plan.ResultsDir, "walk-" + scene + "-" + ((int)Time.realtimeSinceStartup) + ".png"));
                    nextShot = Time.realtimeSinceStartup + 5f;
                }
                Transform shiny = FindFuryShiny();
                Transform chest = FindChest(shiny);
                bool shinyReady = shiny != null && shiny.gameObject.activeInHierarchy;
                Vector3 goal = shinyReady ? shiny.position : (chest != null ? chest.position : (shiny != null ? shiny.position : pos + Vector3.right * 8f));
                if (!shinyReady && chest != null && Vector3.Distance(pos, chest.position) <= 1.6f)
                {
                    if (action != "break-chest")
                    {
                        action = "break-chest";
                        Log("Action break-chest");
                    }
                    Face(hero, chest.position.x - pos.x);
                    PulseAttack(null, AttackDirection.normal);
                    lastProgress = Time.realtimeSinceStartup;
                    yield return null;
                    continue;
                }
                if (shinyReady && Vector3.Distance(pos, shiny.position) <= 1.2f)
                {
                    Interact();
                    var reached = RoomResult(scene, path.Count > 1, false, path, stuck, diverged, "reached shiny");
                    RoomNav.WriteGraph(reached, pos);
                    rooms.Add(reached);
                    yield break;
                }
                HealthManager enemy = FindEnemyOnPath(pos, goal, 3f);
                if (enemy != null)
                {
                    if (action != "fight")
                    {
                        action = "fight";
                        Log("Action fight " + enemy.name);
                    }
                    if (PlayerData.instance != null && PlayerData.instance.health < lastHealth)
                    {
                        lastHealth = PlayerData.instance.health;
                        Steer(hero, pos + (enemy.transform.position.x >= pos.x ? Vector3.left : Vector3.right) * 1.4f);
                    }
                    else
                    {
                        if (PlayerData.instance != null) lastHealth = PlayerData.instance.health;
                        FightFrame(enemy, fightMoves);
                        if (Mathf.Abs(enemy.transform.position.x - pos.x) < 1.1f && hero.cState.onGround && (Time.frameCount / 20) % 5 == 0)
                        {
                            var hop = InputHandler.Instance;
                            if (hop != null && hop.inputActions != null) Hold(hop.inputActions.jump, true);
                        }
                    }
                    lastProgress = Time.realtimeSinceStartup;
                    yield return null;
                    continue;
                }
                float waypointX = goal.x;
                if (Mathf.Abs(goal.x - pos.x) > 6f) waypointX = pos.x + (goal.x >= pos.x ? 6f : -6f);
                Breakable wall = NextBreakable(pos, waypointX, passed);
                bool breaking = wall != null && StillBlocking(wall) && BlocksWaypoint(pos, waypointX, wall);
                if (wall != null && !StillBlocking(wall)) RoomNav.Invalidate();
                if (wall != null && !breaking) passed.Add(wall.GetInstanceID());
                bool inReach = breaking && InNailReach(pos, wall);
                string nextAction = breaking ? (inReach ? "break-wall" : "walk") : "walk";
                if (nextAction != action)
                {
                    action = nextAction;
                    Log("Action " + action + (wall != null ? " " + wall.name : ""));
                    Capture(Path.Combine(_plan.ResultsDir, "walk-" + scene + "-" + action + ".png"));
                    breakStarted = Time.realtimeSinceStartup;
                    lastProgress = Time.realtimeSinceStartup;
                }
                if (breaking)
                {
                    float dx = FacingDelta(pos, wall);
                    if (!inReach)
                    {
                        Steer(hero, new Vector3(pos.x + dx, wall.transform.position.y, 0f));
                        lastProgress = Time.realtimeSinceStartup;
                        yield return null;
                        continue;
                    }
                    if (Time.realtimeSinceStartup - breakStarted > 8f)
                    {
                        replans++;
                        Breakable again = NextBreakable(pos, waypointX, passed);
                        bool stillBlocks = again != null && StillBlocking(again) && BlocksWaypoint(pos, waypointX, again);
                        string retry = stillBlocks ? "break-wall " + again.name : "walk-past";
                        if (!stillBlocks && wall != null) passed.Add(wall.GetInstanceID());
                        replanLog.Add(retry);
                        Log("Replan " + replans + " action " + retry + " from x=" + pos.x.ToString("0.00"));
                        breakStarted = Time.realtimeSinceStartup;
                        action = "";
                        RoomNav.Invalidate();
                        if (replans > 6)
                        {
                            WriteFailureDump(scene, pos, stuck, "breakable did not break");
                            var failed = RoomResult(scene, false, true, path, stuck, diverged, "breakable did not break");
                            failed["replans"] = replanLog;
                            RoomNav.WriteGraph(failed, pos);
                            rooms.Add(failed);
                            yield break;
                        }
                        if (stillBlocks) Steer(hero, wall.transform.position);
                        else SteerKingsPass(hero, shiny);
                        yield return null;
                        continue;
                    }
                    Face(hero, dx);
                    Steer(hero, new Vector3(pos.x + dx, pos.y, 0f));
                    PulseAttack(null, AttackDirection.normal);
                    lastProgress = Time.realtimeSinceStartup;
                    yield return null;
                    continue;
                }
                if (pos.x < paceMin) paceMin = pos.x;
                if (pos.x > paceMax) paceMax = pos.x;
                bool atGoal = (shiny != null && shiny.gameObject.activeInHierarchy && Vector3.Distance(pos, shiny.position) <= 1.2f)
                    || (chest != null && Vector3.Distance(pos, chest.position) <= 1.6f);
                bool pacing = NavGraph.PaceNeedsReplan(Time.realtimeSinceStartup - paceStarted, paceMin, paceMax, atGoal);
                if (pacing)
                {
                    string node = RoomNav.CurrentNodeKey(hero);
                    if (node == paceNode) paceReplans++;
                    else
                    {
                        paceNode = node;
                        paceReplans = 1;
                    }
                    replans++;
                    Log("Pacing between " + paceMin.ToString("0.00") + " and " + paceMax.ToString("0.00") + " replan " + paceReplans + " at " + node);
                    replanLog.Add("pace");
                    if (paceReplans >= 2) RoomNav.FailCurrentEdgeNow();
                    else RoomNav.Repath();
                    paceStarted = Time.realtimeSinceStartup;
                    paceMin = pos.x;
                    paceMax = pos.x;
                    lastProgress = Time.realtimeSinceStartup;
                    lastPos = pos;
                    RoomNav.Follow(hero, goal);
                    yield return null;
                    continue;
                }
                if (paceMax - paceMin >= 2f)
                {
                    paceStarted = Time.realtimeSinceStartup;
                    paceMin = pos.x;
                    paceMax = pos.x;
                    paceReplans = 0;
                    paceNode = "";
                }
                bool xProgress = Mathf.Abs(pos.x - lastPos.x) > 0.25f;
                bool landedHigher = hero.cState.onGround && pos.y > lastPos.y + 1.2f;
                if (xProgress || landedHigher)
                {
                    lastProgress = Time.realtimeSinceStartup;
                    lastPos = pos;
                    failedJumps = 0;
                }
                else if (Time.realtimeSinceStartup - lastProgress > 4f)
                {
                    bool towardRight = goal.x >= pos.x;
                    bool introPause = Time.realtimeSinceStartup - walkStarted < 10f || !hero.acceptingInput || hero.controlReqlinquished;
                    bool terrain = RoomNav.HasTerrainEvidence(pos, towardRight);
                    bool bouncing = Mathf.Abs(pos.x - lastPos.x) < 0.35f || pacing;
                    if ((introPause || !terrain) && !bouncing)
                    {
                        Log("Stopped without terrain evidence at " + pos.x.ToString("0.00") + "," + pos.y.ToString("0.00") + ". Walking on.");
                        lastProgress = Time.realtimeSinceStartup;
                        SteerKingsPass(hero, shiny);
                        yield return null;
                        continue;
                    }
                    if (bouncing)
                    {
                        failedJumps++;
                        replans++;
                        bool ceiling = RoomNav.CeilingAbove(pos);
                        string jumpRetry = ceiling ? "nav-repath" : (failedJumps >= 3 ? "running-jump" : "full-jump");
                        replanLog.Add(jumpRetry);
                        Log("Replan " + replans + " action " + jumpRetry + " from x=" + pos.x.ToString("0.00"));
                        Log("Nav path " + RoomNav.DescribePath(pos, goal));
                        Log("Probe " + RoomNav.ProbeRight(hero));
                        if (ceiling) RoomNav.FailCurrentEdge();
                        else yield return FullJumpAttempt(hero, goal.x >= pos.x, failedJumps >= 3);
                        if (ceiling) RoomNav.Follow(hero, goal);
                        lastProgress = Time.realtimeSinceStartup;
                        lastPos = hero.transform.position;
                        action = "";
                        if (replans > 8)
                        {
                            WriteFailureDump(scene, hero.transform.position, stuck, "stuck in room");
                            var failedJump = RoomResult(scene, false, true, path, stuck, diverged, "stuck in room");
                            failedJump["replans"] = replanLog;
                            RoomNav.WriteGraph(failedJump, hero.transform.position);
                            rooms.Add(failedJump);
                            yield break;
                        }
                        continue;
                    }
                    var dump = DumpNearby(pos, 4f);
                    var kind = RoomNav.Classify(pos, towardRight);
                    stuck.Add(new JObject
                    {
                        ["scene"] = scene,
                        ["x"] = pos.x,
                        ["y"] = pos.y,
                        ["terrain"] = kind.ToString(),
                        ["nearby"] = dump
                    });
                    Log("Stuck dump " + dump.Count + " objects near " + pos.x.ToString("0.00") + "," + pos.y.ToString("0.00") + " terrain " + kind);
                    Capture(Path.Combine(_plan.ResultsDir, "walk-" + scene + "-stuck.png"));
                    replans++;
                    Transform breakable = FindBreakableAhead(pos, 2.5f);
                    if (breakable != null)
                    {
                        Log("Replan " + replans + " action break-swing from x=" + pos.x.ToString("0.00"));
                        yield return BreakAhead(hero, "break-swing");
                    }
                    else
                    {
                        string retry = TerrainRetry(kind, replans);
                        Log("Replan " + replans + " action " + retry + " from x=" + pos.x.ToString("0.00"));
                        yield return RecoverTerrain(hero, goal, kind);
                    }
                    lastProgress = Time.realtimeSinceStartup;
                    lastPos = hero.transform.position;
                    action = "";
                    RoomNav.Invalidate();
                    RoomNav.Rebuild();
                    replanLog.Add(kind.ToString());
                    if (replans > 6 && (hero.transform.position - pos).sqrMagnitude < 0.25f)
                    {
                        WriteFailureDump(scene, pos, stuck, "stuck in room");
                        var failed = RoomResult(scene, false, true, path, stuck, diverged, "stuck in room");
                        failed["replans"] = replanLog;
                        rooms.Add(failed);
                        yield break;
                    }
                    continue;
                }
                if (RoomNav.FloorAheadLower(pos, goal.x >= pos.x) && !RoomNav.HazardAhead(pos, goal.x >= pos.x))
                {
                    Steer(hero, new Vector3(pos.x + (goal.x >= pos.x ? 1.6f : -1.6f), pos.y - 2f, 0f));
                }
                else
                {
                    RoomNav.Follow(hero, goal);
                }
                yield return null;
            }
            var timeoutHero = HeroController.instance;
            Vector3 timeoutPos = timeoutHero != null ? timeoutHero.transform.position : lastPos;
            WriteFailureDump(scene, timeoutPos, stuck, "in-room walk timed out");
            var timed = RoomResult(scene, false, true, path, stuck, diverged, "in-room walk timed out");
            timed["replans"] = replanLog;
            RoomNav.WriteGraph(timed, timeoutPos);
            var endHero = HeroController.instance;
            if (endHero != null)
            {
                path.Add(new JObject { ["x"] = endHero.transform.position.x, ["y"] = endHero.transform.position.y, ["scene"] = scene });
            }
            rooms.Add(timed);
        }

        private static int CompareBreakablePos(Breakable a, Breakable b)
        {
            float ax = a != null ? a.transform.position.x : 0f;
            float bx = b != null ? b.transform.position.x : 0f;
            return ax.CompareTo(bx);
        }

        private static HealthManager FindEnemyOnPath(Vector3 from, Vector3 goal, float range)
        {
            HealthManager best = null;
            float bestDist = range;
            var all = UnityEngine.Object.FindObjectsOfType<HealthManager>();
            if (all == null) return null;
            foreach (var health in all)
            {
                if (health == null || !health.isActiveAndEnabled || health.hp <= 0) continue;
                if (health.GetComponent<HeroController>() != null) continue;
                float dx = health.transform.position.x - from.x;
                bool ahead = goal.x >= from.x ? dx >= -0.6f : dx <= 0.6f;
                if (!ahead) continue;
                float dist = Vector3.Distance(from, health.transform.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = health;
                }
            }
            return best;
        }

        private static bool BlocksWaypoint(Vector3 pos, float waypointX, Breakable wall)
        {
            float minX, maxX, minY, maxY;
            if (!TryColliderBox(wall.gameObject, pos.y, out minX, out maxX, out minY, out maxY)) return false;
            return NavGraph.BlocksPath(pos.x, pos.y, waypointX, minX, maxX, minY, maxY);
        }

        private void WriteFailureDump(string scene, Vector3 pos, JArray stuck, string detail)
        {
            var dump = DumpNearby(pos, 4f);
            bool towardRight = true;
            var kind = RoomNav.Classify(pos, towardRight);
            stuck.Add(new JObject
            {
                ["scene"] = scene,
                ["x"] = pos.x,
                ["y"] = pos.y,
                ["terrain"] = kind.ToString(),
                ["detail"] = detail,
                ["nearby"] = dump
            });
            Log("Failure dump " + dump.Count + " objects near " + pos.x.ToString("0.00") + "," + pos.y.ToString("0.00") + " terrain " + kind);
            if (_plan != null) Capture(Path.Combine(_plan.ResultsDir, "walk-" + scene + "-fail.png"));
        }

        private static List<Breakable> FindBreakables()
        {
            var found = new List<Breakable>();
            var all = UnityEngine.Object.FindObjectsOfType<Breakable>();
            if (all != null)
            {
                foreach (var item in all)
                {
                    if (item != null && IsPathBlocker(item.gameObject) && StillBlocking(item)) found.Add(item);
                }
            }
            var fsms = UnityEngine.Object.FindObjectsOfType<PlayMakerFSM>();
            if (fsms != null)
            {
                foreach (var fsm in fsms)
                {
                    if (fsm == null || !fsm.gameObject.activeInHierarchy) continue;
                    string name = fsm.gameObject.name ?? "";
                    if (!IntraScenePath.IsPathBlockerName(name) || !IsPathBlocker(fsm.gameObject)) continue;
                    var breakable = fsm.GetComponent<Breakable>();
                    if (breakable != null && StillBlocking(breakable) && !found.Contains(breakable)) found.Add(breakable);
                }
            }
            return found;
        }

        private static Breakable NextBreakable(Vector3 from, Vector3 goal)
        {
            return NextBreakable(from, goal.x, null);
        }

        private static Breakable NextBreakable(Vector3 from, float waypointX, HashSet<int> passed)
        {
            Breakable best = null;
            float bestDist = float.MaxValue;
            foreach (var item in FindBreakables())
            {
                if (item == null) continue;
                if (passed != null && passed.Contains(item.GetInstanceID())) continue;
                if (!BlocksWaypoint(from, waypointX, item)) continue;
                float dist = Mathf.Abs(ColliderMinX(item) - from.x);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = item;
                }
            }
            return best;
        }

        private static bool InNailReach(Vector3 pos, Breakable wall)
        {
            float minX = ColliderMinX(wall);
            float maxX = ColliderMaxX(wall);
            bool facingRight = wall.transform.position.x >= pos.x;
            return NavGraph.InNailReach(pos.x, minX, maxX, facingRight, 1.2f);
        }

        private static float FacingDelta(Vector3 pos, Breakable wall)
        {
            bool facingRight = wall.transform.position.x >= pos.x;
            float edge = facingRight ? ColliderMinX(wall) : ColliderMaxX(wall);
            return edge - pos.x;
        }

        private static float ColliderMinX(Breakable wall)
        {
            float minX, maxX;
            if (TryColliderSpan(wall.gameObject, out minX, out maxX)) return minX;
            return wall.transform.position.x - 0.4f;
        }

        private static float ColliderMaxX(Breakable wall)
        {
            float minX, maxX;
            if (TryColliderSpan(wall.gameObject, out minX, out maxX)) return maxX;
            return wall.transform.position.x + 0.4f;
        }

        private static bool TryColliderSpan(GameObject go, out float minX, out float maxX)
        {
            float minY, maxY;
            return TryColliderBox(go, float.NaN, out minX, out maxX, out minY, out maxY);
        }

        private static bool TryColliderBox(GameObject go, float heroY, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = float.PositiveInfinity;
            maxX = float.NegativeInfinity;
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            bool any = false;
            if (go == null) return false;
            foreach (var child in go.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || !child.gameObject.activeInHierarchy) continue;
                foreach (var component in child.GetComponents<Component>())
                {
                    if (component == null) continue;
                    if (component.GetType().Name.IndexOf("Collider2D", System.StringComparison.Ordinal) < 0) continue;
                    var trigger = component.GetType().GetProperty("isTrigger");
                    var enabled = component.GetType().GetProperty("enabled");
                    if (trigger != null && (bool)trigger.GetValue(component, null)) continue;
                    if (enabled != null && !(bool)enabled.GetValue(component, null)) continue;
                    var boundsProp = component.GetType().GetProperty("bounds");
                    if (boundsProp == null) continue;
                    var bounds = (Bounds)boundsProp.GetValue(component, null);
                    if (!float.IsNaN(heroY) && (bounds.max.y < heroY - 0.2f || bounds.min.y > heroY + 1.7f)) continue;
                    if (bounds.min.x < minX) minX = bounds.min.x;
                    if (bounds.max.x > maxX) maxX = bounds.max.x;
                    if (bounds.min.y < minY) minY = bounds.min.y;
                    if (bounds.max.y > maxY) maxY = bounds.max.y;
                    any = true;
                }
            }
            return any;
        }

        private static bool StillBlocking(Breakable wall)
        {
            if (wall == null || !wall.gameObject.activeInHierarchy) return false;
            var field = typeof(Breakable).GetField("isBroken", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field != null && (bool)field.GetValue(wall)) return false;
            return HasSolidCollider(wall.gameObject) || HasSolidColliderInChildren(wall.gameObject);
        }

        private static bool IsPathBlocker(GameObject go)
        {
            if (go == null || !IntraScenePath.IsPathBlockerName(go.name)) return false;
            return HasSolidCollider(go) || HasSolidColliderInChildren(go);
        }

        private static bool HasSolidColliderInChildren(GameObject go)
        {
            foreach (var child in go.GetComponentsInChildren<Transform>(true))
            {
                if (child != null && HasSolidCollider(child.gameObject)) return true;
            }
            return false;
        }

        private static bool HasSolidCollider(GameObject go)
        {
            if (go == null) return false;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) continue;
                var type = component.GetType();
                if (type.Name.IndexOf("Collider2D", System.StringComparison.Ordinal) < 0) continue;
                var trigger = type.GetProperty("isTrigger");
                var enabled = type.GetProperty("enabled");
                bool isTrigger = trigger != null && (bool)trigger.GetValue(component, null);
                bool on = enabled == null || (bool)enabled.GetValue(component, null);
                if (on && !isTrigger) return true;
            }
            return false;
        }

        private static string TerrainRetry(TerrainKind kind, int replan)
        {
            if (kind == TerrainKind.Ceiling) return replan % 2 == 0 ? "ceiling-drop" : "ceiling-back-jump";
            if (kind == TerrainKind.Ledge) return "ledge-drop";
            if (kind == TerrainKind.Wall) return "wall-reroute";
            return "jump-arc";
        }

        private IEnumerator RecoverTerrain(HeroController hero, Vector3 goal, TerrainKind kind)
        {
            if (hero == null) yield break;
            bool towardRight = goal.x >= hero.transform.position.x;
            var handler = InputHandler.Instance;
            if (kind == TerrainKind.Ceiling)
            {
                float startX = hero.transform.position.x;
                float until = Time.realtimeSinceStartup + 1.1f;
                while (Time.realtimeSinceStartup < until && hero != null)
                {
                    if (handler != null && handler.inputActions != null)
                    {
                        Hold(handler.inputActions.attack, false);
                        Hold(handler.inputActions.jump, false);
                        Hold(handler.inputActions.right, !towardRight);
                        Hold(handler.inputActions.left, towardRight);
                    }
                    if (Mathf.Abs(hero.transform.position.x - startX) >= 2.2f && !RoomNav.CeilingAbove(hero.transform.position)) break;
                    yield return null;
                }
                bool drop = RoomNav.FloorAheadLower(hero.transform.position, towardRight);
                float jumpUntil = Time.realtimeSinceStartup + (drop ? 0.7f : 0.85f);
                while (Time.realtimeSinceStartup < jumpUntil && hero != null)
                {
                    if (handler != null && handler.inputActions != null)
                    {
                        Hold(handler.inputActions.attack, false);
                        Hold(handler.inputActions.right, towardRight);
                        Hold(handler.inputActions.left, !towardRight);
                        Hold(handler.inputActions.jump, !drop && !RoomNav.CeilingAbove(hero.transform.position));
                        Hold(handler.inputActions.down, drop);
                    }
                    yield return null;
                }
                yield break;
            }
            if (kind == TerrainKind.Ledge)
            {
                float until = Time.realtimeSinceStartup + 0.9f;
                bool jump = RoomNav.JumpArcClear(hero.transform.position, goal);
                while (Time.realtimeSinceStartup < until && hero != null)
                {
                    if (handler != null && handler.inputActions != null)
                    {
                        Hold(handler.inputActions.attack, false);
                        Hold(handler.inputActions.right, towardRight);
                        Hold(handler.inputActions.left, !towardRight);
                        Hold(handler.inputActions.jump, jump && !RoomNav.CeilingAbove(hero.transform.position));
                    }
                    yield return null;
                }
                yield break;
            }
            RoomNav.Invalidate();
            RoomNav.Rebuild();
            float rerouteUntil = Time.realtimeSinceStartup + 1.4f;
            while (Time.realtimeSinceStartup < rerouteUntil && hero != null)
            {
                RoomNav.Follow(hero, goal);
                yield return null;
            }
        }

        private IEnumerator BreakAhead(HeroController hero, string retry)
        {
            Transform target = FindBreakableAhead(hero.transform.position, 2.5f);
            float dx = target != null ? target.position.x - hero.transform.position.x : 1f;
            for (int swing = 0; swing < 12; swing++)
            {
                if (hero == null) yield break;
                Face(hero, dx);
                var handler = InputHandler.Instance;
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, dx >= 0f);
                    Hold(handler.inputActions.left, dx < 0f);
                    Hold(handler.inputActions.jump, retry == "jump-attack");
                    Hold(handler.inputActions.up, retry == "up-attack");
                    Hold(handler.inputActions.down, retry == "down-attack");
                }
                AttackDirection dir = AttackDirection.normal;
                if (retry == "up-attack") dir = AttackDirection.upward;
                if (retry == "down-attack") dir = AttackDirection.downward;
                PulseAttack(null, dir);
                yield return new WaitForSecondsRealtime(0.18f);
                if (target != null && !target.gameObject.activeInHierarchy) yield break;
            }
        }

        private static Transform FindBreakableAhead(Vector3 from, float range)
        {
            Transform best = null;
            float bestDist = range;
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return null;
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                float dx = item.position.x - from.x;
                if (dx < -0.2f || dx > range) continue;
                if (Mathf.Abs(item.position.y - from.y) > 2.5f) continue;
                if (!LooksBreakable(item.gameObject)) continue;
                if (dx < bestDist)
                {
                    bestDist = dx;
                    best = item;
                }
            }
            return best;
        }

        private static bool LooksBreakable(GameObject go)
        {
            if (go.GetComponent<Breakable>() != null) return true;
            string name = go.name ?? "";
            if (name.IndexOf("Breakable", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("break_wall", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("Tute Door", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var fsm = go.GetComponent<PlayMakerFSM>();
            if (fsm != null && (fsm.FsmName ?? "").IndexOf("Breakable", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static JArray DumpNearby(Vector3 from, float range)
        {
            var dump = new JArray();
            var all = UnityEngine.Object.FindObjectsOfType<Transform>();
            if (all == null) return dump;
            Transform heroRoot = HeroController.instance != null ? HeroController.instance.transform : null;
            foreach (var item in all)
            {
                if (item == null) continue;
                if (heroRoot != null && (item == heroRoot || item.IsChildOf(heroRoot))) continue;
                if (Vector3.Distance(from, item.position) > range && !ColliderNear(item.gameObject, from, range)) continue;
                var components = new JArray();
                foreach (var component in item.GetComponents<Component>())
                {
                    if (component != null) components.Add(component.GetType().Name);
                }
                var colliders = new JArray();
                foreach (var component in item.GetComponents<Component>())
                {
                    if (component == null || component.GetType().Name.IndexOf("Collider2D", System.StringComparison.Ordinal) < 0) continue;
                    var trigger = component.GetType().GetProperty("isTrigger");
                    colliders.Add(new JObject
                    {
                        ["type"] = component.GetType().Name,
                        ["isTrigger"] = trigger != null && (bool)trigger.GetValue(component, null)
                    });
                }
                var fsms = new JArray();
                foreach (var fsm in item.GetComponents<PlayMakerFSM>())
                {
                    if (fsm == null) continue;
                    fsms.Add(new JObject { ["name"] = fsm.FsmName, ["state"] = fsm.ActiveStateName });
                }
                dump.Add(new JObject
                {
                    ["name"] = item.name,
                    ["path"] = PathOf(item),
                    ["layer"] = item.gameObject.layer,
                    ["x"] = item.position.x,
                    ["y"] = item.position.y,
                    ["components"] = components,
                    ["colliders"] = colliders,
                    ["fsms"] = fsms
                });
            }
            return dump;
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

        private static void SteerKingsPass(HeroController hero, Transform shiny)
        {
            Vector3 goal = shiny != null ? shiny.position : hero.transform.position + Vector3.right * 4f;
            Transform spike = FindNamed(new[] { "Spike" });
            if (spike != null && spike.position.x > hero.transform.position.x - 0.4f && spike.position.x < hero.transform.position.x + 3f)
            {
                var handler = InputHandler.Instance;
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.jump, true);
                    Hold(handler.inputActions.right, goal.x >= hero.transform.position.x);
                    Hold(handler.inputActions.down, !hero.cState.onGround);
                    Hold(handler.inputActions.attack, !hero.cState.onGround && (Time.frameCount / 4) % 2 == 0);
                }
                return;
            }
            if (goal.y > hero.transform.position.y + 1.2f) goal = VerticalWaypoint(hero.transform.position, goal);
            Steer(hero, goal);
        }

        private static bool AllRoomsOk(JArray rooms)
        {
            foreach (var room in rooms)
            {
                if (room.Value<bool?>("ok") != true) return false;
            }
            return rooms.Count > 0;
        }

        private IEnumerator WalkUntilDone(WalkMachine machine, JArray rooms, float deadline, bool allowSkip)
        {
            var path = new JArray();
            var stuck = new JArray();
            var diverged = new JArray();
            string tracked = machine.CurrentRoom;
            string enteredShot = "";
            float lastProgress = Time.realtimeSinceStartup;
            Vector3 lastPos = Vector3.zero;
            int recovery = 0;
            float recoveryUntil = 0f;
            RoomNav.Invalidate();
            RoomNav.Rebuild();

            while (Time.realtimeSinceStartup < deadline)
            {
                if (PlayerData.instance != null) PlayerData.instance.isInvincible = true;
                string current = GameManager.instance != null ? GameManager.instance.sceneName : "";
                string canonical = RouteCatalog.CanonicalScene(current);
                machine.Observe(canonical);

                if (canonical != tracked)
                {
                    rooms.Add(RoomResult(tracked, true, false, path, stuck, diverged));
                    path = new JArray();
                    stuck = new JArray();
                    diverged = new JArray();
                    tracked = canonical;
                    recovery = 0;
                    lastProgress = Time.realtimeSinceStartup;
                    RoomNav.Invalidate();
                    RoomNav.Rebuild();
                }

                if (!string.IsNullOrEmpty(current) && enteredShot != current)
                {
                    enteredShot = current;
                    Capture(Path.Combine(_plan.ResultsDir, "walk-" + current + "-enter.png"));
                }
                if (Time.frameCount % 600 == 0)
                {
                    Capture(Path.Combine(_plan.ResultsDir, "walk-" + current + "-periodic.png"));
                }

                if (machine.Finished && canonical == machine.CurrentRoom)
                {
                    rooms.Add(RoomResult(tracked, true, false, path, stuck, diverged));
                    yield break;
                }

                var hero = HeroController.instance;
                if (hero == null)
                {
                    yield return null;
                    continue;
                }

                Vector3 pos = hero.transform.position;
                path.Add(new JObject { ["x"] = pos.x, ["y"] = pos.y, ["scene"] = current });
                if ((pos - lastPos).sqrMagnitude > 0.04f)
                {
                    lastProgress = Time.realtimeSinceStartup;
                    lastPos = pos;
                    recovery = 0;
                }
                else if (Time.realtimeSinceStartup - lastProgress > 9f)
                {
                    var dump = DumpNearby(pos, 4f);
                    var kind = RoomNav.Classify(pos, true);
                    stuck.Add(new JObject
                    {
                        ["scene"] = current,
                        ["x"] = pos.x,
                        ["y"] = pos.y,
                        ["segment"] = machine.NextRoom,
                        ["recovery"] = machine.Recoveries + 1,
                        ["terrain"] = kind.ToString(),
                        ["nearby"] = dump
                    });
                    Log("Stuck in " + current + " at " + pos.x.ToString("0.0") + "," + pos.y.ToString("0.0") + " toward " + machine.NextRoom);
                    Capture(Path.Combine(_plan.ResultsDir, "walk-" + current + "-stuck.png"));
                    bool keepTrying = machine.NoteStuck();
                    lastProgress = Time.realtimeSinceStartup;
                    if (!keepTrying)
                    {
                        if (!allowSkip)
                        {
                            rooms.Add(RoomResult(tracked, false, true, path, stuck, diverged, "stuck"));
                            yield break;
                        }
                        rooms.Add(RoomResult(tracked, false, true, path, stuck, diverged, "skipped after stuck"));
                        if (machine.Finished || string.IsNullOrEmpty(machine.NextRoom)) yield break;
                        string skipTo = machine.NextRoom;
                        machine.SkipToNext();
                        yield return Teleport(skipTo, "");
                        tracked = RouteCatalog.CanonicalScene(GameManager.instance != null ? GameManager.instance.sceneName : skipTo);
                        path = new JArray();
                        stuck = new JArray();
                        diverged = new JArray();
                        continue;
                    }
                    recovery = machine.Recoveries;
                    recoveryUntil = Time.realtimeSinceStartup + 1.2f;
                }

                Vector3 goal;
                if (!TryDoorWorld(machine.NextRoom, out goal) && !TryDropToward(machine.NextRoom, out goal))
                {
                    goal = pos + Vector3.right;
                }
                goal = VerticalWaypoint(pos, goal);
                Breakable blocker = NextBreakable(pos, goal);
                if (blocker != null && StillBlocking(blocker) && Mathf.Abs(blocker.transform.position.x - pos.x) < 2.2f)
                {
                    Face(hero, blocker.transform.position.x - pos.x);
                    PulseAttack(null, AttackDirection.normal);
                }
                else if (Time.realtimeSinceStartup < recoveryUntil)
                {
                    var kind = RoomNav.Classify(pos, goal.x >= pos.x);
                    if (kind == TerrainKind.Ceiling || kind == TerrainKind.Wall || kind == TerrainKind.Ledge)
                    {
                        RoomNav.Follow(hero, goal);
                    }
                    else SteerRecovery(hero, goal, recovery);
                }
                else RoomNav.Follow(hero, goal);

                if (MapOverlay.RoutePoints().Count > 1)
                {
                    float gap = DistanceToPolyline(pos);
                    if (gap > 8f)
                    {
                        diverged.Add(new JObject { ["scene"] = current, ["x"] = pos.x, ["y"] = pos.y, ["gap"] = gap });
                    }
                }
                yield return null;
            }
            rooms.Add(RoomResult(tracked, false, true, path, stuck, diverged));
        }

        private static JObject RoomResult(string scene, bool ok, bool stuck, JArray path, JArray stuckPoints, JArray diverged, string detail = "")
        {
            return new JObject
            {
                ["scene"] = scene,
                ["ok"] = ok,
                ["stuck"] = stuck,
                ["detail"] = detail,
                ["path"] = path,
                ["stuckPoints"] = stuckPoints,
                ["diverged"] = diverged
            };
        }

        private static bool TryDoorWorld(string nextScene, out Vector3 goal)
        {
            goal = Vector3.zero;
            if (string.IsNullOrEmpty(nextScene)) return false;
            var points = UnityEngine.Object.FindObjectsOfType<TransitionPoint>();
            if (points == null) return false;
            foreach (var point in points)
            {
                if (point == null) continue;
                if (point.targetScene == nextScene || RouteCatalog.CanonicalScene(point.targetScene) == RouteCatalog.CanonicalScene(nextScene))
                {
                    goal = point.transform.position;
                    return true;
                }
            }
            return false;
        }

        private static bool TryDropToward(string nextScene, out Vector3 goal)
        {
            goal = Vector3.zero;
            // King's Pass and the Dirtmouth well leave by a one-way drop, not a side door.
            string live = GameManager.instance != null ? GameManager.instance.sceneName : "";
            if (live == "Tutorial_01" && nextScene == "Town")
            {
                var points = UnityEngine.Object.FindObjectsOfType<TransitionPoint>();
                if (points != null)
                {
                    foreach (var point in points)
                    {
                        if (point != null && point.targetScene == "Town")
                        {
                            goal = point.transform.position;
                            return true;
                        }
                    }
                }
            }
            if (live == "Town" && (nextScene ?? "").StartsWith("Crossroads"))
            {
                var points = UnityEngine.Object.FindObjectsOfType<TransitionPoint>();
                TransitionPoint lowest = null;
                if (points != null)
                {
                    foreach (var point in points)
                    {
                        if (point == null) continue;
                        if (point.targetScene == nextScene || (point.targetScene ?? "").StartsWith("Crossroads"))
                        {
                            if (lowest == null || point.transform.position.y < lowest.transform.position.y) lowest = point;
                        }
                    }
                }
                if (lowest != null)
                {
                    goal = lowest.transform.position;
                    return true;
                }
            }
            return false;
        }

        private static Vector3 VerticalWaypoint(Vector3 pos, Vector3 door)
        {
            // A door above or below is not reached by running sideways into the floor.
            if (door.y > pos.y + 1.5f)
            {
                float wallX;
                if (TryWall(pos, true, out wallX) || TryWall(pos, false, out wallX))
                {
                    return new Vector3(wallX, door.y, 0f);
                }
            }
            if (door.y < pos.y - 2f)
            {
                if (Mathf.Abs(door.x - pos.x) < 0.8f) return door;
                return new Vector3(door.x, pos.y, 0f);
            }
            return door;
        }

        private static bool TryWall(Vector3 pos, bool right, out float wallX)
        {
            wallX = pos.x;
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return false;
                var method = physics.GetMethod("Raycast", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return false;
                Vector2 dir = right ? Vector2.right : Vector2.left;
                object hit = method.Invoke(null, new object[] { (Vector2)pos, dir, 3f });
                if (hit == null) return false;
                var collider = hit.GetType().GetProperty("collider");
                if (collider == null || collider.GetValue(hit, null) == null) return false;
                var hitCollider = collider.GetValue(hit, null);
                var hitGo = hitCollider.GetType().GetProperty("gameObject").GetValue(hitCollider, null) as GameObject;
                if (hitGo != null && !RoomNav.IsTerrainObject(hitGo)) return false;
                var point = (Vector2)hit.GetType().GetProperty("point").GetValue(hit, null);
                wallX = point.x;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void SteerRecovery(HeroController hero, Vector3 goal, int recovery)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            var actions = handler.inputActions;
            int phase = ((recovery - 1) % 6) + 1;
            bool towardRight = goal.x >= hero.transform.position.x;
            Hold(actions.left, false);
            Hold(actions.right, false);
            Hold(actions.jump, false);
            Hold(actions.dash, false);
            Hold(actions.down, false);
            Hold(actions.attack, false);
            if (phase == 1)
            {
                Hold(actions.left, towardRight);
                Hold(actions.right, !towardRight);
            }
            else if (phase == 2)
            {
                Hold(actions.right, towardRight);
                Hold(actions.left, !towardRight);
                Hold(actions.jump, true);
            }
            else if (phase == 3 && PlayerData.instance != null && PlayerData.instance.hasWalljump)
            {
                Hold(actions.right, towardRight);
                Hold(actions.left, !towardRight);
                Hold(actions.jump, (Time.frameCount / 8) % 2 == 0);
            }
            else if (phase == 4 && PlayerData.instance != null && PlayerData.instance.hasDash)
            {
                Hold(actions.right, towardRight);
                Hold(actions.left, !towardRight);
                Hold(actions.dash, true);
            }
            else if (phase == 5 && PlayerData.instance != null && PlayerData.instance.hasDoubleJump)
            {
                Hold(actions.jump, (Time.frameCount / 10) % 2 == 0);
            }
            else
            {
                Hold(actions.down, true);
                Hold(actions.attack, (Time.frameCount / 6) % 2 == 0);
            }
        }

        private static void Steer(HeroController hero, Vector3 goal)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            var actions = handler.inputActions;
            bool right = goal.x > hero.transform.position.x + 0.3f;
            bool left = goal.x < hero.transform.position.x - 0.3f;
            bool up = goal.y > hero.transform.position.y + 1.2f;
            bool down = goal.y < hero.transform.position.y - 2f;
            Hold(actions.right, right);
            Hold(actions.left, left);
            Hold(actions.down, down);
            bool jump = up || BlockedAhead(hero.transform.position, right || (!left && goal.x >= hero.transform.position.x));
            if (jump && RoomNav.CeilingAbove(hero.transform.position)) jump = false;
            if (jump && hero.cState.onGround) BeginFullJump(right || goal.x >= hero.transform.position.x);
            if (FullJumpHeld() && !RoomNav.CeilingAbove(hero.transform.position))
            {
                jump = true;
                Hold(actions.right, _jumpRight);
                Hold(actions.left, !_jumpRight);
            }
            Hold(actions.jump, jump);
            if (up && PlayerData.instance != null && PlayerData.instance.hasWalljump)
            {
                Hold(actions.jump, (Time.frameCount / 8) % 2 == 0);
            }
            if (up && PlayerData.instance != null && PlayerData.instance.hasDoubleJump && (Time.frameCount / 12) % 2 == 0)
            {
                Hold(actions.jump, true);
            }
            if (up && PlayerData.instance != null && PlayerData.instance.hasDash && Mathf.Abs(goal.x - hero.transform.position.x) > 2f)
            {
                Hold(actions.dash, true);
            }
            if (PlayerData.instance != null && PlayerData.instance.hasShadowDash && up && hero.transform.position.y + 0.2f < goal.y)
            {
                Hold(actions.dash, true);
            }
            if (PlayerData.instance != null && PlayerData.instance.hasSuperDash && Mathf.Abs(goal.x - hero.transform.position.x) > 12f && Mathf.Abs(goal.y - hero.transform.position.y) < 1.5f)
            {
                Hold(actions.superDash, true);
            }
        }

        private static bool ColliderNear(GameObject go, Vector3 from, float range)
        {
            if (go == null) return false;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) continue;
                if (component.GetType().Name.IndexOf("Collider2D", System.StringComparison.Ordinal) < 0) continue;
                var boundsProp = component.GetType().GetProperty("bounds");
                if (boundsProp == null) continue;
                var bounds = (Bounds)boundsProp.GetValue(component, null);
                Vector3 closest = bounds.ClosestPoint(from);
                if (Vector3.Distance(from, closest) <= range) return true;
            }
            return false;
        }

        private IEnumerator FullJumpAttempt(HeroController hero, bool right, bool runningStart)
        {
            var handler = InputHandler.Instance;
            if (hero == null || handler == null || handler.inputActions == null) yield break;
            if (runningStart)
            {
                float backUntil = Time.realtimeSinceStartup + 0.35f;
                while (Time.realtimeSinceStartup < backUntil && hero != null)
                {
                    Hold(handler.inputActions.jump, false);
                    Hold(handler.inputActions.right, !right);
                    Hold(handler.inputActions.left, right);
                    yield return null;
                }
            }
            BeginFullJump(right);
            float hold = RoomNav.ReadPhysics().FullJumpHold();
            float until = Time.realtimeSinceStartup + hold + 0.25f;
            while (Time.realtimeSinceStartup < until && hero != null)
            {
                Hold(handler.inputActions.right, right);
                Hold(handler.inputActions.left, !right);
                Hold(handler.inputActions.jump, Time.realtimeSinceStartup < _jumpHoldUntil);
                yield return null;
            }
        }

        private static float _jumpHoldUntil;
        private static bool _jumpRight;

        private static void BeginFullJump(bool right)
        {
            var physics = RoomNav.ReadPhysics();
            _jumpHoldUntil = Time.realtimeSinceStartup + physics.FullJumpHold();
            _jumpRight = right;
            var handler = InputHandler.Instance;
            if (handler != null && handler.inputActions != null)
                TestInput.BeginFullJump(handler.inputActions.jump, physics.FullJumpHold());
        }

        private static bool FullJumpHeld()
        {
            return Time.realtimeSinceStartup < _jumpHoldUntil;
        }

        private static bool BlockedAhead(Vector3 pos, bool right)
        {
            float wallX;
            return TryWall(pos, right, out wallX) && Mathf.Abs(wallX - pos.x) < 1.2f;
        }

        private static void Hold(InControl.PlayerAction action, bool pressed)
        {
            TestInput.Hold(action, pressed);
        }

        private static float DistanceToPolyline(Vector3 world)
        {
            var points = MapOverlay.RoutePoints();
            if (points.Count < 2) return 0f;
            Vector3 local;
            if (!MapOverlay.TryWorldOnMap(world, out local)) return 0f;
            float best = float.MaxValue;
            for (int i = 1; i < points.Count; i++)
            {
                float gap = DistanceToSegment(local, points[i - 1], points[i]);
                if (gap < best) best = gap;
            }
            return best == float.MaxValue ? 0f : best;
        }

        private static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len = ab.sqrMagnitude;
            if (len < 0.0001f) return Vector3.Distance(point, a);
            float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / len);
            return Vector3.Distance(point, a + ab * t);
        }

        private void TryOpenMap()
        {
            try
            {
                MapOverlay.EnsureMap();
                MapOverlay.SetMapOpen(true);
                MapOverlay.Refresh(true);
            }
            catch (Exception e)
            {
                Log("Map open failed: " + e.Message);
            }
        }

        private void Record(string label)
        {
            CompassState.RefreshIfNeeded(true);
            MapOverlay.EnsureMap();
            MapOverlay.CaptureRoute();
            var done = new JArray();
            var undone = new JArray();
            foreach (var step in RouteCatalog.Steps)
            {
                if (CompassState.IsDone(step.Step)) done.Add(step.Step);
                else undone.Add(step.Step);
            }
            var plan = CompassState.CurrentPlan;
            var scenes = new JArray();
            if (plan != null && plan.Scenes != null)
            {
                foreach (var scene in plan.Scenes) scenes.Add(scene);
            }
            var points = new JArray();
            foreach (var point in MapOverlay.RoutePoints())
            {
                points.Add(new JObject { ["x"] = point.x, ["y"] = point.y });
            }
            bool leaves = MapOverlay.RouteLeavesRooms(plan);
            var record = new JObject
            {
                ["label"] = label,
                ["scene"] = GameManager.instance != null ? GameManager.instance.sceneName : "",
                ["selectedStep"] = CompassState.SelectedStep,
                ["done"] = done,
                ["undone"] = undone,
                ["routeStatus"] = plan != null ? plan.Status : "",
                ["routeMessage"] = plan != null ? plan.Message : "",
                ["routeScenes"] = scenes,
                ["polyline"] = points,
                ["leavesRoomBounds"] = points.Count < 2 ? null : (JToken)leaves,
                ["straightLineFallback"] = points.Count < 2 ? null : (JToken)(points.Count == 3 && leaves)
            };
            _records.Add(record);
            Log("Recorded " + label + " selected " + CompassState.SelectedStep + " leavesBounds " + leaves);

            if (_plan.Screenshot)
            {
                string shot = Path.Combine(_plan.ResultsDir, label + ".png");
                Capture(shot);
            }
        }

        private static void Capture(string path)
        {
            var type = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule")
                ?? Type.GetType("UnityEngine.ScreenCapture, UnityEngine");
            var method = type != null ? type.GetMethod("CaptureScreenshot", new[] { typeof(string) }) : null;
            if (method != null) method.Invoke(null, new object[] { path });
        }

        private void Finish(bool ok)
        {
            if (_finished) return;
            _finished = true;
            try
            {
                var results = new JObject
                {
                    ["ok"] = ok,
                    ["slot"] = 4,
                    ["records"] = new JArray(_records.ToArray())
                };
                if (_plan != null && !string.IsNullOrEmpty(_plan.ResultsDir))
                {
                    Directory.CreateDirectory(_plan.ResultsDir);
                    File.WriteAllText(Path.Combine(_plan.ResultsDir, "results.json"), results.ToString(Formatting.Indented));
                }
                Log(ok ? "Test finished." : "Test failed.");
            }
            catch (Exception e)
            {
                Log("Could not write results: " + e.Message);
            }
            Application.Quit();
        }

        private void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + " " + message;
            if (CompassMod.Instance != null) CompassMod.Instance.Log("[test] " + message);
            try
            {
                if (!string.IsNullOrEmpty(_logPath)) File.AppendAllText(_logPath, line + "\n");
            }
            catch
            {
            }
        }
    }
}
