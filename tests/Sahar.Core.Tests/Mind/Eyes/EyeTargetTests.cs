using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>Bug 6 step 5 (his laptop, 07/12): «شو على الشاشة؟» typed in her chat looked at the window he was on before,
/// which had since gone (a closed Start menu, a minimised window) and was refused as hidden while Chrome stood in view.</summary>
public sealed class EyeTargetTests
{
    private const nint Chrome = 11, Code = 12, Gone = 13, Hers = 99;
    private static readonly HashSet<nint> Shown = [Chrome, Code];
    private static bool IsShown(nint h) => Shown.Contains(h);

    [Fact]
    public void HisFrontWindow_IsTheTarget() =>
        Assert.Equal(Code, EyeTarget.Pick(Code, fgHers: false, remembered: Chrome, IsShown, [Chrome, Code]));

    [Fact]
    public void HerChatInFront_TheWindowHeWasOn_WhileItIsStillShown() =>
        Assert.Equal(Code, EyeTarget.Pick(Hers, fgHers: true, remembered: Code, IsShown, [Chrome, Code]));

    [Fact]
    public void TheRememberedWindowWentAway_TheTopWindowOfHisStillShown()
    {
        Assert.Equal(Chrome, EyeTarget.Pick(Hers, fgHers: true, remembered: Gone, IsShown, [Gone, Chrome, Code]));
        Assert.Equal(Chrome, EyeTarget.Pick(Hers, fgHers: true, remembered: 0, IsShown, [Chrome, Code]));
    }

    [Fact]
    public void NothingOfHisShown_NoTarget() =>
        Assert.Equal(0, EyeTarget.Pick(Hers, fgHers: true, remembered: Gone, IsShown, [Gone]));
}
