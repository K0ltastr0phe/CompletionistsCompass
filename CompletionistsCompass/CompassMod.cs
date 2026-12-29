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
            return "0.1.0";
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
    }
}
