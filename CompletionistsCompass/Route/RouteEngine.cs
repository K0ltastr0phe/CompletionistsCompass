using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CompletionistsCompass
{
    internal sealed class RouteResult
    {
        public bool Found;
        public string Status = "";
        public string Message = "";
        public List<string> Scenes = new List<string>();
        public List<string> Terms = new List<string>();
        public string TargetScene = "";
        public bool UsedStag;
    }

    internal sealed class RouteEngine
    {
        private readonly Dictionary<string, string> defs = new Dictionary<string, string>();
        private readonly Dictionary<string, string> macros = new Dictionary<string, string>();
        private readonly Dictionary<string, string> trScene = new Dictionary<string, string>();
        private readonly Dictionary<string, string> trTarget = new Dictionary<string, string>();
        private readonly Dictionary<string, string> trDir = new Dictionary<string, string>();
        private readonly Dictionary<string, string> trGate = new Dictionary<string, string>();
        private readonly Dictionary<string, List<string>> sceneTrans = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, object> parsed = new Dictionary<string, object>();
        private readonly Dictionary<string, int> roomCost = new Dictionary<string, int>();
        private int defaultRoomCost = 1;
        private int acidCost = 8;
        private int spikeCost = 4;
        private int darkCost = 6;
        private int enemyCost = 3;
        private int gauntletCost = 5;
        private int darkWithoutLantern = 40;
        private readonly HashSet<string> acidRooms = new HashSet<string>();
        private readonly HashSet<string> spikeRooms = new HashSet<string>();
        private readonly HashSet<string> darkRooms = new HashSet<string>();
        private readonly HashSet<string> enemyRooms = new HashSet<string>();
        private readonly HashSet<string> gauntletRooms = new HashSet<string>();

        public void Load(string json)
        {
            var root = JObject.Parse(json);
            foreach (var kv in (JObject)root["defs"]) defs[kv.Key] = kv.Value.ToString();
            foreach (var kv in (JObject)root["macros"]) macros[kv.Key] = kv.Value.ToString();
            foreach (var kv in (JObject)root["transitions"])
            {
                var t = (JObject)kv.Value;
                string scene = t.Value<string>("scene");
                trScene[kv.Key] = scene;
                trTarget[kv.Key] = t["target"] == null || t["target"].Type == JTokenType.Null ? null : t.Value<string>("target");
                trDir[kv.Key] = t.Value<string>("dir") ?? "";
                trGate[kv.Key] = t.Value<string>("gate") ?? "";
                List<string> list;
                if (!sceneTrans.TryGetValue(scene, out list))
                {
                    list = new List<string>();
                    sceneTrans[scene] = list;
                }
                list.Add(kv.Key);
            }
        }

        public void LoadCosts(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            var root = JObject.Parse(json);
            var defaults = root["defaults"] as JObject;
            if (defaults != null)
            {
                defaultRoomCost = Cost(defaults, "room", defaultRoomCost);
                acidCost = Cost(defaults, "acid", acidCost);
                spikeCost = Cost(defaults, "spike", spikeCost);
                darkCost = Cost(defaults, "dark", darkCost);
                enemyCost = Cost(defaults, "enemy", enemyCost);
                gauntletCost = Cost(defaults, "gauntlet", gauntletCost);
                darkWithoutLantern = Cost(defaults, "darkWithoutLantern", darkWithoutLantern);
            }
            var rooms = root["rooms"] as JObject;
            if (rooms == null) return;
            foreach (var kv in rooms)
            {
                var room = kv.Value as JObject;
                if (room == null) continue;
                if (Flag(room, "acid")) acidRooms.Add(kv.Key);
                if (Flag(room, "spike")) spikeRooms.Add(kv.Key);
                if (Flag(room, "dark")) darkRooms.Add(kv.Key);
                if (Flag(room, "enemy")) enemyRooms.Add(kv.Key);
                if (Flag(room, "gauntlet")) gauntletRooms.Add(kv.Key);
            }
        }

        private static int Cost(JObject obj, string name, int fallback)
        {
            var token = obj[name];
            return token == null ? fallback : token.Value<int>();
        }

        private static bool Flag(JObject obj, string name)
        {
            var token = obj[name];
            return token != null && token.Type == JTokenType.Boolean && token.Value<bool>();
        }

        private int EnterCost(string scene, Dictionary<string, double> prog)
        {
            if (string.IsNullOrEmpty(scene)) return defaultRoomCost;
            if (acidRooms.Contains(scene) && Get(prog, "ACID") <= 0) return 100000;
            int cost = defaultRoomCost;
            if (acidRooms.Contains(scene)) cost += acidCost;
            if (spikeRooms.Contains(scene)) cost += spikeCost;
            if (enemyRooms.Contains(scene)) cost += enemyCost;
            if (gauntletRooms.Contains(scene)) cost += gauntletCost;
            if (darkRooms.Contains(scene)) cost += Get(prog, "LANTERN") > 0 ? darkCost : darkWithoutLantern;
            roomCost[scene] = cost;
            return cost;
        }

        public bool KnowsScene(string scene)
        {
            return scene != null && (sceneTrans.ContainsKey(scene) || (defs.ContainsKey(scene) && !trScene.ContainsKey(scene)));
        }

        public bool TryGetTransition(string term, out string scene, out string dir, out string gate, out string target)
        {
            scene = null;
            dir = null;
            gate = null;
            target = null;
            if (term == null || !trScene.ContainsKey(term)) return false;
            scene = trScene[term];
            trDir.TryGetValue(term, out dir);
            trGate.TryGetValue(term, out gate);
            trTarget.TryGetValue(term, out target);
            return true;
        }

        public List<string> TransitionsLeavingToward(string fromScene, string toScene)
        {
            var found = new List<string>();
            List<string> terms;
            if (fromScene == null || !sceneTrans.TryGetValue(fromScene, out terms)) return found;
            foreach (var term in terms)
            {
                string target;
                if (!trTarget.TryGetValue(term, out target) || string.IsNullOrEmpty(target)) continue;
                if (SceneOf(target) == toScene) found.Add(term);
            }
            return found;
        }

        public string SceneOf(string term)
        {
            string scene;
            if (trScene.TryGetValue(term, out scene)) return scene;
            if (term != null && term.StartsWith("shortcut:"))
            {
                int split = term.IndexOf('>');
                return split > 9 ? term.Substring(9, split - 9) : term;
            }
            int i = term.IndexOf('[');
            return i > 0 ? term.Substring(0, i) : term;
        }

        public List<string> StartTerms(string scene)
        {
            var st = new List<string>();
            if (scene == null) return st;
            // A room can have both a logic def and doors. Starting only from the
            // def strands rooms whose door logic never names the room itself,
            // which is what dropped the Kingdom's Edge camp bench off the graph.
            if (defs.ContainsKey(scene)) st.Add(scene);
            List<string> trans;
            if (sceneTrans.TryGetValue(scene, out trans)) st.AddRange(trans);
            return st;
        }

        public List<string> GoalTerms(string scene)
        {
            var g = new List<string>();
            if (scene == null) return g;
            if (defs.ContainsKey(scene) && !trScene.ContainsKey(scene)) g.Add(scene);
            List<string> trans;
            if (sceneTrans.TryGetValue(scene, out trans)) g.AddRange(trans);
            if (g.Count == 0 && defs.ContainsKey(scene)) g.Add(scene);
            return g;
        }

        private static readonly Regex Tok = new Regex(@"\(|\)|\||\+|`[^`]*`|\$[^\s()+|]+|[^\s()+|]+", RegexOptions.Compiled);

        private object Parse(string s)
        {
            object n;
            if (parsed.TryGetValue(s, out n)) return n;
            var toks = new List<string>();
            foreach (Match m in Tok.Matches(s)) toks.Add(m.Value);
            int i = 0;
            n = POr(toks, ref i);
            parsed[s] = n;
            return n;
        }

        private static string Peek(List<string> t, int i) { return i < t.Count ? t[i] : null; }

        private object POr(List<string> t, ref int i)
        {
            object a = PAnd(t, ref i);
            while (Peek(t, i) == "|") { i++; object b = PAnd(t, ref i); a = new object[] { "or", a, b }; }
            return a;
        }

        private object PAnd(List<string> t, ref int i)
        {
            object a = PAtom(t, ref i);
            while (Peek(t, i) == "+") { i++; object b = PAtom(t, ref i); a = new object[] { "and", a, b }; }
            return a;
        }

        private object PAtom(List<string> t, ref int i)
        {
            string x = Peek(t, i);
            if (x == "(")
            {
                i++;
                object a = POr(t, ref i);
                if (Peek(t, i) == ")") i++;
                return a;
            }
            i++;
            return new object[] { "term", x ?? "NONE" };
        }

        private static readonly Regex Cmp = new Regex(@"^(.+?)(>=|<=|>|<|=)(\d+|TRUE|FALSE)$", RegexOptions.Compiled);

        private bool TermValue(string t, HashSet<string> reach, Dictionary<string, double> prog, int depth)
        {
            if (t.EndsWith("/")) t = t.Substring(0, t.Length - 1);
            if (t.Length >= 2 && t[0] == '`' && t[t.Length - 1] == '`') t = t.Substring(1, t.Length - 2);
            if (t == "ANY" || t == "TRUE") return true;
            if (t == "NONE" || t == "FALSE") return false;
            if (t.StartsWith("$StartLocation")) return false;
            if (t.StartsWith("$"))
            {
                string b = t.Split('[')[0];
                if (b == "$STAGSTATEMODIFIER") return Get(prog, "STAG") > 0;
                if (b == "$BENCHRESET" || b == "$HOTSPRINGRESET" || b == "$DEFAULTSTATE" || b == "$ANY") return true;
                // Quake floors, walls, and similar breaks are written as SPELL + $CASTSPELL.
                // Without this, a save that can cast never opens those rooms.
                if (b == "$CASTSPELL") return Get(prog, "FIREBALL") > 0 || Get(prog, "QUAKE") > 0 || Get(prog, "SCREAM") > 0 || Get(prog, "SPELLS") > 0;
                if (b == "$LIFEBLOOD") return Get(prog, "LIFEBLOOD") > 0;
                if (b == "$FLOWERGET") return Get(prog, "FLOWER") > 0;
                if (b == "$EQUIPPEDCHARM")
                {
                    int a = t.IndexOf('['), z = t.LastIndexOf(']');
                    if (a < 0 || z < a) return false;
                    return Get(prog, "charm:" + t.Substring(a + 1, z - a - 1)) > 0;
                }
                return false;
            }
            if (t.StartsWith("*")) t = t.Substring(1);
            Match m = Cmp.Match(t);
            if (m.Success)
            {
                string name = m.Groups[1].Value, op = m.Groups[2].Value, val = m.Groups[3].Value;
                double v = Get(prog, name);
                if (val == "TRUE" || val == "FALSE") return (v > 0) == (val == "TRUE");
                double n = double.Parse(val, CultureInfo.InvariantCulture);
                switch (op)
                {
                    case ">": return v > n;
                    case "<": return v < n;
                    case ">=": return v >= n;
                    case "<=": return v <= n;
                    default: return v == n;
                }
            }
            string mac;
            if (macros.TryGetValue(t, out mac)) return depth > 40 ? false : Eval(Parse(mac), reach, prog, depth + 1);
            if (defs.ContainsKey(t)) return reach.Contains(t);
            return Get(prog, t) > 0;
        }

        private static double Get(Dictionary<string, double> p, string k)
        {
            double v;
            return p.TryGetValue(k, out v) ? v : 0;
        }

        private bool Eval(object node, HashSet<string> reach, Dictionary<string, double> prog, int depth)
        {
            var a = (object[])node;
            string k = (string)a[0];
            if (k == "term") return TermValue((string)a[1], reach, prog, depth);
            if (k == "and") return Eval(a[1], reach, prog, depth) && Eval(a[2], reach, prog, depth);
            return Eval(a[1], reach, prog, depth) || Eval(a[2], reach, prog, depth);
        }

        private void ClauseTerms(object node, HashSet<string> reach, Dictionary<string, double> prog, List<string> outp, int depth)
        {
            var a = (object[])node;
            string k = (string)a[0];
            if (k == "or")
            {
                if (Eval(a[1], reach, prog, depth)) ClauseTerms(a[1], reach, prog, outp, depth);
                if (Eval(a[2], reach, prog, depth)) ClauseTerms(a[2], reach, prog, outp, depth);
            }
            else if (k == "and")
            {
                ClauseTerms(a[1], reach, prog, outp, depth);
                ClauseTerms(a[2], reach, prog, outp, depth);
            }
            else
            {
                string t = (string)a[1];
                if (t.EndsWith("/")) t = t.Substring(0, t.Length - 1);
                if (t.StartsWith("*")) t = t.Substring(1);
                string mac;
                if (macros.TryGetValue(t, out mac)) { if (depth < 40) ClauseTerms(Parse(mac), reach, prog, outp, depth + 1); }
                else if (defs.ContainsKey(t)) outp.Add(t);
            }
        }

        private void Search(List<string> starts, Dictionary<string, double> prog, HashSet<string> forced,
                    out HashSet<string> reach, out Dictionary<string, List<string>> deps, out Dictionary<string, string> trav)
        {
            reach = new HashSet<string>(starts);
            foreach (var f in forced) reach.Add(f);
            deps = new Dictionary<string, List<string>>();
            trav = new Dictionary<string, string>();
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var kv in defs)
                {
                    if (reach.Contains(kv.Key)) continue;
                    if (kv.Value.Trim() == "NONE") continue;
                    var node = Parse(kv.Value);
                    if (Eval(node, reach, prog, 0))
                    {
                        reach.Add(kv.Key);
                        changed = true;
                        var src = new List<string>();
                        ClauseTerms(node, reach, prog, src, 0);
                        src.RemoveAll(s => s == kv.Key);
                        deps[kv.Key] = src;
                    }
                }
                foreach (var kv in trTarget)
                {
                    string tgt = kv.Value;
                    if (tgt != null && reach.Contains(kv.Key) && !reach.Contains(tgt))
                    {
                        reach.Add(tgt);
                        trav[tgt] = kv.Key;
                        changed = true;
                    }
                }
                if (ApplyShortcuts(reach, trav)) changed = true;
            }
        }

        private bool ApplyShortcuts(HashSet<string> reach, Dictionary<string, string> trav)
        {
            bool changed = false;
            var scenes = new HashSet<string>();
            foreach (var term in reach) scenes.Add(SceneOf(term));
            foreach (var scene in scenes)
            {
                string anchor = null;
                foreach (var term in reach)
                {
                    if (SceneOf(term) == scene) { anchor = term; break; }
                }
                if (anchor == null) continue;
                foreach (var edge in WorldState.UsableShortcuts(scene))
                {
                    string term = ShortcutTerm(edge.FromScene, edge.ToScene);
                    string target = ShortcutTerm(edge.ToScene, edge.FromScene);
                    if (!reach.Contains(term))
                    {
                        reach.Add(term);
                        trav[term] = anchor;
                        changed = true;
                    }
                    if (!reach.Contains(target))
                    {
                        reach.Add(target);
                        trav[target] = term;
                        changed = true;
                    }
                    foreach (var dest in StartTerms(edge.ToScene))
                    {
                        if (reach.Contains(dest)) continue;
                        reach.Add(dest);
                        trav[dest] = target;
                        changed = true;
                    }
                }
            }
            return changed;
        }

        private static string ShortcutTerm(string fromScene, string toScene)
        {
            return "shortcut:" + fromScene + ">" + toScene;
        }

        public HashSet<string> ReachableScenes(string startScene, Dictionary<string, double> prog, IEnumerable<string> forcedList)
        {
            var scenes = new HashSet<string>();
            var starts = StartTerms(startScene);
            if (starts.Count == 0) return scenes;
            HashSet<string> reach;
            Dictionary<string, List<string>> deps;
            Dictionary<string, string> trav;
            Search(starts, prog, new HashSet<string>(forcedList ?? new string[0]), out reach, out deps, out trav);
            foreach (var term in reach)
            {
                scenes.Add(SceneOf(term));
            }
            scenes.Add(startScene);
            return scenes;
        }

        public RouteResult Find(string startScene, string targetScene, Dictionary<string, double> prog, IEnumerable<string> forcedList)
        {
            var res = new RouteResult();
            res.TargetScene = targetScene ?? "";
            var starts = StartTerms(startScene);
            if (starts.Count == 0) { res.Status = "unknown-start"; res.Message = "Current room is not in the route data."; return res; }
            var goals = GoalTerms(targetScene);
            if (goals.Count == 0) { res.Status = "notarget"; res.Message = "Next step's room is not in the route data."; return res; }
            if (startScene == targetScene)
            {
                res.Status = "same-room"; res.Found = true; res.Scenes.Add(startScene); return res;
            }
            var forced = new HashSet<string>(forcedList ?? new string[0]);
            HashSet<string> reach; Dictionary<string, List<string>> deps; Dictionary<string, string> trav;
            Search(starts, prog, forced, out reach, out deps, out trav);

            var fwd = new Dictionary<string, List<string>>();
            Action<string, string> addEdge = (u, v) =>
            {
                List<string> l;
                if (!fwd.TryGetValue(u, out l)) { l = new List<string>(); fwd[u] = l; }
                l.Add(v);
            };
            foreach (var kv in deps) foreach (var s in kv.Value) addEdge(s, kv.Key);
            foreach (var kv in trav) addEdge(kv.Value, kv.Key);

            var startSet = new HashSet<string>(starts);
            var prev = new Dictionary<string, string>();
            var best = new Dictionary<string, int>();
            var open = new List<string>();
            foreach (var s in starts)
            {
                if (!reach.Contains(s)) continue;
                prev[s] = null;
                best[s] = 0;
                open.Add(s);
            }
            string goal = null;
            var goalSet = new HashSet<string>(goals);
            while (open.Count > 0)
            {
                int pick = 0;
                for (int i = 1; i < open.Count; i++) if (best[open[i]] < best[open[pick]]) pick = i;
                string u = open[pick];
                open.RemoveAt(pick);
                if (goalSet.Contains(u) && !startSet.Contains(u)) { goal = u; break; }
                List<string> l;
                if (!fwd.TryGetValue(u, out l)) continue;
                foreach (var v in l)
                {
                    int step = 1;
                    string fromScene = SceneOf(u);
                    string toScene = SceneOf(v);
                    if (toScene != fromScene)
                    {
                        step = EnterCost(toScene, prog);
                        if (step >= 100000) continue;
                    }
                    int next = best[u] + step;
                    int old;
                    if (best.TryGetValue(v, out old) && old <= next) continue;
                    best[v] = next;
                    prev[v] = u;
                    if (!open.Contains(v)) open.Add(v);
                }
            }
            if (goal == null)
            {
                // The logic search can miss a door the transition graph still connects.
                // Walk the doors with the same live requirements before giving up.
                if (FindByTransitions(startScene, targetScene, prog, res)) return res;
                res.Status = "nopath";
                res.Message = "No route with current items.";
                return res;
            }
            var terms = new List<string>();
            for (string c = goal; c != null; c = prev[c]) terms.Add(c);
            terms.Reverse();
            res.Terms = terms;
            foreach (var t in terms)
            {
                string s = SceneOf(t);
                if (res.Scenes.Count == 0 || res.Scenes[res.Scenes.Count - 1] != s) res.Scenes.Add(s);
                if (t == "Can_Stag") res.UsedStag = true;
            }
            if (res.Scenes[0] != startScene) res.Scenes.Insert(0, startScene);
            if (res.Scenes[res.Scenes.Count - 1] != targetScene) res.Scenes.Add(targetScene);
            res.Found = true;
            res.Status = "ok";
            res.Message = res.UsedStag ? "Route found (includes Stagways)." : "Route found.";
            return res;
        }

        private bool FindByTransitions(string startScene, string targetScene, Dictionary<string, double> prog, RouteResult res)
        {
            var prev = new Dictionary<string, string>();
            var queue = new Queue<string>();
            prev[startScene] = null;
            queue.Enqueue(startScene);
            while (queue.Count > 0)
            {
                string scene = queue.Dequeue();
                if (scene == targetScene && scene != startScene) break;
                List<string> terms;
                if (!sceneTrans.TryGetValue(scene, out terms)) continue;
                foreach (var term in terms)
                {
                    string target;
                    if (!trTarget.TryGetValue(term, out target) || string.IsNullOrEmpty(target)) continue;
                    string next = SceneOf(target);
                    if (prev.ContainsKey(next)) continue;
                    if (!TransitionOpen(term, prog)) continue;
                    if (EnterCost(next, prog) >= 100000) continue;
                    prev[next] = scene;
                    queue.Enqueue(next);
                }
            }
            if (!prev.ContainsKey(targetScene) || targetScene == startScene) return false;
            var scenes = new List<string>();
            for (string cursor = targetScene; cursor != null; cursor = prev[cursor]) scenes.Add(cursor);
            scenes.Reverse();
            res.Scenes = scenes;
            res.Found = true;
            res.Status = "ok";
            res.Message = "Route found.";
            return true;
        }

        private bool TransitionOpen(string term, Dictionary<string, double> prog)
        {
            string logic;
            if (!defs.TryGetValue(term, out logic) || string.IsNullOrEmpty(logic)) return true;
            if (logic.Trim() == "NONE") return false;
            bool needsClaw = logic.IndexOf("CLAW", StringComparison.Ordinal) >= 0;
            bool needsWings = logic.IndexOf("WINGS", StringComparison.Ordinal) >= 0;
            bool needsDash = logic.IndexOf("DASH", StringComparison.Ordinal) >= 0 && logic.IndexOf("SUPERDASH", StringComparison.Ordinal) < 0;
            bool needsShade = logic.IndexOf("SHADOWDASH", StringComparison.Ordinal) >= 0;
            bool needsSuper = logic.IndexOf("SUPERDASH", StringComparison.Ordinal) >= 0;
            bool needsAcid = logic.IndexOf("ACID", StringComparison.Ordinal) >= 0;
            bool hasClaw = Get(prog, "LEFTCLAW") > 0 || Get(prog, "RIGHTCLAW") > 0;
            bool hasWings = Get(prog, "WINGS") > 0;
            if (needsShade && Get(prog, "LEFTDASH") < 2) return false;
            if (needsAcid && Get(prog, "ACID") <= 0 && logic.IndexOf("|", StringComparison.Ordinal) < 0) return false;
            if (needsClaw && !hasClaw && !hasWings && logic.IndexOf("|", StringComparison.Ordinal) < 0) return false;
            if (needsWings && !hasWings && !hasClaw && logic.IndexOf("|", StringComparison.Ordinal) < 0) return false;
            if (needsDash && Get(prog, "LEFTDASH") <= 0 && logic.IndexOf("|", StringComparison.Ordinal) < 0) return false;
            if (needsSuper && Get(prog, "LEFTSUPERDASH") <= 0 && logic.IndexOf("|", StringComparison.Ordinal) < 0) return false;
            return true;
        }

        private static readonly string[,] ReqNames = new string[,] {
            {"CREST","City Crest"},{"LEFTDASH","Mothwing Cloak"},{"LEFTCLAW","Mantis Claw"},{"WINGS","Monarch Wings"},
            {"LEFTSUPERDASH","Crystal Heart"},{"ACID","Isma's Tear"},{"QUAKE","Desolate Dive"},{"LEFTDASH2","Shade Cloak"},
            {"LANTERN","Lumafly Lantern"},{"TRAM","Tram Pass"},{"Love_Key","Love Key"},{"King's_Brand","King's Brand"},
            {"SHOPKEY","Shopkeeper's Key"},{"ELEGANT","Elegant Key"},{"SIMPLE","Simple Key"},{"DREAMNAIL","Dream Nail"}
        };

        public string MissingRequirement(string startScene, string targetScene, Dictionary<string, double> prog, HashSet<string> forced)
        {
            var missing = new List<string>();
            for (int i = 0; i < ReqNames.GetLength(0); i++)
            {
                string key = ReqNames[i, 0];
                var p2 = new Dictionary<string, double>(prog);
                if (key == "LEFTDASH2") { if (Get(prog, "LEFTDASH") >= 2) continue; p2["LEFTDASH"] = 2; p2["RIGHTDASH"] = 2; }
                else if (key == "SIMPLE") { p2["SIMPLE"] = Get(prog, "SIMPLE") + 1; }
                else if (key == "QUAKE") { if (Get(prog, "QUAKE") > 0) continue; p2["QUAKE"] = 1; }
                else { if (Get(prog, key) > 0) continue; p2[key] = 1; if (key == "LEFTDASH") p2["RIGHTDASH"] = 1; if (key == "LEFTCLAW") p2["RIGHTCLAW"] = 1; if (key == "LEFTSUPERDASH") p2["RIGHTSUPERDASH"] = 1; if (key == "ACID") p2["SWIM"] = 1; }
                HashSet<string> reach; Dictionary<string, List<string>> deps; Dictionary<string, string> trav;
                Search(StartTerms(startScene), p2, forced, out reach, out deps, out trav);
                foreach (var g in GoalTerms(targetScene)) if (reach.Contains(g)) { missing.Add(ReqNames[i, 1]); break; }
            }
            if (missing.Count > 0) return "No full route with current items — requires " + string.Join(" or ", missing.ToArray()) + ".";
            return "No route found with current progress (a door, lever, or boss may still be in the way).";
        }

        public static Dictionary<string, double> FullAbilityProgress()
        {
            var p = new Dictionary<string, double>();
            p["LEFTDASH"] = 2; p["RIGHTDASH"] = 2;
            p["LEFTCLAW"] = 1; p["RIGHTCLAW"] = 1;
            p["LEFTSUPERDASH"] = 1; p["RIGHTSUPERDASH"] = 1;
            p["WINGS"] = 1; p["ACID"] = 1; p["SWIM"] = 1;
            p["FIREBALL"] = 2; p["QUAKE"] = 2; p["SCREAM"] = 2; p["SPELLS"] = 2;
            p["DREAMNAIL"] = 2;
            p["Cyclone_Slash"] = 1; p["Dash_Slash"] = 1; p["Great_Slash"] = 1;
            p["LEFTSLASH"] = 1; p["RIGHTSLASH"] = 1; p["UPSLASH"] = 1; p["DOWNSLASH"] = 1;
            p["LANTERN"] = 1; p["TRAM"] = 1; p["CREST"] = 1; p["SHOPKEY"] = 1;
            p["SIMPLE"] = 4; p["Love_Key"] = 1; p["King's_Brand"] = 1; p["ELEGANT"] = 1;
            p["DREAMER"] = 3; p["ESSENCE"] = 2400; p["FOCUS"] = 1; p["NONRANDOMELEVATORS"] = 1;
            p["LIFEBLOOD"] = 1; p["FLOWER"] = 1; p["STAG"] = 1;
            p["charm:Kingsoul"] = 1;
            return p;
        }
    }
}
