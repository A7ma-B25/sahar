using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Settings;

// 0.28 «مهاراتي»: mind-learn, mind-learn-link, mind-learn-file, mind-learn-delete, mind-learn-retry, mind-learn-forget.
public static partial class MindBridges
{
    /// <summary>«اختار ملف» on «مهاراتي»: Windows' own dialog (set by the settings app). The path stays on this side.</summary>
    public static Func<Task<string?>>? PickSource { get; set; }

    static partial void AddLearn(Dictionary<string, Handler> t, MindBridgeContext ctx) =>
        new LearnBridge(MindPaths.Learn, () => PickSource?.Invoke() ?? Task.FromResult<string?>(null),
            async command => await ctx.Engine.CommandAsync(command, null), ctx.Now).Register(t);
}

/// <summary>
/// «مهاراتي» (0.28, spec §4.3; owner 30/11): her skills and what he gave her to study, read straight from her own boxes. He adds
/// a link or a file, asks again for one that failed, deletes a source, and tells her to forget a skill. A source's link or path
/// never leaves this side. After each change the engine is asked to look (<c>learn-poke</c>). Nothing here logs.
/// </summary>
public sealed class LearnBridge(string learn, Func<Task<string?>> pick, Func<string, Task> engine, Func<DateTimeOffset> now)
{
    public const int LinkMax = 2000;

    /// <summary>Her Mind may be writing a piece of it right then and put it back: it is deleted once more after this.</summary>
    public TimeSpan DeleteAgain { get; init; } = TimeSpan.FromMilliseconds(400);

    public void Register(Dictionary<string, MindBridges.Handler> t)
    {
        t.Add("mind-learn", _ => Task.FromResult(All()));
        t.Add("mind-learn-link", r => Added(Lib().GiveLink(Str(r, "link") ?? "", now())));
        t.Add("mind-learn-file", async _ => await pick() is { } path ? await Added(Lib().GiveFile(path, now())) : MindBridgeReply.Fail("cancelled"));
        t.Add("mind-learn-retry", r => Added(Lib().Retry(Str(r, "source") ?? "")));
        t.Add("mind-learn-delete", DeleteAsync);
        t.Add("mind-learn-forget", r => Task.FromResult(Forget(Str(r, "skill") ?? "")));
    }

    private Library Lib() => Library.Open(learn, KeyWrap.Default);

    private SkillStore Skills() => SkillStore.Open(learn, KeyWrap.Default, now, null);

    private static MindBridgeReply Ok() => new(true, _ => { });

    private static string? Str(JsonElement r, string name) =>
        r.ValueKind == JsonValueKind.Object && r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()?.Trim() is { Length: <= LinkMax } s ? s : null;

    private async Task<MindBridgeReply> Added(string code)
    {
        if (code != Library.Given) return MindBridgeReply.Fail(code);
        await engine("learn-poke");
        return Ok();
    }

    private async Task<MindBridgeReply> DeleteAsync(JsonElement r)
    {
        var id = Str(r, "source") ?? "";
        var lib = Lib();
        if (lib.Find(id) is null) return MindBridgeReply.Fail("not-found");
        bool gone = lib.Delete(id);
        await engine("learn-poke");
        await Task.Delay(DeleteAgain);
        // what her Mind was writing meanwhile — the source itself, or a file of it alone — goes too
        if (!lib.Gone(id)) gone = lib.Delete(id);
        return gone ? Ok() : MindBridgeReply.Fail("busy");
    }

    private MindBridgeReply Forget(string slug)
    {
        var skills = Skills();
        return skills.Find(slug) is null ? MindBridgeReply.Fail("not-found") : skills.Forget(slug) ? Ok() : MindBridgeReply.Fail("busy");
    }

    private MindBridgeReply All()
    {
        var skills = Skills().All();
        var lib = Lib();
        var sources = lib.All().Select(s => (S: s, Read: s.State == SourceState.Ready ? ReadParts.None : lib.ReadSoFar(s.Id))).ToList();
        return new MindBridgeReply(true, w =>
        {
            w.WriteStartArray("skills");
            foreach (var s in skills)
            {
                w.WriteStartObject();
                w.WriteString("slug", s.Slug);
                w.WriteString("name", s.Name);
                w.WriteString("description", s.Description);
                w.WriteString("stage", s.Stage switch { SkillStage.Understood => "understood", SkillStage.Practiced => "practiced", _ => "studying" });
                w.WriteString("origin", s.Origin);
                w.WriteBoolean("his", s.His);
                w.WriteBoolean("help", s.NeedsHelp);
                if (s.QuizScore is { } q) w.WriteNumber("quiz", q); else w.WriteNull("quiz");
                Strings(w, "works", s.Works);
                Strings(w, "fails", s.Fails);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("sources");
            foreach (var (s, read) in sources)
            {
                w.WriteStartObject();
                w.WriteNumber("read", read.Parts.Count);
                w.WriteNumber("readTotal", read.Total);
                w.WriteString("id", s.Id);
                w.WriteString("kind", s.Kind);
                w.WriteString("label", s.Label);
                w.WriteBoolean("his", s.His);
                w.WriteString("state", s.State);
                w.WriteNumber("done", s.Done);
                w.WriteNumber("total", s.Chunks);
                if (s.Summary is { } m) w.WriteString("summary", m); else w.WriteNull("summary");
                if (s.Problem is { } p) w.WriteString("problem", p); else w.WriteNull("problem");
                if (s.Quiz is { } q) w.WriteNumber("quiz", q); else w.WriteNull("quiz");
                w.WriteEndObject();
            }
            w.WriteEndArray();
        });
    }

    private static void Strings(Utf8JsonWriter w, string name, IReadOnlyList<string> list)
    {
        w.WriteStartArray(name);
        foreach (var s in list) w.WriteStringValue(s);
        w.WriteEndArray();
    }
}
