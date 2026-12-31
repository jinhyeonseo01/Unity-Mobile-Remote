using System;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private void ResetSessionBootstrapMilestones()
        {
            _sessionBootstrapStartedAtUtc = DateTime.UtcNow;
            _sessionBootstrapOfferRequestedLogged = false;
            _sessionBootstrapOfferSentLogged = false;
            _sessionBootstrapAnswerAppliedLogged = false;
            _sessionBootstrapFirstFrameDecodedLogged = false;
            _sessionBootstrapFirstFrameRenderedLogged = false;
            _sessionBootstrapFirstFrameReadyLogged = false;
        }

        private void ClearSessionBootstrapMilestones()
        {
            _sessionBootstrapStartedAtUtc = DateTime.MinValue;
            _sessionBootstrapOfferRequestedLogged = false;
            _sessionBootstrapOfferSentLogged = false;
            _sessionBootstrapAnswerAppliedLogged = false;
            _sessionBootstrapFirstFrameDecodedLogged = false;
            _sessionBootstrapFirstFrameRenderedLogged = false;
            _sessionBootstrapFirstFrameReadyLogged = false;
        }

        private void EmitSessionBootstrapMilestone(string stage)
        {
            var elapsedMs = _sessionBootstrapStartedAtUtc == DateTime.MinValue
                ? 0L
                : Math.Max(0L, (long)Math.Round((DateTime.UtcNow - _sessionBootstrapStartedAtUtc).TotalMilliseconds));
            EmitLog(
                $"{stage}: device={_activeDeviceId ?? "-"}, route={_activeClientId ?? "-"}, " +
                $"sessionId={_activeSessionId ?? "-"}, elapsedMs={elapsedMs}");
        }

        private void EmitSessionBootstrapMilestoneOnce(ref bool alreadyLogged, string stage)
        {
            if (alreadyLogged)
            {
                return;
            }

            alreadyLogged = true;
            EmitSessionBootstrapMilestone(stage);
        }
    }
}
