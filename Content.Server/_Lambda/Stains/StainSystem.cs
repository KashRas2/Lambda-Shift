using System.Numerics;
using Content.Server.Chemistry.TileReactions;
using Content.Server._Lambda.Splatter;
using Content.Server.Atmos.Components;
using Content.Shared._Lambda.Fluids;
using Content.Shared._Lambda.Splatter;
using Content.Shared._Lambda.Stains;
using Content.Shared._Lambda.Stains.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Player;

namespace Content.Server._Lambda.Stains;

public sealed partial class StainSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SplatterSystem _splatter = default!;
    [Dependency] private TagSystem _tag = default!;

    private const float MinIntensity = 0.01f;
    private const float FlickFraction = 0.65f;
    private const float TouchStainFraction = 0.5f;
    private const float TouchStainMax = 10f;
    private const float BodyCapacity = 35f;
    private const float ResidueShare = 0.85f;
    private const float TouchWashPerUnit = 0.1f;

    private static readonly TimeSpan FlickCooldown = TimeSpan.FromSeconds(1.5);
    private static readonly SoundSpecifier FlickSound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg",
        AudioParams.Default.WithVolume(-6f).WithVariation(0.15f));
    private static readonly ProtoId<TagPrototype> DnaSolutionScannable = "DNASolutionScannable";

    private static readonly (string Slot, float Weight)[] BodyLayers =
    {
        ("outerClothing", 1f),
        ("jumpsuit", 0.85f),
        ("back", 0.9f),
        ("belt", 0.9f),
        ("neck", 0.9f),
        ("suitstorage", 0.8f),
        ("gloves", 0.6f),
        ("shoes", 0.35f),
    };

    private static readonly (string Slot, float Weight)[] HandLayers =
    {
        ("gloves", 1f),
        ("outerClothing", 0.25f),
        ("jumpsuit", 0.2f),
    };

    private static readonly (string Slot, float Weight)[] FeetLayers =
    {
        ("shoes", 1f),
        ("jumpsuit", 0.25f),
        ("outerClothing", 0.15f),
    };

    private static readonly (string Slot, float Weight)[] HeadLayers =
    {
        ("head", 1f),
        ("mask", 1f),
        ("eyes", 0.8f),
        ("neck", 0.4f),
    };

    private static readonly string[] BodyCover = { "outerClothing", "jumpsuit" };
    private static readonly string[] HandCover = { "gloves" };
    private static readonly string[] FeetCover = { "shoes" };
    private static readonly string[] HeadCover = { "head", "mask" };
    private static readonly string[] HandSlots = { "gloves" };
    private static readonly string[] FaceSlots = { "head", "mask", "eyes" };
    private static readonly string[] SealedSuitCovers = { "jumpsuit", "shoes" };
    private static readonly string[] SealedHelmetCovers = { "mask", "eyes" };

    private const float CoveredSkinWeight = 0.35f;

    private readonly HashSet<EntityUid> _nearby = new();
    private readonly HashSet<string> _covered = new();

    private EntityQuery<StainableComponent> _stainQuery;
    private EntityQuery<ItemComponent> _itemQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<InventoryComponent> _inventoryQuery;

    public override void Initialize()
    {
        base.Initialize();

        _stainQuery = GetEntityQuery<StainableComponent>();
        _itemQuery = GetEntityQuery<ItemComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _inventoryQuery = GetEntityQuery<InventoryComponent>();
    }

    public bool Stains(ReagentPrototype reagent)
    {
        return reagent.EvaporationSpeed <= FixedPoint2.Zero && !Cleans(reagent);
    }

    private static bool Cleans(ReagentPrototype reagent)
    {
        foreach (var reaction in reagent.TileReactions)
        {
            if (reaction is CleanTileReaction)
                return true;
        }

        return false;
    }

    public bool CanHoldStain(EntityUid uid)
    {
        return _itemQuery.HasComp(uid) || _mobQuery.HasComp(uid);
    }

    public bool Stain(EntityUid target, Solution source, float amount)
    {
        if (amount <= 0f || source.Volume <= FixedPoint2.Zero || !CanHoldStain(target))
            return false;

        var staining = new Solution();
        foreach (var (reagent, quantity) in source.Contents)
        {
            if (_proto.TryIndex(reagent.Prototype, out var prototype) && Stains(prototype))
            {
                staining.AddReagent(reagent, quantity);
            }
        }

        if (staining.Volume <= FixedPoint2.Zero)
            return false;

        staining.ScaleTo(FixedPoint2.Min(FixedPoint2.New(amount), staining.Volume));

        if (!_stainQuery.TryComp(target, out var component))
        {
            component = AddComp<StainableComponent>(target);
            component.MaxVolume = FixedPoint2.New(Capacity(target));
        }

        if (!_mobQuery.HasComp(target))
        {
            AddDna((target, component), staining);
        }

        component.Reagents.AddSolution(staining, _proto);
        if (component.Reagents.Volume > component.MaxVolume)
        {
            component.Reagents.ScaleTo(component.MaxVolume);
        }

        UpdateAppearance((target, component));
        return true;
    }

    private float Capacity(EntityUid uid)
    {
        if (_mobQuery.HasComp(uid) || HasComp<ClothingComponent>(uid) || !_itemQuery.TryComp(uid, out var item))
            return BodyCapacity;

        return item.Size.Id switch
        {
            "Tiny" => 4f,
            "Small" => 7f,
            "Normal" => 12f,
            "Large" => 18f,
            "Huge" => 25f,
            _ => 30f,
        };
    }

    public void StainMob(EntityUid mob, Solution source, float amount, StainRegion region)
    {
        var (layers, cover) = Layers(region);
        foreach (var (slot, weight) in layers)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var worn))
            {
                Stain(worn.Value, source, amount * weight);
            }
        }

        var covered = false;
        foreach (var slot in cover)
        {
            covered |= _inventory.TryGetSlotEntity(mob, slot, out _);
        }

        Stain(mob, source, covered ? amount * CoveredSkinWeight : amount);
    }

    public void StainAt(EntityCoordinates coordinates, float radius, Solution source, float amount, EntityUid? exclude = null)
    {
        _nearby.Clear();
        _lookup.GetEntitiesInRange(coordinates, radius, _nearby, LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var uid in _nearby)
        {
            if (uid == exclude)
                continue;

            if (_inventoryQuery.HasComp(uid))
            {
                StainMob(uid, source, amount, StainRegion.Body);
            }
            else
            {
                Stain(uid, source, amount);
            }
        }
    }

    public float Wash(EntityUid target, float fraction)
    {
        if (!_stainQuery.TryComp(target, out var component) || component.Reagents.Volume <= FixedPoint2.Zero)
            return 0f;

        var before = component.Reagents.Volume.Float();
        var bloodBefore = BloodVolume(component.Reagents);
        fraction = Math.Clamp(fraction, 0f, 1f);
        if (fraction >= 1f)
        {
            component.Reagents.RemoveAllSolution();
        }
        else
        {
            component.Reagents.ScaleSolution(1f - fraction);
        }

        if (component.Reagents.Volume < FixedPoint2.New(0.05f))
        {
            component.Reagents.RemoveAllSolution();
        }

        var bloodRemoved = bloodBefore - BloodVolume(component.Reagents);
        if (bloodRemoved > FixedPoint2.Zero)
        {
            component.ResidueVolume = FixedPoint2.Min(component.MaxVolume, component.ResidueVolume + bloodRemoved * ResidueShare);
        }

        UpdateAppearance((target, component));
        return before - component.Reagents.Volume.Float();
    }

    public void CleanResidue(EntityUid target, float fraction)
    {
        if (!_stainQuery.TryComp(target, out var component) || component.ResidueVolume <= FixedPoint2.Zero)
            return;

        component.ResidueVolume *= 1f - Math.Clamp(fraction, 0f, 1f);
        if (component.ResidueVolume < FixedPoint2.New(0.05f))
        {
            component.ResidueVolume = FixedPoint2.Zero;
            component.ResidueDna.Clear();
        }

        UpdateAppearance((target, component));
    }

    public void Scrub(EntityUid target)
    {
        Wash(target, 1f);
        CleanResidue(target, 1f);
    }

    [SubscribeLocalEvent]
    private void OnCleanableCheck(Entity<StainableComponent> ent, ref ForensicsCleanableEvent args)
    {
        args.Cleanable |= ent.Comp.Reagents.Volume > FixedPoint2.Zero || ent.Comp.ResidueVolume > FixedPoint2.Zero;
    }

    [SubscribeLocalEvent]
    private void OnSoapScrubbed(Entity<CleansForensicsComponent> ent, ref CleanForensicsDoAfterEvent args)
    {
        if (args.Cancelled || args.Target is not { } target)
            return;

        Scrub(target);
    }

    public void CleanForensics(EntityUid target, bool fingerprints, bool fibers, bool dna, bool residues)
    {
        if (!TryComp<ForensicsComponent>(target, out var forensics))
            return;

        if (fingerprints)
        {
            forensics.Fingerprints.Clear();
        }

        if (fibers)
        {
            forensics.Fibers.Clear();
        }

        if (dna && forensics.CanDnaBeCleaned)
        {
            forensics.DNAs.Clear();
        }

        if (residues)
        {
            forensics.Residues.Clear();
        }

        Dirty(target, forensics);
    }

    public bool RevealDna(Entity<StainableComponent> ent)
    {
        if (ent.Comp.ResidueVolume <= FixedPoint2.Zero || ent.Comp.ResidueDna.Count == 0)
            return false;

        var forensics = EnsureComp<ForensicsComponent>(ent);
        var revealed = false;
        foreach (var dna in ent.Comp.ResidueDna)
        {
            if (!forensics.DNAs.Add(dna))
                continue;

            revealed = true;
        }

        if (revealed)
        {
            Dirty(ent, forensics);
        }

        return revealed;
    }

    private void AddDna(Entity<StainableComponent> target, Solution staining)
    {
        ForensicsComponent? forensics = null;
        foreach (var (reagent, _) in staining.Contents)
        {
            if (reagent.Data is not { } data)
                continue;

            foreach (var entry in data)
            {
                if (entry is not DnaData dna || string.IsNullOrEmpty(dna.DNA))
                    continue;

                if (_splatter.IsBloodReagent(reagent.Prototype))
                {
                    target.Comp.ResidueDna.Add(dna.DNA);
                }

                forensics ??= EnsureComp<ForensicsComponent>(target);
                forensics.DNAs.Add(dna.DNA);
            }
        }

        if (forensics != null)
        {
            Dirty(target, forensics);
            _tag.AddTag(target.Owner, DnaSolutionScannable);
        }
    }

    private FixedPoint2 BloodVolume(Solution solution)
    {
        var total = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (_splatter.IsBloodReagent(reagent.Prototype))
            {
                total += quantity;
            }
        }

        return total;
    }

    public void WashMob(EntityUid mob, float fraction, bool held, bool exposedOnly = false)
    {
        WashMob(mob, fraction, fraction, held ? fraction : 0f, exposedOnly);
    }

    public void WashMob(EntityUid mob, float skinFraction, float wornFraction, float heldFraction, bool exposedOnly)
    {
        _covered.Clear();
        if (exposedOnly)
        {
            CollectCovered(mob);
        }

        if (!_covered.Contains("jumpsuit"))
        {
            Wash(mob, skinFraction);
        }

        var slots = _inventory.GetSlotEnumerator(mob);
        while (slots.NextItem(out var worn, out var slot))
        {
            if (!_covered.Contains(slot.Name))
            {
                Wash(worn, wornFraction);
            }
        }

        if (heldFraction <= 0f)
            return;

        foreach (var item in _hands.EnumerateHeld(mob))
        {
            Wash(item, heldFraction);
        }
    }

    private void CollectCovered(EntityUid mob)
    {
        var slots = _inventory.GetSlotEnumerator(mob);
        while (slots.NextItem(out var worn, out var slot))
        {
            if (TryComp<StainCoverComponent>(worn, out var cover))
            {
                _covered.UnionWith(cover.Slots);
                continue;
            }

            if (!HasComp<PressureProtectionComponent>(worn))
                continue;

            if (slot.Name == "outerClothing")
            {
                _covered.UnionWith(SealedSuitCovers);
            }
            else if (slot.Name == "head")
            {
                _covered.UnionWith(SealedHelmetCovers);
            }
        }
    }

    public bool IsStained(EntityUid uid)
    {
        return _stainQuery.TryComp(uid, out var component) && component.Intensity > MinIntensity;
    }

    public bool HasBlood(EntityUid uid)
    {
        if (!_stainQuery.TryComp(uid, out var component))
            return false;

        foreach (var (reagent, _) in component.Reagents.Contents)
        {
            if (_splatter.IsBloodReagent(reagent.Prototype))
            {
                return true;
            }
        }

        return false;
    }

    public bool HasBloodOnPerson(EntityUid mob)
    {
        if (HasBlood(mob))
            return true;

        var slots = _inventory.GetSlotEnumerator(mob);
        while (slots.NextItem(out var worn))
        {
            if (HasBlood(worn))
                return true;
        }

        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (HasBlood(held))
                return true;
        }

        return false;
    }

    public float WashVolume(EntityUid target, float amount)
    {
        if (amount <= 0f || !_stainQuery.TryComp(target, out var component) || component.Reagents.Volume <= FixedPoint2.Zero)
            return 0f;

        return Wash(target, amount / component.Reagents.Volume.Float());
    }

    public void WashPersonVolume(EntityUid mob, float amount)
    {
        amount -= WashVolume(mob, amount);
        var slots = _inventory.GetSlotEnumerator(mob);
        while (amount > 0f && slots.NextItem(out var worn))
        {
            amount -= WashVolume(worn, amount);
        }

        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (amount <= 0f)
                break;

            amount -= WashVolume(held, amount);
        }
    }

    public bool WashEntity(EntityUid uid, float skinFraction, float wornFraction, float heldFraction)
    {
        if (_inventoryQuery.HasComp(uid))
        {
            CleanForensics(uid, false, false, false, true);
            WashMob(uid, skinFraction, wornFraction, heldFraction, true);
            return true;
        }

        if (_mobQuery.HasComp(uid))
        {
            Wash(uid, skinFraction);
            return true;
        }

        if (_itemQuery.HasComp(uid))
        {
            Wash(uid, heldFraction);
            return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnSpilledOn(Entity<StainableComponent> ent, ref InventoryRelayedEvent<SpilledOnEvent> args)
    {
        if (IsStainBlocked(ent))
            return;

        var amount = FixedPoint2.Min(args.Args.Solution.Volume, ent.Comp.MaxVolume - ent.Comp.Reagents.Volume);
        if (amount <= FixedPoint2.Zero)
            return;

        var spilled = args.Args.Solution.SplitSolution(amount);
        var staining = new Solution();
        foreach (var (reagent, quantity) in spilled.Contents)
        {
            if (_proto.TryIndex(reagent.Prototype, out var prototype) && Stains(prototype))
            {
                staining.AddReagent(reagent, quantity);
            }
        }

        if (staining.Volume <= FixedPoint2.Zero)
            return;

        staining.ScaleTo(FixedPoint2.Min(amount, staining.Volume));
        ent.Comp.Reagents.AddSolution(staining, _proto);
        AddDna(ent, staining);
        UpdateAppearance(ent);
    }

    private bool IsStainBlocked(Entity<StainableComponent> ent)
    {
        if (!_container.TryGetContainingContainer(ent.Owner, out var container)
            || !TryComp<InventoryComponent>(container.Owner, out var inventory)
            || !_inventory.TryGetSlot(container.Owner, container.ID, out var coveredSlot, inventory))
            return false;

        foreach (var slot in inventory.Slots)
        {
            if (!_inventory.TryGetSlotEntity(container.Owner, slot.Name, out var slotEntity, inventory))
                continue;

            if (TryComp<StainCoverComponent>(slotEntity, out var cover)
                && cover.Slots.Contains(coveredSlot.Name))
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnPressurizedSolutionSprayed(ref PressurizedSolutionSprayedEvent args)
    {
        if (args.Target is { } target)
        {
            ApplySolutionTouch(target, args.Solution);
        }
    }

    [SubscribeLocalEvent]
    private void OnReagentTouched(ref ReagentTouchedEvent args)
    {
        ApplySolutionTouch(args.Target, args.Solution);
    }

    private void ApplySolutionTouch(EntityUid target, Solution solution)
    {
        if (solution.Volume <= FixedPoint2.Zero || TerminatingOrDeleted(target))
            return;

        var stainAmount = FixedPoint2.Zero;
        var cleanAmount = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (!_proto.TryIndex(reagent.Prototype, out var prototype))
                continue;

            if (Stains(prototype))
            {
                stainAmount += quantity;
            }
            else
            {
                cleanAmount += quantity;
            }
        }

        if (cleanAmount > FixedPoint2.Zero)
        {
            var fraction = Math.Clamp(cleanAmount.Float() * TouchWashPerUnit, 0f, 1f);
            if (HasCleaner(solution))
            {
                CleanResidue(target, fraction);
            }

            if (_inventoryQuery.HasComp(target))
            {
                WashMob(target, fraction, false);
            }
            else
            {
                Wash(target, fraction);
            }
        }

        if (stainAmount <= FixedPoint2.Zero)
            return;

        var amount = MathF.Min(stainAmount.Float() * TouchStainFraction, TouchStainMax);
        if (_inventoryQuery.HasComp(target))
        {
            StainMob(target, solution, amount, StainRegion.Body);
        }
        else
        {
            Stain(target, solution, amount);
        }
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<StainableComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract
        || !args.CanAccess
        || ent.Comp.Reagents.Volume <= FixedPoint2.Zero
        || !_hands.IsHolding(args.User, ent))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("stain-flick-verb"),
            Priority = -1,
            Act = () => Flick(ent, user),
        });
    }

    public void Flick(Entity<StainableComponent> ent, EntityUid user)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextFlick || ent.Comp.Reagents.Volume <= FixedPoint2.Zero)
            return;

        ent.Comp.NextFlick = now + FlickCooldown;
        var pool = ent.Comp.Reagents.Clone();
        pool.ScaleSolution(FlickFraction);
        var color = pool.GetColor(_proto);
        var count = 3 + (int)(ent.Comp.Intensity * 7f);

        if (_splatter.TryCreateSpray(user, _splatter.StyleFor(pool), color, pool, _random.Next(), out var spray))
        {
            var facing = _transform.GetWorldRotation(user).ToWorldVec();
            var side = new Vector2(-facing.Y, facing.X) * 0.18f;
            var ground = facing * 0.15f + side;
            const float height = 0.3f;
            var baseAngle = MathF.Atan2(facing.Y, facing.X);

            for (var i = 0; i < count; i++)
            {
                var angle = baseAngle + (_random.NextFloat() - _random.NextFloat()) * 0.55f;
                var distance = 0.4f + _random.NextFloat() * (0.6f + ent.Comp.Intensity);
                var target = spray.Origin + ground + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
                var shape = distance > 0.7f ? SplatterShape.Streak : SplatterShape.Drop;
                spray.Add(ground, height, target, 0.12f + distance * 0.18f, shape);
            }

            spray.Direction = facing;
            spray.EmitOffset = ground;
            spray.EmitHeight = height;
            spray.Mist = 0.15f;
            _splatter.Launch(spray);
        }

        Wash(ent, FlickFraction);
        _audio.PlayPvs(FlickSound, user);
        _popup.PopupEntity(Loc.GetString("stain-flick-others", ("user", Identity.Entity(user, EntityManager)), ("item", ent.Owner)), user, Filter.PvsExcept(user), true);
        _popup.PopupEntity(Loc.GetString("stain-flick-self", ("item", ent.Owner)), user, user);
    }

    private bool HasCleaner(Solution solution)
    {
        foreach (var (reagent, _) in solution.Contents)
        {
            if (_proto.TryIndex(reagent.Prototype, out var prototype) && !Stains(prototype))
                return true;
        }

        return false;
    }

    private void UpdateAppearance(Entity<StainableComponent> ent)
    {
        var maxVolume = ent.Comp.MaxVolume > FixedPoint2.Zero ? ent.Comp.MaxVolume.Float() : 1f;
        var intensity = Math.Clamp(ent.Comp.Reagents.Volume.Float() / maxVolume, 0f, 1f);
        var blood = Math.Clamp(BloodVolume(ent.Comp.Reagents).Float() / maxVolume, 0f, 1f);
        var residue = Math.Clamp(ent.Comp.ResidueVolume.Float() / maxVolume, 0f, 1f);
        var color = ent.Comp.Reagents.Volume > FixedPoint2.Zero
            ? ent.Comp.Reagents.GetColor(_proto).WithAlpha(1f)
            : Color.Transparent;

        if (MathF.Abs(intensity - ent.Comp.Intensity) < 0.005f
        && MathF.Abs(blood - ent.Comp.Blood) < 0.005f
        && MathF.Abs(residue - ent.Comp.Residue) < 0.005f
        && color == ent.Comp.Color)
            return;

        ent.Comp.Intensity = intensity;
        ent.Comp.Blood = blood;
        ent.Comp.Residue = residue;
        ent.Comp.Color = color;
        Dirty(ent);
    }

    private static ((string Slot, float Weight)[] Layers, string[] Cover) Layers(StainRegion region)
    {
        return region switch
        {
            StainRegion.Hands => (HandLayers, HandCover),
            StainRegion.Feet => (FeetLayers, FeetCover),
            StainRegion.Head => (HeadLayers, HeadCover),
            _ => (BodyLayers, BodyCover),
        };
    }
}
