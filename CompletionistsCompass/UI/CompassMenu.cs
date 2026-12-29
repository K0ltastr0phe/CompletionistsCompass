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

                    var binds = CompassMod.GS.Keybinds;
                    c.AddKeybind("TogglePanel", binds.TogglePanel, Bind("Toggle checklist", modListMenu));
                    c.AddKeybind("MarkDone", binds.MarkDone, Bind("Mark step done", modListMenu));
                    c.AddKeybind("UndoDone", binds.UndoDone, Bind("Undo step", modListMenu));
                    c.AddKeybind("NextStep", binds.NextStep, Bind("Next not-done step", modListMenu));
                    c.AddKeybind("PrevStep", binds.PrevStep, Bind("Previous not-done step", modListMenu));
                    c.AddKeybind("ToggleHideDone", binds.ToggleHideDone, Bind("Hide done steps", modListMenu));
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
