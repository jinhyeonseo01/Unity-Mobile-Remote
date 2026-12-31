using System;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private const string InputCriticalDataChannelLabel = "input_critical";
        private const string InputFastDataChannelLabel = "input_fast";
        private const string InputLegacyDataChannelLabel = "input";

        private RTCDataChannel _inputCriticalChannel;
        private RTCDataChannel _inputFastChannel;
        private RTCDataChannel _inputLegacyChannel;

        /// <summary>
        /// Creates split input channels:
        /// - input_critical: reliable+ordered (touch begin/end and compatibility traffic)
        /// - input_fast: unordered+no-retransmit (high-rate sensor/move stream)
        /// </summary>
        private void CreateInputDataChannels()
        {
            if (_peer == null)
            {
                return;
            }

            var criticalOptions = new RTCDataChannelInit
            {
                ordered = true,
            };
            _inputCriticalChannel = _peer.CreateDataChannel(InputCriticalDataChannelLabel, criticalOptions);
            AttachInputChannel(_inputCriticalChannel);

            var fastOptions = new RTCDataChannelInit
            {
                ordered = false,
                maxRetransmits = 0,
            };
            _inputFastChannel = _peer.CreateDataChannel(InputFastDataChannelLabel, fastOptions);
            AttachInputChannel(_inputFastChannel);
        }

        private void AttachInputChannel(RTCDataChannel channel)
        {
            if (channel == null)
            {
                return;
            }

            switch (channel.Label)
            {
                case InputCriticalDataChannelLabel:
                    _inputCriticalChannel = channel;
                    break;
                case InputFastDataChannelLabel:
                    _inputFastChannel = channel;
                    break;
                default:
                    // Backward compatibility for older companion builds using single "input" label.
                    if (string.Equals(channel.Label, InputLegacyDataChannelLabel, StringComparison.OrdinalIgnoreCase))
                    {
                        _inputLegacyChannel = channel;
                    }
                    break;
            }

            channel.OnOpen = () => UpdateStatus($"input_channel_open:{channel.Label}");
            channel.OnClose = () => UpdateStatus($"input_channel_closed:{channel.Label}");
            channel.OnMessage = bytes => InputBinaryReceived?.Invoke(bytes);
        }

        private static void CloseAndDisposeInputChannel(ref RTCDataChannel channel)
        {
            if (channel == null)
            {
                return;
            }

            try
            {
                channel.Close();
            }
            catch
            {
                // Ignore channel shutdown errors.
            }

            try
            {
                channel.Dispose();
            }
            catch
            {
                // Ignore channel dispose errors.
            }

            channel = null;
        }
    }
}
