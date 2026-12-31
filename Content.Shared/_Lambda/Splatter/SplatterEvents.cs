using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;

namespace Content.Shared._Lambda.Splatter;

[ByRefEvent]
public record struct PressurizedSolutionSprayedEvent(EntityUid Container, EntityUid? Target, Solution Solution);

[ByRefEvent]
public record struct SplashSpillEvent(EntityUid Entity, Solution Solution);

[ByRefEvent]
public record struct SolutionSplashedOnEvent(EntityUid User, EntityUid Target, Solution Solution);

[ByRefEvent]
public record struct VomitedEvent(EntityUid Uid, Solution Solution);

[ByRefEvent]
public record struct SplatterCleanedEvent(EntityUid Target, FixedPoint2 Amount, FixedPoint2 BeforeVolume);
