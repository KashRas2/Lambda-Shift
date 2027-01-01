using Content.Shared.Chemistry.Components;

namespace Content.Shared._Lambda.Stains;

[ByRefEvent]
public readonly record struct ReagentTouchedEvent(EntityUid Target, Solution Solution);
