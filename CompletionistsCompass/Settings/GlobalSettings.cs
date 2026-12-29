using InControl;
using Modding.Converters;
using Newtonsoft.Json;

namespace CompletionistsCompass
{
    public class CompassKeybinds : PlayerActionSet
    {
        public PlayerAction TogglePanel;
        public PlayerAction MarkDone;
        public PlayerAction UndoDone;
        public PlayerAction NextStep;
        public PlayerAction PrevStep;
        public PlayerAction ToggleHideDone;

        public CompassKeybinds()
        {
            TogglePanel = CreatePlayerAction("Toggle checklist");
            MarkDone = CreatePlayerAction("Mark step done");
            UndoDone = CreatePlayerAction("Undo step");
            NextStep = CreatePlayerAction("Next step");
            PrevStep = CreatePlayerAction("Previous step");
            ToggleHideDone = CreatePlayerAction("Hide done steps");

            TogglePanel.AddDefaultBinding(Key.F6);
            MarkDone.AddDefaultBinding(Key.F7);
            UndoDone.AddDefaultBinding(Key.F8);
            NextStep.AddDefaultBinding(Key.F9);
            PrevStep.AddDefaultBinding(Key.F10);
            ToggleHideDone.AddDefaultBinding(Key.F11);
        }
    }

    public class GlobalSettings
    {
        public bool ShowPanel = true;
        public bool ShowRouteOnMap = true;
        public bool AutoCheck = true;

        [JsonConverter(typeof(PlayerActionSetConverter))]
        public CompassKeybinds Keybinds = new CompassKeybinds();
    }

    public class LocalSettings
    {
        public System.Collections.Generic.List<int> DoneSteps = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<int> ManualDone = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<int> SuppressedAuto = new System.Collections.Generic.List<int>();
        public int SelectedStep = 1;
        public bool HideDone;
        public string LastEntranceScene = "";
        public string LastBenchScene = "";

        public void Normalize()
        {
            if (DoneSteps == null) DoneSteps = new System.Collections.Generic.List<int>();
            if (ManualDone == null) ManualDone = new System.Collections.Generic.List<int>();
            if (SuppressedAuto == null) SuppressedAuto = new System.Collections.Generic.List<int>();
            if (SelectedStep < 1) SelectedStep = 1;
            if (SelectedStep > 190) SelectedStep = 190;
        }
    }
}
