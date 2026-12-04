using System.Net;
using System.Net.Sockets;
using System.Text;
using Sahar.Lab;

namespace GateProbe.Tests;

internal static class GateClient
{
    public static string Auth(string password) =>
        "Proxy-Authorization: Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(WebGate.UserName + ":" + password)) + "\r\n";

    public static string Connect(WebGate g, string target) => $"CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n{Auth(g.Password)}\r\n";

    /// <summary>Sends one raw request, reads until the header ends or the gate closes. Status 0: closed with no answer.</summary>
    public static async Task<(int Status, string Head, TcpClient Client)> Ask(WebGate g, string request, int waitMs = 5000)
    {
        var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, g.Port, TestContext.Current.CancellationToken);
        var s = c.GetStream();
        using var t = new CancellationTokenSource(waitMs);
        var head = new StringBuilder();
        try
        {
            await s.WriteAsync(Encoding.UTF8.GetBytes(request), t.Token);
            var one = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await s.ReadAsync(one, t.Token) == 1) head.Append((char)one[0]);
        }
        catch (IOException) { }
        var text = head.ToString();
        return (text.StartsWith("HTTP/1.1 ", StringComparison.Ordinal) ? int.Parse(text.AsSpan(9, 3)) : 0, text, c);
    }
}
