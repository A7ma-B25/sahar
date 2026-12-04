namespace Sahar.Core.Open;

/// <summary>0.32.1 «افتحي» with no question: only his own line, typed or spoken here. Never Claude's door (or «تجربة Claude»),
/// never a line from outside (his phone, a routine, an initiative, a page, a file). Pure.</summary>
public static class OpenRules
{
    public static bool Allowed(bool link, bool outside) => !link && !outside;
}
