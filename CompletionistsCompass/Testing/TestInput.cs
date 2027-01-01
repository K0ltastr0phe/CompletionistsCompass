using System.Collections.Generic;
using InControl;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Holds InControl actions across the game's own action update.
    /// CommitWithState alone is overwritten before HeroController reads moveVector.
    /// </summary>
    internal static class TestInput
    {
        private static readonly HashSet<PlayerAction> Held = new HashSet<PlayerAction>();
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
            action.CommitWithState(pressed, (ulong)Time.frameCount, Time.deltaTime);
        }

        public static void Clear()
        {
            Held.Clear();
        }

        private static void OnActionUpdate(On.InControl.PlayerAction.orig_Update orig, PlayerAction self, ulong updateTick, float deltaTime, InputDevice device)
        {
            orig(self, updateTick, deltaTime, device);
            if (TestMode.Active && self != null && Held.Contains(self))
            {
                self.CommitWithState(true, updateTick, deltaTime);
            }
        }

        private static void OnAxisUpdate(On.InControl.PlayerTwoAxisAction.orig_Update orig, PlayerTwoAxisAction self, ulong updateTick, float deltaTime)
        {
            if (TestMode.Active) ApplyHeld(self, updateTick, deltaTime);
            orig(self, updateTick, deltaTime);
            if (TestMode.Active) ApplyHeld(self, updateTick, deltaTime);
        }

        private static void ApplyHeld(PlayerTwoAxisAction axis, ulong updateTick, float deltaTime)
        {
            if (axis == null) return;
            CommitIfHeld(axis.Left as PlayerAction, updateTick, deltaTime);
            CommitIfHeld(axis.Right as PlayerAction, updateTick, deltaTime);
            CommitIfHeld(axis.Up as PlayerAction, updateTick, deltaTime);
            CommitIfHeld(axis.Down as PlayerAction, updateTick, deltaTime);
        }

        private static void CommitIfHeld(PlayerAction action, ulong updateTick, float deltaTime)
        {
            if (action != null && Held.Contains(action))
            {
                action.CommitWithState(true, updateTick, deltaTime);
            }
        }
    }
}
