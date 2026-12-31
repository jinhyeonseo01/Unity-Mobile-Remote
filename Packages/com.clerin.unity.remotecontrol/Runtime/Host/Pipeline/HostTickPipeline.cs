using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: execute host tick stages in deterministic order.
    /// Inputs: ordered stage set.
    /// Outputs: stage execution callbacks.
    /// Threading: called under host lifecycle lock.
    /// Failure handling: stage exception is reported via callback and execution continues.
    /// </summary>
    internal sealed class HostTickPipeline
    {
        public void Execute(IReadOnlyList<IHostTickStage> stages, Action<IHostTickStage, Exception> onStageError)
        {
            if (stages == null || stages.Count == 0)
            {
                return;
            }

            for (var i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                if (stage == null)
                {
                    continue;
                }

                try
                {
                    stage.Execute();
                }
                catch (Exception ex)
                {
                    onStageError?.Invoke(stage, ex);
                }
            }
        }
    }

    /// <summary>
    /// Responsibility: adapter for delegate-based host tick stage.
    /// Inputs: stage name and action.
    /// Outputs: executes action through IHostTickStage.
    /// Threading: same as caller.
    /// Failure handling: delegates exception to caller.
    /// </summary>
    internal sealed class DelegateHostTickStage : IHostTickStage
    {
        private readonly Action _execute;

        public DelegateHostTickStage(string name, Action execute)
        {
            Name = string.IsNullOrWhiteSpace(name) ? "unnamed" : name;
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        }

        public string Name { get; }

        public void Execute()
        {
            _execute();
        }
    }
}
