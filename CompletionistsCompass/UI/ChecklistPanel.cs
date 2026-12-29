using System.Text;
using Modding;
using UnityEngine;
using UnityEngine.UI;

namespace CompletionistsCompass
{
    internal sealed class ChecklistPanel
    {
        private GameObject _canvas;
        private RectTransform _panel;
        private Text _text;
        private Image _image;
        private bool _visible;
        private string _side;
        private float _opacity = -1f;
        private float _offset = -1f;

        public void Ensure()
        {
            if (_canvas != null) return;

            _canvas = new GameObject("CompletionistsCompass Panel");
            UnityEngine.Object.DontDestroyOnLoad(_canvas);
            var canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = _canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            _canvas.AddComponent<GraphicRaycaster>();

            var panelGo = new GameObject("Panel");
            panelGo.transform.SetParent(_canvas.transform, false);
            _panel = panelGo.AddComponent<RectTransform>();
            _image = panelGo.AddComponent<Image>();
            _image.color = new Color(0.04f, 0.05f, 0.07f, CompassMod.GS.PanelOpacity);
            _image.raycastTarget = false;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(panelGo.transform, false);
            var textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(12f, 10f);
            textRt.offsetMax = new Vector2(-12f, -10f);
            _text = textGo.AddComponent<Text>();
            _text.font = CanvasFont();
            _text.fontSize = 15;
            _text.alignment = TextAnchor.UpperLeft;
            _text.horizontalOverflow = HorizontalWrapMode.Wrap;
            _text.verticalOverflow = VerticalWrapMode.Truncate;
            _text.color = new Color(0.95f, 0.95f, 0.93f, 1f);
            _text.raycastTarget = false;
            _text.supportRichText = false;
            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1f, -1f);

            ApplySide(CompassMod.GS.PanelSide);
            _visible = true;
        }

        public void SetVisible(bool visible)
        {
            Ensure();
            _visible = visible && CompassMod.GS.ShowPanel;
            if (_canvas != null) _canvas.SetActive(_visible);
        }

        public void Refresh()
        {
            Ensure();
            ApplySide(CompassMod.GS.PanelSide);
            ApplyLook();
            if (_text == null) return;
            _text.text = BuildText();
        }

        public void Destroy()
        {
            if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
            _canvas = null;
            _panel = null;
            _text = null;
        }

        private void ApplySide(string side)
        {
            if (_panel == null) return;
            bool right = string.Equals(side, "Right", System.StringComparison.OrdinalIgnoreCase);
            _side = right ? "Right" : "Left";
            float width = 390f;
            float height = 430f;
            float pad = 18f;
            float top = -1080f * Mathf.Clamp(CompassMod.GS.PanelOffset, 0.12f, 0.60f);
            _offset = CompassMod.GS.PanelOffset;
            if (right)
            {
                _panel.anchorMin = new Vector2(1f, 1f);
                _panel.anchorMax = new Vector2(1f, 1f);
                _panel.pivot = new Vector2(1f, 1f);
                _panel.anchoredPosition = new Vector2(-pad, top);
            }
            else
            {
                _panel.anchorMin = new Vector2(0f, 1f);
                _panel.anchorMax = new Vector2(0f, 1f);
                _panel.pivot = new Vector2(0f, 1f);
                _panel.anchoredPosition = new Vector2(pad, top);
            }
            _panel.sizeDelta = new Vector2(width, height);
        }

        private void ApplyLook()
        {
            if (_image == null) return;
            _opacity = CompassMod.GS.PanelOpacity;
            _image.color = new Color(0.04f, 0.05f, 0.07f, _opacity);
        }

        private static Font CanvasFont()
        {
            try
            {
                if (CanvasUtil.TrajanNormal != null) return CanvasUtil.TrajanNormal;
            }
            catch
            {
            }
            return Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private static string BuildText()
        {
            var sb = new StringBuilder(768);
            sb.AppendLine("Completionist's Compass");
            sb.Append(CompassState.PercentDone().ToString("0.##"));
            sb.Append("% / 112   ");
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

            sb.Append(current.Step);
            sb.Append(". ");
            sb.AppendLine(current.Item);
            sb.Append(current.Area);
            sb.Append(" · ");
            sb.Append(current.Category);
            if (current.Value > 0)
            {
                sb.Append(" · ");
                sb.Append(current.Value.ToString("0.##"));
                sb.Append("%");
            }
            sb.AppendLine();
            if (!string.IsNullOrEmpty(current.Location))
            {
                sb.AppendLine(current.Location);
            }
            sb.AppendLine();

            var plan = CompassState.CurrentPlan;
            if (plan != null)
            {
                sb.Append("From ");
                sb.AppendLine(RouteCatalog.FriendlyScene(plan.StartScene));
                if (plan.Scenes != null && plan.Scenes.Count > 0)
                {
                    int shown = 0;
                    foreach (var scene in plan.Scenes)
                    {
                        if (shown > 0) sb.Append(" → ");
                        sb.Append(RouteCatalog.FriendlyScene(scene));
                        shown++;
                        if (shown >= 5 && plan.Scenes.Count > 5)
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

            sb.AppendLine("Up next");
            int listed = 0;
            bool hideDone = CompassMod.LS.HideDone;
            for (int i = current.Step; i <= RouteCatalog.Steps.Count && listed < 4; i++)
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
            sb.Append("F6 panel  F7 done  F8 undo  F9 next  PgDn prev");
            return sb.ToString();
        }
    }
}
