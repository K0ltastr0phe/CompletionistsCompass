using UnityEngine;
using UnityEngine.SceneManagement;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace CompletionistsCompass
{
    internal sealed class CompassBehaviour : MonoBehaviour
    {
        private readonly ChecklistPanel _panel = new ChecklistPanel();
        private bool _panelVisible = true;
        private string _lastScene;
        private float _nextFallbackCheck;
        private int _drawnRevision = -1;
        private bool _drawnVisible;
        private string _drawnSide;
        private float _drawnOpacity = -1f;
        private float _drawnOffset = -1f;

        private void Awake()
        {
            UnitySceneManager.activeSceneChanged += OnSceneChanged;
            _panelVisible = CompassMod.GS.ShowPanel;
            CompassState.MarkProgressDirty();
        }

        private void OnDestroy()
        {
            UnitySceneManager.activeSceneChanged -= OnSceneChanged;
            _panel.Destroy();
        }

        private void OnSceneChanged(Scene previous, Scene current)
        {
            PlayerLocator.NoteScene(current.name);
            PlayerLocator.NoteBench();
            CompassState.MarkProgressDirty();
            MapOverlay.SetMapOpen(false);
        }

        private void Update()
        {
            try
            {
                HandleInput();

                string scene = _lastScene;
                if (GameManager.instance != null && !string.IsNullOrEmpty(GameManager.instance.sceneName))
                {
                    scene = GameManager.instance.sceneName;
                }
                bool menu = scene == "Menu_Title" || scene == "Pre_Menu_Intro" || scene == "Quit_To_Menu";
                if (menu)
                {
                    _panel.SetVisible(false);
                    MapOverlay.SetMapOpen(false);
                    return;
                }

                if (scene != _lastScene)
                {
                    _lastScene = scene;
                    PlayerLocator.NoteScene(scene);
                    CompassState.MarkViewDirty();
                }

                bool fallback = Time.unscaledTime >= _nextFallbackCheck;
                if (fallback) _nextFallbackCheck = Time.unscaledTime + 2f;

                if (CompassState.NeedsRefresh || fallback)
                {
                    CompassState.RefreshIfNeeded(fallback);
                }

                bool visible = _panelVisible && CompassMod.GS.ShowPanel;
                string side = CompassMod.GS.PanelSide ?? "Left";
                float opacity = CompassMod.GS.PanelOpacity;
                float offset = CompassMod.GS.PanelOffset;
                if (_drawnRevision != CompassState.Revision || _drawnVisible != visible || _drawnSide != side
                    || _drawnOpacity != opacity || _drawnOffset != offset)
                {
                    _panel.Refresh();
                    _panel.SetVisible(visible);
                    _drawnRevision = CompassState.Revision;
                    _drawnVisible = visible;
                    _drawnSide = side;
                    _drawnOpacity = opacity;
                    _drawnOffset = offset;
                }

                MapOverlay.Refresh();
            }
            catch (System.Exception e)
            {
                if (CompassMod.Instance != null) CompassMod.Instance.LogError(e);
            }
        }

        private void HandleInput()
        {
            var binds = CompassMod.GS.Keybinds;
            if (binds == null) return;

            if (binds.TogglePanel.WasPressed)
            {
                _panelVisible = !_panelVisible;
            }
            if (binds.ToggleHideDone.WasPressed)
            {
                CompassMod.LS.HideDone = !CompassMod.LS.HideDone;
                CompassState.MarkViewDirty();
            }
            if (binds.MarkDone.WasPressed)
            {
                CompassState.MarkDone(CompassState.SelectedStep, true);
            }
            if (binds.UndoDone.WasPressed)
            {
                CompassState.Undo(CompassState.SelectedStep);
            }
            if (binds.NextStep.WasPressed)
            {
                CompassState.NextNotDone();
            }
            if (binds.PrevStep.WasPressed)
            {
                CompassState.PrevNotDone();
            }
        }
    }
}
