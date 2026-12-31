using System;
using System.Collections.Generic;
using System.IO;
using CompletionistsCompass;
using Newtonsoft.Json.Linq;

static class Program
{
    static int Main()
    {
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
}
