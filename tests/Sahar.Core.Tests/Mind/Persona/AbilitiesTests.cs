using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Persona;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Persona;

/// <summary>0.22 (bugs 15/20; spec 2026-11-30 persona-capabilities): the persona the owner approved, verbatim, and the
/// generated «شو بقدر هلق» block built only from what is really enabled.</summary>
public sealed class AbilitiesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-abilities-" + Guid.NewGuid().ToString("N"));
    private readonly DateTimeOffset _now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private PromptParts Parts() => new(new MindStore(new SecretBox(_dir, new TestKeyWrap()), () => _now, () => new LearnConsent()),
        new PersonaFile(Path.Combine(_dir + "-data", PersonaFile.FileName)));

    private static ToolSpec Mcp(string slug, string tool) =>
        new(McpSchema.Qualified(slug, tool)!, "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: slug);

    [Fact]
    public void Default_IsTheApprovedSpecText_Under2000_AllPlaceholdersResolve()
    {
        Assert.StartsWith("إنتِ سَحَر: مخلوقة صغيرة من ليل ونجوم، عايشة على شاشة {جهازه|جهازها}", PersonaFile.Default);
        Assert.EndsWith("إذا ما في شي مفيد أو حلو ينقال، السكوت أحسن جواب.", PersonaFile.Default);
        Assert.Contains("لما {يسألك|تسألك} شو بتقدري تعملي، احكي من قائمة «شو بقدر هلق» بس، ولا تخترعي قدرات.", PersonaFile.Default);
        Assert.True(PersonaFile.Default.Length < PersonaFile.MaxChars, PersonaFile.Default.Length.ToString());
        foreach (var g in Enum.GetValues<Gender>())
        {
            var t = PersonaFile.ForGender(PersonaFile.Default, g);
            Assert.DoesNotContain("{", t);
            Assert.DoesNotContain("|", t);
            Assert.DoesNotContain("}", t);
        }
        Assert.Contains("بدها حل", PersonaFile.ForGender(PersonaFile.Default, Gender.Female));
        Assert.Contains("بدو حل", PersonaFile.ForGender(PersonaFile.Default, Gender.Male));
    }

    [Fact]
    public void Block_ListsOnlyEnabledTools_AndTheFixedCannotList()
    {
        var tools = ToolCatalog.Core.Where(t => t.Name is "timer.start" or "note.save" or "music.control").ToList();
        var b = Abilities.Block(new Abilities(tools, null), her: false);
        Assert.Contains("مؤقت", b);
        Assert.Contains("ملاحظات", b);
        Assert.Contains("الموسيقى", b);
        Assert.DoesNotContain("تذكير", b);            // reminder.set is not announced
        Assert.DoesNotContain("أوقات الصلاة", b);
        Assert.DoesNotContain("ألعاب", b);
        Assert.DoesNotContain("رسم صورة", b);         // no media tool
        Assert.DoesNotContain("أدوات مربوطة", b);     // no MCP server
        Assert.Contains("ما بقدر هلق: أحذف شي (بقلّو وينه وهو بيحذفه)، أبعت رسائل، أشوف الشاشة هلق (بشوفها لما تشغّل «عيوني» ويكون عقلي المحلي هو يلي بشوف).", b);   // 0.24: without her eyes
        Assert.Contains("عقلي هلق: محلي", b);
        Assert.StartsWith(Abilities.Open, b);
        Assert.EndsWith(Abilities.Close, b);
        Assert.Equal("<<شو بقدر هلق — بيانات>>", Abilities.Open);
        Assert.Equal("<</شو بقدر هلق>>", Abilities.Close);
    }

    [Fact]
    public void Block_DisabledTool_IsNotListed()
    {
        var all = ToolCatalog.Core.ToList();
        Assert.Contains("ألعاب معه", Abilities.Block(new Abilities(all, null), her: false));
        var noGame = all.Where(t => t.Name != "game.start").ToList();
        Assert.DoesNotContain("ألعاب", Abilities.Block(new Abilities(noGame, null), her: false));
        Assert.Contains("ألعاب معها", Abilities.Block(new Abilities(all, null), her: true));
    }

    [Fact]
    public void Block_Media_AsksFirst_Mcp_ByName_OnlineBrain()
    {
        var tools = new List<ToolSpec>(ToolCatalog.Core) { MediaTools.Image, MediaTools.Voice, Mcp("notion", "search"), Mcp("notion", "read"), Mcp("github", "issues") };
        var b = Abilities.Block(new Abilities(tools, "Groq"), her: false);
        Assert.Contains("رسم صورة", b);
        Assert.Contains("مقطع صوت", b);
        Assert.Contains("(بعد موافقته)", b);
        Assert.Contains("أدوات مربوطة: notion، github", b);   // names once each, never a tool's description
        Assert.Contains("عقلي هلق: أونلاين (Groq)", b);
    }

    [Fact]
    public void Block_ManyServers_StaysUnderCap_AndKeepsItsMarkers()
    {
        var tools = new List<ToolSpec>([.. ToolCatalog.All, MediaTools.Image, MediaTools.Voice]);
        for (int i = 0; i < 40; i++) tools.Add(Mcp("server_with_a_long_name_" + i, "t"));
        var b = Abilities.Block(new Abilities(tools, "OpenRouter"), her: true);
        Assert.True(b.Length <= Abilities.MaxChars, b.Length.ToString());
        Assert.StartsWith(Abilities.Open, b);
        Assert.EndsWith(Abilities.Close, b);
        Assert.Contains("ما بقدر هلق", b);
        Assert.Contains("عقلي هلق", b);
        Assert.Equal(1020, Abilities.MaxChars);   // 2هـ-2: أنسى شغلة، شو بعرف عنك; 2هـ-1: أرقام الأمن; 0.23: her hands joined the list; 0.24: her eyes; 0.30: watching; 0.27: research's own line; 0.32.1: open and find; 26/12: the department and the seven
    }

    /// <summary>0.27 live bug 4: research has its own line, and with everything on (the longest block) nothing is cut.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData("OpenRouter", false)]
    [InlineData("OpenRouter", true)]
    public void Block_Research_HasItsOwnLine_AndNothingIsCut(string? online, bool her)
    {
        var tools = new List<ToolSpec>([.. ToolCatalog.All, MediaTools.Image, MediaTools.Voice, ResearchTool.Spec]);
        var b = Abilities.Block(new Abilities(tools, online) { EyesReady = true, EyesOn = true }, her);
        Assert.Contains(b.Split('\n'), l => l.StartsWith("- بحث موثّق بهيرمز", StringComparison.Ordinal) && l.Contains("دقايق"));
        Assert.DoesNotContain("«ادخلي أعمق»", b);   // review I5: that starts her own 5-minute dig, not Hermes
        Assert.DoesNotContain("…\n" + Abilities.Close, b);
        Assert.True(b.Length <= Abilities.MaxChars, b.Length.ToString());
        Assert.DoesNotContain("هيرمز", Abilities.Block(new Abilities(ToolCatalog.All, online), her));   // not offered: never named
    }

    /// <summary>26/12 «القلب»: a thing to be made from the web is the seven's, said once for them and the department; with everything on nothing is cut.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Block_TheSeven_AreNamed_AndNothingIsCut(bool her)
    {
        var dept = DeptTools.For([Sahar.Core.Teams.StaffRegistry.Research])!;
        List<ToolSpec> all = [.. ToolCatalog.All, MediaTools.Image, MediaTools.Voice, ResearchTool.Spec, dept];
        string Block(params ToolSpec[] more) => Abilities.Block(new Abilities([.. all, .. more], "OpenRouter") { EyesReady = true, EyesOn = true }, her);
        var b = Block(CoreTool.Spec);
        Assert.Contains(b.Split('\n'), l => l.Contains("team.take") && l.Contains("dept.ask"));
        Assert.DoesNotContain("…\n" + Abilities.Close, b);
        Assert.True(b.Length <= Abilities.MaxChars, b.Length.ToString());
        Assert.DoesNotContain("team.take", Block());
        Assert.DoesNotContain("…\n" + Abilities.Close, Block());   // it was cut: 995 of 980
        Assert.Contains("dept.ask", Block());
    }

    /// <summary>0.23: «شو بقدر هلق» names her hands (what she just does, and what asks him every time); deleting stays a can't.</summary>
    [Fact]
    public void Block_Hands_ListedWithTheirPermission_DeleteStaysACant()
    {
        var b = Abilities.Block(new Abilities(ToolCatalog.All, null), her: false);
        Assert.True(b.Length <= Abilities.MaxChars, b.Length.ToString());
        Assert.Contains("أفتح برامج", b);
        Assert.Contains("أبحث بالويب", b);
        Assert.Contains("بس بطلبه: أسكّر برامج، أكتب ببرامج تانية، أرتّب التنزيلات، أقفل الجهاز أو نيّمه", b);
        Assert.Contains("ما بقدر هلق: أحذف شي", b);
        Assert.DoesNotContain("ما بقدر هلق: أفتح برامج", b);
        Assert.EndsWith(Abilities.Close, b);
        Assert.Contains("بس بطلبها", Abilities.Block(new Abilities(ToolCatalog.All, null), her: true));
    }

    /// <summary>0.32.1 «افتحي ودوّري»: she says she opens what he names and searches the web, when her hands are on.</summary>
    [Fact]
    public void Abilities_NamesOpenAndFind()
    {
        const string line = "- بفتحلك أي برنامج أو موقع بتسمّيه («افتحي يوتيوب»)، وبدوّر بالنت وبجاوبك مع روابط («دوّري على …»، «… بكرومي»)، وبقرالك الصفحة المفتوحة بكروم («شو مكتوب بهالصفحة؟»).";
        foreach (var her in new[] { false, true })
        {
            var b = Abilities.Block(new Abilities(ToolCatalog.All, null), her);
            Assert.Contains(line, b.Split('\n'));
            Assert.DoesNotContain("…\n" + Abilities.Close, b);
        }
        Assert.DoesNotContain("دوّري", Abilities.Block(new Abilities([], null), her: false));   // no hands (Link, Telegram): not said
    }

    [Fact]
    public void Block_NoTools_SaysSo()
    {
        var b = Abilities.Block(new Abilities([], null), her: false);
        Assert.Contains("بس حكي", b);
        Assert.True(b.Length <= Abilities.MaxChars);
    }

    [Fact]
    public void Persona_AbilitiesAfterPersona_BeforeTheFixedRules()
    {
        var p = Parts().Persona(MindVoice.Complementary, new MindAddress(Gender.Male, null), new Abilities(ToolCatalog.Core, null));
        int persona = p.IndexOf("السكوت أحسن جواب", StringComparison.Ordinal);
        int block = p.IndexOf(Abilities.Open, StringComparison.Ordinal);
        int rules = p.IndexOf("قواعد ثابتة", StringComparison.Ordinal);
        Assert.True(persona >= 0 && block > persona && rules > block, $"{persona} {block} {rules}");
        // Without abilities (the old two-argument call): no block.
        Assert.DoesNotContain(Abilities.Open, Parts().Persona(MindVoice.Complementary, new MindAddress(Gender.Male, null)));
        // The self voice (his drafts) never lists her abilities.
        Assert.DoesNotContain(Abilities.Open, Parts().Persona(MindVoice.Self, new MindAddress(Gender.Male, null), new Abilities(ToolCatalog.Core, null)));
    }

    [Fact]
    public void Persona_FixedRules_FeelButNeverBlockOrGuilt()
    {
        var p = Parts().Persona(MindVoice.Complementary, new MindAddress(Gender.Female, null), new Abilities([], null));
        Assert.Contains("احكي من شعورك، بس لا تعلني عنه كل جملة", p);
        Assert.Contains("مهما كان شعورك", p);
    }

    [Fact]
    public void HisFile_Untouched_EvenTheOldDefaultText()
    {
        var file = new PersonaFile(Path.Combine(_dir + "-his", PersonaFile.FileName));
        Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
        const string old = "إنتِ سَحَر، رفيقة صغيرة عايشة على شاشة {جهازه|جهازها}. شخصيتي القديمة.";
        File.WriteAllText(file.Path, old + "\n");
        Assert.Equal(old, file.Load());
        Assert.True(file.Edited);
        Assert.Equal(old + "\n", File.ReadAllText(file.Path));
    }

    /// <summary>Bug 6: the three common phrasings; and when her eyes are not ready she says she can see once her local brain is the one that sees.</summary>
    [Fact]
    public void Abilities_EyesNotReady_SaysWhy()
    {
        ToolSpec[] tools = [new("timer.start", "x", [], ActionClass.A)];
        var ready = Abilities.Block(new Abilities(tools, null) { EyesReady = true }, her: false);
        Assert.Contains("شو على الشاشة", ready);
        Assert.Contains("شو شايفة", ready);
        Assert.Contains("شوفي الشاشة", ready);
        var no = Abilities.Block(new Abilities(tools, "OpenRouter") { EyesReady = false }, her: true);
        Assert.Contains("بشوف", no);
        Assert.Contains("عقلي المحلي", no);
        Assert.DoesNotContain("ما بقدر أشوف", no);
        Assert.True(no.Length <= Abilities.MaxChars);
    }
}
