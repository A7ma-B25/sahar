using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>Audit 2026-12-12: a box that refuses the write (access denied) never throws out of a count or a key save.</summary>
public class OnlineSaveTests
{
    private sealed class DeniedBox : ISecretBox
    {
        public byte[]? Read(string name) => null;
        public void Write(string name, ReadOnlySpan<byte> data) => throw new UnauthorizedAccessException("denied");
        public void Delete(string name) { }
    }

    [Fact]
    public void ADeniedWrite_CountsInMemory_NeverThrows()
    {
        var s = new OnlineState(new DeniedBox(), () => new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.FromHours(3)));
        s.Count("groq");
        s.Exhaust("groq");
        Assert.True(s.Exhausted("groq"));
    }
}
