using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._Lambda;

public sealed partial class ErrorFallbackSystem : EntitySystem
{
    [Dependency] private IResourceCache _resourceCache = default!;

    private const string LambdaErrorPath = "/Textures/_Lambda/error.rsi";
    private static readonly ResPath FallbackPath = new("/Textures/error.rsi");

    public override void Initialize()
    {
        base.Initialize();

        try
        {
            var lambdaError = _resourceCache.GetResource<RSIResource>(LambdaErrorPath, useFallback: false);
            _resourceCache.CacheResource(FallbackPath, lambdaError);
        }
        catch
        {
            Log.Warning("Failed to cache new error RSI at {PATH}, using default fallback", FallbackPath);
        }
    }
}
