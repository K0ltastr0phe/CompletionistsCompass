using System;
using CompletionistsCompass;

static class Program
{
    static int Main()
    {
        var machine = new WalkMachine(new[] { "Crossroads_01", "Crossroads_07", "Crossroads_08" }, 3);
        machine.Observe("Crossroads_01");
        Assert(machine.NextRoom == "Crossroads_07", "starts toward the first exit");

        // A stuck timer must not advance the target while the scene is unchanged.
        for (int i = 0; i < 3; i++)
        {
            bool keepTrying = machine.NoteStuck();
            machine.Observe("Crossroads_01");
            Assert(keepTrying, "recovery continues before the limit");
            Assert(machine.NextRoom == "Crossroads_07", "stuck does not advance the room");
            Assert(machine.CurrentRoom == "Crossroads_01", "still in the first room");
        }

        Assert(!machine.NoteStuck(), "the recovery limit ends the attempts");
        Assert(machine.GaveUp, "gave up");
        Assert(machine.NextRoom == "Crossroads_07", "giving up still does not invent a later room");

        machine.Observe("Crossroads_07");
        Assert(machine.CurrentRoom == "Crossroads_07", "advances only after the scene changes");
        Assert(machine.NextRoom == "Crossroads_08", "next door is the following route room");
        Assert(machine.Recoveries == 0, "recoveries reset after a real room change");

        machine.SkipToNext();
        Assert(machine.CurrentRoom == "Crossroads_08", "skip moves one room");
        Assert(machine.Finished, "last room finishes the walk");

        Console.WriteLine("walk machine ok");
        return 0;
    }

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
