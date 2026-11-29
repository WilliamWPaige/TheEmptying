using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheEmptying.Presentation.Selection
{
    /// <summary>
    /// R8: one window docked on the right, showing whatever was last
    /// clicked on the map. Built once; its body is rebuilt from the
    /// current ISelectionTarget each time the selection changes.
    /// </summary>
    public sealed class InfoWindowPresenter
    {
        private VisualElement _root;
        private VisualElement _content;

        public bool IsOpen => _root != null && _root.style.display == DisplayStyle.Flex;

        public void Initialize(VisualElement uiRoot, Action onCenterCamera, Action onClose)
        {
            _root = new VisualElement
            {
                style =
                {
                    position = Position.Absolute,
                    top = 0,
                    bottom = 0,
                    right = 0,
                    width = 320,
                    backgroundColor = new Color(0f, 0f, 0f, 0.65f),
                    paddingLeft = 12,
                    paddingRight = 12,
                    paddingTop = 8,
                    paddingBottom = 12,
                    display = DisplayStyle.None
                }
            };

            var headerRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd, marginBottom = 4 } };
            headerRow.Add(new Button(onClose) { text = "X", style = { width = 26, height = 26 } });
            _root.Add(headerRow);

            // R22a: vertical scrolling only - every selection's content is laid out to fit the window's width (wrapping text, no fixed-width row wider than it), and this backs that up so a horizontal scrollbar can never appear even if something someday doesn't.
            var scrollView = new ScrollView(ScrollViewMode.Vertical) { style = { flexGrow = 1 } };
            scrollView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _content = scrollView.contentContainer;
            _root.Add(scrollView);

            _root.Add(new Button(onCenterCamera) { text = "Center camera", style = { marginTop = 8 } });

            uiRoot.Add(_root);
        }

        public void Show(ISelectionTarget target)
        {
            _content.Clear();
            target.BuildContent(_content);
            _root.style.display = DisplayStyle.Flex;
        }

        /// <summary>R10: rebuilds the body in place from the same target, so a live value (a person's action progress, for example) stays current while the window is open. R12: skipped while a field inside (a text field, say) has focus, so rebuilding doesn't interrupt typing.</summary>
        public void Refresh(ISelectionTarget target)
        {
            if (!IsOpen)
            {
                return;
            }

            if (_content.panel?.focusController?.focusedElement is VisualElement focused && _content.Contains(focused))
            {
                return;
            }

            _content.Clear();
            target.BuildContent(_content);
        }

        public void Hide()
        {
            _root.style.display = DisplayStyle.None;
            _content.Clear();
        }
    }
}
