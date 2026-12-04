namespace Sahar.Core.Open;

/// <summary>0.32.1 «افتحي»: her lines (Syrian Arabic, written to him; <c>Address.ToYou</c> turns «جرّب» for her). Pure.</summary>
public static class OpenWords
{
    public static string Opened(string name) => $"فتحت {name} ✅";
    public const string FromLink = "«افتحي» بس لصاحبي، ومن عنده.";
    public const string Failed = "ما زبط الفتح. جرّب مرة تانية.";
    public const string NoBrowser = "ما لقيت متصفح على جهازك.";
}
