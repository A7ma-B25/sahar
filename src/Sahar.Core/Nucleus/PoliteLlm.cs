using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Nucleus;

/// <summary>
/// Her brain as the seven use it: there is one, and he comes first. While he talks with her their call waits; when he begins in the middle of
/// one it is cut, and asked again from its start after him (no call of theirs has an effect by itself).
/// </summary>
/// <param name="heTalks">A turn of his is running or waiting.</param>
/// <param name="used">After each call: her server read something else since her own instructions.</param>
public sealed class PoliteLlm(ILlm inner, Func<bool> heTalks, Action used, TimeSpan look) : ILlm
{
    public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
    {
        while (true)
        {
            while (heTalks()) await Task.Delay(look, ct);
            using var cut = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var call = inner.CompleteAsync(request, partial, cut.Token);
            try
            {
                while (await Task.WhenAny(call, Task.Delay(look, ct)) != call)
                {
                    ct.ThrowIfCancellationRequested();
                    if (heTalks()) cut.Cancel();
                }
                return await call;
            }
            catch (OperationCanceledException) when (cut.IsCancellationRequested && !ct.IsCancellationRequested) { }   // his turn: again after it
            finally
            {
                cut.Cancel();
                _ = call.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                used();
            }
        }
    }
}
