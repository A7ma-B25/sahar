using Sahar.Core.Settings;

namespace Sahar.Core.Jobs;

/// <summary>«محلي فقط» and the internet. Owner 24/12/2026: a search he asks for goes out under it too (his words are the leave);
/// everything she would do by herself does not. Read like <see cref="KillSwitch"/>: a missing file is a fresh install (not
/// local-only), an unreadable one is not known (null).</summary>
public static class WebRule
{
    /// <summary>Bug 2: may her own senses (weather, lyrics) reach the internet — never under «محلي فقط».</summary>
    public static bool NetAllowed(SaharSettings s) => !s.MindLocalOnly;

    /// <summary>true = «محلي فقط» is on, false = off, null = unreadable.</summary>
    public static bool? LocalOnlyNow(string settingsPath)
    {
        try { return SettingsStore.Peek(settingsPath)?.MindLocalOnly; }
        catch (Exception) { return null; }
    }
}
