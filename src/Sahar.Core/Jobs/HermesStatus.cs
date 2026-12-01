using System.Text;
using System.Text.Json;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the «هيرمز» facts the Mind sends for the settings page (spec §11): the last fixed check per profile (final fix wave I2;
/// ✔ = "ok", or the code it stopped on), the requests used today, and whether each profile has a key — yes or no only. Codes and
/// numbers; never a key and never a word Hermes wrote.
/// </summary>
public static class HermesStatus
{
    private static readonly HashSet<string> Codes = new(StringComparer.Ordinal)
        { "ok", "key-bad", "missing-profile", "tools-extra", "tools-empty", "no-runs", "down" };

    /// <summary>The check as the page may see it: a code it has words for, "other" for any other, null for none yet.</summary>
    public static string? CheckCode(string? check) => check is null ? null : Codes.Contains(check) ? check : "other";

    public static string Json(string? checkOnline, string? checkLocal, int? used, bool keyOnline, bool keyLocal)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteStartObject("checks");
            w.WriteString("online", CheckCode(checkOnline));
            w.WriteString("local", CheckCode(checkLocal));
            w.WriteEndObject();
            if (used is { } u) w.WriteNumber("used", Math.Max(0, u)); else w.WriteNull("used");   // unknown is not 0
            w.WriteStartObject("keys");
            w.WriteBoolean("online", keyOnline);
            w.WriteBoolean("local", keyLocal);
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
