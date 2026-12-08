namespace Sahar.Core.Mind.Eyes;

/// <summary>Bug 6 step 5: which window «شو على الشاشة؟» looks at. His front window; with her chat in front, the window he
/// was on before, while it is still shown; else the top window of his still shown (the one under her chat). 0: none.
/// The rules (<see cref="EyeRules"/>) still judge the window picked. Pure.</summary>
public static class EyeTarget
{
    public static nint Pick(nint fg, bool fgHers, nint remembered, Func<nint, bool> shown, IEnumerable<nint> hisTopFirst)
    {
        if (fg != 0 && !fgHers) return fg;
        if (remembered != 0 && shown(remembered)) return remembered;
        return hisTopFirst.FirstOrDefault(shown);
    }
}
