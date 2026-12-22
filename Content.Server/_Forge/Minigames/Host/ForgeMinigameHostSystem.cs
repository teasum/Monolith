using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Shared._Forge.Minigames;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Power;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Forge.Minigames.Host;

/// <summary>
/// Hosts one or more minigames on an entity (arcade cabinet, console, handheld device).
/// Handles single-game quick launch, multi-game catalog selection, power loss cancellation,
/// optional single-player spectator locking, and per-game high score leaderboards.
/// </summary>
public sealed partial class ForgeMinigameHostSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ServerForgeMinigameSystem _minigames = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ForgeMinigameHostComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<ForgeMinigameHostComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<ForgeMinigameHostComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs);
        SubscribeLocalEvent<ForgeMinigameHostComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<ForgeMinigameHostComponent, ForgeMinigameEndedEvent>(OnMinigameEnded);
        SubscribeNetworkEvent<ForgeMinigameHostLaunchNetworkEvent>(OnCatalogLaunch);
    }

    private void OnActivate(Entity<ForgeMinigameHostComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !ent.Comp.OpenOnActivate || !args.Complex)
            return;

        if (OpenHost(ent, args.User))
            args.Handled = true;
    }

    private void OnUseInHand(Entity<ForgeMinigameHostComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !ent.Comp.OpenOnUseInHand)
            return;

        if (OpenHost(ent, args.User))
            args.Handled = true;
    }

    private void OnGetVerbs(Entity<ForgeMinigameHostComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || ent.Comp.Games.Count == 0
            || (!ent.Comp.OpenOnActivate && !ent.Comp.OpenOnUseInHand))
        {
            return;
        }

        if (!IsPowered(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("forge-minigame-host-play-verb"),
            Act = () =>
            {
                OpenHost(ent, user);
            },
        });
    }

    private void OnPowerChanged(Entity<ForgeMinigameHostComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered || !ent.Comp.RequirePower)
            return;

        var active = new List<ForgeMinigameSessionId>();
        foreach (var session in _minigames.GetHostSessions(ent.Owner))
        {
            active.Add(session.Id);
        }

        foreach (var id in active)
        {
            _minigames.CancelSession(id, ForgeMinigameCancelReason.HostLostPower);
        }
    }

    private void OnCatalogLaunch(ForgeMinigameHostLaunchNetworkEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || TerminatingOrDeleted(user))
            return;

        if (!TryGetEntity(msg.HostNetEntity, out var hostUid) || !TryComp<ForgeMinigameHostComponent>(hostUid, out var comp))
            return;

        if (!comp.Games.Contains(msg.PrototypeId) || !IsPowered((hostUid.Value, comp)))
            return;

        if (!_actionBlocker.CanInteract(user, hostUid.Value) || !_interaction.InRangeUnobstructed(user, hostUid.Value))
            return;

        if (msg.Spectate)
        {
            if (!comp.AllowSpectators)
                return;

            foreach (var session in _minigames.GetHostSessions(hostUid.Value))
            {
                if (session.Prototype.ID == msg.PrototypeId)
                {
                    _minigames.TryJoinSpectator(session.Id, user);
                    return;
                }
            }
            return;
        }

        LaunchGame((hostUid.Value, comp), user, msg.PrototypeId);
    }

    private void OnMinigameEnded(EntityUid uid, ForgeMinigameHostComponent comp, ForgeMinigameEndedEvent args)
    {
        var ent = new Entity<ForgeMinigameHostComponent>(uid, comp);
        if (args.Outcome is ForgeMinigameOutcome.Succeeded or ForgeMinigameOutcome.Failed)
        {
            if (args.Score > 0)
            {
                var name = MetaData(args.User).EntityName;
                args.IsNewHighScore = RecordHighScore(ent, args.PrototypeId, name, args.Score);
                if (args.IsNewHighScore)
                {
                    _adminLog.Add(
                        LogType.Action,
                        LogImpact.Low,
                        $"{ToPrettyString(args.User):actor} set new high score {args.Score} in {args.PrototypeId} on {ToPrettyString(ent)}");
                }
            }

            if (args.Outcome == ForgeMinigameOutcome.Succeeded || args.IsNewHighScore)
                _audio.PlayPvs(ent.Comp.WinSound, ent.Owner);
            else
                _audio.PlayPvs(ent.Comp.LoseSound, ent.Owner);
        }
    }

    private bool OpenHost(Entity<ForgeMinigameHostComponent> ent, EntityUid user)
    {
        if (ent.Comp.Games.Count == 0 || !IsPowered(ent))
            return false;

        if (ent.Comp.Games.Count == 1)
            return LaunchGame(ent, user, ent.Comp.Games[0]);

        if (!TryComp<ActorComponent>(user, out var actor))
            return false;

        HashSet<string>? spectatableGames = null;
        if (ent.Comp.AllowSpectators)
        {
            foreach (var s in _minigames.GetHostSessions(ent.Owner))
            {
                if (s.User != user)
                    (spectatableGames ??= new HashSet<string>()).Add(s.Prototype.ID);
            }
        }

        var entries = new List<ForgeMinigameCatalogEntry>(ent.Comp.Games.Count);
        foreach (var gameId in ent.Comp.Games)
        {
            var title = _proto.TryIndex(gameId, out var proto) ? Loc.GetString(proto.Title) : gameId.Id;
            var bestScore = 0;
            string? bestPlayer = null;
            if (ent.Comp.HighScores.TryGetValue(gameId, out var list) && list.Count > 0)
            {
                bestScore = list[0].Score;
                bestPlayer = list[0].PlayerName;
            }

            var canSpectate = spectatableGames != null && spectatableGames.Contains(gameId);
            entries.Add(new ForgeMinigameCatalogEntry(gameId, title, bestScore, bestPlayer, canSpectate));
        }

        RaiseNetworkEvent(
            new ForgeMinigameCatalogOpenNetworkEvent(GetNetEntity(ent.Owner), Loc.GetString(ent.Comp.CatalogTitle), entries),
            actor.PlayerSession);
        return true;
    }

    public bool LaunchGame(Entity<ForgeMinigameHostComponent> ent, EntityUid user, ProtoId<ForgeMinigamePrototype> gameId)
    {
        if (!IsPowered(ent))
            return false;

        if (ent.Comp.SinglePlayerLock)
        {
            foreach (var session in _minigames.GetHostSessions(ent.Owner))
            {
                if (session.User != user)
                {
                    return ent.Comp.AllowSpectators && _minigames.TryJoinSpectator(session.Id, user);
                }
            }
        }

        var bestScore = 0;
        if (ent.Comp.HighScores.TryGetValue(gameId, out var scores) && scores.Count > 0)
            bestScore = scores[0].Score;

        var interrupts = ForgeMinigameInterruptRules.DefaultStandalone();
        if (ent.Comp.OpenOnActivate && !ent.Comp.OpenOnUseInHand)
            interrupts.DistanceThreshold = SharedInteractionSystem.InteractionRange;

        var startArgs = new ForgeMinigameStartArgs(user, gameId, eventTarget: ent.Owner, host: ent.Owner)
        {
            DisplayOverride = ForgeMinigameDisplayMode.StandaloneWindow,
            InterruptsOverride = interrupts,
            AllowSpectators = ent.Comp.AllowSpectators,
            HighScore = bestScore,
        };

        return _minigames.TryStart(startArgs, out _);
    }

    private bool IsPowered(Entity<ForgeMinigameHostComponent> ent)
    {
        if (!ent.Comp.RequirePower)
            return true;

        return !TryComp<ApcPowerReceiverComponent>(ent, out var power) || power.Powered;
    }

    private bool RecordHighScore(Entity<ForgeMinigameHostComponent> ent, string protoId, string playerName, int score)
    {
        if (!ent.Comp.HighScores.TryGetValue(protoId, out var list))
        {
            list = new List<ForgeMinigameHighScoreEntry>();
            ent.Comp.HighScores[protoId] = list;
        }

        var prevTop = list.Count > 0 ? list[0].Score : 0;
        var isNewTop = score > prevTop;

        list.Add(new ForgeMinigameHighScoreEntry(playerName, score));
        list.Sort((a, b) => b.Score.CompareTo(a.Score));

        var max = Math.Clamp(ent.Comp.MaxHighScores, 1, 20);
        if (list.Count > max)
            list.RemoveRange(max, list.Count - max);

        return isNewTop;
    }
}
