using Sahar.Core.Settings;

namespace Sahar.Core.Jobs;

/// <summary>0.27 «هيرمز: شغّال / موقّف» read for the job loop (spec §10, lesson 15-14): one side-effect-free read of the settings
/// file per check (<see cref="SettingsStore.Peek"/>: no ".bad" copy, nothing remembered). A missing or blank file is a fresh
/// install: on. A file that cannot be read, or holds bad JSON, is "unreadable" — a safety control fails closed.</summary>
public static class KillSwitch
{
    /// <summary>true = on, false = off, null = unreadable.</summary>
    public static bool? Enabled(string settingsPath)
    {
        try { return SettingsStore.Peek(settingsPath)?.HermesEnabled; }
        catch (Exception) { return null; }
    }

    /// <summary>Off, or unreadable (counts as off).</summary>
    public static bool Off(string settingsPath) => Enabled(settingsPath) != true;

    /// <summary>The job loop's <c>killed</c>: true when off; throws when unreadable, so the loop can apply its own rule
    /// (one miss before a start, two in a row mid-run).</summary>
    public static bool Killed(string settingsPath) => Enabled(settingsPath) switch
    {
        true => false,
        false => true,
        null => throw new IOException("switch-unreadable"),
    };
}
