using System.Diagnostics;
using System.Text;
using Sahar.Core.Mind.Reach;

namespace Sahar.Mind.Hermes;

/// <summary>0.30: one line to him in Telegram: <c>hermes -p sahar send --to telegram</c>, the text by stdin. Answers a code only
/// (ok | no-hermes | failed | timeout); its output is not read and nothing of the line is logged.</summary>
internal static class HermesSend
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(40);

    public static async Task<string> RunAsync(string? exe, string text, CancellationToken ct)
    {
        if (exe is null) return "no-hermes";
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (var a in ReachOut.Arguments) psi.ArgumentList.Add(a);
        Process? p = null;
        try
        {
            p = Process.Start(psi);
            if (p is null) return "failed";
            Native.KillWithMe(p.Handle);
            p.OutputDataReceived += (_, _) => { };   // drained, never read
            p.ErrorDataReceived += (_, _) => { };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await p.StandardInput.WriteAsync(ReachOut.Cut(text));
            p.StandardInput.Close();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Limit);
            await p.WaitForExitAsync(limit.Token);
            return ReachOut.Code(p.ExitCode);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { p?.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
            return "timeout";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return "failed"; }
        finally { p?.Dispose(); }
    }
}
