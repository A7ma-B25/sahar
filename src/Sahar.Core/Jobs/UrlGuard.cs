using System.Net;
using System.Net.Sockets;

namespace Sahar.Core.Jobs;

/// <summary>
/// Pure checks for the verification fetch (spec §9): https only, and never a private, loopback or link-local address.
/// The caller applies <see cref="AddressOk"/> after DNS and after every redirect.
/// </summary>
public static class UrlGuard
{
    public static bool SchemeOk(Uri u) => u.Scheme == Uri.UriSchemeHttps;

    public static bool AddressOk(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return false;
        var b = a.GetAddressBytes();
        if (a.AddressFamily == AddressFamily.InterNetwork)
            return !(b[0] == 0                                          // 0.0.0.0/8
                  || b[0] == 10                                         // 10/8
                  || (b[0] == 172 && b[1] is >= 16 and <= 31)           // 172.16/12
                  || (b[0] == 192 && b[1] == 168)                       // 192.168/16
                  || (b[0] == 169 && b[1] == 254)                       // link-local
                  || (b[0] == 100 && b[1] is >= 64 and <= 127));        // CGNAT 100.64/10
        if (a.AddressFamily == AddressFamily.InterNetworkV6)
            return !(a.Equals(IPAddress.IPv6Any)                        // ::
                  || (b[0] & 0xFE) == 0xFC                              // fc00::/7 ULA
                  || (b[0] == 0xFE && (b[1] & 0xC0) == 0x80));          // fe80::/10 link-local
        return false;
    }
}
