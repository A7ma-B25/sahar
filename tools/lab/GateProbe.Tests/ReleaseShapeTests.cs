using System.Reflection;
using Sahar.Lab;

namespace GateProbe.Tests;

/// <summary>The seam (fake resolver, fake dialer) must not exist in a Release build: no constructor takes a function.
/// Compiled in Debug too, where it must find the seam, so the check is known to be able to see one.</summary>
public class ReleaseShapeTests
{
    [Fact]
    public void Only_a_debug_build_has_a_way_to_change_where_the_gate_connects()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        // The limits only. Anything else a constructor takes, or a settable function, is a way in.
        bool ctor = typeof(WebGate).GetConstructors(all).SelectMany(c => c.GetParameters()).Any(p => p.ParameterType != typeof(GateLimits));
        bool settable = typeof(WebGate).GetProperties(all).Any(p => p.CanWrite)
            || typeof(WebGate).GetFields(all).Any(f => typeof(Delegate).IsAssignableFrom(f.FieldType));
#if GATE_TEST_SEAM
        Assert.True(ctor || settable);
#else
        Assert.False(ctor);
        Assert.False(settable);
#endif
    }

    [Theory]
    [InlineData("127.0.0.1:443")]
    [InlineData("[::1]:443")]
    [InlineData("localhost:443")]
    [InlineData("10.0.0.1:443")]
    public async Task The_release_gate_refuses_the_basics_with_the_real_resolver(string target)
    {
        using var g = new WebGate(new GateLimits());
        Assert.Equal(403, (await GateClient.Ask(g, GateClient.Connect(g, target))).Status);
    }
}
