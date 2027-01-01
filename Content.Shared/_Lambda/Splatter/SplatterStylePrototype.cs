using Content.Shared._Lambda.Particles;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._Lambda.Splatter;

[Prototype]
public sealed partial class SplatterStylePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<ParticleEffectPrototype>> Droplets = new();

    [DataField]
    public ProtoId<ParticleEffectPrototype>? Mist;

    [DataField]
    public int MistCount = 12;

    [DataField]
    public List<ProtoId<ParticleEffectPrototype>> Chunks = new();

    [DataField]
    public Color? Color;

    [DataField]
    public float ColorBlend;

    [DataField]
    public List<SplatterSpeckle> Speckles = new();

    [DataField]
    public float SpeckleChance = 1f;

    [DataField]
    public float ParticleSpeckleChance;

    [DataField]
    public Color DryTint = Robust.Shared.Maths.Color.White;

    [DataField]
    public Color? DryColor;

    [DataField]
    public float DryColorBlend;

    [DataField]
    public TimeSpan DryTime = TimeSpan.FromMinutes(5);

    [DataField]
    public float Opacity = 1f;

    [DataField]
    public float Gloss = 1f;

    [DataField]
    public float Gravity = 9f;

    [DataField]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    [DataField]
    public bool Blood;

    [DataField]
    public BleedingSplatterSettings Bleeding = new();
}

[DataRecord]
public partial record struct SplatterSpeckle()
{
    [DataField(required: true)]
    public Color Color { get; private set; }

    [DataField]
    public float Weight { get; private set; } = 1f;
}

[DataRecord]
public sealed partial record BleedingSplatterSettings()
{
    [DataField]
    public float UpdateInterval = 0.1f;

    [DataField]
    public float GushThreshold = 2.5f;

    [DataField]
    public float HitMinDamage = 3f;

    [DataField]
    public float SharpBleedRatio = 0.25f;

    [DataField]
    public float RangedDistance = 2f;

    [DataField]
    public float ExitOffset = 0.14f;

    [DataField]
    public int BackSpatterCount = 2;

    [DataField]
    public float BurstMinVolume = 20f;

    [DataField]
    public float MinDropVolume = 0.02f;

    [DataField]
    public float HitMinScale = 0.8f;

    [DataField]
    public float HitMaxScale = 1.05f;

    [DataField]
    public float HitMaxScaleDamage = 40f;

    [DataField]
    public float BurstScale = 1.2f;

    [DataField]
    public float HitMemory = 1.5f;

    [DataField]
    public float IdleTimeout = 5f;

    [DataField]
    public float HitMinSharpness = 0.25f;

    [DataField]
    public float HitDropCountPerDamage = 0.3f;

    [DataField]
    public int HitMinDropCount = 2;

    [DataField]
    public int HitMaxDropCount = 10;

    [DataField]
    public float HitBloodPerDamage = 0.035f;

    [DataField]
    public float HitMaxBlood = 1.6f;

    [DataField]
    public float HitReachBase = 0.4f;

    [DataField]
    public float HitReachPerDamage = 0.03f;

    [DataField]
    public float HitMaxReach = 1.8f;

    [DataField]
    public float HitMistDamageScale = 40f;

    [DataField]
    public float HitMinMist = 0.15f;

    [DataField]
    public float HitMaxMist = 0.9f;

    [DataField]
    public float BurstCountPerVolume = 7f;

    [DataField]
    public int BurstMinCount = 14;

    [DataField]
    public int BurstMaxCount = 38;

    [DataField]
    public float BurstBloodPerVolume = 0.04f;

    [DataField]
    public float BurstMaxBlood = 6f;

    [DataField]
    public float GushCountPerVolume = 1.7f;

    [DataField]
    public int GushMinCount = 3;

    [DataField]
    public int GushMaxCount = 12;

    [DataField]
    public float GushBloodFraction = 0.85f;

    [DataField]
    public float GushReachBase = 0.45f;

    [DataField]
    public float GushReachPerVolume = 0.08f;

    [DataField]
    public float GushMaxReach = 1.4f;

    [DataField]
    public float GushBloodFactorMin = 0.7f;

    [DataField]
    public float GushBloodFactorScale = 0.3f;

    [DataField]
    public float ReservoirBleedFactor = 2f;

    [DataField]
    public float ReservoirBleedOffset = 0.5f;
}

