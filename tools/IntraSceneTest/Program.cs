using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CompletionistsCompass;

static class Program
{
    static int Main()
    {
        var path = IntraScenePath.Plan("Tutorial_01", 1);
        Assert(path.Count > 0, "Tutorial_01 to Fury of the Fallen needs a non-empty in-room path");
        Assert(path[path.Count - 1] == "interact-shiny", "the King's Pass path ends by interacting with the shiny");
        Assert(path.Contains("break-chest"), "the King's Pass path opens the Fury chest before the shiny");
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
        Assert(NavGraph.ClassifyHits(false, false, false, 11.41f, 11.41f, 0f, 3.2f) == TerrainKind.Clear, "a missed floor raycast is not a ledge");
        Assert(NavGraph.ClassifyHits(false, false, true, 9.2f, 11.41f, 0f, 3.2f) == TerrainKind.Ledge, "a lower floor hit is a ledge");
        Assert(!NavGraph.BlocksPath(99.72f, 11.41f, 105.72f, 113.3f, 114.2f, 9.0f, 12.5f), "a door past the next waypoint does not block");
        Assert(!NavGraph.BlocksPath(99.72f, 11.41f, 105.72f, 100.2f, 101.0f, 16.0f, 19.0f), "a door above the path does not block");
        Assert(NavGraph.BlocksPath(99.72f, 11.41f, 105.72f, 100.4f, 101.2f, 11.0f, 13.2f), "a solid door between the Knight and the waypoint blocks");
        Assert(!NavGraph.InNailReach(54.59f, 58.35f, 59.20f, true, 1.2f), "x=54.59 is short of Tute Door 1 nail reach");
        Assert(NavGraph.InNailReach(57.30f, 58.35f, 59.20f, true, 1.2f), "the facing collider edge within 1.2u is nail reach");
        ReplayTutorial01();
        AssertTutorialGeometry();
        SceneFixtureNav.AssertRoute();
        LaunchSearch.AssertLaunches();
        Assert(!MapRouteFallback.HasSceneNav("Deepnest_East_09"), "Outside Colosseum has no in-room scene path");
        var line = new List<float[]>();
        Assert(MapRouteFallback.ShouldFallback("Deepnest_East_09", 0, 0), "a room without scene data falls back to the exit line");
        MapRouteFallback.AppendExitLine(line, 10f, 4f, 18f, 7f);
        Assert(line.Count >= 2, "a room without scene data still produces a drawable map line");
        Assert(!MapRouteFallback.ShouldFallback("Tutorial_01", 0, 0), "Tutorial_01 keeps its scene path behavior");

        var physics = NavPhysics.Default();
        Assert(NavGraph.IsBoundarySample(50.4f, 0f, 0f, 200f, 0f, 40f), "a sample on the scene bottom boundary is rejected");
        Assert(NavGraph.IsBoundarySample(0f, 11.41f, 0f, 200f, 0f, 40f), "a sample on the scene side boundary is rejected");
        Assert(!NavGraph.IsBoundarySample(42.65f, 11.41f, 0f, 200f, 0f, 40f), "an interior floor sample is kept");
        Assert(NavGraph.PaceNeedsReplan(4.1f, 59.8f, 60.9f, false), "pacing inside 2 units for 4 seconds forces a replan");
        Assert(!NavGraph.PaceNeedsReplan(4.1f, 59.8f, 62.4f, false), "moving more than 2 units is not pacing");
        Assert(!NavGraph.PaceNeedsReplan(4.1f, 59.8f, 60.9f, true), "standing at the goal is not a pacing replan");
        Assert(physics.JumpHeight() > 2.2f, "a full jump clears more than two units");
        Assert(physics.FullJumpHold() >= 0.5f && physics.FullJumpHold() <= 0.7f, "a full jump stays held until the apex");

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

    static void ReplayTutorial01()
    {
        string fixturePath = FindFixture();
        using var doc = JsonDocument.Parse(File.ReadAllText(fixturePath));
        var root = doc.RootElement;
        float startX = root.GetProperty("start").GetProperty("x").GetSingle();
        float shinyX = root.GetProperty("shiny").GetProperty("x").GetSingle();
        float shinyY = root.GetProperty("shiny").GetProperty("y").GetSingle();
        float reachPast = root.GetProperty("reachPastX").GetSingle();

        var doors = new List<Door>();
        foreach (var door in root.GetProperty("doors").EnumerateArray())
        {
            doors.Add(new Door
            {
                Name = door.GetProperty("name").GetString(),
                MinX = door.GetProperty("minX").GetSingle(),
                MaxX = door.GetProperty("maxX").GetSingle(),
                Broken = false
            });
        }

        float x = startX;
        int guard = 0;
        while (x < reachPast + 0.5f && guard++ < 4000)
        {
            Door block = null;
            foreach (var door in doors)
            {
                if (!door.Broken && door.MinX >= x - 0.2f && (block == null || door.MinX < block.MinX)) block = door;
            }
            if (block != null && !NavGraph.InNailReach(x, block.MinX, block.MaxX, true, 1.2f))
            {
                x += 0.35f;
                if (x > block.MinX - 1.0f) x = block.MinX - 1.0f;
                continue;
            }
            if (block != null)
            {
                Assert(NavGraph.InNailReach(x, block.MinX, block.MaxX, true, 1.2f), block.Name + " is broken only inside nail reach");
                block.Broken = true;
                continue;
            }
            x += 0.4f;
        }
        Assert(x > reachPast, "the Tutorial_01 replay walks past x=166");
        foreach (var door in doors) Assert(door.Broken, door.Name + " is broken during the replay");

        var samples = new List<NavSample>();
        foreach (var floor in root.GetProperty("floors").EnumerateArray())
        {
            float fx = floor.GetProperty("x").GetSingle();
            float fy = floor.GetProperty("y").GetSingle();
            if (UnderLowCeiling(root, fx, fy)) continue;
            samples.Add(new NavSample { X = fx, Y = fy });
        }
        for (float fx = 168.7f; fx <= 176f; fx += 0.45f)
        {
            samples.Add(new NavSample { X = fx, Y = 6.41f });
        }
        var platforms = NavGraph.Merge(samples);
        var world = NavGraph.Build(platforms, NavPhysics.Default());
        var route = NavGraph.FindPath(world, startX, 11.41f, shinyX, shinyY);
        Assert(route.Count > 1, "the nav graph produces a path to the Fury of the Fallen shiny");
        var end = world.Nodes[route[route.Count - 1]];
        Assert(end.X > reachPast, "the shiny path reaches past x=166");
        Console.WriteLine("tutorial01 replay x=" + x.ToString("0.00") + " path " + route.Count);
    }

    static void AssertTutorialGeometry()
    {
        string path = FindFixture("tutorial01-geometry.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        float spawnX = root.GetProperty("spawn").GetProperty("x").GetSingle();
        float spawnY = root.GetProperty("spawn").GetProperty("y").GetSingle();
        float shinyX = root.GetProperty("shiny").GetProperty("x").GetSingle();
        float shinyY = root.GetProperty("shiny").GetProperty("y").GetSingle();
        var samples = new List<NavSample>();
        foreach (var platform in root.GetProperty("platforms").EnumerateArray())
        {
            float x0 = platform.GetProperty("x0").GetSingle();
            float x1 = platform.GetProperty("x1").GetSingle();
            float y = platform.GetProperty("y").GetSingle();
            bool low = platform.TryGetProperty("lowCeiling", out var flag) && flag.GetBoolean();
            for (float x = x0; x <= x1; x += NavGraph.SampleStep)
            {
                samples.Add(new NavSample { X = x, Y = y, LowCeiling = low });
            }
        }
        var hazards = new List<NavHazard>();
        if (root.TryGetProperty("hazards", out var hazardList))
        {
            foreach (var hazard in hazardList.EnumerateArray())
            {
                hazards.Add(new NavHazard
                {
                    X0 = hazard.GetProperty("x0").GetSingle(),
                    Y0 = hazard.GetProperty("y0").GetSingle(),
                    X1 = hazard.GetProperty("x1").GetSingle(),
                    Y1 = hazard.GetProperty("y1").GetSingle(),
                    Pogo = !hazard.TryGetProperty("pogo", out var pogo) || pogo.GetBoolean()
                });
            }
        }
        NavGraph.DropHazardSamples(samples, hazards);
        var merged = NavGraph.Merge(samples);
        var world = NavGraph.Build(merged, NavPhysics.Default(), samples);
        var solids = new List<NavSolid>();
        foreach (var wall in root.GetProperty("walls").EnumerateArray())
        {
            solids.Add(new NavSolid
            {
                X0 = wall.GetProperty("x").GetSingle(),
                Y0 = wall.GetProperty("y0").GetSingle(),
                X1 = wall.GetProperty("x").GetSingle(),
                Y1 = wall.GetProperty("y1").GetSingle(),
                Box = false
            });
        }
        foreach (var ceiling in root.GetProperty("ceilings").EnumerateArray())
        {
            solids.Add(new NavSolid
            {
                X0 = ceiling.GetProperty("x0").GetSingle(),
                Y0 = ceiling.GetProperty("bottom").GetSingle(),
                X1 = ceiling.GetProperty("x1").GetSingle(),
                Y1 = ceiling.TryGetProperty("top", out var top) ? top.GetSingle() : ceiling.GetProperty("bottom").GetSingle() + 0.4f,
                Box = true
            });
        }
        NavGraph.PruneBlockedArcs(world, solids, NavPhysics.Default());
        NavGraph.PruneHazardArcs(world, hazards, NavPhysics.Default());
        var doors = new List<float>();
        foreach (var door in root.GetProperty("doors").EnumerateArray()) doors.Add(door.GetProperty("x").GetSingle());
        NavGraph.AddBreaks(world, doors);
        var noPogo = NavGraph.FindPath(world, spawnX, spawnY, shinyX, shinyY);
        Assert(noPogo.Count == 0, "without a pogo the spike pit leaves the shiny disconnected");
        NavGraph.AddPogos(world, hazards, NavPhysics.Default());
        NavGraph.KeepReachable(world, spawnX, spawnY);
        for (int i = 0; i < world.Nodes.Count; i++)
        {
            Assert(NavGraph.StandingClear(world.Nodes[i].X, world.Nodes[i].Y, solids), "no node is inside terrain");
            Assert(!NavGraph.OverlapsHazard(world.Nodes[i].X, world.Nodes[i].Y, hazards), "no standing node sits on a spike hazard");
            foreach (var edge in world.Edges[i])
            {
                float rise = world.Nodes[edge.To].Y - world.Nodes[i].Y;
                Assert(rise <= 5.5f, "no edge rises more than the max jump height");
                Assert(edge.Action != "dash" && edge.Action != "claw", "the opening route uses no dash or claw");
            }
        }
        var route = NavGraph.FindPath(world, spawnX, spawnY, shinyX, shinyY);
        Assert(route.Count > 1, "A* from spawn is non-empty with every Tute Door intact");
        Assert(route.Count > 1, "A* from the Tutorial_01 spawn reaches the Fury shiny");
        bool past = false;
        bool pogoed = false;
        for (int i = 0; i < route.Count; i++)
        {
            if (world.Nodes[route[i]].X > 170f) past = true;
            Assert(world.Nodes[route[i]].Y < 20f, "the Tutorial_01 path stays below the roof colliders");
            if (i == 0) continue;
            string action = NavGraph.ActionBetween(world, route[i - 1], route[i]);
            if (action == "pogo") pogoed = true;
            Assert(action != "dash" && action != "claw", "the shiny path uses no dash or claw");
            Assert(!(action == "jump" && world.Nodes[route[i - 1]].LowCeiling), "the path never plans a jump under a ceiling");
            if (action == "jump" || action == "drop")
            {
                var a = world.Nodes[route[i - 1]];
                var b = world.Nodes[route[i]];
                Assert(NavGraph.ArcClear(a.X, a.Y, b.X, b.Y, action, solids, NavPhysics.Default()), "no planned edge intersects terrain");
                Assert(!NavGraph.ArcHitsHazard(a.X, a.Y, b.X, b.Y, action, hazards, NavPhysics.Default()), "no planned jump or drop crosses the spike pit");
            }
        }
        Assert(past, "the Fury path passes a point with x>170");
        Assert(pogoed, "A* reaches the shiny using pogo edges");
        var end = world.Nodes[route[route.Count - 1]];
        Assert(Math.Abs(end.X - shinyX) < 1.2f, "the path ends at the Fury shiny");
        bool disconnected;
        var fallback = NavGraph.FindPathOrNearest(world, spawnX, spawnY, shinyX, 0f, null, out disconnected);
        Assert(fallback.Count > 0, "a disconnected goal still walks to the nearest reachable node");
        Console.WriteLine("tutorial01 geometry path " + route.Count + " shiny " + shinyX.ToString("0.00"));
    }

    static bool UnderLowCeiling(JsonElement root, float x, float floorY)
    {
        foreach (var ceiling in root.GetProperty("ceilings").EnumerateArray())
        {
            float x0 = ceiling.GetProperty("x0").GetSingle();
            float x1 = ceiling.GetProperty("x1").GetSingle();
            float bottom = ceiling.GetProperty("bottom").GetSingle();
            if (x >= x0 && x <= x1 && bottom - floorY < 1.45f) return true;
        }
        return false;
    }

    static string FindFixture()
    {
        return FindFixture("tutorial01-colliders.json");
    }

    static string FindFixture(string name)
    {
        string[] candidates =
        {
            Path.Combine("tests", "fixtures", name),
            Path.Combine("..", "..", "tests", "fixtures", name),
            Path.Combine(AppContext.BaseDirectory, name)
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate)) return candidate;
        }
        throw new Exception("Tutorial_01 collider fixture was not found");
    }

    sealed class Door
    {
        public string Name;
        public float MinX;
        public float MaxX;
        public bool Broken;
    }

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
