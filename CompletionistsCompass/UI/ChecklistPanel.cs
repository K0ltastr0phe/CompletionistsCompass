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
        private CanvasGroup _group;
        private RectTransform _banner;
        private Text _bannerText;
        private Image _bannerImage;
        private CanvasGroup _bannerGroup;
        private bool _visible;
        private string _side;
        private float _opacity = -1f;
        private float _offset = -1f;
        private bool _mapMode;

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
            _image.color = new Color(0.04f, 0.05f, 0.07f, CompassMod.GS.BackgroundOpacity);
            _image.raycastTarget = false;
            _group = panelGo.AddComponent<CanvasGroup>();
            _group.alpha = CompassMod.GS.PanelOpacity;
            _group.blocksRaycasts = false;
            _group.interactable = false;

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

            var bannerGo = new GameObject("Map Banner");
            bannerGo.transform.SetParent(_canvas.transform, false);
            _banner = bannerGo.AddComponent<RectTransform>();
            _banner.anchorMin = new Vector2(0.5f, 0f);
            _banner.anchorMax = new Vector2(0.5f, 0f);
            _banner.pivot = new Vector2(0.5f, 0f);
            _banner.anchoredPosition = new Vector2(0f, 28f);
            _banner.sizeDelta = new Vector2(720f, 36f);
            _bannerImage = bannerGo.AddComponent<Image>();
            _bannerImage.color = new Color(0.04f, 0.05f, 0.07f, 0.45f);
            _bannerImage.raycastTarget = false;
            _bannerGroup = bannerGo.AddComponent<CanvasGroup>();
            _bannerGroup.blocksRaycasts = false;
            var bannerTextGo = new GameObject("Text");
            bannerTextGo.transform.SetParent(bannerGo.transform, false);
            var bannerTextRt = bannerTextGo.AddComponent<RectTransform>();
            bannerTextRt.anchorMin = Vector2.zero;
            bannerTextRt.anchorMax = Vector2.one;
            bannerTextRt.offsetMin = new Vector2(12f, 4f);
            bannerTextRt.offsetMax = new Vector2(-12f, -4f);
            _bannerText = bannerTextGo.AddComponent<Text>();
            _bannerText.font = CanvasFont();
            _bannerText.fontSize = 16;
            _bannerText.alignment = TextAnchor.MiddleCenter;
            _bannerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _bannerText.verticalOverflow = VerticalWrapMode.Truncate;
            _bannerText.color = new Color(0.95f, 0.95f, 0.93f, 1f);
            _bannerText.raycastTarget = false;
            var bannerOutline = bannerTextGo.AddComponent<Outline>();
            bannerOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            bannerOutline.effectDistance = new Vector2(1f, -1f);
            bannerGo.SetActive(false);

            ApplySide(CompassMod.GS.PanelSide);
            _visible = true;
        }

        public void SetVisible(bool visible)
        {
            Ensure();
            _visible = visible && CompassMod.GS.ShowPanel;
            if (_canvas != null) _canvas.SetActive(_visible);
            ApplyMapMode();
        }

        public void Refresh()
        {
            Ensure();
            ApplySide(CompassMod.GS.PanelSide);
            ApplyLook();
            ApplyMapMode();
            if (_text == null) return;
            _text.text = BuildText();
            if (_bannerText != null) _bannerText.text = BannerText();
        }

        public void Destroy()
        {
            if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
            _canvas = null;
            _panel = null;
            _text = null;
            _banner = null;
            _bannerText = null;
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
            _image.color = new Color(0.04f, 0.05f, 0.07f, CompassMod.GS.BackgroundOpacity);
            if (_group != null) _group.alpha = Mathf.Clamp(CompassMod.GS.PanelOpacity, 0.20f, 1f);
            if (_bannerGroup != null) _bannerGroup.alpha = Mathf.Clamp(CompassMod.GS.PanelOpacity, 0.20f, 1f);
        }

        private void ApplyMapMode()
        {
            _mapMode = MapOverlay.IsOpen && !CompassMod.GS.ShowChecklistOnMap;
            if (_panel != null) _panel.gameObject.SetActive(!_mapMode);
            if (_banner != null) _banner.gameObject.SetActive(_mapMode && _visible);
        }

        private static string BannerText()
        {
            if (!string.IsNullOrEmpty(CompassState.Notice) && Time.unscaledTime < CompassState.NoticeUntil)
            {
                return CompassState.Notice;
            }
            var current = RouteCatalog.Get(CompassState.SelectedStep);
            if (current == null) return "Route complete.";
            return current.Step + ". " + current.Item + "  ·  " + current.Area;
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
            if (!string.IsNullOrEmpty(CompassState.Notice) && Time.unscaledTime < CompassState.NoticeUntil)
            {
                sb.AppendLine(CompassState.Notice);
                sb.AppendLine();
            }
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
            sb.Append(current.Item);
            if (CompassState.SaveDisagrees(current.Step)) sb.Append("  ·  manual (save disagrees)");
            sb.AppendLine();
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
                sb.Append(step.Item);
                if (CompassState.SaveDisagrees(step.Step)) sb.Append("  ·  manual (save disagrees)");
                sb.AppendLine();
                listed++;
            }

            sb.AppendLine();
            sb.Append("F6 panel  F7 done  F8 undo  PgUp next  PgDn prev  F12 sync");
            sb.AppendLine();
            sb.Append("If the save disagrees, press F7 twice to keep the check.");
            return sb.ToString();
        }
    }
}
