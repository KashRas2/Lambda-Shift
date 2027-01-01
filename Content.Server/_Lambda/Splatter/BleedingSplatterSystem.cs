using System.Numerics;
using Content.Shared._Lambda.Bloodstream;
using Content.Shared._Lambda.Splatter;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Random;

namespace Content.Server._Lambda.Splatter;

public sealed partial class BleedingSplatterSystem : SharedBleedingSplatterSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    private EntityQuery<BleedingSplatterComponent> _stateQuery;

    private float _accumulator;

    private BleedingSplatterSettings BleedingSettings => ProtoMan.Index<SplatterStylePrototype>(BloodStyle).Bleeding;

    public override void Initialize()
    {
        base.Initialize();

        _stateQuery = GetEntityQuery<BleedingSplatterComponent>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < BleedingSettings.UpdateInterval)
            return;

        _accumulator = 0f;
        var now = Timing.CurTime;

        var query = EntityQueryEnumerator<BloodstreamComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var blood, out var xform))
        {
            if (!_stateQuery.TryComp(uid, out var state))
            {
                if (blood.BleedAmount <= 0f)
                    continue;

                state = EnsureComp<BleedingSplatterComponent>(uid);
            }

            TrackReservoir(uid, blood, state, xform, now);
        }
    }

    protected override bool ShouldSimulate(EntityUid uid, EntityUid predictor)
    {
        return true;
    }

    protected override Solution TakeDripBlood(EntityUid uid, BloodstreamComponent blood, float rate, int drops)
    {
        if (!_solution.TryGetSolution(uid, blood.BloodTemporarySolutionName, out var reservoir, out var solution))
            return new Solution();

        var secondsLeft = MathF.Max(0.2f, (float)(blood.NextUpdate - Timing.CurTime).TotalSeconds);
        var perDrop = solution.Volume.Float() / MathF.Max(1f, rate * secondsLeft);
        return TakeBlood(uid, blood, reservoir.Value, perDrop * drops, drops);
    }

    protected override Solution TakeSpurtBlood(EntityUid uid, BloodstreamComponent blood, int count)
    {
        if (!_solution.TryGetSolution(uid, blood.BloodTemporarySolutionName, out var reservoir, out var solution))
            return new Solution();

        return TakeBlood(uid, blood, reservoir.Value, solution.Volume.Float() * 0.3f, count);
    }

    [SubscribeLocalEvent]
    private void OnBleedingHit(Entity<BloodstreamComponent> ent, ref BleedingHitEvent args)
    {
        if (args.Origin is not { } origin
        || args.BleedDamage <= 0f
        || args.Damage <= 0f
        || ent.Comp.MaxBleedAmount <= 0f)
            return;

        var settings = BleedingSettings;
        var sharpness = Math.Clamp(args.BleedDamage / args.Damage / settings.SharpBleedRatio, settings.HitMinSharpness, 1f);
        var damage = args.Damage * sharpness;
        if (damage < settings.HitMinDamage)
            return;

        var now = Timing.CurTime;
        var xform = Transform(ent);
        var direction = Vector2.Zero;
        if (origin != ent.Owner && !TerminatingOrDeleted(origin))
        {
            direction = XformSystem.GetWorldPosition(xform) - XformSystem.GetWorldPosition(origin);
        }

        var ranged = direction.LengthSquared() > settings.RangedDistance * settings.RangedDistance;
        direction = direction.LengthSquared() > 0.0001f ? Vector2.Normalize(direction) : _random.NextAngle().ToVec();

        var state = EnsureComp<BleedingSplatterComponent>(ent);
        state.LastHitDirection = direction;
        state.LastHitTime = now;
        state.IdleSince = now;
        InitializeState(ent, state);

        if (!_solution.TryGetSolution(ent.Owner, ent.Comp.BloodSolutionName, out var bloodEnt, out _)
        || !HasBlood(ent))
            return;

        var count = Math.Clamp((int)(damage * settings.HitDropCountPerDamage * BloodFactor(ent)), settings.HitMinDropCount, settings.HitMaxDropCount);
        var pool = TakeBlood(ent, ent.Comp, bloodEnt.Value, MathF.Min(damage * settings.HitBloodPerDamage, settings.HitMaxBlood), count);
        if (!Splatter.TryCreateSpray(ent, BloodStyle, BloodColor(ent.Comp), pool, _random.Next(), out var spray))
            return;

        var standing = !Standing.IsDown(ent.Owner);
        var anchor = standing
            ? new Vector2(spray.NextFloat(-0.08f, 0.08f), spray.NextFloat(0f, 0.14f))
            : LyingAnchor(spray);
        var (localGround, height) = WoundOrigin(anchor, standing);
        var ground = spray.ToWorld(localGround);
        var reach = MathF.Min(settings.HitReachBase + damage * settings.HitReachPerDamage, settings.HitMaxReach);
        var scale = settings.HitMinScale
                    + (settings.HitMaxScale - settings.HitMinScale)
                    * MathF.Min(damage / settings.HitMaxScaleDamage, 1f);

        if (ranged)
        {
            var exit = ground + direction * settings.ExitOffset;
            AddCone(spray, exit, height, direction, 0.28f, count, 0.35f, MathF.Min(reach * 1.4f, 2.4f), 0.08f, 0.14f, 0.03f, scale);
            AddCone(spray, ground - direction * settings.ExitOffset, height, -direction, 0.6f, settings.BackSpatterCount, 0.15f, 0.45f, 0.06f, 0.14f, 0f);
            ground = exit;
        }
        else
        {
            AddCone(spray, ground, height, direction, 0.45f, count, 0.25f, reach, 0.1f, 0.16f, 0.08f, scale);
        }

        LaunchSpray(
            spray,
            ground,
            height,
            direction,
            Math.Clamp(damage / settings.HitMistDamageScale, settings.HitMinMist, settings.HitMaxMist));
    }

    [SubscribeLocalEvent]
    private void OnBloodBurst(Entity<BloodstreamComponent> ent, ref BloodBurstEvent args)
    {
        var settings = BleedingSettings;
        if (args.Volume < settings.BurstMinVolume)
            return;

        var count = Math.Clamp(
            (int)(args.Volume / settings.BurstCountPerVolume),
            settings.BurstMinCount,
            settings.BurstMaxCount);
        var pool = Reference(ent.Comp).Clone();
        pool.ScaleTo(FixedPoint2.New(MathF.Min(args.Volume * settings.BurstBloodPerVolume, settings.BurstMaxBlood)));

        if (!Splatter.TryCreateSpray(ent, BloodStyle, BloodColor(ent.Comp), pool, _random.Next(), out var spray))
            return;

        var ground = spray.ToWorld(new Vector2(0f, -0.1f));
        const float height = 0.32f;
        AddCone(spray, ground, height, _random.NextAngle().ToVec(), MathF.PI, count, 0.3f, 2.4f, 0.2f, 0.2f, 0.3f, settings.BurstScale);
        spray.Chunks = 12;
        LaunchSpray(spray, ground, height, Vector2.Zero, 1f);
    }

    private void TrackReservoir(
        EntityUid uid,
        BloodstreamComponent blood,
        BleedingSplatterComponent state,
        TransformComponent xform,
        TimeSpan now)
    {
        if (blood.BleedAmount > 0f)
        {
            state.IdleSince = now;
        }
        else if (now - state.IdleSince > TimeSpan.FromSeconds(BleedingSettings.IdleTimeout))
        {
            RemCompDeferred<BleedingSplatterComponent>(uid);
            return;
        }

        if (xform.GridUid == null
            || Containers.IsEntityOrParentInContainer(uid, xform: xform)
            || !_solution.TryGetSolution(uid, blood.BloodTemporarySolutionName, out var reservoirEnt, out var reservoir))
            return;

        InitializeState((uid, blood), state);

        var expected = FixedPoint2.Zero;
        if (blood.NextUpdate != state.LastBleedTick)
        {
            state.LastBleedTick = blood.NextUpdate;
            expected = FixedPoint2.New(
                blood.BleedAmount * BleedingSettings.ReservoirBleedFactor + BleedingSettings.ReservoirBleedOffset);
        }

        var excess = reservoir.Volume - state.LastReservoir - expected;
        if (excess >= BleedingSettings.GushThreshold && HasBlood(uid))
        {
            Gush(uid, blood, state, reservoirEnt.Value, excess.Float(), now);
        }

        state.LastReservoir = reservoir.Volume;
    }

    private void InitializeState(Entity<BloodstreamComponent> ent, BleedingSplatterComponent state)
    {
        if (state.HasInitialized)
            return;

        state.HasInitialized = true;
        state.LastBleedTick = ent.Comp.NextUpdate;
        state.LastReservoir = _solution.TryGetSolution(ent.Owner, ent.Comp.BloodTemporarySolutionName, out _, out var reservoir)
            ? reservoir.Volume
            : FixedPoint2.Zero;
    }

    private void Gush(EntityUid uid, BloodstreamComponent blood, BleedingSplatterComponent state, Entity<SolutionComponent> reservoir, float amount, TimeSpan now)
    {
        var direction = RecentHitDirection(state, now, BleedingSettings) ?? _random.NextAngle().ToVec();
        var factor = BloodFactor(uid);
        var settings = BleedingSettings;
        var count = Math.Clamp(
            (int)(amount * settings.GushCountPerVolume * factor),
            settings.GushMinCount,
            settings.GushMaxCount);
        var pool = TakeBlood(uid, blood, reservoir, amount * settings.GushBloodFraction, count);
        if (!Splatter.TryCreateSpray(uid, BloodStyle, BloodColor(blood), pool, _random.Next(), out var spray))
            return;

        var standing = !Standing.IsDown(uid);
        var anchor = standing ? new Vector2(0f, 0.06f) : LyingAnchor(spray);
        var (localGround, height) = WoundOrigin(anchor, standing);
        var ground = spray.ToWorld(localGround);

        var reach = MathF.Min(settings.GushReachBase + amount * settings.GushReachPerVolume, settings.GushMaxReach)
                    * (settings.GushBloodFactorMin + settings.GushBloodFactorScale * factor);
        AddCone(spray, ground, height, direction, 0.8f, count, 0.2f, reach, 0.18f, 0.22f, 0.12f);
        LaunchSpray(spray, ground, height, direction, Math.Clamp(amount / 7f, 0.2f, 0.9f));
    }

    private Solution TakeBlood(EntityUid uid, BloodstreamComponent blood, Entity<SolutionComponent> source, float amount, int drops)
    {
        var take = FixedPoint2.Min(FixedPoint2.New(MathF.Max(0f, amount)), source.Comp.Solution.Volume);
        var pool = take > FixedPoint2.Zero ? _solution.SplitSolution(source, take) : new Solution();

        var minimum = FixedPoint2.New(BleedingSettings.MinDropVolume * drops);
        if (pool.Volume < minimum
            && _solution.TryGetSolution(uid, blood.BloodSolutionName, out var bloodEnt, out var bloodSolution)
            && bloodEnt.Value.Owner != source.Owner)
        {
            var extra = FixedPoint2.Min(minimum - pool.Volume, bloodSolution.Volume);
            if (extra > FixedPoint2.Zero)
            {
                pool.AddSolution(_solution.SplitSolution(bloodEnt.Value, extra), ProtoMan);
            }
        }

        return pool;
    }

    private static Vector2? RecentHitDirection(
        BleedingSplatterComponent state,
        TimeSpan now,
        BleedingSplatterSettings settings)
    {
        if (now - state.LastHitTime > TimeSpan.FromSeconds(settings.HitMemory)
            || state.LastHitDirection == Vector2.Zero)
            return null;

        return state.LastHitDirection;
    }

    private void LaunchSpray(SplatterSpray spray, Vector2 ground, float height, Vector2 direction, float mist)
    {
        spray.Direction = direction;
        spray.EmitOffset = ground;
        spray.EmitHeight = height;
        spray.Mist = mist;
        Splatter.Launch(spray);
    }
}
