using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._Forge.CCVars;
using Content.Shared._Forge.Minigames;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Forge.Minigames.Examples;

public sealed partial class ForgeBandageMinigameResultEvent : ForgeMinigameResultEvent
{
    public bool IsTraining;
}

/// <summary>
/// Reference action-bound minigame example demonstrating how to attach a YAML-configured template minigame
/// (<c>ForgeMinigameBandage</c>) to an item interaction without modifying upstream <see cref="HealingSystem"/>.
/// Always active on <see cref="ForgeTrainingBandageComponent"/>; intercepts regular <c>Gauze</c> only when
/// <c>forge.minigames.bandage_enabled</c> is true.
/// </summary>
public sealed partial class ForgeBandageMinigameSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> GauzeTag = "Gauze";
    private static readonly ProtoId<ForgeMinigamePrototype> BandageMinigameId = "ForgeMinigameBandage";

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private ServerForgeMinigameSystem _minigames = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ForgeTrainingBandageComponent, UseInHandEvent>(OnTrainingUseInHand, before: [typeof(HealingSystem)]);
        SubscribeLocalEvent<ForgeTrainingBandageComponent, AfterInteractEvent>(OnTrainingAfterInteract, before: [typeof(HealingSystem)]);

        // Optional CVar-gated interception for real Gauze via TagComponent to avoid duplicate subscription
        // with HealingSystem on HealingComponent, keeping HealingSystem.cs and Wolfmed untouched.
        SubscribeLocalEvent<TagComponent, UseInHandEvent>(OnGauzeUseInHand, before: [typeof(HealingSystem)]);
        SubscribeLocalEvent<TagComponent, AfterInteractEvent>(OnGauzeAfterInteract, before: [typeof(HealingSystem)]);

        SubscribeLocalEvent<ForgeBandageMinigameResultEvent>(OnBandageResult);
        SubscribeLocalEvent<ForgeMinigameProgressEvent>(OnBandageProgress);
    }

    private void OnTrainingUseInHand(Entity<ForgeTrainingBandageComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (StartBandage(args.User, args.User, ent.Owner, ent.Comp.Minigame, isTraining: true))
            args.Handled = true;
    }

    private void OnTrainingAfterInteract(Entity<ForgeTrainingBandageComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (StartBandage(args.User, target, ent.Owner, ent.Comp.Minigame, isTraining: true))
            args.Handled = true;
    }

    private void OnGauzeUseInHand(Entity<TagComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !IsInterceptableGauze(ent.Owner) || !HasComp<DamageableComponent>(args.User))
            return;

        if (StartBandage(args.User, args.User, ent.Owner, BandageMinigameId, isTraining: false))
            args.Handled = true;
    }

    private void OnGauzeAfterInteract(Entity<TagComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !IsInterceptableGauze(ent.Owner))
            return;

        if (!HasComp<DamageableComponent>(target) || (args.User != target && !_interaction.InRangeUnobstructed(args.User, target)))
            return;

        if (StartBandage(args.User, target, ent.Owner, BandageMinigameId, isTraining: false))
            args.Handled = true;
    }

    private bool IsInterceptableGauze(EntityUid uid)
    {
        return _cfg.GetCVar(ForgeCCVars.MinigamesBandageEnabled)
            && !HasComp<ForgeTrainingBandageComponent>(uid)
            && HasComp<HealingComponent>(uid)
            && _tags.HasTag(uid, GauzeTag);
    }

    private bool StartBandage(
        EntityUid user,
        EntityUid target,
        EntityUid used,
        ProtoId<ForgeMinigamePrototype> prototypeId,
        bool isTraining)
    {
        var interrupts = ForgeMinigameInterruptRules.DefaultAction();
        interrupts.BreakOnWeightlessMove = false;
        interrupts.BreakOnDamage = false;

        var startArgs = new ForgeMinigameStartArgs(
            user,
            prototypeId,
            new ForgeBandageMinigameResultEvent { IsTraining = isTraining },
            target: target,
            used: used)
        {
            Broadcast = true,
            InterruptsOverride = interrupts,
        };

        return _minigames.TryStart(startArgs, out _);
    }

    private void OnBandageProgress(ForgeMinigameProgressEvent args)
    {
        if (TerminatingOrDeleted(args.User))
            return;

        var isBandage = args.PrototypeId == BandageMinigameId
            || (args.Used is { } used && TryComp<ForgeTrainingBandageComponent>(used, out var training) && args.PrototypeId == training.Minigame);
        if (!isBandage)
            return;

        _popup.PopupEntity(
            Loc.GetString("forge-minigame-bandage-wrap-step", ("step", args.StageIndex + 1), ("total", args.StageCount)),
            args.Target ?? args.User,
            args.User,
            PopupType.Small);
    }

    private void OnBandageResult(ForgeBandageMinigameResultEvent args)
    {
        if (args.Handled || TerminatingOrDeleted(args.User))
            return;

        args.Handled = true;
        var qualityPercent = (int) MathF.Round(args.Quality * 100f);
        var popupTarget = args.Target is { } t && !TerminatingOrDeleted(t) ? t : args.User;

        if (args.IsTraining)
        {
            var locKey = args.Outcome switch
            {
                ForgeMinigameOutcome.Succeeded => "forge-minigame-bandage-training-win",
                ForgeMinigameOutcome.Cancelled => "forge-minigame-bandage-cancelled",
                _ => "forge-minigame-bandage-slipped",
            };
            _popup.PopupEntity(Loc.GetString(locKey, ("quality", qualityPercent)), popupTarget, args.User);
            return;
        }

        if (args.Outcome == ForgeMinigameOutcome.Cancelled || args.Outcome == ForgeMinigameOutcome.Rejected)
        {
            _popup.PopupEntity(Loc.GetString("forge-minigame-bandage-cancelled"), popupTarget, args.User);
            return;
        }

        if (args.Used is not { } used || TerminatingOrDeleted(used) || !TryComp<HealingComponent>(used, out var healing))
            return;

        if (args.Target is not { } target || TerminatingOrDeleted(target))
            return;

        if (args.Outcome is ForgeMinigameOutcome.Failed or ForgeMinigameOutcome.TimedOut)
        {
            _popup.PopupEntity(Loc.GetString("forge-minigame-bandage-slipped"), target, args.User);
            return;
        }

        var scale = 0.7f + 0.65f * args.Quality;
        var scaledDamage = healing.Damage * scale;
        var healed = _damageable.TryChangeDamage(target, scaledDamage, true, origin: args.User, canSever: false);

        if (healing.BloodlossModifier != 0f && HasComp<BloodstreamComponent>(target))
            _bloodstream.TryModifyBleedAmount(target, healing.BloodlossModifier * scale);

        var savedCharge = args.Quality >= 0.85f && _random.Prob(0.30f);
        if (!savedCharge)
        {
            if (TryComp<StackComponent>(used, out var stack))
                _stacks.Use(used, 1, stack);
            else
                QueueDel(used);
        }

        _audio.PlayPvs(healing.HealingEndSound, target);
        _adminLog.Add(
            LogType.Healed,
            $"{ToPrettyString(args.User):user} bandaged {ToPrettyString(target):target} via minigame ({qualityPercent}% quality, healed {healed?.GetTotal() ?? 0})");

        var key = savedCharge ? "forge-minigame-bandage-perfect-saved" : "forge-minigame-bandage-done";
        _popup.PopupEntity(Loc.GetString(key, ("quality", qualityPercent)), target, args.User);
    }
}
