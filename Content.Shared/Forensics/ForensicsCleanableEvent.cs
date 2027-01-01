namespace Content.Shared.Forensics;

[ByRefEvent]
public record struct ForensicsCleanableEvent(bool Cleanable = false);
