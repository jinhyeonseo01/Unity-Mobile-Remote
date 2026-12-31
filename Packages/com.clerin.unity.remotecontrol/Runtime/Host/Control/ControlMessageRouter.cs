using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: route host control messages to registered handlers by type.
    /// Inputs: signaling client + parsed control message.
    /// Outputs: invokes handler callbacks.
    /// Threading: host lifecycle lock only.
    /// Failure handling: unknown types return false; handler exceptions bubble to caller.
    /// </summary>
    internal sealed class ControlMessageRouter
    {
        private readonly Dictionary<string, IHostControlMessageHandler> _handlers =
            new Dictionary<string, IHostControlMessageHandler>(StringComparer.OrdinalIgnoreCase);

        public void Register(IHostControlMessageHandler handler)
        {
            if (handler == null || string.IsNullOrWhiteSpace(handler.MessageType))
            {
                return;
            }

            _handlers[handler.MessageType] = handler;
        }

        public bool TryRoute(SignalingServer.ClientConnection client, ControlMessage message)
        {
            if (message == null || string.IsNullOrWhiteSpace(message.type))
            {
                return false;
            }

            if (!_handlers.TryGetValue(message.type, out var handler) || handler == null)
            {
                return false;
            }

            handler.Handle(client, message);
            return true;
        }
    }

    /// <summary>
    /// Responsibility: adapter for delegate-based control handlers.
    /// Inputs: message type + action callback.
    /// Outputs: IHostControlMessageHandler implementation.
    /// Threading: same as caller.
    /// Failure handling: delegate exception bubbles to router caller.
    /// </summary>
    internal sealed class DelegateHostControlMessageHandler : IHostControlMessageHandler
    {
        private readonly Action<SignalingServer.ClientConnection, ControlMessage> _handle;

        public DelegateHostControlMessageHandler(
            string messageType,
            Action<SignalingServer.ClientConnection, ControlMessage> handle)
        {
            MessageType = string.IsNullOrWhiteSpace(messageType) ? string.Empty : messageType;
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
        }

        public string MessageType { get; }

        public void Handle(SignalingServer.ClientConnection client, ControlMessage message)
        {
            _handle(client, message);
        }
    }
}
