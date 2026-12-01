using Sahar.Core.Text;
using Xunit;

namespace Sahar.Core.Tests.Text;

/// <summary>0.26.1 (#6): the owner reads Western digits 0-9 everywhere; Arabic-Indic / Persian digits only ever come IN.</summary>
public class DigitsTests
{
    [Theory]
    [InlineData("\u0662\u0665:\u0660\u0664", "25:04")]
    [InlineData("\u06F2\u06F5", "25")]
    [InlineData("12:05", "12:05")]
    [InlineData("\u0664\u0662\u066A", "42%")]
    [InlineData("\u0664\u066B\u0669\u0668", "4.98")]
    [InlineData("بعد \u0664\u0662 د", "بعد 42 د")]
    public void Shown_MapsIndicAndPersianToLatin(string input, string shown) => Assert.Equal(shown, Digits.Shown(input));

    [Fact]
    public void ForChat_NoLongerTurnsDigitsIndic() => Assert.Equal("بعد 5 دقايق", Digits.ForChat("بعد 5 دقايق"));

    [Fact]
    public void Format_IsLatinInBothLanguages()
    {
        Assert.Equal("42", Digits.Format(42, Sahar.Core.Settings.UiLanguage.Arabic));
        Assert.Equal("42", Digits.Format(42, Sahar.Core.Settings.UiLanguage.English));
    }
}
