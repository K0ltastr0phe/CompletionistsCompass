using UnityEngine;
using UnityEngine.SceneManagement;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace CompletionistsCompass
{
    internal sealed class CompassBehaviour : MonoBehaviour
    {
        private readonly ChecklistPanel _panel = new ChecklistPanel();
        private float _nextTick;
        private bool _panelVisible = true;
        private string _lastScene;

        private void Awake()
        {
            UnitySceneManager.activeSceneChanged += OnSceneChanged;
            _panelVisible = CompassMod.GS.ShowPanel;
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
        }

        private void Update()
        {
            try
            {
                HandleInput();

                string scene = UnitySceneManager.GetActiveScene().name;
                bool menu = scene == "Menu_Title" || scene == "Pre_Menu_Intro" || scene == "Quit_To_Menu";
                if (menu)
                {
                    _panel.SetVisible(false);
                    return;
                }

                if (scene != _lastScene)
                {
                    _lastScene = scene;
                    PlayerLocator.NoteScene(scene);
                }

                if (Time.unscaledTime >= _nextTick)
                {
                    _nextTick = Time.unscaledTime + 0.35f;
                    CompassState.AutoCheck();
                    CompassState.RefreshPlan();
                    MapOverlay.Refresh();
                    _panel.Refresh();
                    _panel.SetVisible(_panelVisible && CompassMod.GS.ShowPanel);
                }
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
