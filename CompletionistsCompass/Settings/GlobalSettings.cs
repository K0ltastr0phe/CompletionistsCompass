using InControl;
using Modding;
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
        public PlayerAction SyncSave;

        public CompassKeybinds()
        {
            TogglePanel = CreatePlayerAction("Toggle checklist");
            MarkDone = CreatePlayerAction("Mark step done");
            UndoDone = CreatePlayerAction("Undo step");
            NextStep = CreatePlayerAction("Next step");
            PrevStep = CreatePlayerAction("Previous step");
            ToggleHideDone = CreatePlayerAction("Hide done steps");
            SyncSave = CreatePlayerAction("Sync checklist with save");

            TogglePanel.AddDefaultBinding(Key.F6);
            MarkDone.AddDefaultBinding(Key.F7);
            UndoDone.AddDefaultBinding(Key.F8);
            NextStep.AddDefaultBinding(Key.PageUp);
            PrevStep.AddDefaultBinding(Key.PageDown);
            ToggleHideDone.AddDefaultBinding(Key.F11);
            SyncSave.AddDefaultBinding(Key.F12);
        }

        public void EnsureActions()
        {
            if (SyncSave == null)
            {
                SyncSave = CreatePlayerAction("Sync checklist with save");
            }
            if (SyncSave.Bindings.Count == 0)
            {
                SyncSave.AddDefaultBinding(Key.F12);
            }
        }

        public void MigrateLegacyBinds()
        {
            // v0.1.0 defaulted Previous step to F10, which toggles the Modding API console.
            if (PrevStep != null)
            {
                var binding = PrevStep.GetKeyOrMouseBinding();
                if (binding.Key == Key.F10 && PrevStep.Bindings.Count <= 1)
                {
                    PrevStep.ClearBindings();
                    PrevStep.AddDefaultBinding(Key.PageDown);
                }
            }
            // F9 is DebugMod's enemy panel. Existing installs that still use the old default move to Page Up.
            if (NextStep != null)
            {
                var next = NextStep.GetKeyOrMouseBinding();
                if (next.Key == Key.F9 && NextStep.Bindings.Count <= 1)
                {
                    NextStep.ClearBindings();
                    NextStep.AddDefaultBinding(Key.PageUp);
                }
            }
        }
    }

    public class GlobalSettings
    {
        public bool ShowPanel = true;
        public bool ShowRouteOnMap = true;
        public bool AutoCheck = true;
        public string PanelSide = "Left";
        public float PanelOpacity = 1f;
        public float BackgroundOpacity = 0.30f;
        public float PanelOffset = 0.28f;
        public bool ShowChecklistOnMap;
        public bool KeepMatchedToSave = true;
        public int SettingsRevision;

        [JsonConverter(typeof(PlayerActionSetConverter))]
        public CompassKeybinds Keybinds = new CompassKeybinds();
    }

    public class LocalSettings
    {
        public System.Collections.Generic.List<int> DoneSteps = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<int> ManualDone = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<int> SuppressedAuto = new System.Collections.Generic.List<int>();
        public System.Collections.Generic.List<string> DoneIds = new System.Collections.Generic.List<string>();
        public System.Collections.Generic.List<string> ManualDoneIds = new System.Collections.Generic.List<string>();
        public System.Collections.Generic.List<string> SuppressedAutoIds = new System.Collections.Generic.List<string>();
        public string SelectedStepId = "";
        public int TowerGrubsFreed;
        public int ProgressSchema;
        public int SelectedStep = 1;
        public bool HideDone;
        public string LastEntranceScene = "";
        public string LastBenchScene = "";
        public int SaveSyncVersion;

        public void Normalize()
        {
            if (DoneSteps == null) DoneSteps = new System.Collections.Generic.List<int>();
            if (ManualDone == null) ManualDone = new System.Collections.Generic.List<int>();
            if (SuppressedAuto == null) SuppressedAuto = new System.Collections.Generic.List<int>();
            if (DoneIds == null) DoneIds = new System.Collections.Generic.List<string>();
            if (ManualDoneIds == null) ManualDoneIds = new System.Collections.Generic.List<string>();
            if (SuppressedAutoIds == null) SuppressedAutoIds = new System.Collections.Generic.List<string>();
            if (SelectedStep < 1) SelectedStep = 1;
        }
    }
}
