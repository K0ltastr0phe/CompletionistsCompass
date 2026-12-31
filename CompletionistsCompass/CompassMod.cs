using System;
using System.Collections.Generic;
using Modding;
using UnityEngine;

namespace CompletionistsCompass
{
    public class CompassMod : Mod, IGlobalSettings<GlobalSettings>, ILocalSettings<LocalSettings>, ICustomMenuMod
    {
        internal static CompassMod Instance { get; private set; }

        internal static GlobalSettings GS { get; private set; } = new GlobalSettings();

        internal static LocalSettings LS { get; private set; } = new LocalSettings();

        private GameObject _holder;

        public CompassMod() : base("CompletionistsCompass")
        {
            Instance = this;
        }

        public override string GetVersion()
        {
            return "0.1.18";
        }

        public bool ToggleButtonInsideMenu => false;

        public override string GetMenuButtonText()
        {
            return "Completionist's Compass";
        }

        public void OnLoadGlobal(GlobalSettings s)
        {
            GS = s ?? new GlobalSettings();
            if (GS.Keybinds == null)
            {
                GS.Keybinds = new CompassKeybinds();
            }
            GS.Keybinds.MigrateLegacyBinds();
            GS.Keybinds.EnsureActions();
            if (string.IsNullOrEmpty(GS.PanelSide))
            {
                GS.PanelSide = "Left";
            }
            if (GS.SettingsRevision < 2)
            {
                // 0.1.3 stored background alpha in PanelOpacity. Whole-panel opacity starts fully visible.
                if (GS.PanelOpacity >= 0.15f && GS.PanelOpacity <= 0.70f)
                {
                    GS.BackgroundOpacity = GS.PanelOpacity;
                }
                GS.PanelOpacity = 1f;
                GS.KeepMatchedToSave = true;
                GS.SettingsRevision = 2;
            }
            if (GS.PanelOpacity < 0.20f || GS.PanelOpacity > 1f) GS.PanelOpacity = 1f;
            if (GS.BackgroundOpacity < 0.10f || GS.BackgroundOpacity > 0.85f) GS.BackgroundOpacity = 0.30f;
            if (GS.PanelOffset < 0.12f || GS.PanelOffset > 0.60f) GS.PanelOffset = 0.28f;
        }

        public GlobalSettings OnSaveGlobal()
        {
            return GS;
        }

        public void OnLoadLocal(LocalSettings s)
        {
            LS = s ?? new LocalSettings();
            LS.Normalize();
            CompassState.OnSaveLoaded();
        }

        public LocalSettings OnSaveLocal()
        {
            LS.Normalize();
            CompassState.RememberProgressIds();
            return LS;
        }

        public MenuScreen GetMenuScreen(MenuScreen modListMenu, ModToggleDelegates? toggleDelegates)
        {
            return CompassMenu.Build(modListMenu);
        }

        public override List<(string, string)> GetPreloadNames()
        {
            return new List<(string, string)>();
        }

        public override void Initialize()
        {
            try
            {
                RouteCatalog.Load();
                RouteEngineHost.Load();
                MapIntegration.Initialize();
                On.PlayerData.SetBool += OnPlayerBool;
                On.PlayerData.SetInt += OnPlayerInt;
                On.PlayerData.IntAdd += OnPlayerIntAdd;
                On.PlayerData.IncrementInt += OnPlayerIncrementInt;
                On.PlayerData.DecrementInt += OnPlayerDecrementInt;
                On.PersistentBoolItem.SaveState += OnPersistentBoolSaved;
                On.SceneData.SaveMyState_PersistentBoolData += OnSceneBoolSaved;
                On.GameManager.FinishedEnteringScene += OnFinishedEnteringScene;

                _holder = new GameObject("CompletionistsCompass");
                UnityEngine.Object.DontDestroyOnLoad(_holder);
                _holder.AddComponent<CompassBehaviour>();

                Log("Completionist's Compass initialized.");
            }
            catch (Exception e)
            {
                LogError("Failed to initialize Completionist's Compass: " + e);
            }
        }

        private static void OnFinishedEnteringScene(On.GameManager.orig_FinishedEnteringScene orig, GameManager self)
        {
            orig(self);
            CompassState.TryLoadSync();
        }

        private static void OnPlayerBool(On.PlayerData.orig_SetBool orig, PlayerData self, string boolName, bool value)
        {
            orig(self, boolName, value);
            CompassState.MarkProgressDirty();
        }

        private static void OnPlayerInt(On.PlayerData.orig_SetInt orig, PlayerData self, string intName, int value)
        {
            int before = intName == "grubsCollected" ? self.GetInt(intName) : 0;
            orig(self, intName, value);
            if (intName == "grubsCollected") CompassState.NoteGrubCollected(before, value);
            CompassState.MarkProgressDirty();
        }

        private static void OnPlayerIntAdd(On.PlayerData.orig_IntAdd orig, PlayerData self, string intName, int amount)
        {
            int before = intName == "grubsCollected" ? self.GetInt(intName) : 0;
            orig(self, intName, amount);
            if (intName == "grubsCollected") CompassState.NoteGrubCollected(before, self.GetInt(intName));
            CompassState.MarkProgressDirty();
        }

        private static void OnPlayerIncrementInt(On.PlayerData.orig_IncrementInt orig, PlayerData self, string intName)
        {
            int before = intName == "grubsCollected" ? self.GetInt(intName) : 0;
            orig(self, intName);
            if (intName == "grubsCollected") CompassState.NoteGrubCollected(before, self.GetInt(intName));
            CompassState.MarkProgressDirty();
        }

        private static void OnPlayerDecrementInt(On.PlayerData.orig_DecrementInt orig, PlayerData self, string intName)
        {
            orig(self, intName);
            CompassState.MarkProgressDirty();
        }

        private static void OnPersistentBoolSaved(On.PersistentBoolItem.orig_SaveState orig, PersistentBoolItem self)
        {
            orig(self);
            CompassState.MarkProgressDirty();
        }

        private static void OnSceneBoolSaved(On.SceneData.orig_SaveMyState_PersistentBoolData orig, SceneData self, PersistentBoolData data)
        {
            orig(self, data);
            CompassState.MarkProgressDirty();
        }
    }
}
