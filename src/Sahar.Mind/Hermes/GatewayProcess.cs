using System.Diagnostics;
using Sahar.Core.Jobs.Hermes;

namespace Sahar.Mind.Hermes;

/// <summary>0.28 Task 0b: Hermes' own program on his laptop (<c>%LocalAppData%\hermes\bin\hermes.exe</c>, its installer's place),
/// started hidden as <c>gateway run</c> inside the Mind's kill-on-close job: it dies with her Mind. Its output is not read.</summary>
internal sealed class GatewayProcess(Process p) : IGatewayProcess
{
    /// <summary>The program, or null when it is not there. The UI tests name their own (<c>SAHAR_HERMES_EXE</c>, test mode only).</summary>
    public static string? Find(bool testMode)
    {
        var exe = testMode ? Environment.GetEnvironmentVariable("SAHAR_HERMES_EXE")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hermes", "bin", "hermes.exe");
        return exe is { Length: > 0 } && File.Exists(exe) ? exe : null;
    }

    public static IGatewayProcess Start(string exe)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe)! };
        psi.ArgumentList.Add("gateway");
        psi.ArgumentList.Add("run");
        var p = Process.Start(psi) ?? throw new InvalidOperationException("not-started");
        Native.KillWithMe(p.Handle);
        return new GatewayProcess(p);
    }

    public bool Exited
    {
        get { try { return p.HasExited; } catch (InvalidOperationException) { return true; } }
    }

    public void Stop()
    {
        try { p.Kill(entireProcessTree: true); p.WaitForExit(3000); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        p.Dispose();
    }
}
