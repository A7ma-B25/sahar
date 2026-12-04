using System.Text.RegularExpressions;

namespace Sahar.Core.Jobs;

/// <summary>0.32 a Wikipedia page's text (<see cref="Mind.Learn.Readers.ArticleText"/>) without its footnote and edit marks, so a true
/// quote is found across them. Other brackets stay. One pass; every mark has a fixed longest length, so it is linear.</summary>
public static partial class WikiText
{
    public static string Clean(string articleText) => Marks().Replace(articleText, "");

    [GeneratedRegex(@"\[(?:[0-9\u0660-\u0669]{1,4}|[\u0621-\u064A]|note [0-9]{1,3}|عدل(?: المصدر)?|edit|citation needed|بحاجة لمصدر)\]", RegexOptions.CultureInvariant)]
    private static partial Regex Marks();
}
