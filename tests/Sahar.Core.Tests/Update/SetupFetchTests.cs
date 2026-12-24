using System.Net;
using System.Security.Cryptography;
using Sahar.Core.Update;

namespace Sahar.Core.Tests.Update;

/// <summary>0.19.1 (owner, 2026-11-29: "every time the internet gets weak the update starts again from zero"): the setup
/// download continues where it stopped — within one try (Range) and across tries (the part file stays).</summary>
public sealed class SetupFetchTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-upd-").FullName;
    private readonly byte[] _body = RandomNumberGenerator.GetBytes(400_000);
    private const string Url = "https://github.com/A7ma-B25/sahar/releases/download/test-build/Sahar-Setup.exe";
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Part => Path.Combine(_dir, "Sahar-Setup.exe.part");
    private static SetupFetch Fetch(Hub hub, int dry = 6) =>
        new(hub, (_, _) => true) { Wait = (_, _) => Task.CompletedTask, MaxDryTries = dry, ReadTimeout = TimeSpan.FromSeconds(5) };

    [Fact]
    public async Task Drops_ContinueFromWhereTheyStopped()
    {
        var hub = new Hub(_body) { CutEvery = 70_000 };   // the connection drops every 70 KB
        long n = await Fetch(hub).RunAsync(Url, Part, null, default);
        Assert.Equal(_body.Length, n);
        Assert.Equal(_body, File.ReadAllBytes(Part));
        Assert.True(hub.Requests >= 6);
        Assert.All(hub.Ranges.Skip(1), r => Assert.True(r > 0));   // every retry asked for the rest only
        Assert.Equal(_body.Length, hub.Served);                     // no byte was fetched twice
    }

    [Fact]
    public async Task APartFromAnEarlierTry_IsContinued()
    {
        File.WriteAllBytes(Part, _body[..150_000]);
        var hub = new Hub(_body);
        await Fetch(hub).RunAsync(Url, Part, null, default);
        Assert.Equal(150_000, hub.Ranges.Single());
        Assert.Equal(_body, File.ReadAllBytes(Part));
    }

    [Fact]
    public async Task AWholeAnswerToARange_StartsOver()
    {
        File.WriteAllBytes(Part, RandomNumberGenerator.GetBytes(150_000));   // an old, different setup
        var hub = new Hub(_body) { IgnoreRange = true };
        await Fetch(hub).RunAsync(Url, Part, null, default);
        Assert.Equal(_body, File.ReadAllBytes(Part));
    }

    [Fact]
    public async Task AlreadyComplete_416_IsDone()
    {
        File.WriteAllBytes(Part, _body);
        var hub = new Hub(_body);
        Assert.Equal(_body.Length, await Fetch(hub).RunAsync(Url, Part, null, default));
        Assert.Equal(_body, File.ReadAllBytes(Part));
    }

    [Fact]
    public async Task NoProgress_GivesUp_ButKeepsThePart()
    {
        var hub = new Hub(_body) { CutEvery = 50_000, DeadAfter = 100_000 };   // then nothing gets through
        await Assert.ThrowsAnyAsync<IOException>(() => Fetch(hub, dry: 3).RunAsync(Url, Part, null, default));
        Assert.Equal(100_000, new FileInfo(Part).Length);
        hub.DeadAfter = null;
        hub.CutEvery = null;
        await Fetch(hub).RunAsync(Url, Part, null, default);   // the next try (UpdateTool's) continues
        Assert.Equal(_body, File.ReadAllBytes(Part));
    }

    /// <summary>1ج #41: a full disk is not «مشكلة نت»: it is told at once, as itself, and the part stays.</summary>
    [Theory]
    [InlineData(UpdateFailures.DiskFull)]
    [InlineData(UpdateFailures.HandleDiskFull)]
    public async Task AFullDisk_IsNotTheNetwork(int hresult)
    {
        var hub = new Hub(_body);
        int waits = 0;
        var fetch = new SetupFetch(hub, (_, _) => true) { Wait = (_, _) => { waits++; return Task.CompletedTask; } };
        var e = await Assert.ThrowsAsync<IOException>(() => fetch.RunAsync(Url, Part, (done, _) => { if (done > 0) throw new IOException("full", hresult); }, default));
        Assert.Equal(UpdateFailure.DiskFull, UpdateFailures.Classify(e.GetType().Name, e.HResult));
        Assert.Equal((1, 0), (hub.Requests, waits));
        Assert.True(File.Exists(Part));
    }

    [Fact]
    public async Task ServerBusy_IsRetried_NotFound_IsNot()
    {
        var hub = new Hub(_body) { StatusOnce = HttpStatusCode.ServiceUnavailable };
        await Fetch(hub).RunAsync(Url, Part, null, default);
        Assert.Equal(_body, File.ReadAllBytes(Part));

        File.Delete(Part);
        var gone = new Hub(_body) { Status = HttpStatusCode.NotFound };
        var e = await Assert.ThrowsAsync<SetupFetchRefused>(() => Fetch(gone).RunAsync(Url, Part, null, default));
        Assert.Contains("404", e.Message);
        Assert.Equal(1, gone.Requests);
    }

    [Fact]
    public async Task Refuses_TooBig_AndHopsOutsideTheRules()
    {
        var hub = new Hub(_body);
        await Assert.ThrowsAsync<SetupFetchRefused>(() => new SetupFetch(hub, (_, _) => true) { MaxBytes = 100_000 }.RunAsync(Url, Part, null, default));
        await Assert.ThrowsAsync<SetupFetchRefused>(() => new SetupFetch(hub, (_, _) => false).RunAsync(Url, Part, null, default));
    }

    [Fact]
    public async Task Progress_CountsTheWholeFile()
    {
        File.WriteAllBytes(Part, _body[..100_000]);
        var seen = new List<(long Done, long? Total)>();
        await Fetch(new Hub(_body)).RunAsync(Url, Part, (d, t) => seen.Add((d, t)), default);
        Assert.Equal((100_000L, (long?)_body.Length), seen[0]);
        Assert.Equal((_body.Length, (long?)_body.Length), seen[^1]);
    }

    private sealed class Hub(byte[] body) : HttpMessageHandler
    {
        public long? CutEvery, DeadAfter;
        public bool IgnoreRange;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public HttpStatusCode? StatusOnce;
        public int Requests;
        public long Served;
        public List<long> Ranges = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Requests++;
            if (StatusOnce is { } once) { StatusOnce = null; return Task.FromResult(new HttpResponseMessage(once)); }
            if (Status != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(Status));
            long from = 0;
            if (req.Headers.Range?.Ranges.FirstOrDefault() is { From: { } f } && !IgnoreRange) { from = f; Ranges.Add(f); }
            if (from >= body.Length) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
            long end = body.Length;
            if (CutEvery is { } c) end = Math.Min(end, from + c);
            if (DeadAfter is { } d) end = Math.Min(end, Math.Max(from, d));
            var slice = body[(int)from..(int)end];
            Served += slice.Length;
            var resp = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new StreamContent(end < body.Length ? new Breaking(slice) : new MemoryStream(slice)),
            };
            resp.Content.Headers.ContentLength = body.Length - from;
            return Task.FromResult(resp);
        }
    }

    private sealed class Breaking(byte[] data) : MemoryStream(data)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            int n = await base.ReadAsync(buffer, ct);
            return n > 0 ? n : throw new IOException("reset");
        }
    }
}
