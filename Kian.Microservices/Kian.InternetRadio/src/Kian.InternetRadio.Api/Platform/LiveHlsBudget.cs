namespace Kian.InternetRadio.Api.Platform;
// Global per-process bound. Each in-flight request can buffer up to 16 MiB plus copies.
internal sealed class LiveHlsBudget
{
    internal const int Maximum=4;
    private readonly SemaphoreSlim slots=new(Maximum,Maximum);
    internal bool TryEnter()=>slots.Wait(0);
    internal void Exit()=>slots.Release();
}
