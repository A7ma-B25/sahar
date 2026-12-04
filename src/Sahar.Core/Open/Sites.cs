using Sahar.Core.Text;

namespace Sahar.Core.Open;

/// <summary>
/// 0.32.1 A2: the sites she opens by name with no question. A name matches only whole, after the folding of
/// <see cref="Mind.Hands.HandsRules.IsApp"/> (hamza forms, ة/ه, ى/ي, marks, a leading «ال»): «يوتيوب كيدز» is not YouTube. Pure.
/// </summary>
public static class Sites
{
    public static IReadOnlyList<(string Url, string[] Names)> All { get; } =
    [
        ("https://youtube.com", ["يوتيوب", "يوتوب", "youtube", "yt"]),
        ("https://google.com", ["غوغل", "جوجل", "قوقل", "google"]),
        ("https://mail.google.com", ["جيميل", "جي ميل", "gmail"]),
        ("https://drive.google.com", ["درايف", "غوغل درايف", "drive", "google drive"]),
        ("https://maps.google.com", ["خرائط", "غوغل ماب", "maps", "google maps"]),
        ("https://translate.google.com", ["ترجمة غوغل", "المترجم", "translate", "google translate"]),
        ("https://calendar.google.com", ["تقويم غوغل", "google calendar"]),
        ("https://docs.google.com", ["غوغل دوكس", "docs", "google docs"]),
        ("https://sheets.google.com", ["غوغل شيتس", "شيتس", "sheets", "google sheets"]),
        ("https://facebook.com", ["فيسبوك", "فيس بوك", "فيس", "facebook", "fb"]),
        ("https://instagram.com", ["انستغرام", "انستقرام", "انستا", "instagram", "insta"]),
        ("https://web.whatsapp.com", ["واتساب", "واتس", "واتساب ويب", "whatsapp", "whatsapp web"]),
        ("https://web.telegram.org", ["تلغرام", "تيليغرام", "telegram"]),
        ("https://x.com", ["تويتر", "اكس", "twitter", "x"]),
        ("https://tiktok.com", ["تيك توك", "tiktok"]),
        ("https://linkedin.com", ["لينكدان", "لينكد ان", "linkedin"]),
        ("https://reddit.com", ["ريديت", "reddit"]),
        ("https://pinterest.com", ["بنترست", "pinterest"]),
        ("https://snapchat.com", ["سناب", "سناب شات", "snapchat"]),
        ("https://netflix.com", ["نتفلكس", "netflix"]),
        ("https://open.spotify.com", ["سبوتيفاي", "spotify"]),
        ("https://soundcloud.com", ["ساوند كلاود", "soundcloud"]),
        ("https://twitch.tv", ["تويتش", "twitch"]),
        ("https://chatgpt.com", ["شات جي بي تي", "جي بي تي", "chatgpt"]),
        ("https://claude.ai", ["كلود", "claude"]),
        ("https://gemini.google.com", ["جيميني", "gemini"]),
        ("https://github.com", ["غيت هب", "جيت هب", "github"]),
        ("https://stackoverflow.com", ["ستاك اوفرفلو", "stack overflow"]),
        ("https://huggingface.co", ["هاغينغ فيس", "hugging face"]),
        ("https://figma.com", ["فيغما", "figma"]),
        ("https://canva.com", ["كانفا", "canva"]),
        ("https://behance.net", ["بيهانس", "behance"]),
        ("https://dribbble.com", ["دريبل", "dribbble"]),
        ("https://freepik.com", ["فري بيك", "freepik"]),
        ("https://notion.so", ["نوشن", "notion"]),
        ("https://trello.com", ["تريلو", "trello"]),
        ("https://amazon.com", ["امازون", "amazon"]),
        ("https://ar.wikipedia.org", ["ويكيبيديا"]),
        ("https://en.wikipedia.org", ["wikipedia"]),
        ("https://speedtest.net", ["سبيد تست", "فحص النت", "speedtest"]),
        ("https://aljazeera.net", ["الجزيرة", "al jazeera"]),
        ("https://business.facebook.com", ["ميتا بزنس", "مدير الاعلانات", "meta business", "ads manager"]),
    ];

    private static readonly Dictionary<string, string> ByName =
        All.SelectMany(s => s.Names.Select(n => (Name: ArabicFold.Fold(n), s.Url))).ToDictionary(x => x.Name, x => x.Url, StringComparer.Ordinal);

    /// <summary>The site's https address for the name he said, or null.</summary>
    public static string? Url(string? said)
    {
        var q = ArabicFold.Fold(said);
        if (q.Length == 0) return null;
        return ByName.GetValueOrDefault(q) ?? (q.StartsWith("ال", StringComparison.Ordinal) ? ByName.GetValueOrDefault(q[2..]) : null);
    }
}
