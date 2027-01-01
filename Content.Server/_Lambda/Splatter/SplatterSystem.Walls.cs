using System.Numerics;
using Content.Shared._Lambda.Splatter;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Lambda.Splatter;

public sealed partial class SplatterSystem
{
    private static readonly EntProtoId WallSplatterPrototype = "WallSplatter";

    private void PlaceWallDrop(PendingSplat splat, MapGridComponent grid, TimeSpan now)
    {
        if (splat.Solution.Volume <= FixedPoint2.Zero
        || !TryGetWall(splat.Grid, grid, splat.Tile, out var wall))
            return;

        Entity<WallSplatterComponent>? wallSplatter = null;
        var query = EntityQueryEnumerator<WallSplatterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.ParentUid != wall)
                continue;

            wallSplatter = (uid, comp);
            break;
        }

        if (wallSplatter is null)
        {
            var uid = SpawnAttachedTo(WallSplatterPrototype, new EntityCoordinates(wall, Vector2.Zero));
            if (!TryComp<WallSplatterComponent>(uid, out var comp))
            {
                Del(uid);
                return;
            }

            wallSplatter = (uid, comp);
        }

        var splatter = wallSplatter.Value;
        splatter.Comp.Face = splat.Face;
        var drop = splat.Drop with
        {
            Color = GetPaletteIndex(splatter.Comp.Palette, splatter.Comp.Drops, splatter.Comp.MaxPalette, splat.Color),
            Time = now,
        };

        splatter.Comp.NextIndex = AddDrop(splatter.Comp.Drops, splatter.Comp.NextIndex, splatter.Comp.MaxDrops, drop);
        Dirty(splatter);
        AddVolume(splatter.Owner, splatter.Comp.Solution, splatter.Comp.KeepVolume, splat.Solution);
    }
}
