using System.Text.Json;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Mind.Models;

/// <summary>
/// The models Sahar knows (models.json under <see cref="MindPaths.Models"/>; not personal): the recommended pins
/// plus what he added. One is active. Writes go through a temp file and replace. Switching models never touches his
/// memory (it lives elsewhere). A broken file is kept aside as models.json.broken and the list starts fresh.
/// </summary>
public sealed partial class ModelRegistry
{
    private readonly string _path;
    private List<ModelEntry> _models;
    private string? _active;

    public ModelRegistry(string folder)
    {
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "models.json");
        _models = [.. ModelCatalog.Recommended];
        Reload();
    }

    public ModelEntry? Active { get { Reload(); return _models.FirstOrDefault(m => m.Id == _active && m.Installed); } }

    public IReadOnlyList<ModelEntry> List()
    {
        Reload();
        return _models.Select(m => m with { Active = m.Id == _active && m.Installed }).ToList();
    }

    /// <summary>Two programs write models.json (the Mind and the settings app): every read and change starts from the
    /// file as it is now, under a named mutex, so neither drops the other's change.</summary>
    /// <summary>Audit 2026-12-12: the file in use (the other program mid-write) keeps the last state read, never a throw.</summary>
    private bool Reload()
    {
        try { (_models, _active) = Load(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private T Locked<T>(Func<T> f)
    {
        using var m = new Mutex(false, "Local\\Sahar.Models." + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(_path).ToLowerInvariant())))[..16]);
        bool owned = false;
        try { owned = m.WaitOne(TimeSpan.FromSeconds(5)); }
        catch (AbandonedMutexException) { owned = true; }
        try
        {
            // A change never writes over a state it could not read.
            if (!Reload()) throw new IOException("models.json is busy");
            return f();
        }
        finally { if (owned) m.ReleaseMutex(); }
    }

    public ModelEntry? Find(string id) => List().FirstOrDefault(m => m.Id == id);


    public bool Use(string id) => Locked(() =>
    {
        if (_models.FirstOrDefault(m => m.Id == id) is not { Installed: true }) return false;
        _active = id;
        Save();
        return true;
    });

    public void MarkInstalled(string id, string path) => Change(id, m => m with { Installed = true, LocalPath = path });

    /// <summary>The file was deleted («احذفي»): the entry stays (recommended) or goes (added), and is no longer active.</summary>
    public void MarkRemoved(string id) => Locked(() =>
    {
        int i = _models.FindIndex(m => m.Id == id);
        if (i >= 0) _models[i] = _models[i] with { Installed = false, LocalPath = _models[i].Origin == ModelOrigin.Local ? _models[i].LocalPath : null };
        if (_active == id) _active = null;
        Save();
        return 0;
    });

    /// <summary>12/12 laptop trial: a bench with no tool rows (the quick one after a download or a find) never judges her
    /// tools: the last real verdict stays, or unknown (tools offered) when none was ever made.</summary>
    public void SetBench(string id, BenchResult bench) => Change(id, m => m with { Bench = bench, Ability = bench.ToolTotal > 0 ? bench.Ability : m.Ability });

    public ModelEntry AddHf(string owner, string repo, string commit, string file, long bytes, string sha256, string? license) => Locked(() =>
    {
        var id = $"hf:{owner}/{repo}/{file}";
        if (_models.FirstOrDefault(m => m.Id == id) is { } had) return had;
        var e = new ModelEntry(id, NameOf(file), ModelOrigin.HuggingFace, "custom", bytes, sha256, $"{owner}/{repo}", commit, file,
            Quant: QuantOf(file), License: license ?? "");
        _models.Add(e);
        Save();
        return e;
    });

    public ModelEntry AddLocal(string path, string sha256, long bytes) => Locked(() =>
    {
        var id = "file:" + sha256[..16];
        if (_models.FirstOrDefault(m => m.Id == id) is { } had) return had;
        var file = Path.GetFileName(path.Replace('\\', '/'));
        var e = new ModelEntry(id, NameOf(file), ModelOrigin.Local, "custom", bytes, sha256, File: file, LocalPath: path,
            Quant: QuantOf(file), Installed: true);
        _models.Add(e);
        Save();
        return e;
    });

    /// <summary>0.18: a file he picked by hand. When its SHA-256 is a recommended pin's, that pin is installed at this path
    /// (its name and role, e.g. the big brain); otherwise it is added as his own file.</summary>
    public ModelEntry InstallOrAdd(string path, string sha256, long bytes)
    {
        if (ModelCatalog.Recommended.FirstOrDefault(r => string.Equals(r.Sha256, sha256, StringComparison.OrdinalIgnoreCase)) is { } pin)
        {
            MarkInstalled(pin.Id, path);
            return Find(pin.Id)!;
        }
        return AddLocal(path, sha256, bytes);
    }

    /// <summary>Removes an added model from the list (recommended ones stay listed; delete their file instead).</summary>
    /// <summary>0.34.1: her models folder moved; entries whose file was in it now point at the same file in the new one
    /// (his own files elsewhere are left alone).</summary>
    public void Relocate(string oldFolder, string newFolder) => Locked(() =>
    {
        for (int i = 0; i < _models.Count; i++)
            if (_models[i].LocalPath is { } p && BigFolder.Under(p, oldFolder))
                _models[i] = _models[i] with { LocalPath = Path.Combine(newFolder, Path.GetRelativePath(oldFolder, p)) };
        Save();
        return true;
    });

    public bool Remove(string id) => Locked(() =>
    {
        var m = _models.FirstOrDefault(x => x.Id == id);
        if (m is null || m.Origin == ModelOrigin.Recommended) return false;
        _models.Remove(m);
        if (_active == id) _active = null;
        Save();
        return true;
    });

    /// <summary>A typed or pasted path to a .gguf file (quotes stripped), or null.</summary>
    public static string? LocalGguf(string? text)
    {
        var s = (text ?? "").Trim().Trim('"');
        bool rooted = s.Length > 3 && (char.IsLetter(s[0]) && s[1] == ':' && s[2] is '\\' or '/' || s.StartsWith(@"\\", StringComparison.Ordinal) || s.StartsWith('/'));
        return rooted && s.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) ? s : null;
    }

    /// <summary>"Qwen_Qwen3.5-4B-Q4_K_M.gguf" → "Q4_K_M" (the last dash-part that looks like a quant), else "".</summary>
    public static string QuantOf(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        foreach (var part in stem.Split('-', '.').Reverse())
            if (QuantToken().IsMatch(part)) return part.ToUpperInvariant();
        return "";
    }

    /// <summary>Q4_K_M, Q8_0, IQ4_XS, F16, BF16, F32 — never a name word that starts with Q (audit 2026-12-12: «Qwen_Qwen3»).</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?:I?Q\d+(?:_[A-Z0-9]+)*|B?F16|F32)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex QuantToken();

    private static string NameOf(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        var q = QuantOf(file);
        if (q.Length > 0 && stem.EndsWith(q, StringComparison.OrdinalIgnoreCase)) stem = stem[..^q.Length].TrimEnd('-', '.', '_');
        return stem.Replace('_', ' ');
    }

    private void Change(string id, Func<ModelEntry, ModelEntry> f) => Locked(() =>
    {
        int i = _models.FindIndex(m => m.Id == id);
        if (i < 0) return 0;
        _models[i] = f(_models[i]);
        Save();
        return 0;
    });

    private (List<ModelEntry>, string?) Load()
    {
        ModelManifest? file = null;
        if (File.Exists(_path))
        {
            try { file = JsonSerializer.Deserialize(File.ReadAllText(_path), MindJson.Default.ModelManifest); }
            catch (JsonException) { File.Copy(_path, _path + ".broken", overwrite: true); }
        }
        var saved = file?.Models ?? [];
        // The recommended pins always come from this build (a newer build's pins replace older ones); his state stays.
        var list = ModelCatalog.Recommended.Select(r => saved.FirstOrDefault(s => s.Id == r.Id) is { } s
            ? r with { Installed = s.Installed, LocalPath = s.LocalPath, Bench = s.Bench, Ability = Judged(s) } : r).ToList();
        list.AddRange(saved.Where(s => s.Origin != ModelOrigin.Recommended && list.All(r => r.Id != s.Id)).Select(s => s with { Ability = Judged(s) }));
        return (list, file?.Active);
    }

    /// <summary>A chat-only mark an older build drew from a bench with no tool rows is no verdict (12/12): unknown again.</summary>
    private static ModelAbility Judged(ModelEntry s) => s.Ability == ModelAbility.ChatOnly && s.Bench is { ToolTotal: 0 } or { Exam: < BenchResult.FairExam } ? ModelAbility.Unknown : s.Ability;

    private void Save()
    {
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new ModelManifest(_models.Select(m => m with { Active = false }).ToList(), _active), MindJson.Default.ModelManifest));
        File.Move(tmp, _path, overwrite: true);
    }
}
