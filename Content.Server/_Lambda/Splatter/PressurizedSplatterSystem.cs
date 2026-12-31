using Content.Shared._Lambda.Splatter;
using Content.Shared.Chemistry.Components;

namespace Content.Server._Lambda.Splatter;

public sealed partial class PressurizedSplatterSystem : SharedPressurizedSplatterSystem
{
    [Dependency] private ThrownSplashSystem _thrownSplash = default!;

    protected override void Soak(EntityUid container, EntityUid? target, Solution solution)
    {
        _thrownSplash.MarkSprayed(container);
    }
}
