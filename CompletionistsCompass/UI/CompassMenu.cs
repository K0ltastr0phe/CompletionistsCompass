using Modding;
using Modding.Menu;
using Modding.Menu.Config;
using UnityEngine;

namespace CompletionistsCompass
{
    internal static class CompassMenu
    {
        public static MenuScreen Build(MenuScreen modListMenu)
        {
            var builder = new MenuBuilder(UIManager.instance.UICanvas.gameObject, "CompletionistsCompassMenu");
            builder.CreateTitle("Completionist's Compass", MenuTitleStyle.vanillaStyle)
                .CreateContentPane(RectTransformData.FromSizeAndPos(
                    new RelVector2(new Vector2(1920f, 903f)),
                    new AnchoredPosition(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -60f))))
                .CreateControlPane(RectTransformData.FromSizeAndPos(
                    new RelVector2(new Vector2(1920f, 259f)),
                    new AnchoredPosition(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -502f))))
                .SetDefaultNavGraph(new ChainedNavGraph())
                .AddContent(RegularGridLayout.CreateVerticalLayout(105f), c =>
                {
                    c.AddHorizontalOption("ShowPanel", Option("Show checklist panel",
                        () => CompassMod.GS.ShowPanel, v => CompassMod.GS.ShowPanel = v, modListMenu));
                    c.AddHorizontalOption("ShowRoute", Option("Show route on map",
                        () => CompassMod.GS.ShowRouteOnMap, v => CompassMod.GS.ShowRouteOnMap = v, modListMenu));
                    c.AddHorizontalOption("ShowChecklistOnMap", Option("Show checklist on map",
                        () => CompassMod.GS.ShowChecklistOnMap, v => { CompassMod.GS.ShowChecklistOnMap = v; CompassState.MarkViewDirty(); }, modListMenu));
                    c.AddHorizontalOption("KeepMatched", Option("Keep checklist matched to save",
                        () => CompassMod.GS.KeepMatchedToSave, v => { CompassMod.GS.KeepMatchedToSave = v; CompassState.MarkViewDirty(); }, modListMenu));
                    c.AddMenuButton("ResyncSave", new MenuButtonConfig
                    {
                        Label = "Resync checklist from save",
                        Style = MenuButtonStyle.VanillaStyle,
                        CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        SubmitAction = _ => CompassState.SyncFromSave(),
                        Proceed = false
                    });
                    c.AddHorizontalOption("AutoCheck", Option("Auto check-off from save",
                        () => CompassMod.GS.AutoCheck, v => CompassMod.GS.AutoCheck = v, modListMenu));
                    c.AddHorizontalOption("HideDone", Option("Hide done steps",
                        () => CompassMod.LS.HideDone, v => CompassMod.LS.HideDone = v, modListMenu));
                    c.AddHorizontalOption("PanelSide", new HorizontalOptionConfig
                    {
                        Label = "Checklist side",
                        Options = new[] { "Left", "Right" },
                        ApplySetting = (_, index) => { CompassMod.GS.PanelSide = index == 1 ? "Right" : "Left"; CompassState.MarkViewDirty(); },
                        RefreshSetting = (s, _) => s.optionList.SetOptionTo(string.Equals(CompassMod.GS.PanelSide, "Right", System.StringComparison.OrdinalIgnoreCase) ? 1 : 0),
                        CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        Style = HorizontalOptionStyle.VanillaStyle
                    });
                    c.AddHorizontalOption("PanelOffset", new HorizontalOptionConfig
                    {
                        Label = "Checklist height",
                        Options = new[] { "High", "Below HUD", "Middle", "Low" },
                        ApplySetting = (_, index) =>
                        {
                            float[] values = { 0.18f, 0.28f, 0.38f, 0.48f };
                            CompassMod.GS.PanelOffset = values[Mathf.Clamp(index, 0, values.Length - 1)];
                            CompassState.MarkViewDirty();
                        },
                        RefreshSetting = (s, _) => s.optionList.SetOptionTo(Nearest(CompassMod.GS.PanelOffset, new[] { 0.18f, 0.28f, 0.38f, 0.48f })),
                        CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        Style = HorizontalOptionStyle.VanillaStyle
                    });
                    c.AddHorizontalOption("PanelOpacity", new HorizontalOptionConfig
                    {
                        Label = "Checklist opacity",
                        Options = new[] { "20%", "40%", "60%", "80%", "100%" },
                        ApplySetting = (_, index) =>
                        {
                            float[] values = { 0.20f, 0.40f, 0.60f, 0.80f, 1f };
                            CompassMod.GS.PanelOpacity = values[Mathf.Clamp(index, 0, values.Length - 1)];
                            CompassState.MarkViewDirty();
                        },
                        RefreshSetting = (s, _) => s.optionList.SetOptionTo(Nearest(CompassMod.GS.PanelOpacity, new[] { 0.20f, 0.40f, 0.60f, 0.80f, 1f })),
                        CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        Style = HorizontalOptionStyle.VanillaStyle
                    });
                    c.AddHorizontalOption("BackgroundOpacity", new HorizontalOptionConfig
                    {
                        Label = "Background opacity",
                        Options = new[] { "20%", "30%", "40%", "55%", "70%" },
                        ApplySetting = (_, index) =>
                        {
                            float[] values = { 0.20f, 0.30f, 0.40f, 0.55f, 0.70f };
                            CompassMod.GS.BackgroundOpacity = values[Mathf.Clamp(index, 0, values.Length - 1)];
                            CompassState.MarkViewDirty();
                        },
                        RefreshSetting = (s, _) => s.optionList.SetOptionTo(Nearest(CompassMod.GS.BackgroundOpacity, new[] { 0.20f, 0.30f, 0.40f, 0.55f, 0.70f })),
                        CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        Style = HorizontalOptionStyle.VanillaStyle
                    });

                    var binds = CompassMod.GS.Keybinds;
                    c.AddKeybind("TogglePanel", binds.TogglePanel, Bind("Toggle checklist", modListMenu));
                    c.AddKeybind("MarkDone", binds.MarkDone, Bind("Mark step done", modListMenu));
                    c.AddKeybind("UndoDone", binds.UndoDone, Bind("Undo step", modListMenu));
                    c.AddKeybind("NextStep", binds.NextStep, Bind("Next not-done step", modListMenu));
                    c.AddKeybind("PrevStep", binds.PrevStep, Bind("Previous not-done step", modListMenu));
                    c.AddKeybind("ToggleHideDone", binds.ToggleHideDone, Bind("Hide done steps", modListMenu));
                    c.AddKeybind("SyncSave", binds.SyncSave, Bind("Sync checklist with save", modListMenu));
                })
                .AddControls(new SingleContentLayout(new Vector2(0.5f, 0.5f)), c =>
                {
                    c.AddMenuButton("Back", new MenuButtonConfig
                    {
                        Label = "Back",
                        Style = MenuButtonStyle.VanillaStyle,
                        CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        SubmitAction = _ => UIManager.instance.UIGoToDynamicMenu(modListMenu),
                        Proceed = true
                    });
                });
            return builder.Build();
        }

        private static HorizontalOptionConfig Option(string label, System.Func<bool> getter, System.Action<bool> setter, MenuScreen back)
        {
            return new HorizontalOptionConfig
            {
                Label = label,
                Options = new[] { "Off", "On" },
                ApplySetting = (_, index) => setter(index == 1),
                RefreshSetting = (s, _) => s.optionList.SetOptionTo(getter() ? 1 : 0),
                CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(back),
                Style = HorizontalOptionStyle.VanillaStyle
            };
        }

        private static int Nearest(float value, float[] options)
        {
            int best = 0;
            float dist = float.MaxValue;
            for (int i = 0; i < options.Length; i++)
            {
                float d = Mathf.Abs(options[i] - value);
                if (d < dist) { dist = d; best = i; }
            }
            return best;
        }

        private static KeybindConfig Bind(string label, MenuScreen back)
        {
            return new KeybindConfig
            {
                Label = label,
                CancelAction = _ => UIManager.instance.UIGoToDynamicMenu(back)
            };
        }
    }
}
