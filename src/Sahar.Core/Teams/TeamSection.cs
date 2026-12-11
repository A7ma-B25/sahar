using System.Globalization;
using System.Text.Json;
using Sahar.Core.Jobs;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د spec §4.3: one staff member's section of a team report, as a hidden <c>team</c> job. The instruction is fixed in code, never
/// shaped by the chat; the member's <see cref="Staff.Line"/> is its only per-staff part. A section is kept as a
/// <see cref="ResearchReport"/> (no ledger change): one option per claim, so <see cref="QuoteCheck"/> checks each claim on its own.
/// </summary>
public static class TeamSection
{
    public const int MaxClaims = 12;

    public static string Instructions(Staff s) =>
        "إنت واحد من فريق البحث. " + s.Line + "\n" +
        "اكتب قسم واحد بس من تقرير عن سؤال المستخدم، JSON بس، بلا أي كلام برّا الـ JSON.\n" +
        "القواعد:\n" +
        "- ما تستعمل غير web_search وweb_extract.\n" +
        "- كل ادعاء جملة وحدة، معه رابط https واقتباس حرفي من الصفحة، بلغة الصفحة نفسها، طوله بين 6 كلمات و300 حرف.\n" +
        "- لحد 12 ادعاء بكل الفقرات (12 كحد أقصى).\n" +
        "- كل النص بالعربي (غير الاقتباس).\n" +
        "- إذا ما لقيت شي متأكد منو، رجّع فقرات فاضية وقول ليش بـ gaps.\n" +
        "الشكل المطلوب:\n" +
        "{\"title\":\"\",\"paragraphs\":[{\"claims\":[{\"text\":\"\",\"url\":\"https://…\",\"quote\":\"\"}]}],\"gaps\":[\"\"]}";

    /// <summary>The section in the JSON alone or inside a fenced block. Null when it is not JSON or has no <c>paragraphs</c> array;
    /// an object with the array and no claims is a valid empty section. A claim keeps its place (<c>P{p}C{c}</c>, 1-based); its
    /// source only when it passes <see cref="ResearchReport"/>'s rules.</summary>
    public static ResearchReport? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var candidate in ResearchReport.Candidates(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(candidate, new JsonDocumentOptions { AllowTrailingCommas = true });
                if (FromJson(doc.RootElement) is { } r) return r;
            }
            catch (JsonException) { }
        }
        return null;
    }

    private static ResearchReport? FromJson(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (!root.TryGetProperty("paragraphs", out var paragraphs) || paragraphs.ValueKind != JsonValueKind.Array) return null;
        var title = ResearchReport.Str(root, "title") ?? "";
        var options = new List<ReportOption>();
        var p = 0;
        foreach (var para in paragraphs.EnumerateArray())
        {
            p++;
            if (para.ValueKind != JsonValueKind.Object || !para.TryGetProperty("claims", out var claims) || claims.ValueKind != JsonValueKind.Array) continue;
            var c = 0;
            foreach (var claim in claims.EnumerateArray())
            {
                c++;
                if (options.Count >= MaxClaims) break;
                if (claim.ValueKind != JsonValueKind.Object || ResearchReport.Str(claim, "text") is not { } said || string.IsNullOrWhiteSpace(said)) continue;
                var source = ResearchReport.Source(ResearchReport.Str(claim, "url"), ResearchReport.Str(claim, "quote"));
                options.Add(new ReportOption(string.Create(CultureInfo.InvariantCulture, $"P{p}C{c}"), title, said.Trim(), [], [],
                    source is null ? [] : [source]));
            }
        }
        return new ResearchReport(options, null, null, ResearchReport.Strings(root, "gaps"));
    }
}
