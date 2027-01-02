using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>Looks for phones again, and measures the connection to the current one.</summary>
    sealed class ConnectionSection : VisualElement
    {
        /// <summary>Most answers come sooner; this is long enough to see that the button did something.</summary>
        const double k_RefreshSeconds = 1.5;

        readonly Button m_RefreshDevices, m_Test;
        readonly Label m_TestResult = Ui.Text(marginTop: 4);
        double m_RefreshedUntil;

        public ConnectionSection()
        {
            m_RefreshDevices = Half("Looks for all phones again now, over USB and Wi-Fi. A phone that is in use stays connected. Otherwise this happens by itself every few seconds.", () =>
            {
                m_RefreshedUntil = EditorApplication.timeSinceStartup + k_RefreshSeconds;
                RemoteHost.RefreshDevices();
            });
            m_RefreshDevices.style.marginRight = 3;
            m_Test = Half("Measures for about 15 seconds how fast the connection is and whether it stands still at times, while it carries " +
                "as much as the chosen video. Not while the game plays. Stores nothing on the phone.", () =>
            {
                if (RemoteHost.Test is { IsRunning: true })
                    RemoteHost.StopTest();
                else
                    RemoteHost.StartTest();
            });
            m_Test.style.marginLeft = 3;
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 6 } };
            row.Add(m_RefreshDevices);
            row.Add(m_Test);
            Add(row);
            Add(m_TestResult);
        }

        Button Half(string tooltip, Action clicked) => new Button(() =>
        {
            clicked();
            Refresh(RemoteHost.Phone);
        })
        {
            tooltip = tooltip,
            style = { flexGrow = 1, flexBasis = 0, marginLeft = 0, marginRight = 0 },
        };

        public void Refresh(PhoneLink link)
        {
            var refreshing = EditorApplication.timeSinceStartup < m_RefreshedUntil;
            m_RefreshDevices.text = refreshing ? "Refreshing…" : "Refresh devices";
            // Also with a phone: there can be another one.
            m_RefreshDevices.SetEnabled(!refreshing && link?.Status != PhoneStatus.AdbMissing);

            var test = RemoteHost.Test;
            var testing = test is { IsRunning: true };
            m_Test.text = testing ? "Stop test" : "Performance test";
            m_Test.SetEnabled(testing || link?.Status is PhoneStatus.Ready or PhoneStatus.AppMissing &&
                !EditorApplication.isPlayingOrWillChangePlaymode && RemoteHost.App is not { IsInstalling: true });
            m_TestResult.ShowText(
                test == null ? "" :
                testing ? test.Progress :
                test.Report is { } report ? $"{report.Numbers}\n{report.Verdict}" : test.Error);
        }
    }
}
