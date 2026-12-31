using Robust.Shared.GameStates;

namespace Content.Shared._Lambda.Stains.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class UvLightComponent : Component
{
    [DataField]
    public float Range = 3.5f;

    [DataField]
    public Angle Cone = Angle.FromDegrees(40);

    [DataField]
    public float NearRange = 0.8f;
}
