using Content.Server.Radiation.Systems;
using Content.Shared.Radiation.Components;
using Content.Server._Lambda.Radiation.Systems;

namespace Content.Server.Radiation.Components;

/// <summary>
///     Marks component that receive radiation from <see cref="RadiationSourceComponent"/>.
/// </summary>
[RegisterComponent]
[Access(typeof(RadiationSystem), typeof(GammaRadiationSystem))] // Lambda-Tweak : RadiationUpdt
public sealed partial class RadiationReceiverComponent : Component
{
    // Lambda-Tweak : RadiationUpdt
    /// <summary>
    ///     Current Beta radiation value in rads per second.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public float BetaRadiation;

    /// <summary>
    ///     Current Gamma radiation value in rads per second.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public float GammaRadiation;
    // Lambda-Tweak : RadiationUpdt
}

