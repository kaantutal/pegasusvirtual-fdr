using System.Diagnostics;

namespace PegasusFDR;

internal sealed record SimulatorDetection(string Label, string InterfaceName, bool Found, bool Ambiguous)
{
    // Process names identify local simulators, not whether their IPC plugin is ready.
    private static readonly (string Process, string Label, string Interface)[] Known =
    [
        ("X-Plane", "X-Plane 11 / 12", "XPUIPC"),
        ("FlightSimulator2024", "MSFS 2024", "FSUIPC"),
        ("FlightSimulator", "MSFS 2020", "FSUIPC")
    ];

    internal static SimulatorDetection Detect()
    {
        var matches = new List<(string Label, string Interface)>();
        foreach (var sim in Known)
        {
            Process[] processes = [];
            try
            {
                processes = Process.GetProcessesByName(sim.Process);
                if (processes.Length > 0) matches.Add((sim.Label, sim.Interface));
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (InvalidOperationException) { }
            finally { foreach (var p in processes) p.Dispose(); }
        }
        if (matches.Count > 1) return new("Multiple simulators open", "Automatic", false, true);
        if (matches.Count == 0) return new("Waiting for simulator...", "Automatic", false, false);
        return new(matches[0].Label, matches[0].Interface, true, false);
    }
}
