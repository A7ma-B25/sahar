using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Surfaces;

namespace Sahar.Core.Find;

/// <summary>0.32.1 the web answer card as the chat keeps it (encrypted with the rest of the chat, owner change 5: an answer
/// from his Chrome too). <see cref="FindItem.Page"/> is the 1-based number of its source in <see cref="Sources"/>.
/// <see cref="Question"/>: his question, so «ادخلي أعمق» on this card digs it (review M7).</summary>
public sealed record FindCardData(string Id, string Code, IReadOnlyList<FindItem> Items, IReadOnlyList<FindSource> Sources, bool Partial = false,
    string Question = "");

/// <summary>
/// 0.32.1 the web answer card in the chat window: each item with its source number, then the sources (title, host, the date
/// the page writes). Never a URL on the page: «افتح المصدر» names a source by its index and the engine opens it with the
/// web.open rule. Page text is never kept: only the items' quotes, cut to <see cref="QuoteMax"/> letters. Pure.
/// </summary>
public static class FindCardView
{
    public const int QuoteMax = 160;

    private static readonly string[] Ar = ["جواب من النت", "مو كامل: الوقت خلص", "من وين", "افتح المصدر", "ادخلي أعمق", "بلا تاريخ"];
    private static readonly string[] En = ["Answer from the web", "Not complete: time ran out", "Sources", "Open source", "Go deeper", "No date"];

    /// <summary>label, partial, sources, open, deeper, noDate.</summary>
    public static IReadOnlyList<string> Labels(bool english) => english ? En : Ar;

    public static string Head(FindCardData d, bool english = false) => Labels(english)[d.Partial ? 1 : 0];

    /// <summary>Writes <c>find: {…}</c> into the message <paramref name="j"/> (<paramref name="msgId"/> names its buttons).</summary>
    public static JModel Write(JModel j, FindCardData d, string msgId, bool english = false)
    {
        var l = Labels(english);
        j.O("find").S("msg", msgId).S("head", Head(d, english)).T("partial", d.Partial);
        j.O("labels").S("label", l[0]).S("sources", l[2]).S("open", l[3]).S("deeper", l[4]).End();
        j.A("items");
        foreach (var i in d.Items)
            j.Item().S("n", i.Page.ToString(CultureInfo.InvariantCulture)).S("text", ReportMarkdown.Line(i.Text)).S("quote", Cut(i.Quote)).End();
        j.End().A("sources");
        for (int s = 0; s < d.Sources.Count; s++)
        {
            var src = d.Sources[s];
            j.Item().S("ref", s.ToString(CultureInfo.InvariantCulture)).S("n", (s + 1).ToString(CultureInfo.InvariantCulture))
                .S("title", ReportMarkdown.Line(src.Title)).S("host", Host(src.Url)).S("date", src.Date is { Length: > 0 } date ? date : l[5]).End();
        }
        return j.End().End();
    }

    /// <summary>The link behind «افتح المصدر» <paramref name="index"/>: only this card's own, https, public host; else null.</summary>
    public static string? SourceUrl(FindCardData d, string? index) =>
        int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < d.Sources.Count
        && HandsRules.HttpsUrl(d.Sources[i].Url) is { } url && UrlGuard.PublicHost(url) ? url : null;

    /// <summary>The card as <see cref="Chat.ChatEntry.Data"/> keeps it (quotes cut).</summary>
    public static string Card(FindCardData d) =>
        JsonSerializer.Serialize(d with { Items = [.. d.Items.Select(i => i with { Quote = Cut(i.Quote) })] }, FindCardJson.Default.FindCardData);

    public static FindCardData? CardFrom(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize(json, FindCardJson.Default.FindCardData); }
        catch (JsonException) { return null; }
    }

    /// <summary>«ادخلي أعمق» on this card: its own question (review M7), or null when the card has none.</summary>
    public static FindRequest? DeeperAsk(FindCardData d) => d.Question is { Length: > 0 } q ? new FindRequest(FindKind.Deeper, q) : null;

    private static string Cut(string s) => s.Length <= QuoteMax ? s : s[..QuoteMax];

    private static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.IdnHost : "";
}

[JsonSerializable(typeof(FindCardData))]
internal sealed partial class FindCardJson : JsonSerializerContext;
