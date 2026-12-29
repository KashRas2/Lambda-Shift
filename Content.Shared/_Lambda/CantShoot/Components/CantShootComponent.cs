using Content.Shared.Whitelist;

namespace Content.Shared._Lambda.CantShoot;

[RegisterComponent]
public sealed partial class CantShootComponent : Component
{
    [DataField]
    public string? Popup;

    [DataField]
    public EntityWhitelist? Whitelist;
}
