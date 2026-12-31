namespace Content.Shared._Lambda.Stains.Components;

[RegisterComponent]
public sealed partial class ShowerComponent : Component
{
    public TimeSpan NextWash;
    public TimeSpan WashInterval = TimeSpan.FromSeconds(1);

    [DataField]
    public float WashRadius = 1.5f;

    [DataField]
    public float WashFraction = 0.25f;
}
