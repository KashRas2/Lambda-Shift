using Content.Shared._Lambda.Splatter;
using Robust.Shared.Player;

namespace Content.Client._Lambda.Splatter;

public sealed partial class BleedingSplatterSystem : SharedBleedingSplatterSystem
{
    [Dependency] private ISharedPlayerManager _player = default!;

    protected override bool ShouldSimulate(EntityUid uid, EntityUid predictor)
    {
        return predictor == _player.LocalEntity;
    }
}
