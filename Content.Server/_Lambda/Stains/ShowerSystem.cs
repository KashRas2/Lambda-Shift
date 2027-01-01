using Content.Shared._Lambda.Stains.Components;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._Lambda.Stains;

public sealed partial class ShowerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private StainSystem _stains = default!;

    private readonly HashSet<EntityUid> _nearby = [];

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ShowerComponent, ItemToggleComponent, TransformComponent>();
        while (query.MoveNext(out var _, out var shower, out var toggle, out var transform))
        {
            if (!toggle.Activated || now < shower.NextWash)
                continue;

            shower.NextWash = now + shower.WashInterval;
            _nearby.Clear();
            _lookup.GetEntitiesInRange(transform.Coordinates, shower.WashRadius, _nearby, LookupFlags.Dynamic | LookupFlags.Sundries);

            foreach (var target in _nearby)
            {
                if (!_container.IsEntityInContainer(target))
                {
                    _stains.WashEntity(target, shower.WashFraction, shower.WashFraction / 2, shower.WashFraction / 2);
                }
            }
        }
    }
}
