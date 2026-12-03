namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed class HlsSegmentConcurrency(IConfiguration configuration) : IDisposable
{
    private readonly SemaphoreSlim slots=new(Math.Clamp(configuration.GetValue("Storage:HlsSegmentConcurrency",8),1,64));
    public bool TryEnter()=>slots.Wait(0);
    public void Exit()=>slots.Release();
    public void Dispose()=>slots.Dispose();
}
