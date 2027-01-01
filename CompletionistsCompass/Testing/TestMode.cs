using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
        public string Label = "";
    }

    internal sealed class TestMode : MonoBehaviour
    {
        private static TestMode _instance;
        private TestPlan _plan;
        private string _logPath;
        private readonly List<JObject> _records = new List<JObject>();
        private bool _finished;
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
        }

        private IEnumerator Run()
        {
            yield return WaitForMenu();
            if (_finished) yield break;

            Log("Loading slot 4.");
            GameManager.instance.LoadGameFromUI(4);
            yield return WaitForGameplay();
            if (_finished) yield break;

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
            }
            Finish(true);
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
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until)
            {
                if (GameManager.instance != null
                    && !string.IsNullOrEmpty(GameManager.instance.sceneName)
                    && GameManager.instance.sceneName != "Menu_Title"
                    && GameManager.instance.sceneName != "Pre_Menu_Intro"
                    && PlayerData.instance != null
                    && HeroController.instance != null)
                {
                    CompassState.TryLoadSync();
                    CompassState.RefreshIfNeeded(true);
                    yield break;
                }
                yield return null;
            }
            Log("Save did not finish loading.");
        }

        private IEnumerator WalkRoute(TestStep step)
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
            for (int i = 0; i < plan.Scenes.Count && Time.realtimeSinceStartup - started < limit; i++)
            {
                string scene = plan.Scenes[i];
                string next = i + 1 < plan.Scenes.Count ? plan.Scenes[i + 1] : "";
                yield return WalkRoom(scene, next, rooms, started + limit);
            }
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "walkRoute" : step.Label,
                ["targetStep"] = target,
                ["rooms"] = rooms,
                ["ok"] = AllRoomsOk(rooms)
            });
        }

        private static bool AllRoomsOk(JArray rooms)
        {
            foreach (var room in rooms)
            {
                if (room.Value<bool?>("ok") != true) return false;
            }
            return rooms.Count > 0;
        }

        private IEnumerator WalkRoom(string scene, string nextScene, JArray rooms, float deadline)
        {
            var path = new JArray();
            var stuck = new JArray();
            var diverged = new JArray();
            bool entered = false;
            float lastProgress = Time.realtimeSinceStartup;
            Vector3 lastPos = Vector3.zero;
            string shotName = "walk-" + scene;

            while (Time.realtimeSinceStartup < deadline)
            {
                if (PlayerData.instance != null) PlayerData.instance.isInvincible = true;
                string current = GameManager.instance != null ? GameManager.instance.sceneName : "";
                if (!entered && current == scene)
                {
                    entered = true;
                    Capture(Path.Combine(_plan.ResultsDir, shotName + "-enter.png"));
                }
                if (!string.IsNullOrEmpty(nextScene) && current == nextScene)
                {
                    rooms.Add(RoomResult(scene, true, false, path, stuck, diverged));
                    yield break;
                }
                if (string.IsNullOrEmpty(nextScene) && current == scene && entered)
                {
                    rooms.Add(RoomResult(scene, true, false, path, stuck, diverged));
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
                }
                else if (Time.realtimeSinceStartup - lastProgress > 4f)
                {
                    var point = new JObject
                    {
                        ["scene"] = current,
                        ["x"] = pos.x,
                        ["y"] = pos.y,
                        ["segment"] = nextScene
                    };
                    stuck.Add(point);
                    Log("Stuck in " + current + " at " + pos.x.ToString("0.0") + "," + pos.y.ToString("0.0") + " toward " + nextScene);
                    Capture(Path.Combine(_plan.ResultsDir, shotName + "-stuck.png"));
                    rooms.Add(RoomResult(scene, false, true, path, stuck, diverged));
                    yield break;
                }

                Vector3 goal;
                if (!TryDoorWorld(nextScene, out goal)) goal = pos + Vector3.right;
                Steer(hero, goal);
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
            rooms.Add(RoomResult(scene, false, true, path, stuck, diverged));
        }

        private static JObject RoomResult(string scene, bool ok, bool stuck, JArray path, JArray stuckPoints, JArray diverged)
        {
            return new JObject
            {
                ["scene"] = scene,
                ["ok"] = ok,
                ["stuck"] = stuck,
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

        private static void Steer(HeroController hero, Vector3 goal)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            var actions = handler.inputActions;
            bool right = goal.x > hero.transform.position.x + 0.3f;
            bool left = goal.x < hero.transform.position.x - 0.3f;
            bool up = goal.y > hero.transform.position.y + 1.2f;
            Hold(actions.right, right);
            Hold(actions.left, left);
            Hold(actions.jump, up);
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

        private static void Hold(InControl.PlayerAction action, bool pressed)
        {
            if (action == null) return;
            action.CommitWithState(pressed, (ulong)Time.frameCount, Time.deltaTime);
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
