using Content.Shared._Forge.Minigames;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Hands.Components;
using Content.Shared.Mobs;
using Robust.Shared.Player;

namespace Content.Server._Forge.Minigames;

public sealed partial class ServerForgeMinigameSystem
{
    private void InitializeInterrupts()
    {
        SubscribeLocalEvent<ActiveForgeMinigameComponent, DamageChangedEvent>(OnMinigameDamage);
        SubscribeLocalEvent<BodyPartComponent, PartDamageAppliedEvent>(OnMinigamePartDamage);
        SubscribeLocalEvent<ActiveForgeMinigameComponent, MobStateChangedEvent>(OnMinigameMobStateChanged);
        SubscribeLocalEvent<ActiveForgeMinigameComponent, PlayerDetachedEvent>(OnMinigamePlayerDetached);
        SubscribeLocalEvent<ActiveForgeMinigameComponent, EntityUnpausedEvent>(OnMinigameUnpaused);
        SubscribeLocalEvent<ActiveForgeMinigameComponent, ComponentShutdown>(OnMinigameShutdown);
        SubscribeLocalEvent<ActiveForgeMinigameComponent, EntityTerminatingEvent>(OnMinigameTerminating);
    }

    private bool CheckInterrupt(
        ForgeMinigameSession session,
        EntityQuery<TransformComponent> xformQuery,
        EntityQuery<HandsComponent> handsQuery,
        out ForgeMinigameCancelReason reason)
    {
        reason = ForgeMinigameCancelReason.None;
        var rules = session.Interrupts;

        if (!xformQuery.TryGetComponent(session.User, out var userXform))
        {
            reason = ForgeMinigameCancelReason.EntityDeleted;
            return true;
        }

        if (session.Used is { } used && !xformQuery.HasComponent(used))
        {
            reason = ForgeMinigameCancelReason.EntityDeleted;
            return true;
        }

        if (session.Host is { } host && !xformQuery.HasComponent(host))
        {
            reason = ForgeMinigameCancelReason.EntityDeleted;
            return true;
        }

        TransformComponent? targetXform = null;
        if (session.Target is { } target && !xformQuery.TryGetComponent(target, out targetXform))
        {
            reason = ForgeMinigameCancelReason.EntityDeleted;
            return true;
        }

        if (rules.BreakOnMove && !(!rules.BreakOnWeightlessMove && _gravity.IsWeightless(session.User)))
        {
            if (!_transform.InRange(userXform.Coordinates, session.InitialUserCoords, rules.MovementThreshold))
            {
                reason = ForgeMinigameCancelReason.Moved;
                return true;
            }

            if (targetXform != null && session.InitialTargetDistance is { } initialDist
                && targetXform.Coordinates.TryDistance(EntityManager, userXform.Coordinates, out var dist)
                && MathF.Abs(dist - initialDist) > rules.MovementThreshold)
            {
                reason = ForgeMinigameCancelReason.Moved;
                return true;
            }
        }

        if (session.Target is { } rangeTarget)
        {
            var inRange = rules.DistanceThreshold is { } threshold
                ? _interaction.InRangeUnobstructed(session.User, rangeTarget, threshold)
                : _interaction.InRangeUnobstructed(session.User, rangeTarget);
            if (!inRange)
            {
                reason = ForgeMinigameCancelReason.OutOfRange;
                return true;
            }
        }

        if (session.Host is { } hostTarget && rules.DistanceThreshold is { } hostThreshold)
        {
            if (!_interaction.InRangeUnobstructed(session.User, hostTarget, hostThreshold))
            {
                reason = ForgeMinigameCancelReason.OutOfRange;
                return true;
            }
        }

        if (rules.NeedHand)
        {
            if (!handsQuery.TryGetComponent(session.User, out var hands) || hands.Count == 0)
            {
                reason = ForgeMinigameCancelReason.ItemDropped;
                return true;
            }

            if (rules.BreakOnDropItem && session.InitialHeldItem is { } item && !_hands.IsHolding((session.User, hands), item))
            {
                reason = ForgeMinigameCancelReason.ItemDropped;
                return true;
            }

            if (rules.BreakOnHandChange && hands.ActiveHand?.Name != session.InitialHand)
            {
                reason = ForgeMinigameCancelReason.HandChanged;
                return true;
            }
        }

        if (rules.RequireCanInteract && !_actionBlocker.CanInteract(session.User, session.Target))
        {
            reason = ForgeMinigameCancelReason.CannotInteract;
            return true;
        }

        return false;
    }

    private void OnMinigameDamage(Entity<ActiveForgeMinigameComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Session is not { Settled: false } session)
            return;

        if (!session.Interrupts.BreakOnDamage || !args.InterruptsDoAfters || !args.DamageIncreased || args.DamageDelta == null)
            return;

        if (args.DamageDelta.GetTotal() >= session.Interrupts.DamageThreshold)
            FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.Damaged, 0f, 0);
    }

    private void OnMinigamePartDamage(Entity<BodyPartComponent> part, ref PartDamageAppliedEvent args)
    {
        if (!args.InterruptsDoAfters)
            return;

        if (!TryComp<ActiveForgeMinigameComponent>(args.Body, out var active) || active.Session is not { Settled: false } session)
            return;

        if (!session.Interrupts.BreakOnDamage)
            return;

        var total = DamageSpecifier.GetPositive(args.Total).GetTotal();
        if (total >= session.Interrupts.DamageThreshold)
            FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.Damaged, 0f, 0);
    }

    private void OnMinigameMobStateChanged(Entity<ActiveForgeMinigameComponent> ent, ref MobStateChangedEvent args)
    {
        if (ent.Comp.Session is not { Settled: false } session || !session.Interrupts.CancelOnIncapacitated)
            return;

        if (args.NewMobState is MobState.Critical or MobState.Dead)
            FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.Incapacitated, 0f, 0);
    }

    private void OnMinigamePlayerDetached(Entity<ActiveForgeMinigameComponent> ent, ref PlayerDetachedEvent args)
    {
        if (ent.Comp.Session is not { Settled: false } session)
            return;

        FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.Disconnected, 0f, 0);
    }

    private void OnMinigameUnpaused(Entity<ActiveForgeMinigameComponent> ent, ref EntityUnpausedEvent args)
    {
        if (ent.Comp.Session is not { Settled: false } session)
            return;

        session.StartedAt += args.PausedTime;
        if (session.PausedAt is { } pausedAt)
            session.PausedAt = pausedAt + args.PausedTime;
    }

    private void OnMinigameShutdown(Entity<ActiveForgeMinigameComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Session is not { Settled: false } session)
            return;

        if (TerminatingOrDeleted(ent.Owner))
            FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.EntityDeleted, 0f, 0);
    }

    private void OnMinigameTerminating(Entity<ActiveForgeMinigameComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Session is not { Settled: false } session)
            return;

        FinishSession(session, ForgeMinigameOutcome.Cancelled, ForgeMinigameCancelReason.EntityDeleted, 0f, 0);
    }
}
