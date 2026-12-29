using System;
using System.Collections.Generic;
using System.Reflection;

namespace CompletionistsCompass
{
    internal static class PlayerDataUtil
    {
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static bool Ready
        {
            get { return PlayerData.instance != null && SceneData.instance != null; }
        }

        public static bool Bool(string name)
        {
            try
            {
                if (PlayerData.instance == null) return false;
                return PlayerData.instance.GetBool(name);
            }
            catch
            {
                return FieldBool(name);
            }
        }

        public static int Int(string name)
        {
            try
            {
                if (PlayerData.instance == null) return 0;
                return PlayerData.instance.GetInt(name);
            }
            catch
            {
                return FieldInt(name);
            }
        }

        public static List<string> StringList(string name)
        {
            try
            {
                if (PlayerData.instance == null) return new List<string>();
                var list = PlayerData.instance.GetVariable<List<string>>(name);
                return list ?? new List<string>();
            }
            catch
            {
                return new List<string>();
            }
        }

        public static bool CompletionCompleted(string fieldName)
        {
            try
            {
                if (PlayerData.instance == null) return false;
                var field = typeof(PlayerData).GetField(fieldName, Flags);
                if (field == null) return false;
                var value = field.GetValue(PlayerData.instance);
                if (value == null) return false;
                var completed = value.GetType().GetField("completed", Flags);
                if (completed != null && completed.FieldType == typeof(bool))
                {
                    return (bool)completed.GetValue(value);
                }
                var prop = value.GetType().GetProperty("completed", Flags);
                if (prop != null)
                {
                    return Convert.ToBoolean(prop.GetValue(value, null));
                }
            }
            catch
            {
            }
            return false;
        }

        public static int CountInList(string listName, string scene)
        {
            if (string.IsNullOrEmpty(scene)) return 0;
            int n = 0;
            foreach (var entry in StringList(listName))
            {
                if (entry == scene) n++;
            }
            return n;
        }

        public static int TotalMaskShards()
        {
            int baseHealth = Int("maxHealthBase");
            if (baseHealth <= 0) baseHealth = 5;
            int extraMasks = Math.Max(0, baseHealth - 5);
            return extraMasks * 4 + Math.Max(0, Int("heartPieces"));
        }

        public static int TotalVesselFragments()
        {
            int reserve = Math.Max(0, Int("MPReserveMax"));
            int vessels = reserve / 33;
            return vessels * 3 + Math.Max(0, Int("vesselFragments"));
        }

        public static int CountActivated(string sceneName, string idContains)
        {
            int n = 0;
            try
            {
                if (SceneData.instance == null || SceneData.instance.persistentBoolItems == null) return 0;
                foreach (var item in SceneData.instance.persistentBoolItems)
                {
                    if (item.sceneName != sceneName || !item.activated) continue;
                    if (string.IsNullOrEmpty(idContains) || (item.id != null && item.id.IndexOf(idContains, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        n++;
                    }
                }
            }
            catch
            {
            }
            return n;
        }

        public static bool ScenePersistentActivated(string sceneName, string idContains)
        {
            try
            {
                if (SceneData.instance == null || SceneData.instance.persistentBoolItems == null) return false;
                foreach (var item in SceneData.instance.persistentBoolItems)
                {
                    if (item.sceneName != sceneName || !item.activated) continue;
                    if (string.IsNullOrEmpty(idContains) || (item.id != null && item.id.IndexOf(idContains, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool FieldBool(string name)
        {
            try
            {
                var field = typeof(PlayerData).GetField(name, Flags);
                if (field == null || PlayerData.instance == null) return false;
                var value = field.GetValue(PlayerData.instance);
                return value is bool && (bool)value;
            }
            catch
            {
                return false;
            }
        }

        private static int FieldInt(string name)
        {
            try
            {
                var field = typeof(PlayerData).GetField(name, Flags);
                if (field == null || PlayerData.instance == null) return 0;
                return Convert.ToInt32(field.GetValue(PlayerData.instance));
            }
            catch
            {
                return 0;
            }
        }
    }
}
