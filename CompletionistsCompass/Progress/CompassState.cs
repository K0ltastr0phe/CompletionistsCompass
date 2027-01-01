using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal static class CompassState
    {
        public static RoutePlan CurrentPlan { get; private set; }
        public static string StatusLine { get; private set; } = "";
        public static string Notice { get; private set; } = "";
        public static float NoticeUntil { get; private set; }
        public static int Revision { get; private set; }

        private static readonly HashSet<int> Done = new HashSet<int>();
        private static bool _progressDirty = true;
        private static bool _viewDirty = true;
        private static string _planKey = "";
        private static bool _loadSyncPending;
        private static int _trustStep;
        private static float _trustUntil;

        public static void OnSaveLoaded()
        {
            CurrentPlan = null;
            StatusLine = "";
            Done.Clear();
            MigrateProgress();
            if (CompassMod.LS != null && CompassMod.LS.DoneSteps != null)
            {
                foreach (var step in CompassMod.LS.DoneSteps) Done.Add(step);
            }
            if (CompassMod.LS != null)
            {
                CompassMod.LS.SelectedStep = FirstNotDone();
            }
            _progressDirty = true;
            _viewDirty = true;
            _planKey = "";
            _loadSyncPending = true;
            Revision++;
        }

        public static void TryLoadSync()
        {
            if (!_loadSyncPending) return;
            if (!PlayerDataUtil.Ready || RouteCatalog.Steps == null || RouteCatalog.Steps.Count == 0) return;
            ClearAgreedManualDone();
            if (CompassMod.LS != null && CompassMod.LS.SaveSyncVersion >= 5)
            {
                _loadSyncPending = false;
                return;
            }
            int checkedCount;
            int uncheckedCount;
            ApplySaveSync(out checkedCount, out uncheckedCount);
            if (CompassMod.LS != null) CompassMod.LS.SaveSyncVersion = 5;
            _loadSyncPending = false;
            LogSync("load", checkedCount, uncheckedCount);
            ShowNotice("Synced: " + checkedCount + " checked, " + uncheckedCount + " unchecked");
        }

        private static void MigrateProgress()
        {
            var ls = CompassMod.LS;
            if (ls == null || RouteCatalog.Steps == null || RouteCatalog.Steps.Count == 0) return;
            if (ls.ProgressSchema >= 2 && ls.DoneIds != null && ls.DoneIds.Count > 0)
            {
                ApplyIds(ls.DoneIds, ls.DoneSteps);
                ApplyIds(ls.ManualDoneIds, ls.ManualDone);
                ApplyIds(ls.SuppressedAutoIds, ls.SuppressedAuto);
                ls.SelectedStep = StepForId(ls.SelectedStepId, ls.SelectedStep);
                return;
            }

            // 0.1.14 stored progress by step number. Those numbers are the rNNN ids.
            ls.DoneIds = IdsFromLegacy(ls.DoneSteps);
            ls.ManualDoneIds = IdsFromLegacy(ls.ManualDone);
            ls.SuppressedAutoIds = IdsFromLegacy(ls.SuppressedAuto);
            ls.SelectedStepId = LegacyId(ls.SelectedStep);
            ApplyIds(ls.DoneIds, ls.DoneSteps);
            ApplyIds(ls.ManualDoneIds, ls.ManualDone);
            ApplyIds(ls.SuppressedAutoIds, ls.SuppressedAuto);
            ls.SelectedStep = StepForId(ls.SelectedStepId, ls.SelectedStep);
            ls.ProgressSchema = 2;
        }

        private static List<string> IdsFromLegacy(List<int> numbers)
        {
            var ids = new List<string>();
            if (numbers == null) return ids;
            foreach (var n in numbers)
            {
                string id = LegacyId(n);
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        private static string LegacyId(int oldStep)
        {
            if (oldStep < 1 || oldStep > 190) return "";
            return "r" + oldStep.ToString("000");
        }

        private static void ApplyIds(List<string> ids, List<int> numbers)
        {
            if (ids == null || numbers == null) return;
            numbers.Clear();
            foreach (var id in ids)
            {
                int step = StepForId(id, 0);
                if (step > 0 && !numbers.Contains(step)) numbers.Add(step);
            }
        }

        private static int StepForId(string id, int fallback)
        {
            if (string.IsNullOrEmpty(id) || RouteCatalog.Steps == null) return fallback;
            foreach (var step in RouteCatalog.Steps)
            {
                if (step.Id == id) return step.Step;
            }
            return fallback;
        }

        public static void RememberProgressIds()
        {
            var ls = CompassMod.LS;
            if (ls == null || RouteCatalog.Steps == null) return;
            ls.DoneIds = IdsFromCurrent(ls.DoneSteps);
            ls.ManualDoneIds = IdsFromCurrent(ls.ManualDone);
            ls.SuppressedAutoIds = IdsFromCurrent(ls.SuppressedAuto);
            var selected = RouteCatalog.Get(ls.SelectedStep);
            ls.SelectedStepId = selected != null ? selected.Id : "";
            ls.ProgressSchema = 2;
        }

        private static List<string> IdsFromCurrent(List<int> numbers)
        {
            var ids = new List<string>();
            if (numbers == null) return ids;
            foreach (var n in numbers)
            {
                var step = RouteCatalog.Get(n);
                if (step != null && !string.IsNullOrEmpty(step.Id) && !ids.Contains(step.Id)) ids.Add(step.Id);
            }
            return ids;
        }

        public static void NoteGrubCollected(int before, int after)
        {
            if (after <= before || CompassMod.LS == null) return;
            string scene = "";
            try
            {
                if (GameManager.instance != null) scene = GameManager.instance.sceneName ?? "";
            }
            catch
            {
            }
            if (RouteCatalog.CanonicalScene(scene) != "Ruins2_11" && scene != "Ruins2_11") return;
            int freed = CompassMod.LS.TowerGrubsFreed + (after - before);
            if (freed > 3) freed = 3;
            CompassMod.LS.TowerGrubsFreed = freed;
        }

        public static void MarkProgressDirty()
        {
            _progressDirty = true;
        }

        public static void MarkViewDirty()
        {
            _viewDirty = true;
            Revision++;
        }

        public static bool NeedsRefresh
        {
            get { return _progressDirty || _viewDirty; }
        }

        public static bool IsDone(int step)
        {
            return Done.Contains(step);
        }

        public static int FirstNotDone()
        {
            foreach (var step in RouteCatalog.Steps)
            {
                if (!IsDone(step.Step)) return step.Step;
            }
            return RouteCatalog.Steps.Count;
        }

        private static bool _holdSelection;

        public static int SelectedStep
        {
            get
            {
                int selected = CompassMod.LS.SelectedStep;
                if (selected < 1) selected = 1;
                if (selected > RouteCatalog.Steps.Count) selected = RouteCatalog.Steps.Count;
                return selected;
            }
            set
            {
                if (CompassMod.LS.SelectedStep == value) return;
                CompassMod.LS.SelectedStep = value;
                MarkViewDirty();
            }
        }

        public static void ForceSelect(int step)
        {
            if (step < 1) step = 1;
            if (step > RouteCatalog.Steps.Count) step = RouteCatalog.Steps.Count;
            _holdSelection = true;
            CompassMod.LS.SelectedStep = step;
            _planKey = "";
            MarkViewDirty();
        }

        public static void FollowRoute()
        {
            _holdSelection = false;
            if (CompassMod.LS != null) CompassMod.LS.SelectedStep = FirstNotDone();
            _planKey = "";
            MarkViewDirty();
        }

        public static void ShowNotice(string text)
        {
            Notice = text ?? "";
            NoticeUntil = UnityEngine.Time.unscaledTime + 3.5f;
            MarkViewDirty();
        }

        public static void SyncFromSave()
        {
            if (!PlayerDataUtil.Ready)
            {
                ShowNotice("Save is not loaded yet.");
                if (CompassMod.Instance != null) CompassMod.Instance.Log("Save sync skipped: save data is not ready.");
                return;
            }
            int checkedCount;
            int uncheckedCount;
            ApplySaveSync(out checkedCount, out uncheckedCount);
            if (CompassMod.LS != null) CompassMod.LS.SaveSyncVersion = 5;
            _loadSyncPending = false;
            LogSync("manual", checkedCount, uncheckedCount);
            ShowNotice("Synced: " + checkedCount + " checked, " + uncheckedCount + " unchecked");
        }

        private static void LogSync(string reason, int checkedCount, int uncheckedCount)
        {
            if (CompassMod.Instance == null) return;
            CompassMod.Instance.Log("Save sync (" + reason + "): " + checkedCount + " checked, " + uncheckedCount + " unchecked");
        }

        private static void ApplySaveSync(out int checkedCount, out int uncheckedCount)
        {
            checkedCount = 0;
            uncheckedCount = 0;
            foreach (var step in RouteCatalog.Steps)
            {
                if (!StepConditions.HasSaveCondition(step)) continue;
                bool met = StepConditions.IsMet(step);
                bool done = IsDone(step.Step);
                if (met && !done)
                {
                    SetDone(step.Step, true);
                    checkedCount++;
                }
                else if (!met && done && !IsTrusted(step.Step))
                {
                    SetDone(step.Step, false);
                    uncheckedCount++;
                }
                CompassMod.LS.SuppressedAuto.Remove(step.Step);
                if (!met && !IsTrusted(step.Step)) CompassMod.LS.ManualDone.Remove(step.Step);
            }
            if (checkedCount > 0 || uncheckedCount > 0)
            {
                CompassMod.LS.SelectedStep = FirstNotDone();
            }
            else
            {
                SnapBackIfEarlierStepOpen();
            }
            MarkProgressDirty();
            MarkViewDirty();
        }

        private static void SnapBackIfEarlierStepOpen()
        {
            int first = FirstNotDone();
            if (_holdSelection) return;
            if (CompassMod.LS != null && (IsDone(SelectedStep) || SelectedStep > first))
            {
                CompassMod.LS.SelectedStep = first;
            }
        }

        private static void SetDone(int step, bool done)
        {
            if (done)
            {
                Done.Add(step);
                if (!CompassMod.LS.DoneSteps.Contains(step)) CompassMod.LS.DoneSteps.Add(step);
            }
            else
            {
                Done.Remove(step);
                CompassMod.LS.DoneSteps.Remove(step);
                CompassMod.LS.ManualDone.Remove(step);
            }
        }

        public static void MarkDone(int step, bool manual)
        {
            if (step < 1 || step > RouteCatalog.Steps.Count) return;
            var routeStep = RouteCatalog.Get(step);
            if (manual && CompassMod.GS.KeepMatchedToSave && StepConditions.HasSaveCondition(routeStep) && PlayerDataUtil.Ready && !StepConditions.IsMet(routeStep))
            {
                bool confirmed = _trustStep == step && UnityEngine.Time.unscaledTime <= _trustUntil;
                if (!confirmed)
                {
                    _trustStep = step;
                    _trustUntil = UnityEngine.Time.unscaledTime + 3f;
                    ShowNotice("Save disagrees. Press done again to keep this check.");
                    return;
                }
                _trustStep = 0;
                ShowNotice("Kept as manual (save disagrees)");
            }
            if (Done.Add(step) && !CompassMod.LS.DoneSteps.Contains(step))
            {
                CompassMod.LS.DoneSteps.Add(step);
            }
            if (manual && !CompassMod.LS.ManualDone.Contains(step))
            {
                CompassMod.LS.ManualDone.Add(step);
            }
            CompassMod.LS.SuppressedAuto.Remove(step);
            if (SelectedStep == step)
            {
                SelectedStep = FirstNotDone();
            }
            MarkViewDirty();
        }

        public static void Undo(int step)
        {
            if (step < 1 || step > RouteCatalog.Steps.Count) return;
            Done.Remove(step);
            CompassMod.LS.DoneSteps.Remove(step);
            CompassMod.LS.ManualDone.Remove(step);
            if (!CompassMod.LS.SuppressedAuto.Contains(step))
            {
                CompassMod.LS.SuppressedAuto.Add(step);
            }
            SelectedStep = step;
            MarkViewDirty();
        }

        public static void NextNotDone()
        {
            int first = FirstNotDone();
            int current = SelectedStep;
            if (current < first)
            {
                SelectedStep = first;
                return;
            }
            for (int i = current + 1; i <= RouteCatalog.Steps.Count; i++)
            {
                if (!IsDone(i))
                {
                    SelectedStep = i;
                    return;
                }
            }
            SelectedStep = first;
        }

        public static void PrevNotDone()
        {
            int current = SelectedStep;
            for (int i = current - 1; i >= 1; i--)
            {
                if (!IsDone(i))
                {
                    SelectedStep = i;
                    return;
                }
            }
        }

        public static void AutoCheck()
        {
            if (!PlayerDataUtil.Ready) return;
            TryLoadSync();
            if (_loadSyncPending) return;
            int firstBefore = FirstNotDone();
            if (!CompassMod.GS.AutoCheck && !CompassMod.GS.KeepMatchedToSave) return;
            bool changed = false;
            bool revertedManual = false;
            foreach (var step in RouteCatalog.Steps)
            {
                bool detectable = StepConditions.HasSaveCondition(step);
                bool met = detectable && StepConditions.IsMet(step);
                if (CompassMod.GS.KeepMatchedToSave && detectable)
                {
                    bool done = IsDone(step.Step);
                    if (met && !done)
                    {
                        SetDone(step.Step, true);
                        changed = true;
                    }
                    else if (!met && done && !IsTrusted(step.Step))
                    {
                        SetDone(step.Step, false);
                        changed = true;
                        revertedManual = true;
                    }
                    CompassMod.LS.SuppressedAuto.Remove(step.Step);
                    continue;
                }
                if (!CompassMod.GS.AutoCheck) continue;
                if (!met)
                {
                    CompassMod.LS.SuppressedAuto.Remove(step.Step);
                    continue;
                }
                if (CompassMod.LS.SuppressedAuto.Contains(step.Step)) continue;
                if (Done.Add(step.Step))
                {
                    if (!CompassMod.LS.DoneSteps.Contains(step.Step))
                    {
                        CompassMod.LS.DoneSteps.Add(step.Step);
                    }
                    changed = true;
                }
            }
            if (revertedManual) ShowNotice("Not done in save yet");
            int first = FirstNotDone();
            if (!_holdSelection && (first < firstBefore || IsDone(SelectedStep) || SelectedStep < first))
            {
                if (SelectedStep != first)
                {
                    CompassMod.LS.SelectedStep = first;
                    changed = true;
                }
            }
            if (changed) MarkViewDirty();
        }

        public static void ClearAgreedManualDone()
        {
            var ls = CompassMod.LS;
            if (ls == null || !PlayerDataUtil.Ready || RouteCatalog.Steps == null) return;
            if (ls.ManualDoneIds == null) ls.ManualDoneIds = new List<string>();
            bool changed = false;
            for (int i = ls.ManualDoneIds.Count - 1; i >= 0; i--)
            {
                string id = ls.ManualDoneIds[i];
                RouteStep step = null;
                foreach (var candidate in RouteCatalog.Steps)
                {
                    if (candidate.Id == id) { step = candidate; break; }
                }
                if (step == null || !StepConditions.HasSaveCondition(step) || !StepConditions.IsMet(step)) continue;
                ls.ManualDoneIds.RemoveAt(i);
                ls.ManualDone.Remove(step.Step);
                changed = true;
            }
            if (changed) MarkViewDirty();
        }

        public static bool SaveDisagrees(int step)
        {
            if (!IsTrusted(step) || !PlayerDataUtil.Ready) return false;
            var routeStep = RouteCatalog.Get(step);
            return routeStep != null && StepConditions.HasSaveCondition(routeStep) && !StepConditions.IsMet(routeStep);
        }

        private static bool IsTrusted(int step)
        {
            return CompassMod.LS != null && CompassMod.LS.ManualDone != null && CompassMod.LS.ManualDone.Contains(step);
        }

        public static double PercentDone()
        {
            double pct = 0;
            foreach (var step in RouteCatalog.Steps)
            {
                if (IsDone(step.Step)) pct += step.Value;
            }
            return pct;
        }

        public static int StepsDone()
        {
            int n = 0;
            foreach (var step in Done)
            {
                if (step >= 1 && step <= RouteCatalog.Steps.Count) n++;
            }
            return n;
        }

        public static void RefreshIfNeeded(bool forceAutoCheck)
        {
            if (_progressDirty || forceAutoCheck)
            {
                AutoCheck();
                _progressDirty = false;
                _viewDirty = true;
            }

            var target = RouteCatalog.Get(SelectedStep);
            var start = PlayerLocator.ResolveStartScene();
            string key = (start.Scene ?? "") + "|" + (target == null ? "" : target.Scene) + "|" + SelectedStep + "|" + RouteEngineHost.ProgressSignature();
            if (key != _planKey || CurrentPlan == null)
            {
                if (target == null)
                {
                    CurrentPlan = null;
                    StatusLine = "No current step.";
                }
                else
                {
                    CurrentPlan = RouteEngineHost.Plan(start.Scene, target.Scene, start.Source);
                    StatusLine = CurrentPlan != null ? CurrentPlan.Message : "";
                }
                _planKey = key;
                _viewDirty = true;
                Revision++;
            }
            else
            {
                _viewDirty = false;
            }
        }
    }

    internal sealed class RoutePlan
    {
        public bool Found;
        public bool Partial;
        public string Status;
        public string Message;
        public string StartScene;
        public string StartSource;
        public string TargetScene;
        public List<string> Scenes = new List<string>();
        public List<string> Terms = new List<string>();
    }
}
