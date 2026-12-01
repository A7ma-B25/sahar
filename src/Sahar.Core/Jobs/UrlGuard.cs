using System.Net;
using System.Net.Sockets;

namespace Sahar.Core.Jobs;

/// <summary>
/// Pure checks for the verification fetch (spec §9): https only, and never a private, loopback, link-local or otherwise
/// non-public address. The caller applies <see cref="AddressOk"/> after DNS and after every redirect.
/// </summary>
public static class UrlGuard
{
    /// <summary>https and absolute — a relative Uri has no scheme to read, so it is refused.</summary>
    public static bool SchemeOk(Uri u) => u.IsAbsoluteUri && u.Scheme == Uri.UriSchemeHttps;

    /// <summary>Task 18 «افتح المصدر»: an https link to a public host — an address literal must pass <see cref="AddressOk"/>; a name
    /// must have a dot and not be <c>localhost</c> or under <c>.localhost</c>, <c>.local</c>, <c>.internal</c>, <c>.lan</c>, <c>.home.arpa</c>.</summary>
    public static bool PublicHost(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || !SchemeOk(u) || u.UserInfo.Length > 0) return false;
        if (u.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6)
            return IPAddress.TryParse(u.Host.Trim('[', ']'), out var ip) && AddressOk(ip);
        if (u.HostNameType != UriHostNameType.Dns) return false;
        var host = u.IdnHost.TrimEnd('.').ToLowerInvariant();
        if (!host.Contains('.') || host == "localhost") return false;
        return !new[] { ".localhost", ".local", ".internal", ".lan", ".home.arpa" }.Any(x => host.EndsWith(x, StringComparison.Ordinal));
    }

    public static bool AddressOk(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return false;
        var b = a.GetAddressBytes();
        if (a.AddressFamily == AddressFamily.InterNetwork) return V4Ok(b[0], b[1]);
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return false;

        if (Zero(b, 0, 12)) return AddressOk(new IPAddress(b[12..]));                       // ::a.b.c.d (IPv4-compatible), ::, ::1
        if (b[0] == 0 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B)                      // 64:ff9b::/96 NAT64 embeds a v4
            return Zero(b, 4, 8) && AddressOk(new IPAddress(b[12..]));                      // 64:ff9b:1::/48 (local-use NAT64) refused
        if (b[0] == 0x20 && b[1] == 0x02) return AddressOk(new IPAddress(b[2..6]));         // 2002::/16 6to4 embeds a v4
        return !(a.Equals(IPAddress.IPv6Any)                                                // ::
              || b[0] == 0xFF                                                               // ff00::/8 multicast
              || (b[0] & 0xFE) == 0xFC                                                      // fc00::/7 ULA
              || (b[0] == 0xFE && (b[1] & 0xC0) is 0x80 or 0xC0));                          // fe80::/10 link-local, fec0::/10 site-local
    }

    private static bool V4Ok(byte b0, byte b1) =>
        !(b0 == 0                                       // 0.0.0.0/8
       || b0 == 10                                      // 10/8
       || (b0 == 172 && b1 is >= 16 and <= 31)          // 172.16/12
       || (b0 == 192 && b1 == 168)                      // 192.168/16
       || (b0 == 169 && b1 == 254)                      // link-local
       || (b0 == 100 && b1 is >= 64 and <= 127)         // CGNAT 100.64/10
       || b0 >= 224);                                   // 224/4 multicast, 240/4 reserved, 255.255.255.255 broadcast

    private static bool Zero(byte[] b, int from, int count)
    {
        for (var i = from; i < from + count; i++) if (b[i] != 0) return false;
        return true;
    }
}
