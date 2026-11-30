using System.Globalization;
using Sahar.Core.Text;

namespace Sahar.Core.Mind.Hands;

/// <summary>
/// 0.23 <c>file.find</c> → <c>file.open</c>: the last search's results get short ids (f1…f10); <c>file.open</c> takes only
/// such an id, for <see cref="Life"/>, and only from the newest search (spec §5: «بس ملف طلع من file.find»). The path never
/// goes to the model; the model sees the id, the name and the root's name.
/// </summary>
public sealed class FindTokens(Func<DateTimeOffset> now)
{
    public const int Max = 10;
    public static readonly TimeSpan Life = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, string> _paths = new(StringComparer.Ordinal);
    private DateTimeOffset _at;

    /// <summary>Gives the (at most <see cref="Max"/>) paths their ids, replacing the last search's.</summary>
    public IReadOnlyList<(string Id, string Path)> Issue(IEnumerable<string> paths)
    {
        _paths.Clear();
        _at = now();
        var list = new List<(string, string)>();
        foreach (var p in paths.Take(Max))
        {
            var id = "f" + (list.Count + 1).ToString(CultureInfo.InvariantCulture);
            _paths[id] = p;
            list.Add((id, p));
        }
        return list;
    }

    /// <summary>The path behind <paramref name="id"/> from the newest search, while it is fresh; else null.</summary>
    public string? Resolve(string? id)
    {
        if (id is null || now() - _at > Life) return null;
        return _paths.GetValueOrDefault(id);
    }

    public static bool IsId(string? id) =>
        id is { Length: >= 2 and <= 3 } && id[0] == 'f' && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
        && n is >= 1 and <= Max && id[1] != '0';

    /// <summary>How well a file name matches what he asked for (folded, without its extension): 3 exact, 2 starts with,
    /// 1 contains every word; null = no match.</summary>
    public static int? Score(string fileName, string query)
    {
        var q = ArabicFold.Fold(query);
        if (q.Length == 0) return null;
        var stem = ArabicFold.Fold(Path.GetFileNameWithoutExtension(fileName));
        var full = ArabicFold.Fold(fileName);
        if (stem == q || full == q) return 3;
        if (stem.StartsWith(q, StringComparison.Ordinal)) return 2;
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => full.Contains(w, StringComparison.Ordinal)) ? 1 : null;
    }
}
