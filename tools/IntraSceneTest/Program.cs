using System;
using System.Collections.Generic;
using CompletionistsCompass;

static class Program
{
    static int Main()
    {
        var path = IntraScenePath.Plan("Tutorial_01", 1);
        Assert(path.Count > 0, "Tutorial_01 to Fury of the Fallen needs a non-empty in-room path");
        Assert(path[path.Count - 1] == "interact-shiny", "the King's Pass path ends by interacting with the shiny");
        Assert(path.Contains("break-wall"), "the King's Pass path includes breaking the wall");
        Assert(path.Contains("nav-graph"), "the King's Pass path is planned on the room nav graph");
        var live = IntraScenePath.Plan("Tutorial_01", 1, new[] { "Breakable Wall", "health plant 01 break", "Tute Pole 4" });
        Assert(live.Contains("break:Breakable Wall"), "a scene breakable becomes a waypoint");
        Assert(!live.Contains("break:health plant 01 break"), "decorative foliage is not a path blocker");
        Assert(!live.Contains("break:Tute Pole 4"), "a pole is not a path blocker");
        Assert(live.Count > 0, "a Tutorial_01 start still has a non-empty path to Fury of the Fallen");
        Assert(path.Contains("pogo-spikes"), "the spike pit is crossed with a nail pogo");
        Assert(IntraScenePath.Plan("Tutorial_01", 2).Count == 0, "a later step is not given the Fury path");

        Assert(NavGraph.Classify(true, false, false, 0f, 3.2f) == TerrainKind.Ceiling, "solid above is a ceiling");
        Assert(NavGraph.Classify(false, true, false, 5f, 3.2f) == TerrainKind.Wall, "a tall wall ahead is a wall");
        Assert(NavGraph.Classify(false, false, true, 0f, 3.2f) == TerrainKind.Ledge, "missing floor ahead is a ledge");

        var physics = NavPhysics.Default();
        Assert(physics.JumpHeight() > 2.2f, "a full jump clears more than two units");

        var samples = new List<NavSample>();
        for (float x = 160f; x <= 166.2f; x += 0.45f) samples.Add(new NavSample { X = x, Y = 6.41f });
        for (float x = 168.2f; x <= 174f; x += 0.45f) samples.Add(new NavSample { X = x, Y = 9.55f });
        for (float x = 160f; x <= 166.2f; x += 0.45f) samples.Add(new NavSample { X = x, Y = 4.1f });
        var platforms = NavGraph.Merge(samples);
        Assert(platforms.Count >= 3, "the overhang layout keeps the lower floor, the pocket, and the upper ledge");
        var world = NavGraph.Build(platforms, physics);
        var over = NavGraph.FindPath(world, 162f, 6.41f, 172f, 9.55f);
        Assert(over.Count > 1, "A* finds a route from under the overhang to the upper ledge");
        bool jumped = false;
        for (int i = 1; i < over.Count; i++)
        {
            if (NavGraph.ActionBetween(world, over[i - 1], over[i]) == "jump") jumped = true;
        }
        Assert(jumped, "leaving the overhang pocket uses a jump onto the upper ledge");

        var down = NavGraph.FindPath(world, 162f, 6.41f, 162f, 4.1f);
        Assert(down.Count > 1, "A* finds a drop to the lower floor");
        bool dropped = false;
        for (int i = 1; i < down.Count; i++)
        {
            if (NavGraph.ActionBetween(world, down[i - 1], down[i]) == "drop") dropped = true;
        }
        Assert(dropped, "reaching the lower floor uses a drop");

        Console.WriteLine("intra-scene path ok " + path.Count + " nav nodes " + world.Nodes.Count);
        return 0;
    }

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
