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
            return "0.1.35";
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
                On.GameManager.SaveGame += OnSaveGame;
                On.GameManager.SaveGame_Action1 += OnSaveGameAction;
                On.GameManager.SaveGame_int_Action1 += OnSaveGameSlot;
                On.AchievementHandler.AwardAchievementToPlayer += OnAwardAchievement;
                On.HeroController.TakeDamage += OnTakeDamage;
                ModHooks.TakeDamageHook += OnTakeDamageHook;
                TestMode.Boot();

                _holder = new GameObject("CompletionistsCompass");
                UnityEngine.Object.DontDestroyOnLoad(_holder);
                _holder.AddComponent<CompassBehaviour>();

                Log("Completionist's Compass initialized.");
            }
            catch (Exception e)
            {
                LogError("Failed to initialize Completionist's Compass: " + e);
                TestMode.FailInit(e.ToString());
            }
        }

        private static void OnSaveGame(On.GameManager.orig_SaveGame orig, GameManager self)
        {
            if (TestMode.Active && (!TestMode.AllowSave || self.profileID != 4))
            {
                Instance.Log("[test] Save blocked.");
                return;
            }
            orig(self);
        }

        private static void OnSaveGameAction(On.GameManager.orig_SaveGame_Action1 orig, GameManager self, System.Action<bool> callback)
        {
            if (TestMode.Active && (!TestMode.AllowSave || self.profileID != 4))
            {
                Instance.Log("[test] Save blocked.");
                if (callback != null) callback(false);
                return;
            }
            orig(self, callback);
        }

        private static void OnSaveGameSlot(On.GameManager.orig_SaveGame_int_Action1 orig, GameManager self, int saveSlot, System.Action<bool> callback)
        {
            if (TestMode.Active && (!TestMode.AllowSave || saveSlot != 4))
            {
                Instance.Log("[test] Save blocked for slot " + saveSlot + ".");
                if (callback != null) callback(false);
                return;
            }
            orig(self, saveSlot, callback);
        }

        private static void OnTakeDamage(On.HeroController.orig_TakeDamage orig, HeroController self, GameObject go, GlobalEnums.CollisionSide side, int damageAmount, int hazardType)
        {
            if (TestMode.Active)
            {
                if (PlayerData.instance != null) PlayerData.instance.isInvincible = true;
                return;
            }
            orig(self, go, side, damageAmount, hazardType);
        }

        private static int OnTakeDamageHook(ref int hazardType, int damage)
        {
            if (TestMode.Active) return 0;
            return damage;
        }

        private static void OnAwardAchievement(On.AchievementHandler.orig_AwardAchievementToPlayer orig, AchievementHandler self, string key)
        {
            if (TestMode.Active)
            {
                Instance.Log("[test] Achievement blocked: " + key);
                return;
            }
            orig(self, key);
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
