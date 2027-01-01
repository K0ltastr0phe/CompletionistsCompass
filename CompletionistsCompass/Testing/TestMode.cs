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
                if (step.Step >= 1) CompassState.SelectedStep = step.Step;
                yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, step.WaitSeconds));
            }
            else if (action == "openmap")
            {
                TryOpenMap();
                yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, step.WaitSeconds));
            }

            if (action == "record" || action == "teleport" || action == "selectstep" || action == "openmap")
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

        private void TryOpenMap()
        {
            try
            {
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
            MapOverlay.Refresh(true);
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
                ["leavesRoomBounds"] = leaves,
                ["straightLineFallback"] = points.Count == 3 && leaves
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
