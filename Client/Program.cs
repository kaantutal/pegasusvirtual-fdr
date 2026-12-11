using System.Diagnostics;
namespace PegasusFDR;
internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        string? updateInstaller = null;
        using (var mutex = new Mutex(false, @"Local\VirtualPegasus.PegasusFDR"))
        {
            bool acquired;
            try { acquired = mutex.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired)
            {
                MessageBox.Show("PegasusFDR is already running. Close the other instance first.", "PegasusFDR");
                return;
            }
            try
            {
                using var api = new ApiClient();
                using var login = new LoginForm(api);
                if (login.ShowDialog() == DialogResult.OK && login.Pilot is not null)
                    Application.Run(new FlightForm(api, login.Pilot));
                else
                    updateInstaller = login.UpdateInstaller;
            }
            finally { mutex.ReleaseMutex(); }
        }
        // Only after the login dialog has closed and the application mutex is released.
        if (updateInstaller is not null)
        {
            try { using var installer = Process.Start(new ProcessStartInfo(updateInstaller) { UseShellExecute = true }); }
            catch (Exception) { MessageBox.Show("Could not open the installer. Restart PegasusFDR and try again.", "PegasusFDR", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
