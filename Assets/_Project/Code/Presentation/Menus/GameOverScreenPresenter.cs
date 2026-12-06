using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TheEmptying.Presentation.Menus
{
    /// <summary>
    /// R27: shown full-screen the moment crown debt reaches the game-over
    /// setting - "the treasury is empty and your people have left." Main
    /// menu works; Load stays disabled, same as the Main Menu's own Load
    /// button (no save-picker UI exists yet anywhere in the game). The
    /// simulation is paused by the caller before this is shown; nothing
    /// here ever closes it again.
    /// </summary>
    public static class GameOverScreenPresenter
    {
        private const string MainMenuSceneName = "MainMenu";

        public static VisualElement Show(VisualElement uiRoot)
        {
            var root = new VisualElement
            {
                style =
                {
                    flexGrow = 1,
                    position = Position.Absolute,
                    left = 0,
                    right = 0,
                    top = 0,
                    bottom = 0,
                    justifyContent = Justify.Center,
                    alignItems = Align.Center,
                    backgroundColor = new Color(0f, 0f, 0f, 0.85f)
                }
            };

            var panel = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Column,
                    alignItems = Align.Center,
                    paddingLeft = 32,
                    paddingRight = 32,
                    paddingTop = 24,
                    paddingBottom = 24,
                    backgroundColor = new Color(0f, 0f, 0f, 0.6f)
                }
            };

            panel.Add(new Label("The treasury is empty and your people have left.")
            {
                style = { color = Color.white, fontSize = 20, unityFontStyleAndWeight = FontStyle.Bold, whiteSpace = WhiteSpace.Normal, maxWidth = 360, marginBottom = 20 }
            });

            panel.Add(BuildButton("Main menu", () => SceneManager.LoadScene(MainMenuSceneName), enabled: true));

            Button loadButton = BuildButton("Load", null, enabled: false);
            panel.Add(loadButton);

            root.Add(panel);
            uiRoot.Add(root);
            return root;
        }

        private static Button BuildButton(string text, Action onClick, bool enabled)
        {
            var button = new Button(onClick) { text = text, style = { width = 200, height = 36, marginBottom = 8 } };
            button.SetEnabled(enabled);
            return button;
        }
    }
}
