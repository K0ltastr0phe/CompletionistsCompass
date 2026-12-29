using MapChanger;
using MapChanger.MonoBehaviours;
using UnityEngine;

namespace CompletionistsCompass
{
    internal sealed class CompassMapMode : MapMode
    {
        public override string Mod => "CompletionistsCompass";
        public override string ModeName => "Compass";
        public override float Priority => 20f;

        public override bool InitializeToThis()
        {
            // Stay behind VanillaMapMod (priority 10) when both are installed.
            return Modding.ModHooks.GetMod("VanillaMapMod") == null;
        }

        public override Vector4? RoomColorOverride(RoomSprite roomSprite)
        {
            if (!CompassMod.GS.ShowRouteOnMap || roomSprite == null || roomSprite.Rsd == null)
            {
                return null;
            }
            return MapOverlay.ColorForScene(roomSprite.Rsd.SceneName);
        }
    }
}
