using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private Toggle _logsAutoScrollToggle;
        private ScrollView _logsScrollView;

        private void BuildLogsTab(VisualElement parent)
        {
            var controls = RemoteControlWindowChrome.CreateSectionCard(
                "Logs",
                "Use this tab for raw event traces. It stays separate from dashboard/build so routine operation remains uncluttered.",
                out _,
                out _);
            var controlRow = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                },
            };
            _logsAutoScrollToggle = new Toggle("Auto Scroll")
            {
                value = _controller.AutoScrollLogs,
            };
            _logsAutoScrollToggle.RegisterValueChangedCallback(evt => _controller.AutoScrollLogs = evt.newValue);
            controlRow.Add(_logsAutoScrollToggle);
            controlRow.Add(RemoteControlWindowChrome.CreateActionButton("Copy All", UiStatusTone.Neutral, () =>
            {
                EditorGUIUtility.systemCopyBuffer = string.Join(Environment.NewLine, _controller.Logs);
            }));
            controlRow.Add(RemoteControlWindowChrome.CreateActionButton("Clear", UiStatusTone.Failure, () =>
            {
                _controller.ClearLogs();
                RefreshUi();
            }));
            controls.Add(controlRow);
            parent.Add(controls);

            _logsScrollView = new ScrollView
            {
                style =
                {
                    flexGrow = 1f,
                },
            };
            parent.Add(_logsScrollView);
        }

        private void RefreshLogsTab(RemoteControlWindowViewState viewState)
        {
            if (_logsScrollView == null)
            {
                return;
            }

            _logsAutoScrollToggle?.SetValueWithoutNotify(_controller.AutoScrollLogs);
            _logsScrollView.Clear();
            if (_controller.Logs.Count == 0)
            {
                _logsScrollView.Add(RemoteControlWindowChrome.CreateHelpBox("No logs yet.", HelpBoxMessageType.Info));
                return;
            }

            for (var i = 0; i < _controller.Logs.Count; i++)
            {
                _logsScrollView.Add(new Label(_controller.Logs[i])
                {
                    style =
                    {
                        whiteSpace = WhiteSpace.Normal,
                        color = RemoteControlWindowChrome.TextPrimary,
                        marginBottom = 4f,
                    },
                });
            }

            if (_controller.AutoScrollLogs)
            {
                _logsScrollView.scrollOffset = new UnityEngine.Vector2(0f, float.MaxValue);
            }
        }
    }
}
