using System.Text.RegularExpressions;

namespace Sahar.Core.Tests.Security;

/// <summary>1أ review: wiring in the programs that have no unit tests of their own, read from their source. Each line here is one a later
/// change could drop with every other test still green.</summary>
public sealed class SafetyWireTests
{
    private static string Src(params string[] path) =>
        File.ReadAllText(Path.Combine([Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", .. path])).ReplaceLineEndings("\n");
    private const string Online = "settings\\(\\) is (not )?\\{ MindLocalOnly: false, MindOnlineConsent: true \\}";

    [Fact]
    public void OnlineTurn_AsksHisSettings_BeforeEveryRequest() =>
        Assert.Matches("Allowed = \\(\\) => " + Online, Src("Sahar.Mind", "OnlineHost.cs"));

    /// <summary>«دوّري» picks the online brain once; «محلي فقط» while she searches must still stop it.</summary>
    [Fact]
    public void Find_AsksHisSettings_BeforeEveryOnlineCall() =>
        Assert.Matches("web is null \\? null : \\(r, t\\) =>\\s*\\{\\s*if \\(" + Online + "\\) throw [^\n]*\n\\s*brain = \"online\"", Src("Sahar.Mind", "Find", "FindHost.cs"));

    /// <summary>Owner 24/12/2026, what «محلي فقط» says on its page (<c>onLocalOut</c>): the weather and the lyrics stop; the Quran he plays
    /// and the question «is there a new version?» go on.</summary>
    [Fact]
    public void LocalOnly_StopsAndLeaves_WhatItsPageSays()
    {
        Assert.Contains("() => Sahar.Core.Jobs.WebRule.NetAllowed(settings))", Src("Sahar.Engine", "App.cs"));
        Assert.Contains("() => Sahar.Core.Jobs.WebRule.NetAllowed(_settings()))", Src("Sahar.Engine", "Activities", "MediaSource.cs"));
        foreach (var file in new[] { "QuranTool.cs", "UpdateTool.cs", "Updater.cs" })
            Assert.DoesNotMatch("NetAllowed|LocalOnly", Src("Sahar.Engine", "Tools", file));
    }

    /// <summary>24/12: his city is looked up because he typed its name, «محلي فقط» or not, and only that name goes; the weather itself still
    /// stops.</summary>
    [Fact]
    public void LocalOnly_HisCity_IsLookedUp_TheWeatherIsNot()
    {
        var weather = Src("Sahar.Engine", "Senses", "Weather.cs");
        int find = weather.IndexOf("FindAsync(string city)", StringComparison.Ordinal), use = weather.IndexOf("public void Use(", StringComparison.Ordinal),
            check = weather.IndexOf("public async Task CheckAsync()", StringComparison.Ordinal);
        Assert.DoesNotContain("_netAllowed", weather[find..use]);
        Assert.Contains("search?count=1&language=ar&name=\" + Uri.EscapeDataString(city.Trim())", weather[find..use]);
        Assert.Contains("!_netAllowed()", weather[check..]);
    }

    [Fact]
    public void SettingsApp_ErasesTheSecondFolderToo() =>
        Assert.Contains("LocalFolder = SettingsLog.Folder", Src("Sahar.Settings", "Program.cs"));

    /// <summary>An exit in the middle of the erase (the tray, a shutdown) still finishes it: asked for from its start, waited for at the end.</summary>
    [Fact]
    public void AnEraseCutByAnExit_IsWaitedForAndFinished()
    {
        Assert.Matches("RegisterAsync\\(\"erase-all\", _ =>\\s*\\{\\s*EraseRequested = true;", Src("Sahar.Engine", "App.cs"));
        Assert.Matches("return Erasing = Task\\.Run", Src("Sahar.Engine", "App.cs"));
        Assert.Matches("if \\(App\\.EraseRequested\\)\\s*\\{\\s*App\\.WaitForErase\\(\\);", Src("Sahar.Engine", "Program.cs"));
    }

    /// <summary>No answer from her does not mean she is not erasing: two erasers at once would each call the other's work «in use».</summary>
    [Fact]
    public void SettingsApp_WaitsForHerToQuit_BeforeErasingItself()
    {
        var link = Src("Sahar.Settings", "EngineLink.cs");
        link = link[link.IndexOf("EraseAllAsync()", StringComparison.Ordinal)..link.IndexOf("private void Start()", StringComparison.Ordinal)];
        int waits = link.IndexOf("WaitForExitAsync", StringComparison.Ordinal), erases = link.IndexOf("DataEraser.Erase(", StringComparison.Ordinal);
        Assert.True(waits >= 0 && erases > waits);
    }

    [Fact]
    public void Heart_ASensitivitySheCannotKeep_IsNotAnsweredOk() =>
        Assert.Matches("if \\(!lifeDirector\\.SaveHeart\\(\\)\\) return new PipeReply\\(false", Src("Sahar.Engine", "App.cs"));
}
