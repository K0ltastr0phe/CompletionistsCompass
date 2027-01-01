using System;
using System.Collections.Generic;
using System.IO;
using CompletionistsCompass;
using Newtonsoft.Json.Linq;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "route") return Route(args);

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "CompletionistsCompass", "Resources"));
        if (!File.Exists(Path.Combine(root, "route-logic.json")))
        {
            root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "CompletionistsCompass", "Resources"));
        }

        var engine = new RouteEngine();
        engine.Load(File.ReadAllText(Path.Combine(root, "route-logic.json")));
        var aliases = JObject.Parse(File.ReadAllText(Path.Combine(root, "scene-aliases.json")));
        var steps = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(root, "steps.json")))["steps"];
        var prog = RouteEngine.FullAbilityProgress();
        var forced = new List<string>();

        string Canon(string scene)
        {
            var mapped = aliases[scene];
            return mapped == null ? scene : mapped.ToString();
        }

        var reachable = engine.ReachableScenes("Town", prog, forced);
        int bad = 0;
        foreach (var step in steps)
        {
            string raw = step.Value<string>("scene");
            string scene = Canon(raw);
            if (!reachable.Contains(scene))
            {
                bad++;
                Console.WriteLine("UNREACHABLE step " + step.Value<int>("step") + " " + raw + " -> " + scene);
            }
        }

        var camp = engine.Find("Deepnest_East_11", "Deepnest_East_09", prog, forced);
        string path = string.Join(" > ", camp.Scenes.ToArray());
        Console.WriteLine("camp to colosseum: " + path);
        if (!camp.Found || path != "Deepnest_East_11 > Deepnest_East_04 > Deepnest_East_07 > Deepnest_East_08 > Deepnest_East_09")
        {
            bad++;
            Console.WriteLine("Colosseum route does not climb the Kingdom's Edge shaft.");
        }

        Console.WriteLine(bad == 0 ? "reachability ok" : "reachability failed " + bad);
        return bad == 0 ? 0 : 1;
    }

    static int Route(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("usage: route SAVE.json START TARGET");
            return 2;
        }
        string root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "CompletionistsCompass", "Resources"));
        var engine = new CompletionistsCompass.RouteEngine();
        engine.Load(File.ReadAllText(Path.Combine(root, "route-logic.json")));
        engine.LoadCosts(File.ReadAllText(Path.Combine(root, "route-costs.json")));
        var aliases = JObject.Parse(File.ReadAllText(Path.Combine(root, "scene-aliases.json")));
        var save = JObject.Parse(File.ReadAllText(args[1]));
        Dictionary<string, double> prog;
        List<string> forced;
        SaveProgress.FromSave(save, out prog, out forced);
        if (args.Length >= 5) SaveProgress.ApplyToggle(save, ref prog, ref forced, args[4]);
        string start = Canon(aliases, args[2]);
        string target = Canon(aliases, args[3]);
        var result = engine.Find(start, target, prog, forced);
        var payload = new JObject
        {
            ["found"] = result.Found,
            ["status"] = result.Status,
            ["start"] = start,
            ["target"] = target,
            ["scenes"] = new JArray(result.Scenes.ToArray())
        };
        Console.WriteLine(payload.ToString(Newtonsoft.Json.Formatting.None));
        return result.Found ? 0 : 1;
    }

    static string Canon(JObject aliases, string scene)
    {
        var mapped = aliases[scene];
        return mapped == null ? scene : mapped.ToString();
    }
}
