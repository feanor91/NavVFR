using System.IO;
using System.Runtime.InteropServices;

namespace VFRNav.App;

/// <summary>
/// Envoie un plan de vol .pln à MSFS par SimConnect (<c>SimConnect_FlightPlanLoad</c>) : le simulateur le charge comme plan actif de l'avion.
/// Le résultat est un message d'erreur, ou <c>null</c> si MSFS a accepté le fichier.
/// </summary>
public static class SimFlightPlan
{
    public enum Outcome { Sent, NoLibrary, NoSimulator, Refused }

    private const uint RecvException = 1;

    /// <summary>Charge le plan <paramref name="plnPath"/> dans MSFS (appel bloquant de quelques secondes au plus : à lancer hors du fil de l'interface).</summary>
    public static (Outcome Result, int Code) Load(string plnPath)
    {
        if (!SimConnectTracker.Available) return (Outcome.NoLibrary, 0);   // enregistre aussi la résolution de la DLL native
        if (SimConnect_Open(out var handle, "MSFS Rhumb plan", IntPtr.Zero, 0, IntPtr.Zero, 0) != 0 || handle == IntPtr.Zero) return (Outcome.NoSimulator, 0);
        try
        {
            if (SimConnect_FlightPlanLoad(handle, plnPath) != 0) return (Outcome.Refused, 0);
            // MSFS ne répond que s'il refuse (fichier illisible, plan invalide) : on écoute un instant.
            var until = DateTime.UtcNow.AddMilliseconds(1500);
            while (DateTime.UtcNow < until)
            {
                if (SimConnect_GetNextDispatch(handle, out var data, out _) == 0 && data != IntPtr.Zero)
                {
                    if ((uint)Marshal.ReadInt32(data, 8) == RecvException) return (Outcome.Refused, Marshal.ReadInt32(data, 12));
                }
                else Thread.Sleep(20);
            }
            return (Outcome.Sent, 0);
        }
        finally { SimConnect_Close(handle); }
    }

    /// <summary>Dossier de travail pour le fichier envoyé : un chemin sans accent (SimConnect lit le nom en ANSI).</summary>
    public static string TempFile()
    {
        string folder = Path.GetTempPath();
        if (folder.Any(c => c > 127)) folder = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "Users", "Public");
        return Path.Combine(folder, "MSFSRhumb-plan.pln");
    }

    [DllImport("SimConnect", CharSet = CharSet.Ansi)]
    private static extern int SimConnect_Open(out IntPtr handle, string name, IntPtr hwnd, uint userEvent, IntPtr eventHandle, uint configIndex);

    [DllImport("SimConnect")]
    private static extern int SimConnect_Close(IntPtr handle);

    [DllImport("SimConnect", CharSet = CharSet.Ansi)]
    private static extern int SimConnect_FlightPlanLoad(IntPtr handle, string file);

    [DllImport("SimConnect")]
    private static extern int SimConnect_GetNextDispatch(IntPtr handle, out IntPtr data, out uint size);
}
