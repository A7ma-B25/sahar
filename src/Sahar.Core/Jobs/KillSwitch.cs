using Sahar.Core.Settings;

namespace Sahar.Core.Jobs;

/// <summary>0.27 «هيرمز: شغّال / موقّف» read for the job loop (spec §10, lesson 15-14): a safety control fails closed. A settings
/// file that cannot be read, or holds bad JSON, counts as off; only a missing file (a fresh install) is the default, on. The
/// general settings load (bad JSON → defaults) is left as it is for every other caller.</summary>
public static class KillSwitch
{
    public static bool Off(string settingsPath)
    {
        try
        {
            if (!SettingsStore.Readable(settingsPath)) return true;
            return !SettingsStore.Load(settingsPath).HermesEnabled;
        }
        catch (Exception) { return true; }
    }
}
