using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>0.24 Mark I-b «ممنوع تصوّر» (spec §10.3): a test for every rule; when in doubt she does not look.</summary>
public sealed class EyeRulesTests
{
    private static readonly IReadOnlyList<string> None = [];

    private static WindowFacts Notepad(string? title = "notes.txt - Notepad") =>
        new() { Exe = @"C:\Windows\System32\notepad.exe", Class = "Notepad", Title = title, PasswordFocused = false };

    private static WindowFacts Chrome(string? title) =>
        new() { Exe = @"C:\Program Files\Google\Chrome\Application\chrome.exe", Class = "Chrome_WidgetWin_1", Title = title, PasswordFocused = false };

    private static void No(WindowFacts f, string reason, IReadOnlyList<string>? blocked = null)
    {
        var v = EyeRules.Check(f, blocked ?? None);
        Assert.False(v.Look);
        Assert.Equal(reason, v.Reason);
    }

    [Fact]
    public void AnOrdinaryWindow_SheMayLook()
    {
        var v = EyeRules.Check(Notepad(), None);
        Assert.True(v.Look);
        Assert.Equal(EyeRules.Ok, v.Reason);
        Assert.True(EyeRules.Check(Chrome("Sahar - GitHub - Google Chrome"), None).Look);
    }

    [Fact]
    public void HerOwnWindows_HiddenOnes_AndTheDesktop_AreNeverLookedAt()
    {
        No(Notepad() with { Hers = true }, "hers");
        No(Notepad() with { Visible = false }, "hidden");
        No(new WindowFacts { Exe = "explorer.exe", Class = "Progman", PasswordFocused = false }, "desktop");
        No(new WindowFacts { Exe = "explorer.exe", Class = "WorkerW", PasswordFocused = false }, "desktop");
        No(new WindowFacts { Exe = "explorer.exe", Class = "Shell_TrayWnd", PasswordFocused = false }, "desktop");
        No(new WindowFacts { Exe = "", Class = "Notepad", PasswordFocused = false }, "unsure");   // whose window? unknown
    }

    [Theory]
    [InlineData(@"C:\Windows\SystemApps\Microsoft.LockApp_cw5n1h2txyewy\LockApp.exe")]
    [InlineData(@"C:\Windows\System32\LogonUI.exe")]
    [InlineData(@"C:\Windows\System32\consent.exe")]
    [InlineData(@"C:\Windows\System32\CredentialUIBroker.exe")]
    public void TheLockScreen_AndWindowsSecurityPrompts_AreNeverLookedAt(string exe) =>
        No(new WindowFacts { Exe = exe, Class = "Windows.UI.Core.CoreWindow", Title = "", PasswordFocused = false }, "locked");

    [Fact]
    public void ALockedSession_IsNeverLookedAt() => No(Notepad() with { Locked = true }, "locked");

    [Theory]
    [InlineData(@"C:\Program Files\KeePassXC\KeePassXC.exe")]
    [InlineData(@"C:\Users\him\AppData\Local\1Password\app\8\1Password.exe")]
    [InlineData(@"C:\Program Files\Bitwarden\Bitwarden.exe")]
    [InlineData(@"C:\Program Files\Proton\Pass\ProtonPass.exe")]
    [InlineData("Dashlane.exe")]
    [InlineData("pwsafe.exe")]
    public void PasswordManagers_AreNeverLookedAt(string exe) =>
        No(new WindowFacts { Exe = exe, Class = "x", Title = "Vault", PasswordFocused = false }, "password-manager");

    [Theory]
    [InlineData("Password Manager - Google Chrome")]
    [InlineData("كلمات المرور - Google Chrome")]
    [InlineData("Passwords — Mozilla Firefox")]
    public void ABrowsersOwnPasswordPage_IsNeverLookedAt(string title) => No(Chrome(title), "password-manager");

    [Fact]
    public void AFocusedPasswordField_AnywhereStopsHer() => No(Notepad() with { PasswordFocused = true }, "password-field");

    [Fact]
    public void AnUnknownFocus_IsDoubt_SoSheDoesNotLook() => No(Notepad() with { PasswordFocused = null }, "unsure");

    [Theory]
    [InlineData("New Incognito tab - Google Chrome (Incognito)")]
    [InlineData("[InPrivate] New tab - Microsoft\u200b Edge")]
    [InlineData("Mozilla Firefox Private Browsing")]
    [InlineData("Search — Tor Browser")]
    [InlineData("New Tab - Brave (Private)")]
    [InlineData("نافذة خاصة - Firefox")]
    [InlineData("علامة تبويب جديدة للتصفح المتخفي - Google Chrome")]
    public void PrivateBrowserWindows_AreNeverLookedAt(string title) => No(Chrome(title), "private");

    [Fact]
    public void ABrowserWithoutATitle_IsDoubt() { No(Chrome(null), "unsure"); No(Chrome("   "), "unsure"); }

    [Theory]
    [InlineData("Al Rajhi Online - Google Chrome")]
    [InlineData("Online Banking | Riyad Bank - Google Chrome")]
    [InlineData("مصرف الراجحي - تسجيل")]
    [InlineData("البنك الأهلي السعودي")]
    [InlineData("بالبنك - Microsoft Edge")]
    [InlineData("Checkout - Amazon.sa - Google Chrome")]
    [InlineData("PayPal: Summary - Google Chrome")]
    [InlineData("صفحة الدفع - noon")]
    [InlineData("Payment details — Mozilla Firefox")]
    [InlineData("STC Pay")]
    [InlineData("شام كاش")]
    [InlineData("Billing - Stripe Dashboard")]
    [InlineData("Binance - Wallet")]
    public void BankingAndPaymentPages_AreNeverLookedAt(string title) => No(Chrome(title), "bank");

    [Theory]
    [InlineData(@"C:\Program Files\AlRajhi\AlRajhiBank.exe")]
    [InlineData(@"C:\Users\him\AppData\Local\PayPal\paypal.exe")]
    public void BankingApps_AreNeverLookedAt(string exe) =>
        No(new WindowFacts { Exe = exe, Class = "x", Title = "Home", PasswordFocused = false }, "bank");

    [Theory]
    [InlineData("Sign in - Google Accounts - Google Chrome")]
    [InlineData("تسجيل الدخول - Microsoft Edge")]
    [InlineData("Log in to GitHub")]
    public void LoginPages_AreDoubt_SoSheDoesNotLook(string title) => No(Chrome(title), "login");

    [Fact]
    public void BankLikeWordsInsideOtherWords_DoNotBlockAnOrdinaryPage()
    {
        Assert.True(EyeRules.Check(Chrome("Embankment walk photos - Google Chrome"), None).Look);
        Assert.True(EyeRules.Check(Chrome("Visage design ideas - Google Chrome"), None).Look);
        Assert.True(EyeRules.Check(Notepad("payday-ideas.txt - Notepad"), None).Look);
    }

    [Fact]
    public void HisBlocklist_ByProgramName_StopsHer()
    {
        No(Notepad(), "blocked", ["notepad"]);
        No(Notepad(), "blocked", ["Notepad.exe"]);
        No(Notepad(), "blocked", [@"C:\Windows\notepad.exe"]);
        Assert.True(EyeRules.Check(Notepad(), ["whatsapp"]).Look);
    }

    /// <summary>24/12, measured on Chrome 159 and Edge 159: an Incognito window's title says nothing of it; the browser's own frame does.</summary>
    [Theory]
    [InlineData("page - Google Chrome (Incognito)")]
    [InlineData("page - Google Chrome (التصفح المتخفي)")]
    [InlineData("page - Microsoft Edge (InPrivate)")]
    public void APrivateWindow_IsToldByTheBrowsersOwnFrame(string frame) => No(Chrome("page - Google Chrome") with { Frame = frame }, "private");

    [Fact]
    public void AFrameThatSaysNothing_IsFine_OneThatCannotBeRead_IsDoubt()
    {
        Assert.True(EyeRules.Check(Chrome("page - Google Chrome") with { Frame = "page - Google Chrome" }, None).Look);
        No(Chrome("page - Google Chrome") with { Frame = null }, "unsure");
    }

    [Theory]
    [InlineData("Progman", true)]
    [InlineData("WorkerW", true)]
    [InlineData("Shell_TrayWnd", true)]
    [InlineData("Shell_SecondaryTrayWnd", true)]
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData("CabinetWClass", false)]
    public void TheDesktopAndTheTaskbar_AreNoWindowOfHis(string cls, bool shell) => Assert.Equal(shell, EyeRules.IsDesktop(cls));

    [Fact]
    public void TheVerdict_HoldsNoTitle()
    {
        var v = EyeRules.Check(Chrome("Al Rajhi Online - Google Chrome"), None);
        Assert.DoesNotContain("Rajhi", v.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.True(EyeRules.Reasons.Contains(v.Reason));
    }
}

/// <summary>0.24: her words around «شو عالشاشة؟» say why she does not look, never what is there.</summary>
public sealed class EyesWordsTests
{
    [Fact]
    public void EveryRefusal_HasKindWords_AndNoneNamesTheWindow()
    {
        foreach (var r in EyeRules.Reasons.Where(r => r != EyeRules.Ok))
        {
            var line = EyesWords.Refused(r);
            Assert.False(string.IsNullOrWhiteSpace(line), r);
            Assert.DoesNotContain(r, line);
        }
        Assert.Contains("بنك", EyesWords.Refused("bank"));
        Assert.Contains("خاص", EyesWords.Refused("private"));
    }

    [Fact]
    public void OnlineAsk_NamesWhereItGoes_AndAgreesWithHim()
    {
        Assert.Contains("OpenRouter", EyesWords.AskOnline(false));
        Assert.EndsWith("موافق؟", EyesWords.AskOnline(false));
        Assert.EndsWith("موافقة؟", EyesWords.AskOnline(true));
        Assert.Equal("ما وافقت، تمام. ما بعتت شي.", EyesWords.Declined);   // bug 18's words
        Assert.Equal(EyesWords.NoEyes, EyesWords.Failed("no-eyes"));
        Assert.Equal(EyesWords.NoWindow, EyesWords.Failed("moved"));
    }
}
