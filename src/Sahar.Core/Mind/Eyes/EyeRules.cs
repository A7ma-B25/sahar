using System.Text;
using Sahar.Core.Senses;

namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// What the engine knows of the window in front at the moment she might look (0.24 Mark I-b). <see cref="Title"/> lives in
/// memory only, for these rules: it is never logged, kept or sent. <see cref="PasswordFocused"/> comes from UI Automation
/// (the focused element's IsPassword); null = it could not tell.
/// </summary>
public sealed record WindowFacts
{
    /// <summary>One of her own windows (stage, chat, settings).</summary>
    public bool Hers { get; init; }
    /// <summary>Visible, not minimized, not cloaked, with a size.</summary>
    public bool Visible { get; init; } = true;
    /// <summary>The program's path or name ("" = unknown).</summary>
    public string Exe { get; init; } = "";
    public string Class { get; init; } = "";
    public string? Title { get; init; }
    public bool? PasswordFocused { get; init; }
    /// <summary>24/12: what a Chromium browser calls its own window for a screen reader («page - Google Chrome (Incognito)»): the title
    /// says nothing of a private window. In memory only, like the title. "" = no such browser; null = it could not be read.</summary>
    public string? Frame { get; init; } = "";
    /// <summary>The session is locked or the secure desktop is up.</summary>
    public bool Locked { get; init; }
}

/// <summary>Whether she may look, and why not (a fixed code: never a title or a name).</summary>
public readonly record struct EyeVerdict(bool Look, string Reason);

/// <summary>Whose look it is: her own every minute or two, one he asked for (her local brain), or one he asked for online. What nobody
/// asked for, or what leaves the laptop, is a «no» in doubt (<see cref="Find.ChromeRules.Picture"/>).</summary>
public enum EyeLook { Glance, Asked, Online }

/// <summary>
/// 0.24 Mark I-b «ممنوع تصوّر» (spec §10.3): the windows she never captures — her own, hidden ones, the desktop, the lock
/// screen and Windows' security prompts, password managers (apps and a browser's own password page), a focused password
/// field, private/incognito windows, banking and payment pages or apps, sign-in pages, and his blocklist (by program name).
/// When in doubt she does not look: an unknown program, a browser without a title, or a focus UI Automation could not
/// read. Pure.
/// </summary>
public static class EyeRules
{
    public const string Ok = "ok";

    public static readonly IReadOnlySet<string> Reasons = new HashSet<string>
    {
        Ok, "hers", "hidden", "locked", "desktop", "unsure", "password-manager", "blocked", "private", "bank", "login", "password-field",
    };

    private static readonly string[] LockExes = ["lockapp", "logonui", "consent", "credentialuibroker", "winlogon", "securedesktop"];
    private static readonly string[] DesktopClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>Beyond <see cref="PrivacyLists.PasswordManagers"/>: other vaults and Windows' own credential tools.</summary>
    private static readonly string[] MoreVaults = ["pwsafe", "passwordsafe", "keeweb", "authy", "2fas", "credwiz", "stickypassword", "zohovault", "passbolt", "psono"];

    public static readonly string[] Browsers =
        ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "chromium", "iexplore", "browser", "waterfox", "librewolf", "zen", "tor", "thorium", "yandex"];

    // Title words. ASCII keys match whole words (a key of two words matches those words in a row); Arabic keys match
    // inside a word too (بالبنك، للدفع).
    private static readonly string[] PasswordPages = ["password manager", "passwords", "كلمات المرور", "كلمات السر", "مدير كلمات"];
    private static readonly string[] PrivateMarks =
    [
        "inprivate", "incognito", "private browsing", "private window", "(private)", "tor browser",
        "نافذة خاصة", "التصفح الخاص", "التصفح المتخفي", "تصفح خاص", "متخفي",
    ];
    private static readonly string[] BankWords =
    [
        "bank", "banking", "rajhi", "alrajhi", "alinma", "alahli", "snb", "paypal", "stripe", "checkout", "payment", "payments",
        "billing", "wallet", "stc pay", "urpay", "apple pay", "google pay", "mada", "sadad", "visa", "mastercard", "credit card",
        "wise", "revolut", "western union", "moneygram", "binance", "coinbase", "syriatel cash", "mtn cash", "sham cash",
        "بنك", "مصرف", "الراجحي", "الإنماء", "الانماء", "الدفع", "سداد", "مدى", "محفظة", "بطاقة الائتمان", "شام كاش", "سيريتل كاش", "حوالة",
    ];
    private static readonly string[] BankExes = ["bank", "rajhi", "alinma", "paypal", "wallet", "stcpay", "binance", "revolut"];
    private static readonly string[] LoginWords = ["sign in", "signin", "log in", "login", "تسجيل الدخول", "دخول الحساب"];

    public static EyeVerdict Check(WindowFacts f, IReadOnlyList<string> blocked)
    {
        if (f.Hers) return No("hers");
        if (!f.Visible) return No("hidden");
        var exe = f.Exe.Length > 0 ? PrivacyLists.ExeName(f.Exe) : "";
        if (f.Locked || LockExes.Contains(exe)) return No("locked");
        if (IsDesktop(f.Class)) return No("desktop");
        if (exe.Length == 0) return No("unsure");
        var title = Fold(f.Title ?? "");
        if (PrivacyLists.IsPasswordManager(exe) || MoreVaults.Any(v => exe.Contains(v, StringComparison.Ordinal)) || Has(title, PasswordPages))
            return No("password-manager");
        if (blocked.Any(b => b.Trim().Length > 0 && PrivacyLists.ExeName(b.Trim()) == exe)) return No("blocked");
        bool browser = IsBrowser(exe);
        if (Private(f.Title) || Private(f.Frame)) return No("private");
        if (BankExes.Any(b => exe.Contains(b, StringComparison.Ordinal)) || Has(title, BankWords)) return No("bank");
        if (Has(title, LoginWords)) return No("login");
        if (browser && title.Trim().Length == 0 || f.Frame is null) return No("unsure");
        if (f.PasswordFocused == true) return No("password-field");
        if (f.PasswordFocused is null) return No("unsure");
        return new(true, Ok);
    }

    private static bool Private(string? words) => PrivacyLists.IsPrivateWindow(words ?? "") || Has(Fold(words ?? ""), PrivateMarks);

    /// <summary>The desktop or the taskbar: never a window of his (a click on them is not «the window he is on»).</summary>
    public static bool IsDesktop(string cls) => DesktopClasses.Contains(cls, StringComparer.Ordinal);

    /// <param name="exe">The program's name as <see cref="PrivacyLists.ExeName"/> gives it.</param>
    public static bool IsBrowser(string exe) => Browsers.Any(b => exe == b || exe.StartsWith(b + "_", StringComparison.Ordinal));

    private static EyeVerdict No(string reason) => new(false, reason);

    /// <summary>Lower case, Arabic folded (no diacritics or tatweel, one alef), zero-width marks gone, every run of
    /// other characters one space; padded with a space on each side.</summary>
    internal static string Fold(string text)
    {
        var b = new StringBuilder(text.Length + 2).Append(' ');
        bool space = true;
        foreach (var raw in text)
        {
            var ch = raw;
            if (ch is '​' or '‌' or '‍' or '‎' or '‏' or 'ـ' || ch is >= 'ً' and <= 'ْ' || ch == 'ٰ') continue;
            if (ch is 'أ' or 'إ' or 'آ') ch = 'ا';
            if (char.IsLetterOrDigit(ch) || ch is '(' or ')')
            {
                b.Append(char.ToLowerInvariant(ch));
                space = false;
            }
            else if (!space) { b.Append(' '); space = true; }
        }
        if (!space) b.Append(' ');
        return b.ToString();
    }

    private static bool Has(string folded, string[] keys)
    {
        foreach (var key in keys)
        {
            var k = Fold(key);
            if (k.Trim().Length == 0) continue;
            bool arabic = k.Any(c => c is >= '؀' and <= 'ۿ');
            if (arabic ? folded.Contains(k.Trim(), StringComparison.Ordinal) : folded.Contains(k, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
