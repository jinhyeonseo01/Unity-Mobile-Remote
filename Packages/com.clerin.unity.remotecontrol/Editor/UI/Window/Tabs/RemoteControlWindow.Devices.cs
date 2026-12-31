using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private TextField _devicesSearchField;
        private Label _devicesCountLabel;
        private HelpBox _devicesEmptyHelp;
        private Button _devicesRefreshButton;
        private VisualElement _devicesListRoot;

        private void BuildDevicesTab(VisualElement parent)
        {
            var filterSection = RemoteControlWindowChrome.CreateSectionCard(
                "Devices",
                "Select a target route here. Global host actions stay in Dashboard so this tab can focus on device decisions.",
                out _,
                out _);

            var filterRow = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center,
                    flexWrap = Wrap.Wrap,
                    marginBottom = 8f,
                },
            };
            _devicesSearchField = new TextField("Search")
            {
                value = _controller.DeviceFilter,
            };
            _devicesSearchField.style.flexGrow = 1f;
            _devicesSearchField.style.minWidth = 220f;
            _devicesSearchField.RegisterValueChangedCallback(evt =>
            {
                _controller.DeviceFilter = evt.newValue ?? string.Empty;
                RefreshUi();
            });
            filterRow.Add(_devicesSearchField);

            var clearButton = RemoteControlWindowChrome.CreateActionButton("Clear", UiStatusTone.Neutral, () =>
            {
                _controller.DeviceFilter = string.Empty;
                _devicesSearchField.value = string.Empty;
                RefreshUi();
            });
            _devicesRefreshButton = RemoteControlWindowChrome.CreateActionButton("Refresh", UiStatusTone.Running, () =>
            {
                var host = RemoteHostEditorBootstrap.Host;
                if (host.State != HostRuntimeState.Stopped)
                {
                    host.RefreshDiscovery();
                }

                RefreshUi();
            });
            filterRow.Add(clearButton);
            filterRow.Add(_devicesRefreshButton);
            filterSection.Add(filterRow);

            _devicesCountLabel = new Label
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                },
            };
            filterSection.Add(_devicesCountLabel);
            parent.Add(filterSection);

            _devicesEmptyHelp = RemoteControlWindowChrome.CreateHelpBox("-", HelpBoxMessageType.Info);
            parent.Add(_devicesEmptyHelp);

            _devicesListRoot = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Column,
                },
            };
            parent.Add(_devicesListRoot);
        }

        private void RefreshDevicesTab(RemoteControlWindowViewState viewState)
        {
            if (_devicesListRoot == null)
            {
                return;
            }

            var host = RemoteHostEditorBootstrap.Host;
            var devices = host.GetDiscoveredDevices();
            BuildFilteredDevices(devices, _controller.DeviceFilter, _filteredDevices);

            _devicesSearchField?.SetValueWithoutNotify(_controller.DeviceFilter);
            SetInteractiveButtonEnabled(_devicesRefreshButton, host.State != HostRuntimeState.Stopped);
            if (_devicesCountLabel != null)
            {
                _devicesCountLabel.text = $"Showing {_filteredDevices.Count} / {devices.Count}";
            }

            if (_filteredDevices.Count == 0)
            {
                _devicesEmptyHelp.style.display = DisplayStyle.Flex;
                _devicesEmptyHelp.messageType = host.State == HostRuntimeState.Stopped
                    ? HelpBoxMessageType.Warning
                    : HelpBoxMessageType.Info;
                _devicesEmptyHelp.text = host.State == HostRuntimeState.Stopped
                    ? "Host standby is stopped. Start Standby from Dashboard first."
                    : "No matching device. Start the Android app or clear the search filter.";
            }
            else
            {
                _devicesEmptyHelp.style.display = DisplayStyle.None;
            }

            _devicesListRoot.Clear();
            for (var i = 0; i < _filteredDevices.Count; i++)
            {
                _devicesListRoot.Add(CreateDeviceCard(_filteredDevices[i]));
            }
        }
    }
}
