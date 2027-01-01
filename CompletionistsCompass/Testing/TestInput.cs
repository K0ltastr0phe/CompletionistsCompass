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
        private static bool _fullJump;
        private static bool _leftGround;
        private static float _fullJumpUntil;
        private static PlayerAction _jump;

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
            else if (!KeepFullJump(action)) Held.Remove(action);
        }

        public static void BeginFullJump(PlayerAction jump, float minimumHold)
        {
            _jump = jump;
            _fullJump = true;
            _leftGround = false;
            float hold = minimumHold > 0.2f ? minimumHold : 0.55f;
            _fullJumpUntil = Time.realtimeSinceStartup + Mathf.Max(hold, 0.55f);
            if (jump != null) Held.Add(jump);
        }

        public static void MaintainFullJump()
        {
            if (!_fullJump || _jump == null) return;
            if (FullJumpFinished())
            {
                _fullJump = false;
                Held.Remove(_jump);
                return;
            }
            Held.Add(_jump);
        }

        public static void Clear()
        {
            _fullJump = false;
            Held.Clear();
        }

        private static bool KeepFullJump(PlayerAction action)
        {
            if (!_fullJump || action == null || action != _jump) return false;
            return !FullJumpFinished();
        }

        private static bool FullJumpFinished()
        {
            if (Time.realtimeSinceStartup >= _fullJumpUntil) return true;
            var hero = HeroController.instance;
            if (hero == null || hero.cState == null) return false;
            if (!hero.cState.onGround) _leftGround = true;
            if (_leftGround && hero.cState.onGround) return true;
            if (!_leftGround) return false;
            return HeroVelocityY(hero) <= 0f;
        }

        private static float HeroVelocityY(HeroController hero)
        {
            try
            {
                var body = hero.gameObject.GetComponent("Rigidbody2D");
                if (body == null) return 0f;
                var velocity = (Vector2)body.GetType().GetProperty("velocity").GetValue(body, null);
                return velocity.y;
            }
            catch
            {
                return 0f;
            }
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
