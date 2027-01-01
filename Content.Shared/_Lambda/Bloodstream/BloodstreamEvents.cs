namespace Content.Shared._Lambda.Bloodstream;

public sealed class StoppedTakingBloodlossDamageEvent : EntityEventArgs;

public sealed class GetBloodlossDamageMultiplierEvent(float multiplier = 1f) : EntityEventArgs
{
    public float Multiplier = multiplier;
}

[ByRefEvent]
public readonly record struct BleedingHitEvent(float BleedDamage, float Damage, EntityUid? Origin);

[ByRefEvent]
public readonly record struct BloodBurstEvent(float Volume);
