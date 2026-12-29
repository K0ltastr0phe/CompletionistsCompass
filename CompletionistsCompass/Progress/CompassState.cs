using System.Collections.Generic;

namespace CompletionistsCompass
{
    internal static class CompassState
    {
        public static RoutePlan CurrentPlan { get; private set; }
        public static string StatusLine { get; private set; } = "";
        public static int Revision { get; private set; }

        private static readonly HashSet<int> Done = new HashSet<int>();
        private static bool _progressDirty = true;
        private static bool _viewDirty = true;
        private static string _planKey = "";

        public static void OnSaveLoaded()
        {
            CurrentPlan = null;
            StatusLine = "";
            Done.Clear();
            if (CompassMod.LS != null && CompassMod.LS.DoneSteps != null)
            {
                foreach (var step in CompassMod.LS.DoneSteps) Done.Add(step);
            }
            if (CompassMod.LS != null && IsDone(CompassMod.LS.SelectedStep))
            {
                CompassMod.LS.SelectedStep = FirstNotDone();
            }
            _progressDirty = true;
            _viewDirty = true;
            _planKey = "";
            Revision++;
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

        public static void MarkDone(int step, bool manual)
        {
            if (step < 1 || step > RouteCatalog.Steps.Count) return;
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
            if (!CompassMod.GS.AutoCheck || !PlayerDataUtil.Ready) return;
            bool changed = false;
            foreach (var step in RouteCatalog.Steps)
            {
                bool met = StepConditions.IsMet(step);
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
            int first = FirstNotDone();
            if (IsDone(SelectedStep) || SelectedStep < first)
            {
                if (SelectedStep != first)
                {
                    CompassMod.LS.SelectedStep = first;
                    changed = true;
                }
            }
            if (changed) MarkViewDirty();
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
