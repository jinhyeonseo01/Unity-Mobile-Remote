using System.IO;
using System.Threading.Tasks;

namespace Clerin.UnityRemote
{
    /// <summary>Puts the app on the current phone, and knows whether the one there should be updated. Main thread only.</summary>
    sealed class AppInstaller
    {
        readonly AppFile m_File;
        readonly PhoneLink m_Phone;
        Task m_Install;
        volatile string m_Error;

        public AppInstaller(AppFile file, PhoneLink phone)
        {
            m_File = file;
            m_Phone = phone;
        }

        public bool IsInstalling => m_Install is { IsCompleted: false };

        /// <summary>Why the app could not be installed the last time, or null.</summary>
        public string Error => m_Error;

        /// <summary>Why the app on the phone should be updated although it still works, or null.</summary>
        public string UpdateReason => m_File.UpdateReason(m_Phone.AppVersion, m_Phone.AppHash);

        /// <summary>Installs or updates the app in the background and opens it.</summary>
        public void Install()
        {
            if (IsInstalling)
                return;
            m_Error = null;
            m_Install = Task.Run(() =>
            {
                try
                {
                    if (!m_Phone.InstallApp(m_File.Get(), out var error))
                        m_Error = error;
                }
                catch (IOException e)
                {
                    m_Error = e.Message;
                }
            });
        }

        /// <summary>The error was about another phone.</summary>
        public void ForgetError() => m_Error = null;
    }
}
