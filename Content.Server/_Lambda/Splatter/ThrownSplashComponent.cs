using System.Numerics;

namespace Content.Server._Lambda.Splatter;

[RegisterComponent]
public sealed partial class ThrownSplashComponent : Component
{
    [ViewVariables]
    public Vector2 Velocity;

    [ViewVariables]
    public Vector2? Bounce;

    [ViewVariables]
    public TimeSpan BounceTime;

    [ViewVariables]
    public TimeSpan NextDrip;

    [ViewVariables]
    public TimeSpan LastSeen;

    [ViewVariables]
    public TimeSpan? Sprayed;
}
