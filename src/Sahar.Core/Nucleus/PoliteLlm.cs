using System.Diagnostics;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Nucleus;

/// <summary>
/// Her brain as the seven use it: there is one, and he comes first. While he talks with her their call waits; when he begins in the middle of
/// one it is cut, and asked again from its start after him (no call of theirs has an effect by itself).
/// </summary>
/// <param name="brain">The brain, asked for again at each try: it may have been let go or moved while they waited.</param>
/// <param name="waits">He is with her, her instructions are being read, or she was put away: nothing of theirs runs.</param>
/// <param name="used">Before each call and after it: her server read something else since her own instructions.</param>
/// <param name="limit">For one call alone; the time they wait for him does not count.</param>
public sealed class PoliteLlm(Func<CancellationToken, Task<ILlm?>> brain, Func<bool> waits, Action used, TimeSpan look, TimeSpan limit) : ILlm
{
    public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
    {
        for (int lost = 0; ;)
        {
            while (waits()) await Task.Delay(look, ct);
            var llm = await brain(ct) ?? throw new MindRuntimeException("model-missing");
            using var cut = CancellationTokenSource.CreateLinkedTokenSource(ct);
            used();
            long since = Stopwatch.GetTimestamp();
            var call = llm.CompleteAsync(request, partial, cut.Token);
            try
            {
                while (await Task.WhenAny(call, Task.Delay(look, ct)) != call)
                {
                    ct.ThrowIfCancellationRequested();
                    if (waits()) cut.Cancel();
                    else if (!cut.IsCancellationRequested && Stopwatch.GetElapsedTime(since) > limit) throw new TimeoutException();
                }
                return await call;
            }
            catch (OperationCanceledException) when (cut.IsCancellationRequested && !ct.IsCancellationRequested) { }   // his turn: again after it
            catch (MindRuntimeException) when (waits() || lost++ == 0) { }   // her server went from under it: once more
            finally
            {
                cut.Cancel();
                _ = call.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                used();
            }
        }
    }
}
