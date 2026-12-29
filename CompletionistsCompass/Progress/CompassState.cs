using System.Collections.Generic;
using System.Linq;

namespace CompletionistsCompass
{
    internal static class CompassState
    {
        public static RoutePlan CurrentPlan { get; private set; }
        public static string StatusLine { get; private set; } = "";

        public static void OnSaveLoaded()
        {
            CurrentPlan = null;
            StatusLine = "";
        }

        public static bool IsDone(int step)
        {
            return CompassMod.LS.DoneSteps.Contains(step);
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
                CompassMod.LS.SelectedStep = value;
            }
        }

        public static void MarkDone(int step, bool manual)
        {
            if (step < 1 || step > RouteCatalog.Steps.Count) return;
            if (!CompassMod.LS.DoneSteps.Contains(step))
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
        }

        public static void Undo(int step)
        {
            if (step < 1 || step > RouteCatalog.Steps.Count) return;
            CompassMod.LS.DoneSteps.Remove(step);
            CompassMod.LS.ManualDone.Remove(step);
            if (!CompassMod.LS.SuppressedAuto.Contains(step))
            {
                CompassMod.LS.SuppressedAuto.Add(step);
            }
            SelectedStep = step;
        }

        public static void NextNotDone()
        {
            int first = FirstNotDone();
            int current = SelectedStep;
            // Never skip ahead of the earliest unfinished step.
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
            foreach (var step in RouteCatalog.Steps)
            {
                bool met = StepConditions.IsMet(step);
                if (!met)
                {
                    CompassMod.LS.SuppressedAuto.Remove(step.Step);
                    continue;
                }
                if (CompassMod.LS.SuppressedAuto.Contains(step.Step)) continue;
                if (!CompassMod.LS.DoneSteps.Contains(step.Step))
                {
                    CompassMod.LS.DoneSteps.Add(step.Step);
                }
            }
            if (IsDone(SelectedStep))
            {
                SelectedStep = FirstNotDone();
            }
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
            return CompassMod.LS.DoneSteps.Count(s => s >= 1 && s <= RouteCatalog.Steps.Count);
        }

        public static void RefreshPlan()
        {
            var target = RouteCatalog.Get(SelectedStep);
            if (target == null)
            {
                CurrentPlan = null;
                StatusLine = "No current step.";
                return;
            }

            var start = PlayerLocator.ResolveStartScene();
            CurrentPlan = RouteEngineHost.Plan(start.Scene, target.Scene, start.Source);
            StatusLine = CurrentPlan != null ? CurrentPlan.Message : "";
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
    }
}
