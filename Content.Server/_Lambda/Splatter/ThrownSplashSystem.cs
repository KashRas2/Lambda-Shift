using System.Numerics;
using Content.Server.Fluids.EntitySystems;
using Content.Server._Lambda.Stains;
using Content.Shared._Lambda.Fluids;
using Content.Shared._Lambda.Splatter;
using Content.Shared._Lambda.Stains;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Lambda.Splatter;

public sealed partial class ThrownSplashSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SplatterSystem _splatter = default!;
    [Dependency] private StainSystem _stains = default!;

    private const float DripVolume = 0.12f;
    private const float DripHeight = 0.35f;
    private const float SplashFraction = 0.25f;
    private const float SplashMax = 8f;
    private const float SplashMin = 0.5f;
    private const float ForwardShare = 0.7f;
    private const float BounceShare = 0.6f;
    private const float ConeSpread = 0.55f;
    private const float ProbeDistance = 0.35f;
    private const float ProbeRadius = 0.3f;
    private const float MeleeSplashFloorShare = 0.15f;
    private const float MeleeSplashFloorMax = 1f;
    private const float MeleeHitTransferProportion = 0.25f;
    private const float MeleeBloodTransfer = 0.5f;
    private const float Height = 0.35f;

    private static readonly TimeSpan DripInterval = TimeSpan.FromSeconds(0.09);
    private static readonly TimeSpan BounceMemory = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan Forget = TimeSpan.FromSeconds(2);

    private readonly HashSet<EntityUid> _probe = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ThrownItemComponent, SpillableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var spillable, out var xform))
        {
            if (!spillable.SpillWhenThrown
                || _openable.IsClosed(uid)
                || !_solution.TryGetSolution(uid, spillable.SolutionName, out var solutionEnt, out var solution)
                || solution.Volume <= FixedPoint2.Zero)
                continue;

            var tracker = EnsureComp<ThrownSplashComponent>(uid);
            tracker.LastSeen = now;
            if (TryComp<PhysicsComponent>(uid, out var body) && body.LinearVelocity.LengthSquared() > 0.04f)
            {
                tracker.Velocity = body.LinearVelocity;
            }

            if (now < tracker.NextDrip || xform.GridUid == null)
                continue;

            tracker.NextDrip = now + DripInterval;
            var pool = _solution.SplitSolution(solutionEnt.Value, FixedPoint2.Min(FixedPoint2.New(DripVolume), solution.Volume));
            if (!_splatter.TryCreateSpray(uid, _splatter.StyleFor(pool), pool.GetColor(_proto), pool, _random.Next(), out var spray))
                continue;

            spray.Inherit = 1f;
            var land = new Vector2(spray.NextFloat(-0.08f, 0.08f), spray.NextFloat(-0.08f, 0.08f));
            spray.Add(land, DripHeight, spray.Origin + land, MathF.Sqrt(2f * DripHeight / 9f), spray.Prob(0.6f) ? SplatterShape.Drip : SplatterShape.Drop);
            _splatter.Launch(spray);
        }

        var trackers = EntityQueryEnumerator<ThrownSplashComponent>();
        while (trackers.MoveNext(out var uid, out var tracker))
        {
            if (now - tracker.LastSeen > Forget && !HasComp<ThrownItemComponent>(uid))
            {
                RemCompDeferred<ThrownSplashComponent>(uid);
            }
        }
    }

    public void MarkSprayed(EntityUid uid)
    {
        var tracker = EnsureComp<ThrownSplashComponent>(uid);
        tracker.Sprayed = _timing.CurTime;
        tracker.LastSeen = _timing.CurTime;
    }

    [SubscribeLocalEvent(before: [typeof(PuddleSystem)])]
    private void OnLand(Entity<ThrownItemComponent> ent, ref LandEvent args)
    {
        if (!TryComp<SpillableComponent>(ent, out var spillable)
            || !spillable.SpillWhenThrown
            || _openable.IsClosed(ent.Owner)
            || !_solution.TryGetSolution(ent.Owner, spillable.SolutionName, out _, out var solution))
            return;

        var spill = new SplashSpillEvent(ent.Owner, solution);
        OnSplashSpill(ref spill);
    }

    [SubscribeLocalEvent]
    private void OnThrowHit(ref ThrowDoHitEvent args)
    {
        if (!HasComp<SpillableComponent>(args.Thrown) || TerminatingOrDeleted(args.Target))
            return;

        var tracker = EnsureComp<ThrownSplashComponent>(args.Thrown);
        var away = _transform.GetWorldPosition(args.Thrown) - _transform.GetWorldPosition(args.Target);
        if (away.LengthSquared() < 0.0001f)
        {
            away = -tracker.Velocity;
        }

        if (away.LengthSquared() < 0.0001f)
            return;

        tracker.Bounce = Vector2.Normalize(away);
        tracker.BounceTime = _timing.CurTime;
    }

    private void OnSplashSpill(ref SplashSpillEvent args)
    {
        var solution = args.Solution;
        if (solution.Volume < FixedPoint2.New(SplashMin) || TerminatingOrDeleted(args.Entity))
            return;

        var now = _timing.CurTime;
        Vector2? direction = null;
        var bounce = false;
        if (TryComp<ThrownSplashComponent>(args.Entity, out var tracker))
        {
            if (tracker.Sprayed == now)
                return;

            if (tracker.Bounce is { } recorded && now - tracker.BounceTime < BounceMemory)
            {
                direction = recorded;
                bounce = true;
            }
            else if (tracker.Velocity.LengthSquared() > 0.01f)
            {
                direction = Vector2.Normalize(tracker.Velocity);
                if (HitSomething(args.Entity, direction.Value))
                {
                    direction = -direction.Value;
                    bounce = true;
                }
            }
        }

        var amount = MathF.Min(solution.Volume.Float() * SplashFraction, SplashMax);
        var pool = solution.SplitSolution(FixedPoint2.New(amount));
        if (!_splatter.TryCreateSpray(args.Entity, _splatter.StyleFor(pool), pool.GetColor(_proto), pool, _random.Next(), out var spray))
        {
            solution.AddSolution(pool, _proto);
            return;
        }

        var count = Math.Clamp((int)(amount * 2.2f), 4, 18);
        var reach = MathF.Min(0.6f + amount * 0.12f, 2f);
        var height = bounce ? 0.3f : 0.12f;
        var share = bounce ? BounceShare : ForwardShare;
        var baseAngle = direction is { } dir ? MathF.Atan2(dir.Y, dir.X) : 0f;

        for (var i = 0; i < count; i++)
        {
            var angle = direction != null && spray.Prob(share)
                ? baseAngle + (spray.NextFloat() - spray.NextFloat()) * ConeSpread
                : spray.NextFloat() * MathF.Tau;
            var distance = 0.15f + reach * MathF.Sqrt(spray.NextFloat());
            var target = spray.Origin + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
            var shape = distance > 0.6f ? SplatterShape.Streak : spray.Prob(0.3f) ? SplatterShape.Splat : SplatterShape.Drop;
            spray.Add(Vector2.Zero, height, target, 0.1f + distance * 0.2f, shape);
        }

        spray.Direction = direction ?? Vector2.Zero;
        spray.EmitHeight = height;
        spray.Mist = 0.2f;
        _splatter.Launch(spray);
    }

    private void OnSplashedOn(ref SolutionSplashedOnEvent args)
    {
        if (args.Solution.Volume <= FixedPoint2.Zero || TerminatingOrDeleted(args.Target))
            return;

        var touched = new ReagentTouchedEvent(args.Target, args.Solution);
        RaiseLocalEvent(ref touched);

        var userPosition = _transform.GetWorldPosition(args.User);
        var toTarget = _transform.GetWorldPosition(args.Target) - userPosition;
        var distance = toTarget.Length();
        if (distance < 0.05f)
            return;

        var direction = toTarget / distance;
        var amount = FixedPoint2.Min(args.Solution.Volume * MeleeSplashFloorShare, FixedPoint2.New(MeleeSplashFloorMax));
        var pool = args.Solution.SplitSolution(amount);
        if (!_splatter.TryCreateSpray(args.User, _splatter.StyleFor(pool), pool.GetColor(_proto), pool, _random.Next(), out var spray))
        {
            args.Solution.AddSolution(pool, _proto);
            return;
        }

        var ground = direction * 0.3f;
        var count = Math.Clamp((int)(args.Solution.Volume.Float() * 0.6f) + 4, 5, 12);
        var baseAngle = MathF.Atan2(direction.Y, direction.X);
        for (var i = 0; i < count; i++)
        {
            var angle = baseAngle + (spray.NextFloat() - spray.NextFloat()) * 0.45f;
            var reach = distance + spray.NextFloat(-0.25f, 0.45f);
            var target = spray.Origin + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * MathF.Max(0.3f, reach);
            var shape = reach > distance + 0.2f ? SplatterShape.Streak : spray.Prob(0.4f) ? SplatterShape.Drop : SplatterShape.Drip;
            spray.Add(ground, Height, target, 0.1f + reach * 0.15f, shape);
        }

        spray.Direction = direction;
        spray.EmitOffset = ground;
        spray.EmitHeight = Height;
        spray.Mist = 0.15f;
        _splatter.Launch(spray);
    }

    [SubscribeLocalEvent(before: [typeof(PuddleSystem)])]
    private void OnMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (args.IsHit)
        {
            foreach (var hit in args.HitEntities)
            {
                if (!TryComp<BloodstreamComponent>(hit, out var bloodstream)
                    || bloodstream.BleedAmount <= 0f
                    || !_solution.TryGetSolution(hit, bloodstream.BloodSolutionName, out _, out var blood))
                    continue;

                _stains.Stain(ent.Owner, blood, MeleeBloodTransfer);
                break;
            }
        }

        if (args.Handled
            || !TryComp<SpillableComponent>(ent, out var spillable)
            || !_solution.TryGetDrainableSolution(ent.Owner, out _, out var solution))
            return;

        var hitCount = 0;
        foreach (var hit in args.HitEntities)
        {
            if (HasComp<ReactiveComponent>(hit) || HasComp<ItemComponent>(hit))
            {
                hitCount++;
            }
        }

        if (hitCount == 0)
            return;

        var totalSplit = FixedPoint2.Min(solution.MaxVolume * MeleeHitTransferProportion, solution.Volume);
        if (TryComp<SolutionTransferComponent>(ent, out var transfer))
        {
            totalSplit = FixedPoint2.Min(transfer.TransferAmount, solution.Volume);
        }

        totalSplit = FixedPoint2.Min(totalSplit, spillable.MaxMeleeSpillAmount);
        if (totalSplit <= FixedPoint2.Zero)
            return;

        var splashedPool = solution.SplitSolution(totalSplit);
        var perTarget = totalSplit / hitCount;
        var remainingTargets = hitCount;
        foreach (var hit in args.HitEntities)
        {
            if (!HasComp<ReactiveComponent>(hit) && !HasComp<ItemComponent>(hit))
                continue;

            var amount = remainingTargets == 1
                ? splashedPool.Volume
                : FixedPoint2.Min(perTarget, splashedPool.Volume);
            var splashedSolution = splashedPool.SplitSolution(amount);
            remainingTargets--;
            var splashedOn = new SolutionSplashedOnEvent(args.User, hit, splashedSolution);
            OnSplashedOn(ref splashedOn);
        }
    }

    private bool HitSomething(EntityUid uid, Vector2 direction)
    {
        var coords = _transform.GetMapCoordinates(uid).Offset(direction * ProbeDistance);
        _probe.Clear();
        _lookup.GetEntitiesInRange(coords.MapId, coords.Position, ProbeRadius, _probe, LookupFlags.Dynamic | LookupFlags.Static);
        foreach (var other in _probe)
        {
            if (other == uid)
                continue;

            if (HasComp<MobStateComponent>(other))
                return true;

            if (TryComp<PhysicsComponent>(other, out var body)
            && body.BodyType == Robust.Shared.Physics.BodyType.Static
            && body.Hard
            && (body.CollisionLayer & (int)CollisionGroup.Impassable) != 0)
                return true;
        }

        return false;
    }
}
