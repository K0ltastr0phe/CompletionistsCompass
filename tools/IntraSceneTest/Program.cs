using System;
using CompletionistsCompass;

static class Program
{
    static int Main()
    {
        var path = IntraScenePath.Plan("Tutorial_01", 1);
        Assert(path.Count > 0, "Tutorial_01 to Fury of the Fallen needs a non-empty in-room path");
        Assert(path[path.Count - 1] == "interact-shiny", "the King's Pass path ends by interacting with the shiny");
        Assert(path.Contains("break-wall"), "the King's Pass path includes breaking the wall");
        var live = IntraScenePath.Plan("Tutorial_01", 1, new[] { "Breakable Wall", "health plant 01 break", "Tute Pole 4" });
        Assert(live.Contains("break:Breakable Wall"), "a scene breakable becomes a waypoint");
        Assert(!live.Contains("break:health plant 01 break"), "decorative foliage is not a path blocker");
        Assert(!live.Contains("break:Tute Pole 4"), "a pole is not a path blocker");
        Assert(live.Count > 0, "a Tutorial_01 start still has a non-empty path to Fury of the Fallen");
        Assert(path.Contains("pogo-spikes"), "the spike pit is crossed with a nail pogo");
        Assert(IntraScenePath.Plan("Tutorial_01", 2).Count == 0, "a later step is not given the Fury path");
        Console.WriteLine("intra-scene path ok " + path.Count);
        return 0;
    }

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
