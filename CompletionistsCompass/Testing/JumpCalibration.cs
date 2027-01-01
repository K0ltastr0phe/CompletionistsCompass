using System.Collections;
using System.Collections.Generic;
using System.IO;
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

            float top, minX, maxX, midX;
            ReadBounds(target, out top, out minX, out maxX, out midX);
            Log("pogo target " + target.gameObject.name + " active=" + target.gameObject.activeInHierarchy
                + " x=" + midX.ToString("0.00") + " top=" + top.ToString("0.00")
                + " bounds " + minX.ToString("0.00") + "-" + maxX.ToString("0.00"));

            var handler = InputHandler.Instance;
            float walkUntil = Time.realtimeSinceStartup + 8f;
            bool fromLeft = hero.transform.position.x <= midX;
            while (Time.realtimeSinceStartup < walkUntil && Mathf.Abs(hero.transform.position.x - midX) > 2.4f)
            {
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, hero.transform.position.x < midX);
                    Hold(handler.inputActions.left, hero.transform.position.x > midX);
                }
                yield return new WaitForFixedUpdate();
            }
            if (handler != null && handler.inputActions != null)
            {
                Hold(handler.inputActions.right, fromLeft);
                Hold(handler.inputActions.left, !fromLeft);
                TestInput.BeginFullJump(handler.inputActions.jump, 0.55f);
                Hold(handler.inputActions.jump, true);
            }
            var samples = new JArray();
            var events = new JArray();
            float startY = hero.transform.position.y;
            float apex = startY;
            float bounceVy = 0f;
            float bounceHeight = 0f;
            bool slashed = false;
            bool bounced = false;
            bool contacted = false;
            float bounceStartY = 0f;
            for (int i = 0; i < 120; i++)
            {
                yield return new WaitForFixedUpdate();
                float vy = BodyVelocity(hero).y;
                if (hero.transform.position.y > apex) apex = hero.transform.position.y;
                if (!slashed && hero.cState != null && !hero.cState.onGround && vy <= 0f)
                {
                    Hold(handler.inputActions.jump, false);
                    Hold(handler.inputActions.down, true);
                    Hold(handler.inputActions.attack, true);
                    slashed = true;
                    events.Add("downslash at " + hero.transform.position.x.ToString("0.00") + "," + hero.transform.position.y.ToString("0.00"));
                    Log("pogo downslash");
                }
                if (slashed && !bounced)
                {
                    Hold(handler.inputActions.down, true);
                    Hold(handler.inputActions.attack, (Time.frameCount / 2) % 2 == 0);
                    Hold(handler.inputActions.right, fromLeft);
                    Hold(handler.inputActions.left, !fromLeft);
                }
                if (slashed && vy > 8f)
                {
                    bounced = true;
                    contacted = true;
                    bounceVy = vy;
                    bounceStartY = hero.transform.position.y;
                    events.Add("bounce vy " + vy.ToString("0.00"));
                    Log("pogo bounce " + vy.ToString("0.00"));
                    Hold(handler.inputActions.attack, false);
                    Hold(handler.inputActions.down, false);
                }
                if (bounced && hero.transform.position.y - bounceStartY > bounceHeight)
                    bounceHeight = hero.transform.position.y - bounceStartY;
                float liveTop, liveMin, liveMax, liveMid;
                ReadBounds(target, out liveTop, out liveMin, out liveMax, out liveMid);
                var sample = Sample(hero, "pogo");
                sample["targetX"] = liveMid;
                sample["targetTop"] = liveTop;
                sample["targetMinX"] = liveMin;
                sample["targetMaxX"] = liveMax;
                sample["targetActive"] = target != null && target.gameObject.activeInHierarchy;
                samples.Add(sample);
                if (bounced && hero.cState != null && hero.cState.onGround) break;
                if (slashed && !bounced && hero.cState != null && hero.cState.onGround && i > 8) break;
            }
            TestInput.Clear();
            trials.Add(new JObject
            {
                ["name"] = "pogo",
                ["skipped"] = false,
                ["target"] = target.gameObject.name,
                ["targetActive"] = target.gameObject.activeInHierarchy,
                ["targetX"] = midX,
                ["targetTop"] = top,
                ["targetMinX"] = minX,
                ["targetMaxX"] = maxX,
                ["startY"] = startY,
                ["apexY"] = apex,
                ["height"] = apex - startY,
                ["bounced"] = bounced,
                ["contacted"] = contacted,
                ["bounceVelocity"] = bounceVy,
                ["bounceHeight"] = bounceHeight,
                ["events"] = events,
                ["samples"] = samples
            });
        }

        private IEnumerator WalkToPogoTarget(HeroController hero)
        {
            var handler = InputHandler.Instance;
            float until = Time.realtimeSinceStartup + 35f;
            while (Time.realtimeSinceStartup < until && hero != null)
            {
                if (FindPogoTarget(hero.transform.position) != null && Mathf.Abs(hero.transform.position.x - FindPogoTarget(hero.transform.position).position.x) < 2.2f)
                    yield break;
                Breakable door = NextBreakable(hero.transform.position, hero.transform.position.x + 8f, null);
                if (handler != null && handler.inputActions != null)
                {
                    Hold(handler.inputActions.right, true);
                    Hold(handler.inputActions.left, false);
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
            Component best = null;
            float bestDist = 40f;
            var colliderType = System.Type.GetType("UnityEngine.Collider2D, UnityEngine.Physics2DModule")
                ?? System.Type.GetType("UnityEngine.Collider2D, UnityEngine");
            if (colliderType == null) return null;
            var found = Object.FindObjectsOfType(colliderType);
            if (found == null) return null;
            foreach (var item in found)
            {
                var collider = item as Component;
                if (collider == null || !collider.gameObject.activeInHierarchy) continue;
                string name = collider.gameObject.name ?? "";
                bool spike = name.IndexOf("Spike", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool enemy = collider.gameObject.layer == 11;
                if (!spike && !enemy) continue;
                float top, minX, maxX, midX;
                if (!ReadBounds(collider, out top, out minX, out maxX, out midX)) continue;
                if (top >= from.y - 0.05f) continue;
                if (midX > 140f) continue;
                float dist = Mathf.Abs(midX - from.x);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = collider;
                }
            }
            return best;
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
