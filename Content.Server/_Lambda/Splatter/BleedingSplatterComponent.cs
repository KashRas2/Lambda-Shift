using System.Numerics;
using Content.Shared.FixedPoint;

namespace Content.Server._Lambda.Splatter;

[RegisterComponent]
public sealed partial class BleedingSplatterComponent : Component
{
    [ViewVariables]
    public FixedPoint2 LastReservoir;

    [ViewVariables]
    public TimeSpan LastBleedTick;

    [ViewVariables]
    public bool HasInitialized;

    [ViewVariables]
    public Vector2 LastHitDirection;

    [ViewVariables]
    public TimeSpan LastHitTime;

    [ViewVariables]
    public TimeSpan IdleSince;
}
