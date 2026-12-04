using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sahar.Core.Text;

namespace Sahar.Core.Mind.Hands;

/// <summary>
/// 0.23 hands: the rules the grammar cannot say, pure and table-tested. Paths: only under the four known roots, never an
/// executable or a script (by every extension Windows runs, trailing dots and spaces and alternate streams included).
/// Links: https only, no user part, a real host. Searches: one fixed search URL. Apps: matched against the Start menu's
/// names only (never a path). Note files: a safe name in her folder, never overwriting.
/// </summary>
public static partial class HandsRules
{
    /// <summary>What Windows runs or installs when opened (spec: «ما بتفتح برامج تنفيذية أبداً»). Lower case, with the dot.</summary>
    public static IReadOnlySet<string> Executable { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".ps2", ".psc1", ".msh", ".msh1", ".mshxml",
        ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".wsc", ".hta", ".msi", ".msp", ".mst", ".scr", ".pif", ".cpl", ".msc",
        ".lnk", ".url", ".reg", ".inf", ".scf", ".jar", ".py", ".pyw", ".pyc", ".pyz", ".sh", ".bash", ".appref-ms",
        ".application", ".gadget", ".dll", ".sys", ".drv", ".ocx", ".appx", ".appxbundle", ".msix", ".msixbundle",
        ".library-ms", ".settingcontent-ms", ".search-ms", ".searchconnector-ms", ".chm", ".iso", ".img", ".vhd", ".vhdx",
        ".diagcab", ".xbap", ".website", ".ade", ".adp", ".mde", ".mda", ".ins", ".isp", ".job", ".mcf", ".theme",
        ".themepack", ".deskthemepack", ".xll", ".xlam", ".ppam", ".docm", ".dotm", ".xlsm", ".xltm", ".pptm", ".potm",
        ".sldm", ".appinstaller", ".rdp", ".cab",
    };

    /// <summary>A name she must never open: an executable or script extension (after Windows drops trailing dots and
    /// spaces), an alternate data stream, or a name with no extension at all.</summary>
    public static bool IsExecutable(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return true;
        var name = fileName.Replace('/', '\\');
        name = name[(name.LastIndexOf('\\') + 1)..].TrimEnd('.', ' ');
        if (name.Contains(':')) return true;   // an alternate data stream (file.txt:evil.exe)
        int dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1) return true;   // no extension: Windows may still run it
        return Executable.Contains(name[dot..]);
    }

    /// <summary>Is <paramref name="fullPath"/> inside one of <paramref name="roots"/> (already-full paths)? Case-insensitive,
    /// on a separator boundary; anything with «..», a device or a UNC prefix is outside.</summary>
    public static bool UnderRoots(string fullPath, IEnumerable<string> roots)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return false;
        var p = fullPath.Replace('/', '\\');
        if (p.StartsWith(@"\\", StringComparison.Ordinal) || p.Contains(@"\..\", StringComparison.Ordinal) || p.EndsWith(@"\..", StringComparison.Ordinal)) return false;
        foreach (var raw in roots)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var r = raw.Replace('/', '\\').TrimEnd('\\') + "\\";
            if (p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && p.Length > r.Length) return true;
        }
        return false;
    }

    // ---- links and searches ----

    /// <summary>The link as she would open it: absolute https with a host, no user:password part, no spaces or control
    /// characters, at most <see cref="HandsCatalog.UrlMax"/> characters; otherwise null (http, file:, javascript:… never).</summary>
    public static string? HttpsUrl(string? raw)
    {
        if (raw is null) return null;
        var s = raw.Trim();
        if (s.Length == 0 || s.Length > HandsCatalog.UrlMax || s.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return null;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
        if (u.UserInfo.Length > 0 || string.IsNullOrEmpty(u.Host) || u.HostNameType == UriHostNameType.Unknown) return null;
        return u.AbsoluteUri;
    }

    public const string SearchBase = "https://www.google.com/search?q=";

    /// <summary>The one search address she opens (never a page she picked).</summary>
    public static string SearchUrl(string query)
    {
        var q = query.Trim();
        if (q.Length > HandsCatalog.QueryMax) q = q[..HandsCatalog.QueryMax];
        return SearchBase + Uri.EscapeDataString(q);
    }

    [GeneratedRegex(@"https?://[^\s<>""«»]+", RegexOptions.IgnoreCase)] private static partial Regex LinkPattern();

    /// <summary>The https links he typed or said himself in this line, as <see cref="HttpsUrl"/> writes them.</summary>
    public static IReadOnlyList<string> Links(string? line)
    {
        if (string.IsNullOrEmpty(line)) return [];
        var list = new List<string>();
        foreach (Match m in LinkPattern().Matches(line))
            if (HttpsUrl(m.Value.TrimEnd('.', ',', '،', ')', ']', '!', '?', '؟', '\'')) is { } u) list.Add(u);
        return list;
    }

    /// <summary>0.32.1: the site-table address of a site he named in a plain «افتحي X» line (<see cref="Open.OpenAsk"/>), so the
    /// model's road does not ask about it either. Empty for any other line (a question, a «no», an app name, a link).</summary>
    public static IReadOnlyList<string> SiteLinks(string? line) =>
        Open.OpenAsk.Parse(line) is { What: not Open.OpenWhat.Link } t && Open.Sites.Url(t.Text) is { } u && HttpsUrl(u) is { } url ? [url] : [];

    /// <summary>Spec §5: a link opens without asking only when it came from him in this turn (not from a page, a file, his
    /// clipboard or a tool's output). <paramref name="tainted"/>: the turn already read untrusted text.</summary>
    public static bool FromHim(string url, IReadOnlyList<string> hisLinks, bool tainted)
    {
        if (tainted || HttpsUrl(url) is not { } u) return false;
        static string Key(string s) => s.TrimEnd('/');
        return hisLinks.Any(h => string.Equals(Key(h), Key(u), StringComparison.Ordinal));
    }

    // ---- apps ----

    /// <summary>Arabic and short names he may use → what the Start menu calls the app (folded match afterwards).</summary>
    private static readonly (string[] Said, string Name)[] Aliases =
    [
        (["كروم", "جوجل كروم", "غوغل كروم", "chrome"], "Google Chrome"),
        (["ايدج", "edge", "مايكروسوفت ايدج"], "Microsoft Edge"),
        (["فايرفوكس", "firefox"], "Firefox"),
        (["وورد", "ورد", "word"], "Word"),
        (["اكسل", "اكسيل", "excel"], "Excel"),
        (["باوربوينت", "بوربوينت", "powerpoint"], "PowerPoint"),
        (["المفكره", "مفكره", "نوتباد", "notepad"], "Notepad"),
        (["الحاسبه", "حاسبه", "الاله الحاسبه", "calculator"], "Calculator"),
        (["تيليجرام", "تلغرام", "تيلغرام", "telegram"], "Telegram"),
        (["تيليجرام", "تلغرام", "تيلغرام", "telegram"], "Telegram Desktop"),   // 0.32.1: the desktop app's own name (IsApp)
        (["واتساب", "واتس", "whatsapp"], "WhatsApp"),
        (["سبوتيفاي", "spotify"], "Spotify"),
        (["فوتوشوب", "photoshop"], "Photoshop"),
        (["في اس كود", "فيجوال ستوديو كود", "vscode", "vs code"], "Visual Studio Code"),
        (["ديسكورد", "discord"], "Discord"),
        (["زوم", "zoom"], "Zoom"),
        (["تيمز", "teams"], "Teams"),
        (["الاعدادات", "اعدادات ويندوز", "settings"], "Settings"),
        (["مستكشف الملفات", "الملفات", "explorer", "file explorer"], "File Explorer"),
        (["الرسام", "بينت", "paint"], "Paint"),
        (["كلود", "claude"], "Claude"),
        (["اوتلوك", "outlook"], "Outlook"),
        (["فيجما", "فيغما", "figma"], "Figma"),
        (["ستيم", "steam"], "Steam"),
        (["اوبس", "obs"], "OBS Studio"),
        (["في ال سي", "vlc"], "VLC media player"),
    ];

    /// <summary>Is <paramref name="said"/> this app and nothing else: as the call wrote it, or another name of the same app,
    /// with or without «ال»?</summary>
    public static bool IsApp(string? said, string? app)
    {
        var (q, a) = (ArabicFold.Fold(said), ArabicFold.Fold(app));
        if (q.Length < 2 || a.Length < 2) return false;
        bool Same(string s) => ArabicFold.Fold(s) is var f && (q == f || q == "ال" + f);
        return Same(a) || Aliases.Any(x => (ArabicFold.Fold(x.Name) == a || x.Said.Any(s => ArabicFold.Fold(s) == a)) && (Same(x.Name) || x.Said.Any(Same)));
    }

    /// <summary>The app he means among <paramref name="names"/> (the Start menu's, or the running apps'): folded exact name
    /// first, then an alias, then a name that starts with it, then a word of a name; null when none or more than one
    /// equally good match (she asks which then). Never a path.</summary>
    public static string? MatchApp(string? asked, IReadOnlyList<string> names)
    {
        var q = ArabicFold.Fold(asked);
        if (q.Length == 0 || q.Contains('\\') || q.Contains('/') || q.Contains(':')) return null;
        var folded = names.Select(n => (Name: n, F: ArabicFold.Fold(n))).Where(x => x.F.Length > 0).ToList();
        string? One(IEnumerable<string> hits)
        {
            var list = hits.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return list.Count == 1 ? list[0] : null;
        }
        if (One(folded.Where(x => x.F == q).Select(x => x.Name)) is { } exact) return exact;
        foreach (var (said, name) in Aliases)
            if (said.Any(s => ArabicFold.Fold(s) == q))
            {
                var target = ArabicFold.Fold(name);
                if (One(folded.Where(x => x.F == target).Select(x => x.Name)) is { } a) return a;
                if (One(folded.Where(x => x.F.StartsWith(target, StringComparison.Ordinal) || x.F.Split(' ').Contains(target)).Select(x => x.Name)) is { } b) return b;
                q = target;
                break;
            }
        if (One(folded.Where(x => x.F.StartsWith(q, StringComparison.Ordinal)).Select(x => x.Name)) is { } prefix) return prefix;
        if (q.Length >= 3 && One(folded.Where(x => x.F.Split(' ').Any(w => w.StartsWith(q, StringComparison.Ordinal))).Select(x => x.Name)) is { } word) return word;
        return null;
    }

    /// <summary>0.32.1 «افتحي» with no question: <see cref="MatchApp"/> over only the names that hold his word (or its alias,
    /// or the word without «ال») as whole words. «وورد» never opens WordPad, «زوم» never ZoomIt.</summary>
    public static string? MatchWhole(string? asked, IReadOnlyList<string> names)
    {
        var q = ArabicFold.Fold(asked);
        if (q.Length == 0) return null;
        var forms = new List<string> { q };
        if (q.StartsWith("ال", StringComparison.Ordinal) && q.Length > 3) forms.Add(q[2..]);
        forms.AddRange(Aliases.Where(x => x.Said.Any(s => forms.Contains(ArabicFold.Fold(s)))).Select(x => ArabicFold.Fold(x.Name)).ToList());
        var near = names.Where(n => forms.Any(f => (" " + ArabicFold.Fold(n) + " ").Contains(" " + f + " ", StringComparison.Ordinal))).ToList();
        return MatchApp(asked, near) ?? (forms.Count > 1 ? MatchApp(forms[1], near) : null);
    }

    // ---- her note files ----

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>A safe file name in her folder: no path, no reserved device name, no forbidden character, at most 60
    /// characters, always <c>.txt</c>; an empty name becomes «ملاحظة-yyyyMMdd-HHmm.txt».</summary>
    public static string NoteFileName(string? name, DateTimeOffset now)
    {
        var b = new StringBuilder();
        foreach (var c in name ?? "")
        {
            if (char.IsControl(c) || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*') continue;
            if (Rune.IsValid(c) && char.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;   // bidi tricks
            b.Append(c);
        }
        var s = b.ToString().Trim().TrimEnd('.', ' ');
        if (s.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) s = s[..^4].TrimEnd('.', ' ');
        s = s.Replace('.', '-');   // one extension only: «x.exe.txt» never reads as an exe
        if (s.Length > HandsCatalog.NameMax) s = s[..HandsCatalog.NameMax].TrimEnd();
        if (s.Length == 0 || Reserved.Contains(s)) s = "ملاحظة-" + now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
        return s + ".txt";
    }

    /// <summary>The next free name: «x.txt», «x (2).txt», … (she never overwrites).</summary>
    public static string FreeName(string fileName, Func<string, bool> exists)
    {
        if (!exists(fileName)) return fileName;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (int i = 2; i < 1000; i++)
        {
            var n = $"{stem} ({i.ToString(CultureInfo.InvariantCulture)}){ext}";
            if (!exists(n)) return n;
        }
        return $"{stem} ({Guid.NewGuid():N}){ext}";
    }

    // ---- downloads.tidy ----

    /// <summary>The folder (inside Downloads) a file moves to, by type; null = it stays (a download still running, a
    /// hidden or a temporary file).</summary>
    public static string? TidyFolder(string fileName)
    {
        var name = fileName.Trim();
        if (name.Length == 0 || name.StartsWith('.') || name.StartsWith('~')) return null;
        var ext = Path.GetExtension(name).ToLowerInvariant();
        return ext switch
        {
            ".crdownload" or ".part" or ".partial" or ".tmp" or ".download" or ".opdownload" or "" => null,
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp" or ".heic" or ".svg" or ".tif" or ".tiff" or ".ico" => "صور",
            ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".md" or ".rtf" or ".odt" or ".ods"
                or ".odp" or ".csv" or ".epub" => "مستندات",
            ".mp4" or ".mkv" or ".mov" or ".avi" or ".webm" or ".wmv" or ".m4v" => "فيديوهات",
            ".mp3" or ".wav" or ".m4a" or ".ogg" or ".flac" or ".aac" or ".opus" => "صوتيات",
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".xz" or ".bz2" => "مضغوطات",
            _ when Executable.Contains(ext) => "برامج",
            _ => "تانية",
        };
    }

    /// <summary>The moves for the files directly in Downloads (never into a folder that exists as a file, never
    /// overwriting: a taken name gets « (2)»). Pure; the engine only performs the moves.</summary>
    public static IReadOnlyList<(string File, string Folder, string Target)> TidyPlan(IEnumerable<string> files, Func<string, string, bool> exists)
    {
        var plan = new List<(string, string, string)>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (TidyFolder(f) is not { } folder) continue;
            var target = FreeName(f, n => taken.Contains(folder + "\\" + n) || exists(folder, n));
            taken.Add(folder + "\\" + target);
            plan.Add((f, folder, target));
        }
        return plan;
    }
}
