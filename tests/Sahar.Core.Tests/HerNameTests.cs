using System.Text.RegularExpressions;
using Sahar.Core;

namespace Sahar.Core.Tests;

/// <summary>Owner 26/12: «لا تثبت اسم سحر بالكود»: her name is hers to choose one day, so it is written in one place, and nothing new may hold it.</summary>
public sealed partial class HerNameTests
{
    private const string Pages = "src/Sahar.Settings/web/browser/her-name.js";

    // The name as a word, with a glued call or «ب» before it; not «سحري» or «السحور».
    [GeneratedRegex(@"(?<!\w)(?:يا|ب|ل|و|ع)?(?:سحر|سَحَر|سحور[ةه])(?!\w)")] private static partial Regex Name();

    [Fact]
    public void HerNameIsWrittenInOnePlace()
    {
        var src = Path.Combine(Repo(), "src");
        var held = new List<string>();
        foreach (var f in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Repo(), f).Replace('\\', '/');
            if (rel.Contains("/bin/") || rel.Contains("/obj/") || rel is "src/Sahar.Core/HerName.cs" or Pages) continue;
            if (Path.GetExtension(f) is not (".cs" or ".js" or ".html" or ".json" or ".jsonl")) continue;
            int n = 0;
            foreach (var line in File.ReadLines(f))
            {
                n++;
                if (line.TrimStart() is var t && (t.StartsWith("//") || t.StartsWith('*') || t.StartsWith("/*") || t.StartsWith("<!--"))) continue;
                int c = Comment(line);
                if (Name().IsMatch(c < 0 ? line : line[..c])) held.Add($"{rel}:{n}");
            }
        }
        Assert.True(held.Count == 0, "her name belongs in HerName.cs (pages: her-name.js): " + string.Join(", ", held));
    }

    [Fact]
    public void ThePagesHoldTheSameName()
    {
        var js = File.ReadAllText(Path.Combine(Repo(), Pages));
        foreach (var (key, value) in new[] { ("plain", HerName.Plain), ("shown", HerName.Shown), ("pet", HerName.Pet), ("latin", HerName.Latin) }) Assert.Contains($"{key}: '{value}'", js);
    }

    /// <summary>A line's trailing comment: « // » outside a link.</summary>
    private static int Comment(string line) => TrailingComment().Match(line) is { Success: true } m ? m.Index : -1;
    [GeneratedRegex(@"(?<!:)//\s")] private static partial Regex TrailingComment();

    private static string Repo()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Directory.Build.props"))) d = d.Parent;
        return d!.FullName;
    }
}
