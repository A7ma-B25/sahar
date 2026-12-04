namespace Sahar.Core.Open;

/// <summary>0.32.1 «افتحي»: her lines (Syrian Arabic, written to him; <c>Address.ToYou</c> turns «جرّب» for her). Pure.</summary>
public static class OpenWords
{
    public static string Opened(string name) => $"فتحت {name} ✅";
    public const string FromLink = "«افتحي» بس لصاحبي، ومن عنده.";
    public const string Failed = "ما زبط الفتح. جرّب مرة تانية.";
    public const string NoBrowser = "ما لقيت متصفح على جهازك.";
    // 0.32.1 A5: a site not in her list
    public const string Looking = "ما بعرف هالموقع، عم دوّر عليه…";
    public static string OpenedFound(string host) => $"لقيت {host} وفتحتو. إذا مو هو، قلّي.";
    public const string OpenedSearch = "ما لقيت موقع بهالاسم أكيد، ففتحتلك صفحة البحث.";
}
