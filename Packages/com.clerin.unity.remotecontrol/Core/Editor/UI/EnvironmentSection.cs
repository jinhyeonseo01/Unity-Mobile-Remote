using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>The facts about this computer and the phone, and what <see cref="EnvironmentChecks"/> found.</summary>
    sealed class EnvironmentSection : VisualElement
    {
        const double k_CheckSeconds = 1;

        readonly Foldout m_Foldout = new Foldout { value = false, style = { marginTop = 10 } };
        readonly Label m_Facts = Ui.Text();
        readonly VisualElement m_Problems = new VisualElement();
        string m_ShownProblems;
        double m_NextCheck;

        public EnvironmentSection()
        {
            m_Foldout.Add(m_Facts);
            Add(m_Foldout);
            Add(m_Problems);
        }

        public void Refresh()
        {
            if (EditorApplication.timeSinceStartup < m_NextCheck)
                return;
            m_NextCheck = EditorApplication.timeSinceStartup + k_CheckSeconds;
            var problems = EnvironmentChecks.Find();
            m_Foldout.text = problems.Count == 0 ? "Environment: OK" : problems.Count == 1 ? "Environment: 1 note" : $"Environment: {problems.Count} notes";
            var device = RemoteHost.Device;
            m_Facts.text = $"Graphics: {SystemInfo.graphicsDeviceType}\nEncoder: {EnvironmentChecks.EncoderName ?? "none"}\nBuild target: {EditorUserBuildSettings.activeBuildTarget}" +
                (device == null ? "" : $"\nPhone: {device.Os}\nDisplay: {device.Width}×{device.Height}, {RemoteHost.Environment?.RefreshRate ?? device.RefreshRate:0} Hz" +
                    $"\nDecoder: {device.Decoder}");
            ShowProblems(problems);
        }

        void ShowProblems(List<EnvironmentProblem> problems)
        {
            // Rebuilding the boxes while nothing changed would swallow clicks on their buttons.
            var shown = string.Join("\n", problems.Select(p => p.Text + p.FixLabel));
            if (shown == m_ShownProblems)
                return;
            m_ShownProblems = shown;
            m_Problems.Clear();
            foreach (var problem in problems)
            {
                m_Problems.Add(new HelpBox(problem.Text, problem.Blocking ? HelpBoxMessageType.Error : HelpBoxMessageType.Info) { style = { marginLeft = 0, marginRight = 0 } });
                if (problem.FixLabel == null)
                    continue;
                var fix = Ui.WideButton(problem.FixLabel, problem.Fix);
                fix.style.marginBottom = 6;
                m_Problems.Add(fix);
            }
        }
    }
}
