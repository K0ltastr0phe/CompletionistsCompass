using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal sealed class ShortcutEdge
    {
        public string FromScene;
        public string ToScene;
        public string ItemScene;
        public string ItemId;
        public bool OpenFromItemSide;
    }

    internal static class WorldState
    {
        public static List<ShortcutEdge> UsableShortcuts(string fromScene)
        {
            return new List<ShortcutEdge>();
        }
    }
}
