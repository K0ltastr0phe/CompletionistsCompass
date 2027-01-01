using System.Collections;
using System.Collections.Generic;
using System.IO;
using GlobalEnums;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CompletionistsCompass
{
    /// <summary>
    /// Records jump and pogo arcs every FixedUpdate so the offline sim can
    /// use the acceleration the Knight actually feels.
    /// </summary>
    internal sealed partial class TestMode
    {
        private IEnumerator Calibrate(TestStep step)
        {
            if (!HeroReady())
            {
                string sceneName = GameManager.instance != null ? GameManager.instance.sceneName : "";
                yield return WaitForHero("calibrate", 30f, sceneName);
            }
            var hero = HeroController.instance;
            if (!HeroReady() || hero == null)
            {
                Log("calibrate needs the Knight ready.");
                _runFailed = true;
                _records.Add(new JObject { ["label"] = step.Label ?? "calibrate", ["ok"] = false });
                yield break;
            }

            var root = new JObject
            {
                ["scene"] = GameManager.instance != null ? GameManager.instance.sceneName : "",
                ["physics"] = CalibrationPhysics(hero),
                ["trials"] = new JArray()
            };
            var trials = (JArray)root["trials"];

            yield return RecordJump(hero, trials, "full-held-still", false, true);
            yield return ReturnToSpawn(hero);
            yield return RecordJump(hero, trials, "tap-jump", false, false);
            yield return ReturnToSpawn(hero);
            yield return RecordJump(hero, trials, "full-held-running", true, true);
            yield return ReturnToSpawn(hero);
            yield return RecordPogo(hero, trials);

            TestInput.Clear();
            string path = Path.Combine(_plan.ResultsDir ?? ".", "calibration.json");
            Directory.CreateDirectory(_plan.ResultsDir ?? ".");
            File.WriteAllText(path, root.ToString(Formatting.Indented));
            bool ok = File.Exists(path);
            Log(ok ? "Calibration " + path : "Calibration failed");
            if (!ok) _runFailed = true;
            _records.Add(new JObject
            {
                ["label"] = string.IsNullOrEmpty(step.Label) ? "calibrate" : step.Label,
                ["path"] = path,
                ["ok"] = ok
            });
        }

        private static JObject CalibrationPhysics(HeroController hero)
        {
            Vector2 gravity = ReadPhysics2DGravity();
            return new JObject
            {
                ["physics2dGravityX"] = gravity.x,
                ["physics2dGravityY"] = gravity.y,
                ["gravityScale"] = BodyFloat(hero, "gravityScale", hero.DEFAULT_GRAVITY),
                ["defaultGravity"] = hero.DEFAULT_GRAVITY,
                ["runSpeed"] = hero.RUN_SPEED,
                ["jumpSpeed"] = hero.JUMP_SPEED,
                ["jumpSteps"] = hero.JUMP_STEPS,
                ["jumpStepsMin"] = hero.JUMP_STEPS_MIN,
                ["maxFallVelocity"] = hero.MAX_FALL_VELOCITY,
                ["bounceVelocity"] = hero.BOUNCE_VELOCITY,
                ["bounceTime"] = hero.BOUNCE_TIME,
                ["fixedDeltaTime"] = Time.fixedDeltaTime
            };
        }

        private static Vector2 ReadPhysics2DGravity()
        {
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule")
                    ?? System.Type.GetType("UnityEngine.Physics2D, UnityEngine");
                if (physics != null)
                {
                    var prop = physics.GetProperty("gravity");
                    if (prop != null) return (Vector2)prop.GetValue(null, null);
                }
            }
            catch
            {
            }
            return Vector2.zero;
        }

        private IEnumerator RecordJump(HeroController hero, JArray trials, string name, bool running, bool fullHold)
        {
            var handler = InputHandler.Instance;
            if (handler == null || handler.inputActions == null) yield break;
            yield return WaitGrounded(hero, 2f);
            var samples = new JArray();
            float startY = hero.transform.position.y;
            int holdSteps = fullHold ? 40 : Mathf.Max(1, hero.JUMP_STEPS_MIN);
            if (fullHold) TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
            if (running)
            {
                Hold(handler.inputActions.right, true);
                float runUntil = Time.realtimeSinceStartup + 0.4f;
                while (Time.realtimeSinceStartup < runUntil)
                {
                    yield return new WaitForFixedUpdate();
                    samples.Add(Sample(hero, "run"));
                    if (hero.cState != null && hero.cState.onGround && BodyVelocity(hero).x > 7.5f) break;
                }
            }
            Hold(handler.inputActions.jump, true);
            bool released = false;
            int held = 0;
            float apex = startY;
            for (int i = 0; i < 120; i++)
            {
                yield return new WaitForFixedUpdate();
                held++;
                bool apexReached = fullHold && held > 2 && BodyVelocity(hero).y <= 0f;
                if (!released && (apexReached || (!fullHold && held >= holdSteps)))
                {
                    Hold(handler.inputActions.jump, false);
                    released = true;
                }
                samples.Add(Sample(hero, name));
                if (hero.transform.position.y > apex) apex = hero.transform.position.y;
                if (released && i > holdSteps + 2 && hero.cState != null && hero.cState.onGround) break;
            }
            Hold(handler.inputActions.jump, false);
            Hold(handler.inputActions.right, false);
            trials.Add(new JObject
            {
                ["name"] = name,
                ["startY"] = startY,
                ["apexY"] = apex,
                ["height"] = apex - startY,
                ["holdSteps"] = holdSteps,
                ["samples"] = samples
            });
            Log(name + " height " + (apex - startY).ToString("0.00"));
        }

        private IEnumerator RecordPogo(HeroController hero, JArray trials)
        {
            yield return WalkToPogoTarget(hero);
            Component target = FindPogoCollider(hero.transform.position);
            if (target == null)
            {
                trials.Add(new JObject
                {
                    ["name"] = "pogo",
                    ["skipped"] = true,
                    ["reason"] = "no active crawler or spike below the Knight"
                });
                Log("calibrate pogo skipped");
                yield break;
            }

            bool stationary = IsStaticPogoTarget(target);
            float top, minX, maxX, midX;
            ReadBounds(target, out top, out minX, out maxX, out midX);
            Vector2 targetVel = TargetVelocity(target);
            if (!stationary)
            {
                float dist = Mathf.Abs(midX - hero.transform.position.x);
                float intercept = PogoInterceptSeconds(hero, midX, targetVel.x);
                if (dist > 3f || intercept >= 0.6f)
                {
                    trials.Add(new JObject
                    {
                        ["name"] = "pogo",
                        ["skipped"] = true,
                        ["reason"] = "crawler intercept not ready",
                        ["target"] = target.gameObject.name,
                        ["targetX"] = midX,
                        ["targetVx"] = targetVel.x,
                        ["distance"] = dist,
                        ["intercept"] = intercept
                    });
                    Log("calibrate pogo skipped crawler x=" + midX.ToString("0.00")
                        + " vx=" + targetVel.x.ToString("0.00")
                        + " dist=" + dist.ToString("0.00")
                        + " intercept=" + intercept.ToString("0.00"));
                    yield break;
                }
            }
            Log("pogo target " + target.gameObject.name + " active=" + target.gameObject.activeInHierarchy
                + " stationary=" + stationary
                + " x=" + midX.ToString("0.00") + " top=" + top.ToString("0.00")
                + " bounds " + minX.ToString("0.00") + "-" + maxX.ToString("0.00")
                + " vx=" + targetVel.x.ToString("0.00"));

            var handler = InputHandler.Instance;
            float predictedX = midX + targetVel.x * 0.55f;
            float standX = predictedX + (hero.transform.position.x <= predictedX ? -1.3f : 1.3f);
            float walkUntil = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < walkUntil && Mathf.Abs(hero.transform.position.x - standX) > 0.25f)
            {
                if (handler != null && handler.inputActions != null)
                {
                    float dx = standX - hero.transform.position.x;
                    bool slow = Mathf.Abs(dx) < 0.8f;
                    Hold(handler.inputActions.right, dx > 0.08f && (!slow || (Time.frameCount / 3) % 2 == 0));
                    Hold(handler.inputActions.left, dx < -0.08f && (!slow || (Time.frameCount / 3) % 2 == 0));
                }
                yield return new WaitForFixedUpdate();
            }
            if (handler != null && handler.inputActions != null)
            {
                Hold(handler.inputActions.right, false);
                Hold(handler.inputActions.left, false);
            }
            yield return WaitGrounded(hero, 0.6f);
            if (handler != null && handler.inputActions != null)
            {
                TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
                Hold(handler.inputActions.jump, true);
            }

            var samples = new JArray();
            var events = new JArray();
            float startY = hero.transform.position.y;
            float apex = startY;
            float bounceVy = 0f;
            float bounceHeight = 0f;
            bool bounced = false;
            bool contacted = false;
            float bounceStartY = 0f;
            float lastSlash = -10f;
            int slashFrames = 0;
            int slashes = 0;
            for (int i = 0; i < 140; i++)
            {
                yield return new WaitForFixedUpdate();
                float vy = BodyVelocity(hero).y;
                float feet = FeetY(hero);
                if (hero.transform.position.y > apex) apex = hero.transform.position.y;
                float liveTop, liveMin, liveMax, liveMid;
                ReadBounds(target, out liveTop, out liveMin, out liveMax, out liveMid);
                Vector2 liveVel = TargetVelocity(target);
                float aimX = liveMid + liveVel.x * 0.18f;
                bool airborne = hero.cState != null && !hero.cState.onGround;
                if (airborne && handler != null && handler.inputActions != null && !bounced)
                {
                    float dx = aimX - hero.transform.position.x;
                    bool descending = vy <= 0.4f;
                    bool close = Mathf.Abs(dx) < 0.35f || (descending && feet < liveTop + 2.2f && Mathf.Abs(dx) < 0.55f);
                    Hold(handler.inputActions.right, !close && dx > 0.12f);
                    Hold(handler.inputActions.left, !close && dx < -0.12f);
                    if (vy <= 0f) Hold(handler.inputActions.jump, false);
                }
                bool slashWindow = airborne && vy <= 0.35f && feet <= liveTop + 2.05f && feet >= liveTop - 0.05f
                    && Mathf.Abs(hero.transform.position.x - aimX) < 1.15f;
                if (!bounced && slashWindow && Time.realtimeSinceStartup - lastSlash >= 0.41f)
                {
                    bool downHeld = false;
                    bool attackHeld = false;
                    if (handler != null && handler.inputActions != null)
                    {
                        Hold(handler.inputActions.down, true);
                        Hold(handler.inputActions.attack, true);
                        downHeld = true;
                        attackHeld = true;
                    }
                    if (hero != null) hero.Attack(AttackDirection.downward);
                    lastSlash = Time.realtimeSinceStartup;
                    slashFrames = 3;
                    slashes++;
                    bool attacking = hero.cState != null && hero.cState.attacking;
                    string slash = "downslash at " + hero.transform.position.x.ToString("0.00") + "," + hero.transform.position.y.ToString("0.00")
                        + " feet=" + feet.ToString("0.00") + " target=" + aimX.ToString("0.00") + "," + liveTop.ToString("0.00")
                        + " down=" + downHeld + " attack=" + attackHeld + " attacking=" + attacking;
                    events.Add(slash);
                    Log("pogo " + slash);
                }
                else if (slashFrames > 0)
                {
                    slashFrames--;
                    if (slashFrames == 0 && handler != null && handler.inputActions != null)
                        Hold(handler.inputActions.attack, false);
                }
                if (!bounced && slashes > 0 && vy > 8f)
                {
                    bounced = true;
                    contacted = true;
                    bounceVy = vy;
                    bounceStartY = hero.transform.position.y;
                    events.Add("bounce vy " + vy.ToString("0.00") + " from y " + bounceStartY.ToString("0.00"));
                    Log("pogo bounce " + vy.ToString("0.00") + " from " + bounceStartY.ToString("0.00"));
                    if (handler != null && handler.inputActions != null)
                    {
                        Hold(handler.inputActions.attack, false);
                        Hold(handler.inputActions.down, false);
                        Hold(handler.inputActions.right, false);
                        Hold(handler.inputActions.left, false);
                    }
                }
                if (!contacted && slashes > 0 && feet <= liveTop + 0.35f
                    && hero.transform.position.x >= liveMin - 0.2f && hero.transform.position.x <= liveMax + 0.2f)
                {
                    contacted = true;
                    events.Add("contact at " + hero.transform.position.x.ToString("0.00") + "," + feet.ToString("0.00"));
                }
                if (bounced && hero.transform.position.y > bounceStartY + bounceHeight)
                    bounceHeight = hero.transform.position.y - bounceStartY;
                var sample = Sample(hero, "pogo");
                sample["feetY"] = feet;
                sample["targetX"] = liveMid;
                sample["targetTop"] = liveTop;
                sample["targetMinX"] = liveMin;
                sample["targetMaxX"] = liveMax;
                sample["targetVx"] = liveVel.x;
                sample["targetActive"] = target != null && target.gameObject.activeInHierarchy;
                samples.Add(sample);
                if (bounced && hero.cState != null && hero.cState.onGround) break;
                if (slashes > 0 && !bounced && hero.cState != null && hero.cState.onGround && i > 8) break;
            }
            TestInput.Clear();
            trials.Add(new JObject
            {
                ["name"] = "pogo",
                ["skipped"] = false,
                ["target"] = target.gameObject.name,
                ["targetActive"] = target.gameObject.activeInHierarchy,
                ["stationary"] = stationary,
                ["targetX"] = midX,
                ["targetTop"] = top,
                ["targetMinX"] = minX,
                ["targetMaxX"] = maxX,
                ["targetVx"] = targetVel.x,
                ["startY"] = startY,
                ["apexY"] = apex,
                ["height"] = apex - startY,
                ["slashes"] = slashes,
                ["bounced"] = bounced,
                ["contacted"] = contacted,
                ["bounceVelocity"] = bounceVy,
                ["bounceStartY"] = bounceStartY,
                ["bounceApexY"] = bounceStartY + bounceHeight,
                ["bounceHeight"] = bounceHeight,
                ["bounceCeilingLimited"] = bounced && bounceHeight < 1.6f,
                ["events"] = events,
                ["samples"] = samples
            });
            Log("pogo result bounced=" + bounced + " contacted=" + contacted + " slashes=" + slashes
                + " bounceVy=" + bounceVy.ToString("0.00") + " bounceHeight=" + bounceHeight.ToString("0.00")
                + " from " + bounceStartY.ToString("0.00") + " to " + (bounceStartY + bounceHeight).ToString("0.00"));
        }

        private IEnumerator WalkToPogoTarget(HeroController hero)
        {
            var handler = InputHandler.Instance;
            float until = Time.realtimeSinceStartup + 35f;
            while (Time.realtimeSinceStartup < until && hero != null)
            {
                Transform goal = FindPogoTarget(hero.transform.position);
                if (goal != null && Mathf.Abs(hero.transform.position.x - goal.position.x) < 2.2f)
                    yield break;
                bool right = goal == null || goal.position.x >= hero.transform.position.x;
                Breakable door = right ? NextBreakable(hero.transform.position, hero.transform.position.x + 8f, null) : null;
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, right);
                    Hold(handler.inputActions.left, !right);
                    bool strike = door != null && InNailReach(hero.transform.position, door);
                    Hold(handler.inputActions.attack, strike && (Time.frameCount / 4) % 2 == 0);
                    if (strike) Face(hero, 1f);
                }
                yield return new WaitForFixedUpdate();
            }
            if (handler != null && handler.inputActions != null)
            {
                Hold(handler.inputActions.right, false);
                Hold(handler.inputActions.attack, false);
            }
        }

        private static bool TargetTop(Component collider, out float top, out float midX)
        {
            top = 0f;
            midX = collider.transform.position.x;
            try
            {
                var prop = collider.GetType().GetProperty("bounds");
                if (prop == null) return false;
                var bounds = (Bounds)prop.GetValue(collider, null);
                top = bounds.max.y;
                midX = bounds.center.x;
                return bounds.size.x > 0.05f && bounds.size.y > 0.05f;
            }
            catch
            {
                return false;
            }
        }

        private static bool ReadBounds(Component collider, out float top, out float minX, out float maxX, out float midX)
        {
            top = 0f;
            minX = 0f;
            maxX = 0f;
            midX = collider != null ? collider.transform.position.x : 0f;
            try
            {
                var prop = collider.GetType().GetProperty("bounds");
                if (prop == null) return false;
                var bounds = (Bounds)prop.GetValue(collider, null);
                top = bounds.max.y;
                minX = bounds.min.x;
                maxX = bounds.max.x;
                midX = bounds.center.x;
                return bounds.size.x > 0.05f && bounds.size.y > 0.05f;
            }
            catch
            {
                return false;
            }
        }

        private static Component FindPogoCollider(Vector3 from)
        {
            Component bestStatic = null;
            Component bestOpen = null;
            Component bestCrawler = null;
            float staticDist = 40f;
            float openDist = 40f;
            float crawlerDist = 3f;
            var colliderType = System.Type.GetType("UnityEngine.Collider2D, UnityEngine.Physics2DModule")
                ?? System.Type.GetType("UnityEngine.Collider2D, UnityEngine");
            if (colliderType == null) return null;
            var found = Object.FindObjectsOfType(colliderType);
            if (found == null) return null;
            foreach (var item in found)
            {
                var collider = item as Component;
                if (collider == null || !collider.gameObject.activeInHierarchy) continue;
                float top, minX, maxX, midX;
                if (!ReadBounds(collider, out top, out minX, out maxX, out midX)) continue;
                if (maxX - minX < 0.25f) continue;
                float dist = Mathf.Abs(midX - from.x);
                if (IsGeoRock(collider))
                {
                    var trigger = collider.GetType().GetProperty("isTrigger");
                    if (trigger != null && (bool)trigger.GetValue(collider, null)) continue;
                    if (top < from.y - 2.5f || top > from.y + 1.2f) continue;
                    if (dist < staticDist)
                    {
                        staticDist = dist;
                        bestStatic = collider;
                    }
                    if (CeilingClearance(midX, top) >= 2.4f && dist < openDist)
                    {
                        openDist = dist;
                        bestOpen = collider;
                    }
                    continue;
                }
                if (IsSpikeTarget(collider))
                {
                    if (top >= from.y - 0.2f) continue;
                    if (dist < staticDist)
                    {
                        staticDist = dist;
                        bestStatic = collider;
                    }
                    continue;
                }
                if (collider.gameObject.layer != 11) continue;
                if (top >= from.y + 1.2f) continue;
                if (midX > 140f) continue;
                if (dist < crawlerDist)
                {
                    crawlerDist = dist;
                    bestCrawler = collider;
                }
            }
            if (bestOpen != null) return bestOpen;
            if (bestStatic != null) return bestStatic;
            return bestCrawler;
        }

        private static float CeilingClearance(float x, float top)
        {
            try
            {
                var physics = System.Type.GetType("UnityEngine.Physics2D, UnityEngine.Physics2DModule");
                if (physics == null) return 8f;
                var method = physics.GetMethod("RaycastAll", new[] { typeof(Vector2), typeof(Vector2), typeof(float) });
                if (method == null) return 8f;
                object hits = method.Invoke(null, new object[] { new Vector2(x, top + 0.15f), Vector2.up, 6f });
                var array = hits as System.Array;
                if (array == null) return 8f;
                float best = 8f;
                foreach (var hit in array)
                {
                    if (hit == null) continue;
                    var collider = hit.GetType().GetProperty("collider").GetValue(hit, null) as Component;
                    if (collider == null || collider.gameObject.layer != 8) continue;
                    var trigger = collider.GetType().GetProperty("isTrigger");
                    if (trigger != null && (bool)trigger.GetValue(collider, null)) continue;
                    float dist = (float)hit.GetType().GetProperty("distance").GetValue(hit, null);
                    if (dist < best) best = dist;
                }
                return best;
            }
            catch
            {
                return 8f;
            }
        }

        private static bool IsStaticPogoTarget(Component collider)
        {
            return IsGeoRock(collider) || IsSpikeTarget(collider);
        }

        private static bool IsGeoRock(Component collider)
        {
            if (collider == null) return false;
            string name = collider.gameObject.name ?? "";
            Transform parent = collider.transform.parent;
            string parentName = parent != null ? parent.name ?? "" : "";
            return name.IndexOf("Geo Rock", System.StringComparison.OrdinalIgnoreCase) >= 0
                || parentName.IndexOf("Geo Rock", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static float PogoInterceptSeconds(HeroController hero, float targetX, float targetVx)
        {
            float dx = targetX - hero.transform.position.x;
            float knightVx = dx >= 0f ? 8.3f : -8.3f;
            float closing = knightVx - targetVx;
            if (Mathf.Abs(closing) < 0.2f) return 99f;
            float time = dx / closing;
            return time < 0f ? 99f : time;
        }

        private static bool IsSpikeTarget(Component collider)
        {
            if (collider == null) return false;
            string name = collider.gameObject.name ?? "";
            Transform parent = collider.transform.parent;
            string parentName = parent != null ? parent.name ?? "" : "";
            return name.IndexOf("Spike", System.StringComparison.OrdinalIgnoreCase) >= 0
                || parentName.IndexOf("Spike", System.StringComparison.OrdinalIgnoreCase) >= 0
                || collider.gameObject.layer == 17;
        }

        private static Vector2 TargetVelocity(Component target)
        {
            try
            {
                if (target == null) return Vector2.zero;
                var body = target.gameObject.GetComponent("Rigidbody2D");
                if (body == null && target.transform.parent != null)
                    body = target.transform.parent.gameObject.GetComponent("Rigidbody2D");
                if (body == null) return Vector2.zero;
                return (Vector2)body.GetType().GetProperty("velocity").GetValue(body, null);
            }
            catch
            {
                return Vector2.zero;
            }
        }

        private static float FeetY(HeroController hero)
        {
            try
            {
                var collider = hero != null ? hero.gameObject.GetComponent("BoxCollider2D") as Component : null;
                if (collider == null && hero != null) collider = hero.gameObject.GetComponent("Collider2D") as Component;
                if (collider != null)
                {
                    var bounds = (Bounds)collider.GetType().GetProperty("bounds").GetValue(collider, null);
                    if (bounds.size.y > 0.2f) return bounds.min.y;
                }
            }
            catch
            {
            }
            return hero != null ? hero.transform.position.y - 1.39f : 0f;
        }

        private static Transform FindPogoTarget(Vector3 from)
        {
            var collider = FindPogoCollider(from);
            return collider != null ? collider.transform : null;
        }


        private IEnumerator ReturnToSpawn(HeroController hero)
        {
            var handler = InputHandler.Instance;
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until && hero != null && Mathf.Abs(hero.transform.position.x - 34.5f) > 0.4f)
            {
                if (handler != null && handler.inputActions != null)
                {
                    bool right = hero.transform.position.x < 34.5f;
                    Hold(handler.inputActions.right, right);
                    Hold(handler.inputActions.left, !right);
                }
                yield return new WaitForFixedUpdate();
            }
            if (handler != null && handler.inputActions != null)
            {
                Hold(handler.inputActions.left, false);
                Hold(handler.inputActions.right, false);
            }
            yield return WaitGrounded(hero, 1.5f);
        }

        private static IEnumerator WaitGrounded(HeroController hero, float limit)
        {
            float until = Time.realtimeSinceStartup + limit;
            while (Time.realtimeSinceStartup < until)
            {
                if (hero != null && hero.cState != null && hero.cState.onGround) yield break;
                yield return new WaitForFixedUpdate();
            }
        }

        private static JObject Sample(HeroController hero, string phase)
        {
            Vector3 pos = hero != null ? hero.transform.position : Vector3.zero;
            Vector2 vel = BodyVelocity(hero);
            return new JObject
            {
                ["phase"] = phase,
                ["x"] = pos.x,
                ["y"] = pos.y,
                ["vx"] = vel.x,
                ["vy"] = vel.y,
                ["grounded"] = hero != null && hero.cState != null && hero.cState.onGround,
                ["gravityScale"] = BodyFloat(hero, "gravityScale", 0f)
            };
        }

        private static Vector2 BodyVelocity(HeroController hero)
        {
            try
            {
                var body = hero != null ? hero.gameObject.GetComponent("Rigidbody2D") : null;
                if (body == null) return Vector2.zero;
                return (Vector2)body.GetType().GetProperty("velocity").GetValue(body, null);
            }
            catch
            {
                return Vector2.zero;
            }
        }

        private static float BodyFloat(HeroController hero, string property, float fallback)
        {
            try
            {
                var body = hero != null ? hero.gameObject.GetComponent("Rigidbody2D") : null;
                if (body == null) return fallback;
                return (float)body.GetType().GetProperty(property).GetValue(body, null);
            }
            catch
            {
                return fallback;
            }
        }
    }
}
