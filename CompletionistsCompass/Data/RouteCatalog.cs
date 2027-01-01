using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CompletionistsCompass
{
    internal sealed class SceneLabel
    {
        [JsonProperty("name")]
        public string Name = "";
        [JsonProperty("area")]
        public string Area = "";
    }

    internal sealed class RouteStep
    {
        public int Step;
        public string Id;
        public string Phase;
        public string Area;
        public string Category;
        public string Item;
        public double Value;
        public string Location;
        public string Notes;
        public string Scene;
        public string Map;
        public string MarkerKind;
        public string Source;
        public float? PointX;
        public float? PointY;
    }

    internal static class RouteCatalog
    {
        public static IReadOnlyList<RouteStep> Steps { get; private set; } = Array.Empty<RouteStep>();
        public static Dictionary<string, string> SceneAliases { get; private set; } = new Dictionary<string, string>();
        public static Dictionary<string, SceneLabel> SceneNames { get; private set; } = new Dictionary<string, SceneLabel>();
        public static double TargetPercent { get; private set; } = 112.0;

        public static void Load()
        {
            var root = JObject.Parse(ReadResource("CompletionistsCompass.Resources.steps.json"));
            TargetPercent = root.Value<double?>("targetPercent") ?? 112.0;
            var list = new List<RouteStep>();
            foreach (var token in (JArray)root["steps"])
            {
                var step = new RouteStep
                {
                    Step = token.Value<int>("step"),
                    Id = token.Value<string>("id") ?? "",
                    Phase = token.Value<string>("phase") ?? "",
                    Area = token.Value<string>("area") ?? "",
                    Category = token.Value<string>("category") ?? "",
                    Item = token.Value<string>("item") ?? "",
                    Value = token.Value<double?>("value") ?? 0,
                    Location = token.Value<string>("location") ?? "",
                    Notes = token.Value<string>("notes") ?? "",
                    Scene = token.Value<string>("scene") ?? "",
                    Map = token.Value<string>("map") ?? "",
                    MarkerKind = token.Value<string>("markerKind") ?? "",
                    Source = token.Value<string>("source") ?? ""
                };
                var point = token["point"] as JArray;
                if (point != null && point.Count >= 2 && point[0].Type != JTokenType.Null)
                {
                    step.PointX = point[0].Value<float>();
                    step.PointY = point[1].Value<float>();
                }
                list.Add(step);
            }
            list.Sort((a, b) => a.Step.CompareTo(b.Step));
            Steps = list;

            SceneAliases = JsonConvert.DeserializeObject<Dictionary<string, string>>(
                ReadResource("CompletionistsCompass.Resources.scene-aliases.json"))
                ?? new Dictionary<string, string>();
            SceneNames = JsonConvert.DeserializeObject<Dictionary<string, SceneLabel>>(
                ReadResource("CompletionistsCompass.Resources.scene-names.json"))
                ?? new Dictionary<string, SceneLabel>();
        }

        public static string FriendlyScene(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return "";
            SceneLabel label;
            if (SceneNames.TryGetValue(scene, out label) && label != null && !string.IsNullOrEmpty(label.Name))
            {
                if (!string.IsNullOrEmpty(label.Area) && label.Area != label.Name)
                {
                    return label.Name + " (" + label.Area + ")";
                }
                return label.Name;
            }
            string mapped = CanonicalScene(scene);
            if (mapped != scene && SceneNames.TryGetValue(mapped, out label) && label != null && !string.IsNullOrEmpty(label.Name))
            {
                return label.Name;
            }
            return scene.Replace('_', ' ');
        }

        public static RouteStep Get(int step)
        {
            if (step < 1 || step > Steps.Count) return null;
            return Steps[step - 1];
        }

        public static string CanonicalScene(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return scene;
            string mapped;
            if (SceneAliases.TryGetValue(scene, out mapped) && !string.IsNullOrEmpty(mapped))
            {
                return mapped;
            }
            return scene;
        }

        internal static string ReadResource(string name)
        {
            var asm = Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream(name))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("Missing embedded resource " + name);
                }
                using (var reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
