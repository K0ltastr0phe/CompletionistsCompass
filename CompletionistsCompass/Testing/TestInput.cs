using System.Collections.Generic;
using InControl;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Holds InControl actions across the game's own action update.
    /// The tick must be the one InControl is updating, not Time.frameCount.
    /// </summary>
    internal static class TestInput
    {
        private static readonly HashSet<PlayerAction> Held = new HashSet<PlayerAction>();
        private static readonly Dictionary<PlayerAction, ulong> AppliedTick = new Dictionary<PlayerAction, ulong>();
        private static bool _hooked;

        public static void Install()
        {
            if (_hooked) return;
            On.InControl.PlayerAction.Update += OnActionUpdate;
            On.InControl.PlayerTwoAxisAction.Update += OnAxisUpdate;
            _hooked = true;
        }

        public static void Hold(PlayerAction action, bool pressed)
        {
            if (action == null) return;
            if (pressed) Held.Add(action);
            else Held.Remove(action);
        }

        public static void Clear()
        {
            Held.Clear();
        }

        private static void OnActionUpdate(On.InControl.PlayerAction.orig_Update orig, PlayerAction self, ulong updateTick, float deltaTime, InputDevice device)
        {
            orig(self, updateTick, deltaTime, device);
            Apply(self, updateTick, deltaTime);
        }

        private static void OnAxisUpdate(On.InControl.PlayerTwoAxisAction.orig_Update orig, PlayerTwoAxisAction self, ulong updateTick, float deltaTime)
        {
            orig(self, updateTick, deltaTime);
            if (!TestMode.Active || self == null) return;
            Apply(self.Left as PlayerAction, updateTick, deltaTime);
            Apply(self.Right as PlayerAction, updateTick, deltaTime);
            Apply(self.Up as PlayerAction, updateTick, deltaTime);
            Apply(self.Down as PlayerAction, updateTick, deltaTime);
        }

        private static void Apply(PlayerAction action, ulong updateTick, float deltaTime)
        {
            if (!TestMode.Active || action == null || !Held.Contains(action)) return;
            ulong previous;
            if (AppliedTick.TryGetValue(action, out previous) && previous == updateTick) return;
            AppliedTick[action] = updateTick;
            action.CommitWithState(true, updateTick, deltaTime);
        }
    }
}
