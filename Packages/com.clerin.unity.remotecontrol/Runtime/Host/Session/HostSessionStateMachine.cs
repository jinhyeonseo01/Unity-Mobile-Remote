using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl
{
    internal enum HostSessionPipelineState
    {
        Stopped,
        Standby,
        Streaming,
        Rebinding,
        Recovering,
        Faulted,
    }

    internal enum HostSessionPipelineEvent
    {
        StandbyStarted,
        StandbyStopped,
        SessionStarted,
        SessionStopped,
        ControllerDisconnected,
        ControllerRebound,
        RecoveringStarted,
        FaultRaised,
        FaultRecovered,
    }

    /// <summary>
    /// Responsibility: explicit host pipeline lifecycle transition guard.
    /// Inputs: semantic lifecycle events from host orchestrator.
    /// Outputs: normalized internal pipeline state transition result.
    /// Threading: host lifecycle lock only.
    /// Failure handling: illegal transitions are ignored (returns false).
    /// </summary>
    internal sealed class HostSessionStateMachine
    {
        private readonly Dictionary<(HostSessionPipelineState state, HostSessionPipelineEvent evt), HostSessionPipelineState> _transitions
            = new Dictionary<(HostSessionPipelineState state, HostSessionPipelineEvent evt), HostSessionPipelineState>
        {
            { (HostSessionPipelineState.Stopped, HostSessionPipelineEvent.StandbyStarted), HostSessionPipelineState.Standby },
            { (HostSessionPipelineState.Standby, HostSessionPipelineEvent.StandbyStopped), HostSessionPipelineState.Stopped },
            { (HostSessionPipelineState.Standby, HostSessionPipelineEvent.SessionStarted), HostSessionPipelineState.Streaming },
            { (HostSessionPipelineState.Standby, HostSessionPipelineEvent.FaultRaised), HostSessionPipelineState.Faulted },
            { (HostSessionPipelineState.Streaming, HostSessionPipelineEvent.SessionStopped), HostSessionPipelineState.Standby },
            { (HostSessionPipelineState.Streaming, HostSessionPipelineEvent.ControllerDisconnected), HostSessionPipelineState.Recovering },
            { (HostSessionPipelineState.Streaming, HostSessionPipelineEvent.ControllerRebound), HostSessionPipelineState.Rebinding },
            { (HostSessionPipelineState.Recovering, HostSessionPipelineEvent.ControllerRebound), HostSessionPipelineState.Rebinding },
            { (HostSessionPipelineState.Recovering, HostSessionPipelineEvent.ControllerDisconnected), HostSessionPipelineState.Recovering },
            { (HostSessionPipelineState.Rebinding, HostSessionPipelineEvent.RecoveringStarted), HostSessionPipelineState.Recovering },
            { (HostSessionPipelineState.Rebinding, HostSessionPipelineEvent.ControllerDisconnected), HostSessionPipelineState.Recovering },
            { (HostSessionPipelineState.Rebinding, HostSessionPipelineEvent.SessionStarted), HostSessionPipelineState.Streaming },
            { (HostSessionPipelineState.Rebinding, HostSessionPipelineEvent.SessionStopped), HostSessionPipelineState.Standby },
            { (HostSessionPipelineState.Recovering, HostSessionPipelineEvent.SessionStarted), HostSessionPipelineState.Streaming },
            { (HostSessionPipelineState.Streaming, HostSessionPipelineEvent.StandbyStopped), HostSessionPipelineState.Stopped },
            { (HostSessionPipelineState.Streaming, HostSessionPipelineEvent.FaultRaised), HostSessionPipelineState.Faulted },
            { (HostSessionPipelineState.Recovering, HostSessionPipelineEvent.FaultRaised), HostSessionPipelineState.Faulted },
            { (HostSessionPipelineState.Rebinding, HostSessionPipelineEvent.FaultRaised), HostSessionPipelineState.Faulted },
            { (HostSessionPipelineState.Stopped, HostSessionPipelineEvent.FaultRaised), HostSessionPipelineState.Faulted },
            { (HostSessionPipelineState.Faulted, HostSessionPipelineEvent.FaultRecovered), HostSessionPipelineState.Standby },
            { (HostSessionPipelineState.Faulted, HostSessionPipelineEvent.SessionStopped), HostSessionPipelineState.Standby },
            { (HostSessionPipelineState.Faulted, HostSessionPipelineEvent.StandbyStopped), HostSessionPipelineState.Stopped },
            { (HostSessionPipelineState.Recovering, HostSessionPipelineEvent.SessionStopped), HostSessionPipelineState.Standby },
        };

        public HostSessionPipelineState State { get; private set; } = HostSessionPipelineState.Stopped;

        public bool TryTransition(HostSessionPipelineEvent evt, out HostSessionPipelineState previous, out HostSessionPipelineState next)
        {
            previous = State;
            next = State;
            if (_transitions.TryGetValue((State, evt), out var resolved))
            {
                State = resolved;
                next = resolved;
                return true;
            }

            return false;
        }

        public void Force(HostSessionPipelineState state)
        {
            State = state;
        }
    }
}
