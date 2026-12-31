using System.Numerics;
using Content.Shared._Lambda.Stains.Components;
using Robust.Shared.Map;

namespace Content.Shared._Lambda.Stains.Systems;

public static class UvBeam
{
    public static bool Contains(MapCoordinates origin, Vector2 facing, UvLightComponent uv, MapCoordinates target)
    {
        if (origin.MapId != target.MapId)
            return false;

        var offset = target.Position - origin.Position;
        var distance = offset.Length();
        if (distance <= uv.NearRange)
            return true;

        if (distance > uv.Range)
            return false;

        return Vector2.Dot(offset / distance, facing) >= MathF.Cos((float) uv.Cone.Theta);
    }
}
