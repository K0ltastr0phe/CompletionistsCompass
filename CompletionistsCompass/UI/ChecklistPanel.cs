using System.Text;
using Modding;
using UnityEngine;
using UnityEngine.UI;

namespace CompletionistsCompass
{
    internal sealed class ChecklistPanel
    {
        private GameObject _canvas;
        private Text _text;
        private bool _visible;

        public void Ensure()
        {
            if (_canvas != null) return;

            _canvas = CanvasUtil.CreateCanvas(RenderMode.ScreenSpaceOverlay, 100);
            _canvas.name = "CompletionistsCompass Panel";
            UnityEngine.Object.DontDestroyOnLoad(_canvas);

            var panel = CanvasUtil.CreateBasePanel(
                _canvas,
                new CanvasUtil.RectData(new Vector2(460, 620), new Vector2(0, 40), new Vector2(0, 0.5f), new Vector2(0, 0.5f)));
            var image = panel.AddComponent<Image>();
            image.color = new Color(0.05f, 0.06f, 0.08f, 0.82f);

            var textObj = CanvasUtil.CreateTextPanel(
                panel,
                "",
                16,
                TextAnchor.UpperLeft,
                new CanvasUtil.RectData(new Vector2(430, 590), Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)),
                false);
            _text = textObj.GetComponent<Text>();
            _text.horizontalOverflow = HorizontalWrapMode.Wrap;
            _text.verticalOverflow = VerticalWrapMode.Overflow;
            _text.color = new Color(0.93f, 0.94f, 0.96f, 1f);
            _visible = true;
        }

        public void SetVisible(bool visible)
        {
            Ensure();
            _visible = visible && CompassMod.GS.ShowPanel;
            if (_canvas != null) _canvas.SetActive(_visible);
        }

        public bool Visible
        {
            get { return _visible && CompassMod.GS.ShowPanel; }
        }

        public void Refresh()
        {
            Ensure();
            SetVisible(CompassMod.GS.ShowPanel);
            if (_text == null) return;
            _text.text = BuildText();
        }

        public void Destroy()
        {
            if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
            _canvas = null;
            _text = null;
        }

        private static string BuildText()
        {
            var sb = new StringBuilder(1024);
            sb.AppendLine("Completionist's Compass");
            sb.Append("112% route  ·  ");
            sb.Append(CompassState.PercentDone().ToString("0.##"));
            sb.Append("% / 112  ·  ");
            sb.Append(CompassState.StepsDone());
            sb.Append(" / ");
            sb.Append(RouteCatalog.Steps.Count);
            sb.AppendLine(" steps");
            sb.AppendLine();

            var current = RouteCatalog.Get(CompassState.SelectedStep);
            if (current == null)
            {
                sb.AppendLine("Route complete.");
                return sb.ToString();
            }

            sb.Append("Current  ");
            sb.Append(current.Step);
            sb.Append(". ");
            sb.AppendLine(current.Item);
            sb.Append(current.Area);
            sb.Append("  ·  ");
            sb.Append(current.Category);
            if (current.Value > 0)
            {
                sb.Append("  ·  ");
                sb.Append(current.Value.ToString("0.##"));
                sb.Append("%");
            }
            sb.AppendLine();
            if (!string.IsNullOrEmpty(current.Location))
            {
                sb.AppendLine(current.Location);
            }
            if (!string.IsNullOrEmpty(current.Notes))
            {
                sb.Append("Tip: ");
                sb.AppendLine(current.Notes);
            }
            sb.AppendLine();

            var plan = CompassState.CurrentPlan;
            if (plan != null)
            {
                sb.Append("Route from ");
                sb.Append(string.IsNullOrEmpty(plan.StartSource) ? "unknown" : plan.StartSource);
                if (!string.IsNullOrEmpty(plan.StartScene))
                {
                    sb.Append(" (");
                    sb.Append(plan.StartScene);
                    sb.Append(")");
                }
                sb.AppendLine();
                if (plan.Scenes != null && plan.Scenes.Count > 0)
                {
                    int shown = 0;
                    foreach (var scene in plan.Scenes)
                    {
                        if (shown > 0) sb.Append(" → ");
                        sb.Append(scene);
                        shown++;
                        if (shown >= 8 && plan.Scenes.Count > 8)
                        {
                            sb.Append(" → …");
                            break;
                        }
                    }
                    sb.AppendLine();
                }
                if (!string.IsNullOrEmpty(plan.Message))
                {
                    sb.AppendLine(plan.Message);
                }
                sb.AppendLine();
            }

            sb.AppendLine("Next steps");
            int listed = 0;
            bool hideDone = CompassMod.LS.HideDone;
            for (int i = current.Step; i <= RouteCatalog.Steps.Count && listed < 6; i++)
            {
                var step = RouteCatalog.Get(i);
                if (hideDone && CompassState.IsDone(step.Step) && step.Step != current.Step) continue;
                sb.Append(CompassState.IsDone(step.Step) ? "[x] " : "[ ] ");
                sb.Append(step.Step);
                sb.Append(". ");
                sb.AppendLine(step.Item);
                listed++;
            }

            sb.AppendLine();
            sb.Append("F6 panel  F7 done  F8 undo  F9 next  F10 prev  F11 hide done");
            return sb.ToString();
        }
    }
}
