using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Link;

/// <summary>0.21 review I7: the installer cannot replace a Sahar.Link.exe that Claude keeps running, so it renames it to
/// <c>Sahar.Link.exe.old-N</c> beside her and puts the new one in place; she removes those leftovers at her start (one
/// still running stays until the next).</summary>
internal static class LinkFiles
{
    public static void SweepOld()
    {
        try
        {
            var dir = AppContext.BaseDirectory;
            int gone = 0;
            foreach (var f in Directory.EnumerateFiles(dir, Sahar.Core.Link.LinkConfig.ExeName + ".old-*"))
            {
                try { File.Delete(f); gone++; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // still running: next time
            }
            if (gone > 0) Log.Write($"link: {gone} old link file(s) removed");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"link: old files not swept ({e.GetType().Name})"); }
    }
}
