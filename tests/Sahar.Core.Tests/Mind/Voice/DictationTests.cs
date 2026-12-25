using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>25/12 «الإملاء بأي مكان»: when it ends by itself, and his words as they are written.</summary>
public sealed class DictationTests
{
    [Theory]
    [InlineData(7, 7, false, Dictation.Next.Go)]
    [InlineData(8, 8, false, Dictation.Next.Cancel)]      // pressed and said nothing
    [InlineData(20, 14, true, Dictation.Next.Go)]         // he is thinking
    [InlineData(20, 15, true, Dictation.Next.Write)]
    [InlineData(179, 0, true, Dictation.Next.Go)]
    [InlineData(180, 0, true, Dictation.Next.Write)]
    public void ItEndsByItself(int taken, int quiet, bool spoke, Dictation.Next next) =>
        Assert.Equal(next, Dictation.After(TimeSpan.FromSeconds(taken), TimeSpan.FromSeconds(quiet), spoke));

    [Theory]
    [InlineData("مرحبا كيفك", "مرحبا كيفك")]
    [InlineData(" مرحبا\n كيفك \r\n اليوم ", "مرحبا كيفك اليوم")]     // a new line would press Enter in a chat
    [InlineData("بدي إممم نتلاقى بكرا", "بدي نتلاقى بكرا")]
    [InlineData("إممم، بدي نتلاقى", "بدي نتلاقى")]
    [InlineData("آآآ يعني بكرا", "يعني بكرا")]
    [InlineData("ummm see you", "see you")]
    [InlineData("بدي نتلاقى ، بكرا", "بدي نتلاقى، بكرا")]
    [InlineData("الساعة 5:30", "الساعة 5:30")]
    // words of his that only look like a sound stay
    [InlineData("أم أحمد هون", "أم أحمد هون")]
    [InlineData("آه صح", "آه صح")]
    [InlineData("تاريخ أمم كتيرة", "تاريخ أمم كتيرة")]
    [InlineData("إي أكيد", "إي أكيد")]
    [InlineData("مممتاز", "مممتاز")]
    [InlineData("المم", "المم")]
    [InlineData("سبحان الله وبحمده", "سبحان الله وبحمده")]   // whisper makes it up in a silence, and he may well say it
    public void HisWordsAsWritten(string heard, string written) => Assert.Equal(written, Dictation.Written(heard));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    [InlineData("[موسيقى]")]
    [InlineData("شكرا للمشاهدة")]
    [InlineData("إممم…")]
    public void NobodySpoke_NothingIsWritten(string? heard) => Assert.Null(Dictation.Written(heard));
}

/// <summary>The Mind and the engine have no unit tests of their own: what must never slip in is read in the source.</summary>
public sealed class DictationWireTests
{
    private static string Source(string path) => File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), path)).ReplaceLineEndings("\n");

    private static string Method(string source, string signature)
    {
        int at = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return source[at..source.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
    }

    [Fact]
    public void HisDictation_StaysOnThisPc_AndIsNotKept()
    {
        var ear = Source("src/Sahar.Mind/Voice/EarHost.cs");
        var write = Method(ear, "private async Task WriteDownAsync(");
        foreach (var never in new[] { "_groq", "_key", "Store", "LearnTranscript", "SaveLexicon", "Lexicon.Prompt" }) Assert.DoesNotContain(never, write);
        Assert.Contains("_whisperBig.TranscribeAsync", write);
        Assert.Contains("_dictating = false", write[write.LastIndexOf("finally", StringComparison.Ordinal)..]);
        foreach (var log in write.Split('\n').Where(l => l.Contains("MindLog.Write"))) Assert.DoesNotContain("{text}", log.Replace("{(text is null", ""));
        // his other key during a dictation ends it: it never goes on as a request to her
        var wake = Method(ear, "private void Wake()");
        Assert.True(wake.IndexOf("if (_dictating)", StringComparison.Ordinal) is var d and > 0 && d < wake.IndexOf("Understand(seg)", StringComparison.Ordinal));
    }

    [Fact]
    public void ItIsWritten_NeverSentAsATurn_NeverPasted_NeverIntoAPassword()
    {
        var engine = Source("src/Sahar.Engine/Mind/MindEngine.Dictation.cs");
        foreach (var never in new[] { "VoiceLine", "TakeVoice", "OnChat", "Clipboard" }) Assert.DoesNotContain(never, engine);
        var voice = Source("src/Sahar.Engine/Mind/MindEngine.Voice.cs");
        Assert.True(voice.IndexOf("case \"heard\" when m.Op == \"dictate\"", StringComparison.Ordinal) is var at and > 0 && at < voice.IndexOf("case \"heard\":", StringComparison.Ordinal));
        var type = Method(Source("src/Sahar.Engine/Hands/Hands.cs"), "public (string? Why, string Left) TypeHere(");
        int password = type.IndexOf("FocusedIsPassword", StringComparison.Ordinal), typed = type.IndexOf("Keyboard.Type", StringComparison.Ordinal);
        Assert.True(password > 0 && password < typed);
        // each piece of it looks again whether he is still there
        Assert.Contains("if (Native.GetForegroundWindow() != window) return at;", Method(Source("src/Sahar.Engine/Hands/HandsParts.cs"), "public static int Type("));
    }

    /// <summary>A new dictation key is heard at once (the «voice» group: the engine registers it again).</summary>
    [Fact]
    public void ANewKey_IsAChangeOfHerVoiceSettings() =>
        Assert.Equal(["voice"], Sahar.Core.Settings.SettingsChanges.Between(new(), new() { DictateHotkey = "Ctrl+Alt+M" }));

    /// <summary>Every way a dictation can end tells the engine: while it waits, nothing of hers is said aloud.</summary>
    [Fact]
    public void ADictationThatCannotGoOn_IsAlwaysTold()
    {
        var start = Method(Source("src/Sahar.Mind/Voice/EarHost.cs"), "private void Dictate()");
        foreach (var why in new[] { "failed", "model", "mic" }) Assert.Contains($"NotNow(\"{why}\"); return;", start);
        Assert.Contains("if (!_dictating) NotNow(\"busy\"); return;", start);   // never of the dictation that is being written
        Assert.Contains("Task.Delay(Dictation.Longest", start);
        Assert.Contains("if (Dictating) Raise(new MindMsg { T = \"heard\", Op = \"dictate\", Ok = false", Method(Source("src/Sahar.Engine/Mind/MindEngine.Reach.cs"), "private void TurnsGone()"));
        var press = Method(Source("src/Sahar.Engine/Mind/MindEngine.Dictation.cs"), "public void DictatePressed()");
        Assert.Contains("if (!Send(new MindMsg { T = \"ear\", Op = \"dictate\" })) OnDictated(", press);
    }

    /// <summary>25/12: the card is for the larger ear alone (the small one waits for «سحر» all day and would keep the card awake), and when it fails him the
    /// processor hears the same words.</summary>
    [Fact]
    public void TheCard_IsForTheLargerEar_AndNeverLosesHisWords()
    {
        var ear = Source("src/Sahar.Mind/Voice/EarHost.cs");
        Assert.Contains("_whisper = new();", ear);
        Assert.Contains("_whisperBig = new WhisperHost(big: true, card);", ear);
        var whisper = Source("src/Sahar.Mind/Voice/Whisper.cs");
        Assert.Contains("if (card is not null) psi.Environment[\"GGML_BACKEND_PATH\"] = CardFile;", whisper);
        var hear = Method(whisper, "public async Task<string?> TranscribeAsync(");
        Assert.Equal(2, hear.Split("await OnceAsync(").Length - 1);
        Assert.True(hear.IndexOf("_noCard = true", StringComparison.Ordinal) is var off and > 0 && off < hear.LastIndexOf("await OnceAsync(", StringComparison.Ordinal));
    }
}
