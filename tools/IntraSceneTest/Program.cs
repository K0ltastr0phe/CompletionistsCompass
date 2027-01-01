using System;
using CompletionistsCompass;

static class Program
{
    static int Main()
    {
        var path = IntraScenePath.Plan("Tutorial_01", 1);
        Assert(path.Count > 0, "Tutorial_01 to Fury of the Fallen needs a non-empty in-room path");
        Assert(path[path.Count - 1] == "interact-shiny", "the King's Pass path ends by interacting with the shiny");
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
