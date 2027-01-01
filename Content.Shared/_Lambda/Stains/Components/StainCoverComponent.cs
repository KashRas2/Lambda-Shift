using Robust.Shared.GameStates;

namespace Content.Shared._Lambda.Stains.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class StainCoverComponent : Component
{
    [DataField]
    public List<string> Slots = new();
}
