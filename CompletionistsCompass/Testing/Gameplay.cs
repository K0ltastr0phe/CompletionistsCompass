using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using GlobalEnums;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CompletionistsCompass
{
    internal sealed partial class TestMode
    {
        private const int GeoBuffer = 10;

        private IEnumerator CheckMovementInput()
        {
            float waitUntil = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < waitUntil && !HeroReady()) yield return null;
            var hero = HeroController.instance;
            if (hero == null || !HeroReady())
            {
                FailMovement("hero not ready for movement check");
                yield break;
            }
            float startX = hero.transform.position.x;
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until)
            {
                var handler = InputHandler.Instance;
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.left, false);
                    Hold(handler.inputActions.right, true);
                }
                yield return null;
            }
            var after = HeroController.instance;
            float endX = after != null ? after.transform.position.x : startX;
            float moved = endX - startX;
            LogHeroState("movement check");
            TestInput.Clear();
            var release = InputHandler.Instance;
            if (release != null && release.inputActions != null) Hold(release.inputActions.right, false);
            _records.Add(new JObject
            {
                ["label"] = "movement check",
                ["startX"] = startX,
                ["endX"] = endX,
                ["moved"] = moved,
                ["moveInput"] = after != null ? after.move_input : 0f,
                ["ok"] = moved > 1f
            });
            if (moved <= 1f) FailMovement("movement input not applied");
        }

        private void FailMovement(string reason)
        {
            _runFailed = true;
            Log(reason);
            LogHeroState(reason);
            Capture(System.IO.Path.Combine(_plan.ResultsDir, "movement-input-failed.png"));
            _records.Add(new JObject { ["label"] = "playRoute", ["ok"] = false, ["reason"] = reason });
        }

        private void LogHeroState(string label)
        {
            var hero = HeroController.instance;
            if (hero == null)
            {
                Log(label + ": hero missing");
                return;
            }
            Log(label + ": acceptingInput=" + hero.acceptingInput
                + " controlReqlinquished=" + hero.controlReqlinquished
                + " hero_state=" + hero.hero_state
                + " move_input=" + hero.move_input.ToString("0.00")
                + " x=" + hero.transform.position.x.ToString("0.00"));
        }

        private IEnumerator PlayRoute(TestStep step)
        {
            if (!HeroReady())
            {
                Log("playRoute refused: the Knight is not spawned.");
                _runFailed = true;
                _records.Add(new JObject { ["label"] = "playRoute", ["ok"] = false, ["reason"] = "hero not ready" });
                yield break;
            }
            yield return CheckMovementInput();
            if (_runFailed) yield break;
            _plan.AllowSave = true;
            int maxSteps = step.MaxSteps > 0 ? step.MaxSteps : 10;
            float perStep = step.MaxSecondsPerStep > 1f ? step.MaxSecondsPerStep : 90f;
            float stall = step.BossStallSeconds > 1f ? step.BossStallSeconds : 12f;
            int played = 0;
            float nextShot = Time.realtimeSinceStartup + 5f;
            while (played < maxSteps)
            {
                if (Time.realtimeSinceStartup >= nextShot)
                {
                    Capture(System.IO.Path.Combine(_plan.ResultsDir, "play-" + ((int)Time.realtimeSinceStartup) + ".png"));
                    nextShot = Time.realtimeSinceStartup + 5f;
                }
                int current = CompassState.FirstNotDone();
                if (current < 1 || current > RouteCatalog.Steps.Count) break;
                var routeStep = RouteCatalog.Get(current);
                if (routeStep == null) break;
                CompassState.ForceSelect(current);
                Log("playRoute step " + current + " " + routeStep.Item);

                if (IsShopStep(routeStep)) GrantShopGeo(routeStep, ShopPrice(routeStep));

                var walk = new TestStep
                {
                    Action = "walkRoute",
                    TargetStep = current,
                    MaxSeconds = perStep,
                    Label = "walk-" + current
                };
                int recordsBefore = _records.Count;
                yield return WalkRoute(walk, false);
                if (WalkFailed(recordsBefore) || !InTargetScene(routeStep))
                {
                    yield return FailPlay(current, "stuck", "walk did not reach " + routeStep.Scene);
                    yield break;
                }

                string actionError = null;
                yield return PerformStep(routeStep, stall, perStep, error => actionError = error);
                if (!string.IsNullOrEmpty(actionError))
                {
                    yield return FailPlay(current, actionError.StartsWith("stuck") ? "stuck" : "blocked", actionError);
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.6f);
                CompassState.FollowRoute();
                CompassState.RefreshIfNeeded(true);
                bool detected = StepConditions.IsMet(routeStep) && CompassState.IsDone(current) && !IsManual(current);
                int next = CompassState.FirstNotDone();
                bool replanned = next != current && CompassState.CurrentPlan != null && CompassState.CurrentPlan.Found;
                Capture(System.IO.Path.Combine(_plan.ResultsDir, "step-" + current + ".png"));
                _records.Add(new JObject
                {
                    ["label"] = "step-" + current,
                    ["step"] = current,
                    ["ok"] = detected && replanned,
                    ["stuck"] = false,
                    ["undetected"] = !detected,
                    ["wrongRoute"] = !replanned,
                    ["nextStep"] = next,
                    ["scene"] = GameManager.instance != null ? GameManager.instance.sceneName : ""
                });
                if (!detected || !replanned)
                {
                    yield return FailPlay(current, !detected ? "undetected" : "wrong-route", routeStep.Item);
                    yield break;
                }

                played++;
                if (played % 3 == 0) yield return RestAtBench();
            }
        }

        private IEnumerator PerformStep(RouteStep step, float stall, float limit, System.Action<string> done)
        {
            string category = step.Category ?? "";
            if (category == "Boss" || category == "Dreamer/Warrior" || category == "Colosseum" || category == "Godhome")
            {
                yield return FightUntil(step, stall, limit, done);
                yield break;
            }
            if (category == "Stag")
            {
                yield return UseStation(step, done);
                yield break;
            }
            if (IsShopStep(step))
            {
                yield return BuyFromShop(step, done);
                yield break;
            }
            if (category == "Grub")
            {
                yield return FightNearby(stall, 20f);
                yield return CollectGrub(step, done);
                yield break;
            }
            yield return FightNearby(stall, 12f);
            yield return CollectPickup(step, done);
        }

        private IEnumerator FightUntil(RouteStep step, float stall, float limit, System.Action<string> done)
        {
            float started = Time.realtimeSinceStartup;
            float lastProgress = started;
            int lastHp = TotalEnemyHp();
            var moves = new HashSet<string>();
            while (Time.realtimeSinceStartup - started < limit)
            {
                if (StepConditions.IsMet(step))
                {
                    LogFight(step, started, moves, true);
                    done(null);
                    yield break;
                }
                var target = FindEnemy(step);
                if (target == null)
                {
                    SteerTowardArena();
                    PulseAttack(moves, AttackDirection.normal);
                    yield return null;
                    continue;
                }
                FightFrame(target, moves);
                int hp = TotalEnemyHp();
                if (hp < lastHp)
                {
                    lastHp = hp;
                    lastProgress = Time.realtimeSinceStartup;
                }
                else if (Time.realtimeSinceStartup - lastProgress > stall)
                {
                    Capture(System.IO.Path.Combine(_plan.ResultsDir, "boss-" + step.Step + "-stuck.png"));
                    LogFight(step, started, moves, false);
                    done("stuck: no boss HP progress");
                    yield break;
                }
                yield return null;
            }
            LogFight(step, started, moves, StepConditions.IsMet(step));
            done(StepConditions.IsMet(step) ? null : "stuck: fight timed out");
        }

        private IEnumerator FightNearby(float stall, float limit)
        {
            float started = Time.realtimeSinceStartup;
            float lastProgress = started;
            int lastHp = TotalEnemyHp();
            var moves = new HashSet<string>();
            while (Time.realtimeSinceStartup - started < limit && FindEnemy(null) != null)
            {
                FightFrame(FindEnemy(null), moves);
                int hp = TotalEnemyHp();
                if (hp < lastHp)
                {
                    lastHp = hp;
                    lastProgress = Time.realtimeSinceStartup;
                }
                else if (Time.realtimeSinceStartup - lastProgress > stall) yield break;
                yield return null;
            }
        }

        private void FightFrame(HealthManager target, HashSet<string> moves)
        {
            var hero = HeroController.instance;
            if (hero == null || target == null) return;
            Vector3 pos = hero.transform.position;
            Vector3 aim = target.transform.position;
            float dx = aim.x - pos.x;
            float dy = aim.y - pos.y;
            if (Mathf.Abs(dx) > 1.3f || Mathf.Abs(dy) > 1.6f) Steer(hero, aim);
            Face(hero, dx);

            var pd = PlayerData.instance;
            if (pd != null && pd.health < pd.maxHealth && pd.MPCharge >= 33)
            {
                HoldFocus(true);
                moves.Add("focus");
                return;
            }
            HoldFocus(false);

            if (pd != null && pd.hasSpell && pd.MPCharge >= 33 && (Time.frameCount / 20) % 3 == 0)
            {
                if (pd.quakeLevel >= 1 && dy < -1.2f && hero.cState.onGround)
                {
                    Cast(true, false);
                    moves.Add("desolate dive");
                    return;
                }
                if (pd.screamLevel >= 1 && dy > 1.2f)
                {
                    Cast(false, true);
                    moves.Add("howling wraiths");
                    return;
                }
                if (pd.fireballLevel >= 1 && Mathf.Abs(dx) > 2.5f)
                {
                    Cast(false, false);
                    moves.Add("vengeful spirit");
                    return;
                }
            }

            AttackDirection dir = AttackDirection.normal;
            if (dy > 1.1f) dir = AttackDirection.upward;
            else if (dy < -1.1f) dir = AttackDirection.downward;
            PulseAttack(moves, dir);
        }

        private IEnumerator CollectPickup(RouteStep step, System.Action<string> done)
        {
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until)
            {
                if (StepConditions.IsMet(step))
                {
                    done(null);
                    yield break;
                }
                Transform item = FindPickup(step);
                if (item == null)
                {
                    yield return null;
                    continue;
                }
                var hero = HeroController.instance;
                if (hero != null && Vector3.Distance(hero.transform.position, item.position) > 1.1f)
                {
                    Vector3 goal = item.position;
                    if (goal.y > hero.transform.position.y + 1.2f) goal = VerticalWaypoint(hero.transform.position, goal);
                    Steer(hero, goal);
                }
                else
                {
                    bool strike = NeedsStrike(item.name) || step.Category == "Mask Shard" || step.Category == "Vessel Fragment";
                    if (strike) PulseAttack(null, AttackDirection.normal);
                    else Interact();
                    AdvanceDialogue();
                }
                yield return null;
            }
            done(StepConditions.IsMet(step) ? null : (FindPickup(step) == null ? "blocked: pickup object not found" : "blocked: pickup was not collected"));
        }

        private IEnumerator CollectGrub(RouteStep step, System.Action<string> done)
        {
            float until = Time.realtimeSinceStartup + 30f;
            bool jarBroken = false;
            while (Time.realtimeSinceStartup < until)
            {
                if (StepConditions.IsMet(step))
                {
                    done(null);
                    yield break;
                }
                Transform jar = FindNamed(new[] { "Grub Bottle", "Grub" });
                Transform wall = FindNamed(new[] { "Breakable", "Wall" });
                var hero = HeroController.instance;
                Transform goal = !jarBroken && jar != null ? jar : (FindNamed(new[] { "Grub" }) ?? wall);
                if (goal == null)
                {
                    done("blocked: grub jar not found");
                    yield break;
                }
                if (hero != null && Vector3.Distance(hero.transform.position, goal.position) > 1.3f) Steer(hero, goal.position);
                else
                {
                    PulseAttack(null, AttackDirection.normal);
                    jarBroken = true;
                    Interact();
                }
                yield return null;
            }
            done(StepConditions.IsMet(step) ? null : "blocked: grub was not collected");
        }

        private IEnumerator UseStation(RouteStep step, System.Action<string> done)
        {
            float until = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < until)
            {
                if (StepConditions.IsMet(step))
                {
                    done(null);
                    yield break;
                }
                Transform stag = FindNamed(new[] { "Stag", "Bell" });
                var hero = HeroController.instance;
                if (stag != null && hero != null && Vector3.Distance(hero.transform.position, stag.position) > 1.4f)
                {
                    Steer(hero, stag.position);
                }
                else
                {
                    Interact();
                    AdvanceDialogue();
                    MenuMove(true);
                }
                yield return null;
            }
            done(StepConditions.IsMet(step) ? null : "blocked: stag station did not open");
        }

        private IEnumerator BuyFromShop(RouteStep step, System.Action<string> done)
        {
            float until = Time.realtimeSinceStartup + 35f;
            bool opened = false;
            while (Time.realtimeSinceStartup < until)
            {
                if (StepConditions.IsMet(step))
                {
                    done(null);
                    yield break;
                }
                var stock = FindStock();
                if (stock == null)
                {
                    Transform npc = FindNamed(new[] { "Shop", "Iselda", "Sly", "Relic", "Salubra", "Leg" });
                    var hero = HeroController.instance;
                    if (npc != null && hero != null && Vector3.Distance(hero.transform.position, npc.position) > 1.4f) Steer(hero, npc.position);
                    else Interact();
                    AdvanceDialogue();
                    yield return null;
                    continue;
                }
                opened = true;
                int index = FindStockIndex(stock, step);
                if (index < 0)
                {
                    done("blocked: shop item not listed");
                    yield break;
                }
                int cost = 0;
                try { cost = stock.GetCost(index); } catch { cost = ShopPrice(step); }
                GrantShopGeo(step, cost);
                try
                {
                    if (!stock.CanBuy(index))
                    {
                        done("blocked: shop will not sell " + step.Item);
                        yield break;
                    }
                }
                catch
                {
                }
                for (int i = 0; i < index; i++)
                {
                    MenuMove(true);
                    yield return new WaitForSecondsRealtime(0.15f);
                }
                Submit();
                yield return new WaitForSecondsRealtime(0.3f);
                Submit();
                AdvanceDialogue();
                yield return null;
            }
            if (!opened) done("blocked: shop UI did not open");
            else done(StepConditions.IsMet(step) ? null : "blocked: shop purchase did not complete");
        }

        private IEnumerator RestAtBench()
        {
            if (!HeroReady())
            {
                Log("Save skipped: the Knight is not spawned.");
                yield break;
            }
            var bench = Object.FindObjectOfType<RestBench>();
            if (bench == null)
            {
                Log("No bench in this room. Leaving slot 4 unchanged.");
                yield break;
            }
            float until = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < until)
            {
                var hero = HeroController.instance;
                if (hero != null && Vector3.Distance(hero.transform.position, bench.transform.position) > 1.2f) Steer(hero, bench.transform.position);
                else Interact();
                yield return null;
            }
            Log("Rested at bench.");
            yield return new WaitForSecondsRealtime(1f);
        }

        private IEnumerator FailPlay(int step, string reason, string detail)
        {
            _runFailed = true;
            Capture(System.IO.Path.Combine(_plan.ResultsDir, "fail-step-" + step + ".png"));
            _records.Add(new JObject
            {
                ["label"] = "fail-step-" + step,
                ["step"] = step,
                ["ok"] = false,
                ["reason"] = reason,
                ["detail"] = detail ?? "",
                ["scene"] = GameManager.instance != null ? GameManager.instance.sceneName : ""
            });
            Log("playRoute stopped at step " + step + ": " + reason + " " + detail);
            yield return RestAtBench();
        }

        private void GrantShopGeo(RouteStep step, int price)
        {
            if (!Active || price <= 0 || HeroController.instance == null || PlayerData.instance == null) return;
            int have = PlayerData.instance.geo;
            if (have >= price) return;
            int target = price + GeoBuffer;
            int grant = target - have;
            if (grant <= 0) return;
            HeroController.instance.AddGeo(grant);
            _records.Add(new JObject
            {
                ["label"] = "geo granted",
                ["step"] = step.Step,
                ["item"] = step.Item,
                ["price"] = price,
                ["granted"] = grant,
                ["geo"] = PlayerData.instance.geo
            });
            Log("geo granted " + grant + " for " + step.Item);
        }

        private static bool IsShopStep(RouteStep step)
        {
            string text = ((step.Location ?? "") + " " + (step.Notes ?? "") + " " + (step.Item ?? "")).ToLowerInvariant();
            return text.Contains("buy ") || text.Contains("shop");
        }

        private static int ShopPrice(RouteStep step)
        {
            string text = (step.Item ?? "") + " " + (step.Location ?? "") + " " + (step.Notes ?? "");
            var match = Regex.Match(text, @"([0-9][0-9,]*)\s*Geo", RegexOptions.IgnoreCase);
            if (!match.Success) return 0;
            int price;
            return int.TryParse(match.Groups[1].Value.Replace(",", ""), out price) ? price : 0;
        }

        private static bool IsManual(int step)
        {
            return CompassMod.LS != null && CompassMod.LS.ManualDone != null && CompassMod.LS.ManualDone.Contains(step);
        }

        private bool WalkFailed(int recordsBefore)
        {
            for (int i = recordsBefore; i < _records.Count; i++)
            {
                if (_records[i].Value<bool?>("ok") == false) return true;
                var rooms = _records[i]["rooms"] as JArray;
                if (rooms == null) continue;
                foreach (var room in rooms)
                {
                    if (room.Value<bool?>("stuck") == true || room.Value<bool?>("ok") != true) return true;
                }
            }
            return false;
        }

        private static bool InTargetScene(RouteStep step)
        {
            string live = GameManager.instance != null ? GameManager.instance.sceneName : "";
            return RouteCatalog.CanonicalScene(live) == RouteCatalog.CanonicalScene(step.Scene) || live == step.Scene;
        }

        private void LogFight(RouteStep step, float started, HashSet<string> moves, bool completed)
        {
            var used = new JArray();
            foreach (var move in moves) used.Add(move);
            _records.Add(new JObject
            {
                ["label"] = "fight-" + step.Step,
                ["step"] = step.Step,
                ["item"] = step.Item,
                ["seconds"] = Time.realtimeSinceStartup - started,
                ["moves"] = used,
                ["completed"] = completed
            });
            Log("Fight " + step.Item + " completed=" + completed + " time=" + (Time.realtimeSinceStartup - started).ToString("0.0"));
        }

        private static HealthManager FindEnemy(RouteStep step)
        {
            HealthManager best = null;
            int bestHp = -1;
            var all = Object.FindObjectsOfType<HealthManager>();
            if (all == null) return null;
            foreach (var health in all)
            {
                if (health == null || !health.isActiveAndEnabled || health.hp <= 0) continue;
                try { if (health.GetIsDead()) continue; } catch { }
                if (health.GetComponent<HeroController>() != null) continue;
                if (health.hp > bestHp)
                {
                    bestHp = health.hp;
                    best = health;
                }
            }
            return best;
        }

        private static int TotalEnemyHp()
        {
            int total = 0;
            var all = Object.FindObjectsOfType<HealthManager>();
            if (all == null) return 0;
            foreach (var health in all)
            {
                if (health == null || !health.isActiveAndEnabled || health.hp <= 0) continue;
                if (health.GetComponent<HeroController>() != null) continue;
                total += health.hp;
            }
            return total;
        }

        private static void SteerTowardArena()
        {
            var hero = HeroController.instance;
            if (hero == null) return;
            Steer(hero, hero.transform.position + Vector3.right * 2f);
        }

        private static void Face(HeroController hero, float dx)
        {
            if (hero == null || hero.cState == null) return;
            if (dx > 0.15f && !hero.cState.facingRight) hero.FaceRight();
            if (dx < -0.15f && hero.cState.facingRight) hero.FaceLeft();
        }

        private static void PulseAttack(HashSet<string> moves, AttackDirection direction)
        {
            var hero = HeroController.instance;
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            bool press = (Time.frameCount / 4) % 2 == 0;
            Hold(handler.inputActions.up, direction == AttackDirection.upward);
            Hold(handler.inputActions.down, direction == AttackDirection.downward);
            Hold(handler.inputActions.attack, press);
            if (press && hero != null && !hero.acceptingInput) hero.Attack(direction);
            if (moves != null && press)
            {
                if (direction == AttackDirection.upward) moves.Add("upslash");
                else if (direction == AttackDirection.downward) moves.Add("downslash");
                else moves.Add("nail");
            }
        }

        private static void Cast(bool down, bool up)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            Hold(handler.inputActions.down, down);
            Hold(handler.inputActions.up, up);
            Hold(handler.inputActions.cast, (Time.frameCount / 3) % 2 == 0);
        }

        private static void HoldFocus(bool held)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            Hold(handler.inputActions.focus, held);
        }

        private static void Interact()
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            Hold(handler.inputActions.up, (Time.frameCount / 4) % 2 == 0);
        }

        private static void AdvanceDialogue()
        {
            var box = Object.FindObjectOfType<DialogueBox>();
            if (box == null || DialogueHidden(box)) return;
            Submit();
        }

        private static void Submit()
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            Hold(handler.inputActions.menuSubmit, (Time.frameCount / 4) % 2 == 0);
            Hold(handler.inputActions.attack, (Time.frameCount / 5) % 2 == 0);
        }

        private static void MenuMove(bool right)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) return;
            Hold(handler.inputActions.right, right && (Time.frameCount / 4) % 2 == 0);
            Hold(handler.inputActions.paneRight, right && (Time.frameCount / 4) % 2 == 0);
        }

        private static bool DialogueHidden(DialogueBox box)
        {
            var field = typeof(DialogueBox).GetField("hidden", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (field == null) return string.IsNullOrEmpty(box.currentConversation);
            return (bool)field.GetValue(box);
        }

        private static Transform FindFuryShiny()
        {
            Transform best = null;
            var all = Resources.FindObjectsOfTypeAll<Transform>();
            if (all == null) return FindNamed(new[] { "Shiny Item" });
            foreach (var item in all)
            {
                if (item == null || item.gameObject == null) continue;
                if (!item.gameObject.scene.IsValid() || !item.gameObject.scene.isLoaded) continue;
                if (!IsFuryPickup(item.gameObject)) continue;
                best = item;
                if (item.gameObject.activeInHierarchy) return item;
            }
            return best ?? FindNamed(new[] { "Shiny Item" });
        }

        private static Transform FindChest(Transform shiny)
        {
            if (shiny != null)
            {
                var walk = shiny.parent;
                while (walk != null)
                {
                    if ((walk.name ?? "").IndexOf("Chest", System.StringComparison.OrdinalIgnoreCase) >= 0) return walk;
                    walk = walk.parent;
                }
            }
            return FindNamed(new[] { "Chest" });
        }

        private static bool IsFuryPickup(GameObject go)
        {
            string name = go.name ?? "";
            bool named = name.IndexOf("Shiny Item", System.StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var fsm in go.GetComponents<PlayMakerFSM>())
            {
                if (fsm == null) continue;
                string fsmName = fsm.FsmName ?? "";
                bool shinyFsm = fsmName.IndexOf("Shiny Control", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || fsmName.IndexOf("Pickup", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!shinyFsm && !named) continue;
                if (FsmInt(fsm, "Charm ID") == 6 || FsmInt(fsm, "charmID") == 6) return true;
                string flag = FsmString(fsm, "PlayerData Bool") ?? FsmString(fsm, "PD Bool Name");
                if (!string.IsNullOrEmpty(flag) && flag.IndexOf("gotCharm_6", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return named;
        }

        private static int FsmInt(PlayMakerFSM fsm, string name)
        {
            try
            {
                var value = fsm.FsmVariables.GetFsmInt(name);
                return value != null ? value.Value : -1;
            }
            catch { return -1; }
        }

        private static string FsmString(PlayMakerFSM fsm, string name)
        {
            try
            {
                var value = fsm.FsmVariables.GetFsmString(name);
                return value != null ? value.Value : null;
            }
            catch { return null; }
        }

        private static Transform FindNamed(string[] hints)
        {
            Transform best = null;
            float bestDist = float.MaxValue;
            var hero = HeroController.instance;
            Vector3 from = hero != null ? hero.transform.position : Vector3.zero;
            var all = Object.FindObjectsOfType<Transform>();
            if (all == null) return null;
            foreach (var item in all)
            {
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                string name = item.name ?? "";
                bool hit = false;
                foreach (var hint in hints)
                {
                    if (!string.IsNullOrEmpty(hint) && name.IndexOf(hint, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hit = true;
                        break;
                    }
                }
                if (!hit) continue;
                float dist = Vector3.Distance(from, item.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = item;
                }
            }
            return best;
        }

        private static Transform FindPickup(RouteStep step)
        {
            if (step != null && (step.Category == "Charm" || step.Category == "Spell" || step.Category == "Equipment" || step.Id == "r001" || (step.Item ?? "").IndexOf("Fury", System.StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var shiny = FindFuryShiny();
                if (shiny != null) return shiny;
            }
            return FindNamed(PickupHints(step));
        }

        private static string[] PickupHints(RouteStep step)
        {
            var hints = new List<string> { "Shiny Item", "Chest", "Geo Rock", "Lever", "Switch", "Breakable" };
            if (!string.IsNullOrEmpty(step.Source)) hints.Add(step.Source.Replace('_', ' '));
            if (step.Category == "Spell" || step.Category == "Prereq") hints.Add("NPC");
            return hints.ToArray();
        }

        private static bool NeedsStrike(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Chest", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Geo Rock", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Breakable", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Lever", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Switch", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Grub", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static ShopMenuStock FindStock()
        {
            var stocks = Object.FindObjectsOfType<ShopMenuStock>();
            if (stocks == null) return null;
            foreach (var stock in stocks)
            {
                if (stock != null && stock.isActiveAndEnabled) return stock;
            }
            return null;
        }

        private static int FindStockIndex(ShopMenuStock stock, RouteStep step)
        {
            int count = 0;
            try { count = stock.GetItemCount(); } catch { return -1; }
            string item = (step.Item ?? "").ToLowerInvariant();
            for (int i = 0; i < count; i++)
            {
                string convo = "";
                string flag = "";
                try { convo = stock.GetNameConvo(i) ?? ""; } catch { }
                try { flag = stock.GetPlayerDataBoolName(i) ?? ""; } catch { }
                string blob = (convo + " " + flag).ToLowerInvariant();
                if (!string.IsNullOrEmpty(item) && blob.Contains(item.Split('—')[0].Trim().ToLowerInvariant())) return i;
                if (!string.IsNullOrEmpty(step.Source) && blob.Contains(step.Source.Replace('_', ' ').ToLowerInvariant())) return i;
            }
            return count == 1 ? 0 : -1;
        }
    }
}
