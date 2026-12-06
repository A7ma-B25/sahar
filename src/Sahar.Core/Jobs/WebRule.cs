using Sahar.Core.Settings;

namespace Sahar.Core.Jobs;

/// <summary>0.32.0 (spec §8.3): may she open web pages herself — always, except under «محلي فقط» without «اسمحيلي افتح صفحات
/// الويب». Hermes is another question: its brain is online, so «محلي فقط» alone stops it (<see cref="LocalOnlyNow"/>). Read like
/// <see cref="KillSwitch"/>: a missing file is a fresh install (web ok, not local-only), an unreadable one means no web.</summary>
public static class WebRule
{
    public static bool Ok(SaharSettings s) => !s.MindLocalOnly || s.MindWebUnderLocalOnly;

    /// <summary>Bug 2: may her own senses (weather, lyrics) reach the internet — never under «محلي فقط», even with the web switch.</summary>
    public static bool NetAllowed(SaharSettings s) => !s.MindLocalOnly;

    /// <summary>The settings file as it is now; unreadable = false.</summary>
    public static bool OkNow(string settingsPath)
    {
        try { return SettingsStore.Peek(settingsPath) is { } s && Ok(s); }
        catch (Exception) { return false; }
    }

    /// <summary>true = «محلي فقط» is on, false = off, null = unreadable.</summary>
    public static bool? LocalOnlyNow(string settingsPath)
    {
        try { return SettingsStore.Peek(settingsPath)?.MindLocalOnly; }
        catch (Exception) { return null; }
    }
}
