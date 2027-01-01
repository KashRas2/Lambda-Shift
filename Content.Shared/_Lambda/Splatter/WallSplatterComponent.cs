using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._Lambda.Splatter;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WallSplatterComponent : Component
{
    [DataField]
    public string Solution = "splatter";

    [DataField]
    public int MaxDrops;

    [DataField]
    public int MaxPalette = 3;

    [DataField]
    public FixedPoint2 KeepVolume = 1;

    [ViewVariables, AutoNetworkedField]
    public Vector2i Face;

    [ViewVariables, AutoNetworkedField]
    public List<SplatterDrop> Drops = new();

    [ViewVariables, AutoNetworkedField]
    public List<SplatterColor> Palette = new();

    [ViewVariables, AutoNetworkedField]
    public int NextIndex;
}
